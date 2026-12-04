using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Mod;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace FrostyModManager
{
    // [DAI fix] Input Mod Folders: a Not Installed category in Available Mods for mods sitting in the player's own folders
    public partial class MainWindow
    {
        private readonly List<NotInstalledMod> notInstalledMods = new List<NotInstalledMod>();
        private List<InputMods.ModSource> inputSources;
        private CancellationTokenSource inputScanCancel;
        private bool inputScanning;
        private bool notInstalledOpen;
        private DateTime lastInputScan;

        private static List<string> InputFolders => InputMods.Folders(Config.Get<string>(InputMods.FoldersKey, ""));

        private void StartInputModScan()
        {
            List<string> folders = InputFolders;
            inputScanCancel?.Cancel();
            if (folders.Count == 0)
            {
                inputScanning = false;
                inputSources = null;
                UpdateNotInstalled();
                return;
            }

            inputScanning = true;
            lastInputScan = DateTime.Now;
            if (inputSources == null)
                UpdateNotInstalled();

            CancellationTokenSource cancel = new CancellationTokenSource();
            inputScanCancel = cancel;
            string skip = Path.GetFullPath(modsDir.FullName).TrimEnd('\\', '/');

            Task.Run(() =>
            {
                List<InputMods.ModSource> found = null;
                Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
                try
                {
                    found = InputMods.Scan(folders, skip, cancel.Token);
                }
                catch (Exception ex)
                {
                    App.Logger.LogWarning("Input Mod Folders could not be read: {0}", ex.Message);
                }
                finally
                {
                    Thread.CurrentThread.Priority = ThreadPriority.Normal;
                }

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (cancel != inputScanCancel)
                        return;
                    inputScanning = false;
                    if (found != null)
                        inputSources = found;
                    UpdateNotInstalled();
                }), DispatcherPriority.Background);
            });
        }

        // a source is hidden once any of its mods is installed, by file name or title
        private void UpdateNotInstalled()
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            lock (availableMods)
            {
                foreach (IFrostyMod mod in availableMods)
                {
                    if (mod.Filename != null)
                        names.Add(mod.Filename);
                    if (!string.IsNullOrWhiteSpace(mod.ModDetails?.Title))
                        titles.Add(mod.ModDetails.Title);
                }
            }

            List<NotInstalledMod> shown = new List<NotInstalledMod>();
            foreach (InputMods.ModSource source in inputSources ?? new List<InputMods.ModSource>())
            {
                // DAI Mod Manager's copy of the official patch can't be installed
                List<InputMods.ModFile> mods = InputMods.ForGame(source).Where(mod => !(mod.Title == "Official Patch" && mod.Author == "Bioware")).ToList();
                if (mods.Count == 0 || mods.Any(mod => names.Contains(InputMods.InstalledName(mod)) || (mod.Title != null && titles.Contains(mod.Title))))
                    continue;
                shown.Add(new NotInstalledMod(source, mods));
            }
            if (inputSources == null && inputScanning)
                shown.Add(NotInstalledMod.Placeholder("Reading your input folders..."));

            // nothing changed: the list isn't refreshed, so the selection and scroll stay
            if (shown.Select(Signature).SequenceEqual(notInstalledMods.Select(Signature)))
                return;

            notInstalledMods.Clear();
            notInstalledMods.AddRange(shown);
            if (availableModsList.ItemsSource == null)
                return;

            RefreshFilter();
            RefreshV2Categories();
            UpdateSubcategoryVisibility();
        }

        private static string Signature(NotInstalledMod mod) => mod.Path + "|" + mod.ModDetails.Title + "|" + string.Join("|", mod.ModNames);

        private bool IsNotInstalledGroup(string name) => name == InputMods.Category;

        // starts folded every time Frosty opens; opening it reads the folders again for new downloads
        private void NotInstalledGroupLoaded(Expander expander)
        {
            expander.IsExpanded = notInstalledOpen || availableModsFilterTextBox.Text != "";
        }

        private void NotInstalledGroupToggled(Expander expander)
        {
            if (availableModsFilterTextBox.Text != "")
                return;

            notInstalledOpen = expander.IsExpanded;
            if (notInstalledOpen && !inputScanning && (DateTime.Now - lastInputScan).TotalSeconds > 10)
                StartInputModScan();
        }

        private bool NotInstalledFilter(NotInstalledMod mod)
        {
            if (appliedModsFilterButton.IsChecked.GetValueOrDefault())
                return false;
            if (V2FlatList && v2Category != InputMods.Category)
                return false;

            string text = availableModsFilterTextBox.Text;
            return text == "" || mod.IsPlaceholder
                || mod.ModDetails.Title.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                || mod.Filename.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private List<NotInstalledMod> SelectedNotInstalled() => availableModsList.SelectedItems.OfType<NotInstalledMod>().Where(mod => !mod.IsPlaceholder).ToList();

        private void InstallNotInstalled(List<NotInstalledMod> mods)
        {
            List<string> files = mods.Select(mod => mod.Path).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (files.Count < mods.Count)
                FrostyMessageBox.Show("Some of these files are no longer in your input folders. Opening Not Installed again reads the folders again.", "Frosty Mod Manager");
            if (files.Count > 0)
                InstallMods(files.ToArray());
        }

        private void availableModsInstallMenuItem_Click(object sender, RoutedEventArgs e) => InstallNotInstalled(SelectedNotInstalled());

        private void ReadInputFoldersAgain()
        {
            inputSources = null;
            StartInputModScan();
        }

        // after Options: changed folders are read again
        private void InputFoldersChanged(string before)
        {
            if (Config.Get<string>(InputMods.FoldersKey, "") != before)
                ReadInputFoldersAgain();
        }

    }
}
