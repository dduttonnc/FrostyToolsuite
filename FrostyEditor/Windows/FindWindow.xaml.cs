using Frosty.Controls;
using Frosty.Core.Controls;
using FrostyEditor.Docking;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace FrostyEditor.Windows
{
    // [Fork] Find Anything of the Unreal layout (Ctrl+P). What there is to find comes from MainWindow.Find.cs
    public partial class FindWindow : Window
    {
        private const double Widest = 860, Shadow = 36;

        public static readonly IValueConverter IsThere = new ThereConverter();

        public static readonly DependencyProperty WordsProperty = DependencyProperty.Register("Words", typeof(IReadOnlyList<string>), typeof(FindWindow));
        public IReadOnlyList<string> Words { get => (IReadOnlyList<string>)GetValue(WordsProperty); set => SetValue(WordsProperty, value); }

        public static readonly DependencyProperty NameWidthProperty = DependencyProperty.Register("NameWidth", typeof(double), typeof(FindWindow), new PropertyMetadata(500.0));
        public double NameWidth { get => (double)GetValue(NameWidthProperty); set => SetValue(NameWidthProperty, value); }

        // shown while nothing is typed
        public List<FindGroup> Usual { get; set; }
        public List<FindGroup> Groups { get; set; }
        public AssetFinder Finder { get; set; }
        public Func<AssetFinder.Result, string, IEnumerable<FindRow>> RowsOf { get; set; }
        public Action<FindRow> Picked { get; set; }

        private readonly ObservableCollection<FindRow> rows = new ObservableCollection<FindRow>();
        private readonly DispatcherTimer pause;
        private CancellationTokenSource search;
        // the rows from here on are of the last search for assets
        private int assetsFrom;
        private bool isSearching, isEnterDue, isLocateDue, isOver;

        public const string SearchPlace = "FindAnything";

        public FindWindow()
        {
            InitializeComponent();
            List.ItemsSource = rows;
            pause = new DispatcherTimer(TimeSpan.FromMilliseconds(130), DispatcherPriority.Input, (s, e) => SearchAssets(), Dispatcher) { IsEnabled = false };
            SourceInitialized += (s, e) => Place();
            Loaded += (s, e) => ShowRows();
            Activated += (s, e) => Box.Focus();
            Deactivated += (s, e) => Leave();
            Closing += (s, e) =>
            {
                isOver = true;
                LastSearches.Keep(SearchPlace, Box.Text);
                pause.Stop();
                search?.Cancel();
            };
        }

        // in the upper middle of the window in use, or of its monitor when that window is a small panel
        private void Place()
        {
            double scale = DockScreen.ScaleOf(this), font = FrostyFontScale.Scale;
            System.Drawing.Rectangle screen = DockScreen.ScreenOf(Owner).WorkingArea;
            Int32Rect owner = DockScreen.GetBounds(Owner);
            System.Drawing.Rectangle area = System.Drawing.Rectangle.Intersect(screen, new System.Drawing.Rectangle(owner.X, owner.Y, owner.Width, owner.Height));
            double needed = scale * font;
            if (area.Width < 720 * needed || area.Height < 520 * needed)
                area = screen;

            Width = Math.Min((Widest + Shadow) * font, area.Width / scale - 24);
            MaxHeight = area.Height / scale * 0.72;
            NameWidth = (Width / font - Shadow) * 0.6;
            DockScreen.MoveTo(this, (int)(area.X + (area.Width - Width * scale) / 2), (int)(area.Y + area.Height * 0.12));
        }

        private void Leave()
        {
            if (!isOver)
                Close();
        }

        private string Typed => AssetFinder.Read(Box.Text);

        private void Box_TextChanged(object sender, TextChangedEventArgs e)
        {
            Hint.Visibility = Box.Text == "" ? Visibility.Visible : Visibility.Hidden;
            isEnterDue = false;
            search?.Cancel();
            pause.Stop();
            isSearching = Typed.Length > 1;
            ShowRows();
            if (isSearching)
                pause.Start();
            else
                ShowAssets(null, "");
        }

        // the rows for the assets stay as they are until the next ones are there, so the window doesn't jump
        private void ShowRows()
        {
            string[] words = FindWords.Split(Box.Text.Trim());
            Words = FindWords.OfNames(Typed);
            List<FindRow> found = new List<FindRow>();
            foreach (FindGroup group in words.Length == 0 ? Usual : Groups)
            {
                List<FindRow> rows = group.Find(words).ToList();
                if (rows.Count > 0)
                    found.Add(FindRow.Title(group.Name));
                found.AddRange(rows);
            }

            for (int i = 0; i < assetsFrom; i++)
                rows.RemoveAt(0);
            for (int i = 0; i < found.Count; i++)
                rows.Insert(i, found[i]);
            assetsFrom = found.Count;
            RefreshNothing();
            PickFirst();
        }

        private async void SearchAssets()
        {
            pause.Stop();
            search = new CancellationTokenSource();
            CancellationToken stop = search.Token;
            string text = Typed;
            Func<AssetEntry, bool> matches = FrostyDataExplorer.MakeFilter(text);
            try
            {
                AssetFinder.Result found = await Task.Run(() => Finder.Find(text, matches, stop), stop);
                if (!stop.IsCancellationRequested)
                    ShowAssets(found, text);
            }
            catch (OperationCanceledException)
            {
            }
        }

        private void ShowAssets(AssetFinder.Result found, string text)
        {
            isSearching = false;
            bool wasPicked = List.SelectedIndex >= assetsFrom;
            while (rows.Count > assetsFrom)
                rows.RemoveAt(rows.Count - 1);
            if (found != null)
            {
                foreach (FindRow row in RowsOf(found, text))
                    rows.Add(row);
            }
            RefreshNothing();
            FindRow first = rows.Skip(assetsFrom).FirstOrDefault(row => !row.IsTitle);
            if (wasPicked && assetsFrom > 0 && first != null)
                Pick(rows.IndexOf(first));
            else if (wasPicked || List.SelectedIndex < 0)
            {
                PickFirst();
                // Enter was for an asset, not for the command above
                isEnterDue &= first != null;
            }
            if (isEnterDue)
                RunPicked(isLocateDue);
        }

        private void RefreshNothing()
        {
            Nothing.Text = isSearching ? "Looking..." : "Nothing found.";
            Nothing.Visibility = rows.Count == 0 && Box.Text.Trim() != "" ? Visibility.Visible : Visibility.Collapsed;
        }

        private void PickFirst()
        {
            Pick(rows.IndexOf(rows.FirstOrDefault(row => !row.IsTitle)));
            if (rows.Count > 0)
                List.ScrollIntoView(rows[0]);
        }

        private void Pick(int index)
        {
            List.SelectedIndex = index;
            if (index < 0)
                return;
            // the title above the first row comes into view with it
            if (index == 1)
                List.ScrollIntoView(rows[0]);
            List.ScrollIntoView(rows[index]);
        }

        // over the titles, and around at the ends
        private void Step(int step, bool isAround)
        {
            if (rows.All(row => row.IsTitle))
                return;
            int at = List.SelectedIndex;
            do
            {
                at += step;
                if (!isAround && (at < 0 || at >= rows.Count))
                    return;
                at = (at + rows.Count) % rows.Count;
            }
            while (rows[at].IsTitle);
            Pick(at);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            bool isControl = Keyboard.Modifiers == ModifierKeys.Control;
            e.Handled = true;
            if (e.Key == Key.Escape || (e.Key == Key.P && isControl))
                Leave();
            else if (e.Key == Key.Down || e.Key == Key.Up)
                Step(e.Key == Key.Down ? 1 : -1, true);
            else if (e.Key == Key.PageDown || e.Key == Key.PageUp)
            {
                for (int i = 0; i < 8; i++)
                    Step(e.Key == Key.PageDown ? 1 : -1, false);
            }
            else if (e.Key == Key.Enter)
                RunPicked(isControl);
            else if (e.Key != Key.Tab)
                e.Handled = false;
        }

        private void Row_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is FindRow row && !row.IsTitle)
                Run(row, Keyboard.Modifiers == ModifierKeys.Control);
        }

        private void RunPicked(bool isLocate)
        {
            // what is picked may still be from the word before
            if (isSearching && (List.SelectedIndex < 0 || List.SelectedIndex >= assetsFrom))
            {
                isEnterDue = true;
                isLocateDue = isLocate;
            }
            else if (List.SelectedItem is FindRow row)
                Run(row, isLocate);
        }

        // the window is gone first, so whatever comes next belongs to the one below it
        private void Run(FindRow row, bool isLocate)
        {
            if (isOver)
                return;
            if (row.Search != null)
            {
                Box.Text = row.Search;
                Box.CaretIndex = Box.Text.Length;
                return;
            }
            Window owner = Owner;
            Close();
            owner.Activate();
            Picked(row);
            owner.Dispatcher.BeginInvoke(DispatcherPriority.Input, isLocate && row.Locate != null ? row.Locate : row.Run);
        }

        private class ThereConverter : IValueConverter
        {
            public object Convert(object value, Type target, object parameter, System.Globalization.CultureInfo culture) => value != null;
            public object ConvertBack(object value, Type target, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
        }
    }
}
