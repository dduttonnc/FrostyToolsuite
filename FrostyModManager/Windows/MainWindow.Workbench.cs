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
    // [Fork] the Workbench layout (Options > Theme > Layout): the usual controls moved into WorkbenchLayout, so every layout runs the same code
    public partial class MainWindow
    {
        private const string WorkbenchThemeKey = "WorkbenchLayoutTheme";
        private const string WorkbenchShareKey = "WorkbenchCollectionShare";
        private const string WorkbenchDetailsKey = "WorkbenchDetailsHeight";
        private const string WorkbenchColumnsKey = "WorkbenchColumnWidths";

        private WorkbenchLayout wb;
        private bool workbench;
        private FrostyTabItem filesTabItem;
        private Border filesHost;
        private MenuItem optionsTopMenuItem;

        internal static bool IsWorkbenchWanted => ModManagerOptionsData.GetLayout() == ModManagerOptionsData.WorkbenchLayout;

        private void CreateWorkbench()
        {
            wb = new WorkbenchLayout { Visibility = Visibility.Collapsed };
            Grid.SetRowSpan(wb, 2);
            // under the large screenshot
            rootGrid.Children.Insert(rootGrid.Children.IndexOf(v2Root) + 1, wb);
            wb.LoadColumns(Config.Get<string>(WorkbenchColumnsKey, ""));

            wb.EnabledClicked += enabledCheckBox_Click;
            wb.FoldClicked += categoryFoldButton_Click;
            wb.LinkClicked += Hyperlink_RequestNavigate;
            wb.CollectionToggled += CollectionMods_Toggled;
            wb.CollectionDoubleClicked += collectionModsList_MouseDoubleClick;
            wb.CollectionFocusLost += collectionModsList_LostFocus;
            wb.CollectionWheel += ScrollViewer_PreviewMouseWheel;
            wb.GameButton.Click += launchConfigurationWindow_Click;
            wb.ManageButton.Click += v2ManagePackButton_Click;
            wb.EnableAllButton.Click += v2EnableAllButton_Click;
            wb.ShowButton.Click += (s, e) => OpenShowMenu();
            wb.CategoriesButton.Click += (s, e) => OpenCategoriesMenu();
            wb.OrderCategoriesButton.Click += (s, e) => OpenOrderCategoriesMenu();
            wb.NotInstalledButton.Click += (s, e) => ToggleNotInstalledDrawer();
            wb.DetailsMaximize.Click += (s, e) => ApplyWorkbenchSizes();
            foreach (RadioButton tab in new[] { wb.ModsTab, wb.PluginsTab, wb.DexTab, wb.LogTab })
                tab.Checked += WorkbenchPage_Checked;
            wb.PaneSplitter.DragCompleted += (s, e) => StoreWorkbenchSize(WorkbenchShareKey, wb.LeftColumn.ActualWidth / Math.Max(1, wb.LeftColumn.ActualWidth + wb.RightColumn.ActualWidth));
            wb.DetailsSplitter.DragCompleted += (s, e) => StoreWorkbenchSize(WorkbenchDetailsKey, wb.DetailsRow.ActualHeight);
            wb.OrderFrame.SizeChanged += (s, e) => LimitWorkbenchDetails();
            wb.ListStatus.SetBinding(TextBlock.TextProperty, new Binding("Text") { Source = availableModsStatusBar });
            appliedModsList.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(WorkbenchOrder_ScrollChanged));
            foreach (Button button in new[] { clearNewButton, showAvailableButton, showAppliedButton })
                button.IsVisibleChanged += (s, e) => QueueFitBars();

            filesHost = new Border();
            filesTabItem = new FrostyTabItem { Header = "Affected Files", Content = filesHost };
        }

        private void EnterWorkbench()
        {
            if (wb == null)
                CreateWorkbench();
            workbench = true;

            MoveTo(menu, wb.MenuHost);
            SetV2(menu, BackgroundProperty, Brushes.Transparent);
            if (!menu.Items.OfType<MenuItem>().Any(item => "Options".Equals(item.Header as string, StringComparison.OrdinalIgnoreCase)))
            {
                optionsTopMenuItem = new MenuItem { Header = "Options", Height = 26 };
                optionsTopMenuItem.Click += optionsMenuItem_Click;
                menu.Items.Insert(menu.Items.IndexOf(themesMenuItem), optionsTopMenuItem);
            }

            // toolbar
            MoveTo(packsComboBox, wb.PackHost);
            SetWorkbenchCombo(packsComboBox);
            SetV2(packsComboBox, WidthProperty, double.NaN);
            SetV2(packsComboBox, MarginProperty, new Thickness(0));
            MoveTo(showAvailableButton, wb.PaneButtonsHost);
            MoveTo(showAppliedButton, wb.PaneButtonsHost);
            SetWorkbenchButton(showAvailableButton, "Mod Collection");
            SetWorkbenchButton(showAppliedButton, "Load Order");
            SetV2(showAvailableButton, ToolTipProperty, "Show the Mod Collection window again");
            SetV2(showAppliedButton, ToolTipProperty, "Show the Load Order window again");
            MoveTo(toolbarToolsPanel, wb.ToolsHost);
            SetV2(toolbarToolsPanel, MarginProperty, new Thickness(0));
            SetWorkbenchButton(buildModDataButton, "Build ModData");
            SetWorkbenchButton(advancedButton, "Advanced", "MenuButtonStyle");
            MoveTo(createShortcutButton, wb.ShortcutHost);
            SetWorkbenchButton(createShortcutButton, "Desktop Shortcut");
            MoveTo(launchButton, wb.LaunchHost);
            SetWorkbenchButton(launchButton, "Launch", "LaunchButtonStyle");

            // Mod Collection
            MoveTo(installModButton, wb.CollectionLeft);
            MoveTo(uninstallModButton, wb.CollectionLeft);
            MoveTo(clearNewButton, wb.CollectionLeft);
            MoveTo(addModButton, wb.AddHost);
            SetWorkbenchButton(installModButton, "Add Mods...");
            SetWorkbenchButton(uninstallModButton, "Uninstall");
            SetWorkbenchButton(clearNewButton, "Clear New");
            SetWorkbenchButton(addModButton, "Add to Pack");
            MoveTo(availableModsFilterTextBox, wb.SearchHost);
            SetV2(availableModsFilterTextBox, HeightProperty, 24.0);
            SetV2(availableModsFilterTextBox, TemplateProperty, wb.FindResource("SearchTemplate"));
            SetV2(availableModsFilterTextBox, FrostyWatermarkTextBox.WatermarkTextProperty, FilterAsYouType ? "Search mods" : "Search mods, then press Enter");
            MoveTo(notInstalledDrawer, wb.CollectionHost);
            MoveTo(availableModsList, wb.ListHost);
            availableModsList.ForgetHeights();
            SetV2(availableModsList, ListView.ViewProperty, wb.CollectionView);
            SetV2(availableModsList, ItemsControl.ItemTemplateProperty, null);
            SetV2(availableModsList, ItemsControl.ItemContainerStyleProperty, wb.FindResource("ModRowStyle"));
            SetV2(availableModsList, ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            SetV2(availableModsList, BorderThicknessProperty, new Thickness(0));

            // Load Order
            MoveTo(separatorButton, wb.NewCategoryHost);
            MoveTo(orderComboBox, wb.OrderRight);
            MoveTo(upButton, wb.MoveHost);
            MoveTo(downButton, wb.MoveHost);
            MoveTo(removeButton, wb.MoveHost);
            SetWorkbenchButton(separatorButton, "New Category");
            SetWorkbenchButton(upButton, "Move Up");
            SetWorkbenchButton(downButton, "Move Down");
            SetWorkbenchButton(removeButton, "Remove from Pack");
            SetWorkbenchCombo(orderComboBox);
            SetV2(orderComboBox, WidthProperty, 108.0);
            SetV2(orderComboBox, MarginProperty, new Thickness(0));

            // Details, Affected Files and Resources share the old tabs, the load order stays above them
            bool resources = conflictsTabItem.IsSelected;
            movingTabs = true;
            tabControl.SelectedIndex = -1;
            modDescTabItem.Visibility = Visibility.Collapsed;
            modDescTabItem.Content = null;
            MoveTo(tabControl, wb.DetailsTabsHost);
            SetV2(tabControl, StyleProperty, wb.FindResource("DetailsTabsStyle"));
            SetV2(appliedModsTabItem, HeaderedContentControl.HeaderProperty, "Details");
            MoveTo(tabContent, wb.DetailsContentHost);
            appliedModsTabItem.Content = wb.DetailsPage;
            tabControl.Items.Insert(tabControl.Items.IndexOf(modDescTabItem) + 1, filesTabItem);
            wb.OrderListHost.Child = appliedTabGrid;
            SetV2(appliedToolbar, VisibilityProperty, Visibility.Collapsed);
            SetV2(appliedTabGrid.RowDefinitions[0], RowDefinition.HeightProperty, new GridLength(0));
            SetV2(appliedModsList, ItemsControl.ItemTemplateProperty, wb.FindResource("OrderRowTemplate"));
            SetV2(appliedModsList, BorderThicknessProperty, new Thickness(0));
            SetV2(appliedModsList, PaddingProperty, new Thickness(0));
            ApplyOrderStyle();
            updateAppliedModDescription();

            // the other pages
            MoveTo(tb, v2LogHost);
            SetV2(tb, TemplateProperty, wb.FindResource("PlainTextTemplate"));
            MoveTo(dexPagePanel, v2DexHost);
            foreach (Border page in new[] { v2PluginsPage, v2DexPage, v2LogPage })
            {
                MoveTo(page, wb.PageHost);
                SetV2(page, MarginProperty, new Thickness(0));
                SetV2(page, Border.CornerRadiusProperty, new CornerRadius(0));
                SetV2(page, Border.BorderThicknessProperty, new Thickness(0));
                SetV2(page, VisibilityProperty, Visibility.Collapsed);
            }

            v1Root.Visibility = Visibility.Collapsed;
            wb.Visibility = Visibility.Visible;
            ApplyWorkbenchSizes();
            ApplyWorkbenchPage();
            RefreshWorkbench();
            pickedMod = availableModsList.SelectedItem as IFrostyMod;
            detailsFromOrder = false;
            tabControl.SelectedItem = resources ? conflictsTabItem : appliedModsTabItem;
            movingTabs = false;
            UpdateDetails();
            ScrollLogToEnd();
        }

        private void LeaveWorkbench()
        {
            workbench = false;
            SaveWorkbenchColumns();
            bool resources = conflictsTabItem.IsSelected;
            movingTabs = true;
            tabControl.SelectedIndex = -1;
            tabControl.Items.Remove(filesTabItem);
            wb.OrderListHost.Child = null;
            appliedModsTabItem.Content = appliedTabGrid;
            RestoreMoved();
            tabControl.SelectedItem = resources ? conflictsTabItem : appliedModsTabItem;
            movingTabs = false;
            RestoreValues(v2Saved);
            availableModsList.ForgetHeights();
            ApplyOrderStyle();
            menu.Items.Remove(optionsTopMenuItem);
            optionsTopMenuItem = null;
            wb.DetailsHost.Child = null;
            filesHost.Child = null;
            detailsMod = null;
            pickedMod = null;
            wb.Visibility = Visibility.Collapsed;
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

        private void RefreshWorkbench()
        {
            if (wb.GameName.Text == "")
            {
                wb.GameName.Text = ProfilesLibrary.DisplayName;
                wb.GameIcon.Source = LoadGameIcon();
                wb.GameIcon.Visibility = wb.GameIcon.Source != null ? Visibility.Visible : Visibility.Collapsed;
                v2PluginsSubtitle.Text = "The plugins Frosty found, and which ones " + ProfilesLibrary.DisplayName + " uses";
            }

            wb.DexTab.Visibility = dexTabItem.Visibility;
            if (wb.DexTab.Visibility != Visibility.Visible && wb.DexTab.IsChecked == true)
                wb.ModsTab.IsChecked = true;

            UpdateNotInstalledButton();
            if (availableModsList.ItemsSource != null)
            {
                GroupAvailableMods();
                RefreshFilter();
            }
            UpdateV2Counts();
            QueueFitBars();
        }

        private void QueueFitBars()
        {
            if (workbench)
                Dispatcher.BeginInvoke(new Action(wb.FitBars), DispatcherPriority.Loaded);
        }

        private void SetWorkbenchButton(ButtonBase button, string text, string style = "TextButtonStyle")
        {
            SetV2(button, StyleProperty, wb.FindResource(style));
            SetV2(button, ContentProperty, text);
            SetV2(button, HeightProperty, style == "LaunchButtonStyle" ? 28.0 : 26.0);
            SetV2(button, WidthProperty, double.NaN);
            SetV2(button, PaddingProperty, style == "LaunchButtonStyle" ? new Thickness(20, 0, 20, 0) : new Thickness(9, 0, 9, 0));
            SetV2(button, MarginProperty, new Thickness(0));
        }

        private void SetWorkbenchCombo(ComboBox combo)
        {
            SetV2(combo, TemplateProperty, wb.FindResource("ComboTemplate"));
            SetV2(combo, HeightProperty, 26.0);
        }

        #region -- Pages and sizes --

        private void WorkbenchPage_Checked(object sender, RoutedEventArgs e)
        {
            if (!workbench)
                return;
            ApplyWorkbenchPage();
            ApplyV2FloatingPage();
        }

        private void ApplyWorkbenchPage()
        {
            bool mods = wb.ModsTab.IsChecked == true;
            wb.ModsPage.Visibility = mods && !floating ? Visibility.Visible : Visibility.Collapsed;
            wb.PageHost.Visibility = mods ? Visibility.Collapsed : Visibility.Visible;
            v2PluginsPage.Visibility = wb.PluginsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            v2DexPage.Visibility = wb.DexTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            v2LogPage.Visibility = wb.LogTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            if (wb.PluginsTab.IsChecked == true)
                FillV2Plugins();
            if (wb.DexTab.IsChecked == true)
                RefreshDexMods();
            if (wb.LogTab.IsChecked == true)
                ScrollLogToEnd();

            wb.TitlesHidden = floating;
            QueueFitBars();
        }

        private void ApplyWorkbenchSizes()
        {
            double share = Math.Max(0.15, Math.Min(0.85, Config.Get<double>(WorkbenchShareKey, 0.52)));
            wb.LeftColumn.Width = new GridLength(share, GridUnitType.Star);
            wb.RightColumn.Width = new GridLength(1 - share, GridUnitType.Star);

            bool maximized = wb.DetailsMaximize.IsChecked == true;
            wb.DetailsMaximize.ToolTip = maximized ? "Show the load order again" : "Use the whole height for this";
            wb.OrderPage.Visibility = maximized ? Visibility.Collapsed : Visibility.Visible;
            wb.DetailsSplitter.Visibility = wb.OrderPage.Visibility;
            wb.OrderRow.Height = maximized ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            wb.SplitRow.Height = new GridLength(maximized ? 0 : 5);
            if (maximized)
                wb.DetailsRow.Height = new GridLength(1, GridUnitType.Star);
            else
                LimitWorkbenchDetails();
        }

        // the wanted height is kept, but a small window leaves room for the load order
        private void LimitWorkbenchDetails()
        {
            if (wb.DetailsMaximize.IsChecked == true || wb.OrderFrame.ActualHeight <= 0)
                return;
            double wanted = Config.Get<double>(WorkbenchDetailsKey, 239);
            wb.DetailsRow.Height = new GridLength(Math.Max(91, Math.Min(wanted, (wb.OrderFrame.ActualHeight - 36) * 0.6 + 31)));
        }

        private void StoreWorkbenchSize(string key, double size)
        {
            Config.Add(key, size);
            Config.Save();
            ApplyWorkbenchSizes();
        }

        // the headers stay above their columns when the list gets a scroll bar
        private void WorkbenchOrder_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (!workbench || !(e.OriginalSource is ScrollViewer scroller) || scroller.TemplatedParent != appliedModsList)
                return;
            double bar = Math.Max(0, scroller.ActualWidth - scroller.ViewportWidth);
            if (Math.Abs(wb.OrderColumns.Margin.Right - bar) > 0.5)
                wb.OrderColumns.Margin = new Thickness(0, 0, bar, 0);
        }

        private void SaveWorkbenchColumns()
        {
            if (wb != null)
                Config.Add(WorkbenchColumnsKey, wb.SaveColumns());
        }

        #endregion

        #region -- Mod Collection --

        private void OpenShowMenu()
        {
            ContextMenu menu = new ContextMenu { PlacementTarget = wb.ShowButton, Placement = PlacementMode.Bottom };
            bool applied = appliedModsFilterButton.IsChecked == true, notApplied = notAppliedModsFilterButton.IsChecked == true;
            menu.Items.Add(ShowMenuItem("All Mods", !applied && !notApplied, () => ShowModsInPack(null)));
            menu.Items.Add(ShowMenuItem("Mods in This Pack", applied, () => ShowModsInPack(true)));
            menu.Items.Add(ShowMenuItem("Mods Not in This Pack", notApplied, () => ShowModsInPack(false)));
            if (rootDescriptionFilterButton.Visibility == Visibility.Visible)
            {
                bool root = rootDescriptionFilterButton.IsChecked == true;
                menu.Items.Add(new Separator());
                MenuItem item = ShowMenuItem("Only Mods That Need a Custom Swap Library", root, () =>
                {
                    rootDescriptionFilterButton.IsChecked = !root;
                    RefreshFilter();
                });
                item.ToolTip = rootDescriptionFilterButton.ToolTip as string;
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        private static MenuItem ShowMenuItem(string header, bool isChecked, Action click)
        {
            MenuItem item = V2MenuItem(header, null, (s, e) => click());
            item.IsChecked = isChecked;
            return item;
        }

        private void ShowModsInPack(bool? inPack)
        {
            appliedModsFilterButton.IsChecked = inPack == true;
            notAppliedModsFilterButton.IsChecked = inPack == false;
            if (inPack == false)
                notAppliedModsFilterButton_Click(notAppliedModsFilterButton, null);
            else
                appliedModsFilterButton_Click(appliedModsFilterButton, null);
        }

        private void OpenCategoriesMenu()
        {
            ContextMenu menu = new ContextMenu { PlacementTarget = wb.CategoriesButton, Placement = PlacementMode.Top };
            if (ManualCategories)
            {
                menu.Items.Add(V2MenuItem("New Category...", null, (s, e) => NewCategory(false)));
                menu.Items.Add(new Separator());
            }
            menu.Items.Add(V2MenuItem("Expand All Categories", null, availableExpandAll_Click));
            menu.Items.Add(V2MenuItem("Collapse All Categories", null, availableCollapseAll_Click));
            menu.Items.Add(new Separator());
            menu.Items.Add(ManualCategoriesMenuItem());
            menu.IsOpen = true;
        }

        private void ToggleNotInstalledDrawer()
        {
            if (drawerOpen)
                CloseNotInstalledDrawer();
            else
                OpenNotInstalledDrawer();
            UpdateNotInstalledButton();
        }

        private void UpdateNotInstalledButton()
        {
            if (!workbench)
                return;
            int count = notInstalledMods.Count(mod => !mod.IsPlaceholder);
            wb.NotInstalledButton.Content = count > 0 ? "Not Installed (" + count + ")" : "Not Installed";
            wb.NotInstalledButton.IsChecked = drawerOpen;
            wb.NotInstalledButton.Visibility = InputFolders.Count > 0 && !KeepDrawerOpen ? Visibility.Visible : Visibility.Collapsed;
        }

        #endregion

        #region -- Load Order and details --

        private void OpenOrderCategoriesMenu()
        {
            ContextMenu menu = new ContextMenu { PlacementTarget = wb.OrderCategoriesButton, Placement = PlacementMode.Top };
            menu.Items.Add(V2MenuItem("New Category...", null, separatorButton_Click));
            menu.Items.Add(new Separator());
            menu.Items.Add(V2MenuItem("Expand All Categories", null, appliedExpandAll_Click));
            menu.Items.Add(V2MenuItem("Collapse All Categories", null, appliedCollapseAll_Click));
            menu.IsOpen = true;
        }

        // the Workbench load order is always in view
        private void ShowLoadOrder()
        {
            if (!workbench)
                appliedModsTabItem.IsSelected = true;
        }

        private DispatcherTimer conflictsTimer;

        // the load order can change while Resources is open, so several changes in a row share one update
        private void QueueConflicts()
        {
            if (conflictsTimer == null)
            {
                conflictsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                conflictsTimer.Tick += (s, e) =>
                {
                    if (Mouse.LeftButton == MouseButtonState.Pressed)
                        return;
                    conflictsTimer.Stop();
                    if (workbench && conflictsTabItem.IsSelected)
                        UpdateConflicts();
                };
            }
            conflictsTimer.Stop();
            conflictsTimer.Start();
        }

        private void ShowWorkbenchDetails(IFrostyMod mod)
        {
            if (mod != detailsMod || mod == null)
            {
                detailsMod = mod;
                filesHost.Child = null;
                wb.DetailsHost.Child = mod == null ? null : NewWorkbenchDetails(mod, "DetailsStyle");
                wb.NoDetails.Visibility = mod == null ? Visibility.Visible : Visibility.Collapsed;
            }
            UpdateDetailsPack();
            ShowWorkbenchFiles();
        }

        // the list of files is only read while its tab is open
        private void ShowWorkbenchFiles()
        {
            if (filesTabItem.IsSelected && filesHost.Child == null)
                filesHost.Child = detailsMod == null ? null : NewWorkbenchDetails(detailsMod, "FilesStyle");
        }

        private Controls.FrostyModDescription NewWorkbenchDetails(IFrostyMod mod, string style)
        {
            Controls.FrostyModDescription details = new Controls.FrostyModDescription { Mod = mod, Style = (Style)wb.FindResource(style) };
            details.ScreenshotClicked += ModDescPanel_ScreenshotClicked;
            return details;
        }

        private void UpdateWorkbenchCounts()
        {
            string filter = appliedModsFilterButton.IsChecked == true ? "In Pack" : notAppliedModsFilterButton.IsChecked == true ? "Not in Pack" : "All";
            if (rootDescriptionFilterButton.IsChecked == true)
                filter = "Swap Library";
            if (wb.ShowButton.Content as string != "Show: " + filter)
            {
                wb.ShowButton.Content = "Show: " + filter;
                QueueFitBars();
            }
            wb.ShowFlags(availableMods.Any(mod => mod.ModDetails.HasDexResource || mod.ModDetails.HasRootResource));

            UpdateWorkbenchNew();
            int applied = selectedPack?.AppliedMods.Count(mod => !mod.IsSeparator) ?? 0;
            int enabled = selectedPack?.AppliedMods.Count(mod => !mod.IsSeparator && mod.IsEnabled) ?? 0;
            wb.PackStatus.Text = applied == 0 ? V2PackTitle + ": no mods yet" : V2PackTitle + ": " + enabled + " of " + applied + " enabled";
            UpdateDetailsPack();
        }

        private void UpdateWorkbenchNew()
        {
            int fresh = NewMods.Current.AnyNew ? availableMods.Count(NewMods.Current.IsNew) : 0;
            wb.NewStatus.Text = fresh > 0 ? ", " + fresh + " new" : "";
        }

        #endregion
    }
}
