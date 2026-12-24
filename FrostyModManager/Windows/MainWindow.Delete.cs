using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Mod;
using Frosty.Core.Windows;
using FrostySdk;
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
using System.Windows.Interop;

namespace FrostyModManager
{
    // [Fork] Delete Everywhere, and the right-click Disable, Uninstall and Delete Everywhere items
    public partial class MainWindow
    {
        private const string DeleteTitle = "Delete Everywhere";
        // these two boxes are turned off for every game at once
        private const string AllGames = "all";

        private Task inputScanTask;
        private bool deletingMods;
        private bool conflictsSkipped;

        private static void SetDeleteMenuItem(MenuItem item, int count)
        {
            item.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            item.Header = count > 1 ? $"Delete {count} Mods Everywhere..." : "Delete Everywhere...";
            item.ToolTip = $"Delete it from Frosty, from every pack and from your input folders. The files go to the {RecycleBin.Name}. Asks first.";
        }

        // a pack keeps the old object after its mod is installed again, so mods are compared by file
        private static bool SameModFile(IFrostyMod a, IFrostyMod b)
        {
            return a == b || (HasModFile(a) && HasModFile(b) && string.Equals(Path.GetFullPath(a.Path), Path.GetFullPath(b.Path), StringComparison.OrdinalIgnoreCase));
        }

        private List<IFrostyMod> SelectedAppliedMods()
        {
            return appliedModsList.SelectedItems.OfType<FrostyAppliedMod>().Where(applied => applied.Mod != null)
                .Select(applied => availableMods.FirstOrDefault(mod => SameModFile(mod, applied.Mod)) ?? applied.Mod).Distinct().ToList();
        }

        private void availableModsDeleteMenuItem_Click(object sender, RoutedEventArgs e)
            => DeleteEverywhere(availableModsList.SelectedItems.OfType<IFrostyMod>().Distinct().ToList(), SelectedNotInstalled());

        private void appliedModsDeleteMenuItem_Click(object sender, RoutedEventArgs e) => DeleteEverywhere(SelectedAppliedMods(), new List<NotInstalledMod>());

        private void notInstalledDrawerDelete_Click(object sender, RoutedEventArgs e) => DeleteEverywhere(new List<IFrostyMod>(), DrawerSelection());

        private void appliedModsUninstallMenuItem_Click(object sender, RoutedEventArgs e) => AskUninstallMods(SelectedAppliedMods().Where(availableMods.Contains).ToList());

        // enables them when all of them are off
        private void appliedModsDisableMenuItem_Click(object sender, RoutedEventArgs e)
        {
            List<FrostyAppliedMod> mods = appliedModsList.SelectedItems.OfType<FrostyAppliedMod>().Where(applied => applied.IsFound).ToList();
            bool enable = !mods.Any(applied => applied.IsEnabled);
            foreach (FrostyAppliedMod applied in mods)
                applied.IsEnabled = enable;
            selectedPack.Refresh();
            appliedModsList.Items.Refresh();
        }

        private void DeleteEverywhere(List<IFrostyMod> installed, List<NotInstalledMod> notInstalled)
        {
            if (deletingMods || installed.Count + notInstalled.Count == 0)
                return;

            deletingMods = true;
            try
            {
                DeleteEverywhereSteps(installed, notInstalled);
            }
            catch (Exception ex)
            {
                App.Logger.LogError("Delete Everywhere stopped: {0}", ex.ToString());
                FrostyMessageBox.Show($"Delete Everywhere stopped:\r\n{ex.Message}", DeleteTitle);
            }
            finally
            {
                deletingMods = false;
                if (inputSources == null)
                    StartInputModScan();
                if (conflictsSkipped)
                {
                    conflictsSkipped = false;
                    if (tabControl.SelectedItem.Equals(conflictsTabItem))
                        UpdateConflicts();
                }
            }
        }

        private void DeleteEverywhereSteps(List<IFrostyMod> installed, List<NotInstalledMod> notInstalled)
        {
            List<ModDelete.Target> targets = FindEveryCopy(installed, notInstalled, out List<string> missingFolders);
            if (targets == null)
                return;

            if (targets.All(target => target.Files.Count == 0))
            {
                LogDelete(targets);
                DeleteModsWindow.Report(this, targets, missingFolders, false).ShowDialog();
                return;
            }
            if (!ConfirmDelete(targets, missingFolders))
                return;

            IntPtr owner = new WindowInteropHelper(this).Handle;
            BackupTools.ShowTask(DeleteTitle, "", (task) =>
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    task.Update(targets[i].Title, i * 100.0 / targets.Count);
                    DeleteTarget(targets[i], owner);
                }
            });

            AfterDelete(targets);
            LogDelete(targets);
            if (GameWarnings.IsTurnedOff(GameWarnings.DeleteReport, AllGames))
                return;
            DeleteModsWindow report = DeleteModsWindow.Report(this, targets, missingFolders, true);
            report.ShowDialog();
            if (report.DontShowAgain)
                GameWarnings.TurnOff(GameWarnings.DeleteReport, AllGames);
        }

        // reads the input folders again first, so nothing is decided from an old list; null when cancelled or failed
        private List<ModDelete.Target> FindEveryCopy(List<IFrostyMod> installed, List<NotInstalledMod> notInstalled, out List<string> missingFolders)
        {
            List<string> folders = InputFolders;
            List<IFrostyMod> available = availableMods.ToList();
            List<string> modsFolders = GameModsFolders();
            string skip = Path.GetFullPath(modsDir.FullName).TrimEnd('\\', '/');
            string originals = DaiOriginalsDir;
            bool withCollectionMods = Config.Get<bool>("DeleteCollectionMods", true);
            HashSet<string> ownMods = OwnMods();

            // the running scan holds files open
            inputScanCancel?.Cancel();
            Task scan = inputScanTask;

            List<InputMods.ModSource> sources = null;
            List<ModDelete.Target> targets = null;
            List<string> missing = new List<string>();
            Exception error = null;
            using (CancellationTokenSource cancel = new CancellationTokenSource())
            {
                BackupTools.ShowTask(DeleteTitle, "Looking for every copy", (task) =>
                {
                    try
                    {
                        scan?.Wait();
                        missing.AddRange(folders.Where(folder => !Directory.Exists(folder)));
                        sources = folders.Count == 0 ? new List<InputMods.ModSource>() : InputMods.Scan(folders, skip, cancel.Token);
                        cancel.Token.ThrowIfCancellationRequested();
                        targets = new ModDelete.Planner(available, sources, modsFolders, originals, withCollectionMods, ownMods, cancel.Token).Plan(installed, notInstalled);
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (Exception ex)
                    {
                        error = ex;
                    }
                }, cancel.Cancel);
            }

            missingFolders = missing;
            if (folders.Count > 0 && sources != null)
            {
                inputSources = sources;
                lastInputScan = DateTime.Now;
            }
            if (error != null)
            {
                App.Logger.LogError("Delete Everywhere could not look for the copies: {0}", error.ToString());
                FrostyMessageBox.Show($"Frosty couldn't look for every copy, so nothing was deleted:\r\n{error.Message}", DeleteTitle);
                return null;
            }
            return targets;
        }

        private List<string> GameModsFolders()
        {
            List<string> folders = new List<string> { Path.GetFullPath(modsDir.FullName) };
            foreach (string root in new[] { modsDir.Parent?.FullName, Path.GetFullPath("Mods") }.Where(Directory.Exists))
                folders.AddRange(Directory.GetDirectories(root).Where(folder => ProfilesLibrary.HasProfile(Path.GetFileName(folder)) || Config.GameProfiles.Contains(Path.GetFileName(folder), StringComparer.OrdinalIgnoreCase)));
            return folders.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private bool ConfirmDelete(List<ModDelete.Target> targets, List<string> missingFolders)
        {
            if (GameWarnings.IsTurnedOff(GameWarnings.DeleteEverywhere, AllGames))
                return true;

            DeleteModsWindow warning = DeleteModsWindow.Warning(this, targets, target => packs.Where(pack => pack.AppliedMods.Any(applied => IsApplied(applied, target))).Select(pack => pack.Name).ToList(), missingFolders);
            warning.ShowDialog();
            if (warning.Answer == DeleteModsWindow.Choice.No)
                return false;

            if (warning.Answer == DeleteModsWindow.Choice.BackUpFirst)
            {
                SaveColumnWidths();
                Config.Save();
                List<string> leftOut = BackupTools.BackUp(true, targets.SelectMany(target => target.Files).Where(file => file.Modified != DateTime.MinValue).Select(file => file.Path).ToList());
                if (leftOut == null || leftOut.Count > 0)
                {
                    FrostyMessageBox.Show(leftOut == null ? "No backup was saved, so nothing was deleted." : "The backup had to leave files out, so nothing was deleted.", DeleteTitle);
                    return false;
                }
            }

            if (warning.DontShowAgain)
                GameWarnings.TurnOff(GameWarnings.DeleteEverywhere, AllGames);
            return true;
        }

        // a pack can also list the mod by file name only, as missing or uninstalled since
        private static bool IsApplied(FrostyAppliedMod applied, ModDelete.Target target)
        {
            if (target.Files.Count == 0 && target.PackMods.Count == 0)
                return false;
            if (applied.Mod != null && (target.PackMods.Any(mod => SameModFile(mod, applied.Mod)) || File.Exists(applied.Mod.Path)))
                return target.PackMods.Any(mod => SameModFile(mod, applied.Mod));
            string name = applied.Mod?.Filename ?? applied.BackupFileName;
            return !applied.IsSeparator && name != null && (string.Equals(name, target.FileName, StringComparison.OrdinalIgnoreCase) || target.CopyNames.Contains(name));
        }

        private void DeleteTarget(ModDelete.Target target, IntPtr owner)
        {
            Dictionary<FrostyPack, List<FrostyAppliedMod>> before = null;
            Action takeOut = () => Dispatcher.Invoke(() =>
            {
                before = packs.ToDictionary(pack => pack, pack => pack.AppliedMods.ToList());
                foreach (FrostyPack pack in packs.Where(pack => pack.AppliedMods.RemoveAll(applied => IsApplied(applied, target)) > 0).ToList())
                    PackChanged(pack);
            });
            Action putBack = () => Dispatcher.Invoke(() =>
            {
                List<FrostyPack> changed = packs.Where(pack => before != null && before[pack].Count != pack.AppliedMods.Count).ToList();
                foreach (FrostyPack pack in changed)
                {
                    pack.AppliedMods.Clear();
                    pack.AppliedMods.AddRange(before[pack]);
                }
                foreach (FrostyPack pack in changed)
                {
                    try
                    {
                        PackChanged(pack);
                    }
                    catch (Exception ex)
                    {
                        App.Logger.LogError("Pack {0} could not be saved: {1}", pack.Name, ex.Message);
                    }
                }
            });
            Func<string, bool> stillUsed = path =>
            {
                lock (availableMods)
                    return ModFilesInUse(availableMods.Where(mod => mod != target.Mod)).Contains(path);
            };
            Action gone = () => Dispatcher.Invoke(() =>
            {
                target.Removed = true;
                if (target.Mod == null)
                    return;
                lock (availableMods)
                    availableMods.Remove(target.Mod);
                RefreshFilter();
            });

            try
            {
                ModDelete.Run(target, path => RecycleBin.Send(path, owner), stillUsed, takeOut, putBack, gone);
            }
            catch (Exception ex)
            {
                App.Logger.LogError("Delete Everywhere could not finish {0}: {1}", target.Title, ex.ToString());
                try
                {
                    if (target.Deleted.Count == 0)
                        putBack();
                    else
                        gone();
                }
                catch (Exception second)
                {
                    App.Logger.LogError("Delete Everywhere could not update the mod list: {0}", second.ToString());
                }
                foreach (ModDelete.PlannedFile file in target.Files.Except(target.Deleted).Where(file => File.Exists(file.Path)))
                    target.Keep(file.Path, "something went wrong: " + ex.Message);
            }
        }

        private void PackChanged(FrostyPack pack)
        {
            if (pack == selectedPack)
                appliedModsList.Items.Refresh();
            pack.Refresh();
        }

        private void AfterDelete(List<ModDelete.Target> targets)
        {
            HashSet<string> gone = new HashSet<string>(targets.SelectMany(target => target.Deleted).Select(file => file.Path), StringComparer.OrdinalIgnoreCase);
            inputSources?.RemoveAll(source => gone.Contains(source.Path));

            ListCollectionMods(targets.Where(target => target.Removed && target.Mod != null).Select(target => target.Mod));
            ForgetOwnMods(targets.SelectMany(target => target.Deleted).Where(file => file.InModsFolder).Select(file => file.Path));

            availableModsList.SelectedItem = null;
            CollectionViewSource.GetDefaultView(availableModsList.ItemsSource).Refresh();
            RefreshFilter();
            RefreshV2Categories();
            appliedModsList.Items.Refresh();
            updateAppliedModButtons();
            ClearNewMods(targets.Where(target => target.Removed && target.Mod != null).Select(target => target.Mod));
            UpdateNotInstalled();
        }

        private static void LogDelete(List<ModDelete.Target> targets)
        {
            foreach (ModDelete.Target target in targets)
            {
                foreach (ModDelete.PlannedFile file in target.Deleted)
                    App.Logger.Log("Delete Everywhere: {0}: deleted {1}{2}", target.Title, file.Path, file.Note == null ? "" : $" ({file.Note})");
                foreach (ModDelete.KeptFile file in target.Kept)
                    App.Logger.LogWarning("Delete Everywhere: {0}: not deleted {1}: {2}", target.Title, file.Path, file.Reason);
            }
        }

        // [Fork] a legacy .fbmod without its .archive can never work, so offer to send the download to the Recycle Bin
        private void OfferDeleteMissingArchive(List<string> files)
        {
            List<string> skipped = GameModsFolders().Append(Path.GetFullPath("temp")).Select(folder => folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar).ToList();
            files = files.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(file => !skipped.Any(folder => file.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) && File.Exists(file))
                .ToList();
            if (files.Count == 0)
                return;

            const int listed = 15;
            bool one = files.Count == 1;
            string names = string.Join("\r\n", files.Take(listed).Select(Path.GetFileName)) + (files.Count > listed ? $"\r\n...and {files.Count - listed} more" : "");
            string text = (one ? "This file couldn't be installed because" : $"These {files.Count} files couldn't be installed because")
                + " the .archive file each mod needs is missing. A mod can't work without it, so it has to be downloaded again.\r\n\r\n"
                + names + "\r\n\r\n"
                + $"Move {(one ? "it" : "them")} to the {RecycleBin.Name}? A .zip, .7z or .rar is only listed when nothing in it could be installed, and then the whole file is moved. Nothing in Frosty's Mods folder is touched.\r\n\r\n{RecycleBin.Warning}";
            if (FrostyMessageBox.Show(text, MissingArchiveTitle, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;

            IntPtr owner = new WindowInteropHelper(this).Handle;
            List<string> kept = new List<string>();
            HashSet<string> moved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // the running scan holds files open
            inputScanCancel?.Cancel();
            Task scan = inputScanTask;
            BackupTools.ShowTask("Moving Mods to the " + RecycleBin.Name, "", (task) =>
            {
                try
                {
                    scan?.Wait();
                }
                catch (AggregateException)
                {
                }
                for (int i = 0; i < files.Count; i++)
                {
                    task.Update(Path.GetFileName(files[i]), i * 100.0 / files.Count);
                    string problem = RecycleBin.Send(files[i], owner);
                    if (problem == null)
                    {
                        moved.Add(files[i]);
                        App.Logger.Log("Moved {0} to the {1}: its .archive file is missing", files[i], RecycleBin.Name);
                    }
                    else
                    {
                        kept.Add(Path.GetFileName(files[i]) + ": " + problem);
                        App.Logger.LogWarning("Could not move {0} to the {1}: {2}", files[i], RecycleBin.Name, problem);
                    }
                }
            });

            inputSources?.RemoveAll(source => moved.Contains(source.Path));
            if (moved.Count > 0 && inputSources != null)
                StartInputModScan();

            if (kept.Count > 0)
            {
                string notMoved = string.Join("\r\n", kept.Take(listed)) + (kept.Count > listed ? $"\r\n...and {kept.Count - listed} more (see the log)" : "");
                FrostyMessageBox.Show((kept.Count == 1 ? "This file was not moved:" : $"These {kept.Count} files were not moved:") + "\r\n\r\n" + notMoved, MissingArchiveTitle);
            }
        }

        private const string MissingArchiveTitle = "Mods Missing Their .archive File";

        // all a download may hold for it to be offered; an .FBMOD in another case is never installed, so it counts as other content
        private static bool OnlyModOrNote(string extension)
            => extension == ".fbmod" || new[] { ".archive", ".txt", ".md", ".rtf", ".pdf", ".url", ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp" }.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }
}
