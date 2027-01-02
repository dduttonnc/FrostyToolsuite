using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Mod;
using Frosty.Core.Windows;
using FrostySdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace FrostyModManager
{
    // [Fork] the Unreal layout (Options > Theme > Layout): the usual controls moved into UnrealLayout, so every layout runs the same code
    public partial class MainWindow
    {
        private const string TilesKey = "UnrealTiles";
        private const string TileSizeKey = "UnrealTileSize";
        private static readonly string[] TileSizes = { "Small", "Medium", "Large" };
        private const string SideWidthKey = "UnrealDetailsWidth";
        private const string TopShareKey = "UnrealLoadOrderShare";
        private static readonly bool ShowNexusTab = true; // false hides the Nexus Catalogue teaser
        private const string MaximizedKey = "UnrealMaximizedPanel";
        private const string SideBySideKey = "UnrealSideBySide";
        private const string CollectionShareKey = "UnrealCollectionShare";
        private const string LogHeightKey = "UnrealLogHeight";
        private const string UnrealThemeKey = "UnrealLayoutTheme";
        private const string OtherThemeKey = "OtherLayoutsTheme";
        private const string LineHeightKey = "TitlebarLineHeight";
        private const string WindowColorKey = "WindowBackground";

        private const double NarrowWidth = 640;
        private const double BesideListWidth = 360;
        private const double DetailsWidth = 220;
        private const double SplitterWidth = 4;
        private static readonly Geometry besideIcon = Geometry.Parse("M4 4h16v16H4z M12 4v16");
        private static readonly Geometry stackedIcon = Geometry.Parse("M4 4h16v16H4z M4 12h16");

        private UnrealLayout ui;
        private Border unrealMenuHost;
        private bool unreal;
        private bool unrealTiles = true;
        private IFrostyMod detailsMod;
        private IFrostyMod pickedMod;
        private bool detailsFromOrder; // the list that was clicked last
        private bool movingTabs;
        private ScrollViewer orderScroller;
        private object noModIcon;
        private int movedBeforeDrawer;
        private bool drawerBorrowed;
        private readonly List<SavedValue> drawerSaved = new List<SavedValue>();
        private bool sideBelow; // a narrow floating pane shows the details below the load order
        private bool listsBeside;

        internal static bool IsUnrealWanted => ModManagerOptionsData.GetLayout() == ModManagerOptionsData.UnrealLayout;

        private bool UnrealTiles => unreal && unrealTiles;

        private void CreateUnreal()
        {
            ui = new UnrealLayout { Visibility = Visibility.Collapsed };
            Grid.SetRowSpan(ui, 2);
            // under the large screenshot
            rootGrid.Children.Insert(rootGrid.Children.IndexOf(v2Root) + 1, ui);
            unrealMenuHost = new Border { Margin = new Thickness(26, 0, 0, 0) }; // right of the logo
            unrealTiles = Config.Get<bool>(TilesKey, true);

            ui.EnabledClicked += enabledCheckBox_Click;
            ui.FoldClicked += categoryFoldButton_Click;
            ui.ChevronClicked += v2CategoryChevron_MouseLeftButtonDown;
            ui.LinkClicked += Hyperlink_RequestNavigate;
            ui.GameButton.Click += launchConfigurationWindow_Click;
            ui.ManageButton.Click += v2ManagePackButton_Click;
            ui.OptionsButton.Click += optionsMenuItem_Click;
            ui.EnableAllButton.Click += v2EnableAllButton_Click;
            ui.LogFolderButton.Click += openLogFolder_Click;
            ui.FoldersToggle.Click += (s, e) => SetCategoryListOn(ui.FoldersToggle.IsChecked == true);
            ui.TilesToggle.Click += (s, e) => SetUnrealTiles(true);
            ui.TileSizeButton.Click += (s, e) => OpenTileSizeMenu();
            ui.ListToggle.Click += (s, e) => SetUnrealTiles(false);
            ui.NexusTab.Visibility = ShowNexusTab ? Visibility.Visible : Visibility.Collapsed;
            foreach (RadioButton tab in new[] { ui.CollectionTab, ui.NotInstalledTab, ui.NexusTab })
                tab.Checked += (s, e) => ApplyLowerTab();
            ui.OrderMaximize.Click += (s, e) => MaximizeUnrealPanel(ui.OrderMaximize.IsChecked == true ? "LoadOrder" : "");
            ui.CollectionMaximize.Click += (s, e) => MaximizeUnrealPanel(ui.CollectionMaximize.IsChecked == true ? "Collection" : "");
            ui.BesideButton.Click += (s, e) => SetSideBySide(!Config.Get<bool>(SideBySideKey, false));
            foreach (RadioButton tab in new[] { ui.ModsTab, ui.PluginsTab, ui.DexTab, ui.LogTab })
                tab.Checked += UnrealPage_Checked;
            ui.ColumnSplitter.DragCompleted += (s, e) => StoreUnrealSize(SideWidthKey, ui.RightColumn.ActualWidth);
            ui.RowSplitter.DragCompleted += (s, e) => StoreUnrealSize(TopShareKey, ui.TopRow.ActualHeight / Math.Max(1, ui.TopRow.ActualHeight + ui.BottomRow.ActualHeight));
            ui.BesideSplitter.DragCompleted += (s, e) => StoreUnrealSize(CollectionShareKey, ui.BesideColumn.ActualWidth / Math.Max(1, ui.BesideColumn.ActualWidth + ui.LeftColumn.ActualWidth));
            ui.LogSplitter.DragCompleted += (s, e) => StoreUnrealSize(LogHeightKey, ui.LogRow.ActualHeight);
            ui.WorkFrame.SizeChanged += (s, e) => LimitUnrealSides();
            ui.ListStatus.SetBinding(TextBlock.TextProperty, new Binding("Text") { Source = availableModsStatusBar });
            appliedModsList.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OrderList_ScrollChanged));
            foreach (Button button in new[] { clearNewButton, showAvailableButton, showAppliedButton })
                button.IsVisibleChanged += (s, e) => QueueFitToolbars();
            FrostyThemeManager.ThemeChanged += (s, e) => ApplyUnrealColor();
        }

        private void EnterUnreal()
        {
            if (ui == null)
                CreateUnreal();
            unreal = true;
            noModIcon = noModIcon ?? Resources["NoModIconImage"];

            // title bar
            MoveTo(menu, unrealMenuHost);
            SetV2(menu, BackgroundProperty, Brushes.Transparent);
            TitleBarContent = unrealMenuHost;
            Resources[LineHeightKey] = 0.0;
            ApplyTitleBarLogo();
            ApplyUnrealColor();

            // toolbar
            MoveTo(packsComboBox, ui.PackHost);
            SetV2(packsComboBox, WidthProperty, 190.0);
            SetV2(packsComboBox, HeightProperty, 28.0);
            SetV2(packsComboBox, VerticalContentAlignmentProperty, VerticalAlignment.Center);
            SetV2(packsComboBox, MarginProperty, new Thickness(0));
            MoveTo(launchButton, ui.LaunchHost);
            SetUnrealButton(launchButton, IconAndText("play", "\uE768", "Launch", ToolbarIcon), "LaunchButtonStyle");
            MoveTo(toolbarToolsPanel, ui.ToolsHost);
            SetV2(toolbarToolsPanel, MarginProperty, new Thickness(0));
            SetUnrealButton(buildModDataButton, IconAndText("box", null, "Build/Rebuild ModData", ToolbarIcon));
            StackPanel advanced = IconAndText("wrench", null, "Advanced", ToolbarIcon);
            advanced.Children.Add(new FrostyLineIcon { Kind = "chevron-down", Width = 12, Height = 12, Margin = new Thickness(6, 1, 0, 0) });
            SetUnrealButton(advancedButton, advanced);
            MoveTo(createShortcutButton, ui.ToolsHost);
            SetUnrealButton(createShortcutButton, IconAndText("monitor", null, "Desktop Shortcut", ToolbarIcon));
            MoveTo(showAvailableButton, ui.PaneButtonsHost);
            MoveTo(showAppliedButton, ui.PaneButtonsHost);
            SetUnrealButton(showAvailableButton, IconAndText("picture-in-picture-2", "\uE923", "Mod Collection", ToolbarIcon));
            SetUnrealButton(showAppliedButton, IconAndText("picture-in-picture-2", "\uE923", "Load Order", ToolbarIcon));
            SetV2(showAvailableButton, ToolTipProperty, "Show the Mod Collection window again");
            SetV2(showAppliedButton, ToolTipProperty, "Show the Load Order window again");

            // Load Order and Resources
            int orderTab = modDescTabItem.IsSelected ? 0 : tabControl.SelectedIndex;
            // no page selected while they move, tabContent would keep hold of the old one
            movingTabs = true;
            tabControl.SelectedIndex = -1;
            modDescTabItem.Visibility = Visibility.Collapsed;
            modDescTabItem.Content = null;
            MoveTo(tabControl, ui.PanelTabsHost);
            SetV2(tabControl, StyleProperty, ui.FindResource("PanelTabsStyle"));
            SetV2(appliedModsTabItem, HeaderedContentControl.HeaderProperty, "Load Order");
            SetV2(appliedModsTabItem, TagProperty, "list-checks");
            SetV2(conflictsTabItem, TagProperty, "files");
            MoveTo(tabContent, ui.PanelContentHost);
            appliedModsTabItem.Content = ui.LoadOrderPage;
            ui.OrderListHost.Child = appliedTabGrid;
            SetV2(appliedToolbar, VisibilityProperty, Visibility.Collapsed);
            SetV2(appliedTabGrid.RowDefinitions[0], RowDefinition.HeightProperty, new GridLength(0));
            SetV2(appliedModsList, ItemsControl.ItemTemplateProperty, ui.FindResource("LoadOrderRowTemplate"));
            ApplyOrderStyle();
            SetV2(appliedModsList, BorderThicknessProperty, new Thickness(0));
            SetV2(appliedModsList, PaddingProperty, new Thickness(0));
            MoveTo(upButton, ui.OrderLeft, 0);
            MoveTo(downButton, ui.OrderLeft, 1);
            MoveTo(removeButton, ui.OrderLeft, 2);
            MoveTo(separatorButton, ui.OrderLeft);
            SetUnrealButton(upButton, IconAndText("arrow-up", "\uE74A", "Move Up"));
            SetUnrealButton(downButton, IconAndText("arrow-down", "\uE74B", "Move Down"));
            SetUnrealButton(removeButton, IconAndText("x", "\uE711", "Remove from Pack"));
            SetUnrealButton(separatorButton, IconAndText("pencil", "\uE70F", "New Category"));
            MoveTo(appliedExpandAllButton, ui.OrderRight);
            MoveTo(appliedCollapseAllButton, ui.OrderRight);
            SetUnrealButton(appliedExpandAllButton, null, "IconButtonStyle");
            SetUnrealButton(appliedCollapseAllButton, null, "IconButtonStyle");
            SetV2(appliedExpandAllButton, WidthProperty, 28.0);
            SetV2(appliedCollapseAllButton, WidthProperty, 28.0);
            MoveTo(orderComboBox, ui.OrderRight);
            SetV2(orderComboBox, HeightProperty, 26.0);
            SetV2(orderComboBox, VerticalContentAlignmentProperty, VerticalAlignment.Center);
            SetV2(orderComboBox, WidthProperty, 100.0);
            SetV2(orderComboBox, MarginProperty, new Thickness(8, 0, 0, 0));
            updateAppliedModDescription();

            // Mod Collection
            MoveTo(installModButton, ui.CollectionLeft);
            MoveTo(addModButton, ui.CollectionLeft);
            MoveTo(uninstallModButton, ui.CollectionLeft);
            MoveTo(clearNewButton, ui.CollectionLeft);
            StackPanel apply = IconAndText("arrow-up", "\uE74A", "Apply Mod(s)");
            ((FrameworkElement)apply.Children[0]).LayoutTransform = new RotateTransform(90); // the icon fonts have no arrow to the right
            SetUnrealButton(installModButton, IconAndText("file-plus-2", "\uE8E5", "Add Mod(s)"));
            SetUnrealButton(uninstallModButton, IconAndText("trash-2", "\uE74D", "Uninstall Mod(s)"));
            SetUnrealButton(addModButton, apply);
            SetUnrealButton(clearNewButton);
            MoveTo(availableExpandAllButton, ui.CollectionRight);
            MoveTo(availableCollapseAllButton, ui.CollectionRight);
            SetUnrealButton(availableExpandAllButton, null, "IconButtonStyle");
            SetUnrealButton(availableCollapseAllButton, null, "IconButtonStyle");
            SetV2(availableExpandAllButton, VisibilityProperty, Visibility.Visible);
            SetV2(availableCollapseAllButton, VisibilityProperty, Visibility.Visible);
            MoveTo(availableModsFilterTextBox, ui.SearchHost);
            SetV2(availableModsFilterTextBox, HeightProperty, 25.0);
            SetV2(availableModsFilterTextBox, TemplateProperty, ui.FindResource("SearchTemplate"));
            SetV2(availableModsFilterTextBox, FrostyWatermarkTextBox.WatermarkTextProperty, FilterAsYouType ? "Search mods" : "Search mods, then press Enter");
            MoveTo(appliedModsFilterButton, ui.FilterHost);
            MoveTo(notAppliedModsFilterButton, ui.FilterHost);
            MoveTo(rootDescriptionFilterButton, ui.FilterHost);
            SetUnrealButton(appliedModsFilterButton, new FrostyLineIcon { Kind = "check", Glyph = "\uE73E" }, "IconButtonStyle");
            SetUnrealButton(notAppliedModsFilterButton, new FrostyLineIcon { Kind = "x", Glyph = "\uE711" }, "IconButtonStyle");
            SetUnrealButton(rootDescriptionFilterButton, new FrostyLineIcon { Kind = "file" }, "IconButtonStyle");
            foreach (ToggleButton button in new[] { appliedModsFilterButton, notAppliedModsFilterButton, rootDescriptionFilterButton })
                SetV2(button, MarginProperty, new Thickness(0, 0, 2, 0));
            MoveTo(v2SortComboBox, ui.SortHost);
            SetV2(v2SortComboBox, HeightProperty, 26.0);
            SetV2(v2SortComboBox, VerticalContentAlignmentProperty, VerticalAlignment.Center);
            SetV2(v2SortComboBox, MarginProperty, new Thickness(0));
            MoveTo(v2LibraryBody, ui.CollectionHost);
            SetV2(v2Sidebar, Border.BorderThicknessProperty, new Thickness(0, 0, 1, 0));
            SetV2(v2DrawerHost, Border.BorderThicknessProperty, new Thickness(0));
            SetV2(v2LibraryListHost, Border.BorderThicknessProperty, new Thickness(0));
            SetV2(v2CategoryList, ItemsControl.ItemTemplateProperty, ui.FindResource("FolderTemplate"));
            MoveTo(availableModsList, v2LibraryListHost);
            MoveTo(notInstalledDrawer, v2DrawerHost);
            SetV2(availableModsList, ListView.ViewProperty, availableGridView);
            SetV2(availableGridView, GridView.ColumnHeaderContainerStyleProperty, ui.FindResource("ColumnNameStyle"));
            SetV2(availableModsList, ItemsControl.ItemTemplateProperty, null);
            SetV2(availableModsList, ItemsControl.ItemContainerStyleProperty, FindResource("ModTooltipListViewItemStyle"));
            SetV2(availableModsList, ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            SetV2(availableModsList, BorderThicknessProperty, new Thickness(0));
            SetV2(resetColumnsMenuItem, VisibilityProperty, Visibility.Visible);

            Resources["NoModIconImage"] = ui.FindResource("BoxImage");

            // the other pages
            MoveTo(tb, ui.LogHost);
            SetV2(tb, TemplateProperty, ui.FindResource("PlainTextTemplate"));
            MoveTo(dexPagePanel, v2DexHost);
            foreach (Border page in new[] { v2PluginsPage, v2DexPage, v2LogPage })
            {
                MoveTo(page, ui.PageHost);
                SetV2(page, MarginProperty, new Thickness(0));
                SetV2(page, Border.CornerRadiusProperty, new CornerRadius(0));
                SetV2(page, Border.BorderThicknessProperty, new Thickness(0));
                SetV2(page, VisibilityProperty, Visibility.Collapsed);
            }

            v1Root.Visibility = Visibility.Collapsed;
            ui.Visibility = Visibility.Visible;
            ApplyUnrealSizes();
            ApplyV2CategoryList();
            ApplyUnrealPage();
            RefreshUnreal();
            pickedMod = availableModsList.SelectedItem as IFrostyMod;
            detailsFromOrder = false;
            UpdateDetails();
            tabControl.SelectedIndex = Math.Max(0, orderTab);
            movingTabs = false;
            ScrollLogToEnd();
        }

        // a log box that was just moved starts at its first line again, once it is drawn
        private void ScrollLogToEnd() => Dispatcher.BeginInvoke(new Action(tb.ScrollToEnd), DispatcherPriority.Loaded);

        private void LeaveUnreal()
        {
            ui.CollectionTab.IsChecked = true;
            unreal = false;
            ui.ShowAllLabels();
            availableModsList.ClearValue(ItemsControl.ItemsPanelProperty);
            int orderTab = tabControl.SelectedIndex;
            movingTabs = true;
            tabControl.SelectedIndex = -1;
            ui.OrderListHost.Child = null;
            appliedModsTabItem.Content = appliedTabGrid;
            RestoreMoved();
            tabControl.SelectedIndex = Math.Max(0, orderTab);
            movingTabs = false;
            RestoreValues(v2Saved);
            ClearTabStyles();
            ApplyOrderStyle();
            TitleBarContent = null;
            Resources.Remove(LineHeightKey);
            ApplyTitleBarLogo();
            ApplyUnrealColor();
            Resources["NoModIconImage"] = noModIcon;
            ui.DetailsHost.Child = null;
            detailsMod = null;
            pickedMod = null;
            ui.Visibility = Visibility.Collapsed;
            v1Root.Visibility = Visibility.Visible;

            updateAppliedModDescription();
            ShowSelectedMod(availableModsList.SelectedItem as IFrostyMod);
            if (availableModsList.ItemsSource != null)
            {
                GroupAvailableMods();
                RefreshFilter();
            }
            ScrollLogToEnd();
        }

        private void RefreshUnreal()
        {
            if (ui.GameName.Text == "")
            {
                ui.GameName.Text = ProfilesLibrary.DisplayName;
                ui.GameIcon.Source = LoadGameIcon();
                ui.GameIcon.Visibility = ui.GameIcon.Source != null ? Visibility.Visible : Visibility.Collapsed;
                v2PluginsSubtitle.Text = "The plugins Frosty found, and which ones " + ProfilesLibrary.DisplayName + " uses";
            }

            ui.DexTab.Visibility = dexTabItem.Visibility;
            if (ui.DexTab.Visibility != Visibility.Visible && ui.DexTab.IsChecked == true)
                ui.ModsTab.IsChecked = true;

            UpdateV2OrderHint();
            UpdateNotInstalledTab();
            if (availableModsList.ItemsSource != null)
            {
                GroupAvailableMods();
                RefreshFilter();
            }
            UpdateV2Counts();
            QueueFitToolbars();
        }

        private void QueueFitToolbars()
        {
            if (unreal)
                Dispatcher.BeginInvoke(new Action(ui.FitToolbars), DispatcherPriority.Loaded);
        }

        #region -- Buttons --

        // the sizes of the Editor's icons
        private const double ToolbarIcon = 17;
        private const double PanelIcon = 15;

        private void SetUnrealButton(ButtonBase button, object content = null, string style = "ToolButtonStyle")
        {
            bool iconOnly = style == "IconButtonStyle";
            SetV2(button, StyleProperty, ui.FindResource(style));
            SetV2(button, HeightProperty, 28.0);
            SetV2(button, WidthProperty, iconOnly ? 30.0 : double.NaN);
            SetV2(button, PaddingProperty, iconOnly ? new Thickness(0) : style == "LaunchButtonStyle" ? new Thickness(13, 0, 15, 0) : new Thickness(9, 0, 9, 0));
            SetV2(button, MarginProperty, new Thickness(0));
            if (content != null)
                SetV2(button, ContentProperty, content);
        }

        private static StackPanel IconAndText(string icon, string glyph, string text, double size = PanelIcon)
        {
            StackPanel panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(new FrostyLineIcon { Kind = icon, Glyph = glyph, Width = size, Height = size });
            panel.Children.Add(new TextBlock { Text = text, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            return panel;
        }

        #endregion

        #region -- Title bar --

        // the large logo of the layout stands in for the small one
        private void ApplyTitleBarLogo()
        {
            if (!(Template?.FindName("windowIcon", this) is UIElement logo))
                return;
            if (unreal)
                logo.Visibility = Visibility.Hidden;
            else
                logo.ClearValue(VisibilityProperty);
        }

        // the Workbench theme has one color for the window and its panels, no tab would show on it
        private void ApplyUnrealColor()
        {
            if (Resources.Contains(WindowColorKey))
                Resources.Remove(WindowColorKey);
            if (unreal && FindResource(WindowColorKey) is SolidColorBrush window && FindResource("SurfaceBrush") is SolidColorBrush panel && window.Color == panel.Color)
                Resources[WindowColorKey] = FindResource("TitlebarBackground");
        }

        // a new look brings a new title bar
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            ApplyTitleBarLogo();
        }

        #endregion

        #region -- Pages --

        private void UnrealPage_Checked(object sender, RoutedEventArgs e)
        {
            if (!unreal)
                return;
            ApplyUnrealPage();
            ApplyV2FloatingPage();
        }

        private void ApplyUnrealPage()
        {
            bool mods = ui.ModsTab.IsChecked == true;
            ui.ModsPage.Visibility = mods && !floating ? Visibility.Visible : Visibility.Collapsed;
            ui.PageHost.Visibility = mods ? Visibility.Collapsed : Visibility.Visible;
            v2PluginsPage.Visibility = ui.PluginsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            v2DexPage.Visibility = ui.DexTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            v2LogPage.Visibility = ui.LogTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

            // one log, shown on the page that is open
            Border logHost = ui.LogTab.IsChecked == true ? v2LogHost : ui.LogHost;
            if (tb.Parent != logHost)
            {
                Detach(tb);
                logHost.Child = tb;
                ScrollLogToEnd();
            }

            if (ui.PluginsTab.IsChecked == true)
                FillV2Plugins();
            if (ui.DexTab.IsChecked == true)
                RefreshDexMods();
        }

        #endregion

        #region -- Sizes --

        private void ApplyUnrealSizes()
        {
            sideBelow = floating && ui.WorkFrame.ActualWidth < NarrowWidth;
            double share = Math.Max(0.15, Math.Min(0.85, Config.Get<double>(TopShareKey, 0.5)));

            // a floating pane has a maximize button of its own
            string maximized = floating ? "" : Config.Get<string>(MaximizedKey, "");
            bool orderOnly = maximized == "LoadOrder", collectionOnly = maximized == "Collection";
            ui.OrderMaximize.IsChecked = orderOnly;
            ui.CollectionMaximize.IsChecked = collectionOnly;
            ui.OrderMaximize.Visibility = ui.CollectionMaximize.Visibility = floating ? Visibility.Collapsed : Visibility.Visible;
            ui.LoadOrderPanel.Visibility = collectionOnly ? Visibility.Collapsed : Visibility.Visible;
            ui.CollectionPanel.Visibility = orderOnly ? Visibility.Collapsed : Visibility.Visible;

            listsBeside = WantsListsBeside(ui.WorkFrame.ActualWidth);
            double collectionShare = Math.Max(0.15, Math.Min(0.85, Config.Get<double>(CollectionShareKey, 0.5)));
            ui.BesideColumn.MinWidth = listsBeside ? BesideListWidth : 0;
            ui.BesideColumn.Width = listsBeside ? new GridLength(collectionShare, GridUnitType.Star) : new GridLength(0);
            ui.BesideSplitColumn.Width = new GridLength(listsBeside ? SplitterWidth : 0);
            ui.BesideSplitter.Visibility = listsBeside ? Visibility.Visible : Visibility.Collapsed;
            ui.LeftColumn.Width = new GridLength(listsBeside ? 1 - collectionShare : 1, GridUnitType.Star);
            Grid.SetColumn(ui.CollectionPanel, listsBeside ? 0 : 2);
            Grid.SetRow(ui.CollectionPanel, listsBeside ? 0 : 2);
            Grid.SetRowSpan(ui.CollectionPanel, listsBeside ? 3 : 1);
            Grid.SetRowSpan(ui.LoadOrderPanel, listsBeside ? 3 : 1);

            bool twoRows = floating ? sideBelow : !listsBeside && !orderOnly && !collectionOnly;
            ui.RowSplitter.Visibility = twoRows ? Visibility.Visible : Visibility.Collapsed;
            ui.TopRow.MinHeight = collectionOnly ? 0 : 120;
            ui.TopRow.Height = collectionOnly ? new GridLength(0) : new GridLength(share, GridUnitType.Star);
            ui.SplitRow.Height = new GridLength(twoRows ? SplitterWidth : 0);
            ui.BottomRow.MinHeight = twoRows ? 150 : 0;
            ui.BottomRow.Height = twoRows || collectionOnly ? new GridLength(1 - share, GridUnitType.Star) : new GridLength(0);

            Grid.SetColumn(ui.SidePanel, sideBelow ? 2 : 4);
            Grid.SetRow(ui.SidePanel, sideBelow ? 2 : 0);
            Grid.SetRowSpan(ui.SidePanel, sideBelow ? 1 : 3);
            ui.SplitColumn.Width = new GridLength(sideBelow ? 0 : SplitterWidth);
            ui.LeftColumn.MinWidth = sideBelow ? 0 : listsBeside ? BesideListWidth : 380;
            ui.RightColumn.MinWidth = sideBelow ? 0 : DetailsWidth;
            UpdateBesideButton();
            LimitUnrealSides();
        }

        private static bool RoomForBeside(double width) => width >= 2 * (BesideListWidth + SplitterWidth) + DetailsWidth;

        private bool WantsListsBeside(double width) => !floating && Config.Get<bool>(SideBySideKey, false) && Config.Get<string>(MaximizedKey, "") == "" && RoomForBeside(width);

        private void SetSideBySide(bool beside)
        {
            Config.Add(SideBySideKey, beside);
            Config.Save();
            ApplyUnrealSizes();
        }

        private void UpdateBesideButton()
        {
            bool beside = Config.Get<bool>(SideBySideKey, false);
            bool room = RoomForBeside(ui.WorkFrame.ActualWidth);
            ui.BesideButton.Visibility = floating || Config.Get<string>(MaximizedKey, "") != "" ? Visibility.Collapsed : Visibility.Visible;
            ui.BesideButton.IsEnabled = room;
            ui.BesideIcon.Data = beside && room ? stackedIcon : besideIcon;
            ui.BesideButton.ToolTip = !room ? "The window is too narrow to show the two lists side by side" : beside ? "Show the load order above your mods" : "Show your mods and the load order side by side";
        }

        // the wanted sizes are kept, but a small window never lets the side panels push the lists away
        private void LimitUnrealSides()
        {
            double width = ui.WorkFrame.ActualWidth;
            double height = ui.WorkFrame.ActualHeight;
            if (width <= 0 || height <= 0)
                return;
            if (sideBelow != (floating && width < NarrowWidth) || listsBeside != WantsListsBeside(width) || ui.BesideButton.IsEnabled != RoomForBeside(width))
            {
                ApplyUnrealSizes();
                return;
            }

            double wanted = Config.Get<double>(SideWidthKey, 380);
            double lists = ui.LeftColumn.MinWidth + ui.SplitColumn.Width.Value + ui.BesideColumn.MinWidth + ui.BesideSplitColumn.Width.Value;
            double room = Math.Min(width * (wanted != 380 ? 0.6 : listsBeside ? 0.25 : 0.34), width - lists);
            ui.RightColumn.Width = new GridLength(sideBelow ? 0 : Math.Max(DetailsWidth, Math.Min(wanted, room)));
            ui.LogRow.Height = new GridLength(Math.Max(60, Math.Min(Config.Get<double>(LogHeightKey, 190), height * (sideBelow ? 0.15 : 0.5))));
        }

        private void MaximizeUnrealPanel(string panel)
        {
            Config.Add(MaximizedKey, panel);
            Config.Save();
            ApplyUnrealSizes();
        }

        private void StoreUnrealSize(string key, double size)
        {
            if (sideBelow)
                return;
            Config.Add(key, size);
            Config.Save();
        }

        // the headers stay above their columns when the list gets a scroll bar
        private void OrderList_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (!unreal || !(e.OriginalSource is ScrollViewer scroller) || scroller.TemplatedParent != appliedModsList)
                return;
            double bar = Math.Max(0, scroller.ActualWidth - scroller.ViewportWidth);
            if (Math.Abs(ui.OrderHeader.Margin.Right - bar) > 0.5)
                ui.OrderHeader.Margin = new Thickness(0, 0, bar, 0);
        }

        #endregion

        #region -- Mod Collection --

        private void SetUnrealTiles(bool tiles)
        {
            unrealTiles = tiles;
            Config.Add(TilesKey, tiles);
            Config.Save();
            ApplyV2CategoryList();
            if (availableModsList.ItemsSource != null)
            {
                GroupAvailableMods();
                RefreshFilter();
            }
        }

        private static string TileSize
        {
            get
            {
                string size = Config.Get<string>(TileSizeKey, TileSizes[0]);
                return TileSizes.Contains(size) ? size : TileSizes[0];
            }
        }

        private void OpenTileSizeMenu()
        {
            ContextMenu menu = new ContextMenu { PlacementTarget = ui.TileSizeButton, Placement = PlacementMode.Bottom };
            foreach (string size in TileSizes)
            {
                menu.Items.Add(ShowMenuItem(size, unrealTiles && size == TileSize, () =>
                {
                    Config.Add(TileSizeKey, size);
                    SetUnrealTiles(true);
                }));
            }
            menu.IsOpen = true;
        }

        private void ShowUnrealList()
        {
            ui.FoldersToggle.IsChecked = v2CategoryListOn;
            ui.TilesToggle.IsChecked = unrealTiles;
            ui.ListToggle.IsChecked = !unrealTiles;
            ShowV2Columns(!unrealTiles);
            if (unrealTiles)
            {
                string size = TileSize;
                availableModsList.ItemTemplate = (DataTemplate)ui.FindResource(size == "Small" ? "SmallTileTemplate" : "TileTemplate");
                availableModsList.ItemContainerStyle = (Style)ui.FindResource(size + "TileStyle");
                availableModsList.ItemsPanel = (ItemsPanelTemplate)ui.FindResource(size + "TilesPanel");
            }
            else
            {
                availableModsList.ClearValue(ItemsControl.ItemsPanelProperty);
            }
        }

        private void UpdateNotInstalledTab()
        {
            if (!unreal)
                return;
            int count = notInstalledMods.Count(mod => !mod.IsPlaceholder);
            ui.NotInstalledTab.Content = count > 0 ? "Not Installed (" + count + ")" : "Not Installed";
            ui.NotInstalledTab.Visibility = InputFolders.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (InputFolders.Count == 0 && ui.NotInstalledTab.IsChecked == true)
                ui.CollectionTab.IsChecked = true;
            QueueFitToolbars();
        }

        private void ApplyLowerTab()
        {
            if (!unreal)
                return;
            ui.CollectionPage.Visibility = ui.CollectionTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            ui.NotInstalledPage.Visibility = ui.NotInstalledTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            ui.NexusPage.Visibility = ui.NexusTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            BorrowDrawer(ui.NotInstalledTab.IsChecked == true);
        }

        // the Not Installed tab shows the drawer's own controls, the drawer gets them back when the tab closes
        private void BorrowDrawer(bool borrow)
        {
            if (borrow == drawerBorrowed)
                return;
            drawerBorrowed = borrow;
            notInstalledDrawerCloseMenuItem.Visibility = borrow ? Visibility.Collapsed : notInstalledDrawerCloseButton.Visibility;
            if (!borrow)
            {
                RestoreMoved(movedBeforeDrawer);
                RestoreValues(drawerSaved);
                return;
            }

            FillDrawerList();
            movedBeforeDrawer = v2Moved.Count;
            MoveTo(notInstalledDrawerInstallButton, ui.InstallHost);
            MoveTo(notInstalledDrawerReadButton, ui.InstallHost);
            MoveTo(notInstalledDrawerFilter, ui.InstallSearchHost);
            MoveTo(notInstalledDrawerCount, ui.InstallCountHost);
            MoveTo(notInstalledDrawerList, ui.InstallListHost);
            SetBorrowed(notInstalledDrawerReadButton, StyleProperty, ui.FindResource("ToolButtonStyle"));
            SetBorrowed(notInstalledDrawerReadButton, HeightProperty, 28.0);
            SetBorrowed(notInstalledDrawerReadButton, MarginProperty, new Thickness(6, 0, 0, 0));
            SetBorrowed(notInstalledDrawerFilter, HeightProperty, 25.0);
            SetBorrowed(notInstalledDrawerFilter, MarginProperty, new Thickness(0));
            SetBorrowed(notInstalledDrawerFilter, TemplateProperty, ui.FindResource("SearchTemplate"));
            SetBorrowed(notInstalledDrawerList, ItemsControl.ItemTemplateProperty, ui.FindResource("NotInstalledRowTemplate"));
            SetBorrowed(notInstalledDrawerList, BorderThicknessProperty, new Thickness(0));
            ScanInputFoldersIfOld();
        }

        private void SetBorrowed(DependencyObject target, DependencyProperty property, object value)
        {
            SaveValue(drawerSaved, target, property);
            target.SetValue(property, value);
        }

        #endregion

        #region -- Details --

        private bool HasDetailsPanel => unreal || workbench;

        private IFrostyMod SelectedAppliedMod => (appliedModsList.SelectedItem as FrostyAppliedMod)?.Mod;

        private void DetailsList_FocusChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!HasDetailsPanel || !(bool)e.NewValue)
                return;
            detailsFromOrder = sender == appliedModsList;
            UpdateDetails();
        }

        private void UpdateDetails() => ShowDetails(detailsFromOrder ? SelectedAppliedMod ?? pickedMod : pickedMod ?? SelectedAppliedMod);

        private void ShowDetails(IFrostyMod mod)
        {
            if (workbench)
            {
                ShowWorkbenchDetails(mod);
                return;
            }

            if (mod != detailsMod || mod == null)
            {
                detailsMod = mod;
                if (mod == null)
                {
                    ui.DetailsHost.Child = null;
                }
                else
                {
                    FrostyModManager.Controls.FrostyModDescription details = new FrostyModManager.Controls.FrostyModDescription { Mod = mod, Style = (Style)ui.FindResource("DetailsStyle") };
                    details.ScreenshotClicked += ModDescPanel_ScreenshotClicked;
                    ui.DetailsHost.Child = details;
                }
                ui.NoDetails.Visibility = mod == null ? Visibility.Visible : Visibility.Collapsed;
            }
            UpdateDetailsPack();
        }

        private void UpdateDetailsPack()
        {
            if ((workbench ? wb.DetailsHost : ui.DetailsHost).Child is FrostyModManager.Controls.FrostyModDescription details && detailsMod != null)
                details.PackText = DetailsPackText();
        }

        private string DetailsPackText()
        {
            FrostyAppliedMod applied = selectedPack?.Find(detailsMod);
            return applied == null ? "No" : "Yes, # " + applied.ModIndex + " in the load order" + (applied.IsEnabled ? "" : ", turned off");
        }

        #endregion

        #region -- Status --

        private void UpdateUnrealNew()
        {
            int fresh = NewMods.Current.AnyNew ? availableMods.Count(NewMods.Current.IsNew) : 0;
            ui.NewStatusText.Text = fresh + " new";
            ui.NewStatus.Visibility = fresh > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateUnrealCounts()
        {
            UpdateUnrealNew();
            int applied = selectedPack?.AppliedMods.Count(mod => !mod.IsSeparator) ?? 0;
            int enabled = selectedPack?.AppliedMods.Count(mod => !mod.IsSeparator && mod.IsEnabled) ?? 0;
            ui.PackStatus.Text = applied == 0 ? V2PackTitle + ": no mods yet" : V2PackTitle + ": " + enabled + " of " + applied + " enabled";
            UpdateDetailsPack();
        }

        #endregion

        #region -- Theme --

        private static string LayoutThemeKey(string layout) => layout == ModManagerOptionsData.UnrealLayout ? UnrealThemeKey : layout == ModManagerOptionsData.WorkbenchLayout ? WorkbenchThemeKey : OtherThemeKey;

        // the Unreal and Workbench layouts each remember a theme of their own, the other layouts share theirs
        private static void SwapLayoutTheme(string before, string after, string theme)
        {
            string from = LayoutThemeKey(before), to = LayoutThemeKey(after);
            if (from == to)
                return;

            string current = Config.Get<string>("Theme", FrostyThemeManager.DefaultTheme);
            string start = to != OtherThemeKey ? after : current == "Unreal" || current == "Workbench" ? FrostyThemeManager.DefaultTheme : current;
            string next = Config.Get<string>(to, start);
            Config.Add(from, theme);
            // a theme picked together with the layout is kept
            if (theme == current)
                Config.Add("Theme", next);
            Config.Save();
            BaseOptionsData.ApplyTheme();
        }

        #endregion
    }
}
