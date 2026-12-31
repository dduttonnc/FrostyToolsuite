using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Frosty.Core.Controls
{
    // [Fork] the Content Browser of the Unreal layout: the same folders, search and menus, with a path to click, back and forward, and lists that go through subfolders
    public partial class FrostyDataExplorer
    {
        private const string SubfoldersKey = "ContentBrowserSubfolders";
        private const string WholeGameKey = "ContentBrowserWholeGame";
        private const string TilesKey = "ContentBrowserTiles";
        private const string TileSizeKey = "ContentBrowserTileSize";
        public const double SmallestTile = 84;
        public const double BiggestTile = 220;
        private const double UsualTile = 148;

        #region -- Properties --

        public static readonly DependencyProperty IsBrowserProperty = DependencyProperty.Register(nameof(IsBrowser), typeof(bool), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(false, (o, e) => ((FrostyDataExplorer)o).OnIsBrowserChanged()));
        public bool IsBrowser
        {
            get => (bool)GetValue(IsBrowserProperty);
            set => SetValue(IsBrowserProperty, value);
        }

        public static readonly DependencyProperty WithSubfoldersProperty = DependencyProperty.Register(nameof(WithSubfolders), typeof(bool), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(false, (o, e) => ((FrostyDataExplorer)o).OnBrowserOption(SubfoldersKey, (bool)e.NewValue)));
        public bool WithSubfolders
        {
            get => (bool)GetValue(WithSubfoldersProperty);
            set => SetValue(WithSubfoldersProperty, value);
        }

        public static readonly DependencyProperty WholeGameProperty = DependencyProperty.Register(nameof(WholeGame), typeof(bool), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(false, (o, e) => ((FrostyDataExplorer)o).OnBrowserOption(WholeGameKey, (bool)e.NewValue)));
        public bool WholeGame
        {
            get => (bool)GetValue(WholeGameProperty);
            set => SetValue(WholeGameProperty, value);
        }

        private static readonly DependencyPropertyKey CountTextKey = DependencyProperty.RegisterReadOnly(nameof(CountText), typeof(string), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(""));
        public static readonly DependencyProperty CountTextProperty = CountTextKey.DependencyProperty;
        public string CountText => (string)GetValue(CountTextProperty);

        private static readonly DependencyPropertyKey EmptyTextKey = DependencyProperty.RegisterReadOnly(nameof(EmptyText), typeof(string), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(""));
        public static readonly DependencyProperty EmptyTextProperty = EmptyTextKey.DependencyProperty;
        public string EmptyText => (string)GetValue(EmptyTextProperty);

        private static readonly DependencyPropertyKey EmptyActionTextKey = DependencyProperty.RegisterReadOnly(nameof(EmptyActionText), typeof(string), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(""));
        public static readonly DependencyProperty EmptyActionTextProperty = EmptyActionTextKey.DependencyProperty;
        public string EmptyActionText => (string)GetValue(EmptyActionTextProperty);

        // buttons in front of the path, and sections above the folders
        public static readonly DependencyProperty BarContentProperty = DependencyProperty.Register(nameof(BarContent), typeof(object), typeof(FrostyDataExplorer));
        public object BarContent
        {
            get => GetValue(BarContentProperty);
            set => SetValue(BarContentProperty, value);
        }

        public static readonly DependencyProperty SideContentProperty = DependencyProperty.Register(nameof(SideContent), typeof(object), typeof(FrostyDataExplorer));
        public object SideContent
        {
            get => GetValue(SideContentProperty);
            set => SetValue(SideContentProperty, value);
        }

        // types with a button of their own next to the search box, as far as the game has them
        public ObservableCollection<TypeChoice> QuickTypes { get; } = new ObservableCollection<TypeChoice>();
        public IEnumerable<string> QuickTypeNames { get; set; } = new string[0];
        private const int MostQuickTypes = 8;

        public ICommand BackCommand => backCommand ?? (backCommand = new RelayCommand(o => Travel(-1), o => historyAt > 0));
        public ICommand ForwardCommand => forwardCommand ?? (forwardCommand = new RelayCommand(o => Travel(1), o => historyAt < history.Count - 1));
        // the search of the Data Explorer for another list
        public static Func<AssetEntry, bool> MakeFilter(string text)
        {
            FrostyDataExplorer search = new FrostyDataExplorer();
            search.BuildFilterData(text ?? "");
            return entry => search.FilterText(entry.Name, entry);
        }

        public ICommand EmptyActionCommand => new RelayCommand(o => emptyAction?.Invoke());
        private RelayCommand backCommand, forwardCommand;

        #endregion

        private AssetPath browsed;
        private AssetPath folderBefore;
        private bool isLoadingOptions;
        private bool isSettingUp;
        private string sortBy = "DisplayName";
        private bool isSortedDown;
        private Action emptyAction;
        private string shownPlace;
        private DispatcherTimer typingTimer;
        private long searchTime;

        private void OnIsBrowserChanged()
        {
            isLoadingOptions = true;
            if (IsBrowser)
            {
                WithSubfolders = Config.Get(ListKey(SubfoldersKey), false);
                WholeGame = Config.Get(ListKey(WholeGameKey), false);
                TileZoom = Math.Max(SmallestTile, Math.Min(BiggestTile, Config.Get(TileSizeKey, UsualTile)));
            }
            else
            {
                TileZoom = 50.0;
                GridView = true;
            }
            isLoadingOptions = false;
        }

        // for small lists, like the one of the skeletons
        public bool SearchWhileTyping { get; set; }

        // the list follows the typing after a short pause, Enter is still quicker
        private void FilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            typingTimer?.Stop();
            TextBox box = (TextBox)sender;
            int length = box.Text.Trim().Length;
            if ((!IsBrowser && !SearchWhileTyping) || !box.IsKeyboardFocused || length == 1 || length == 2)
                return;
            if (typingTimer == null)
            {
                typingTimer = new DispatcherTimer(DispatcherPriority.Background);
                typingTimer.Tick += (s, a) => ApplyFilterIfChanged();
            }
            // longer in a big game
            typingTimer.Interval = TimeSpan.FromMilliseconds(350 + Math.Min(1200, searchTime));
            typingTimer.Start();
        }

        // the Legacy Explorer keeps its own, since its lists are far shorter
        private string ListKey(string key) => BookmarkContext == "Legacy Bookmarks" ? key + "Legacy" : key;

        private void OnBrowserOption(string key, bool value)
        {
            if (isLoadingOptions || !IsBrowser)
                return;
            Config.Add(ListKey(key), value);
            if (historyAt >= 0)
                history[historyAt].IsWholeGame = WholeGame;
            RefreshBrowser();
        }

        // after the template is there, also after a change of layout
        private void SetUpBrowser()
        {
            SetUpRows();
            SetUpLastSearches();
            grid = GetTemplateChild("PART_BrowserGrid") as Grid;
            side = GetTemplateChild("PART_Side") as FrameworkElement;
            main = GetTemplateChild("PART_Main") as FrameworkElement;
            splitter = GetTemplateChild("PART_SideSplitter") as GridSplitter;
            pathRow = GetTemplateChild("PART_Path") as PathRow;
            quickRow = GetTemplateChild("PART_QuickTypes") as FrameworkElement;
            if (main != null)
                main.SizeChanged += (s, e) => ArrangeQuickTypes();
            if (splitter != null)
                splitter.DragCompleted += (s, e) => KeepSide();
            SizeChanged -= Browser_SizeChanged;
            SizeChanged += Browser_SizeChanged;
            isNarrow = null;
            ArrangeSide();

            isLoadingOptions = true;
            GridView = !Config.Get(TilesKey, true);
            isLoadingOptions = false;
            UpdateQuickTypes();
            if (m_assetPathMapping.Count > 0)
                OpenFolder((m_selectedPath != null ? BaseOf(m_selectedPath) : browsed) ?? Everything, true);
        }

        #region -- Folders beside the list, or above it --

        private const double Narrow = 640;
        private const string SideKey = "ContentBrowserSide";
        private const string SideShareKey = "ContentBrowserSideShare";
        private Grid grid;
        private FrameworkElement side, main, quickRow;
        private GridSplitter splitter;
        private PathRow pathRow;
        private AssetPath pathShown;
        private bool? isNarrow;

        private void Browser_SizeChanged(object sender, SizeChangedEventArgs e) => ArrangeSide();

        private void ArrangeSide()
        {
            if (grid == null || side == null || main == null || splitter == null || !IsBrowser || ActualWidth == 0)
                return;
            bool narrow = ActualWidth < Narrow;
            if (narrow == isNarrow)
                return;
            isNarrow = narrow;

            grid.ColumnDefinitions.Clear();
            grid.RowDefinitions.Clear();
            if (narrow)
            {
                double share = Math.Max(0.15, Math.Min(0.8, Config.Get(SideShareKey, 0.5)));
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(share, GridUnitType.Star), MinHeight = 60 });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1 - share, GridUnitType.Star), MinHeight = 60 });
            }
            else
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(150, Math.Min(ActualWidth * 0.45, Config.Get(SideKey, 300.0)))), MinWidth = 150 });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 280 });
            }
            foreach (FrameworkElement part in new[] { side, splitter, main })
            {
                int at = part == side ? 0 : part == splitter ? 1 : 2;
                Grid.SetRow(part, narrow ? at : 0);
                Grid.SetColumn(part, narrow ? 0 : at);
            }
            splitter.ResizeDirection = narrow ? GridResizeDirection.Rows : GridResizeDirection.Columns;
            splitter.Width = narrow ? double.NaN : 4;
            splitter.Height = narrow ? 4 : double.NaN;
            splitter.Cursor = narrow ? Cursors.SizeNS : Cursors.SizeWE;
        }

        // the buttons for the types go where they would take the room of the assets. The Types button has them all
        private void ArrangeQuickTypes()
        {
            const double Button = 110, Row = 28, OtherRows = 70, MostShare = 0.4;
            if (quickRow == null || main == null || main.ActualWidth == 0)
                return;
            double rows = Math.Ceiling((QuickTypes.Count + 1) * Button / main.ActualWidth);
            quickRow.Visibility = OtherRows + rows * Row > main.ActualHeight * MostShare ? Visibility.Collapsed : Visibility.Visible;
        }

        private void KeepSide()
        {
            if (isNarrow == true)
                Config.Add(SideShareKey, Math.Round(side.ActualHeight / Math.Max(1, side.ActualHeight + main.ActualHeight), 3));
            else
                Config.Add(SideKey, Math.Round(side.ActualWidth));
        }

        #endregion

        private AssetPath Everything => m_assetPathMapping.TryGetValue("__root__", out AssetPath all) ? all : null;

        private AssetPath BaseOf(AssetPath path) => path != null && m_assetPathMapping.TryGetValue(PathKey(path), out AssetPath own) ? own : null;

        // the folder itself or, when it's gone, the next one above it
        private AssetPath NearestTo(AssetPath folder)
        {
            for (; folder != null; folder = folder.Parent)
            {
                if (BaseOf(folder) is AssetPath own)
                    return own;
            }
            return Everything;
        }

        private void OpenFolder(AssetPath folder, bool isNew)
        {
            folder = folder == Everything ? folder : BaseOf(folder);
            if (folder == null)
                return;

            browsed = folder;
            SelectedPath = folder.FullPath.TrimStart('/');
            ShowInTree(folder);
            RefreshBrowser();
            if (isNew)
                AddStop();
            CommandManager.InvalidateRequerySuggested();
        }

        // everything the project changes, and back to the folder from before
        public void ToggleChanged()
        {
            if (!ShowOnlyModified)
            {
                folderBefore = browsed;
                browsed = Everything;
                if (m_selectedPath != null)
                    m_selectedPath.IsSelected = false;
                ShowOnlyModified = true;
            }
            else
            {
                ShowOnlyModified = false;
                if (browsed == Everything && folderBefore != null && folderBefore != Everything)
                    OpenFolder(folderBefore, false);
                folderBefore = null;
            }
        }

        // from outside: a search through the whole game, without what was typed or picked here before
        public void SearchAll(string text)
        {
            if (m_filterTextBox == null)
                return;
            AsOneStop(() =>
            {
                ClearSearch();
                m_filterTextBox.Text = text;
                ApplyFilterIfChanged();
                OpenFolder(Everything, true);
            });
            LastSearches.Keep(SearchPlace, text);
        }

        public void ShowFolder(string path)
        {
            if (m_filterTextBox == null || !m_assetPathMapping.TryGetValue(path, out AssetPath folder))
                return;
            AsOneStop(() =>
            {
                ClearSearch();
                OpenFolder(folder, true);
            });
        }

        private AssetEntry followed;

        // highlights an asset if the list shows it anyway, and leaves several picked ones alone, or also one that was picked by hand
        public void PickShown(AssetEntry entry, bool isPickKept)
        {
            if (m_assetListView == null || m_assetListView.SelectedItems.Count > 1 || !(m_assetListView.ItemsSource is List<AssetEntry> shown)
                || isPickKept && m_assetListView.SelectedItem != null && m_assetListView.SelectedItem != followed)
                return;
            if (!shown.Contains(entry))
            {
                // not left on the asset that was open before
                if (followed != null && m_assetListView.SelectedItem == followed)
                    m_assetListView.SelectedItem = null;
                return;
            }
            followed = entry;
            m_assetListView.SelectedItem = entry;
            m_assetListView.ScrollIntoView(entry);
        }

        private void ClearSearch()
        {
            ShowOnlyModified = false;
            ClearFilter();
        }

        // each starts with a slash
        public IEnumerable<string> FolderPaths => m_assetPathMapping.Values.Where(folder => folder != Everything && !folder.IsRoot).Select(folder => folder.FullPath);

        private void ShowInTree(AssetPath folder)
        {
            if (folder == Everything)
            {
                if (m_selectedPath != null)
                    m_selectedPath.IsSelected = false;
                return;
            }

            // the tree shows copies, and a search leaves folders out
            List<AssetPath> way = new List<AssetPath>();
            IEnumerable<AssetPath> level = m_assetTreeView.ItemsSource as IEnumerable<AssetPath>;
            foreach (AssetPath step in PathTo(folder))
            {
                AssetPath shown = level?.FirstOrDefault(other => PathKey(other).Equals(PathKey(step), StringComparison.OrdinalIgnoreCase));
                if (shown == null)
                    return;
                way.Add(shown);
                level = shown.Children;
            }

            foreach (AssetPath step in way.Take(way.Count - 1))
                step.IsExpanded = true;
            AssetPath target = way[way.Count - 1];
            if (!target.IsSelected)
                target.IsSelected = true;
            Dispatcher.BeginInvoke(new Action(() => ScrollTreeTo(way)), DispatcherPriority.Loaded);
        }

        private IEnumerable<AssetPath> PathTo(AssetPath folder)
        {
            Stack<AssetPath> way = new Stack<AssetPath>();
            for (AssetPath at = folder; at != null && at != Everything; at = at.Parent)
                way.Push(at);
            return way;
        }

        private void ShowPath()
        {
            if (pathRow == null || (pathShown == browsed && pathRow.Children.Count > 1))
                return;
            pathShown = browsed;
            pathRow.Show(new[] { Everything }.Concat(PathTo(browsed)).Select(folder => new KeyValuePair<string, Action>(folder == Everything ? "All" : folder.DisplayName, () => OpenFolder(folder, true))));
        }

        private void ScrollTreeTo(List<AssetPath> way)
        {
            ItemsControl parent = m_assetTreeView;
            foreach (AssetPath step in way)
            {
                if (!(parent.ItemContainerGenerator.ContainerFromItem(step) is TreeViewItem item))
                    return;
                parent = item;
            }
            // the row alone, not everything below it
            ((parent as TreeViewItem)?.Template?.FindName("Row", parent) as FrameworkElement ?? parent).BringIntoView();
        }

        private void RefreshBrowser()
        {
            if (!IsBrowser || isSettingUp || m_assetListView == null || m_assetPathMapping.Count == 0)
                return;

            if (browsed != Everything)
            {
                browsed = NearestTo(browsed);
                SelectedPath = browsed.FullPath.TrimStart('/');
            }
            ShowPath();

            bool isSearch = HasActiveSearch || SearchFunction != null;
            AssetPath from = isSearch && WholeGame ? Everything : browsed;
            bool isDeep = isSearch || WithSubfolders;

            List<AssetEntry> found = new List<AssetEntry>();
            if (!isDeep && from == Everything)
                from = m_assetPathMapping["/"];
            Collect(from, isDeep, found);
            Sort(found);

            // an edit keeps the list where it is, another folder or search starts at the top
            string place = string.Join("\n", from == Everything ? "" : PathKey(from), isDeep, sortBy, isSortedDown, ShowOnlyModified, m_prevFilterText, string.Join(" ", m_appliedTypes));
            AssetEntry picked = SelectedAsset;
            m_assetListView.ItemsSource = found;
            if (picked != null && found.Contains(picked))
            {
                m_assetListView.SelectedItem = picked;
                m_assetListView.ScrollIntoView(picked);
            }
            else if (found.Count > 0 && place != shownPlace)
            {
                m_assetListView.ScrollIntoView(found[0]);
            }
            shownPlace = place;

            string text = "", action = "";
            emptyAction = null;
            if (found.Count == 0)
            {
                if (isSearch && from != Everything)
                {
                    text = "Nothing found in this folder.";
                    action = "Search the Whole Game";
                    emptyAction = () => WholeGame = true;
                }
                else if (isSearch)
                {
                    bool isChangesOnly = ShowOnlyModified && m_filter.Count == 0 && m_keywords.Length == 0 && m_appliedTypes.Count == 0;
                    text = isChangesOnly ? "No changed assets. Texts and other files without an asset aren't listed here." : "Nothing found.";
                }
                else if (browsed.Count > 0)
                {
                    text = string.Format("No assets right here, {0:N0} in the folders below.", browsed.Count);
                    action = "Show Them All";
                    emptyAction = () => WithSubfolders = true;
                }
            }
            SetValue(EmptyTextKey, text);
            SetValue(EmptyActionTextKey, action);
            UpdateCountText();
        }


        private void Collect(AssetPath path, bool isDeep, List<AssetEntry> found)
        {
            foreach (AssetEntry entry in path.Entries)
            {
                if (ShouldDisplayAsset(entry))
                    found.Add(entry);
            }
            if (isDeep)
            {
                foreach (AssetPath child in path.Children)
                    Collect(child, true, found);
            }
        }

        private struct SortRow
        {
            public AssetEntry Entry;
            public string Type, Name;
            public int FileAt, FileLength;
        }

        // without a new string per asset, since Veilguard has 834,654 of them
        private void Sort(List<AssetEntry> found)
        {
            SortRow[] rows = new SortRow[found.Count];
            for (int i = 0; i < rows.Length; i++)
            {
                string name = found[i].Name;
                int fileAt = name.LastIndexOf('/') + 1;
                // the list shows legacy files without their extension
                int end = found[i] is Legacy.LegacyFileEntry ? name.LastIndexOf('.') : -1;
                rows[i] = new SortRow { Entry = found[i], Name = name, FileAt = fileAt, FileLength = (end < fileAt ? name.Length : end) - fileAt, Type = sortBy == "Type" ? found[i].Type : null };
            }
            Array.Sort(rows, CompareRows);
            if (isSortedDown)
                Array.Reverse(rows);
            for (int i = 0; i < rows.Length; i++)
                found[i] = rows[i].Entry;
        }

        private int CompareRows(SortRow a, SortRow b)
        {
            int result = sortBy == "Type" ? string.Compare(a.Type, b.Type, StringComparison.OrdinalIgnoreCase) : 0;
            if (result == 0 && sortBy != "Path")
                result = string.Compare(a.Name, a.FileAt, b.Name, b.FileAt, Math.Min(a.FileLength, b.FileLength), StringComparison.OrdinalIgnoreCase);
            if (result == 0 && sortBy != "Path")
                result = a.FileLength.CompareTo(b.FileLength);
            return result != 0 ? result : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        private void SortBrowser(string by, bool isDown)
        {
            sortBy = by;
            isSortedDown = isDown;
            RefreshBrowser();
        }

        private void UpdateCountText()
        {
            if (!IsBrowser)
                return;
            int count = m_assetListView.Items.Count, picked = m_assetListView.SelectedItems.Count;
            SetValue(CountTextKey, string.Format("{0:N0} {1}{2}", count, count == 1 ? "asset" : "assets", picked == 0 ? "" : string.Format(", {0:N0} picked", picked)));
        }

        private void UpdateQuickTypes()
        {
            foreach (TypeChoice choice in QuickTypes)
                choice.IsQuick = false;
            QuickTypes.Clear();
            foreach (TypeChoice choice in QuickTypeNames.Select(name => m_typeChoices.FirstOrDefault(other => other.Name.Equals(name, StringComparison.OrdinalIgnoreCase))).Where(choice => choice != null).Take(MostQuickTypes))
            {
                choice.IsQuick = true;
                QuickTypes.Add(choice);
            }
            ArrangeQuickTypes();
        }

        // an asset picked by something else, such as Find Opened Asset
        private void BrowseTo(AssetEntry entry)
        {
            if (!m_assetPathMapping.TryGetValue("/" + entry.Path, out AssetPath folder))
                return;
            SelectedAsset = entry;
            OpenFolder(folder, true);
            m_assetListView.SelectedItem = entry;
            m_assetListView.ScrollIntoView(entry);
            SelectedAsset = entry;
        }

        private void ZoomTiles(double delta)
        {
            double size = TileZoom + delta / 10;
            if (GridView && delta > 0)
                GridView = false;
            else if (!GridView && size < SmallestTile)
                GridView = true;
            else if (!GridView)
                TileZoom = Math.Min(BiggestTile, size);
        }

        private void KeepTileOptions()
        {
            if (!IsBrowser || isLoadingOptions || m_assetListView == null)
                return;
            Config.Add(TilesKey, !GridView);
            Config.Add(TileSizeKey, TileZoom);
        }
    }
}
