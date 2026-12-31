using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Managers;
using Frosty.Core.Windows;
using FrostyEditor.Docking;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace FrostyEditor.Windows
{
    // [Fork] the panel with everything the project changes, and Revert
    public partial class MainWindow
    {
        private const int MostNames = 10;

        private ChangesPanel changesPanel;
        private bool isCounting, countsAgain;
        private int missedCounts;
        private HashSet<AssetEntry> changedBefore = new HashSet<AssetEntry>();

        private void AddChangesPanel()
        {
            changesPanel = new ChangesPanel { Open = OpenChange, Compare = row => CompareAsset(row.Shown), Revert = RevertAssets, Browse = BrowseChanges, FillMenu = FillChangeMenu };
            ViewList.OnMiddleClick(changesPanel.List, row =>
            {
                if (AssetToOpen((ChangeRow)row) is AssetEntry entry)
                    OpenInNewTab(entry);
            });
            changesPanel.IsVisibleChanged += (s, e) =>
            {
                if (((UIElement)s).IsVisible)
                    RefreshChanges(true);
            };
            docks.Add(new DockPiece("changes", "My Changes", "list-checks", "Everything your project changes, with the game's version one click away") { Content = changesPanel, Neighbor = "refs", FloatSize = new Size(900, 620) });
        }

        private void ToggleChanges()
        {
            if (docks.IsSeen("changes"))
                docks.StepBack("changes");
            else
                docks.Show("changes");
        }

        private void BrowseChanges()
        {
            if (!dataExplorer.ShowOnlyModified)
                dataExplorer.ToggleChanged();
            ShowBrowser();
        }

        // every file of the game is looked at, which on this thread would stop a moving 3D view for a moment
        private async void RefreshChanges(bool isNeeded = false)
        {
            if (App.AssetManager == null)
                return;
            if (isCounting)
            {
                countsAgain |= isNeeded;
                return;
            }
            isCounting = true;
            ChangesPanel panel = changesPanel?.IsVisible == true ? changesPanel : null;
            List<AssetEntry> assets = null, others = null;
            List<ProjectChange> changes = null;
            bool isDirty = false;
            int files = 0;
            try
            {
                await Task.Run(() =>
                {
                    assets = App.AssetManager.EnumerateEbx().Where(entry => entry.IsModified).ToList<AssetEntry>();
                    // the files of a changed asset don't count again
                    others = ProjectChange.FindOthers(assets);
                    files = ProjectChange.Count(others);
                    isDirty = m_project.IsDirty;
                    if (panel != null)
                        changes = ProjectChange.Gather(assets.Concat(others));
                });
            }
            catch (Exception e)
            {
                // something changed meanwhile, the next look gets it
                if (++missedCounts == 5)
                    FrostySdk.DiagnosticLog.Detail("My Changes: " + e);
                return;
            }
            finally
            {
                isCounting = false;
                if (countsAgain)
                {
                    countsAgain = false;
                    RefreshChanges();
                }
            }
            missedCounts = 0;
            if (!unreal)
                return;

            ui.ChangedText.Text = $"{assets.Count + files:N0} changed";
            ui.ChangedButton.ToolTip = "Show My Changes with everything your project changes, or go back to the tab before it"
                + (files == 0 ? "" : $"\n{files:N0} {(files == 1 ? "is a file" : "are files")} without an asset, such as texts or InitFS");
            browserSide.SetChanged((uint)assets.Count);
            ui.SavedText.Text = isDirty ? "Not saved" : "All saved";
            ui.UnsavedDot.Visibility = isDirty ? Visibility.Visible : Visibility.Collapsed;
            ui.SavedIcon.Visibility = isDirty ? Visibility.Collapsed : Visibility.Visible;
            panel?.Fill(changes);

            // the browser shows only what is changed, so another changed asset belongs there too
            if (!changedBefore.SetEquals(assets))
            {
                changedBefore = new HashSet<AssetEntry>(assets);
                if (dataExplorer.ShowOnlyModified)
                {
                    dataExplorer.RefreshAll(true);
                    if (GetOpenedAssetEntry() is EbxAssetEntry opened)
                        dataExplorer.PickShown(opened, true);
                }
            }
        }

        private static AssetEntry AssetToOpen(ChangeRow row) => row.Shown is EbxAssetEntry ? row.Shown : row.Entry.AssetType == "legacy" ? row.Entry : null;

        private void OpenChange(ChangeRow row)
        {
            if (row.Shown is EbxAssetEntry)
                OpenAsset(row.Shown);
            else if (row.Entry.AssetType == "legacy")
            {
                OpenAsset(row.Entry, false);
                if (GetOpenedAssetEntry() != row.Entry)
                    LocateAsset(row.Entry);
            }
            else if ((row.Entry.AssetType == "fs" && OpenTool("InitFS Explorer", "InitFS Viewer"))
                || (ProjectChange.IsTexts(row.Entry) && OpenTool("Bioware Localized String Editor", "Bioware Localized String Editor"))
                || OpenTool("Chunk/Res Editor", "Chunk/Res Editor"))
                ((TabControl.SelectedItem as FrostyTabItem)?.Content as FrostyBaseEditor)?.ShowFile(row.Entry);
        }

        // a tool that is open already comes to the front. False when no plugin has it
        private bool OpenTool(string name, string title)
        {
            FrostyTabItem open = OpenTabs.FirstOrDefault(tab => tab.Header as string == title);
            if (open != null)
                open.IsSelected = true;
            else if (FindMenuItem(name) == null)
                return false;
            else
                RunMenuItem(name);
            return true;
        }

        private void CompareAsset(AssetEntry entry)
        {
            OpenAsset(entry);
            if ((TabControl.SelectedItem as FrostyTabItem)?.Content is FrostyAssetEditor editor && editor.AssetEntry == entry && !editor.IsReadOnly)
                editor.StartCompare();
        }

        private void FillChangeMenu(ItemCollection items, List<ChangeRow> rows)
        {
            if (rows.Count == 1)
            {
                ChangeRow row = rows[0];
                items.Add(Entry("Open", "external-link", () => OpenChange(row), "Enter"));
                AddNewTabEntry(items, AssetToOpen(row));
                if (row.CanCompare)
                    items.Add(Entry("Compare with the Game's Version", "columns-2", () => CompareAsset(row.Shown)));
                if (row.Shown is EbxAssetEntry && !row.Shown.IsAdded)
                    items.Add(Entry("Open Unmodified", "file-lock-2", () => OpenAsset(row.Shown, true, true)));
                if (row.Shown is EbxAssetEntry || row.Entry.AssetType == "legacy")
                    items.Add(Entry("Show in Content Browser", "locate", () => LocateAsset(row.Shown)));
                items.Add(new Separator());
            }
            items.Add(Entry(rows.Count == 1 ? "Revert..." : $"Revert {rows.Count:N0} Rows...", "rotate-ccw", () => RevertAssets(rows.SelectMany(row => row.Files).ToList())));
            items.Add(Entry(rows.Count == 1 && rows[0].Files.Count == 1 ? "Copy Path" : "Copy Paths", "clipboard", () => ChangesPanel.CopyPaths(rows), "Ctrl+C"));
        }

        private void RevertAsset(AssetEntry entry) => RevertAssets(new List<AssetEntry> { entry });

        private void RevertAssets(List<AssetEntry> entries)
        {
            entries = entries.Where(entry => entry?.IsModified == true).ToList();
            if (entries.Count == 0)
                return;
            CommitTyped();
            // what was just typed can be in more files
            if (entries.Any(ProjectChange.IsTexts))
                entries = entries.Where(entry => !ProjectChange.IsTexts(entry)).Concat(App.AssetManager.EnumerateRes().Where(entry => entry.IsModified && ProjectChange.IsTexts(entry))).ToList();
            if (unreal && !ConfirmRevert(entries))
                return;

            List<AssetEntry> assets = entries.Select(entry => ProjectChange.AssetOf(entry) ?? entry).Distinct().ToList();
            AssetEntry front = assets.FirstOrDefault(entry => entry == GetOpenedAssetEntry() && !entry.IsAdded);
            int place = front == null ? 0 : FindPlaceInFront(front);
            Action putPlacesBack = HoldPlaces();
            foreach (AssetEntry asset in assets)
                CloseAssetTab(asset);

            ProjectHistory.Name("Revert {0}");
            bool isListed = entries.Any(entry => entry.IsAdded && !(entry is ResAssetEntry || entry is ChunkAssetEntry));
            FrostyTaskWindow.Show(entries.Count == 1 ? "Reverting Asset" : "Reverting Assets", "", (task) =>
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries.Count > 1)
                        task.Update(entries[i].Name, i * 100.0 / entries.Count);
                    App.AssetManager.RevertAsset(entries[i], suppressOnModify: false);
                }
            });

            if (isListed)
            {
                if (!unreal && !dataExplorer.ShowOnlyModified)
                    dataExplorer.ShowOnlyModified = true;
                ResetItemsSources();
            }
            else
            {
                dataExplorer.RefreshItems();
                legacyExplorer.RefreshItems();
            }
            if (entries.Any(entry => !(entry is EbxAssetEntry)))
            {
                foreach (FrostyBaseEditor tool in OpenTabs.Select(tab => tab.Content).OfType<FrostyBaseEditor>().ToList())
                    tool.Reload();
            }
            RefreshTabs();
            if (front != null)
                OpenAgain(front, place, putPlacesBack);
            if (unreal)
                RefreshStatus(true);
        }

        private static bool ConfirmRevert(List<AssetEntry> entries)
        {
            const string point = "\u2022  ";
            List<string> lines = new List<string>();
            List<ProjectChange> changes = ProjectChange.Gather(entries);
            int added = entries.Count(entry => entry.IsAdded);
            if (changes.Count == 1)
            {
                lines.Add($"Revert {(entries.Count > 1 ? "all changed texts" : changes[0].Name)} to the game's version?");
                lines.Add("");
                if (added == 0)
                {
                    lines.Add("This drops your changes:");
                    lines.AddRange(changes[0].Parts.Select(part => point + char.ToUpper(part[0]) + part.Substring(1)));
                }
                else
                    lines.Add("Your project added it, so the game has no version of it and it goes away. What you made that uses it can't find it after that.");
            }
            else
            {
                lines.Add($"Revert these {changes.Count:N0} changes?");
                lines.Add("");
                lines.AddRange(changes.Take(changes.Count > MostNames + 1 ? MostNames : changes.Count).Select(change => $"{point}{change.Name}: {string.Join(", ", change.Parts)}"));
                if (changes.Count > MostNames + 1)
                    lines.Add($"and {changes.Count - MostNames:N0} more");
                if (added > 0)
                {
                    lines.Add("");
                    lines.Add(added == 1 ? "One of them is new, so it goes away. What you made that uses it can't find it after that." : $"{added:N0} of them are new, so they go away. What you made that uses them can't find them after that.");
                }
            }
            List<AssetEntry> sharing = ProjectChange.FindSharing(entries);
            if (sharing.Count > 0)
            {
                lines.Add("");
                string them = changes.Count == 1 ? "it" : "them";
                lines.Add(sharing.Count == 1 ? $"{sharing[0].Filename} shares a changed file with {them} and loses that change too."
                    : $"{sharing.Count:N0} others share a changed file with {them} and lose that change too: {string.Join(", ", sharing.Take(MostNames).Select(entry => entry.Filename))}{(sharing.Count > MostNames ? " and more" : "")}.");
            }
            if (entries.Any(entry => (entry is ResAssetEntry || entry is ChunkAssetEntry) && !ProjectChange.IsTexts(entry) && ProjectChange.AssetOf(entry) == null))
            {
                lines.Add("");
                lines.Add("A file without an asset can belong to another change of yours, so keep it if you aren't sure what it is for.");
            }
            lines.Add("");
            lines.Add("Undo (Ctrl+Z) brings it back.");
            return FrostyMessageBox.Show(string.Join("\r\n", lines), "Universal Frosty Editor", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
        }
    }
}
