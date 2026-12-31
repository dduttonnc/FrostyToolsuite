using Frosty.Core.Mod;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Navigation;

namespace FrostyModManager
{
    // [Fork] the Workbench layout (Options > Theme > Layout): an empty frame that MainWindow.Workbench.cs fills with the usual controls
    public partial class WorkbenchLayout : UserControl
    {
        private const double NameMinWidth = 120;

        internal event RoutedEventHandler EnabledClicked;
        internal event RoutedEventHandler FoldClicked;
        internal event RoutedEventHandler CollectionToggled;
        internal event MouseButtonEventHandler CollectionDoubleClicked;
        internal event RoutedEventHandler CollectionFocusLost;
        internal event MouseWheelEventHandler CollectionWheel;
        internal event RequestNavigateEventHandler LinkClicked;

        private readonly double[] defaultWidths;
        private bool nameFills = true;
        private bool flagsNeeded;
        private double listWidth;

        internal GridView CollectionView { get; }

        // the hidden ones too
        internal List<GridViewColumn> Columns { get; }

        public WorkbenchLayout()
        {
            InitializeComponent();
            CollectionView = (GridView)Resources["CollectionView"];
            Columns = CollectionView.Columns.ToList();
            defaultWidths = Columns.Select(column => column.Width).ToArray();
            DetailsKeeper.Child = null;

            Toolbar.SizeChanged += (s, e) => FitBars();
            CollectionHeader.SizeChanged += (s, e) => FitBars();
            OrderFrame.SizeChanged += (s, e) => FitBars();
            OrderPage.SizeChanged += (s, e) => ((UnrealColumns)Resources["Columns"]).Set(0, OrderPage.ActualWidth < 420 ? 0 : OrderPage.ActualWidth < 700 ? 84 : 130, OrderPage.ActualWidth < 340 ? 0 : 62);
            ListHost.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(List_ScrollChanged));
            ListHost.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(Column_DragCompleted), true);
        }

        private void EnabledCheckBox_Click(object sender, RoutedEventArgs e) => EnabledClicked?.Invoke(sender, e);

        private void FoldButton_Click(object sender, RoutedEventArgs e) => FoldClicked?.Invoke(sender, e);

        private void CollectionMods_Toggled(object sender, RoutedEventArgs e) => CollectionToggled?.Invoke(sender, e);

        private void CollectionMods_MouseDoubleClick(object sender, MouseButtonEventArgs e) => CollectionDoubleClicked?.Invoke(sender, e);

        private void CollectionMods_LostFocus(object sender, RoutedEventArgs e) => CollectionFocusLost?.Invoke(sender, e);

        private void CollectionMods_PreviewMouseWheel(object sender, MouseWheelEventArgs e) => CollectionWheel?.Invoke(sender, e);

        private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e) => LinkClicked?.Invoke(sender, e);

        #region -- Narrow windows --

        internal void FitBars()
        {
            Fit(Toolbar.ActualWidth - 24, new Panel[] { ToolbarLeft, ToolbarRight },
                small => Show(PackLabel, !small),
                small => PackHost.Width = small ? 150 : 190,
                small => Show(ShortcutHost, !small),
                small => Show(GameName, !small),
                small => PackHost.Width = small ? 110 : PackHost.Width);

            ShowButton.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Fit(CollectionHeader.ActualWidth - ShowButton.DesiredSize.Width - 192, new Panel[] { CollectionLeft },
                small => PlaceSearch(small));
            Fit(CollectionHeader.ActualWidth - 6, new Panel[] { CollectionLeft },
                small => Show(CollectionTitle, !small && !TitlesHidden));

            Fit(OrderFrame.ActualWidth - 20, new Panel[] { OrderLeft, OrderRight },
                small => Show(OrderTitle, !TitlesHidden),
                small => Show(ConflictsLabel, !small),
                small => Show(NewCategoryHost, !small),
                small => Show(OrderTitle, !small && !TitlesHidden));
        }

        // a floating pane has the name in its title bar
        internal bool TitlesHidden { get; set; }

        private void PlaceSearch(bool below)
        {
            Grid.SetRow(SearchFrame, below ? 1 : 0);
            Grid.SetRow(ShowButton, below ? 1 : 0);
            Grid.SetColumn(SearchFrame, below ? 0 : 2);
            Grid.SetColumn(ShowButton, below ? 2 : 1);
            Grid.SetColumnSpan(SearchFrame, below ? 2 : 1);
            Grid.SetColumnSpan(CollectionLeft, below ? 3 : 1);
            SearchFrame.Width = below ? double.NaN : 178;
            SearchFrame.Margin = below ? new Thickness(8, 0, 4, 8) : new Thickness(0, 0, 8, 0);
            ShowButton.Margin = below ? new Thickness(0, 0, 6, 8) : new Thickness(0, 0, 4, 0);
        }

        private static void Show(UIElement element, bool show) => element.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

        // the steps are taken one by one until everything fits
        private static void Fit(double width, Panel[] sides, params Action<bool>[] steps)
        {
            if (width <= 0)
                return;

            foreach (Action<bool> step in steps)
                step(false);
            foreach (Action<bool> step in steps)
            {
                foreach (Panel side in sides)
                    side.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (sides.Sum(side => side.DesiredSize.Width) <= width)
                    return;
                step(true);
            }
        }

        #endregion

        #region -- Mod Collection columns --

        private void List_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (e.ViewportWidthChange == 0 || !(e.OriginalSource is ScrollViewer scroller) || !(scroller.TemplatedParent is Controls.ModListView))
                return;
            listWidth = scroller.ViewportWidth;
            FitColumns();
        }

        private void Column_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            if (!((e.OriginalSource as Thumb)?.TemplatedParent is GridViewColumnHeader header) || header.Column == null)
                return;
            // Name takes the rest of the list until it is sized by hand
            if (header.Column == Columns[0])
                nameFills = false;
            FitColumns();
        }

        // Dex and Root Description files are rare, so the column only shows with a mod that has one
        internal void ShowFlags(bool show)
        {
            if (flagsNeeded == show)
                return;
            flagsNeeded = show;
            FitColumns();
        }

        internal void FitColumns()
        {
            if (listWidth <= 0)
                return;

            ShowColumn(1, listWidth >= 480);
            ShowColumn(4, flagsNeeded);
            ShowColumn(5, listWidth >= 400);
            if (!nameFills)
                return;

            double others = CollectionView.Columns.Where(column => column != Columns[0]).Sum(column => WidthOf(column));
            Columns[0].Width = Math.Max(NameMinWidth, Math.Floor(listWidth - 4 - others));
        }

        private static double WidthOf(GridViewColumn column) => double.IsNaN(column.Width) ? column.ActualWidth : column.Width;

        private void ShowColumn(int index, bool show)
        {
            GridViewColumn column = Columns[index];
            if (CollectionView.Columns.Contains(column) == show)
                return;
            if (show)
                CollectionView.Columns.Insert(Columns.Take(index).Max(before => CollectionView.Columns.IndexOf(before)) + 1, column);
            else
                CollectionView.Columns.Remove(column);
        }

        internal void ResetColumns()
        {
            for (int i = 0; i < Columns.Count; i++)
                Columns[i].Width = defaultWidths[i];
            nameFills = true;
            FitColumns();
        }

        internal string SaveColumns()
        {
            return string.Join("|", Columns.Where(column => column != Columns[0] || !nameFills)
                .Select(column => column.Header + "=" + Math.Round(WidthOf(column)).ToString(CultureInfo.InvariantCulture)));
        }

        internal void LoadColumns(string saved)
        {
            foreach (string entry in saved.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = entry.Split('=');
                GridViewColumn column = Columns.FirstOrDefault(known => known.Header as string == parts[0]);
                if (column == null || parts.Length != 2 || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double width) || !(width >= 0 && width <= 4000))
                    continue;
                column.Width = width;
                if (column == Columns[0])
                    nameFills = false;
            }
        }

        #endregion
    }

    // splits "Armor (4*)" into the name and "4, 1 new"
    public class WorkbenchGroupConverter : IMultiValueConverter
    {
        public static readonly WorkbenchGroupConverter Instance = new WorkbenchGroupConverter();

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            string header = values[0] as string ?? "";
            int split = header.EndsWith(")") ? header.LastIndexOf(" (") : -1;
            if (parameter as string == "name")
                return split < 0 ? header : header.Substring(0, split);
            if (split < 0)
                return "";

            string count = header.Substring(split + 2, header.Length - split - 3);
            if (!count.EndsWith("*"))
                return count;
            return count.TrimEnd('*') + ", " + CountNew(values[1] as CollectionViewGroup, values[2] as ItemCollection) + " new";
        }

        private static int CountNew(CollectionViewGroup group, ItemCollection items)
        {
            if (group == null)
                return 0;
            IEnumerable<CollectionViewGroup> groups = new[] { group };
            if (ModCategoryGrouping.Nested && items?.Groups != null && group.Name is string path && path != ModCategoryGrouping.RootDescriptionCategory)
                groups = items.Groups.OfType<CollectionViewGroup>().Where(other => ModCategoryGrouping.IsSameOrInside(other.Name as string, path));
            return groups.SelectMany(other => other.Items).Count(NewMods.Current.IsNew);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => null;
    }
}
