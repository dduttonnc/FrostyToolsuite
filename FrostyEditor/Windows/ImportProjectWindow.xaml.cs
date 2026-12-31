using Frosty.Core;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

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
            public bool IsWarning { get; internal set; }
            public bool IsProject { get; set; }
            // a mod whose creator turned off importing: greyed out, with a red status
            public bool IsBlocked { get; set; }
            public virtual bool CanFixHair => false;
            public virtual bool FixHair { get => false; set { } }

            // [Editor fix] files are numbered in import order, 1 being the one whose copy starts ticked in a clash
            public int Priority { get; set; }
            public string PriorityText => Priority > 0 ? Priority.ToString() : "";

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
            public int ProjectIndex { get; }
            public string ProjectName => ImportProjectWindow.ProjectName(Item.Owner);
            public override bool CanFixHair => Item.CanFixHair;
            public override bool FixHair
            {
                get => Item.FixHair;
                set => Item.FixHair = value;
            }

            // the same asset edited in another of the projects being imported
            public List<Row> Rivals { get; } = new List<Row>();
            private string RivalNames => string.Join(", ", Rivals.Select(r => r.ProjectName).Distinct());

            public string StatusText
            {
                get
                {
                    if (Rivals.Count > 0 && CanImport)
                    {
                        Row winner = Rivals.FirstOrDefault(r => r.IsChecked == true);
                        if (IsChecked == true)
                            return "Used over " + RivalNames;
                        if (winner != null)
                            return winner.ProjectName + " is used";
                        return IsConflict ? "Keeps your edits" : "Also in " + RivalNames;
                    }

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
                    if (Rivals.Count > 0 && CanImport)
                        return string.Format("Also edited in {0}{1}. Only one project's edits can be used: ticking this row unticks the others", RivalNames, IsConflict ? ", and in your project" : "");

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

                    foreach (Row rival in Rivals)
                    {
                        if (tick)
                            rival.IsChecked = false;
                        rival.Changed(nameof(StatusText));
                    }
                }
            }

            public Row(ProjectImport.Item item, string label, int projectIndex)
            {
                Item = item;
                Label = label;
                ProjectIndex = projectIndex;
            }

            // your own edits start unticked so they're kept; of two imported projects that edit the same asset, the lower one is ticked
            internal void SetStart()
            {
                IsWarning = IsConflict || !CanImport || Rivals.Count > 0;
                isChecked = CanImport && !IsConflict && !Rivals.Any(r => r.IsConflict || (r.ProjectIndex > ProjectIndex && r.CanImport));
            }
        }

        public sealed class FolderRow : Node
        {
            public string Path { get; }
            public override string Label { get; }
            public override string FullName => Path;
            public override bool IsFolder => true;
            public List<Node> Children { get; } = new List<Node>();

            // set on a project at the top of the list when it can't be imported or is an old format
            public string Note { get; set; }
            public string NoteTip { get; set; }

            private int ticked;
            private int total;
            private int conflicts;
            private int shared;

            public string Type => (IsProject && total == 0 ? "Not imported" : total == 1 ? "1 item" : string.Format("{0} items", total)) + TypeNote;
            public string TypeNote { get; set; } = "";
            public string StatusText
            {
                get
                {
                    if (Note != null)
                        return Note;
                    List<string> parts = new List<string>();
                    if (conflicts > 0)
                        parts.Add(string.Format("{0} edited in both", conflicts));
                    if (shared > 0)
                        parts.Add(string.Format("{0} also in another project", shared));
                    return string.Join(", ", parts);
                }
            }
            public string StatusTip => NoteTip ?? (IsProject ? "Ticks or unticks everything in this project" : "Ticks or unticks everything in this folder");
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
            public string ExpanderText => Children.Count == 0 ? "" : isExpanded ? "▾" : "▸";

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
                if (row.Rivals.Count > 0 && row.CanImport)
                    shared++;
                IsWarning = conflicts > 0 || shared > 0 || Note != null;
            }

            public IEnumerable<Row> Rows => Children.SelectMany(c => c is FolderRow f ? f.Rows : new[] { (Row)c });
        }

        public IEnumerable<ProjectImport.Item> Chosen(ProjectImport import) => rows.Where(r => r.IsChecked == true && r.Item.Owner == import).Select(r => r.Item);
        public bool MakeBackup => backupCheckBox.IsChecked == true;

        internal static string ProjectName(ProjectImport import) => import.IsMod ? import.DisplayName : System.IO.Path.GetFileNameWithoutExtension(import.FilePath);

        private readonly List<Row> rows = new List<Row>();
        private readonly List<Node> roots = new List<Node>();
        private readonly int conflicts;
        private string filter = "";
        private bool bulk;
        private readonly bool several;
        private GridViewColumn sortColumn;
        private bool sortDescending;
        private readonly List<FolderRow> leftOutRows = new List<FolderRow>();
        private GridViewColumn fileSortColumn;
        private bool filesAscending;

        // leftOut: projects that can't be imported, with the reason, shown at the bottom of the list
        // blocked: those of leftOut whose creator turned off importing
        // folderNote: for Import Folder, says whether subfolders were taken and where that is set
        public ImportProjectWindow(IList<ProjectImport> imports, IList<KeyValuePair<string, string>> leftOut, bool canBackup, string backupText, string backupTip, string folderNote = null, ICollection<string> blocked = null)
        {
            InitializeComponent();

            if (folderNote != null)
            {
                folderText.Text = folderNote;
                folderText.Visibility = Visibility.Visible;
            }

            ProjectImport.FindShared(imports);
            several = imports.Count + leftOut.Count > 1;
            for (int i = 0; i < imports.Count; i++)
                BuildTree(imports[i], i, several);
            if (several)
            {
                for (int i = 0; i < imports.Count; i++)
                    roots[i].Priority = imports.Count - i;
            }
            LinkRivals();
            foreach (KeyValuePair<string, string> project in leftOut)
            {
                bool off = blocked != null && blocked.Contains(project.Key);
                leftOutRows.Add(new FolderRow(project.Key, System.IO.Path.GetFileNameWithoutExtension(project.Key)) { Owner = this, IsProject = true, IsExpanded = false, Note = off ? "Import turned off by its creator" : project.Value, NoteTip = project.Value, IsWarning = true, IsBlocked = off });
            }
            roots.AddRange(leftOutRows);

            foreach (Row row in rows)
                row.PropertyChanged += (s, e) => { if (!bulk && e.PropertyName == nameof(Row.IsChecked)) UpdateCounts(); };
            Refresh();

            conflicts = rows.Count(r => r.IsConflict);
            if (imports.Count == 0)
            {
                headerText.Text = leftOut.Count == 1 ? string.Format("{0} can't be imported", System.IO.Path.GetFileName(leftOut[0].Key)) : string.Format("None of these {0} can be imported", Kind(leftOut.Select(p => p.Key), false));
                infoText.Text = (leftOut.Count == 1 ? "Its creator turned off importing for this mod, so this Editor never imports or opens it." : "The status says why.") + " Your project has not been changed.";
                tickAllButton.IsEnabled = untickAllButton.IsEnabled = false;
                backupCheckBox.Visibility = countText.Visibility = Visibility.Collapsed;
                cancelButton.Content = "Close";
            }
            else if (!several)
            {
                ProjectImport import = imports[0];
                headerText.Text = string.Format("Pick what to bring over from {0}", import.DisplayName);
                if (import.IsMod)
                    infoText.Text = string.Format("{0} is a mod{1}. Its edits come in as edits to your project, so you can change them and export your own mod. Mod details are not imported, only edits. Nothing changes until you press Import, and the project file is only changed when you save.",
                        string.IsNullOrEmpty(import.ModTitle) ? import.DisplayName : import.ModTitle, string.IsNullOrEmpty(import.ModAuthor) ? "" : " by " + import.ModAuthor);
                else
                    infoText.Text = string.Format("{0} saved by {1} (project format {2}). Mod details and the project's title are not imported, only edits. Nothing changes until you press Import, and the project file is only changed when you save.",
                    import.DisplayName, import.SavedBy, import.FormatVersion);
            }
            else
            {
                headerText.Text = imports.Count == 1 ? string.Format("Pick what to bring over from {0}", imports[0].DisplayName) : string.Format("Pick what to bring over from {0} {1}", imports.Count, Kind(imports.Select(i => i.FilePath), false));
                infoText.Text = "Each one has its own folder in the list, numbered by Priority: when files edit the same asset, the lowest number wins. Mod details and titles are not imported, only edits. Nothing changes until you press Import, and your project file is only changed when you save.";
                if (leftOut.Count > 0)
                    infoText.Text += string.Format(" {0} can't be imported and {1} listed at the bottom with the reason.", leftOut.Count + " " + Kind(leftOut.Select(p => p.Key), leftOut.Count == 1), leftOut.Count == 1 ? "is" : "are");
            }

            // converting is always on, so say what to do if a converted project comes over wrong
            List<ProjectImport> early = imports.Where(i => i.IsEarlyProject).ToList();
            if (early.Count > 0)
            {
                earlyText.Text = string.Format("{0} {1} saved by an early Frosty Editor and {2} converted as {3} read. If anything comes over wrong, open {4} on its own in the Editor, save {5}, and import the saved copy instead.",
                    early.Count == 1 ? early[0].DisplayName : string.Join(", ", early.Take(5).Select(i => i.DisplayName)) + (early.Count > 5 ? string.Format(" and {0} more", early.Count - 5) : ""),
                    early.Count == 1 ? "was" : "were", early.Count == 1 ? "is" : "are", early.Count == 1 ? "it is" : "they are",
                    early.Count == 1 ? "that project" : "each one", early.Count == 1 ? "it" : "it");
                earlyText.Visibility = Visibility.Visible;
            }

            // [Editor fix] clashes are only explained when the list has some, in the same yellow as their rows
            int shared = rows.Where(r => r.Rivals.Count > 0).Select(r => r.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            List<string> clashes = new List<string>();
            if (shared > 0)
                clashes.Add(string.Format("{0} edited by more than one of these files. Only one copy can be used: the copy from the file with the lowest Priority number starts ticked, and ticking another copy uses that one instead. Sorting the list doesn't change which copy is used.",
                    shared == 1 ? "1 asset is" : shared + " assets are"));
            if (conflicts > 0)
                clashes.Add(string.Format("{0} also edited in your project and {1} your edits unless you tick {2}.",
                    conflicts == 1 ? "1 asset is" : conflicts + " assets are", conflicts == 1 ? "keeps" : "keep", conflicts == 1 ? "it" : "them"));
            if (clashes.Count > 0)
            {
                clashText.Text = string.Join(" ", clashes);
                clashText.Visibility = Visibility.Visible;
            }

            overwriteCheckBox.Content = conflicts == 1
                ? "Replace my edits with the imported ones (1 asset is edited in both projects)"
                : string.Format("Replace my edits with the imported ones ({0} assets are edited in both projects)", conflicts);
            overwriteCheckBox.Visibility = conflicts > 0 ? Visibility.Visible : Visibility.Collapsed;

            backupCheckBox.IsEnabled = canBackup;
            backupCheckBox.IsChecked = canBackup && Config.Get("ImportProjectBackup", true);
            backupCheckBox.Content = backupText;
            backupCheckBox.ToolTip = backupTip;

            // the file order column only means something with several files
            if (!several || imports.Count == 0)
            {
                ((GridView)itemList.View).Columns.Remove(orderColumn);
                ((GridView)itemList.View).Columns.Remove(priorityColumn);
            }

            string[] widths = Config.Get("ImportColumnWidths", "").Split(',');
            GridViewColumn[] sized = SizedColumns;
            for (int i = 0; i < sized.Length && i < widths.Length; i++)
            {
                if (double.TryParse(widths[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double width) && width >= 30)
                    sized[i].Width = width;
            }
            manualWidths = sized.Select(c => c.Width).ToArray();
            fitColumnsCheckBox.IsChecked = Config.Get("ImportFitColumns", false);
            if (fitColumnsCheckBox.IsChecked == true)
                FitColumns();

            UpdateCounts();
        }

        // [Editor fix] widths set by hand are kept while Fit Columns is on, and come back when it is turned off
        private double[] manualWidths;
        private GridViewColumn[] SizedColumns => new[] { assetColumn, typeColumn, statusColumn, priorityColumn, orderColumn };

        private void fitColumnsCheckBox_Click(object sender, RoutedEventArgs e)
        {
            GridViewColumn[] sized = SizedColumns;
            if (fitColumnsCheckBox.IsChecked == true)
            {
                manualWidths = sized.Select(c => c.Width).ToArray();
                FitColumns();
            }
            else
            {
                for (int i = 0; i < sized.Length && i < manualWidths.Length; i++)
                    sized[i].Width = manualWidths[i];
            }
        }

        // sized to every row, folded ones too, so opening a folder doesn't make the columns jump
        private void FitColumns()
        {
            Typeface normal = new Typeface(itemList.FontFamily, itemList.FontStyle, FontWeights.Normal, itemList.FontStretch);
            Typeface bold = new Typeface(itemList.FontFamily, itemList.FontStyle, FontWeights.Bold, itemList.FontStretch);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            double Measure(string text, Typeface face) => string.IsNullOrEmpty(text) ? 0
                : new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, itemList.FontSize, Brushes.Black, dpi).WidthIncludingTrailingWhitespace;

            Typeface header = new Typeface(itemList.FontFamily, itemList.FontStyle, FontWeights.SemiBold, itemList.FontStretch);
            double asset = 0, type = 0, status = 0, priority = Measure("Priority ▼", header);
            void Visit(Node node)
            {
                bool folder = node is FolderRow;
                priority = Math.Max(priority, Measure(node.PriorityText, normal) + 8);
                asset = Math.Max(asset, node.Indent.Left + 14 + 24 + Measure(node.Label, folder ? bold : normal));
                type = Math.Max(type, Measure(node is Row r ? r.Type : ((FolderRow)node).Type, normal));
                status = Math.Max(status, Measure(node is Row s ? s.StatusText : ((FolderRow)node).StatusText, normal) + (node.CanFixHair ? Measure("Show on All Mesh Quality", normal) + 30 : 0));
                if (node is FolderRow f)
                {
                    foreach (Node child in f.Children)
                        Visit(child);
                }
            }
            foreach (Node node in roots)
                Visit(node);

            // room for the cell padding and the header's sort arrow
            assetColumn.Width = Math.Min(Math.Max(asset + 24, 120), 1200);
            typeColumn.Width = Math.Min(Math.Max(type + 24, 80), 400);
            statusColumn.Width = Math.Min(Math.Max(status + 24, 80), 500);
            priorityColumn.Width = priority + 24;
            orderColumn.Width = Math.Max(Measure("A-Z ▲", header), Measure("Z-A ▼", header)) + 24;
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (fitColumnsCheckBox.IsChecked != true)
                manualWidths = SizedColumns.Select(c => c.Width).ToArray();
            Config.Add("ImportColumnWidths", string.Join(",", manualWidths.Select(w => w.ToString("0", System.Globalization.CultureInfo.InvariantCulture))));
            Config.Add("ImportFitColumns", fitColumnsCheckBox.IsChecked == true);
            Config.Save();
        }

        // "projects", "mods" or "files" for a mix of both
        private static string Kind(IEnumerable<string> paths, bool one)
        {
            int mods = paths.Count(ProjectImport.IsModFile);
            string kind = mods == 0 ? "project" : mods == paths.Count() ? "mod" : "file";
            return one ? kind : kind + "s";
        }

        // with several projects each one is a folder at the top, otherwise its folders are
        private void BuildTree(ProjectImport import, int index, bool asProject)
        {
            Dictionary<string, FolderRow> folders = new Dictionary<string, FolderRow>(StringComparer.OrdinalIgnoreCase);
            FolderRow top = new FolderRow(import.FilePath, ProjectName(import)) { Owner = this, IsProject = true };
            if (import.IsMod)
            {
                top.TypeNote = ", mod";
                top.NoteTip = string.Format("{0}{1}, made by {2}. Ticks or unticks everything in this mod", string.IsNullOrEmpty(import.ModTitle) ? import.DisplayName : import.ModTitle,
                    string.IsNullOrEmpty(import.ModAuthor) ? "" : " by " + import.ModAuthor, import.SavedBy);
                if (import.LeftOut.Count > 0)
                {
                    top.Note = import.LeftOut.Count == 1 ? "1 edit left out, see the log" : string.Format("{0} edits left out, see the log", import.LeftOut.Count);
                    top.NoteTip = "A project can't hold these, so they are left out:\n" + string.Join("\n", import.LeftOut.Take(15)) + (import.LeftOut.Count > 15 ? "\n..." : "");
                }
            }
            else if (import.Warning != null)
            {
                top.Note = "Older format: legacy files left out";
                top.NoteTip = import.Warning;
            }
            else if (import.IsEarlyProject)
            {
                top.TypeNote = ", converted";
                top.Note = "Converted from an early Editor";
                top.NoteTip = string.Format("Saved by {0} (project format {1}). It is converted as it is read, the file itself is not changed. If anything comes over wrong, open it on its own, save it, and import the saved copy instead", import.SavedBy, import.FormatVersion);
            }
            else
            {
                top.NoteTip = string.Format("Saved by {0} (project format {1}). Ticks or unticks everything in this project", import.SavedBy, import.FormatVersion);
            }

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

            List<Row> added = new List<Row>();
            foreach (ProjectImport.Item item in import.Items)
            {
                // plugin edits and chunks have no folder
                int slash = item.Status == ProjectImport.ItemStatus.Plugin ? -1 : item.Name.LastIndexOf('/');
                FolderRow folder = GetFolder(slash < 0 ? "" : item.Name.Substring(0, slash));
                Row row = new Row(item, item.Name.Substring(slash + 1), index);
                folder.Children.Add(row);
                added.Add(row);
            }
            rows.AddRange(added);

            List<Node> children = top.Children
                .Select(node => Compact(node, asProject ? top : null, asProject ? 1 : 0))
                .OrderBy(c => c.IsFolder ? 0 : 1)
                .ThenBy(c => c.Label, StringComparer.OrdinalIgnoreCase)
                .ToList();
            top.Children.Clear();
            top.Children.AddRange(children);

            if (asProject)
                roots.Add(top);
            else
                roots.AddRange(children);
        }

        private void LinkRivals()
        {
            Dictionary<ProjectImport.Item, Row> byItem = rows.ToDictionary(r => r.Item);
            foreach (Row row in rows)
                row.Rivals.AddRange(row.Item.SharedWith.Select(i => byItem[i]));
            foreach (Row row in rows)
                row.SetStart();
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

        // [Editor fix] a column header sorts by that column, again to reverse. Projects keep their order, as it decides which one wins
        private void itemList_HeaderClick(object sender, RoutedEventArgs e)
        {
            if (!(e.OriginalSource is GridViewColumnHeader header) || header.Column == null)
                return;

            // [Editor fix] puts the files themselves in name or priority order; which copy of a shared asset is used stays as ticked
            if (header.Column == orderColumn || header.Column == priorityColumn)
            {
                filesAscending = header.Column != fileSortColumn || !filesAscending;
                fileSortColumn = header.Column;
                bool byName = fileSortColumn == orderColumn;
                orderColumn.Header = !byName ? "A-Z" : filesAscending ? "A-Z ▲" : "Z-A ▼";
                priorityColumn.Header = byName ? "Priority" : filesAscending ? "Priority ▲" : "Priority ▼";
                List<Node> files = (byName ? roots.Except(leftOutRows).OrderBy(n => n.Label, StringComparer.OrdinalIgnoreCase) : roots.Except(leftOutRows).OrderBy(n => n.Priority)).ToList();
                if (!filesAscending)
                    files.Reverse();
                roots.Clear();
                roots.AddRange(files);
                roots.AddRange(leftOutRows);
                Refresh();
                return;
            }

            sortDescending = header.Column == sortColumn && !sortDescending;
            sortColumn = header.Column;
            foreach (GridViewColumn column in new[] { assetColumn, typeColumn, statusColumn })
            {
                string title = column == assetColumn ? "Asset" : column == typeColumn ? "Type" : "Status";
                column.Header = column == sortColumn ? title + (sortDescending ? " ▼" : " ▲") : title;
            }

            if (several)
            {
                foreach (FolderRow project in roots.OfType<FolderRow>())
                    SortChildren(project.Children);
            }
            else
            {
                SortChildren(roots);
            }
            Refresh();
        }

        // folders stay above assets, sorted by name; assets by the sort column, then by name
        private void SortChildren(List<Node> nodes)
        {
            Func<Row, string> key = sortColumn == typeColumn ? r => r.Type : sortColumn == statusColumn ? r => r.StatusText : (Func<Row, string>)(r => r.Label);
            IEnumerable<FolderRow> folders = nodes.OfType<FolderRow>().OrderBy(f => f.Label, StringComparer.OrdinalIgnoreCase);
            if (sortDescending && sortColumn == assetColumn)
                folders = folders.Reverse();
            IOrderedEnumerable<Row> assets = sortDescending
                ? nodes.OfType<Row>().OrderByDescending(key, StringComparer.OrdinalIgnoreCase)
                : nodes.OfType<Row>().OrderBy(key, StringComparer.OrdinalIgnoreCase);
            List<Node> sorted = folders.Cast<Node>().Concat(assets.ThenBy(r => r.Label, StringComparer.OrdinalIgnoreCase)).ToList();

            nodes.Clear();
            nodes.AddRange(sorted);
            foreach (FolderRow folder in sorted.OfType<FolderRow>())
                SortChildren(folder.Children);
        }

        private bool Matches(Row row) => filter == "" || row.FullName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
            || row.ProjectName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

        // the visible rows: open folders, and with a filter only what matches and the folders above it
        private void Refresh()
        {
            List<Node> list = new List<Node>();
            void Add(Node node)
            {
                if (node is FolderRow folder)
                {
                    if (filter != "" && !folder.Rows.Any(Matches) && folder.Label.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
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

            // [Editor fix] swapped in whole: adding thousands of rows one by one froze the window
            itemList.ItemsSource = list;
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
