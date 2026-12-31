using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Frosty.Core.Controls
{
    public class ViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public void Changed([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    // [Fork] a list with a search box and sorted columns, for the tools of the Unreal layout
    public class ViewPane<T> : ViewModel where T : class
    {
        private readonly Func<string, Func<T, bool>> search;
        private readonly Dictionary<string, Func<T, object>> columns = new Dictionary<string, Func<T, object>>();
        private readonly string what;
        private string firstColumn;
        private List<T> all = new List<T>();
        private T picked;
        private string filter = "", sort = "";
        private bool isOnlyModified;

        public event Action PickedChanged;
        public Func<T, bool> IsModified { get; set; } = row => false;
        public string NoneText { get; set; } = "This game has none.";
        public List<T> Rows { get; private set; } = new List<T>();
        public IReadOnlyList<T> All => all;

        public string CountText => Rows.Count == all.Count ? Count(all.Count, what) : Rows.Count.ToString("N0") + " of " + Count(all.Count, what);
        public string EmptyText => Rows.Count > 0 ? "" : IsOnlyModified && Filter.Trim() == "" ? "You haven't changed any of them yet." : all.Count == 0 ? NoneText : "Nothing matches.";

        // the name of a column, with a minus in front to turn it around
        public string Sort
        {
            get => sort;
            set
            {
                sort = value;
                Changed();
                Fill();
            }
        }

        public string Filter
        {
            get => filter;
            set
            {
                value = value ?? "";
                if (filter == value)
                    return;
                filter = value;
                Changed();
                Fill();
            }
        }

        public bool IsOnlyModified
        {
            get => isOnlyModified;
            set
            {
                if (isOnlyModified == value)
                    return;
                isOnlyModified = value;
                Changed();
                Fill();
            }
        }

        public T Picked
        {
            get => picked;
            set
            {
                if (picked == value)
                    return;
                picked = value;
                Changed();
                PickedChanged?.Invoke();
            }
        }

        public ViewPane(string what, Func<string, Func<T, bool>> search)
        {
            this.what = what;
            this.search = search;
        }

        public ViewPane<T> Column(string name, Func<T, object> key)
        {
            columns.Add(name, key);
            if (firstColumn == null)
                sort = firstColumn = name;
            return this;
        }

        public static string Count(int count, string what) => count.ToString("N0") + " " + what + (count == 1 ? "" : "s");

        public void SetAll(IEnumerable<T> rows)
        {
            all = rows.OrderBy(columns[firstColumn], Order.Instance).ToList();
            Fill();
        }

        public void Fill()
        {
            IEnumerable<T> found = all;
            if (IsOnlyModified)
                found = found.Where(IsModified);
            if (Filter.Trim() != "")
                found = found.Where(search(Filter.Trim()));
            if (sort != firstColumn)
                found = sort[0] == '-' ? found.OrderByDescending(columns[sort.Substring(1)], Order.Instance) : found.OrderBy(columns[sort], Order.Instance);

            // the list forgets its row when it gets new ones, so it is told again
            T before = picked;
            picked = null;
            Changed(nameof(Picked));
            Rows = found.ToList();
            Changed(nameof(Rows));
            picked = before != null && Rows.Contains(before) ? before : null;
            Changed(nameof(Picked));
            Changed(nameof(CountText));
            Changed(nameof(EmptyText));
            if (picked != before)
                PickedChanged?.Invoke();
        }

        // shows a row that the search box may hide
        public void Show(Func<T, bool> isRow)
        {
            T row = all.FirstOrDefault(isRow);
            if (row != null && !Rows.Contains(row))
            {
                filter = "";
                isOnlyModified = false;
                Fill();
                Changed(null);
            }
            Picked = row;
        }

        private class Order : IComparer<object>
        {
            public static readonly Order Instance = new Order();
            public int Compare(object a, object b) => a is string text ? StringComparer.OrdinalIgnoreCase.Compare(text, b as string) : Comparer<object>.Default.Compare(a, b);
        }
    }

    // the head of a column. A click sorts by it, a second one turns the order around
    public class SortHeader : Button
    {
        public static readonly DependencyProperty ColumnProperty = DependencyProperty.Register("Column", typeof(string), typeof(SortHeader), new FrameworkPropertyMetadata("", (o, e) => ((SortHeader)o).ShowArrow()));
        public string Column
        {
            get => (string)GetValue(ColumnProperty);
            set => SetValue(ColumnProperty, value);
        }

        public static readonly DependencyProperty SortProperty = DependencyProperty.Register("Sort", typeof(string), typeof(SortHeader), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (o, e) => ((SortHeader)o).ShowArrow()));
        public string Sort
        {
            get => (string)GetValue(SortProperty);
            set => SetValue(SortProperty, value);
        }

        public static readonly DependencyProperty ArrowProperty = DependencyProperty.Register("Arrow", typeof(string), typeof(SortHeader), new FrameworkPropertyMetadata(null));
        public string Arrow
        {
            get => (string)GetValue(ArrowProperty);
            set => SetValue(ArrowProperty, value);
        }

        private void ShowArrow() => Arrow = Sort == Column ? "chevron-up" : Sort == "-" + Column ? "chevron-down" : null;

        protected override void OnClick()
        {
            base.OnClick();
            SetCurrentValue(SortProperty, Sort == Column ? "-" + Column : Column);
        }
    }

    public static class ViewList
    {
        // keeps the picked row in sight when it is picked from outside or the rows change
        public static readonly DependencyProperty ShowsPickedProperty = DependencyProperty.RegisterAttached("ShowsPicked", typeof(bool), typeof(ViewList), new FrameworkPropertyMetadata(false, OnShowsPickedChanged));
        public static bool GetShowsPicked(DependencyObject element) => (bool)element.GetValue(ShowsPickedProperty);
        public static void SetShowsPicked(DependencyObject element, bool value) => element.SetValue(ShowsPickedProperty, value);

        private static void OnShowsPickedChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            if (!(o is ListBox list) || !(bool)e.NewValue)
                return;
            list.Loaded += (sender, args) => ShowPicked(list);
            list.SelectionChanged += (sender, args) => ShowPicked(list);
        }

        // what a double-click on a row or Enter does. A mouse binding on the list never gets the click, the row takes it
        public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.RegisterAttached("OpenCommand", typeof(ICommand), typeof(ViewList), new FrameworkPropertyMetadata(null, OnOpenCommandChanged));
        public static ICommand GetOpenCommand(DependencyObject element) => (ICommand)element.GetValue(OpenCommandProperty);
        public static void SetOpenCommand(DependencyObject element, ICommand value) => element.SetValue(OpenCommandProperty, value);

        private static void OnOpenCommandChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            if (!(o is ListBox list))
                return;
            list.MouseDoubleClick -= List_MouseDoubleClick;
            list.KeyDown -= List_KeyDown;
            if (e.NewValue == null)
                return;
            list.MouseDoubleClick += List_MouseDoubleClick;
            list.KeyDown += List_KeyDown;
        }

        private static void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement((ListBox)sender, source) != null)
                Open((ListBox)sender, e);
        }

        private static void List_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                Open((ListBox)sender, e);
        }

        private static void Open(ListBox list, RoutedEventArgs e)
        {
            ICommand command = GetOpenCommand(list);
            if (list.SelectedItem == null || !command.CanExecute(list.SelectedItem))
                return;
            command.Execute(list.SelectedItem);
            e.Handled = true;
        }

        // a middle click that starts and ends on the same row, picked or not
        public static void OnMiddleClick(ListBox list, Action<object> open)
        {
            if (list == null)
                return;
            object pressed = null;
            object ItemOf(MouseButtonEventArgs e)
            {
                DependencyObject row = e.ChangedButton == MouseButton.Middle && e.OriginalSource is DependencyObject source ? ItemsControl.ContainerFromElement(list, source) : null;
                object item = row == null ? null : list.ItemContainerGenerator.ItemFromContainer(row);
                return item == DependencyProperty.UnsetValue ? null : item;
            }
            list.PreviewMouseDown += (s, e) => pressed = ItemOf(e);
            list.PreviewMouseUp += (s, e) =>
            {
                object item = ItemOf(e);
                if (item == null || item != pressed)
                    return;
                e.Handled = true;
                open(item);
            };
        }

        private static void ShowPicked(ListBox list)
        {
            list.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (list.SelectedItem != null && list.IsLoaded)
                    list.ScrollIntoView(list.SelectedItem);
            }));
        }
    }
}
