using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Mod;
using Frosty.Core.Windows;
using FrostySdk;
using GongSolutions.Wpf.DragDrop;
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FrostyModManager
{
    // [Fork] UIv2 (Options > Theme > Layout): the UIv1 controls are moved into a second layout, so both run the same code
    public partial class MainWindow
    {
        private const string LayoutKey = "UILayout";
        private const string CompactHeaderKey = "UIv2CompactHeader";
        private const string CategoryListKey = "UIv2CategoryList";
        private const string SortKey = "UIv2Sort";

        private sealed class MovedElement
        {
            public FrameworkElement Element;
            public object Parent;
            public int Index;
        }

        private sealed class SavedValue
        {
            public DependencyObject Target;
            public DependencyProperty Property;
            public object Value;
        }

        private readonly List<MovedElement> v2Moved = new List<MovedElement>();
        private readonly List<SavedValue> v2Saved = new List<SavedValue>();
        private readonly V2ModSort v2Sort = new V2ModSort();
        private bool v2;
        private bool v2CategoryListOn = true;
        private string v2Category;
        private bool v2Updating;
        private string v2CategorySignature;
        private bool v2PluginsFilled;
        private bool v2HeaderFilled;

        internal static bool IsUIv2Wanted => ModManagerOptionsData.GetLayout() == "UIv2";

        // the layouts with a category list beside the mods
        private bool HasCategoryList => v2 || unreal;

        // the layouts with pages for Plugins, Dex Mods and the Log
        private bool HasPages => HasCategoryList || workbench;

        private bool V2FlatList => (HasCategoryList && v2CategoryListOn) || UnrealTiles;

        private void InitUIv2()
        {
            v2CategoryListOn = Config.Get<bool>(CategoryListKey, true);
            int sort = Config.Get<int>(SortKey, 0);
            v2Sort.Mode = (sort >= 0 && sort <= 2) ? sort : 0;
            v2SortComboBox.SelectedIndex = v2Sort.Mode;
            FillThemeMenu(themesMenuItem.Items);
            orderComboBox.SelectionChanged += (s, e) => UpdateV2OrderHint();
            appliedModsList.IsKeyboardFocusWithinChanged += DetailsList_FocusChanged;
            availableModsList.IsKeyboardFocusWithinChanged += DetailsList_FocusChanged;
        }

        // floating panes are docked while the layout changes, then float again in the new layout
        private void ApplyLayoutAndPanes()
        {
            if (floating && (IsUIv2Wanted != v2 || IsUnrealWanted != unreal || IsWorkbenchWanted != workbench || OriginalLook.IsWanted != original))
                DockPanes();
            ApplyLayout();
            ApplyFloatingPanes();
        }

        private void ApplyLayout()
        {
            bool wanted = IsUIv2Wanted;
            if (original && !OriginalLook.IsWanted)
                LeaveOriginal();
            if (!wanted && v2)
                LeaveUIv2();
            if (!IsUnrealWanted && unreal)
                LeaveUnreal();
            if (!IsWorkbenchWanted && workbench)
                LeaveWorkbench();
            ApplyLook();
            if (wanted && !v2)
                EnterUIv2();
            else if (v2)
                RefreshV2();
            if (IsUnrealWanted && !unreal)
                EnterUnreal();
            else if (unreal)
                RefreshUnreal();
            if (IsWorkbenchWanted && !workbench)
                EnterWorkbench();
            else if (workbench)
                RefreshWorkbench();
            if (OriginalLook.IsWanted && !original)
                EnterOriginal();
        }

        private void EnterUIv2()
        {
            v2 = true;

            // header
            MoveTo(packsComboBox, v2PackHost);
            SetV2(packsComboBox, WidthProperty, 170.0);
            SetV2(packsComboBox, HeightProperty, 26.0);
            MoveTo(launchButton, v2LaunchHost);
            SetV2(launchButton, HeightProperty, 34.0);
            SetV2(launchButton, MarginProperty, new Thickness(0, 0, 8, 0));
            SetV2(launchButton, PaddingProperty, new Thickness(16, 0, 20, 0));
            MoveTo(toolbarToolsPanel, v2LaunchHost);
            SetV2(toolbarToolsPanel, MarginProperty, new Thickness(0, 0, 8, 0));
            MoveTo(createShortcutButton, v2LaunchHost);
            SetV2(createShortcutButton, MarginProperty, new Thickness(0, 0, 8, 0));

            // Mod Collection
            MoveTo(installModButton, v2LibraryButtons);
            MoveTo(uninstallModButton, v2LibraryButtons);
            MoveTo(availableModsFilterTextBox, v2SearchHost, 0);
            SetV2(availableModsFilterTextBox, HeightProperty, 28.0);
            SetV2(availableModsFilterTextBox, PaddingProperty, new Thickness(4, 0, 26, 0));
            SetV2(availableModsFilterTextBox, FrostyWatermarkTextBox.WatermarkTextProperty, FilterAsYouType ? "Search mods" : "Search mods, then press Enter");
            MoveTo(clearNewButton, v2FilterHost);
            SetV2(clearNewButton, MarginProperty, new Thickness(0, 0, 8, 0));
            MoveTo(availableExpandAllButton, v2FilterHost);
            MoveTo(availableCollapseAllButton, v2FilterHost);
            SetV2(availableExpandAllButton, MarginProperty, new Thickness(0, 0, 4, 0));
            SetV2(availableCollapseAllButton, MarginProperty, new Thickness(0, 0, 8, 0));
            SetV2(availableExpandAllButton, VisibilityProperty, Visibility.Visible);
            SetV2(availableCollapseAllButton, VisibilityProperty, Visibility.Visible);
            MoveTo(appliedModsFilterButton, v2FilterHost);
            MoveTo(notAppliedModsFilterButton, v2FilterHost);
            SetV2(notAppliedModsFilterButton, MarginProperty, new Thickness(4, 0, 0, 0));
            MoveTo(rootDescriptionFilterButton, v2FilterHost);
            SetV2(rootDescriptionFilterButton, MarginProperty, new Thickness(4, 0, 0, 0));
            MoveTo(availableModsList, v2LibraryListHost);
            MoveTo(notInstalledDrawer, v2DrawerHost);
            SetV2(availableModsList, ListView.ViewProperty, null);
            SetV2(availableModsList, ItemsControl.ItemTemplateProperty, FindResource("V2LibraryRowTemplate"));
            SetV2(availableModsList, ItemsControl.ItemContainerStyleProperty, FindResource("V2LibraryItemStyle"));
            SetV2(availableModsList, ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            MoveTo(addModButton, v2AddHost);

            // Active Pack
            MoveTo(separatorButton, v2PackButtons);
            MoveTo(appliedExpandAllButton, v2PackButtons);
            MoveTo(appliedCollapseAllButton, v2PackButtons);
            SetV2(separatorButton, HeightProperty, 28.0);
            SetV2(separatorButton, WidthProperty, 30.0);
            SetV2(appliedExpandAllButton, HeightProperty, 28.0);
            SetV2(appliedCollapseAllButton, HeightProperty, 28.0);
            SetV2(appliedExpandAllButton, MarginProperty, new Thickness(6, 0, 0, 0));
            MoveTo(orderComboBox, v2OrderHost);
            SetV2(orderComboBox, MarginProperty, new Thickness(10, 0, 0, 0));
            SetV2(appliedToolbar, VisibilityProperty, Visibility.Collapsed);
            MoveTo(tabControl, v2TabsHost);
            MoveTo(tabContent, v2TabContentHost);
            SetV2(appliedModsTabItem, HeaderedContentControl.HeaderProperty, "Load Order");
            SetV2(modDescTabItem, HeaderedContentControl.HeaderProperty, "Details");
            SetV2(appliedModsList, ItemsControl.ItemTemplateProperty, FindResource("V2AppliedRowTemplate"));
            MoveTo(upButton, v2MoveHost);
            MoveTo(downButton, v2MoveHost);
            MoveTo(removeButton, v2MoveHost);
            SetV2(upButton, MarginProperty, new Thickness(0));
            SetV2(downButton, MarginProperty, new Thickness(4, 0, 0, 0));
            SetV2(removeButton, MarginProperty, new Thickness(4, 0, 0, 0));

            // other pages
            MoveTo(tb, v2LogHost);
            MoveTo(dexPagePanel, v2DexHost);

            // Tools menu entries that only make sense in UIv1
            SetV2(resetColumnsMenuItem, VisibilityProperty, Visibility.Collapsed);
            MoveTo(showAvailableButton, v2TopRight, 0);
            MoveTo(showAppliedButton, v2TopRight, 1);
            SetV2(showAvailableText, TextBlock.TextProperty, "Mod Collection");
            SetV2(showAppliedText, TextBlock.TextProperty, V2PackTitle);
            SetV2(showAvailableButton, ToolTipProperty, "Show the Mod Collection window again");
            SetV2(showAppliedButton, ToolTipProperty, "Show the pack window again");

            v1Root.Visibility = Visibility.Collapsed;
            v2Root.Visibility = Visibility.Visible;

            ApplyV2CategoryList();
            RefreshV2();
        }

        private void LeaveUIv2()
        {
            v2 = false;
            RestoreMoved();
            RestoreValues(v2Saved);

            v2Root.Visibility = Visibility.Collapsed;
            v1Root.Visibility = Visibility.Visible;

            if (availableModsList.ItemsSource != null)
            {
                GroupAvailableMods();
                RefreshFilter();
            }
        }

        private void RestoreMoved(int keep = 0)
        {
            for (int i = v2Moved.Count - 1; i >= keep; i--)
            {
                MovedElement moved = v2Moved[i];
                Detach(moved.Element);
                switch (moved.Parent)
                {
                    case Panel panel:
                        panel.Children.Insert(Math.Min(moved.Index, panel.Children.Count), moved.Element);
                        break;
                    case Decorator decorator:
                        decorator.Child = moved.Element;
                        break;
                    case ContentControl content:
                        content.Content = moved.Element;
                        break;
                }
            }
            v2Moved.RemoveRange(keep, v2Moved.Count - keep);
        }

        private void RefreshV2()
        {
            if (!v2HeaderFilled)
            {
                v2HeaderFilled = true;
                v2GameTitle.Text = ProfilesLibrary.DisplayName;
                v2PluginsSubtitle.Text = "The plugins Frosty found, and which ones " + ProfilesLibrary.DisplayName + " uses";
                ImageSource icon = LoadGameIcon();
                v2GameIcon.Source = icon;
                v2GameIconFrame.Tag = icon;
            }

            v2DexTab.Visibility = dexTabItem.Visibility;
            if (v2DexTab.Visibility != Visibility.Visible && v2DexTab.IsChecked == true)
                v2ModsTab.IsChecked = true;

            ApplyV2Header();
            UpdateV2OrderHint();
            UpdateV2Counts();

            if (availableModsList.ItemsSource != null)
            {
                GroupAvailableMods();
                RefreshFilter();
            }
        }

        #region -- Moving controls --

        private void MoveTo(FrameworkElement element, Panel target, int index = -1)
        {
            if (!Remember(element))
                return;
            if (index < 0 || index > target.Children.Count)
                target.Children.Add(element);
            else
                target.Children.Insert(index, element);
        }

        private void MoveTo(FrameworkElement element, Decorator target)
        {
            if (Remember(element))
                target.Child = element;
        }

        private bool Remember(FrameworkElement element)
        {
            MovedElement moved = new MovedElement { Element = element, Parent = element.Parent };
            if (element.Parent is Panel panel)
                moved.Index = panel.Children.IndexOf(element);
            else if (!(element.Parent is Decorator) && !(element.Parent is ContentControl))
                return false;

            Detach(element);
            v2Moved.Add(moved);
            return true;
        }

        private static void Detach(FrameworkElement element)
        {
            switch (element.Parent)
            {
                case Panel panel:
                    panel.Children.Remove(element);
                    break;
                case Decorator decorator:
                    decorator.Child = null;
                    break;
                case ContentControl content:
                    content.Content = null;
                    break;
            }
        }

        private void SetV2(DependencyObject target, DependencyProperty property, object value)
        {
            SaveValue(v2Saved, target, property);
            target.SetValue(property, value);
        }

        private static void SaveValue(List<SavedValue> list, DependencyObject target, DependencyProperty property)
        {
            object value = target.ReadLocalValue(property);
            // a DynamicResource value can't be set again as it is read, only its key can
            if (value is Expression && !(value is BindingExpressionBase))
                value = new ResourceReferenceExpressionConverter().ConvertTo(null, CultureInfo.InvariantCulture, value, typeof(MarkupExtension));
            list.Add(new SavedValue { Target = target, Property = property, Value = value });
        }

        // tabs that were moved out of a layout's own tab strip keep that layout's look
        private void ClearTabStyles()
        {
            foreach (TabItem tab in tabControl.Items)
                tab.ClearValue(StyleProperty);
        }

        private static void RestoreValues(List<SavedValue> list)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                SavedValue saved = list[i];
                if (saved.Value == DependencyProperty.UnsetValue)
                    saved.Target.ClearValue(saved.Property);
                else if (saved.Value is BindingExpressionBase binding)
                    BindingOperations.SetBinding(saved.Target, saved.Property, binding.ParentBindingBase);
                else if (saved.Value is DynamicResourceExtension resource)
                    ((FrameworkElement)saved.Target).SetResourceReference(saved.Property, resource.ResourceKey);
                else
                    saved.Target.SetValue(saved.Property, saved.Value);
            }
            list.Clear();
        }

        #endregion

        #region -- Header --

        private void ApplyV2Header()
        {
            bool compact = Config.Get<bool>(CompactHeaderKey, false) || v2ModsTab.IsChecked != true;

            v2HeaderText.Children.Remove(v2SwitchGameButton);
            v2HeaderText.Children.Remove(v2GameTitle);
            v2HeaderButtons.Children.Remove(v2SwitchGameButton);
            v2HeaderButtons.Children.Remove(v2GameTitle);

            if (compact)
            {
                v2HeaderButtons.Children.Insert(0, v2GameTitle);
                v2HeaderButtons.Children.Insert(1, v2SwitchGameButton);
                v2GameTitle.FontSize = 20;
                v2GameTitle.Margin = new Thickness(0, 0, 10, 6);
                v2GameTitle.VerticalAlignment = VerticalAlignment.Center;
                v2SwitchGameButton.Height = 34;
                v2SwitchGameButton.Margin = new Thickness(0, 0, 14, 6);
                v2HeaderText.Margin = new Thickness(16, 12, 16, 6);
                v2GameIconFrame.Visibility = Visibility.Collapsed;
            }
            else
            {
                v2HeaderText.Children.Insert(0, v2SwitchGameButton);
                v2HeaderText.Children.Insert(1, v2GameTitle);
                v2GameTitle.FontSize = 32;
                v2GameTitle.Margin = new Thickness(0, 2, 0, 12);
                v2GameTitle.VerticalAlignment = VerticalAlignment.Top;
                v2SwitchGameButton.Height = 24;
                v2SwitchGameButton.Margin = new Thickness(-6, 0, 0, 0);
                v2HeaderText.Margin = new Thickness(22, 16, 170, 12);
                v2GameIconFrame.Visibility = v2GameIconFrame.Tag != null ? Visibility.Visible : Visibility.Collapsed;
            }

            bool onMods = v2ModsTab.IsChecked == true;
            v2CompactButton.Visibility = onMods ? Visibility.Visible : Visibility.Collapsed;
            v2CompactGlyph.Text = compact ? "" : "";
            v2CompactText.Text = compact ? "Bigger Header" : "Smaller Header";
        }

        private void v2CompactButton_Click(object sender, RoutedEventArgs e)
        {
            Config.Add(CompactHeaderKey, !Config.Get<bool>(CompactHeaderKey, false));
            Config.Save();
            ApplyV2Header();
            ApplyV2FloatingPage();
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[] ids, uint count, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        // the exe's own icon at a size that stays sharp in the header
        private static ImageSource LoadGameIcon()
        {
            try
            {
                string exe = Path.Combine(Config.Get<string>("GamePath", "", ConfigScope.Game), ProfilesLibrary.ProfileName + ".exe");
                if (!File.Exists(exe))
                    return null;

                IntPtr[] icons = new IntPtr[1];
                int[] ids = new int[1];
                foreach (int size in new[] { 256, 128, 64, 48 })
                {
                    if (PrivateExtractIcons(exe, 0, size, size, icons, ids, 1, 0) == 0 || icons[0] == IntPtr.Zero)
                        continue;
                    try
                    {
                        BitmapSource image = Imaging.CreateBitmapSourceFromHIcon(icons[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        image.Freeze();
                        return image;
                    }
                    finally
                    {
                        DestroyIcon(icons[0]);
                    }
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        private void v2ManagePackButton_Click(object sender, RoutedEventArgs e)
        {
            ContextMenu menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
            menu.Items.Add(V2MenuItem("Add Pack...", "", addProfileButton_Click));
            menu.Items.Add(V2MenuItem("Rename Pack...", "", packRename_Click));
            menu.Items.Add(V2MenuItem("Duplicate Pack...", null, packDuplicate_Click));
            menu.Items.Add(V2MenuItem("Remove Pack", "", removeProfileButton_Click));
            menu.Items.Add(new Separator());
            menu.Items.Add(V2MenuItem("Import Pack...", "", packImport_Click));
            menu.Items.Add(V2MenuItem("Export Pack...", "", packExport_Click));
            menu.Items.Add(new Separator());
            menu.Items.Add(V2MenuItem("Create Collection...", null, collectionExport_Click));
            menu.IsOpen = true;
        }

        private static MenuItem V2MenuItem(string header, string glyph, RoutedEventHandler click)
        {
            MenuItem item = new MenuItem { Header = header };
            if (glyph != null)
            {
                TextBlock icon = new TextBlock { Text = glyph };
                icon.SetResourceReference(StyleProperty, "GlyphTextStyle");
                icon.SetResourceReference(TextBlock.ForegroundProperty, "IconBrush");
                item.Icon = icon;
            }
            item.Click += click;
            return item;
        }

        #endregion

        #region -- Top bar --

        private void v2PageTab_Checked(object sender, RoutedEventArgs e)
        {
            if (v2Root == null || v2ModsPage == null)
                return;

            v2ModsPage.Visibility = v2ModsTab.IsChecked == true && !floating ? Visibility.Visible : Visibility.Collapsed;
            v2PluginsPage.Visibility = v2PluginsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            v2DexPage.Visibility = v2DexTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            v2LogPage.Visibility = v2LogTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

            if (v2PluginsTab.IsChecked == true)
                FillV2Plugins();
            if (v2DexTab.IsChecked == true && v2)
                RefreshDexMods();
            if (v2)
            {
                ApplyV2Header();
                ApplyV2FloatingPage();
            }
        }

        private RadioButton ModsPageTab => workbench ? wb.ModsTab : unreal ? ui.ModsTab : v2ModsTab;

        private bool OnModsPage => ModsPageTab.IsChecked == true;

        private bool V2PageOverPanes => HasPages && floating && !OnModsPage;

        // with Floating Panes the bar is the header; another page makes it tall enough to show that page
        private void ApplyV2FloatingPage()
        {
            if (!HasPages || !floating || closingPanes)
                return;

            if (OnModsPage)
            {
                barHeight = MeasureV2BarHeight();
                SetBarHeight(barHeight);
            }
            else
            {
                SetBarHeight(Math.Max(MeasureV2BarHeight() + 320 * FrostyFontScale.Scale, dockedBounds.Height));
            }
            ShowPanes(IsVisible);
        }

        // title bar, top bar and game header, at the current Font Size
        private double MeasureV2BarHeight()
        {
            UpdateLayout();
            double scale = FrostyFontScale.Scale;
            double chrome = ActualHeight - rootGrid.ActualHeight * scale;
            if (double.IsNaN(chrome) || chrome < 0 || chrome > 120 * scale)
                chrome = 32 * scale;
            double content = workbench ? wb.TopBar.ActualHeight + wb.StatusBar.ActualHeight : unreal ? ui.TopBar.ActualHeight + ui.StatusBar.ActualHeight : v2TopBar.ActualHeight + v2Header.ActualHeight + v2Header.Margin.Top + 12;
            return Math.Round(chrome + content * scale);
        }

        // the Tools and Help entries are lent to the drop-down while it is open, so the UIv1 menu keeps them
        private void v2MenuButton_Click(object sender, RoutedEventArgs e)
        {
            MenuItem source = sender == v2ToolsButton ? toolsMenuItem : helpMenuItem;
            List<object> items = source.Items.Cast<object>().ToList();
            source.Items.Clear();

            ContextMenu menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
            foreach (object item in items)
                menu.Items.Add(item);

            menu.Closed += (s, a) => Dispatcher.BeginInvoke(new Action(() =>
            {
                menu.Items.Clear();
                foreach (object item in items)
                    source.Items.Add(item);
            }), DispatcherPriority.Background);

            menu.IsOpen = true;
        }

        private void v2ThemeButton_Click(object sender, RoutedEventArgs e)
        {
            ContextMenu menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
            FillThemeMenu(menu.Items);
            MarkThemeMenu(menu.Items);
            menu.IsOpen = true;
        }

        // [Fork] the UIv1 Themes menu shows the same list as the UIv2 Theme drop-down
        private void themesMenuItem_SubmenuOpened(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource == themesMenuItem)
                MarkThemeMenu(themesMenuItem.Items);
        }

        // the entries stay the same, a menu that gets new ones while it opens can close and open again by itself
        private static void MarkThemeMenu(ItemCollection items)
        {
            foreach (MenuItem item in items.OfType<MenuItem>())
            {
                if (item.Tag is string theme)
                {
                    item.IsChecked = theme == FrostyThemeManager.CurrentTheme;
                    item.IsEnabled = !OriginalLook.IsOn;
                }
                else if (item.Tag is int layout)
                {
                    item.IsChecked = ModManagerOptionsData.LayoutValues[layout] == ModManagerOptionsData.GetLayout();
                }
            }
        }

        private void FillThemeMenu(ItemCollection items)
        {
            for (int i = 0; i < FrostyThemeManager.ThemeNames.Length; i++)
            {
                string name = FrostyThemeManager.ThemeNames[i];
                MenuItem item = new MenuItem { Header = FrostyThemeManager.ThemeDisplayNames[i], Tag = name };
                item.Click += (s, a) => PickTheme(name);
                items.Add(item);
            }

            items.Add(new Separator());
            // a title, not a choice; a disabled item would draw it in the dim disabled color
            MenuItem title = new MenuItem { Header = "UI Layout", FontWeight = FontWeights.SemiBold, IsHitTestVisible = false, Focusable = false };
            title.SetResourceReference(ForegroundProperty, "HeaderFontBrush");
            items.Add(title);
            for (int i = 0; i < ModManagerOptionsData.LayoutValues.Count; i++)
            {
                string layout = ModManagerOptionsData.LayoutValues[i];
                MenuItem item = new MenuItem { Header = ModManagerOptionsData.LayoutNames[i], Tag = i };
                item.Click += (s, a) => PickLayout(layout);
                items.Add(item);
            }

            items.Add(new Separator());
            MenuItem reset = V2MenuItem("Reset Layout", null, (s, a) => ResetLayout());
            reset.ToolTip = "Put the sizes and views of this layout back the way they were at first. Your mods, packs and theme stay as they are.";
            items.Add(reset);
        }

        // the same switch as Options > Theme > Layout; waits for the menu to close, since the switch moves the controls
        private void PickLayout(string layout)
        {
            if (layout == ModManagerOptionsData.GetLayout())
                return;
            string before = ModManagerOptionsData.GetLayout();
            Config.Add(LayoutKey, layout);
            Config.Save();
            Dispatcher.BeginInvoke(new Action(() =>
            {
                SwapLayoutTheme(before, layout, Config.Get<string>("Theme", FrostyThemeManager.DefaultTheme));
                ApplyLayoutAndPanes();
                UpdateFilterWatermark();
                GroupAvailableMods();
            }), DispatcherPriority.Background);
        }

        // [Fork] the open layout gets its first sizes and views back
        private void ResetLayout()
        {
            string[] keys = unreal ? new[] { TilesKey, TileSizeKey, SideWidthKey, TopShareKey, MaximizedKey, SideBySideKey, CollectionShareKey, LogHeightKey, CategoryListKey, V2SidebarWidthKey, DrawerWidthKey }
                : workbench ? new[] { WorkbenchShareKey, WorkbenchDetailsKey, DrawerWidthKey }
                : v2 ? new[] { CompactHeaderKey, CategoryListKey, V2SidebarWidthKey, DrawerWidthKey }
                : new[] { DrawerWidthKey };
            foreach (string key in keys)
                Config.Remove(key);

            v2CategoryListOn = Config.Get<bool>(CategoryListKey, true);
            unrealTiles = Config.Get<bool>(TilesKey, true);
            resetColumnsMenuItem_Click(null, null);
            paneSplit = 0.5;
            DrawerWidth = DrawerDefaultWidth;
            if (drawerOpen)
                SetDrawerWidth(DrawerWidth);
            if (unreal)
            {
                ui.ResetDetails();
                ApplyUnrealSizes();
                ScrollLogToEnd();
            }
            else if (workbench)
            {
                wb.DetailsMaximize.IsChecked = false;
                ApplyWorkbenchSizes();
            }
            else
            {
                ColumnDefinitionCollection columns = (v2 ? v2ModsPage : contentGrid).ColumnDefinitions;
                columns[0].Width = new GridLength(v2 ? 1.1 : 1, GridUnitType.Star);
                columns[columns.Count - 1].Width = new GridLength(1, GridUnitType.Star);
                appliedModDescHeight = DescDefaultHeight;
                if (appliedModDescPanel.Visibility == Visibility.Visible)
                    appliedModDescRow.Height = new GridLength(appliedModDescHeight);
            }
            if (HasCategoryList)
                ApplyV2CategoryList();
            ApplyLayout();
            ApplyV2FloatingPage();
            resetPanesMenuItem_Click(null, null);
            Config.Save();
        }

        // during Dragon Age Day the event theme would win, so a pick here also sets the event's theme
        private static void PickTheme(string name)
        {
            Config.Add("Theme", name);
            if (FrostyThemeManager.IsDragonAgeDayEvent)
                Config.Add("DragonAgeDayTheme", Array.IndexOf(FrostyThemeManager.DragonAgeDayThemes, name) >= 0 ? name : "Off");
            Config.Save();
            BaseOptionsData.ApplyTheme();
        }

        #endregion

        #region -- Mod Collection --

        private void ApplyV2CategoryList()
        {
            v2FoldersToggle.IsChecked = v2CategoryListOn;
            v2SidebarColumn.Width = new GridLength(v2CategoryListOn ? Math.Max(V2SidebarMinWidth, Config.Get<double>(V2SidebarWidthKey, 190)) : 0);
            v2Sidebar.Visibility = v2CategoryListOn ? Visibility.Visible : Visibility.Collapsed;
            v2SidebarGrip.Visibility = v2Sidebar.Visibility;
            availableExpandAllButton.Visibility = V2FlatList ? Visibility.Collapsed : Visibility.Visible;
            availableCollapseAllButton.Visibility = availableExpandAllButton.Visibility;
            if (!v2CategoryListOn)
                v2Category = null;
            if (v2)
                ShowV2Columns(!v2CategoryListOn);
            else if (unreal)
                ShowUnrealList();
        }

        // [Fork] the categories list can be made wider, and keeps its width
        private const string V2SidebarWidthKey = "V2CategoriesWidth";
        private const double V2SidebarMinWidth = 150;

        private void v2SidebarGrip_DragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
        {
            Grid grid = (Grid)v2Sidebar.Parent;
            double max = Math.Max(V2SidebarMinWidth, grid.ActualWidth - v2DrawerHost.ActualWidth - 250);
            double width = Math.Max(V2SidebarMinWidth, Math.Min(v2SidebarColumn.ActualWidth + e.HorizontalChange, max));
            v2SidebarColumn.Width = new GridLength(width);
        }

        private void v2SidebarGrip_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
        {
            Config.Add(V2SidebarWidthKey, v2SidebarColumn.Width.Value);
            Config.Save();
        }

        // [Fork] with Categories off, the Mod Collection uses the UIv1 columns, so they can sort the list
        private void ShowV2Columns(bool columns)
        {
            availableModsList.View = columns ? availableGridView : null;
            availableModsList.ItemTemplate = columns ? null : (DataTemplate)FindResource("V2LibraryRowTemplate");
            availableModsList.ItemContainerStyle = (Style)FindResource(columns ? "ModTooltipListViewItemStyle" : "V2LibraryItemStyle");
            ScrollViewer.SetHorizontalScrollBarVisibility(availableModsList, columns ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled);
            resetColumnsMenuItem.Visibility = columns ? Visibility.Visible : Visibility.Collapsed;
        }

        private void v2FoldersToggle_Click(object sender, RoutedEventArgs e) => SetCategoryListOn(v2FoldersToggle.IsChecked == true);

        private void SetCategoryListOn(bool on)
        {
            v2CategoryListOn = on;
            Config.Add(CategoryListKey, v2CategoryListOn);
            Config.Save();
            ApplyV2CategoryList();
            if (availableModsList.ItemsSource != null)
            {
                GroupAvailableMods();
                RefreshFilter();
            }
        }

        private void v2SortComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (v2SortComboBox.SelectedIndex < 0)
                return;

            v2Sort.Mode = v2SortComboBox.SelectedIndex;
            if (!HasCategoryList)
                return;

            // a column sort would hide the change
            columnSort.Column = null;
            Config.Add(ColumnSortKey, "");
            Config.Add(SortKey, v2Sort.Mode);
            if (availableModsList.ItemsSource != null)
                GroupAvailableMods();
        }

        private bool V2CategoryMatch(IFrostyMod mod)
        {
            if (!V2FlatList || v2Category == null)
                return true;

            // [DAV fix] mods in the Needs Custom Swap Library entry stay in their own category too
            if (IsRootDescriptionGroup(v2Category))
                return modCategories.InRootGroup(mod);
            string category = modCategories.CategoryOf(mod);
            return ModCategoryGrouping.Nested
                ? ModCategoryGrouping.IsSameOrInside(category, v2Category)
                : string.Equals(category, v2Category, StringComparison.OrdinalIgnoreCase);
        }

        private void RefreshV2Categories()
        {
            UpdateNotInstalledButton();
            if (!HasCategoryList)
                return;

            UpdateNotInstalledTab();
            v2NewCategoryButton.Visibility = ManualCategories ? Visibility.Visible : Visibility.Collapsed;

            List<string> paths = modCategories.AllNames().ToList();
            // [Fork] subcategories fold under their parent, remembered with the grouped list's folded categories
            bool tree = ModCategoryGrouping.Nested && paths.Any(path => ModCategoryGrouping.Depth(path) > 1);

            // [Fork] Highlight New Mods
            List<IFrostyMod> newMods = availableMods.Where(NewMods.Current.IsNew).ToList();
            List<string> newCategories = newMods.Select(mod => modCategories.CategoryOf(mod)).ToList();
            if (newMods.Any(modCategories.InRootGroup))
                newCategories.Add(ModCategoryGrouping.RootDescriptionCategory);
            bool HasNew(string path) => newCategories.Any(category => ModCategoryGrouping.Nested ? ModCategoryGrouping.IsSameOrInside(category, path) : string.Equals(category, path, StringComparison.OrdinalIgnoreCase));

            List<V2Category> list = new List<V2Category> { new V2Category(null, "All Mods", availableMods.Count, 0) { IsNew = newCategories.Count > 0 } };
            // [DAV fix] Needs Custom Swap Library, under All Mods or at the bottom
            string root = ModCategoryGrouping.RootDescriptionCategory;
            V2Category rootGroup = modCategories.RootGroup ? new V2Category(root, RootGroupName, availableMods.Count(modCategories.InRootGroup), 0, tree, false, false) { IsNew = HasNew(root) } : null;
            if (rootGroup != null && !modCategories.RootGroupLast)
                list.Add(rootGroup);
            foreach (string path in paths)
            {
                if (tree && paths.Any(parent => V2Folded(parent) && IsInside(path, parent)))
                    continue;

                int count = ModCategoryGrouping.Nested
                    ? availableMods.Count(mod => ModCategoryGrouping.IsSameOrInside(modCategories.CategoryOf(mod), path))
                    : availableMods.Count(mod => string.Equals(modCategories.CategoryOf(mod), path, StringComparison.OrdinalIgnoreCase));
                int depth = ModCategoryGrouping.Nested ? ModCategoryGrouping.Depth(path) - 1 : 0;
                bool hasChildren = tree && paths.Any(child => IsInside(child, path));
                list.Add(new V2Category(path, ModCategoryGrouping.Nested ? ModCategoryGrouping.LastPart(path) : path, count, depth, tree, hasChildren, hasChildren && V2Folded(path)) { IsNew = HasNew(path) });
            }
            // [Fork] Input Mod Folders; not while the drawer shows them
            if (notInstalledMods.Count > 0 && !drawerOpen)
                list.Add(new V2Category(InputMods.Category, InputMods.Category, notInstalledMods.Count(mod => !mod.IsPlaceholder), 0, tree, false, false));
            if (rootGroup != null && modCategories.RootGroupLast)
                list.Add(rootGroup);

            string signature = string.Join("|", list.Select(c => c.Path + ":" + c.Count + ":" + c.IsFolded + ":" + c.IsNew));
            if (signature == v2CategorySignature)
                return;
            v2CategorySignature = signature;

            ScrollViewer scroller = FindDescendant<ScrollViewer>(v2CategoryList);
            double offset = scroller?.VerticalOffset ?? 0;

            v2Updating = true;
            try
            {
                v2CategoryList.ItemsSource = list;
                // a category inside a folded one is shown as the folded one
                V2Category selected = null;
                for (string path = v2Category; path != null && selected == null; path = ModCategoryGrouping.Nested ? ModCategoryGrouping.ParentOf(path) : null)
                    selected = list.FirstOrDefault(c => c.Path != null && string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase));
                selected = selected ?? list[0];
                v2CategoryList.SelectedItem = selected;
                if (!string.Equals(selected.Path, v2Category, StringComparison.OrdinalIgnoreCase))
                {
                    v2Category = selected.Path;
                    Dispatcher.BeginInvoke(new Action(RefreshFilter), DispatcherPriority.Background);
                }
            }
            finally
            {
                v2Updating = false;
            }

            if (scroller != null)
                Dispatcher.BeginInvoke(new Action(() => scroller.ScrollToVerticalOffset(offset)), DispatcherPriority.Loaded);
        }

        private static bool IsInside(string path, string parent) => ModCategoryGrouping.IsSameOrInside(path, parent) && !string.Equals(path, parent, StringComparison.OrdinalIgnoreCase);

        private bool V2Folded(string path) => foldedModGroups != null && foldedModGroups.Contains(path);

        private void SetV2Folded(string path, bool folded)
        {
            if (foldedModGroups == null || path == null || IsNotInstalledGroup(path))
                return;

            if (folded ? foldedModGroups.Add(path) : foldedModGroups.Remove(path))
            {
                Config.Add(FoldedGroupsKey, string.Join("|", foldedModGroups), ConfigScope.Game);
                RefreshV2Categories();
            }
        }

        // opens every category the path is in, so it shows in the list
        private void UnfoldV2Parents(string path)
        {
            if (foldedModGroups == null || !ModCategoryGrouping.Nested)
                return;

            bool changed = false;
            for (string parent = ModCategoryGrouping.ParentOf(path); parent != null; parent = ModCategoryGrouping.ParentOf(parent))
                changed |= foldedModGroups.Remove(parent);

            if (changed)
            {
                Config.Add(FoldedGroupsKey, string.Join("|", foldedModGroups), ConfigScope.Game);
                RefreshV2Categories();
            }
        }

        private void SetAllV2CategoriesFolded(bool folded)
        {
            if (foldedModGroups == null)
                return;

            foreach (string path in modCategories.AllNames())
            {
                if (folded)
                    foldedModGroups.Add(path);
                else
                    foldedModGroups.Remove(path);
            }
            Config.Add(FoldedGroupsKey, string.Join("|", foldedModGroups), ConfigScope.Game);
            RefreshV2Categories();
        }

        private void v2ExpandAll_Click(object sender, RoutedEventArgs e) => SetAllV2CategoriesFolded(false);

        private void v2CollapseAll_Click(object sender, RoutedEventArgs e) => SetAllV2CategoriesFolded(true);

        private void v2CategoryChevron_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // keeps the click from selecting the row
            e.Handled = true;
            if (e.ClickCount == 1 && (sender as FrameworkElement)?.DataContext is V2Category category && category.HasChildren)
                SetV2Folded(category.Path, !category.IsFolded);
        }

        private void v2CategoryList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            DependencyObject source = e.OriginalSource as DependencyObject;
            if (e.ChangedButton != MouseButton.Left || IsChevron(source))
                return;

            if ((ItemsControl.ContainerFromElement(v2CategoryList, source) as ListBoxItem)?.DataContext is V2Category category && category.HasChildren)
                SetV2Folded(category.Path, !category.IsFolded);
        }

        private static bool IsChevron(DependencyObject element)
        {
            for (; element != null && !(element is ListBoxItem); element = element is Visual || element is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element))
            {
                if (element is FrameworkElement frameworkElement && Equals(frameworkElement.Tag, "chevron"))
                    return true;
            }
            return false;
        }

        // Left folds (or goes to the parent), Right opens, like a folder tree
        private void v2CategoryList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!(v2CategoryList.SelectedItem is V2Category category) || category.Path == null)
                return;

            if (e.Key == Key.Right && category.HasChildren && category.IsFolded)
            {
                SetV2Folded(category.Path, false);
                e.Handled = true;
            }
            else if (e.Key == Key.Left && category.HasChildren && !category.IsFolded)
            {
                SetV2Folded(category.Path, true);
                e.Handled = true;
            }
            else if (e.Key == Key.Left && ModCategoryGrouping.Nested && ModCategoryGrouping.ParentOf(category.Path) is string parent)
            {
                SelectV2Category(parent);
                (v2CategoryList.ItemContainerGenerator.ContainerFromItem(v2CategoryList.SelectedItem) as ListBoxItem)?.Focus();
                e.Handled = true;
            }
        }

        private static T FindDescendant<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                if (child is T found)
                    return found;
                if (FindDescendant<T>(child) is T deeper)
                    return deeper;
            }
            return null;
        }

        private void v2CategoryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (v2Updating || !(v2CategoryList.SelectedItem is V2Category category))
                return;

            v2Category = category.Path;
            RefreshFilter();
        }

        private void v2CategoryList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            ContextMenu menu = v2CategoryList.ContextMenu;
            menu.Items.Clear();

            DependencyObject container = ItemsControl.ContainerFromElement(v2CategoryList, e.OriginalSource as DependencyObject);
            string path = ((container as ListBoxItem)?.DataContext as V2Category)?.Path;

            // [Fork] Input Mod Folders
            if (IsNotInstalledGroup(path))
            {
                menu.Items.Add(CategoryMenuItem("Open in Drawer", OpenNotInstalledDrawer));
                menu.Items.Add(CategoryMenuItem("Read Input Folders Again", ReadInputFoldersAgain));
                return;
            }
            if (IsRootDescriptionGroup(path))
            {
                AddRootGroupItems(menu.Items);
                return;
            }

            if (ManualCategories)
            {
                if (path != null)
                    AddCategoryItems(menu.Items, path);
                menu.Items.Add(CategoryMenuItem("New Category...", () => NewCategory(false)));
                menu.Items.Add(new Separator());
            }
            menu.Items.Add(CategoryMenuItem("Expand All Categories", () => SetAllV2CategoriesFolded(false)));
            menu.Items.Add(CategoryMenuItem("Collapse All Categories", () => SetAllV2CategoriesFolded(true)));
            menu.Items.Add(new Separator());
            menu.Items.Add(ManualCategoriesMenuItem());
        }

        private void v2NewCategoryButton_Click(object sender, RoutedEventArgs e) => NewCategory(false);

        #endregion

        #region -- Active Pack --

        private void UpdateV2Counts()
        {
            if (unreal)
                UpdateUnrealCounts();
            if (workbench)
                UpdateWorkbenchCounts();
            if (!v2)
                return;

            v2LibraryCount.Text = availableMods.Count == 1 ? "1 mod" : availableMods.Count + " mods";

            List<FrostyAppliedMod> mods = selectedPack?.AppliedMods.Where(mod => !mod.IsSeparator).ToList() ?? new List<FrostyAppliedMod>();
            int enabled = mods.Count(mod => mod.IsEnabled);
            v2PackCount.Text = mods.Count == 0 ? "no mods yet" : enabled + " of " + mods.Count + " enabled";

            v2PackTitle.Text = V2PackTitle;
            v2PackTitle.ToolTip = v2PackTitle.Text;
            showAppliedText.Text = v2PackTitle.Text;
            if (floating && appliedWindow != null)
                appliedWindow.Title = v2PackTitle.Text;
        }

        // the pack's own name, so "Default" reads "Default Pack"
        private string V2PackTitle
        {
            get
            {
                string name = selectedPack?.Name;
                if (string.IsNullOrWhiteSpace(name))
                    return "Active Pack";
                return name.TrimEnd().EndsWith("pack", StringComparison.OrdinalIgnoreCase) ? name : name + " Pack";
            }
        }

        private void UpdateV2OrderHint()
        {
            if (v2OrderHint == null)
                return;

            v2OrderHint.Text = orderComboBox.SelectedIndex == 1
                ? "Top wins: when two mods change the same thing, the higher one in the list wins."
                : "Bottom wins: when two mods change the same thing, the lower one in the list wins.";
            if (unreal)
                ui.OrderStatus.Text = v2OrderHint.Text;
        }

        private FrostyPack enabledAllPack;
        private List<FrostyAppliedMod> enabledAllMods = new List<FrostyAppliedMod>();

        private List<FrostyAppliedMod> TurnedOffMods() => selectedPack?.AppliedMods.Where(mod => !mod.IsSeparator && mod.IsFound && !mod.IsEnabled).ToList() ?? new List<FrostyAppliedMod>();

        private void v2EnableAllButton_Click(object sender, RoutedEventArgs e)
        {
            List<FrostyAppliedMod> mods = TurnedOffMods();
            if (mods.Count == 0)
                return;

            enabledAllPack = selectedPack;
            enabledAllMods = mods;
            enableAllText.Text = mods.Count == 1 ? "Enable All turned on 1 mod." : "Enable All turned on " + mods.Count + " mods.";
            SetModsEnabled(mods, true);
        }

        private void enableAllUndo_Click(object sender, RoutedEventArgs e) => SetModsEnabled(enabledAllMods, false);

        private void enableAllClose_Click(object sender, RoutedEventArgs e)
        {
            enabledAllMods.Clear();
            UpdateEnableAllBar();
        }

        private void SetModsEnabled(List<FrostyAppliedMod> mods, bool enabled)
        {
            foreach (FrostyAppliedMod mod in mods)
                mod.IsEnabled = enabled;
            selectedPack.Refresh();
            appliedModsList.Items.Refresh();
        }

        // Undo leaves alone what was turned off or taken out of the pack by hand since then
        private void UpdateEnableAllBar()
        {
            enabledAllMods.RemoveAll(mod => !mod.IsEnabled || !enabledAllPack.AppliedMods.Contains(mod));
            enableAllBar.Visibility = enabledAllMods.Count > 0 && enabledAllPack == selectedPack ? Visibility.Visible : Visibility.Collapsed;
        }

        #endregion

        #region -- Plugins page --

        private void FillV2Plugins()
        {
            if (v2PluginsFilled)
                return;
            v2PluginsFilled = true;

            HashSet<Plugin> loaded = new HashSet<Plugin>(Frosty.Core.App.PluginManager.LoadedPlugins);
            List<V2PluginRow> rows = Frosty.Core.App.PluginManager.Plugins
                .Select(plugin => new V2PluginRow(plugin, loaded.Contains(plugin)))
                .OrderBy(row => row.IsLoaded ? 0 : 1)
                .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            ListCollectionView view = new ListCollectionView(rows);
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(V2PluginRow.Group)));
            v2PluginsList.ItemsSource = view;
            if (rows.Count > 0)
                v2PluginsList.SelectedIndex = 0;
        }

        private void v2OpenPluginsFolder_Click(object sender, RoutedEventArgs e)
        {
            string folder = Path.Combine(Path.GetDirectoryName(System.Reflection.Assembly.GetEntryAssembly().Location), "Plugins");
            if (Directory.Exists(folder))
                Process.Start("explorer.exe", $"\"{folder}\"");
        }

        #endregion
    }

    public class V2Category
    {
        public string Path { get; }
        public string Name { get; }
        public int Count { get; }
        public Thickness Indent { get; }
        public Visibility IconVisibility { get; }
        public bool HasChildren { get; }
        public bool IsFolded { get; }
        // the arrow keeps its space on every row of a tree, so the names line up
        public Visibility ChevronVisibility { get; }
        public double ChevronAngle => IsFolded ? -90 : 0;
        public string ChevronToolTip => IsFolded ? "Show subcategories" : "Hide subcategories";
        public bool IsNew { get; set; }
        public string CountText => IsNew ? Count + "*" : Count.ToString();
        public FontWeight NameWeight => IsNew ? FontWeights.Bold : FontWeights.Normal;

        public V2Category(string path, string name, int count, int depth, bool tree = false, bool hasChildren = false, bool folded = false)
        {
            Path = path;
            Name = name;
            Count = count;
            Indent = new Thickness(4 + 14 * depth, 0, 0, 0);
            IconVisibility = depth == 0 ? Visibility.Visible : Visibility.Collapsed;
            HasChildren = hasChildren;
            IsFolded = folded;
            ChevronVisibility = hasChildren ? Visibility.Visible : tree ? Visibility.Hidden : Visibility.Collapsed;
        }
    }

    public class V2PluginRow
    {
        public string Name { get; }
        public string FileName { get; }
        public string Author { get; }
        public string Version { get; }
        public bool IsLoaded { get; }
        public string Group => IsLoaded ? "Loaded for this game" : "Not used by this game";
        public string Status { get; }

        internal V2PluginRow(Plugin plugin, bool loaded)
        {
            Name = plugin.Name;
            FileName = plugin.FileName;
            Author = string.IsNullOrEmpty(plugin.Author) ? "Unknown" : plugin.Author;
            Version = plugin.Version;
            IsLoaded = loaded;
            Status = loaded
                ? "Loaded for " + ProfilesLibrary.DisplayName + "." + (plugin.Adapted ? " Frosty adjusted it to work with this version." : "")
                : "Not used by " + ProfilesLibrary.DisplayName + ". It is for other games or tools.";
        }
    }

    // [Fork] UIv2 order of the Mod Collection: by name or author, inside the category groups when they are shown
    internal class V2ModSort : IComparer
    {
        public int Mode { get; set; }
        public IComparer Grouping { get; set; }

        public int Compare(object x, object y)
        {
            int notInstalled = ModCategoryGrouping.CompareNotInstalled(x, y, out bool handled);
            if (handled)
                return notInstalled;

            IFrostyMod a = x as IFrostyMod;
            IFrostyMod b = y as IFrostyMod;

            if (Grouping is ModCategoryGrouping groups)
            {
                int category = groups.CompareCategories(a, b);
                if (category != 0)
                    return category;
            }

            int result;
            if (Mode == 2)
            {
                result = string.Compare(a?.ModDetails?.Author, b?.ModDetails?.Author, StringComparison.CurrentCultureIgnoreCase);
                if (result != 0)
                    return result;
            }

            result = string.Compare(a?.ModDetails?.Title, b?.ModDetails?.Title, StringComparison.CurrentCultureIgnoreCase);
            return Mode == 1 ? -result : result;
        }
    }

    // [Fork] UIv2 Mod Collection second line: category, author and version
    public class ModSubtitleConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is IFrostyMod mod) || mod.ModDetails == null)
                return "";

            List<string> parts = new List<string>();
            string category = ModCategoryGrouping.Current?.CategoryOf(mod) ?? mod.ModDetails.Category;
            if (!string.IsNullOrEmpty(category))
                parts.Add(ModCategoryGrouping.Nested ? category.Replace("/", " / ") : category);
            if (mod is FrostyModCollection collection)
                parts.Add(collection.Mods.Count == 1 ? "collection of 1 mod" : "collection of " + collection.Mods.Count + " mods");
            if (!string.IsNullOrWhiteSpace(mod.ModDetails.Author))
                parts.Add("by " + mod.ModDetails.Author);
            if (!string.IsNullOrWhiteSpace(mod.ModDetails.Version))
                parts.Add(mod.ModDetails.Version);
            return string.Join("  ·  ", parts);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    // [Fork] UIv2: mods dropped on a category in the list on the left move to it (Manual Mod Categories)
    public class V2CategoryDropHandler : DefaultDropHandler
    {
        private static bool TryGetTarget(IDropInfo dropInfo, out MainWindow window, out string category, out List<IFrostyMod> mods)
        {
            window = Application.Current.MainWindow as MainWindow;
            category = (dropInfo.TargetItem as V2Category)?.Path;
            mods = dropInfo.Data is IFrostyMod single ? new List<IFrostyMod> { single } : (dropInfo.Data as IEnumerable)?.OfType<IFrostyMod>().ToList();
            return window != null && window.ManualCategories && category != null && category != ModCategoryGrouping.RootDescriptionCategory && mods != null && mods.Count > 0;
        }

        public override void DragOver(IDropInfo dropInfo)
        {
            if (TryGetTarget(dropInfo, out _, out _, out _))
            {
                dropInfo.Effects = DragDropEffects.Move;
                dropInfo.DropTargetAdorner = DropTargetAdorners.Highlight;
            }
        }

        public override void Drop(IDropInfo dropInfo)
        {
            if (TryGetTarget(dropInfo, out MainWindow window, out string category, out List<IFrostyMod> mods))
                window.AssignModsToCategory(mods, category);
        }
    }
}
