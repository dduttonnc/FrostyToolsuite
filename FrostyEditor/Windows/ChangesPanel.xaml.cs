using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FrostyEditor.Windows
{
    public class ChangeRow : INotifyPropertyChanged
    {
        private ProjectChange change;

        public event PropertyChangedEventHandler PropertyChanged;

        public AssetEntry Entry { get; }
        public List<AssetEntry> Files => change.Files;

        // the asset that the picture shows and that opens, for a file of its own the file
        public AssetEntry Shown { get; }
        public string Name => change.Name;
        public string Kind { get; }
        public string Folder { get; }
        public string Tip => (Files.Count > 1 ? Name : Entry.Name) + "\n" + Kind + "\n" + About + (IsDirty ? ", not saved yet" : "");

        public string About => change.About;
        public bool IsDirty => change.IsDirty;
        public bool CanCompare => change.CanCompare;
        public int Edit => change.Edit;

        public ChangeRow(ProjectChange change)
        {
            this.change = change;
            Entry = change.Entry;
            Shown = ProjectChange.AssetOf(Entry) ?? Entry;
            Kind = Entry.AssetType == "fs" ? "InitFS" : Entry.AssetType == "legacy" ? "Legacy File" : AssetKind.Of(Shown.Type).Name;
            Folder = Files.Count > 1 ? "" : Entry.Path;
        }

        public void Set(ProjectChange now)
        {
            bool isSame = now.About == About && now.IsDirty == IsDirty && now.CanCompare == CanCompare && now.Edit == Edit;
            change = now;
            if (!isSame)
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        }
    }

    // adding thousands of picked rows one by one takes seconds
    public class ChangeList : ListBox
    {
        public void Pick(List<ChangeRow> rows) => SetSelectedItems(rows);
    }

    // [Fork] everything the project changes, as a panel of the Unreal layout
    public partial class ChangesPanel : UserControl
    {
        private const string SortKey = "EditorChangesSort";
        private static readonly string[] sorts = { "By name", "By type", "By folder", "Not saved first" };

        private readonly Dictionary<AssetEntry, ChangeRow> rows = new Dictionary<AssetEntry, ChangeRow>();
        private ObservableCollection<ChangeRow> shown = new ObservableCollection<ChangeRow>();
        private bool isFilled;
        private AssetEntry toPick;
        private ChangeRow followed;

        public Action<ChangeRow> Open { get; set; }
        public Action<ChangeRow> Compare { get; set; }
        public Action<List<AssetEntry>> Revert { get; set; }
        public Action Browse { get; set; }
        public Action<ItemCollection, List<ChangeRow>> FillMenu { get; set; }

        // type and folder, where there is room for them
        public static readonly DependencyProperty PlaceWidthProperty = DependencyProperty.Register("PlaceWidth", typeof(double), typeof(ChangesPanel), new FrameworkPropertyMetadata(0.0));
        public double PlaceWidth { get => (double)GetValue(PlaceWidthProperty); set => SetValue(PlaceWidthProperty, value); }

        private List<ChangeRow> Picked => List.SelectedItems.Cast<ChangeRow>().OrderBy(shown.IndexOf).ToList();

        public ChangesPanel()
        {
            InitializeComponent();
            SortBox.ItemsSource = sorts;
            SortBox.SelectedIndex = Math.Max(0, Math.Min(sorts.Length - 1, Config.Get(SortKey, 0)));
            List.ItemsSource = shown;
            SizeChanged += (s, e) => SortBox.Visibility = ActualWidth < 400 ? Visibility.Collapsed : Visibility.Visible;
            List.AddHandler(VirtualizingTilePanel.FitChangedEvent, new RoutedEventHandler((s, e) =>
            {
                double width = ((VirtualizingTilePanel)e.OriginalSource).TileWidth;
                PlaceWidth = width < 640 ? 0 : Math.Round(width * 0.36);
            }));
        }

        public void Fill(List<ProjectChange> changes)
        {
            isFilled = true;
            HashSet<AssetEntry> current = new HashSet<AssetEntry>(changes.Select(change => change.Entry));
            foreach (AssetEntry gone in rows.Keys.Where(entry => !current.Contains(entry)).ToList())
                rows.Remove(gone);
            foreach (ProjectChange change in changes)
            {
                if (rows.TryGetValue(change.Entry, out ChangeRow row) && row.Files.Count > 1 == change.Files.Count > 1)
                    row.Set(change);
                else
                    rows[change.Entry] = new ChangeRow(change);
            }

            int unsaved = changes.Count(change => change.IsDirty);
            FilterBox.WatermarkText = changes.Count == 0 ? "Filter" : $"Filter {changes.Count:N0} {(changes.Count == 1 ? "change" : "changes")}";
            UnsavedText.Text = $"{unsaved:N0} not saved";
            if (unsaved == 0)
                UnsavedChip.IsChecked = false;
            UnsavedChip.Visibility = unsaved == 0 ? Visibility.Collapsed : Visibility.Visible;
            Arrange();
        }

        private void Arrange()
        {
            string[] words = FilterBox.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool Fits(ChangeRow row) => (UnsavedChip.IsChecked != true || row.IsDirty)
                && words.All(word => row.Files.Any(file => file.Name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) || row.Name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 || row.Kind.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 || row.About.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
            string First(ChangeRow row) => SortBox.SelectedIndex == 1 ? row.Kind : SortBox.SelectedIndex == 2 ? row.Folder : SortBox.SelectedIndex == 3 && row.IsDirty ? "" : SortBox.SelectedIndex == 3 ? "1" : "";
            List<ChangeRow> wanted = rows.Values.Where(Fits).OrderBy(First, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.Entry.Name, StringComparer.OrdinalIgnoreCase).ToList();

            if (!shown.SequenceEqual(wanted))
                Show(wanted);
            // what was picked by hand meanwhile stays
            if (List.SelectedItem == null || List.SelectedItem == followed)
                PickWaiting();
            Nothing.Text = !isFilled ? "" : rows.Count == 0 ? "Nothing is changed yet. As soon as you import a file or type a value, the asset shows up here." : "Nothing you changed fits the filter.";
            Nothing.Visibility = wanted.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // highlights the row of an asset, or as soon as it has one. Null stops waiting for it
        public void PickShown(AssetEntry entry)
        {
            toPick = entry;
            PickWaiting();
            // not left on the asset that was open before
            if (toPick != null && followed != null && List.SelectedItems.Count == 1 && List.SelectedItem == followed)
                List.SelectedItem = null;
        }

        private void PickWaiting()
        {
            if (toPick == null || List.SelectedItems.Count > 1 || !((shown.FirstOrDefault(each => each.Entry == toPick) ?? shown.FirstOrDefault(each => each.Shown == toPick)) is ChangeRow row))
                return;
            toPick = null;
            followed = row;
            List.SelectedItem = row;
            List.ScrollIntoView(row);
        }

        // a few new or gone rows leave the others and the scroll bar where they are
        private void Show(List<ChangeRow> wanted)
        {
            HashSet<ChangeRow> kept = new HashSet<ChangeRow>(wanted);
            List<ChangeRow> gone = shown.Where(row => !kept.Contains(row)).ToList();
            kept.IntersectWith(shown);
            if (gone.Count + wanted.Count - kept.Count <= 50 && shown.Where(kept.Contains).SequenceEqual(wanted.Where(kept.Contains)))
            {
                foreach (ChangeRow row in gone)
                    shown.Remove(row);
                for (int i = 0; i < wanted.Count; i++)
                {
                    if (i == shown.Count || shown[i] != wanted[i])
                        shown.Insert(i, wanted[i]);
                }
                return;
            }

            List<ChangeRow> picked = List.SelectedItems.Cast<ChangeRow>().Where(kept.Contains).ToList();
            List.ItemsSource = shown = new ObservableCollection<ChangeRow>(wanted);
            List.Pick(picked);
        }

        private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => Arrange();

        private void UnsavedChip_Click(object sender, RoutedEventArgs e) => Arrange();

        private void SortBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Arrange();
            if (IsLoaded)
                Config.Add(SortKey, SortBox.SelectedIndex);
        }

        private void List_SelectionChanged(object sender, SelectionChangedEventArgs e) => RevertButton.IsEnabled = List.SelectedItems.Count > 0;

        private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && RowAt(e.OriginalSource) is ChangeRow row)
                Open(row);
        }

        // null beside the rows and on a row's buttons
        private ChangeRow RowAt(object source)
        {
            DependencyObject item = List.ContainerFromElement((DependencyObject)source);
            bool isButton = source is DependencyObject part && FindButton(part);
            return item == null || isButton ? null : List.ItemContainerGenerator.ItemFromContainer(item) as ChangeRow;
        }

        private bool FindButton(DependencyObject part)
        {
            while (part != null && !(part is ListBoxItem))
            {
                if (part is Button)
                    return true;
                part = System.Windows.Media.VisualTreeHelper.GetParent(part);
            }
            return false;
        }

        private void List_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            List<ChangeRow> picked = Picked;
            if (picked.Count == 0)
                return;
            if (e.Key == Key.Enter && picked.Count == 1)
                Open(picked[0]);
            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
                CopyPaths(picked);
            else
                return;
            e.Handled = true;
        }

        public static void CopyPaths(List<ChangeRow> picked) => FrostyClipboard.Current.SetText(string.Join(Environment.NewLine, picked.SelectMany(row => row.Files).Select(file => file.Name)));

        private void List_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            List.ContextMenu.Items.Clear();
            List<ChangeRow> picked = Picked;
            if (picked.Count == 0)
                e.Handled = true;
            else
                FillMenu(List.ContextMenu.Items, picked);
        }

        private static ChangeRow RowOf(object button) => (ChangeRow)((FrameworkElement)button).DataContext;

        private void Compare_Click(object sender, RoutedEventArgs e) => Compare(RowOf(sender));

        private void Revert_Click(object sender, RoutedEventArgs e) => Revert(RowOf(sender).Files);

        private void RevertPicked_Click(object sender, RoutedEventArgs e) => Revert(Picked.SelectMany(row => row.Files).ToList());

        private void Browse_Click(object sender, RoutedEventArgs e) => Browse();
    }
}
