using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Managers;
using Frosty.Core.Windows;
using FrostyEditor.Docking;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace FrostyEditor.Windows
{
    // [Fork] what Find Anything goes through: open tabs, everything in the menus and the toolbar, options, panels, guides, projects, folders and assets
    public partial class MainWindow
    {
        private const string RecentFindsKey = "FindAnythingRecent";
        private const int MostRecentFinds = 6;
        private static readonly string[] OftenUsed = { "Bundle Editor", "Scenery Editor", "Export to Mod", "Batch Export...", "Options" };
        private static List<OptionsWindow.Setting> allSettings;

        private void OpenFind(Window from)
        {
            CommitTyped();
            FindGroup tabs = new FindGroup("Open tabs", 4);
            tabs.Rows.AddRange(new[] { HomeTab }.Concat(OpenTabs).Select(RowOf));
            FindGroup commands = new FindGroup("Commands", 7);
            commands.Rows.AddRange(FindCommands());
            FindGroup options = new FindGroup("Options", 5);
            allSettings = allSettings ?? OptionsWindow.ListSettings();
            options.Rows.AddRange(allSettings.Select(setting => new FindRow
            {
                Text = setting.Name, Note = "Options > " + setting.Page + (setting.Group == setting.Page ? "" : " > " + setting.Group), More = setting.About, Tip = setting.About, Icon = "settings", Key = "option:" + setting.Page + "/" + setting.Name, Run = () => ShowOptions(setting)
            }));
            FindGroup panels = new FindGroup("Panels", 4);
            panels.Rows.AddRange(docks.Pieces.Where(piece => !piece.IsDocuments).Select(piece => new FindRow
            {
                Text = piece.Title, Note = docks.IsOpen(piece.Id) ? "Panel, open" : "Panel", More = piece.About, Tip = piece.About, Icon = piece.Picture == null ? piece.Kind : null, Picture = piece.Picture, Key = "panel:" + piece.Id,
                Run = () => ShowPanel(piece.Id)
            }));
            FindGroup views = new FindGroup("View modes", 4);
            views.Rows.AddRange(((TabControl.SelectedItem as FrostyTabItem)?.Content as FrostyAssetEditor)?.GetViewModes().Select(mode => new FindRow
            {
                Text = mode.Key, Note = "View mode of the open mesh", Icon = "lightbulb", Run = mode.Value
            }) ?? new FindRow[0]);
            FindGroup guides = new FindGroup("Guides", 7);
            guides.Rows.AddRange(MenuRows(guidesMenuItem.Items, "Guide", "book-open"));
            guides.Rows.AddRange(MenuRows(toursMenuItem.Items, "Guided tour", "compass"));
            FindGroup projects = new FindGroup("Recent projects", 4);
            projects.Rows.AddRange(m_recentProjects.Zip(recentProjectsMenuItem.Items.OfType<MenuItem>(), (path, item) => new FindRow
            {
                Text = Path.GetFileName(path), Note = Path.GetDirectoryName(path), More = "Recent project", Tip = path, Icon = "history", Run = () => Press(item)
            }));

            List<FindGroup> groups = new List<FindGroup> { tabs, commands, options, panels, views, guides, projects };
            IEnumerable<AssetEntry> files = (legacyExplorer.ItemsSource as IEnumerable<AssetEntry>) ?? new AssetEntry[0];
            FindWindow window = new FindWindow
            {
                Owner = from, Groups = groups, Usual = FindUsual(groups, tabs), Picked = KeepFind, RowsOf = FindRowsOf,
                Finder = new AssetFinder(App.AssetManager.EnumerateEbx(), files, dataExplorer.FolderPaths)
            };
            window.Show();
        }

        // before anything is typed: what was picked and typed here last, the other tabs, and until there is enough of that what most people need
        private List<FindGroup> FindUsual(List<FindGroup> groups, FindGroup tabs)
        {
            Dictionary<string, FindRow> known = groups.SelectMany(group => group.Rows).Where(row => row.Key != null).GroupBy(row => row.Key).ToDictionary(same => same.Key, same => same.First());
            FindGroup recent = new FindGroup("Recent", MostRecentFinds);
            AssetEntry opened = GetOpenedAssetEntry();
            foreach (string key in RecentFinds)
            {
                if (known.TryGetValue(key, out FindRow row) || ((row = AssetRowOf(key)) != null && (row.Entry == null || row.Entry != opened)))
                    recent.Rows.Add(row);
            }

            FindGroup others = new FindGroup(tabs.Name, 5);
            others.Rows.AddRange(tabs.Rows.Where((row, i) => TabControl.Items[i] != TabControl.SelectedItem && !recent.Rows.Take(MostRecentFinds).Any(other => other.Entry != null && other.Tip == row.Tip)));
            FindGroup often = new FindGroup("Often used", OftenUsed.Length);
            if (recent.Rows.Count < 4)
                often.Rows.AddRange(OftenUsed.Select(text => groups.SelectMany(group => group.Rows).FirstOrDefault(row => row.Text == text)).Where(row => row != null && !recent.Rows.Contains(row)));
            FindGroup searches = new FindGroup("Last searches", 4);
            searches.Rows.AddRange(LastSearches.Of(FindWindow.SearchPlace).Select(text => new FindRow { Text = text, Icon = "search", Search = text }));
            return new List<FindGroup> { recent, searches, others, often };
        }

        private static List<string> RecentFinds => Config.Get(RecentFindsKey, "", ConfigScope.Game).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();

        private static void KeepFind(FindRow row)
        {
            if (row.Key == null)
                return;
            Config.Add(RecentFindsKey, string.Join("|", new[] { row.Key }.Concat(RecentFinds.Where(key => key != row.Key)).Take(2 * MostRecentFinds)), ConfigScope.Game);
        }

        private FindRow AssetRowOf(string key)
        {
            if (key.StartsWith("asset:"))
                return App.AssetManager.GetEbxEntry(key.Substring(6)) is EbxAssetEntry entry ? RowOf(entry) : null;
            return key.StartsWith("folder:") ? RowOf(key.Substring(7)) : null;
        }

        private FindRow RowOf(AssetEntry entry) => FindRow.Of(entry, () => OpenAsset(entry, entry is EbxAssetEntry), () => LocateAsset(entry));

        private FindRow RowOf(string folder)
        {
            int name = folder.LastIndexOf('/');
            void Open()
            {
                ShowExplorer(dataExplorer);
                WhenShown(() => dataExplorer.ShowFolder(folder));
            }
            return new FindRow { Text = folder.Substring(name + 1), Note = folder.Substring(0, name).TrimStart('/'), Keys = "Folder", Icon = AssetKind.Folder.Icon, Color = AssetKind.Folder.Color, Key = "folder:" + folder, Run = Open };
        }

        private FindRow RowOf(FrostyTabItem tab)
        {
            FindRow row = new FindRow { Note = "Tab", Run = () => ShowTab(tab) };
            if ((tab.Content as FrostyAssetEditor)?.AssetEntry is AssetEntry entry)
            {
                AssetKind.Kind kind = AssetKind.Of(entry.Type);
                row.Text = entry.Filename;
                row.Icon = kind.Icon;
                row.Color = kind.Color;
                row.Tip = entry.Name;
                row.Locate = () => LocateAsset(entry);
            }
            else
            {
                row.Text = tab.Header as string ?? "";
                row.Icon = tab == HomeTab ? "home" : AssetKind.IconOfTool(row.Text) ?? "panel-top";
            }
            return row;
        }

        private void ShowTab(FrostyTabItem tab)
        {
            if (!TabControl.Items.Contains(tab))
                return;
            tab.Visibility = Visibility.Visible;
            tab.IsSelected = true;
        }

        private void ShowPanel(string id)
        {
            if (id == "cb")
                ShowBrowser();
            else
                docks.Show(id);
        }

        private void WhenShown(Action action) => Dispatcher.BeginInvoke(DispatcherPriority.Input, action);

        private IEnumerable<FindRow> FindRowsOf(AssetFinder.Result found, string text)
        {
            if (found.AssetCount > 0)
                yield return FindRow.Title(string.Format("Assets ({0:N0})", found.AssetCount));
            foreach (AssetEntry entry in found.Assets)
                yield return RowOf(entry);
            if (found.AssetCount > 1)
                yield return new FindRow { Text = string.Format("Show all {0:N0} in the Content Browser", found.AssetCount), Icon = "folder-search", Run = () => SearchIn(dataExplorer, text) };

            if (found.Folders.Count > 0)
                yield return FindRow.Title("Folders");
            foreach (string folder in found.Folders)
                yield return RowOf(folder);

            if (found.FileCount > 0)
                yield return FindRow.Title(string.Format("Legacy files ({0:N0})", found.FileCount));
            foreach (AssetEntry entry in found.Files)
                yield return RowOf(entry);
            if (found.FileCount > found.Files.Count)
                yield return new FindRow { Text = string.Format("Show all {0:N0} in the Legacy Explorer", found.FileCount), Icon = "folder-search", Run = () => SearchIn(legacyExplorer, text) };
        }

        private void SearchIn(FrostyDataExplorer explorer, string text)
        {
            ShowExplorer(explorer);
            WhenShown(() => explorer.SearchAll(text));
        }

        #region -- Commands --

        private IEnumerable<FindRow> FindCommands()
        {
            List<FindRow> found = new List<FindRow>();
            void Add(string text, string note, string icon, Action action, string keys = "", bool isEnabled = true, string more = "")
            {
                if (isEnabled)
                    found.Add(new FindRow { Text = text, Note = note, Icon = icon, Keys = keys, More = more, Key = "command:" + text, Run = action });
            }

            Add("Launch", "Toolbar", "play", () => launchButton_Click(this, new RoutedEventArgs()), "F5", LaunchButton.IsEnabled, "Start the game, play, test");
            AddAssetCommands(found, Add);

            Add("Undo", ProjectHistory.Current.NextUndo?.Text, "undo-2", Undo, "Ctrl+Z", ProjectHistory.Current.NextUndo != null, "Take back");
            Add("Redo", ProjectHistory.Current.NextRedo?.Text, "redo-2", Redo, "Ctrl+Y", ProjectHistory.Current.NextRedo != null);
            Add("Undo History", "Edit", "history", () => docks.Show("history"));

            FrostyTabItem front = TabControl.SelectedItem as FrostyTabItem;
            Add("Close This Tab", "Tabs", "x", () => CloseTabs(tab => tab == front), "Ctrl+W", front != null && front != HomeTab);
            Add("Close Other Tabs", "Tabs", "x", () => CloseTabs(tab => tab != front), "", OpenTabs.Any(tab => tab != front));
            Add("Close Unchanged Tabs", "Tabs", "x", () => CloseTabs(IsUnchangedAsset), "", OpenTabs.Any(IsUnchangedAsset));
            Add("Reopen Closed Tab", "Tabs", "rotate-ccw", ReopenClosedTab, "Ctrl+Shift+T", closedTabs.Any(IsStillThere));

            foreach (ToolbarItem item in EditorToolbarItems.ItemsSource as IEnumerable<ToolbarItem> ?? new ToolbarItem[0])
                found.Add(new FindRow { Text = item.Text, Note = "Toolbar", Picture = item.Icon, Tip = item.ToolTip, More = item.ToolTip ?? "", Key = "command:" + item.Text, Run = () => item.Command.Execute(null) });

            foreach (MenuItem top in menu.Items.OfType<MenuItem>().Where(item => !unrealMenuItems.Contains(item) && item.Visibility == Visibility.Visible))
                found.AddRange(MenuRows(top.Items, top.Header as string, null));

            List<object> arrange = new List<object>();
            AddLayoutEntries(arrange);
            found.AddRange(MenuRows(arrange, "Window", "layout-template"));
            return found.Where(row => !string.IsNullOrEmpty(row.Text));
        }

        // the buttons of the open asset, or the Asset menu for the one picked in the Content Browser
        private void AddAssetCommands(List<FindRow> found, Action<string, string, string, Action, string, bool, string> add)
        {
            AssetEntry opened = GetOpenedAssetEntry(), entry = opened ?? dataExplorer.SelectedAsset;
            if (entry == null)
                return;

            string[] fromToolbar = { "Import...", "Export...", "Revert", "Duplicate", "Show in Content Browser" };
            if (opened != null)
            {
                add("Import...", entry.Filename, "download", () => Press(ui.ImportButton), "", ui.ImportButton.IsEnabled, "");
                add("Export...", entry.Filename, "upload", () => Press(ui.ExportButton), "", ui.ExportButton.IsEnabled, "");
                add("Revert", entry.Filename, "rotate-ccw", () => Press(ui.RevertButton), "", ui.RevertButton.IsEnabled, "Undo changes, original");
                add("Duplicate", entry.Filename, "copy-plus", () => Press(ui.DuplicateButton), "", ui.DuplicateButton.IsEnabled, "Copy under a new name");
                add("View Instances", entry.Filename, "list-tree", () => Press(ui.InstancesButton), "", ui.InstancesButton.IsEnabled, "");
                add("Show in Content Browser", entry.Filename, "locate", () => LocateAsset(entry), "", true, "Find, locate");
                List<AssetEntry> one = new List<AssetEntry> { entry };
                bool isBookmarked = FindBookmarks(entry).Any();
                add("Add Bookmark", entry.Filename, "bookmark-plus", () => AddBookmarks(one), "", !isBookmarked, "");
                add("Remove Bookmark", entry.Filename, "bookmark", () => RemoveBookmarks(one), "", isBookmarked, "");
                add("Compare", entry.Filename, "columns-2", () => ((TabControl.SelectedItem as FrostyTabItem)?.Content as FrostyAssetEditor)?.StartCompare(), "", CanCompare(entry), "With the game's version");
                foreach (ToolbarItem item in ui.AssetToolItems.ItemsSource as IEnumerable<ToolbarItem> ?? new ToolbarItem[0])
                {
                    if (item.IsEnabled)
                        found.Add(new FindRow { Text = item.Text, Note = entry.Filename, Picture = item.Icon, Tip = item.ToolTip, Key = "command:" + item.Text, Run = () => item.Command.Execute(null) });
                }
            }
            if (!(entry is EbxAssetEntry ebx))
                return;
            MenuItem list = new MenuItem();
            AddAssetEntries(list.Items, ebx);
            List<FindRow> rows = MenuRows(list.Items, entry.Filename, null).Where(row => opened == null || !(fromToolbar.Contains(row.Text) || row.Text == "Open" || row.Text.EndsWith("Bookmark"))).ToList();
            // these two are for what is picked in the Content Browser
            List<AssetEntry> picked = dataExplorer.GetSelectedListAssets();
            foreach (FindRow row in rows.Where(row => row.Text == "Export Selected..." || row.Text == "Export With Textures..."))
                row.Note = picked.Count == 1 ? picked[0].Filename : picked.Count.ToString("N0") + " picked assets";
            found.AddRange(rows);
        }

        private static bool CanCompare(AssetEntry entry) => App.PluginManager.GetAssetDefinition(entry.Type)?.CanCompare(entry) == true;

        private IEnumerable<FindRow> MenuRows(System.Collections.IEnumerable items, string path, string usualIcon)
        {
            string part = path;
            foreach (MenuItem item in items.OfType<MenuItem>())
            {
                if (!(item.Header is string text) || item.Visibility != Visibility.Visible || !item.IsEnabled || item == guidesMenuItem || item == toursMenuItem || item == recentProjectsMenuItem || text == "Delete a Saved Layout")
                    continue;
                if (!item.IsHitTestVisible)
                {
                    // the title of the entries below it
                    part = text;
                    continue;
                }
                if (item.Items.Count > 0)
                {
                    foreach (FindRow row in MenuRows(item.Items, part + " > " + text, (item.Icon as FrostyLineIcon)?.Kind ?? usualIcon))
                        yield return row;
                    continue;
                }
                if (item.Command != null && !item.Command.CanExecute(item.CommandParameter))
                    continue;

                string icon = (item.Icon as FrostyLineIcon)?.Kind;
                bool isPicked = item.IsChecked || icon == "check";
                ImageSource picture = (item.Icon as Image)?.Source;
                yield return new FindRow
                {
                    Text = text, Note = part, Keys = isPicked ? "in use" : item.InputGestureText.Replace(" + ", "+"), Tip = item.ToolTip as string, More = item.ToolTip as string ?? "",
                    Icon = picture != null ? null : (icon == null || icon == "check" ? usualIcon ?? "app-window" : icon), Picture = picture, Key = "command:" + part + "/" + text, Run = () => Press(item)
                };
            }
        }

        private void Press(MenuItem item)
        {
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
            object parameter = item == ExportModMenuItem ? this : item.CommandParameter;
            if (item.Command?.CanExecute(parameter) == true)
                item.Command.Execute(parameter);
        }

        private static void Press(Button button)
        {
            if (button.IsEnabled)
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
        }

        #endregion
    }
}
