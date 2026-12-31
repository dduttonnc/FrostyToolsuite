using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Managers;
using Frosty.Core.Windows;
using FrostyEditor.Docking;
using FrostyEditor.Tours;
using FrostySdk;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Bookmarks = Frosty.Core.Bookmarks;

namespace FrostyEditor.Windows
{
    // [Fork] the Unreal layout (Options > Layout): the usual controls moved into UnrealLayout and its panels, so both layouts run the same code
    public partial class MainWindow
    {
        private const string BarBoundsKey = "UnrealBarBounds";
        private const double BarHeight = 32 + 44 + 29;

        private readonly ControlMover mover = new ControlMover();
        private readonly Dictionary<Control, EditorPanels> editorPanels = new Dictionary<Control, EditorPanels>();
        private readonly Border unrealMenuHost = new Border { Margin = new Thickness(26, 0, 0, 0) };
        private readonly List<object> unrealMenuItems = new List<object>();
        private readonly Border documentTabs = new Border { Margin = new Thickness(6, 2, 0, 0) };
        private UnrealLayout ui;
        private DockManager docks;
        private readonly LayoutStore layouts = new LayoutStore();
        // the arrangement picked for every start, only for the first one shown
        private bool isFirstLayout = true;
        private DispatcherTimer statusTimer;
        private DispatcherTimer layoutTimer;
        private DispatcherTimer monitorTimer;
        // other monitors since the panels were placed, so where they are now isn't worth keeping
        private bool areMonitorsNew;
        private EditorPanels shownPanels;
        private List<object> usualMenuOrder;
        private string layoutName = LayoutStore.DefaultName;
        private bool unreal;
        private bool panelsLoaded;
        private bool isBar;
        private bool isRoomDue;
        private Int32Rect barPlace;
        private bool drawerOpen;
        private BrowserSide browserSide;
        private BookmarksPanel bookmarksPanel;
        private LogPanel logPanel;
        private Button browserImport;
        private readonly AssetHeader assetHeader = new AssetHeader { Margin = new Thickness(11, 9, 8, 1) };
        private readonly Border detailsHeader = new Border();
        private readonly AssetHeader tabHeader = new AssetHeader { Padding = new Thickness(11, 9, 8, 1), Visibility = Visibility.Collapsed };

        public bool IsUnreal => unreal;

        // a value that is still being typed goes into its asset
        public void CommitTyped()
        {
            FrostyPropertyGrid.CommitPendingEdit(tabContent);
            foreach (DockPiece piece in unreal ? docks.Pieces : Enumerable.Empty<DockPiece>())
            {
                if (piece.Content != null && !piece.IsDocuments)
                    FrostyPropertyGrid.CommitPendingEdit(piece.Host);
            }
            // a step of its own, whatever comes next
            ProjectHistory.Current.Close();
        }

        #region -- Themes menu --

        // the same list as in the Mod Manager's Themes menu
        private void FillThemesMenu()
        {
            AddThemesTitle("Theme (Colors)");
            for (int i = 0; i < FrostyThemeManager.ThemeNames.Length; i++)
            {
                string theme = FrostyThemeManager.ThemeNames[i];
                AddThemeEntry(FrostyThemeManager.ThemeDisplayNames[i], () => FrostyThemeManager.CurrentTheme == theme, () => PickTheme(theme));
            }

            themesMenuItem.Items.Add(new Separator());
            AddThemesTitle("UI Layout");
            foreach (string layout in new[] { EditorOptionsData.OriginalLayout, EditorOptionsData.UnrealLayout })
                AddThemeEntry(layout, () => EditorOptionsData.GetLayout() == layout, () => PickLayout(layout));

            EventHandler changed = (s, e) => MarkThemesMenu();
            FrostyThemeManager.ThemeChanged += changed;
            Closed += (s, e) => FrostyThemeManager.ThemeChanged -= changed;
            MarkThemesMenu();
        }

        // not a choice; a disabled item would draw it in the dim disabled color
        private void AddThemesTitle(string text)
        {
            MenuItem title = new MenuItem { Header = text, FontWeight = FontWeights.SemiBold, IsHitTestVisible = false, Focusable = false };
            title.SetResourceReference(ForegroundProperty, "HeaderFontBrush");
            themesMenuItem.Items.Add(title);
        }

        private void AddThemeEntry(string header, Func<bool> isPicked, Action pick)
        {
            MenuItem item = new MenuItem { Header = header, Tag = isPicked };
            item.Click += (s, e) => pick();
            themesMenuItem.Items.Add(item);
        }

        private void MarkThemesMenu()
        {
            foreach (MenuItem item in themesMenuItem.Items.OfType<MenuItem>())
                item.IsChecked = item.Tag is Func<bool> isPicked && isPicked();
        }

        private static void PickTheme(string theme)
        {
            EditorOptionsData.SetTheme(theme);
            Config.Save();
        }

        // waits for the menu to close, since the switch moves it
        private void PickLayout(string layout)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                SetLayout(layout);
                Config.Save();
            }));
        }

        #endregion

        private void StartLayout()
        {
            FillThemesMenu();
            EditorOptionsData.SavedLayouts = () => layouts.SavedNames;
            if (EditorOptionsData.GetLayout() == EditorOptionsData.UnrealLayout)
                EnterUnreal();
        }

        // the game's plugins are there now, with their panels
        private void LoadPanels()
        {
            panelsLoaded = true;
            FillToursMenu();
            if (unreal)
                FillPanels();
        }

        // after the Options window
        private void ApplyLayout()
        {
            bool isWanted = EditorOptionsData.GetLayout() == EditorOptionsData.UnrealLayout;
            MarkThemesMenu();
            if (isWanted == unreal)
            {
                if (unreal)
                    RefreshStatus();
                return;
            }

            CommitTyped();
            TourGuide.End();
            Mouse.OverrideCursor = Cursors.Wait;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => Mouse.OverrideCursor = null));
            if (isWanted)
            {
                EnterUnreal();
                if (panelsLoaded)
                    FillPanels();
            }
            else
            {
                LeaveUnreal();
            }
            if (panelsLoaded)
                FillToursMenu();
            // whether assets share a tab goes by the layout, as long as nobody picked it
            RefreshTabs();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(FitPluginColumns));
        }

        // the text size of the layouts differs, and a list only fits its columns when it makes new rows
        private void FitPluginColumns()
        {
            foreach (GridViewColumn column in ((GridView)LoadedPluginsList.View).Columns)
            {
                column.Width = column.ActualWidth;
                column.Width = double.NaN;
            }
        }

        private void CreateUnreal()
        {
            detailsHeader.Child = assetHeader;
            detailsHeader.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            tabHeader.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            ui = new UnrealLayout();
            Grid.SetRowSpan(ui, 5);
            docks = new DockManager { Owner = this };
            ui.DockHost.Child = docks.Main;
            docks.Changed += (s, e) => QueueStoreLayout();
            Closed += (s, e) => docks.IsOver = true;
            docks.WindowCreated += Docks_WindowCreated;

            ui.NewButton.Click += newModMenuItem_Click;
            ui.OpenButton.Click += openModMenuItem_Click;
            ui.SaveButton.Click += saveModMenuItem_Click;
            ui.SaveAsButton.Click += saveAsModMenuItem_Click;
            ui.ImportProjectButton.Click += (s, e) => OpenImportMenu();
            ui.LocateButton.Click += (s, e) => LocateAsset(GetOpenedAssetEntry());
            ui.ImportButton.Click += (s, e) => RunOnOpenAsset("Import", entry => ImportAsset(entry));
            ui.ExportButton.Click += (s, e) => RunOnOpenAsset("Export", entry => ExportAsset(entry));
            ui.RevertButton.Click += (s, e) => RevertAsset(GetOpenedAssetEntry());
            ui.DuplicateButton.Click += (s, e) => RunContextItem("Duplicate", GetOpenedAssetEntry() as EbxAssetEntry);
            ui.InstancesButton.Click += (s, e) => FindToolbarItem("View Instances")?.Command.Execute(null);
            ui.BundleButton.Click += (s, e) => RunMenuItem("Bundle Editor");
            ui.SceneryButton.Click += (s, e) => RunMenuItem("Scenery Editor");
            ui.PlayButton.Click += launchButton_Click;
            ui.PlayButton.SetBinding(IsEnabledProperty, new Binding("IsEnabled") { Source = LaunchButton });
            ui.ExportModButton.Click += (s, e) => ExportModMenuItem.Command.Execute(this);
            ui.OptionsButton.Click += optionsMenuItem_Click;
            ui.FindButton.Click += (s, e) => OpenFind(this);
            ui.PluginToolItems.SetBinding(ItemsControl.ItemsSourceProperty, new Binding("ItemsSource") { Source = EditorToolbarItems });

            ui.BrowserButton.Click += (s, e) => ToggleBrowser();
            ui.LogButton.Click += (s, e) => ToggleLog();
            ui.ChangedButton.Click += (s, e) => ToggleChanges();
            ui.LayoutButton.Click += (s, e) => OpenLayoutMenu();

            statusTimer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (s, e) => RefreshStatus(), Dispatcher) { IsEnabled = false };
            monitorTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (s, e) =>
            {
                monitorTimer.Stop();
                WhenFree(UseMonitors);
            }, Dispatcher) { IsEnabled = false };
            layoutTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, (s, e) => StoreLayout(), Dispatcher) { IsEnabled = false };
        }

        private void EnterUnreal()
        {
            if (ui == null)
                CreateUnreal();
            unreal = true;

            foreach (UIElement child in mainGrid.Children)
                mover.Set(child, VisibilityProperty, Visibility.Collapsed);
            mainGrid.Children.Add(ui);

            EditorLook.SetIsUnreal(unrealMenuHost, true);
            mover.MoveTo(menu, unrealMenuHost);
            mover.Set(menu, BackgroundProperty, Brushes.Transparent);
            mover.Set(menu, VerticalAlignmentProperty, VerticalAlignment.Center);
            TitleBarContent = unrealMenuHost;
            ArrangeMenus();

            mover.MoveTo(TabControl, ui.TabsHost);
            mover.Set(TabControl, MarginProperty, new Thickness(0));
            mover.Set(TabControl, TemplateProperty, ui.FindResource("UnrealAssetTabsTemplate"));
            Style tabStyle = new Style(typeof(FrostyTabItem), (Style)ui.FindResource("UnrealAssetTabStyle"));
            tabStyle.Setters.Add(new Setter(AllowDropProperty, true));
            tabStyle.Setters.Add(new EventSetter(MouseMoveEvent, new MouseEventHandler(TabItem_MouseMove)));
            tabStyle.Setters.Add(new EventSetter(DragOverEvent, new DragEventHandler(TabItem_Move)));
            mover.Set(TabControl, ItemsControl.ItemContainerStyleProperty, tabStyle);
            FrostyTabItem home = (FrostyTabItem)TabControl.Items[0];
            mover.Set(home, FrostyTabItem.IconProperty, LineImage("home"));
            mover.Set(home, HeaderedContentControl.HeaderProperty, "Home");
            home.Visibility = Visibility.Visible;
            ArrangeTitleBar();

            AddPanels();
            TabControl.SelectionChanged += Unreal_TabChanged;
            EditorLinks.AssetInFront = () => GetOpenedAssetEntry() as EbxAssetEntry;
            FrostyDockableWindow.Created = WindowLook.Dress;
            PreviewKeyDown += Unreal_PreviewKeyDown;
            TakeFiles(this);
            StateChanged += Unreal_StateChanged;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += Unreal_MonitorsChanged;
            Scenery.SceneryEditorWindow.Placed += Unreal_SceneryPlaced;
            FrostyThemeManager.ThemeChanged += Unreal_ThemeChanged;

            if (!panelsLoaded)
            {
                LoadLayout(false);
                ShowEditorPanels();
            }
            RefreshStatus();
            statusTimer.Start();
        }

        private void LeaveUnreal()
        {
            StoreLayout();
            monitorTimer.Stop();
            areMonitorsNew = false;
            statusTimer.Stop();
            CloseDrawer();
            TabControl.SelectionChanged -= Unreal_TabChanged;
            EditorLinks.AssetInFront = null;
            FrostyDockableWindow.Created = null;
            miscTabControl.SelectionChanged -= MiscTab_Picked;
            PreviewKeyDown -= Unreal_PreviewKeyDown;
            LeaveFiles(this);
            StateChanged -= Unreal_StateChanged;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= Unreal_MonitorsChanged;
            Scenery.SceneryEditorWindow.Placed -= Unreal_SceneryPlaced;
            FrostyThemeManager.ThemeChanged -= Unreal_ThemeChanged;

            foreach (EditorPanels panels in editorPanels.Values)
                panels.GiveBack();
            editorPanels.Clear();
            shownPanels = null;
            foreach (FrostyTabItem item in TabControl.Items)
                (item.Content as FrameworkElement)?.ClearValue(EditorLook.IsUnrealProperty);

            foreach (FrostyDataExplorer explorer in new[] { dataExplorer, legacyExplorer })
            {
                explorer.PreviewMouseDown -= Explorer_Used;
                explorer.PreviewKeyDown -= Explorer_Used;
                explorer.SelectionChanged -= Explorer_Picked;
                explorer.AssetSought -= Explorer_Seeks;
            }
            m_currentExplorer = Equals(explorerTabControl.SelectedItem, dataExplorerTabItem) ? dataExplorer : legacyExplorer;

            unreal = false;
            docks.Clear();
            logPanel.Stop();
            browserSide = null;
            bookmarksPanel = null;
            changesPanel = null;
            historyPanel = null;
            SetBar(false);
            foreach (object item in unrealMenuItems)
                (ItemsControl.ItemsControlFromItemContainer((DependencyObject)item) ?? menu).Items.Remove(item);
            unrealMenuItems.Clear();
            WindowMenu.SubmenuOpened -= WindowMenu_Opened;
            menu.Items.Clear();
            foreach (object item in usualMenuOrder)
                menu.Items.Add(item);

            TitleBarContent = null;
            unrealMenuHost.Child = null;
            ui.TabsHost.Child = null;
            documentTabs.Child = null;
            ControlMover.Detach(documentTabs);
            mover.Restore();
            // tabs that were opened in here would keep their look
            foreach (FrostyTabItem tab in TabControl.Items.OfType<FrostyTabItem>())
                tab.ClearValue(StyleProperty);
            mainGrid.Children.Remove(ui);
            Resources.Remove("TitlebarLineHeight");

            // Original only shows its first tab while no asset is open
            FrostyTabItem home = (FrostyTabItem)TabControl.Items[0];
            home.Visibility = TabControl.Items.Count > 1 ? Visibility.Collapsed : Visibility.Visible;
            if (TabControl.Items.Count > 1 && home.IsSelected)
                TabControl.SelectedIndex = 1;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(tb.ScrollToEnd));
        }

        // the big logo stands in for the small one, and no line crosses it
        private void ArrangeTitleBar()
        {
            Resources["TitlebarLineHeight"] = 0.0;
            if (PresentationSource.FromVisual(this) == null)
            {
                // no template before the window has its handle
                Loaded += TitleBar_Loaded;
                return;
            }
            ApplyTemplate();
            if (Template?.FindName("windowIcon", this) is UIElement icon)
                mover.Set(icon, VisibilityProperty, isBar ? Visibility.Visible : Visibility.Hidden);
        }

        private void TitleBar_Loaded(object sender, RoutedEventArgs e)
        {
            Loaded -= TitleBar_Loaded;
            if (IsUnreal)
                ArrangeTitleBar();
        }

        #region -- Panels --

        private void AddPanels()
        {
            Grid documents = new Grid();
            documents.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            documents.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            documents.RowDefinitions.Add(new RowDefinition());
            Border content = new Border();
            Grid.SetRow(tabHeader, 1);
            Grid.SetRow(content, 2);
            documents.Children.Add(documentTabs);
            ControlMover.Detach(tabHeader);
            documents.Children.Add(tabHeader);
            documents.Children.Add(content);
            mover.MoveTo(tabContent, content);

            DockPiece docs = new DockPiece(DockNode.Documents, "Open Assets", "app-window", "The open assets") { IsDocuments = true, MinWidth = 260, MinHeight = 160, FloatSize = new Size(1200, 800), Content = documents };
            docs.CaptionChanged += (s, e) => PlaceTabs();
            docks.Add(docs);

            mover.Take(dataExplorer);
            MakeBrowser(dataExplorer);
            browserSide = new BrowserSide(dataExplorer, Frosty.Core.Bookmarks.BookmarkDb.GetContext(dataExplorer.BookmarkContext));
            browserSide.AddBookmark += (s, e) => AddPickedBookmarks();
            UseBookmarks(browserSide.Tree);
            mover.Set(dataExplorer, FrostyDataExplorer.SideContentProperty, browserSide);
            mover.Set(dataExplorer, FrostyDataExplorer.BarContentProperty, BrowserButtons());
            docks.Add(new DockPiece("cb", "Content Browser", "folder-tree", "Everything in the game, in folders, to search and open") { Content = dataExplorer, MinWidth = 240, MinHeight = 140, FloatSize = new Size(1300, 620) });
            if (legacyExplorerTabItem.Visibility == Visibility.Visible)
                AddLegacyPanel();

            docks.Add(new DockPiece("details", "Details", "sliders-horizontal", "The properties of the open asset") { Fits = () => HasPanel("details"), EmptyText = "Details fills when an asset with a viewer is open. Other assets show their properties in their own tab.", Header = detailsHeader });
            docks.Add(new DockPiece("parts", "Parts", "layers", "The meshes and materials of the open model") { Fits = () => HasPanel("parts") });
            docks.Add(new DockPiece("variations", "Variations", "palette", "The looks of the open model") { Fits = () => HasPanel("variations") });
            docks.Add(new DockPiece("scene", "Preview Scene", "sun", "Light and background of the 3D view") { Fits = () => HasPanel("scene") });

            AddChangesPanel();
            AddHistoryPanel();
            logPanel = new LogPanel();
            docks.Add(new DockPiece("log", "Output Log", "scroll-text", "What the Editor did, and what went wrong") { Content = logPanel, FloatSize = new Size(900, 460) });
            bookmarksPanel = new BookmarksPanel(BookmarkLists());
            bookmarksPanel.AddBookmark += (s, e) => AddPickedBookmarks();
            bookmarksPanel.ListPicked += (s, e) => Explorer_Used(bookmarksPanel.Context == Bookmarks.BookmarkDb.GetContext(legacyExplorer.BookmarkContext) ? legacyExplorer : dataExplorer, e);
            UseBookmarks(bookmarksPanel.Tree);
            docks.Add(new DockPiece("bookmarks", "Bookmarks", "bookmark", "Your bookmarked assets") { Content = bookmarksPanel, FloatSize = new Size(620, 460) });
            miscTabControl.SelectionChanged += MiscTab_Picked;
        }

        private void MakeBrowser(FrostyDataExplorer explorer)
        {
            explorer.QuickTypeNames = AssetKind.CommonTypes;
            mover.Set(explorer, StyleProperty, ui.FindResource("UnrealBrowserStyle"));
            explorer.PreviewMouseDown += Explorer_Used;
            explorer.PreviewKeyDown += Explorer_Used;
            explorer.SelectionChanged += Explorer_Picked;
            explorer.AssetSought += Explorer_Seeks;
        }

        // both can be open side by side, so the one used last counts
        private void Explorer_Used(object sender, EventArgs e)
        {
            m_currentExplorer = (FrostyDataExplorer)sender;
            Frosty.Core.Bookmarks.BookmarkContext context = Frosty.Core.Bookmarks.BookmarkDb.GetContext(m_currentExplorer.BookmarkContext);
            if (Frosty.Core.Bookmarks.BookmarkDb.CurrentContext != context)
                Frosty.Core.Bookmarks.BookmarkDb.CurrentContext = context;
        }

        // a Find button also works while the list is closed or behind another panel
        private void Explorer_Seeks(object sender, AssetEntry entry)
        {
            FrostyDataExplorer explorer = (FrostyDataExplorer)sender;
            if (explorer.IsVisible)
                return;
            AssetEntry opened = GetOpenedAssetEntry();
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                // a bookmark picks its asset first and then opens it
                if (!unreal || explorer.IsVisible || (GetOpenedAssetEntry() == entry && opened != entry))
                    return;
                ShowExplorer(explorer);
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => explorer.SelectAsset(entry)));
            }));
        }

        private void ShowExplorer(FrostyDataExplorer explorer)
        {
            if (explorer == dataExplorer)
                ShowBrowser();
            else
                docks.Show("legacy");
        }

        private void Explorer_Picked(object sender, EventArgs e)
        {
            browserImport.IsEnabled = dataExplorer.SelectedAsset is EbxAssetEntry;
            RefreshPath();
        }

        private FrameworkElement BrowserButtons()
        {
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
            browserImport = BrowserButton("Import", "import", "Import a file over the picked asset", (s, e) => ImportAsset(dataExplorer.SelectedAsset as EbxAssetEntry));
            browserImport.IsEnabled = dataExplorer.SelectedAsset is EbxAssetEntry;
            buttons.Children.Add(browserImport);
            buttons.Children.Add(BrowserButton("Save", "save", "Save the project (Ctrl+S)", saveModMenuItem_Click));
            buttons.Loaded += (s, e) =>
            {
                dataExplorer.SizeChanged -= Fold;
                dataExplorer.SizeChanged += Fold;
                Fold(null, null);
            };
            buttons.Unloaded += (s, e) => dataExplorer.SizeChanged -= Fold;
            return buttons;

            // a narrow browser needs the room for the path
            void Fold(object sender, SizeChangedEventArgs e)
            {
                bool isNarrow = dataExplorer.ActualWidth < 460;
                buttons.Visibility = dataExplorer.ActualWidth < 300 ? Visibility.Collapsed : Visibility.Visible;
                buttons.Margin = new Thickness(0, 0, isNarrow ? 4 : 14, 0);
                foreach (Button button in buttons.Children)
                {
                    StackPanel content = (StackPanel)button.Content;
                    ((FrameworkElement)content.Children[0]).Margin = new Thickness(0, 0, isNarrow ? 0 : 7, 0);
                    content.Children[1].Visibility = isNarrow ? Visibility.Collapsed : Visibility.Visible;
                }
            }
        }

        private Button BrowserButton(string text, string icon, string tip, RoutedEventHandler click)
        {
            StackPanel content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new FrostyLineIcon { Kind = icon, Margin = new Thickness(0, 0, 7, 0) });
            content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            Button button = new Button { Content = content, ToolTip = tip, Margin = new Thickness(0, 0, 6, 0), Style = (Style)ui.FindResource("UnrealFilledButtonStyle") };
            button.Click += click;
            return button;
        }

        private IEnumerable<Bookmarks.BookmarkContext> BookmarkLists()
        {
            yield return Bookmarks.BookmarkDb.GetContext(dataExplorer.BookmarkContext);
            if (legacyExplorerTabItem.Visibility == Visibility.Visible)
                yield return Bookmarks.BookmarkDb.GetContext(legacyExplorer.BookmarkContext);
        }

        private void AddLegacyPanel()
        {
            mover.Take(legacyExplorer);
            MakeBrowser(legacyExplorer);
            bookmarksPanel?.SetLists(BookmarkLists());
            docks.Add(new DockPiece("legacy", "Legacy Explorer", "folder-tree", "The game's legacy files") { Content = legacyExplorer, Neighbor = "cb", FloatSize = new Size(1300, 620) });
        }

        // tabs from plugins are panels too
        private void FillPanels()
        {
            foreach (FrostyTabItem item in miscTabControl.Items.OfType<FrostyTabItem>().Where(item => item.Tag is TabExtension).ToList())
            {
                string title = item.Header?.ToString() ?? "Plugin";
                switch (title)
                {
                    case "References":
                        AddTabPanel(item, "refs", title, "git-fork", "What the picked asset uses, and what uses it");
                        break;
                    case "Bundles":
                        AddTabPanel(item, "bundles", title, "package", "The bundles the picked asset is in");
                        break;
                    default:
                        AddTabPanel(item, "plugin:" + title, title, "puzzle", "Panel of a plugin");
                        break;
                }
            }
            if (legacyExplorerTabItem.Visibility == Visibility.Visible && docks.Find("legacy") == null)
                AddLegacyPanel();

            FillEditMenu();
            FillAssetMenu();
            FillBrowserMenus();
            ArrangeMenus();
            ui.BundleButton.Visibility = FindMenuItem("Bundle Editor") != null ? Visibility.Visible : Visibility.Collapsed;
            ui.SceneryButton.Visibility = FindMenuItem("Scenery Editor") != null ? Visibility.Visible : Visibility.Collapsed;

            LoadLayout(true);
            ShowEditorPanels();
        }

        private void AddTabPanel(FrostyTabItem item, string id, string title, string icon, string about)
        {
            if (docks.Find(id) != null || !(item.Content is FrameworkElement content))
                return;
            mover.Take(content);
            Border holder = new Border { Child = content };
            holder.SetBinding(DataContextProperty, new Binding("DataContext") { Source = this });
            docks.Add(new DockPiece(id, title, icon, about) { Content = holder, Picture = icon == "puzzle" ? item.Icon : null, FloatSize = new Size(620, 460) });
        }

        // something asked for one of the tabs of the Original layout
        private void MiscTab_Picked(object sender, SelectionChangedEventArgs e)
        {
            if (!unreal || !panelsLoaded || e.OriginalSource != miscTabControl || !(miscTabControl.SelectedItem is FrostyTabItem item))
                return;
            string title = item == BookmarkTabItem ? "Bookmarks" : item.Header?.ToString() == "Log" ? "Output Log" : item.Header?.ToString();
            DockPiece piece = docks.Pieces.FirstOrDefault(other => other.Title == title);
            if (piece != null)
                docks.Show(piece.Id);
        }

        private bool HasPanel(string id) => shownPanels != null && shownPanels.Panels.ContainsKey(id);

        private void Unreal_TabChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.OriginalSource != TabControl)
                return;
            ShowEditorPanels();
            if (App.SelectedAsset == null)
                EditorLinks.RaiseShownAssetChanged();
            WhenShown(PickOpened);
        }

        // the asset in front is highlighted in the Content Browser and in My Changes, wherever they show it already
        private void PickOpened()
        {
            if (!unreal)
                return;
            AssetEntry entry = GetOpenedAssetEntry();
            changesPanel.PickShown(entry);
            if (entry != null)
                (entry is EbxAssetEntry ? dataExplorer : legacyExplorer).PickShown(entry, false);
        }

        // the panels follow the tab in front
        private void ShowEditorPanels()
        {
            if (!unreal || isMovingTab)
                return;

            foreach (Control closed in editorPanels.Keys.Where(open => !TabControl.Items.OfType<FrostyTabItem>().Any(item => item.Content == open)).ToList())
                editorPanels.Remove(closed);
            bool isLeft = shownPanels != null && editorPanels.ContainsValue(shownPanels);

            // else a tab behind another one would count as the Original layout until it is shown again
            if ((TabControl.SelectedItem as FrostyTabItem)?.Content is FrameworkElement content)
                EditorLook.SetIsUnreal(content, true);

            FrostyAssetEditor editor = (TabControl.SelectedItem as FrostyTabItem)?.Content as FrostyAssetEditor;
            EditorPanels panels = null;
            if (editor != null && !editorPanels.TryGetValue(editor, out panels))
                editorPanels.Add(editor, panels = EditorPanels.Take(editor));

            if (panels != shownPanels)
            {
                // a click in another window leaves the focus in the box, so its value would stay behind
                if (isLeft)
                    CommitTyped();
                foreach (string id in new[] { "details", "parts", "variations", "scene" })
                {
                    DockPiece piece = docks.Find(id);
                    if (piece != null)
                        piece.Content = panels != null && panels.Panels.TryGetValue(id, out FrameworkElement panel) ? panel : null;
                }
                shownPanels = panels;
            }

            docks.Refresh();
            RefreshAssetTools();
            RefreshStatus();
        }

        private void PlaceTabs()
        {
            if (!unreal)
                return;
            bool isCaption = docks.Find(DockNode.Documents).InCaption;
            // out in a window they stand in its caption, or over the asset when panels share that window
            Border target = docks.WindowOf(DockNode.Documents) != null ? documentTabs : ui.TabsHost;
            if (TabControl.Parent != target)
            {
                ControlMover.Detach(TabControl);
                target.Child = TabControl;
            }
            documentTabs.Height = target == documentTabs ? 31 : double.NaN;
            documentTabs.Padding = new Thickness(0, 0, isCaption ? 120 : 0, 0);
            documentTabs.SetResourceReference(Border.BackgroundProperty, "WindowBackground");
        }

        #endregion

        #region -- Saved setups --

        // before the plugins are loaded only the main window is filled, since theirs are panels as well
        private void LoadLayout(bool withWindows)
        {
            string start = isFirstLayout ? EditorOptionsData.GetStartLayout() : "";
            JObject saved = (JObject)layouts.GetSaved(start)?.DeepClone();
            isFirstLayout &= !withWindows;
            try
            {
                if (saved != null)
                {
                    saved["name"] = start;
                    PlaceEditor(saved);
                }
                LoadLayout(saved ?? layouts.GetLast() ?? layouts.GetNewest(), withWindows);
            }
            catch (Exception ex)
            {
                LoadLayout(null, withWindows);
                if (!panelsLoaded)
                    return;
                App.Logger.LogWarning("The saved places of the panels couldn't be read, so they are back where they started: {0}", ex.Message);
                QueueStoreLayout();
            }
        }

        private void LoadLayout(JObject saved, bool withWindows)
        {
            JObject layout = saved ?? LayoutStore.Build(LayoutStore.DefaultName, DockArea);
            layoutName = (string)saved?["name"] ?? LayoutStore.DefaultName;
            LoadPanels(layout, withWindows);
            AfterLayoutChange();
            layoutTimer.Stop();
            if (withWindows)
                layoutTimer.Start();
        }

        private void LoadPanels(JObject layout, bool withWindows)
        {
            bool isApart = (bool?)layout["apart"] ?? false;
            if (withWindows)
                layout = DockManager.For(layout, DockScreen.NamesOf(DockScreen.TakenFrom(this)));
            bool isLost = withWindows && isApart && DockManager.IsLost(layout["windows"] as JArray);
            if (!withWindows || isLost)
            {
                layout = (JObject)layout.DeepClone();
                layout["windows"] = new JArray();
                SetBar(isApart);
            }
            docks.Load(layout);
            if (isLost)
                SpreadPanels();
            else if (withWindows)
                MakeRoom();
        }

        private Size DockArea
        {
            get
            {
                Size area = docks.Main.RenderSize;
                if (area.Width > 300 && area.Height > 200 && !isBar)
                    return area;
                // the window will fill the monitor, or have its last size
                Rect work = SystemParameters.WorkArea;
                return new Size(work.Width, work.Height - BarHeight - 32);
            }
        }

        private void AfterLayoutChange()
        {
            if (!unreal)
                return;
            if (docks.Windows.Count > 0 || panelsLoaded)
                SetBar(docks.IsApart);
            ui.LayoutText.Text = "Layout: " + layoutName + (docks.IsApart ? ", Floating" : "");
            ui.BrowserText.Text = InDrawer ? "Content Drawer" : "Content Browser";
            ui.BrowserButton.ToolTip = InDrawer ? "Slide the Content Browser up, or down again (Ctrl+Space)" : "Hide the Content Browser, or show it again where it was. Ctrl+Space goes to its search";
            if (drawerOpen && docks.IsOpen("cb"))
                CloseDrawer();
            PlaceTabs();
        }

        private void QueueStoreLayout()
        {
            AfterLayoutChange();
            layoutTimer.Stop();
            layoutTimer.Start();
        }

        private void StoreLayout()
        {
            layoutTimer.Stop();
            if (!unreal || !panelsLoaded || areMonitorsNew)
                return;
            layouts.SetLast(layoutName, docks.Save());
            if (isBar)
                StoreBar();
        }

        private void UseLayout(string name)
        {
            CloseDrawer();
            JObject saved = layouts.GetSaved(name);
            layoutName = name;
            // panels in windows stay there and take on the arrangement. A saved one comes back the way it was, in one window or in many
            if (docks.IsApart && saved == null)
            {
                docks.Rearrange(LayoutStore.Build(name, DockArea), DockArea);
                if (name == LayoutStore.DefaultName)
                {
                    docks.ForgetApart();
                    SpreadPanels();
                }
            }
            else
                LoadPanels(saved ?? LayoutStore.Build(name, DockArea), true);
            QueueStoreLayout();
            if (saved == null)
                return;
            PlaceEditor(saved);
            MakeRoom();
        }

        private static bool HasWindows(JObject layout) => ((bool?)layout["apart"] ?? false) || (layout["windows"] as JArray)?.Count > 0;

        // a saved arrangement also has the place of the main window, for the monitors it was saved on
        private void PlaceEditor(JObject layout)
        {
            if ((string)layout["editor"]?["monitors"] != DockScreen.Arrangement || !TryReadBounds((string)layout["editor"]["bounds"] ?? "", out Int32Rect bounds))
                return;
            bool isMaximized = (bool?)layout["editor"]["max"] ?? false;
            if ((bool?)layout["apart"] ?? false)
            {
                KeepBar(BoundsText(bounds));
            }
            else
            {
                Config.Add(BoundsKey, BoundsText(bounds));
                Config.Add(MaximizedKey, isMaximized);
            }
            if (!IsLoaded || (!isBar && isMaximized && WindowState == WindowState.Maximized && DockScreen.AreaOf(bounds) == DockScreen.AreaOf(DockScreen.GetBounds(this))))
                return;
            WindowState = WindowState.Normal;
            RestoreWindowBounds();
        }

        private JObject SaveWithEditor()
        {
            JObject layout = docks.Save();
            // it counts as it is, wherever the Scenery Editor is by then
            layout["byHand"] = true;
            layout.Remove("taken");
            layout.Remove("otherwise");
            StoreWindowBounds();
            layout["editor"] = new JObject
            {
                ["monitors"] = DockScreen.Arrangement,
                ["bounds"] = isBar ? BoundsText(DockScreen.GetBounds(this)) : Config.Get<string>(BoundsKey, ""),
                ["max"] = !isBar && m_wasMaximized
            };
            return layout;
        }

        private void ResetLayout()
        {
            bool isApart = docks.IsApart;
            docks.ForgetApart();
            UseLayout(LayoutStore.BuiltIn.Contains(layoutName) || layouts.GetSaved(layoutName) != null ? layoutName : LayoutStore.DefaultName);
            if (isApart && docks.IsApart && !HasWindows(layouts.GetSaved(layoutName) ?? new JObject()))
                SpreadPanels();
        }

        private void SaveLayoutAs()
        {
            NameWindow window = new NameWindow("Save This Layout", "Name for this arrangement of the panels", LayoutStore.BuiltIn.Contains(layoutName) ? "" : layoutName,
                name => LayoutStore.BuiltIn.Contains(name, StringComparer.OrdinalIgnoreCase) ? "That name belongs to a layout that comes with the Editor. Please pick another one." : null) { Owner = this };
            if (window.ShowDialog() != true)
                return;
            layoutName = window.PickedName;
            layouts.SetSaved(layoutName, SaveWithEditor());
            docks.OnArranged();
        }

        private void DeleteLayout(string name)
        {
            if (FrostyMessageBox.Show("Delete the saved layout \"" + name + "\"?", "Universal Frosty Editor", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;
            if (name == EditorOptionsData.GetStartLayout())
                EditorOptionsData.SetStartLayout("");
            layouts.SetSaved(name, null);
            if (layoutName == name)
                layoutName = LayoutStore.DefaultName;
            QueueStoreLayout();
        }

        public void PullApart()
        {
            if (!unreal || docks.IsApart)
                return;
            CloseDrawer();
            StoreWindowBounds();
            // the panels come up around the Editor, so their old places only count on that monitor
            if (TryReadBar(out Int32Rect bar) && DockScreen.AreaOf(bar) != DockScreen.AreaOf(DockScreen.GetBounds(this)))
            {
                docks.ForgetApart(false);
                KeepBar(null);
            }
            SpreadPanels();
        }

        private void SpreadPanels()
        {
            double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            List<System.Windows.Forms.Screen> taken = DockScreen.TakenFrom(this);
            List<System.Drawing.Rectangle> areas = DockScreen.UsedBy(this).Where(screen => !taken.Contains(screen)).Select(screen => screen.WorkingArea).ToList();
            // the places from the last time can stay when the Scenery Editor isn't in their way
            string names = taken.Count > 0 && !docks.IsApart && docks.HasLast && !docks.IsOn(taken) ? docks.Taken : DockScreen.NamesOf(taken);
            docks.PullApart(LayoutStore.Spread(areas, (int)Math.Ceiling((BarHeight + 2) * FrostyFontScale.Scale * scale), FrostyFontScale.Scale * scale), DockArea, layoutName != LayoutStore.DefaultName, names);
        }

        // the Scenery Editor opened where panels are, or closed and left its monitor to them again
        private void MakeRoom()
        {
            List<System.Windows.Forms.Screen> taken = DockScreen.TakenFrom(this);
            // a minimized Editor does it once it is back, or the panels would come up without it
            isRoomDue = WindowState == WindowState.Minimized;
            if (isRoomDue || areMonitorsNew || !docks.IsApart || DockScreen.NamesOf(taken) == docks.Taken || (taken.Count > 0 && !docks.IsOn(taken)))
                return;
            SpreadPanels();
        }

        #region -- First start setup --

        public bool IsApart => unreal && docks.IsApart;

        public bool IsDimmed
        {
            set
            {
                isDimmed = value;
                mainGrid.Opacity = value ? 0.45 : 1;
                if (docks == null)
                    return;
                foreach (DockWindow window in docks.Windows)
                {
                    window.Site.Opacity = mainGrid.Opacity;
                    DockScreen.Lock(window, value);
                }
            }
        }
        private bool isDimmed;

        public void SetLayout(string layout)
        {
            if (layout == EditorOptionsData.GetLayout())
                return;
            EditorOptionsData.SetLayout(layout);
            EditorOptionsData.ApplyTheme();
            ApplyLayout();
        }

        public void SetApart(bool isApart, bool fromStart)
        {
            if (!unreal)
                return;
            if (docks.IsApart && !isApart)
                docks.PullTogether();
            if (fromStart)
                docks.ForgetApart();
            if (isApart && docks.IsApart && fromStart)
                SpreadPanels();
            else if (isApart)
                PullApart();
            IsDimmed = isDimmed;
        }

        public void SetAutosave(bool isOn)
        {
            Config.Add("AutosaveEnabled", isOn);
            ApplyAutosaveOptions();
            RefreshStatus();
        }

        // the windows as they are, or how the panels sit in one window on the main monitor
        internal IEnumerable<KeyValuePair<string, Int32Rect>> GetWindowPlan(bool isApart)
        {
            if (isApart && IsApart)
            {
                yield return new KeyValuePair<string, Int32Rect>("Menus and toolbar", DockScreen.GetBounds(this));
                foreach (DockWindow window in docks.Windows)
                {
                    List<DockPiece> inside = window.Site.Root?.Groups.SelectMany(group => group.Ids).Select(docks.Find).Where(piece => piece != null).ToList() ?? new List<DockPiece>();
                    if (inside.Count > 0)
                        yield return new KeyValuePair<string, Int32Rect>(inside[0].Title + (inside.Count > 1 ? " and more" : ""), window.Bounds);
                }
                yield break;
            }

            System.Drawing.Rectangle area = DockScreen.ScreenOf(this).WorkingArea;
            foreach ((string name, double x, double y, double width, double height) in new[] { ("Menus and toolbar", 0, 0, 1, 0.08), ("Parts and Variations", 0, 0.08, 0.13, 0.6), ("Open Assets", 0.13, 0.08, 0.65, 0.6), ("Details", 0.78, 0.08, 0.22, 0.6), ("Content Browser", 0, 0.68, 0.78, 0.32), ("References and more", 0.78, 0.68, 0.22, 0.32) })
                yield return new KeyValuePair<string, Int32Rect>(name, new Int32Rect((int)(area.X + area.Width * x), (int)(area.Y + area.Height * y), (int)(area.Width * width), (int)(area.Height * height)));
        }

        #endregion

        // with every panel in its own window, this one is only the bar with the menus, the toolbar and the status row
        private void SetBar(bool value)
        {
            if (isBar == value)
                return;
            // a maximized window would keep the height of the bar
            if (!value)
                WindowState = WindowState.Normal;
            Int32Rect area = IsLoaded ? DockScreen.AreaOf(DockScreen.GetBounds(this)) : new Int32Rect();
            if (value)
                StoreWindowBounds();
            else if (IsLoaded)
                StoreBar();

            isBar = value;
            ui.TabsRow.Height = new GridLength(value ? 0 : 32);
            ui.Logo.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            if (Template?.FindName("windowIcon", this) is UIElement icon)
                icon.Visibility = value ? Visibility.Visible : Visibility.Hidden;
            // the panels come in once the window has its size again
            GridLength full = new GridLength(1, GridUnitType.Star);
            ui.DockRow.Height = value || IsLoaded ? new GridLength(0) : full;
            unrealMenuHost.Margin = new Thickness(value ? 0 : 26, 0, 0, 0);

            if (value)
            {
                WindowState = WindowState.Normal;
                double height = BarHeight * FrostyFontScale.Scale;
                MinHeight = height;
                MaxHeight = height;
                Height = height;
                if (IsLoaded)
                    PlaceBar(area);
            }
            else
            {
                MaxHeight = double.PositiveInfinity;
                MinHeight = 250;
                if (!IsLoaded)
                    return;
                // it stays on the monitor it is on now
                if (TryReadBounds(Config.Get<string>(BoundsKey, ""), out Int32Rect bounds))
                    Config.Add(BoundsKey, BoundsText(DockScreen.OnMonitor(bounds, area)));
                RestoreWindowBounds();
                ui.DockRow.Height = full;
            }
        }

        // a maximized bar goes across its monitor and stays a normal window
        private void Unreal_StateChanged(object sender, EventArgs e)
        {
            if (areMonitorsNew && WindowState != WindowState.Minimized)
                monitorTimer.Start();
            if (isRoomDue && WindowState != WindowState.Minimized)
                WhenFree(MakeRoom);
            if (!isBar || WindowState != WindowState.Maximized)
                return;
            Int32Rect area = DockScreen.AreaOf(DockScreen.GetBounds(this));
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                if (!isBar)
                    return;
                WindowState = WindowState.Normal;
                DockScreen.SetBounds(this, new Int32Rect(area.X, area.Y, area.Width, DockScreen.GetBounds(this).Height));
            }));
        }

        // the place only counts for the monitors it was picked on
        private void StoreBar()
        {
            if (WindowState == WindowState.Minimized || areMonitorsNew)
                return;
            barPlace = DockScreen.GetBounds(this);
            KeepBar(BoundsText(barPlace));
        }

        private IntPtr BarWndProc(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (isBar && !areMonitorsNew && DockScreen.IsMovedByHand(message, lParam))
            {
                layoutTimer.Stop();
                layoutTimer.Start();
            }
            return IntPtr.Zero;
        }

        private static IEnumerable<string> BarPlaces => Config.Get<string>(BarBoundsKey, "").Split(';').Where(place => place.Contains("|"));

        private static void KeepBar(string bounds)
        {
            string start = DockScreen.Arrangement + "|";
            IEnumerable<string> others = BarPlaces.Where(place => !place.StartsWith(start, StringComparison.Ordinal));
            Config.Add(BarBoundsKey, string.Join(";", (bounds == null ? others : new[] { start + bounds }.Concat(others)).Take(8)));
        }

        private bool TryReadBar(out Int32Rect bounds)
        {
            string start = DockScreen.Arrangement + "|";
            bounds = new Int32Rect();
            return BarPlaces.FirstOrDefault(place => place.StartsWith(start, StringComparison.Ordinal)) is string stored && TryReadBounds(stored.Substring(start.Length), out bounds);
        }

        private void PlaceBar()
        {
            System.Drawing.Rectangle area = DockScreen.NearestTo(DockScreen.GetBounds(this)).WorkingArea;
            PlaceBar(new Int32Rect(area.X, area.Y, area.Width, area.Height));
        }

        private void PlaceBar(Int32Rect area)
        {
            double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            Int32Rect bounds = new Int32Rect(area.X, area.Y, area.Width, (int)Math.Round(BarHeight * FrostyFontScale.Scale * scale));
            if (TryReadBar(out Int32Rect saved))
            {
                bounds = DockScreen.OnScreen(new Int32Rect(saved.X, saved.Y, saved.Width, bounds.Height));
                // a maximized one was saved with its edges past the monitor
                Int32Rect its = DockScreen.AreaOf(bounds);
                int over = its.X - bounds.X;
                if (over > 0 && over <= 16 && Math.Abs(bounds.Width - its.Width - 2 * over) <= 2)
                    bounds = new Int32Rect(its.X, Math.Max(bounds.Y, its.Y), its.Width, bounds.Height);
            }
            DockScreen.SetBounds(this, bounds);
        }

        // other monitors were connected or switched off. That comes in steps, and Windows moves or minimizes what was there itself
        private void Unreal_MonitorsChanged(object sender, EventArgs e)
        {
            areMonitorsNew = true;
            monitorTimer.Stop();
            monitorTimer.Start();
        }

        private void UseMonitors()
        {
            // a minimized Editor does it once it is back
            if (!areMonitorsNew || WindowState == WindowState.Minimized)
                return;
            areMonitorsNew = false;
            // the bar only stays if its monitor did, and it wasn't somewhere else with these before
            bool barStays = !TryReadBar(out _) && DockScreen.GetBounds(this) == barPlace && DockScreen.IsReachable(barPlace);
            if (isBar && !barStays)
                PlaceBar();
            JObject last = layouts.GetLast();
            bool isOtherLayout = (string)last?["name"] != layoutName;
            // back to how it was with these monitors
            if (last != null && !isOtherLayout && ((bool?)last["apart"] ?? false) == docks.IsApart)
                LoadLayout(true);
            else
            {
                // another layout was picked since then, or the panels went together or apart: that stays, and only their places come back
                bool isSpread = !docks.IsArranged;
                bool isBack = last != null && docks.Recall(last, isOtherLayout, DockScreen.NamesOf(DockScreen.TakenFrom(this)));
                bool isNew = !isBack && (isSpread || DockManager.IsLost(layouts.GetNewest()?["windows"] as JArray));
                if (isNew)
                    docks.ForgetApart(false);
                if (docks.IsApart && (isBack || isNew))
                    SpreadPanels();
            }
            docks.BringOnScreen();
            if (isBar && !barStays)
                PlaceBar();
            MakeRoom();
            QueueStoreLayout();
        }

        private void Unreal_SceneryPlaced(object sender, EventArgs e) => WhenFree(MakeRoom);

        // windows made now would work behind an open dialog
        private void WhenFree(Action move)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
            {
                while (ComponentDispatcher.IsThreadModal)
                    await Task.Delay(500);
                if (unreal && panelsLoaded && !docks.IsOver)
                    move();
            }));
        }

        private void Docks_WindowCreated(object sender, DockWindow window)
        {
            // the Editor's shortcuts work in every window
            window.CommandBindings.AddRange(CommandBindings);
            window.PreviewKeyDown += Unreal_PreviewKeyDown;
            window.PreviewKeyDown += History_PreviewKeyDown;
            window.PreviewGotKeyboardFocus += KeepPicked;
            window.PreviewMouseDown += MouseBackOrForward;
            TakeFiles(window);
            window.Resources.MergedDictionaries.Add(ui.Resources);
            EditorLook.SetIsUnreal(window, true);
        }

        #endregion

        #region -- Content Browser --

        private void Unreal_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                SearchBrowser();
            }
            else if (e.Key == Key.P && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                OpenFind((Window)sender);
            }
            else if (e.Key == Key.Escape && drawerOpen && !dataExplorer.IsListingSearches)
            {
                e.Handled = true;
                CloseDrawer();
            }
        }

        private bool InDrawer => docks.HasDrawer && !docks.IsOpen("cb") && !isBar;

        // hides it where it is and brings it back there. In a layout without a place for it, it slides up from the status row
        private void ToggleBrowser()
        {
            if (drawerOpen)
                CloseDrawer();
            else if (InDrawer)
                OpenDrawer();
            else if (docks.IsSeen("cb"))
                docks.Hide("cb");
            else
                docks.Unhide("cb");
            ui.BrowserButton.IsChecked = drawerOpen;
        }

        private void SearchBrowser()
        {
            if (drawerOpen)
                CloseDrawer();
            else if (InDrawer)
                OpenDrawer();
            else
                FindInBrowser();
        }

        private void ToggleLog()
        {
            if (docks.IsSeen("log"))
                docks.StepBack("log");
            else
                docks.Show("log");
        }

        private void FindInBrowser()
        {
            if (!unreal)
            {
                dataExplorer.FocusFilter();
                return;
            }
            FrostyDataExplorer explorer = m_currentExplorer == legacyExplorer && legacyExplorer.IsVisible ? legacyExplorer : dataExplorer;
            ShowExplorer(explorer);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(explorer.FocusFilter));
        }

        private void ShowBrowser()
        {
            if (InDrawer)
                OpenDrawer();
            else
                docks.Show("cb");
        }

        private void OpenDrawer()
        {
            if (drawerOpen)
                return;
            drawerOpen = true;
            DockPiece browser = docks.Find("cb");
            browser.IsBorrowed = true;
            ControlMover.Detach(browser.Host);
            browser.Host.Visibility = Visibility.Visible;
            ui.DrawerHost.Child = browser.Host;
            ui.DrawerHost.Height = Math.Max(220, Math.Round(ui.DockHost.ActualHeight * 0.46));
            ui.DrawerHost.Visibility = Visibility.Visible;
            ui.BrowserButton.IsChecked = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(dataExplorer.FocusFilter));
        }

        private void CloseDrawer()
        {
            if (!drawerOpen)
                return;
            drawerOpen = false;
            DockPiece browser = docks.Find("cb");
            ui.DrawerHost.Child = null;
            ui.DrawerHost.Visibility = Visibility.Collapsed;
            ui.BrowserButton.IsChecked = false;
            browser.IsBorrowed = false;
            docks.Refresh();
        }

        private void LocateAsset(AssetEntry entry)
        {
            if (entry == null)
                return;
            FrostyDataExplorer explorer = entry is EbxAssetEntry ? dataExplorer : legacyExplorer;
            ShowExplorer(explorer);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => explorer.SelectAsset(entry)));
        }

        #endregion

        #region -- Toolbar, menus and status row --

        private ToolbarItem FindToolbarItem(string text) => (AssetEditorToolbarItems.ItemsSource as IEnumerable<ToolbarItem>)?.FirstOrDefault(item => item.Text == text);

        private void RefreshAssetTools()
        {
            AssetEntry entry = GetOpenedAssetEntry();
            FrostyAssetEditor editor = (TabControl.SelectedItem as FrostyTabItem)?.Content as FrostyAssetEditor;
            ui.AssetTools.Visibility = ui.AssetSeparator.Visibility = entry != null ? Visibility.Visible : Visibility.Collapsed;
            if (entry == null)
                return;

            bool isEbx = entry is EbxAssetEntry;
            // these work on the project's version, not on the unmodified one shown
            bool showsOther = entry.IsModified && editor?.IsReadOnly == true;
            ToolbarItem import = FindToolbarItem("Import"), export = FindToolbarItem("Export");
            ui.ImportButton.IsEnabled = import?.IsEnabled ?? (isEbx && editor?.IsReadOnly != true);
            ui.ExportButton.IsEnabled = export?.IsEnabled ?? (isEbx && !showsOther);
            ui.InstancesButton.IsEnabled = FindToolbarItem("View Instances")?.IsEnabled ?? false;
            ui.DuplicateButton.IsEnabled = isEbx && FindContextItem("Duplicate") != null;
            ui.RevertButton.IsEnabled = entry.IsModified && !showsOther;
            ui.AssetToolItems.ItemsSource = (AssetEditorToolbarItems.ItemsSource as IEnumerable<ToolbarItem>)?.Where(item => item.Text != "Import" && item.Text != "Export" && item.Text != "View Instances").ToList();
        }

        // the viewer's own Import or Export knows more than the one of the list, such as the options for a mesh
        private void RunOnOpenAsset(string text, Action<EbxAssetEntry> usual)
        {
            CommitTyped();
            ToolbarItem item = FindToolbarItem(text);
            if (item != null)
                item.Command.Execute(null);
            else if (GetOpenedAssetEntry() is EbxAssetEntry entry)
                usual(entry);
        }

        private static DataExplorerContextMenuExtension FindContextItem(string name) => App.PluginManager?.DataExplorerContextMenuExtensions.FirstOrDefault(item => item.ContextItemName == name);

        // entries of plugins work on the asset picked in the list
        private void RunContextItem(string name, EbxAssetEntry entry)
        {
            DataExplorerContextMenuExtension item = FindContextItem(name);
            if (item == null || entry == null)
                return;
            CommitTyped();
            EbxAssetEntry picked = App.SelectedAsset;
            App.SelectedAsset = entry;
            try
            {
                item.ContextItemClicked.Execute(null);
            }
            finally
            {
                // Duplicate picks the copy
                if (App.SelectedAsset == entry)
                    App.SelectedAsset = picked;
            }
        }

        private MenuItem FindMenuItem(string header) => menu.Items.OfType<MenuItem>().Where(top => !unrealMenuItems.Contains(top)).SelectMany(top => top.Items.OfType<MenuItem>()).FirstOrDefault(item => item.Header as string == header);

        private void RunMenuItem(string header)
        {
            MenuItem item = FindMenuItem(header);
            if (item?.Command != null && item.Command.CanExecute(item.CommandParameter))
                item.Command.Execute(item.CommandParameter);
        }

        private MenuItem WindowMenu => menu.Items.OfType<MenuItem>().First(item => item.Header as string == "Window");

        // File, Asset, View, Tools, the game's own, Window, Help
        private void ArrangeMenus()
        {
            List<object> own = menu.Items.Cast<object>().Where(unrealMenuItems.Contains).ToList();
            List<object> usual = menu.Items.Cast<object>().Except(own).ToList();
            if (usualMenuOrder == null || !usualMenuOrder.SequenceEqual(usual))
                usualMenuOrder = (usualMenuOrder ?? new List<object>()).Where(usual.Contains).Concat(usual.Where(item => usualMenuOrder?.Contains(item) != true)).ToList();

            int Place(object item)
            {
                switch ((item as MenuItem)?.Header as string)
                {
                    case "File": return 0;
                    case "Edit": return 1;
                    case "Asset": return 2;
                    case "View": return 3;
                    case "Tools": return 4;
                    case "Window": return 6;
                    case "Themes": return 7;
                    case "Help": return 8;
                    default: return 5;
                }
            }

            List<object> wanted = usualMenuOrder.Concat(own).OrderBy(Place).ToList();
            menu.Items.Clear();
            foreach (object item in wanted)
                menu.Items.Add(item);

            WindowMenu.SubmenuOpened -= WindowMenu_Opened;
            WindowMenu.SubmenuOpened += WindowMenu_Opened;
            foreach (MenuItem item in menu.Items.OfType<MenuItem>())
                SetToolIcons(item);
        }

        private static readonly Dictionary<string, string> menuIcons = new Dictionary<string, string>
        {
            { "New", "file-plus-2" }, { "Open", "folder-open" }, { "Open Recent", "history" }, { "Recent", "history" }, { "Save", "save" }, { "Save As", "save-all" }, { "Import Project...", "file-input" }, { "Import Folder...", "folder-input" },
            { "Export to Mod", "package-check" }, { "Select Game", "gamepad-2" }, { "Exit", "log-out" }, { "Manage ModData", "database" }, { "Batch Export...", "folder-output" }, { "Open Config", "file-cog" }, { "Options", "settings" },
            { "Close All Documents", "x-square" }, { "Guides", "book-open" }, { "Guided Tours", "compass" }, { "First Start Setup...", "wand-sparkles" }, { "About Universal Frosty Editor", "info" }, { "Scenery Editor Report", "castle" },
            { "Export EBX to XML", "file-code-2" }, { "Kit Previewer", "shirt" }, { "Refresh MeshVariations", "refresh-cw" }, { "Refresh Root Instance Ebx Entries", "refresh-cw" }, { "Unify Assets", "merge" }, { "Clear Recents", "trash-2" },
        };

        private void SetToolIcons(MenuItem parent)
        {
            foreach (MenuItem item in parent.Items.OfType<MenuItem>())
            {
                string icon = AssetKind.IconOfTool(item.Header as string) ?? (item.Header is string text && menuIcons.TryGetValue(text, out string own) ? own : null);
                if (icon != null && !(item.Icon is FrostyLineIcon))
                    mover.Set(item, MenuItem.IconProperty, new FrostyLineIcon { Kind = icon });
                SetToolIcons(item);
            }
        }

        internal static MenuItem Entry(string text, string icon, Action action, string keys = null)
        {
            MenuItem item = new MenuItem { Header = text, InputGestureText = keys ?? "", Icon = icon == null ? null : new FrostyLineIcon { Kind = icon } };
            item.Click += (s, e) =>
            {
                if (e.OriginalSource == item)
                    action();
            };
            return item;
        }

        // the entries of the list's right-click menu, for the asset picked there
        private void FillAssetMenu()
        {
            if (unrealMenuItems.OfType<MenuItem>().Any(item => item.Header as string == "Asset"))
                return;

            MenuItem asset = new MenuItem { Header = "Asset" };
            unrealMenuItems.Add(asset);
            menu.Items.Add(asset);
            asset.Items.Add(new MenuItem { Header = "-" });
            asset.SubmenuOpened += (s, e) =>
            {
                if (e.OriginalSource != asset)
                    return;
                asset.Items.Clear();
                EbxAssetEntry picked = dataExplorer.SelectedAsset as EbxAssetEntry ?? GetOpenedAssetEntry() as EbxAssetEntry;
                MenuItem name = new MenuItem { Header = new TextBlock { Text = picked == null ? "Pick an asset in the Content Browser first" : picked.Filename }, IsEnabled = false };
                asset.Items.Add(name);
                asset.Items.Add(new Separator());
                if (picked == null)
                    return;

                AddAssetEntries(asset.Items, picked);
            };
        }

        private void AddAssetEntries(ItemCollection items, EbxAssetEntry picked)
        {
            items.Add(Entry("Open", "external-link", () => OpenAsset(picked)));
            AddNewTabEntry(items, picked);
            items.Add(Entry("Open Unmodified", "file-lock-2", () => OpenAsset(picked, true, true)));
            items.Add(new Separator());
            items.Add(Entry("Import...", "download", () => ImportAsset(picked)));
            items.Add(Entry("Export...", "upload", () => ExportAsset(picked)));
            List<AssetEntry> selected = dataExplorer.GetSelectedListAssets();
            if (BatchExporter.IsAvailable && selected.Any(BatchExporter.CanExport))
                items.Add(Entry("Export Selected...", "files", () => BatchExportWindow.ShowForSelection(selected, false)));
            if (BatchExporter.IsAvailable && selected.Any(BatchExporter.IsMesh))
                items.Add(Entry("Export With Textures...", "images", () => BatchExportWindow.ShowForSelection(selected, true)));
            items.Add(new Separator());
            MenuItem revert = Entry("Revert", "rotate-ccw", () => RevertAsset(picked));
            revert.IsEnabled = picked.IsModified;
            items.Add(revert);
            AddBookmarkEntries(items, picked);
            items.Add(Entry("Show in Content Browser", "locate", () => LocateAsset(picked)));
            items.Add(Entry("Copy Path", "clipboard", () => CopyPath(picked)));

            if (App.PluginManager.DataExplorerContextMenuExtensions.Any())
                items.Add(new Separator());
            foreach (DataExplorerContextMenuExtension extension in App.PluginManager.DataExplorerContextMenuExtensions)
            {
                MenuItem item = Entry(extension.ContextItemName, extension.ContextItemName == "Duplicate" ? "copy-plus" : null, () => RunContextItem(extension.ContextItemName, picked));
                if (item.Icon == null)
                    item.Icon = new Image { Source = extension.Icon };
                items.Add(item);
            }
        }

        private static readonly Dictionary<string, string> browserIcons = new Dictionary<string, string>
        {
            { "Open", "external-link" }, { "Open in New Tab", "file-plus-2" }, { "Open Unmodified", "file-lock-2" }, { "Revert", "rotate-ccw" }, { "Export", "upload" }, { "Import", "download" }, { "Duplicate", "copy-plus" },
            { "Export Selected...", "files" }, { "Export With Textures...", "images" }, { "Export Folder...", "folder-output" },
        };

        // the right-click menus of the lists
        private void FillBrowserMenus()
        {
            foreach (MenuItem item in new[] { dataExplorer.AssetContextMenu, dataExplorer.FolderContextMenu, legacyExplorer.AssetContextMenu }.Where(list => list != null).SelectMany(list => list.Items.OfType<MenuItem>()))
            {
                if (item.Header is string text && browserIcons.TryGetValue(text, out string icon) && !(item.Icon is FrostyLineIcon))
                    mover.Set(item, MenuItem.IconProperty, new FrostyLineIcon { Kind = icon });
            }

            ItemCollection items = dataExplorer.AssetContextMenu.Items;
            if (items.Cast<object>().Any(unrealMenuItems.Contains))
                return;
            List<object> added = new List<object> { new Separator() };
            if (docks.Find("bundles") != null)
                added.Add(Entry("Show Its Bundles", "package", () => docks.Show("bundles")));
            if (docks.Find("refs") != null)
                added.Add(Entry("Show Its References", "git-fork", () => docks.Show("refs")));
            MenuItem add = Entry("Add Bookmark", "bookmark-plus", AddPickedBookmarks, "Ctrl+B");
            MenuItem remove = Entry("Remove Bookmark", "bookmark", RemovePickedBookmarks, "Ctrl+Shift+B");
            MenuItem revert = items.OfType<MenuItem>().FirstOrDefault(item => item.Header as string == "Revert");
            if (revert != null)
                mover.Set(revert, IsEnabledProperty, true);
            remove.Loaded += (s, e) =>
            {
                if (revert != null)
                    revert.IsEnabled = dataExplorer.SelectedAsset?.IsModified == true;
                bool isBookmarked = dataExplorer.SelectedAsset != null && FindBookmarks(dataExplorer.SelectedAsset).Any();
                add.Visibility = isBookmarked ? Visibility.Collapsed : Visibility.Visible;
                remove.Visibility = isBookmarked ? Visibility.Visible : Visibility.Collapsed;
            };
            added.Add(add);
            added.Add(remove);
            added.Add(Entry("Copy Path", "clipboard", () => CopyPath(dataExplorer.SelectedAsset)));
            foreach (object item in added)
                items.Add(item);
            unrealMenuItems.AddRange(added);
        }

        #region -- Bookmarks --

        private void UseBookmarks(BookmarkTree tree)
        {
            tree.Locate = LocateAsset;
            tree.Changed += (s, e) => StoreBookmarks();
        }

        private void StoreBookmarks()
        {
            UpdateBookmarkFilters();
            Bookmarks.BookmarkDb.SaveDb();
        }

        private void AddBookmarkEntries(ItemCollection items, AssetEntry asset)
        {
            if (FindBookmarks(asset).Any())
                items.Add(Entry("Remove Bookmark", "bookmark", RemovePickedBookmarks, "Ctrl+Shift+B"));
            else
                items.Add(Entry("Add Bookmark", "bookmark-plus", AddPickedBookmarks, "Ctrl+B"));
        }

        private List<AssetEntry> AssetsToBookmark()
        {
            List<AssetEntry> picked = m_currentExplorer.GetSelectedListAssets();
            if (picked.Count == 0 && (m_currentExplorer.SelectedAsset ?? (m_currentExplorer == dataExplorer ? GetOpenedAssetEntry() : null)) is AssetEntry one)
                picked.Add(one);
            return picked;
        }

        private static IEnumerable<Bookmarks.BookmarkItem> AllBookmarks(IEnumerable<Bookmarks.BookmarkItem> items) => items.SelectMany(item => new[] { item }.Concat(AllBookmarks(item.Children)));

        private static List<Bookmarks.BookmarkItem> FindBookmarks(AssetEntry asset)
        {
            return AllBookmarks(Bookmarks.BookmarkDb.CurrentContext.Bookmarks).Where(item => item.Target is Bookmarks.AssetBookmarkTarget && item.Text.Equals(asset.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        private void AddPickedBookmarks() => AddBookmarks(AssetsToBookmark());

        private void AddBookmarks(List<AssetEntry> picked)
        {
            List<AssetEntry> added = picked.Where(asset => FindBookmarks(asset).Count == 0).ToList();
            if (added.Count == 0)
            {
                App.NotificationManager.Show(picked.Count == 0 ? "Pick an asset in the Content Browser first" : picked.Count == 1 ? picked[0].Filename + " is bookmarked already" : "These assets are bookmarked already");
                return;
            }

            Bookmarks.BookmarkItem folder = bookmarksPanel.IsVisible && bookmarksPanel.Tree.Context == Bookmarks.BookmarkDb.CurrentContext ? bookmarksPanel.Tree.PickedFolder : null;
            foreach (AssetEntry asset in added)
                (folder?.Children ?? Bookmarks.BookmarkDb.CurrentContext.Bookmarks).Add(new Bookmarks.BookmarkItem(new Bookmarks.AssetBookmarkTarget(asset), folder));
            if (folder != null)
                folder.IsExpanded = true;
            StoreBookmarks();
            App.NotificationManager.Show("Bookmarked " + (added.Count == 1 ? added[0].Filename : added.Count + " assets") + (folder == null ? "" : " in " + folder.Name));
        }

        // in the list of bookmarks its picked row, elsewhere the bookmarks of the picked assets
        private void RemovePickedBookmarks()
        {
            BookmarkTree tree = new[] { bookmarksPanel.Tree, browserSide.Tree }.FirstOrDefault(list => list.IsKeyboardFocusWithin && list.Picked != null);
            if (tree != null)
            {
                tree.Remove(tree.Picked);
                return;
            }

            RemoveBookmarks(AssetsToBookmark());
        }

        private void RemoveBookmarks(List<AssetEntry> picked)
        {
            List<Bookmarks.BookmarkItem> found = picked.SelectMany(FindBookmarks).ToList();
            foreach (Bookmarks.BookmarkItem item in found)
                (item.Parent?.Children ?? Bookmarks.BookmarkDb.CurrentContext.Bookmarks).Remove(item);
            if (found.Count == 0)
                return;
            StoreBookmarks();
            App.NotificationManager.Show(found.Count == 1 ? "Removed the bookmark of " + BookmarkNameConverter.NameOf(found[0]) : "Removed " + found.Count + " bookmarks");
        }

        #endregion

        private static void CopyPath(AssetEntry entry)
        {
            if (entry != null)
                FrostyClipboard.Current.SetText(entry.Name);
        }

        private void WindowMenu_Opened(object sender, RoutedEventArgs e)
        {
            MenuItem window = WindowMenu;
            if (e.OriginalSource != window)
                return;
            foreach (object old in window.Items.Cast<object>().Where(unrealMenuItems.Contains).ToList())
            {
                window.Items.Remove(old);
                unrealMenuItems.Remove(old);
            }

            List<object> added = new List<object>();
            foreach (DockPiece piece in docks.Pieces.Where(piece => !piece.IsDocuments))
            {
                MenuItem item = Entry(piece.Title, piece.Kind, () => TogglePanel(piece));
                if (docks.IsOpen(piece.Id))
                    item.Icon = new FrostyLineIcon { Kind = "check" };
                item.ToolTip = piece.About;
                added.Add(item);
            }
            added.Add(new Separator());
            AddLayoutEntries(added);
            added.Add(new Separator());

            for (int i = 0; i < added.Count; i++)
                window.Items.Insert(i, added[i]);
            unrealMenuItems.AddRange(added);
        }

        private void TogglePanel(DockPiece piece)
        {
            if (docks.IsOpen(piece.Id))
                docks.Close(piece.Id);
            else
                docks.Show(piece.Id);
        }

        private void AddLayoutEntries(List<object> items)
        {
            if (docks.IsApart)
                items.Add(Entry("Everything Back in One Window", "panel-top", docks.PullTogether));
            else
                items.Add(Entry("Every Panel in Its Own Window", "app-window", PullApart));

            MenuItem pick = new MenuItem { Header = "Layouts", Icon = new FrostyLineIcon { Kind = "layout-template" } };
            FillLayouts(pick.Items);
            items.Add(pick);
            items.Add(Entry("Save This Layout...", "bookmark-plus", SaveLayoutAs));
            items.Add(Entry("Reset Layout", "rotate-ccw", ResetLayout));

            MenuItem snap = new MenuItem { Header = "Snap Floating Panels", Icon = new FrostyLineIcon { Kind = "magnet" } };
            foreach ((string value, string text, string about) in new[] { (EditorOptionsData.SnapOff, "Off", "Shift snaps"), (EditorOptionsData.SnapOnly, "Snap", "Alt to place freely"), (EditorOptionsData.SnapAndMatch, "Snap and Match the Size", "Shift keeps the size") })
                snap.Items.Add(Entry(text, value == EditorOptionsData.GetSnapping() ? "check" : null, () => EditorOptionsData.SetSnapping(value), about));
            items.Add(snap);
        }

        private void FillLayouts(ItemCollection items)
        {
            for (int i = 0; i < LayoutStore.BuiltIn.Length; i++)
            {
                string name = LayoutStore.BuiltIn[i];
                items.Add(Entry(name, name == layoutName ? "check" : null, () => UseLayout(name), LayoutStore.About[i]));
            }
            List<string> saved = layouts.SavedNames.ToList();
            if (saved.Count == 0)
                return;
            items.Add(new Separator());
            string start = EditorOptionsData.GetStartLayout();
            foreach (string name in saved)
                items.Add(Entry(name, name == layoutName ? "check" : null, () => UseLayout(name), name == start ? "at every start" : null));
            if (saved.Contains(layoutName))
            {
                bool isStart = layoutName == start;
                items.Add(new Separator());
                items.Add(Entry("Use This at Every Start", isStart ? "check" : null, () => EditorOptionsData.SetStartLayout(isStart ? "" : layoutName)));
            }
            MenuItem delete = new MenuItem { Header = "Delete a Saved Layout" };
            foreach (string name in saved)
                delete.Items.Add(Entry(name, "trash-2", () => DeleteLayout(name)));
            if (!saved.Contains(layoutName))
                items.Add(new Separator());
            items.Add(delete);
        }

        private void OpenLayoutMenu()
        {
            ContextMenu list = new ContextMenu { PlacementTarget = ui.LayoutButton, Placement = PlacementMode.Top };
            FillLayouts(list.Items);
            list.Items.Add(new Separator());
            List<object> more = new List<object>();
            AddLayoutEntries(more);
            foreach (object item in more.Where(item => (item as MenuItem)?.Header as string != "Layouts"))
                list.Items.Add(item);
            list.IsOpen = true;
        }

        private void OpenImportMenu()
        {
            ContextMenu list = new ContextMenu { PlacementTarget = ui.ImportProjectButton, Placement = PlacementMode.Bottom };
            list.Items.Add(Entry("Import Project or Mod...", "file-input", () => importProjectMenuItem_Click(this, null)));
            list.Items.Add(Entry("Import Folder...", "folder-input", () => importFolderMenuItem_Click(this, null)));
            list.IsOpen = true;
        }

        private void RefreshStatus(bool isCountNeeded = false)
        {
            if (!unreal)
                return;
            ui.AutosaveText.Text = Config.Get<bool>("AutosaveEnabled", true) ? "Autosave every " + Config.Get<int>("AutosavePeriod", 5) + " min" : "Autosave is off";
            RefreshPath();
            AssetEntry opened = GetOpenedAssetEntry();
            if (opened != null)
                ui.RevertButton.IsEnabled = opened.IsModified && !((TabControl.SelectedItem as FrostyTabItem)?.Content is FrostyAssetEditor shown && shown.IsReadOnly);
            foreach (AssetHeader header in new[] { assetHeader, tabHeader })
            {
                if (header.Entry == opened)
                    header.Refresh();
                else
                    header.Entry = opened;
            }
            // an asset without a panel for its properties shows its name above them
            tabHeader.Visibility = opened != null && !HasPanel("details") ? Visibility.Visible : Visibility.Collapsed;
            RefreshChanges(isCountNeeded);
        }

        private void RefreshPath() => ui.PathText.Text = (GetOpenedAssetEntry() ?? m_currentExplorer?.SelectedAsset)?.Name ?? "";

        // a picture keeps the color it was made with
        private void Unreal_ThemeChanged(object sender, EventArgs e)
        {
            ((FrostyTabItem)TabControl.Items[0]).Icon = LineImage("home");
        }

        // a line icon as a picture, for places that only take one
        private static ImageSource LineImage(string kind)
        {
            Pen pen = new Pen(null, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            pen.Brush = Application.Current.TryFindResource("FontColor") as Brush ?? Brushes.White;
            DrawingGroup group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
            group.Children.Add(new GeometryDrawing(null, pen, FrostyLineIcon.GetShape(kind)));
            DrawingImage image = new DrawingImage(group);
            image.Freeze();
            return image;
        }

        #endregion
    }
}
