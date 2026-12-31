using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Windows;
using FrostySdk.Managers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using FrostySdk.Managers.Entries;
using System.Windows.Input;

namespace ReferencesPlugin
{
    // [Fork] the rows of the Unreal layout: a heading, or an asset under it
    public class ReferenceRow
    {
        public EbxAssetEntry Entry { get; set; }
        public string Title { get; set; }
        public string Icon { get; set; }
        public int Count { get; set; }
        public bool IsOpen { get; set; }
        public bool IsHeading => Title != null;
    }

    [TemplatePart(Name = PART_RefExplorerToTextBlock, Type = typeof(TextBlock))]
    [TemplatePart(Name = PART_RefExplorerFromTextBlock, Type = typeof(TextBlock))]
    [TemplatePart(Name = PART_RefExplorerToListView, Type = typeof(FrostyAssetListView))]
    [TemplatePart(Name = PART_RefExplorerFromListView, Type = typeof(FrostyAssetListView))]
    public class ReferenceTabItem : FrostyTabItem
    {
        private const string PART_RefExplorerToTextBlock = "PART_RefExplorerToTextBlock";
        private const string PART_RefExplorerFromTextBlock = "PART_RefExplorerFromTextBlock";
        private const string PART_RefExplorerToListView = "PART_RefExplorerToListView";
        private const string PART_RefExplorerFromListView = "PART_RefExplorerFromListView";
        private const string PART_RefExplorerToOpenItem = "PART_RefExplorerToOpenItem";
        private const string PART_RefExplorerFromOpenItem = "PART_RefExplorerFromOpenItem";

        private const string PART_RefExplorerToFindItem = "PART_RefExplorerToFindItem";
        private const string PART_RefExplorerFromFindItem = "PART_RefExplorerFromFindItem";

        private FrostyAssetListView refExplorerToList;
        private FrostyAssetListView refExplorerFromList;
        private TextBlock refExplorerToText;
        private TextBlock refExplorerFromText;
        private MenuItem refExplorerToOpenItem;
        private MenuItem refExplorerFromOpenItem;

        private MenuItem refExplorerToFindItem;
        private MenuItem refExplorerFromFindItem;

        #region -- Unreal layout --
        public static readonly DependencyProperty EntryProperty = DependencyProperty.Register("Entry", typeof(EbxAssetEntry), typeof(ReferenceTabItem), new FrameworkPropertyMetadata(null));
        public EbxAssetEntry Entry
        {
            get => (EbxAssetEntry)GetValue(EntryProperty);
            set => SetValue(EntryProperty, value);
        }

        public static readonly DependencyProperty RowsProperty = DependencyProperty.Register("Rows", typeof(IList<ReferenceRow>), typeof(ReferenceTabItem), new FrameworkPropertyMetadata(null));
        public IList<ReferenceRow> Rows
        {
            get => (IList<ReferenceRow>)GetValue(RowsProperty);
            set => SetValue(RowsProperty, value);
        }

        public static readonly DependencyProperty PickedRowProperty = DependencyProperty.Register("PickedRow", typeof(ReferenceRow), typeof(ReferenceTabItem), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
        public ReferenceRow PickedRow
        {
            get => (ReferenceRow)GetValue(PickedRowProperty);
            set => SetValue(PickedRowProperty, value);
        }

        public static readonly DependencyProperty RowFilterProperty = DependencyProperty.Register("RowFilter", typeof(string), typeof(ReferenceTabItem), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (o, e) => ((ReferenceTabItem)o).FillRows()));
        public string RowFilter
        {
            get => (string)GetValue(RowFilterProperty);
            set => SetValue(RowFilterProperty, value);
        }

        public ICommand OpenCommand { get; }
        public ICommand NewTabCommand { get; }
        public ICommand FindCommand { get; }
        public ICommand FoldCommand { get; }

        private List<EbxAssetEntry> uses = new List<EbxAssetEntry>();
        private List<EbxAssetEntry> usedBy = new List<EbxAssetEntry>();
        private bool usesFolded;
        private bool usedByFolded;

        private void FillRows()
        {
            string filter = RowFilter?.Trim() ?? "";
            List<ReferenceRow> rows = new List<ReferenceRow>();
            if (Entry != null)
            {
                AddRows(rows, "Uses", "arrow-right", uses, usesFolded, filter);
                AddRows(rows, "Used by", "arrow-left", usedBy, usedByFolded, filter);
            }
            Rows = rows;
        }

        private static void AddRows(List<ReferenceRow> rows, string title, string icon, List<EbxAssetEntry> entries, bool isFolded, string filter)
        {
            List<EbxAssetEntry> shown = entries.Where(entry => entry.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(entry => entry.Filename, StringComparer.OrdinalIgnoreCase).ToList();
            rows.Add(new ReferenceRow { Title = title, Icon = icon, Count = shown.Count, IsOpen = !isFolded });
            if (!isFolded)
                rows.AddRange(shown.Select(entry => new ReferenceRow { Entry = entry }));
        }

        private void Fold(ReferenceRow row)
        {
            if (row == null)
                return;
            if (row.Title == "Uses")
                usesFolded = !usesFolded;
            else
                usedByFolded = !usedByFolded;
            FillRows();
        }
        #endregion

        static ReferenceTabItem()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(ReferenceTabItem), new FrameworkPropertyMetadata(typeof(ReferenceTabItem)));
        }

        public ReferenceTabItem()
        {
            OpenCommand = new RelayCommand(o =>
            {
                if (PickedRow?.Entry != null)
                    App.EditorWindow.OpenAsset(PickedRow.Entry);
            });
            NewTabCommand = new RelayCommand(o => OpenInNewTab(PickedRow), o => EditorOptionsData.GetPreviewTab());
            FindCommand = new RelayCommand(o =>
            {
                if (PickedRow?.Entry != null)
                    App.EditorWindow.DataExplorer.SelectAsset(PickedRow.Entry);
            });
            FoldCommand = new RelayCommand(o => Fold(o as ReferenceRow));
            EditorLinks.ShownAssetChanged += () =>
            {
                if (refExplorerToList != null)
                    RefreshReferences(EditorLinks.ShownAsset);
            };
        }

        private static void OpenInNewTab(ReferenceRow row)
        {
            if (row?.Entry != null)
                EditorLinks.OpenInNewTab(row.Entry);
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            ViewList.OnMiddleClick(GetTemplateChild("rows") as ListBox, row => OpenInNewTab((ReferenceRow)row));

            // Bind References Asset List View Elements
            refExplorerToList = GetTemplateChild(PART_RefExplorerToListView) as FrostyAssetListView;
            refExplorerFromList = GetTemplateChild(PART_RefExplorerFromListView) as FrostyAssetListView;

            // Bind References Textblock Elements
            refExplorerToText = GetTemplateChild(PART_RefExplorerToTextBlock) as TextBlock;
            refExplorerFromText = GetTemplateChild(PART_RefExplorerFromTextBlock) as TextBlock;

            // Bind Open Asset Elements
            refExplorerToOpenItem = GetTemplateChild(PART_RefExplorerToOpenItem) as MenuItem;
            refExplorerFromOpenItem = GetTemplateChild(PART_RefExplorerFromOpenItem) as MenuItem;

            // Bind Find Asset Elements
            refExplorerToFindItem = GetTemplateChild(PART_RefExplorerToFindItem) as MenuItem;
            refExplorerFromFindItem = GetTemplateChild(PART_RefExplorerFromFindItem) as MenuItem;

            // Double Click Asset to Open
            refExplorerToList.SelectedAssetDoubleClick += ReferenceExplorerList_SelectedAssetDoubleClick;
            refExplorerFromList.SelectedAssetDoubleClick += ReferenceExplorerList_SelectedAssetDoubleClick;

            // Open Asset
            refExplorerToOpenItem.Click += contextMenuRefExplorerToOpen_Click;
            refExplorerFromOpenItem.Click += contextMenuRefExplorerFromOpen_Click;

            // Find Item in Data Explorer
            refExplorerToFindItem.Click += contextMenuRefExplorerToFind_Click;
            refExplorerFromFindItem.Click += contextMenuRefExplorerFromFind_Click;

            Loaded += ReferenceTabItem_Loaded;

            App.EditorWindow.DataExplorer.SelectionChanged += dataExplorer_SelectionChanged;

            // a panel that starts hidden gets its template after Loaded
            if (IsLoaded)
                RefreshReferences(EditorLinks.ShownAsset);
        }

        private void ReferenceTabItem_Loaded(object sender, RoutedEventArgs e)
        {
            EbxAssetEntry selectedEntry = EditorLinks.ShownAsset;

            RefreshReferences(selectedEntry);
        }

        private void dataExplorer_SelectionChanged(object sender, RoutedEventArgs e)
        {
            EbxAssetEntry selectedEntry = EditorLinks.ShownAsset;

            RefreshReferences(selectedEntry);
        }

        private void ReferenceExplorerList_SelectedAssetDoubleClick(object sender, RoutedEventArgs e)
        {
            EbxAssetEntry entry = (sender as FrostyAssetListView).SelectedItem as EbxAssetEntry;
            if (entry == null)
                return;

            App.EditorWindow.OpenAsset(entry);
        }

        private void contextMenuRefExplorerToOpen_Click(object sender, RoutedEventArgs e)
        {
            if (refExplorerToList.SelectedItem == null)
                return;
            App.EditorWindow.OpenAsset(refExplorerToList.SelectedItem);
        }

        private void contextMenuRefExplorerFromOpen_Click(object sender, RoutedEventArgs e)
        {
            if (refExplorerFromList.SelectedItem == null)
                return;
            App.EditorWindow.OpenAsset(refExplorerFromList.SelectedItem);
        }

        private void contextMenuRefExplorerToFind_Click(object sender, RoutedEventArgs e)
        {
            if (refExplorerToList.SelectedItem == null)
                return;
            App.EditorWindow.DataExplorer.SelectAsset(refExplorerToList.SelectedItem);
        }

        private void contextMenuRefExplorerFromFind_Click(object sender, RoutedEventArgs e)
        {
            if (refExplorerFromList.SelectedItem == null)
                return;
            App.EditorWindow.DataExplorer.SelectAsset(refExplorerFromList.SelectedItem);
        }

        private void RefreshReferences(EbxAssetEntry entry)
        {
            //if (!ReferencesTabItem.IsSelected)
            //    return;

            if (entry == null)
            {
                refExplorerFromText.Text = "";
                refExplorerToText.Text = "No asset selected";
                refExplorerFromList.ItemsSource = null;
                refExplorerToList.ItemsSource = null;
                Entry = null;
                FillRows();
                return;
            }

            refExplorerFromText.Text = "References from " + entry.Filename;
            refExplorerToText.Text = "References to " + entry.Filename;

            List<EbxAssetEntry> refToItems = new List<EbxAssetEntry>();
            List<EbxAssetEntry> refFromItems = new List<EbxAssetEntry>();

            foreach (EbxAssetEntry subEntry in App.AssetManager.EnumerateEbx())
            {
                if (subEntry.ContainsDependency(entry.Guid))
                    refToItems.Add(subEntry);
            }
            foreach (Guid guid in entry.EnumerateDependencies())
                refFromItems.Add(App.AssetManager.GetEbxEntry(guid));

            refExplorerToList.ItemsSource = refToItems;
            refExplorerFromList.ItemsSource = refFromItems;

            uses = refFromItems.Where(item => item != null).Distinct().ToList();
            usedBy = refToItems;
            Entry = entry;
            FillRows();
        }
    }
}
