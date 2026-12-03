using Frosty.Controls;
using Frosty.Core;
using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace FrostyModManager.Windows
{
    // [DAI fix] temporary Layout drop-down: the original Load Profile window and three new layouts to test, all on the same game list
    public partial class PrelaunchWindow2
    {
        private const string LayoutKey = "ProfileLayout";
        private static readonly string[] layoutNames = { "Original", "v2", "v3", "v4" };
        private static readonly int[] layoutMinWidths = { 740, 780, 840, 840 };
        private static readonly int[] layoutWidths = { 740, 800, 860, 860 };
        private static readonly int[] layoutSimpleHeights = { 250, 430, 560, 470 };
        private static readonly int[] layoutDetailedHeights = { 400, 560, 560, 580 };

        private int layout;
        private bool syncingViewToggles;
        private string searchText = "";

        private static int ReadLayout() => Math.Max(0, Array.IndexOf(layoutNames, Config.Get(LayoutKey, "Original")));

        private void ShowLayout()
        {
            Panel host = layout == 1 ? V2ListHost : layout == 2 ? V3ListHost : layout == 3 ? V4ListHost : (Panel)OriginalListHost;
            if (ConfigurationListView.Parent is Panel current && current != host)
            {
                current.Children.Remove(ConfigurationListView);
                host.Children.Add(ConfigurationListView);
            }

            OriginalRoot.Visibility = layout == 0 ? Visibility.Visible : Visibility.Collapsed;
            V2Root.Visibility = layout == 1 ? Visibility.Visible : Visibility.Collapsed;
            V3Root.Visibility = layout == 2 ? Visibility.Visible : Visibility.Collapsed;
            V4Root.Visibility = layout == 3 ? Visibility.Visible : Visibility.Collapsed;
            ConfigurationListView.Padding = new Thickness(layout == 3 ? 10 : 6);
            if (layout == 2)
                ConfigurationListView.Background = Brushes.Transparent;
            else
                ConfigurationListView.SetResourceReference(Control.BackgroundProperty, "WindowBackground");
            MinWidth = layoutMinWidths[layout] * SizeScale;
        }

        private void LayoutComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            int picked = Math.Max(0, LayoutComboBox.SelectedIndex);
            if (picked == layout)
                return;

            SaveSize();
            object selected = ConfigurationListView.SelectedItem;
            layout = picked;
            ClearSearch();
            ShowLayout();
            ApplyView(simpleView);
            ConfigurationListView.SelectedItem = selected;
            UpdateGameInfo();

            Config.Add(LayoutKey, layoutNames[layout]);
            Config.Save();
        }

        private void ApplyLayoutTemplates()
        {
            bool simple = simpleView;
            string template, container, group = "CategoryContainerStyle";
            ItemsPanelTemplate panel = simple ? (ItemsPanelTemplate)FindResource("IconPanel") : rowPanel;
            ItemsPanelTemplate groupPanel = null;

            switch (layout)
            {
                case 1:
                    template = simple ? "LpIconTemplate" : "V2RowTemplate";
                    container = simple ? "IconItemStyle" : "V2RowItemStyle";
                    if (simple)
                        group = "V2SideCategoryStyle";
                    break;
                case 2:
                    template = simple ? "LpIconTemplate" : "V3RowTemplate";
                    container = simple ? "IconItemStyle" : "V3RowItemStyle";
                    break;
                case 3:
                    template = simple ? "V4ShelfTemplate" : "V4CardTemplate";
                    container = simple ? "V4ShelfItemStyle" : "V4CardItemStyle";
                    group = "V4BoxCategoryStyle";
                    if (simple)
                        groupPanel = (ItemsPanelTemplate)FindResource("GroupWrapPanel");
                    else
                        panel = (ItemsPanelTemplate)FindResource("TwoColumnPanel");
                    break;
                default:
                    template = simple ? "IconTemplate" : "RowTemplate";
                    container = simple ? "IconItemStyle" : "RowItemStyle";
                    break;
            }

            ConfigurationListView.ItemsPanel = panel;
            ConfigurationListView.ItemTemplate = (DataTemplate)FindResource(template);
            ConfigurationListView.ItemContainerStyle = (Style)FindResource(container);

            Style groupStyle = (Style)FindResource(group);
            GroupStyle currentGroup = ConfigurationListView.GroupStyle.FirstOrDefault();
            if (currentGroup == null || currentGroup.ContainerStyle != groupStyle || (groupPanel != null && currentGroup.Panel != groupPanel) || (groupPanel == null && currentGroup.Panel != GroupStyle.DefaultGroupPanel))
            {
                GroupStyle newGroup = new GroupStyle { ContainerStyle = groupStyle };
                if (groupPanel != null)
                    newGroup.Panel = groupPanel;
                ConfigurationListView.GroupStyle.Clear();
                ConfigurationListView.GroupStyle.Add(newGroup);
            }
        }

        private void ViewToggle_Checked(object sender, RoutedEventArgs e)
        {
            if (syncingViewToggles)
                return;
            ViewComboBox.SelectedIndex = ((sender as FrameworkElement)?.Tag as string) == "Simple" ? 1 : 0;
        }

        private void UpdateViewToggles()
        {
            syncingViewToggles = true;
            try
            {
                foreach (RadioButton toggle in new[] { V2SimpleToggle, V3SimpleToggle, V4SimpleToggle })
                    toggle.IsChecked = simpleView;
                foreach (RadioButton toggle in new[] { V2DetailedToggle, V3DetailedToggle, V4DetailedToggle })
                    toggle.IsChecked = !simpleView;
            }
            finally
            {
                syncingViewToggles = false;
            }
        }

        // the game shown above or beside the list in v2 to v4, with its options where the layout has them
        private void UpdateLayoutGameInfo(FrostyConfiguration selected)
        {
            FrostyConfiguration v2 = layout == 1 ? selected : null;
            V2GameIcon.Source = v2?.Thumbnail;
            V2GameName.Text = v2?.ListName ?? "Select Game";
            V2GamePath.Text = v2?.Location;
            V2GamePath.Visibility = v2 != null ? Visibility.Visible : Visibility.Collapsed;
            FrostyConfiguration v2Options = simpleView ? v2 : null;
            FillPatchComboBox(V2PatchComboBox, v2Options);
            FillShadowPanel(V2ShadowPanel, v2Options);
            FillEarlyLoaderPanel(V2EarlyLoaderPanel, v2Options);

            FrostyConfiguration v3 = layout == 2 ? selected : null;
            V3EmptyText.Visibility = v3 == null ? Visibility.Visible : Visibility.Collapsed;
            V3Details.Visibility = v3 != null ? Visibility.Visible : Visibility.Collapsed;
            if (v3 != null)
            {
                V3GameIcon.Source = v3.Thumbnail;
                V3GameName.Text = v3.GameName;
                V3GamePath.Text = v3.GamePath;
                V3PlatformText.Text = v3.Platform;
                V3PlatformBadge.Visibility = v3.Platform != null ? Visibility.Visible : Visibility.Collapsed;

                string status = v3.NotSupported ? "SecondaryFontBrush" : IsTested(v3.ProfileName) ? "SuccessBrush" : "WarningBrush";
                V3StatusText.Text = v3.NotSupported ? "Not Supported" : IsTested(v3.ProfileName) ? "Tested" : "Untested";
                V3StatusText.SetResourceReference(TextBlock.ForegroundProperty, status);
                V3StatusBack.SetResourceReference(Border.BackgroundProperty, status);
                V3StatusBadge.ToolTip = v3.NotSupported ? "An online-only game, so Frosty won't load mods for it." : IsTested(v3.ProfileName) ? "Tested with this version of Frosty." : "Nobody has tested this game with this version of Frosty yet.";

                bool grouped = ConfigurationListView.Items.GroupDescriptions.Count > 0;
                V3CategoryText.Text = grouped ? CategoryOf(v3) : null;
                V3CategoryBadge.Visibility = grouped ? Visibility.Visible : Visibility.Collapsed;
            }
            FillPatchComboBox(V3PatchComboBox, v3);
            FillShadowPanel(V3ShadowPanel, v3);
            FillEarlyLoaderPanel(V3EarlyLoaderPanel, v3);
            bool anyOption = V3PatchComboBox.Visibility == Visibility.Visible || V3ShadowPanel.Visibility == Visibility.Visible || V3EarlyLoaderPanel.Visibility == Visibility.Visible;
            V3NoOptionsText.Visibility = anyOption ? Visibility.Collapsed : Visibility.Visible;

            FrostyConfiguration v4 = layout == 3 ? selected : null;
            V4GameIcon.Source = v4?.Thumbnail;
            V4GameName.Text = v4?.ListName ?? "Select Game";
            V4GamePath.Text = v4?.Location;
            FillPatchComboBox(V4PatchComboBox, v4);
            FillShadowPanel(V4ShadowPanel, v4);
            FillEarlyLoaderPanel(V4EarlyLoaderPanel, v4);
        }

        // the patch dropdown for the clicked game, where the layout shows one outside the rows
        private ComboBox SelectedGamePatchComboBox()
        {
            switch (layout)
            {
                case 1: return simpleView ? V2PatchComboBox : null;
                case 2: return V3PatchComboBox;
                case 3: return V4PatchComboBox;
                default: return simpleView ? SimplePatchComboBox : null;
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            string text = ((TextBox)sender).Text.Trim();
            if (text == searchText)
                return;
            searchText = text;
            ApplySearch();
        }

        private void ApplySearch()
        {
            if (ConfigurationListView.ItemsSource == null)
                return;

            ICollectionView view = CollectionViewSource.GetDefaultView(ConfigurationListView.ItemsSource);
            string text = searchText;
            view.Filter = text.Length == 0 ? null : (Predicate<object>)(item => item is FrostyConfiguration configuration && (configuration.GameName ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void ClearSearch()
        {
            foreach (FrostyWatermarkTextBox box in new[] { V2SearchBox, V3SearchBox, V4SearchBox })
            {
                if (box.Text.Length == 0)
                    continue;
                box.Text = "";
                // the watermark only comes back on focus changes otherwise
                if (box.Template?.FindName("PART_Watermark", box) is TextBlock watermark)
                    watermark.Visibility = Visibility.Visible;
            }
            searchText = "";
            ApplySearch();
        }

        // Scan, Restore Backup and CPU Threads; on v4 also the clicked game's Modify, Remove and Open Folder
        private void MoreButton_Click(object sender, RoutedEventArgs e)
        {
            Button button = (Button)sender;
            ContextMenu menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };

            if ((button.Tag as string) == "Game")
            {
                menu.Items.Add(MoreMenuItem("Modify...", "LpPencil", ModifyConfigurationButton.IsEnabled, () => ModifyConfigurationButton_OnClick(button, e)));
                menu.Items.Add(MoreMenuItem("Remove", "LucideTrash", RemoveConfigurationButton.IsEnabled, () => RemoveConfigurationButton_OnClick(button, e)));
                menu.Items.Add(MoreMenuItem("Open Folder", "LucideFolder", OpenFolderButton.IsEnabled, () => OpenFolderButton_OnClick(button, e)));
                menu.Items.Add(new Separator());
            }

            menu.Items.Add(MoreMenuItem("Scan for Games", "LpScan", ScanButton.IsEnabled, () => ScanButton_OnClick(button, e)));
            MenuItem restore = MoreMenuItem("Restore Backup...", "LpRestore", RestoreBackupButton.IsEnabled, () => RestoreBackupButton_OnClick(button, e));
            restore.ToolTip = RestoreBackupButton.ToolTip;
            menu.Items.Add(restore);
            menu.Items.Add(new Separator());

            MenuItem threads = MoreMenuItem("CPU Threads", "LpCpu", true, null);
            threads.ToolTip = ThreadsComboBox.ToolTip;
            foreach (ComboBoxItem item in ThreadsComboBox.Items.OfType<ComboBoxItem>())
            {
                ComboBoxItem pick = item;
                MenuItem choice = new MenuItem { Header = item.Content, IsChecked = ThreadsComboBox.SelectedItem == item };
                choice.Click += (s, a) => ThreadsComboBox.SelectedItem = pick;
                threads.Items.Add(choice);
            }
            menu.Items.Add(threads);

            menu.IsOpen = true;
        }

        private MenuItem MoreMenuItem(string header, string icon, bool enabled, Action click)
        {
            MenuItem item = new MenuItem
            {
                Header = header,
                IsEnabled = enabled,
                Icon = new Viewbox { Width = 14, Height = 14, Child = new Path { Style = (Style)FindResource("LpGlyph"), Data = (Geometry)FindResource(icon) } }
            };
            if (click != null)
                item.Click += (s, e) => click();
            return item;
        }
    }

    // [DAI fix] the amber Untested marks in the new layouts
    public class UntestedVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is FrostyConfiguration configuration && !configuration.NotSupported && !PrelaunchWindow2.IsTested(configuration.ProfileName) ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
