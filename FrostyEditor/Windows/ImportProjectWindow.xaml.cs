using Frosty.Core;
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
    // [Editor fix] lists what another project would bring in, folder by folder, so the user can pick
    public partial class ImportProjectWindow
    {
        public abstract class Node : INotifyPropertyChanged
        {
            public FolderRow Parent { get; set; }
            public int Depth { get; set; }
            public Thickness Indent => new Thickness(Depth * 16, 0, 0, 0);
            public abstract string Label { get; }
            public abstract string FullName { get; }
            public abstract bool IsFolder { get; }
            public bool IsWarning { get; protected set; }

            public event PropertyChangedEventHandler PropertyChanged;
            protected void Changed(params string[] names)
            {
                foreach (string name in names)
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }

        public sealed class Row : Node
        {
            public ProjectImport.Item Item { get; }
            public override string Label { get; }
            public override string FullName => Item.Name;
            public override bool IsFolder => false;
            public string Type => Item.Type;
            public bool CanImport => Item.Status != ProjectImport.ItemStatus.CantImport;
            public bool IsConflict => Item.Status == ProjectImport.ItemStatus.AlsoEdited;

            public string StatusText
            {
                get
                {
                    switch (Item.Status)
                    {
                        case ProjectImport.ItemStatus.New: return "New";
                        case ProjectImport.ItemStatus.AlsoEdited: return IsChecked == true ? "Replaces your edits" : "Keeps your edits";
                        case ProjectImport.ItemStatus.CantImport: return Item.Reason;
                        case ProjectImport.ItemStatus.Plugin: return "Loaded by the plugin";
                        default: return "Edited";
                    }
                }
            }

            public string StatusTip
            {
                get
                {
                    switch (Item.Status)
                    {
                        case ProjectImport.ItemStatus.New: return "An asset the game doesn't have, added by the imported project";
                        case ProjectImport.ItemStatus.AlsoEdited: return "Edited in both projects. Ticked takes the imported edits, unticked keeps yours";
                        case ProjectImport.ItemStatus.CantImport: return Item.Reason;
                        case ProjectImport.ItemStatus.Plugin: return "Edits a plugin saved in the project. The plugin decides how they are added, and they are added last";
                        default: return "Not edited in your project";
                    }
                }
            }

            private bool isChecked;
            public bool? IsChecked
            {
                get => isChecked;
                set
                {
                    bool tick = value != false && CanImport;
                    if (isChecked == tick)
                        return;
                    isChecked = tick;
                    Changed(nameof(IsChecked), nameof(StatusText));

                    // folders above keep a count, so ticking stays quick with thousands of rows
                    for (FolderRow folder = Parent; folder != null; folder = folder.Parent)
                        folder.CountTick(tick ? 1 : -1);
                }
            }

            // edits in both projects start unticked, so yours are kept unless you choose otherwise
            public Row(ProjectImport.Item item, string label)
            {
                Item = item;
                Label = label;
                IsWarning = IsConflict || !CanImport;
                isChecked = CanImport && !IsConflict;
            }
        }

        public sealed class FolderRow : Node
        {
            public string Path { get; }
            public override string Label { get; }
            public override string FullName => Path;
            public override bool IsFolder => true;
            public List<Node> Children { get; } = new List<Node>();

            private int ticked;
            private int total;
            private int conflicts;

            public string Type => total == 1 ? "1 item" : string.Format("{0} items", total);
            public string StatusText => conflicts == 0 ? "" : string.Format("{0} edited in both", conflicts);
            public string StatusTip => "Ticks or unticks everything in this folder";
            public bool CanImport => total > 0;

            private bool isExpanded = true;
            public bool IsExpanded
            {
                get => isExpanded;
                set
                {
                    isExpanded = value;
                    Changed(nameof(IsExpanded), nameof(ExpanderText));
                }
            }
            public string ExpanderText => isExpanded ? "▾" : "▸";

            public bool? IsChecked
            {
                get => ticked == 0 ? false : ticked == total ? true : (bool?)null;
                set => Owner.TickFolder(this, value != false);
            }

            internal ImportProjectWindow Owner;

            public FolderRow(string path, string label)
            {
                Path = path;
                Label = label;
            }

            internal void CountTick(int change)
            {
                ticked += change;
                Changed(nameof(IsChecked));
            }

            internal void Count(Row row)
            {
                if (row.CanImport)
                    total++;
                if (row.IsChecked == true)
                    ticked++;
                if (row.IsConflict)
                    conflicts++;
                IsWarning = conflicts > 0;
            }

            public IEnumerable<Row> Rows => Children.SelectMany(c => c is FolderRow f ? f.Rows : new[] { (Row)c });
        }

        public IEnumerable<ProjectImport.Item> Chosen => rows.Where(r => r.IsChecked == true).Select(r => r.Item);
        public bool MakeBackup => backupCheckBox.IsChecked == true;

        private readonly List<Row> rows = new List<Row>();
        private readonly List<Node> roots = new List<Node>();
        private readonly ObservableCollection<Node> shown = new ObservableCollection<Node>();
        private readonly int conflicts;
        private string filter = "";
        private bool bulk;

        public ImportProjectWindow(ProjectImport import, bool canBackup)
        {
            InitializeComponent();

            BuildTree(import.Items);
            foreach (Row row in rows)
                row.PropertyChanged += (s, e) => { if (!bulk && e.PropertyName == nameof(Row.IsChecked)) UpdateCounts(); };
            itemList.ItemsSource = shown;
            Refresh();

            conflicts = rows.Count(r => r.IsConflict);
            headerText.Text = string.Format("Pick what to bring over from {0}", import.DisplayName);
            infoText.Text = string.Format("{0} saved by {1} (project format {2}). Mod details and the project's title are not imported, only edits. Nothing changes until you press Import, and the project file is only changed when you save.",
                import.DisplayName, import.Project.Format.Editor, import.Project.Version);

            overwriteCheckBox.Content = conflicts == 1
                ? "Replace my edits with the imported ones (1 asset is edited in both projects)"
                : string.Format("Replace my edits with the imported ones ({0} assets are edited in both projects)", conflicts);
            overwriteCheckBox.Visibility = conflicts > 0 ? Visibility.Visible : Visibility.Collapsed;

            backupCheckBox.IsEnabled = canBackup;
            backupCheckBox.IsChecked = canBackup && Config.Get("ImportProjectBackup", true);
            if (!canBackup)
                backupCheckBox.ToolTip = "Save your project once to turn this on";

            UpdateCounts();
        }

        private void BuildTree(IEnumerable<ProjectImport.Item> items)
        {
            Dictionary<string, FolderRow> folders = new Dictionary<string, FolderRow>(StringComparer.OrdinalIgnoreCase);
            FolderRow top = new FolderRow("", "");

            FolderRow GetFolder(string path)
            {
                if (path == "")
                    return top;
                if (folders.TryGetValue(path, out FolderRow folder))
                    return folder;

                int slash = path.LastIndexOf('/');
                FolderRow parent = GetFolder(slash < 0 ? "" : path.Substring(0, slash));
                folder = new FolderRow(path, path.Substring(slash + 1)) { Owner = this };
                parent.Children.Add(folder);
                folders.Add(path, folder);
                return folder;
            }

            foreach (ProjectImport.Item item in items)
            {
                // plugin edits and chunks have no folder
                int slash = item.Status == ProjectImport.ItemStatus.Plugin ? -1 : item.Name.LastIndexOf('/');
                FolderRow folder = GetFolder(slash < 0 ? "" : item.Name.Substring(0, slash));
                Row row = new Row(item, item.Name.Substring(slash + 1));
                folder.Children.Add(row);
                rows.Add(row);
            }

            foreach (Node node in top.Children)
                roots.Add(Compact(node, null, 0));
            roots.Sort((a, b) => a.IsFolder != b.IsFolder ? (a.IsFolder ? -1 : 1) : string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase));

            foreach (Row row in rows)
            {
                for (FolderRow folder = row.Parent; folder != null; folder = folder.Parent)
                    folder.Count(row);
            }
        }

        // a folder that only holds one folder shows as one row, as in "DA3/Actors/InquisitorJim"
        private Node Compact(Node node, FolderRow parent, int depth)
        {
            if (node is FolderRow folder)
            {
                while (folder.Children.Count == 1 && folder.Children[0] is FolderRow only)
                {
                    FolderRow merged = new FolderRow(only.Path, folder.Label + "/" + only.Label) { Owner = this };
                    merged.Children.AddRange(only.Children);
                    folder = merged;
                }

                List<Node> children = folder.Children
                    .OrderBy(c => c.IsFolder ? 0 : 1)
                    .ThenBy(c => c.Label, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                folder.Children.Clear();
                foreach (Node child in children)
                    folder.Children.Add(Compact(child, folder, depth + 1));
                node = folder;
            }

            node.Parent = parent;
            node.Depth = depth;
            return node;
        }

        private bool Matches(Row row) => filter == "" || row.FullName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

        // the visible rows: open folders, and with a filter only what matches and the folders above it
        private void Refresh()
        {
            List<Node> list = new List<Node>();
            void Add(Node node)
            {
                if (node is FolderRow folder)
                {
                    if (filter != "" && !folder.Rows.Any(Matches))
                        return;
                    list.Add(folder);
                    if (folder.IsExpanded || filter != "")
                    {
                        foreach (Node child in folder.Children)
                            Add(child);
                    }
                }
                else if (Matches((Row)node))
                {
                    list.Add(node);
                }
            }

            foreach (Node node in roots)
                Add(node);

            shown.Clear();
            foreach (Node node in list)
                shown.Add(node);
        }

        private void SetChecked(IEnumerable<Row> targets, bool tick)
        {
            bulk = true;
            foreach (Row row in targets.ToList())
                row.IsChecked = tick;
            bulk = false;
            UpdateCounts();
        }

        internal void TickFolder(FolderRow folder, bool tick) => SetChecked(folder.Rows.Where(Matches), tick);

        private void UpdateCounts()
        {
            int count = rows.Count(r => r.IsChecked == true);
            countText.Text = string.Format("{0} of {1} ticked", count, rows.Count(r => r.CanImport));
            importButton.IsEnabled = count > 0;
        }

        private void filterTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            filter = filterTextBox.Text.Trim();
            Refresh();
        }

        private void tickAllButton_Click(object sender, RoutedEventArgs e) => SetChecked(rows.Where(Matches), true);

        private void untickAllButton_Click(object sender, RoutedEventArgs e) => SetChecked(rows.Where(Matches), false);

        private void overwriteCheckBox_Click(object sender, RoutedEventArgs e) => SetChecked(rows.Where(r => r.IsConflict), overwriteCheckBox.IsChecked == true);

        private void expandAllButton_Click(object sender, RoutedEventArgs e) => ExpandAll(true);

        private void collapseAllButton_Click(object sender, RoutedEventArgs e) => ExpandAll(false);

        private void ExpandAll(bool expand)
        {
            void Set(Node node)
            {
                if (node is FolderRow folder)
                {
                    folder.IsExpanded = expand;
                    foreach (Node child in folder.Children)
                        Set(child);
                }
            }
            foreach (Node node in roots)
                Set(node);
            Refresh();
        }

        private void Toggle(FolderRow folder)
        {
            folder.IsExpanded = !folder.IsExpanded;
            Refresh();
            itemList.SelectedItem = folder;
        }

        private void expander_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is FolderRow folder)
            {
                Toggle(folder);
                e.Handled = true;
            }
        }

        private void itemList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (itemList.SelectedItem is FolderRow folder)
                Toggle(folder);
        }

        // Space ticks or unticks the selected rows, Left and Right close and open a folder
        private void itemList_KeyDown(object sender, KeyEventArgs e)
        {
            if ((e.Key == Key.Left || e.Key == Key.Right) && itemList.SelectedItem is FolderRow folder)
            {
                if (folder.IsExpanded != (e.Key == Key.Right))
                    Toggle(folder);
                e.Handled = true;
                return;
            }

            if (e.Key != Key.Space || itemList.SelectedItems.Count == 0)
                return;

            List<Row> selected = itemList.SelectedItems.Cast<Node>()
                .SelectMany(n => n is FolderRow f ? f.Rows.Where(Matches) : new[] { (Row)n })
                .Where(r => r.CanImport)
                .Distinct()
                .ToList();
            SetChecked(selected, selected.Any(r => r.IsChecked != true));
            e.Handled = true;
        }

        private void cancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void importButton_Click(object sender, RoutedEventArgs e)
        {
            if (backupCheckBox.IsEnabled)
            {
                Config.Add("ImportProjectBackup", MakeBackup);
                Config.Save();
            }

            DialogResult = true;
            Close();
        }
    }
}
