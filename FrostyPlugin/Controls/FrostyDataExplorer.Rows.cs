using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Frosty.Core.Controls
{
    // [Fork] the Content Browser's list: its rows go on in a second set of columns beside the first where there is room
    public partial class FrostyDataExplorer
    {
        private const double LeastColumn = 40, SetGap = 10;
        private readonly Dictionary<string, double> columnShares = new Dictionary<string, double> { { "DisplayName", 5 }, { "Type", 2 }, { "Path", 4 } };
        private readonly List<GridViewColumnCollection> moreColumns = new List<GridViewColumnCollection>();
        private double setWidth;
        private int setCount;
        private bool isFitting;

        private static string TagOf(GridViewColumn column) => (column.Header as GridViewColumnHeader)?.Tag as string ?? "";

        private void SetUpRows()
        {
            moreColumns.Clear();
            setWidth = setCount = 0;
            m_assetListView.AddHandler(VirtualizingTilePanel.FitChangedEvent, new RoutedEventHandler((s, e) =>
            {
                if (!GridView || !(e.OriginalSource is VirtualizingTilePanel rows) || (rows.PerRow == setCount && Math.Abs(rows.TileWidth - setWidth) < 0.1))
                    return;
                setCount = rows.PerRow;
                setWidth = rows.TileWidth;
                FitColumns();
                ShowHeaders();
            }));
            foreach (GridViewColumn column in m_detailView.Columns)
                ((INotifyPropertyChanged)column).PropertyChanged += Column_Changed;
            m_detailView.Columns.CollectionChanged += Columns_Moved;
        }

        private void FitColumns()
        {
            GridViewColumnCollection columns = m_detailView.Columns;
            double room = Math.Max(3 * LeastColumn, setWidth - SetGap), all = columns.Sum(column => columnShares[TagOf(column)]);
            isFitting = true;
            foreach (GridViewColumn column in columns)
                column.Width = Math.Floor(room * columnShares[TagOf(column)] / all);
            isFitting = false;
            ShowCells();
        }

        private void ShowCells() => AssetRow.SetCells(m_assetListView, m_detailView.Columns.Select(column => new KeyValuePair<string, double>(TagOf(column), column.Width)).ToArray());

        // a dragged divider takes from the column beside it, so the others stay in sight
        private void Column_Changed(object sender, PropertyChangedEventArgs e)
        {
            if (isFitting || e.PropertyName != nameof(GridViewColumn.Width) || setWidth == 0)
                return;
            GridViewColumnCollection columns = m_detailView.Columns;
            GridViewColumn column = (GridViewColumn)sender;
            int at = columns.IndexOf(column);
            double all = columns.Sum(other => columnShares[TagOf(other)]), room = Math.Max(3 * LeastColumn, setWidth - SetGap);
            if (at >= 0 && at < columns.Count - 1 && !double.IsNaN(column.Width))
            {
                string tag = TagOf(column), next = TagOf(columns[at + 1]);
                double both = columnShares[tag] + columnShares[next], least = LeastColumn * all / room;
                columnShares[tag] = Math.Max(least, Math.Min(both - least, column.Width * all / room));
                columnShares[next] = both - columnShares[tag];
            }
            FitColumns();
        }

        private void Columns_Moved(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action != NotifyCollectionChangedAction.Move || isFitting)
                return;
            isFitting = true;
            foreach (GridViewColumnCollection columns in moreColumns.Concat(new[] { m_detailView.Columns }).Where(columns => columns != sender))
                columns.Move(e.OldStartingIndex, e.NewStartingIndex);
            isFitting = false;
            FitColumns();
        }

        // each set of columns has its own header
        private void ShowHeaders()
        {
            Panel headers = FindHeaders(m_assetListView);
            if (headers == null)
                return;
            while (moreColumns.Count < setCount - 1)
                moreColumns.Add(CopyColumns());
            while (headers.Children.Count > Math.Max(1, setCount))
                headers.Children.RemoveAt(headers.Children.Count - 1);
            while (headers.Children.Count < setCount)
                headers.Children.Add(new GridViewHeaderRowPresenter { Columns = moreColumns[headers.Children.Count - 1] });
            foreach (FrameworkElement header in headers.Children)
                header.Width = setWidth;
        }

        private static Panel FindHeaders(DependencyObject from)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(from, i);
                if (child is ScrollViewer view)
                    return view.Template?.FindName("PART_Headers", view) as Panel;
                if (FindHeaders(child) is Panel found)
                    return found;
            }
            return null;
        }

        private GridViewColumnCollection CopyColumns()
        {
            GridViewColumnCollection copies = new GridViewColumnCollection();
            foreach (GridViewColumn column in m_detailView.Columns)
            {
                GridViewColumnHeader usual = (GridViewColumnHeader)column.Header, header = new GridViewColumnHeader { Content = usual.Content, Tag = usual.Tag };
                header.Click += (s, e) => assetListViewColumn_Click(usual, e);
                GridViewColumn copy = new GridViewColumn { Header = header };
                BindingOperations.SetBinding(copy, GridViewColumn.WidthProperty, new Binding("Width") { Source = column, Mode = BindingMode.TwoWay });
                BindingOperations.SetBinding(copy, GridViewColumn.HeaderTemplateProperty, new Binding("HeaderTemplate") { Source = column });
                copies.Add(copy);
            }
            copies.CollectionChanged += Columns_Moved;
            return copies;
        }
    }
}
