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
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace FrostyModManager
{
    // [Fork] Input Mod Folders: a Not Installed category in Available Mods for mods sitting in the player's own folders
    public partial class MainWindow
    {
        private readonly List<NotInstalledMod> notInstalledMods = new List<NotInstalledMod>();
        private List<InputMods.ModSource> inputSources;
        private CancellationTokenSource inputScanCancel;
        private bool inputScanning;
        private bool notInstalledOpen;
        private DateTime lastInputScan;
        private int hiddenDuplicates;

        private static List<string> InputFolders => InputMods.Folders(Config.Get<string>(InputMods.FoldersKey, ""));

        private static string DuplicatesMode => Config.Get<string>(InputMods.DuplicatesKey, InputMods.DuplicatesUnarchived);

        private void StartInputModScan()
        {
            List<string> folders = InputFolders;
            inputScanCancel?.Cancel();
            if (folders.Count == 0)
            {
                inputScanCancel = null;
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

            inputScanTask = Task.Run(() =>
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

            int before = shown.Count;
            shown = InputMods.WithoutDuplicates(shown, DuplicatesMode, InputFolders);
            bool hiddenChanged = hiddenDuplicates != before - shown.Count;
            hiddenDuplicates = before - shown.Count;
            if (inputSources == null && inputScanning)
                shown.Add(NotInstalledMod.Placeholder("Reading your input folders..."));

            // nothing changed: the list isn't refreshed, so the selection and scroll stay
            if (shown.Select(Signature).SequenceEqual(notInstalledMods.Select(Signature)))
            {
                if (hiddenChanged)
                    UpdateDrawerCount();
                return;
            }

            notInstalledMods.Clear();
            notInstalledMods.AddRange(shown);
            UpdateDrawer();
            if (availableModsList.ItemsSource == null)
                return;

            RefreshFilter();
            RefreshV2Categories();
            UpdateSubcategoryVisibility();
        }

        private static string Signature(NotInstalledMod mod) => mod.Path + "|" + mod.ModDetails.Title + "|" + string.Join("|", mod.ModNames);

        private bool IsNotInstalledGroup(string name) => name == InputMods.Category;

        // opening it reads the folders again for new downloads
        private void NotInstalledGroupToggled(Expander expander)
        {
            if (!listSearched)
                SetNotInstalledOpen(expander.IsExpanded);
        }

        private void SetNotInstalledOpen(bool open)
        {
            notInstalledOpen = open;
            if (notInstalledOpen && !inputScanning && (DateTime.Now - lastInputScan).TotalSeconds > 10)
                StartInputModScan();
        }

        private bool NotInstalledFilter(NotInstalledMod mod)
        {
            if (drawerOpen || appliedModsFilterButton.IsChecked.GetValueOrDefault())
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
            List<string> gone = mods.Where(mod => !File.Exists(mod.Path)).Select(mod => mod.Filename).ToList();
            if (gone.Count > 0)
            {
                FrostyMessageBox.Show($"These files are no longer in your input folders, so they can't be installed:\r\n\r\n{ShortList(gone)}\r\n\r\nOpening Not Installed again reads the folders again.", "Universal Frosty Mod Manager");
            }
            if (files.Count > 0)
                InstallMods(files.ToArray());
        }

        // installed mods that were selected along with them are applied too
        private void InstallAndApply(List<NotInstalledMod> notInstalled, List<IFrostyMod> installed)
        {
            HashSet<IFrostyMod> before = new HashSet<IFrostyMod>(availableMods);
            InstallNotInstalled(notInstalled);
            List<IFrostyMod> added = availableMods.Where(mod => !before.Contains(mod)).ToList();
            AskAboutVersions(notInstalled, added);
            List<IFrostyMod> mods = installed.Where(availableMods.Contains).Concat(added).ToList();
            if (mods.Count > 0)
                ApplyMods(mods);
        }

        // one download can hold several versions of a mod, and only one of them is wanted
        private void AskAboutVersions(List<NotInstalledMod> files, List<IFrostyMod> added)
        {
            List<IFrostyMod> several = new List<IFrostyMod>();
            List<string> lines = new List<string>();
            string titles = "";
            foreach (NotInstalledMod file in files)
            {
                List<IFrostyMod> mods = added.Where(mod => file.InstalledNames.Contains(mod.Filename, StringComparer.OrdinalIgnoreCase) && selectedPack.Find(mod) == null).ToList();
                if (mods.Count < 2)
                    continue;
                several.AddRange(mods);
                lines.Add($"{file.Filename} ({mods.Count} mods)");
                titles = $"{file.Filename} holds {mods.Count} mods:\r\n\r\n" + ShortList(mods.Select(mod => mod.ModDetails.Title).ToList());
            }
            if (several.Count == 0)
                return;

            string text = lines.Count == 1 ? titles : "These files hold more than one mod:\r\n\r\n" + ShortList(lines);
            text += "\r\n\r\nApply all of them? If they are versions of the same mod, pick No and apply only the one you want.";
            if (FrostyMessageBox.Show(text, "Universal Frosty Mod Manager", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                added.RemoveAll(several.Contains);
        }

        private static string ShortList(List<string> names) => string.Join("\r\n", names.Take(10)) + (names.Count > 10 ? $"\r\nand {names.Count - 10} more" : "");

        private static string InstallApplyHeader(int count) => count > 1 ? $"Install and Apply {count} Mods" : "Install and Apply";

        #region -- Not Installed drawer --

        private const string DrawerWidthKey = "NotInstalledDrawerWidth";
        private const double DrawerMinWidth = 220;
        private const double DrawerDefaultWidth = 340;
        private double DrawerWidth;
        private const string KeepDrawerOpenKey = "NotInstalledDrawerKeepOpen";
        private bool drawerOpen;

        private static bool KeepDrawerOpen => Config.Get<bool>(KeepDrawerOpenKey, false) && InputFolders.Count > 0;

        // the 'Keep Not Installed Drawer Open' option, at startup and after Options
        private void ApplyKeepDrawerOpen()
        {
            bool keep = KeepDrawerOpen;
            notInstalledDrawerCloseButton.Visibility = keep ? Visibility.Collapsed : Visibility.Visible;
            notInstalledDrawerCloseMenuItem.Visibility = notInstalledDrawerCloseButton.Visibility;
            if (keep)
                OpenNotInstalledDrawer(false);
            else if (drawerOpen && InputFolders.Count == 0)
                CloseNotInstalledDrawer();
            UpdateNotInstalledButton();
        }

        private void OpenNotInstalledDrawer() => OpenNotInstalledDrawer(true);

        private void OpenNotInstalledDrawer(bool animate)
        {
            if (drawerOpen)
                return;
            drawerOpen = true;

            List<NotInstalledMod> selected = SelectedNotInstalled();
            FillDrawerList();
            foreach (NotInstalledMod mod in selected)
                notInstalledDrawerList.SelectedItems.Add(mod);

            notInstalledDrawer.Visibility = Visibility.Visible;
            if (DrawerWidth <= 0)
                DrawerWidth = Config.Get<double>(DrawerWidthKey, DrawerDefaultWidth);
            DrawerWidth = Math.Max(DrawerMinWidth, Math.Min(DrawerWidth, DrawerMaxWidth()));
            notInstalledDrawerPanel.Width = DrawerWidth;
            if (!animate)
            {
                drawerSlide.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
                drawerSlide.X = 0;
                notInstalledDrawer.BeginAnimation(WidthProperty, null);
                notInstalledDrawer.Width = DrawerWidth;
            }

            RefreshFilter();
            RefreshV2Categories();
            if (animate)
            {
                SlideDrawer(true, () =>
                {
                    drawerSlide.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
                    drawerSlide.X = 0;
                    // Defunct layout: the drawer comes out of the mod list's side, so its contents slide right to left
                    bool fromRight = notInstalledDrawer.Parent == v2DrawerHost;
                    notInstalledDrawerPanel.HorizontalAlignment = fromRight ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                    notInstalledDrawer.BeginAnimation(WidthProperty, new DoubleAnimation(DrawerWidth, TimeSpan.FromMilliseconds(fromRight ? 160 : 220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                    if (fromRight)
                        drawerSlide.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, new DoubleAnimation(DrawerWidth, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                });
            }
            ScanInputFoldersIfOld();
        }

        private void CloseNotInstalledDrawer()
        {
            if (!drawerOpen)
                return;
            drawerOpen = false;

            RefreshFilter();
            RefreshV2Categories();
            SlideDrawer(false, () =>
            {
                bool fromRight = notInstalledDrawer.Parent == v2DrawerHost;
                notInstalledDrawerPanel.HorizontalAlignment = fromRight ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                DoubleAnimation close = new DoubleAnimation(0, TimeSpan.FromMilliseconds(fromRight ? 220 : 180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
                close.Completed += (s, e) =>
                {
                    if (!drawerOpen)
                        notInstalledDrawer.Visibility = Visibility.Collapsed;
                };
                notInstalledDrawer.BeginAnimation(WidthProperty, close);
                if (fromRight)
                    drawerSlide.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, new DoubleAnimation(0, DrawerWidth, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
            });
        }

        // the refreshed mod list is laid out first, or the slide would skip to its end
        private void SlideDrawer(bool open, Action slide)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (drawerOpen == open)
                    slide();
            }), DispatcherPriority.Loaded);
        }

        // leaves room for the mod list next to it
        private double DrawerMaxWidth()
        {
            FrameworkElement host = notInstalledDrawer.Parent == v2DrawerHost ? v2DrawerHost : notInstalledDrawer;
            if (!(host.Parent is Grid grid) || grid.ActualWidth <= 0)
                return 2000;
            double sidebar = host == v2DrawerHost ? v2SidebarColumn.ActualWidth : 0;
            return Math.Max(DrawerMinWidth, grid.ActualWidth - sidebar - 250);
        }

        private void notInstalledDrawerGrip_DragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
        {
            if (drawerOpen)
                SetDrawerWidth(DrawerWidth + e.HorizontalChange);
        }

        private void SetDrawerWidth(double width)
        {
            DrawerWidth = Math.Max(DrawerMinWidth, Math.Min(width, DrawerMaxWidth()));
            notInstalledDrawer.BeginAnimation(WidthProperty, null);
            notInstalledDrawer.Width = DrawerWidth;
            notInstalledDrawerPanel.Width = DrawerWidth;
        }

        private void notInstalledDrawerGrip_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
        {
            Config.Add(DrawerWidthKey, DrawerWidth);
            Config.Save();
        }

        private void ScanInputFoldersIfOld()
        {
            if (!inputScanning && (DateTime.Now - lastInputScan).TotalSeconds > 10)
                StartInputModScan();
        }

        private void FillDrawerList()
        {
            if (notInstalledDrawerList.ItemsSource == null)
            {
                notInstalledDrawerList.ItemsSource = notInstalledMods;
                notInstalledDrawerList.Items.SortDescriptions.Add(new SortDescription("ModDetails.Title", ListSortDirection.Ascending));
            }
            UpdateDrawer();
        }

        private void UpdateDrawer()
        {
            if (notInstalledDrawerList.ItemsSource == null)
                return;
            // Items.Refresh() doesn't read a plain list again once the view is sorted, so the rows went stale
            CollectionViewSource.GetDefaultView(notInstalledMods).Refresh();
            UpdateDrawerCount();
        }

        private void UpdateDrawerCount()
        {
            int count = notInstalledMods.Count(mod => !mod.IsPlaceholder);
            string hidden = hiddenDuplicates == 0 ? "" : hiddenDuplicates == 1 ? ", 1 duplicate hidden" : ", " + hiddenDuplicates + " duplicates hidden";
            notInstalledDrawerCount.Text = inputScanning && inputSources == null ? "Reading your input folders..." : (count == 1 ? "1 mod" : count + " mods") + hidden;
            notInstalledDrawerCount.ToolTip = hidden == "" ? null : "Copies of a mod that is already listed are hidden. Options > Mods & ModData > Duplicate Mods in Input Folders picks which copy shows.";
        }

        private List<NotInstalledMod> DrawerSelection() => notInstalledDrawerList.SelectedItems.OfType<NotInstalledMod>().Where(mod => !mod.IsPlaceholder).ToList();

        private void notInstalledDrawerClose_Click(object sender, RoutedEventArgs e) => CloseNotInstalledDrawer();

        private void notInstalledDrawerReadAgain_Click(object sender, RoutedEventArgs e) => ReadInputFoldersAgain();

        private void notInstalledDrawerInstall_Click(object sender, RoutedEventArgs e) => InstallNotInstalled(DrawerSelection());

        private void notInstalledDrawerInstallApply_Click(object sender, RoutedEventArgs e) => InstallAndApply(DrawerSelection(), new List<IFrostyMod>());

        private void notInstalledDrawerList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (notInstalledDrawerList.SelectedItem is NotInstalledMod mod && !mod.IsPlaceholder)
                InstallNotInstalled(DrawerSelection());
        }

        private void notInstalledDrawerShow_Click(object sender, RoutedEventArgs e)
        {
            if (notInstalledDrawerList.SelectedItem is NotInstalledMod mod && !mod.IsPlaceholder)
                ShowFileInFolder(mod.Path, mod.Filename);
        }

        private void notInstalledDrawerList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            int count = DrawerSelection().Count;
            notInstalledDrawerInstallButton.IsEnabled = count > 0;
            notInstalledDrawerInstallText.Text = count > 1 ? $"Install {count} Mods" : "Install";
        }

        private void notInstalledDrawerList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            int count = DrawerSelection().Count;
            notInstalledDrawerInstallMenuItem.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            notInstalledDrawerInstallMenuItem.Header = count > 1 ? $"Install {count} Mods" : "Install";
            notInstalledDrawerInstallApplyMenuItem.Visibility = notInstalledDrawerInstallMenuItem.Visibility;
            notInstalledDrawerInstallApplyMenuItem.Header = InstallApplyHeader(count);
            notInstalledDrawerShowMenuItem.Visibility = count == 1 ? Visibility.Visible : Visibility.Collapsed;
            SetDeleteMenuItem(notInstalledDrawerDeleteMenuItem, count);
            notInstalledDrawerDeleteSeparator.Visibility = notInstalledDrawerDeleteMenuItem.Visibility;
        }

        private void notInstalledDrawerFilter_TextChanged(object sender, TextChangedEventArgs e)
        {
            string text = notInstalledDrawerFilter.Text;
            notInstalledDrawerList.Items.Filter = text == "" ? null : new Predicate<object>(item => item is NotInstalledMod mod && (mod.IsPlaceholder
                || mod.ModDetails.Title.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                || mod.Filename.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        #endregion

        private void availableModsInstallMenuItem_Click(object sender, RoutedEventArgs e) => InstallNotInstalled(SelectedNotInstalled());

        private void availableModsInstallApplyMenuItem_Click(object sender, RoutedEventArgs e) => InstallAndApply(SelectedNotInstalled(), SelectedInstalled());

        private void ReadInputFoldersAgain()
        {
            inputSources = null;
            StartInputModScan();
        }

        // after Options: changed folders are read again; a new order or duplicates choice only needs the list rebuilt
        private void InputFoldersChanged(string before)
        {
            HashSet<string> old = new HashSet<string>(InputMods.Folders(before), StringComparer.OrdinalIgnoreCase);
            if (!old.SetEquals(InputFolders))
                ReadInputFoldersAgain();
            else
                UpdateNotInstalled();
            ApplyKeepDrawerOpen();
        }

    }
}
