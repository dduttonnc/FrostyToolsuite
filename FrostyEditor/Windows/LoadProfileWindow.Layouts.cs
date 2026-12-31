using Frosty.Controls;
using Frosty.Core;
using FrostySdk;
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
using System.Windows.Threading;

namespace FrostyEditor.Windows
{
    // [Fork] the looks of the window: Split View and Shelves share one game list, Original opens the window from before
    public partial class LoadProfileWindow
    {
        internal const int OriginalLayout = 0;
        private const int SplitView = 1;
        private const int Shelves = 2;
        private const string LayoutKey = "ProfileLayout";
        private const string ViewKey = "ProfileView";
        private static readonly string[] layoutNames = { "Original", "SplitView", "Shelves" };

        private int layout;
        private bool isSimple;
        private bool isSyncingToggles;
        private string searchText = "";

        internal static int ReadLayout()
        {
            int index = Array.IndexOf(layoutNames, Config.Get(LayoutKey, "SplitView"));
            return index < 0 ? SplitView : index;
        }

        // also called by the window from before
        internal static void SwitchLayout(Window from, int layout)
        {
            Config.Add(LayoutKey, layoutNames[layout]);
            Config.Save();
            IsLayoutSwitch = true;

            Window window = layout == OriginalLayout ? (Window)new PrelaunchWindow2() : new LoadProfileWindow();
            Application.Current.MainWindow = window;
            window.Show();
            from.Close();
        }

        internal static void LayoutSwitched() => IsLayoutSwitch = false;

        private void LayoutComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            int picked = LayoutComboBox.SelectedIndex;
            if (picked == layout || picked < 0)
                return;

            SaveSize();
            if (picked == OriginalLayout)
            {
                // the drop-down is still closing
                Dispatcher.BeginInvoke(new Action(() => SwitchLayout(this, OriginalLayout)));
                return;
            }

            FrostyConfiguration game = PickedGame;
            layout = picked;
            ClearSearch();
            ShowLayout();
            ApplyView(isSimple);
            ApplyCategories();
            GameList.SelectedItem = game;
            UpdateGameInfo();

            Config.Add(LayoutKey, layoutNames[layout]);
            Config.Save();
        }

        private void ShowLayout()
        {
            Panel host = layout == Shelves ? ShelvesListHost : SplitListHost;
            if (GameList.Parent is Panel current && current != host)
            {
                current.Children.Remove(GameList);
                host.Children.Add(GameList);
            }

            SplitRoot.Visibility = layout == SplitView ? Visibility.Visible : Visibility.Collapsed;
            ShelvesRoot.Visibility = layout == Shelves ? Visibility.Visible : Visibility.Collapsed;
            GameList.Padding = new Thickness(layout == Shelves ? 10 : 6);
            if (layout == SplitView)
                GameList.Background = Brushes.Transparent;
            else
                GameList.SetResourceReference(BackgroundProperty, "WindowBackground");
        }

        private void ApplyView(bool simple)
        {
            isSimple = simple;
            GameList.ItemsPanel = simple ? (ItemsPanelTemplate)FindResource("IconPanel") : layout == Shelves ? (ItemsPanelTemplate)FindResource("CardColumnsPanel") : rowPanel;
            GameList.ItemTemplate = (DataTemplate)FindResource(layout == Shelves ? (simple ? "ShelfTemplate" : "CardTemplate") : simple ? "LpIconTemplate" : "SplitRowTemplate");
            GameList.ItemContainerStyle = (Style)FindResource(layout == Shelves ? (simple ? "ShelfItemStyle" : "CardItemStyle") : simple ? "IconItemStyle" : "SplitRowItemStyle");

            GroupStyle groups = new GroupStyle { ContainerStyle = (Style)FindResource(layout == Shelves ? "BoxCategoryStyle" : "CategoryContainerStyle") };
            if (layout == Shelves && simple)
                groups.Panel = (ItemsPanelTemplate)FindResource("GroupWrapPanel");
            GameList.GroupStyle.Clear();
            GameList.GroupStyle.Add(groups);

            isSyncingToggles = true;
            SplitIconsToggle.IsChecked = ShelvesIconsToggle.IsChecked = simple;
            SplitDetailedToggle.IsChecked = ShelvesDetailedToggle.IsChecked = !simple;
            isSyncingToggles = false;

            // each view has its own size, in each layout
            RestoreSize();
        }

        private void ViewToggle_Checked(object sender, RoutedEventArgs e)
        {
            bool simple = ((FrameworkElement)sender).Tag as string == "Simple";
            if (isSyncingToggles || simple == isSimple)
                return;

            SaveSize();
            ApplyView(simple);
            Config.Add(ViewKey, simple ? "Simple" : "Detailed");
            Config.Save();
        }

        #region -- Size --

        private Size openedSize;

        private string SizeKey => "ProfileWindow" + layoutNames[layout] + (isSimple ? "Simple" : "");

        private void RestoreSize()
        {
            Rect workArea = SystemParameters.WorkArea;
            int width = Config.Get(SizeKey + "Width", 0);
            int height = Config.Get(SizeKey + "Height", 0);
            Width = Math.Max(MinWidth, Math.Min(width > 0 ? width : 860, workArea.Width));
            Height = Math.Max(MinHeight, Math.Min(height > 0 ? height : layout == Shelves && isSimple ? 470 : 560, workArea.Height));
            openedSize = new Size(Math.Round(Width), Math.Round(Height));
        }

        private void SaveSize()
        {
            if (WindowState != WindowState.Normal)
                return;
            int width = (int)Math.Round(ActualWidth), height = (int)Math.Round(ActualHeight);
            if (width == openedSize.Width && height == openedSize.Height)
                return;
            Config.Add(SizeKey + "Width", width);
            Config.Add(SizeKey + "Height", height);
            Config.Save();
        }

        private void Window_Closing(object sender, CancelEventArgs e) => SaveSize();

        private bool isMinSizePending;

        // the window can't shrink past its bars
        private void ScheduleMinSize()
        {
            if (isMinSizePending || !IsLoaded)
                return;
            isMinSizePending = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                isMinSizePending = false;
                UpdateMinSize();
            }));
        }

        private static double RowWidth(Panel row) => row.Margin.Left + row.Margin.Right + row.Children.Cast<UIElement>().Sum(child => child.DesiredSize.Width);

        private void UpdateMinSize()
        {
            if (Root.ActualWidth <= 0 || WindowState != WindowState.Normal)
                return;

            double width = layout == Shelves
                ? 20 + RowWidth(ShelvesTopLeft) + RowWidth(ShelvesTopRight)
                : 328 + Math.Max(RowWidth(SplitFooterLeft) + RowWidth(SplitFooterRight), 380);
            double height = layout == Shelves ? 46 + ShelvesBar.DesiredSize.Height + 120 : 360;
            Rect workArea = SystemParameters.WorkArea;
            MinWidth = Math.Min(workArea.Width, Math.Ceiling(width + ActualWidth - Root.ActualWidth));
            MinHeight = Math.Min(workArea.Height, Math.Ceiling(height + ActualHeight - Root.ActualHeight));
        }

        #endregion

        // the clicked game, beside or under the list
        private void UpdateGameInfo()
        {
            FrostyConfiguration game = PickedGame;
            LoadButton.IsEnabled = game != null;
            SplitEmptyText.Text = games.Count == 0 ? "No games yet. Add one with Add Game, or scan for them with the button beside it." : "Pick a game on the left.";
            SplitEmptyText.Visibility = game == null ? Visibility.Visible : Visibility.Collapsed;
            SplitDetails.Visibility = game != null ? Visibility.Visible : Visibility.Collapsed;

            SplitGameIcon.Source = ShelvesGameIcon.Source = game?.Thumbnail;
            SplitGameName.Text = game?.GameName;
            SplitGamePath.Text = game?.GamePath;
            ShelvesGameName.Text = game?.GameName ?? "Select Game";
            ShelvesGamePath.Text = game?.Location;

            if (game != null)
            {
                SplitPlatformText.Text = game.Platform;
                SplitPlatformBadge.Visibility = game.Platform != null ? Visibility.Visible : Visibility.Collapsed;

                bool isTested = IsTested(game.ProfileName);
                SplitStatusText.Text = isTested ? "Tested" : "Untested";
                SplitStatusText.SetResourceReference(TextBlock.ForegroundProperty, isTested ? "SuccessBrush" : "WarningBrush");
                SplitStatusBack.SetResourceReference(Border.BackgroundProperty, isTested ? "SuccessBrush" : "WarningBrush");
                SplitStatusBadge.ToolTip = isTested ? "Tested with this version of Frosty." : "Nobody has tested this game with this version of Frosty yet.";

                SplitCategoryText.Text = CategoryOf(game);
                SplitCategoryBadge.Visibility = HasCategories ? Visibility.Visible : Visibility.Collapsed;
            }

            ShowProjects(game);
            ScheduleMinSize();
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
            string text = searchText;
            CollectionViewSource.GetDefaultView(games).Filter = text.Length == 0 ? null : (Predicate<object>)(item => (((FrostyConfiguration)item).GameName ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void ClearSearch()
        {
            foreach (FrostyWatermarkTextBox box in new[] { SplitSearchBox, ShelvesSearchBox }.Where(box => box.Text.Length > 0))
            {
                box.Text = "";
                // the watermark only comes back on focus changes otherwise
                if (box.Template?.FindName("PART_Watermark", box) is TextBlock watermark)
                    watermark.Visibility = Visibility.Visible;
            }
            searchText = "";
            ApplySearch();
        }

        // Scan and CPU Threads; on Shelves also the clicked game's Modify, Remove and Open Folder
        private void MoreButton_Click(object sender, RoutedEventArgs e)
        {
            Button button = (Button)sender;
            ContextMenu menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };

            if (button.Tag as string == "Game")
            {
                bool isPicked = PickedGame != null;
                menu.Items.Add(MoreItem("Modify...", "LpPencil", isPicked, () => ModifyButton_Click(button, e)));
                menu.Items.Add(MoreItem("Remove", "LucideTrash", isPicked, () => RemoveButton_Click(button, e)));
                menu.Items.Add(MoreItem("Open Folder", "LucideFolder", isPicked, () => OpenFolderButton_Click(button, e)));
                menu.Items.Add(new Separator());
                menu.Items.Add(MoreItem("Open Project...", "LpFile", true, () => OpenProjectButton_Click(button, e)));
            }
            menu.Items.Add(MoreItem("Scan for Games", "LpScan", !isScanning, ScanForGames));

            MenuItem threads = MoreItem("CPU Threads", "LpCpu", true, null);
            threads.ToolTip = "CPU threads Frosty uses to build its cache.\nThe same setting as in Options > Performance.";
            for (int i = 1; i <= Environment.ProcessorCount; i++)
            {
                int count = i;
                MenuItem choice = new MenuItem { Header = i == WorkerPool.DefaultThreads ? i + " (default)" : i.ToString(), IsChecked = i == WorkerPool.MaxThreads };
                choice.Click += (s, a) =>
                {
                    Config.Add("WorkerThreads", count.ToString());
                    Config.Save();
                    Frosty.Core.Windows.EditorOptionsData.ApplyPerformanceSettings();
                };
                threads.Items.Add(choice);
            }
            menu.Items.Add(new Separator());
            menu.Items.Add(threads);
            menu.IsOpen = true;
        }

        private MenuItem MoreItem(string header, string icon, bool isEnabled, Action click)
        {
            MenuItem item = new MenuItem
            {
                Header = header,
                IsEnabled = isEnabled,
                Icon = new Viewbox { Width = 14, Height = 14, Child = new Path { Style = (Style)FindResource("LpGlyph"), Data = (Geometry)FindResource(icon) } }
            };
            if (click != null)
                item.Click += (s, e) => click();
            return item;
        }
    }

    // [Fork] Shelves cards: as many columns as fit, never fewer than two
    public class CardColumnsPanel : Panel
    {
        private const double MinColumnWidth = 380;

        private static int Columns(double width) => double.IsInfinity(width) ? 2 : Math.Max(2, (int)(width / MinColumnWidth));

        protected override Size MeasureOverride(Size available)
        {
            int columns = Columns(available.Width);
            double columnWidth = double.IsInfinity(available.Width) ? MinColumnWidth : available.Width / columns;
            double height = 0;
            for (int start = 0; start < InternalChildren.Count; start += columns)
            {
                double rowHeight = 0;
                for (int i = start; i < Math.Min(start + columns, InternalChildren.Count); i++)
                {
                    InternalChildren[i].Measure(new Size(columnWidth, double.PositiveInfinity));
                    rowHeight = Math.Max(rowHeight, InternalChildren[i].DesiredSize.Height);
                }
                height += rowHeight;
            }
            return new Size(columnWidth * columns, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            int columns = Columns(finalSize.Width);
            double columnWidth = finalSize.Width / columns;
            double y = 0;
            for (int start = 0; start < InternalChildren.Count; start += columns)
            {
                int end = Math.Min(start + columns, InternalChildren.Count);
                double rowHeight = 0;
                for (int i = start; i < end; i++)
                    rowHeight = Math.Max(rowHeight, InternalChildren[i].DesiredSize.Height);
                for (int i = start; i < end; i++)
                    InternalChildren[i].Arrange(new Rect((i - start) * columnWidth, y, columnWidth, rowHeight));
                y += rowHeight;
            }
            return finalSize;
        }
    }

    // [Fork] the amber marks on untested games
    public class UntestedVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is FrostyConfiguration game && !LoadProfileWindow.IsTested(game.ProfileName) ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
