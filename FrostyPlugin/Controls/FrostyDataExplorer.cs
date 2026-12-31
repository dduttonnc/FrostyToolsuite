using FrostySdk.Managers;
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Frosty.Controls;
using Frosty.Core.Bookmarks;
using System.Linq;
using Frosty.Hash;
using Frosty.Core.Commands;
using System.Windows.Data;
using FrostySdk.Managers.Entries;
using System.Runtime.CompilerServices;

namespace Frosty.Core.Controls
{
    public class PlainView : ViewBase
    {

        public static readonly DependencyProperty ItemContainerStyleProperty = ItemsControl.ItemContainerStyleProperty.AddOwner(typeof(PlainView));
        public Style ItemContainerStyle
        {
            get => (Style)GetValue(ItemContainerStyleProperty);
            set => SetValue(ItemContainerStyleProperty, value);
        }

        public static readonly DependencyProperty ItemTemplateProperty = ItemsControl.ItemTemplateProperty.AddOwner(typeof(PlainView));
        public DataTemplate ItemTemplate
        {
            get => (DataTemplate)GetValue(ItemTemplateProperty);
            set => SetValue(ItemTemplateProperty, value);
        }

        public static readonly DependencyProperty ItemWidthProperty = WrapPanel.ItemWidthProperty.AddOwner(typeof(PlainView));
        public double ItemWidth
        {
            get => (double)GetValue(ItemWidthProperty);
            set => SetValue(ItemWidthProperty, value);
        }


        public static readonly DependencyProperty ItemHeightProperty = WrapPanel.ItemHeightProperty.AddOwner(typeof(PlainView));
        public double ItemHeight
        {
            get => (double)GetValue(ItemHeightProperty);
            set => SetValue(ItemHeightProperty, value);
        }


        //protected override object DefaultStyleKey
        //{
        //    get
        //    {
        //        return new ComponentResourceKey(typeof(PlainView), "PlainViewDefaultStyle");
        //    }
        //}
    }

    public class AssetPath : INotifyPropertyChanged
    {
        private static readonly ImageSource ClosedImage = new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyEditor;component/Images/CloseFolder.png") as ImageSource;
        private static readonly ImageSource OpenImage = new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyEditor;component/Images/OpenFolder.png") as ImageSource;

        public string DisplayName => PathName.Trim('!');
        public string PathName { get; private set; }
        public string FullPath { get; }
        public AssetPath Parent { get; }
        public List<AssetPath> Children { get; private set; } = new List<AssetPath>();
        public bool IsSelected {
            get => selected;
            set {
                selected = value;
                OnPropertyChanged();
            }
        }
        private bool selected;
        public bool IsRoot { get; }

        public bool IsExpanded 
        { 
            get => expanded && Children.Count != 0;
            set {
                expanded = value;
                OnPropertyChanged();
            }
        }
        private bool expanded;

        public List<AssetEntry> Entries { get; set; } = new List<AssetEntry>();

        public AssetPath Clone;

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public AssetPath(string inName, string path, AssetPath inParent, bool bInRoot = false)
        {
            PathName = inName;
            FullPath = path;
            IsRoot = bInRoot;
            Parent = inParent;
        }

        public AssetPath Copy(bool keepVisualState = false)
        {
            AssetPath path = (AssetPath)MemberwiseClone();
            path.Children = new List<AssetPath>();
            path.Entries = new List<AssetEntry>();
            path.count = -1;

            if (keepVisualState && Clone != null)
            {
                // The base object will never have expanded/selected set to true.
                // The clone object is displayed on the UI & bound to the treeview
                // so if we keep visual state, we need to take it from the previous clone.
                path.IsExpanded = Clone.IsExpanded;
                path.IsSelected = Clone.IsSelected;
            }

            Clone = path;

            return path;
        }

        public void UpdatePathName(string newName)
        {
            PathName = newName;
        }

        public AssetPath Search(Func<AssetEntry, bool> entryFilterFunction, bool keepVisualState = false)
        {
            // Recursively search the Children and Entries of each node.
            // Make a copy of the node so that the original data is never modified.
            // The copied nodes are then displayed on the UI.
            List<AssetPath> filteredChildNodes = null;
            List<AssetEntry> filteredEntries = null;


            // If the node has children, recursively call each child to filter
            if (Children != null && Children.Count > 0)
            {
                filteredChildNodes = Children
                    .Select(i => i.Search(entryFilterFunction, keepVisualState))
                    .Where(i => i != null).ToList();
            }

            if (Entries != null && Entries.Count > 0)
            {
                filteredEntries = Entries.Where(entry => entryFilterFunction(entry)).ToList();
            }

            // If any of this node's entries pass the filter, or if any child of this node's entries pass the filter,
            // then this node must pass the filter. Make a copy of this node and add all children & entries that passed the filter
            bool hasChildNodes = filteredChildNodes != null && filteredChildNodes.Any();
            bool hasEntries = filteredEntries != null && filteredEntries.Any();

            if (hasChildNodes || hasEntries)
            {
                AssetPath result = Copy(keepVisualState);

                if (hasChildNodes)
                    result.Children.AddRange(filteredChildNodes);

                if (hasEntries)
                    result.Entries.AddRange(filteredEntries);

                return result;
            }
            else
            {
                // If nothing passes the filter, return null to ensure it doesn't display
                return null;
            }
        }

        // with all folders below, counted once
        public int Count => count < 0 ? count = GetEntryCount() : count;
        private int count = -1;

        public int GetEntryCount()
        {
            return Entries.Count + Children.Aggregate(0, (acc, i) => acc + i.GetEntryCount());
        }
    }

    public class AssetDoubleClickedEventArgs : RoutedEventArgs
    {
        public AssetEntry SelectedAsset { get; private set; }

        public AssetDoubleClickedEventArgs(AssetEntry selectedAsset)
        {
            SelectedAsset = selectedAsset;
        }
    }

    [TemplatePart(Name = PART_ShowOnlyModifiedCheckBox, Type = typeof(CheckBox))]
    [TemplatePart(Name = PART_FilterTextBox, Type = typeof(TextBox))]
    [TemplatePart(Name = PART_AssetTreeView, Type = typeof(TreeView))]
    [TemplatePart(Name = PART_AssetListView, Type = typeof(ListView))]
    [TemplatePart(Name = PART_KeywordTextBox, Type = typeof(TextBox))]
    [TemplatePart(Name = PART_TypePickerButton, Type = typeof(Button))]
    [TemplatePart(Name = PART_TypePickerPopup, Type = typeof(Popup))]
    [TemplatePart(Name = PART_TypeSearchTextBox, Type = typeof(TextBox))]
    [TemplatePart(Name = PART_TypeList, Type = typeof(ListBox))]
    [TemplatePart(Name = PART_TypeClearButton, Type = typeof(Button))]
    [TemplatePart(Name = PART_TypeChips, Type = typeof(ItemsControl))]
    [TemplatePart(Name = PART_FilterHelpButton, Type = typeof(Button))]
    [TemplatePart(Name = PART_FilterHelpPopup, Type = typeof(Popup))]
    public partial class FrostyDataExplorer : Control
    {
        public string FilteredText { get => m_filterTextBox.Text; }

        public Func<AssetEntry, bool> EntryFilterFunction { get; set; } = null;

        // [Fork] narrows the list like a search does, so open folders stay open. Call RefreshAll after a change
        public Func<AssetEntry, bool> SearchFunction { get; set; } = null;

        private const string PART_ShowOnlyModifiedCheckBox = "PART_ShowOnlyModifiedCheckBox";
        private const string PART_FilterTextBox = "PART_FilterTextBox";
        private const string PART_AssetTreeView = "PART_AssetTreeView";
        private const string PART_AssetListView = "PART_AssetListView";
        private const string PART_KeywordTextBox = "PART_KeywordTextBox";
        private const string PART_TypePickerButton = "PART_TypePickerButton";
        private const string PART_TypePickerPopup = "PART_TypePickerPopup";
        private const string PART_TypeSearchTextBox = "PART_TypeSearchTextBox";
        private const string PART_TypeList = "PART_TypeList";
        private const string PART_TypeClearButton = "PART_TypeClearButton";
        private const string PART_TypeChips = "PART_TypeChips";
        private const string PART_FilterHelpButton = "PART_FilterHelpButton";
        private const string PART_FilterHelpPopup = "PART_FilterHelpPopup";

        private const string ExpandMatchesConfigKey = "DataExplorerExpandMatches";

        // [Fork] the tree builds every open row at once, so bigger results stay closed to keep the Editor responsive
        private const int ExpandMatchesRowBudget = 300;
        private const int ExpandAllRowBudget = 1000;

        private enum FilterCommandType
        {
            Contains,
            StartsWith,
            EndsWith,
            RegEx,
            Type,
            Id,
            Hash
        }

        private enum FilterCombineType
        {
            Or,
            And,
        }

        private struct FilterData
        {
            public string Text;
            public FilterCommandType Command;
            public FilterCombineType Combine;
            public bool Not;
            public System.Text.RegularExpressions.Regex Regex;
        }

        public class TypeChoice : INotifyPropertyChanged
        {
            public string Name { get; }
            public int Count { get; }
            // [Fork] has a button of its own in the Content Browser
            public bool IsQuick { get; set; }
            public string Label => Name + "  (" + Count + ")";

            public bool IsChecked
            {
                get => isChecked;
                set
                {
                    if (isChecked == value)
                        return;
                    isChecked = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
                    CheckedChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            private bool isChecked;

            public event PropertyChangedEventHandler PropertyChanged;
            public event EventHandler CheckedChanged;

            public TypeChoice(string name, int count)
            {
                Name = name;
                Count = count;
            }

            public void SetCheckedSilently(bool value)
            {
                isChecked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
            }
        }

        #region -- Properties --

        #region -- ItemsSource --
        public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(nameof(ItemsSource), typeof(IEnumerable), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(null, OnItemsSourceChanged));
        public IEnumerable ItemsSource
        {
            get => (IEnumerable)GetValue(ItemsSourceProperty);
            set => SetValue(ItemsSourceProperty, value);
        }
        private static void OnItemsSourceChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            FrostyDataExplorer ctrl = o as FrostyDataExplorer;
            ctrl.m_assetPathMapping.Clear();
            ctrl.m_autoExpandedPaths.Clear();
            ctrl.m_lastExpandSignature = null;
            ctrl.SelectedAsset = null;
            // [Editor fix] a row left highlighted would ignore the next click, so its asset could not be opened
            if (ctrl.m_assetListView != null)
                ctrl.m_assetListView.SelectedItem = null;
            ctrl.CreateAssetPathMapping();
            ctrl.UpdateTreeView();
            // the new tree is closed
            if (ctrl.IsBrowser && ctrl.ItemsSource != null && ctrl.browsed != null)
                ctrl.ShowInTree(ctrl.browsed);
        }
        #endregion

        #region -- ShowOnlyModified --
        public static readonly DependencyProperty ShowOnlyModifiedProperty = DependencyProperty.Register(nameof(ShowOnlyModified), typeof(bool), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(false, OnShowOnlyModifiedChanged));
        public bool ShowOnlyModified
        {
            get => (bool)GetValue(ShowOnlyModifiedProperty);
            set => SetValue(ShowOnlyModifiedProperty, value);
        }
        private static void OnShowOnlyModifiedChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            FrostyDataExplorer ctrl = o as FrostyDataExplorer;
            ctrl.UpdateTreeView();
        }
        #endregion

        #region -- ExpandMatches --
        public static readonly DependencyProperty ExpandMatchesProperty = DependencyProperty.Register(nameof(ExpandMatches), typeof(bool), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(true, OnExpandMatchesChanged));
        public bool ExpandMatches
        {
            get => (bool)GetValue(ExpandMatchesProperty);
            set => SetValue(ExpandMatchesProperty, value);
        }
        private static void OnExpandMatchesChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            FrostyDataExplorer ctrl = o as FrostyDataExplorer;
            try
            {
                if (Config.Current != null && Config.Get(ExpandMatchesConfigKey, true) != (bool)e.NewValue)
                {
                    Config.Add(ExpandMatchesConfigKey, (bool)e.NewValue);
                    Config.Save();
                }
            }
            catch (Exception)
            {
            }

            ctrl.m_lastExpandSignature = null;
            ctrl.UpdateTreeView();
        }
        private static bool ReadExpandMatchesConfig()
        {
            try
            {
                return Config.Current == null || Config.Get(ExpandMatchesConfigKey, true);
            }
            catch (Exception)
            {
                return true;
            }
        }
        #endregion

        #region -- TypeChoices --
        public static readonly DependencyProperty HasPickedTypesProperty = DependencyProperty.Register(nameof(HasPickedTypes), typeof(bool), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(false));
        public bool HasPickedTypes
        {
            get => (bool)GetValue(HasPickedTypesProperty);
            private set => SetValue(HasPickedTypesProperty, value);
        }

        public static readonly DependencyProperty ExpandLimitHitProperty = DependencyProperty.Register(nameof(ExpandLimitHit), typeof(bool), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(false));
        public bool ExpandLimitHit
        {
            get => (bool)GetValue(ExpandLimitHitProperty);
            private set => SetValue(ExpandLimitHitProperty, value);
        }

        public ICommand RemovePickedTypeCommand => new RelayCommand(o => RemovePickedType(o as TypeChoice));

        public static readonly DependencyProperty TypePickerLabelProperty = DependencyProperty.Register(nameof(TypePickerLabel), typeof(string), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata("Types"));
        public string TypePickerLabel
        {
            get => (string)GetValue(TypePickerLabelProperty);
            private set => SetValue(TypePickerLabelProperty, value);
        }
        #endregion

        #region -- MultiSelect --
        public static readonly DependencyProperty MultiSelectProperty = DependencyProperty.Register(nameof(MultiSelect), typeof(bool), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(null));
        public bool MultiSelect
        {
            get => (bool)GetValue(MultiSelectProperty);
            set => SetValue(MultiSelectProperty, value);
        }
        #endregion

        #region -- SelectedAsset --
        public static readonly DependencyProperty SelectedAssetProperty = DependencyProperty.Register(nameof(SelectedAsset), typeof(AssetEntry), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(null));
        public AssetEntry SelectedAsset
        {
            get => (AssetEntry)GetValue(SelectedAssetProperty);
            set => SetValue(SelectedAssetProperty, value);
        }
        #endregion

        #region -- SelectedAssets --
        public static readonly DependencyProperty SelectedAssetsProperty = DependencyProperty.Register(nameof(SelectedAssets), typeof(IList<AssetEntry>), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(null));
        public IList<AssetEntry> SelectedAssets
        {
            get => (IList<AssetEntry>)GetValue(SelectedAssetsProperty);
            set => SetValue(SelectedAssetsProperty, value);
        }
        #endregion

        #region -- AssetContextMenu --
        public static readonly DependencyProperty AssetContextMenuProperty = DependencyProperty.Register(nameof(AssetContextMenu), typeof(ContextMenu), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(null));
        public ContextMenu AssetContextMenu
        {
            get => (ContextMenu)GetValue(AssetContextMenuProperty);
            set => SetValue(AssetContextMenuProperty, value);
        }
        #endregion

        #region -- FolderContextMenu --
        // [Fork] right-click menu for the folders in the tree; right-clicking a folder selects it first
        public static readonly DependencyProperty FolderContextMenuProperty = DependencyProperty.Register(nameof(FolderContextMenu), typeof(ContextMenu), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(null));
        public ContextMenu FolderContextMenu
        {
            get => (ContextMenu)GetValue(FolderContextMenuProperty);
            set => SetValue(FolderContextMenuProperty, value);
        }
        #endregion

        #region -- ToolbarVisible --
        public static readonly DependencyProperty ToolbarVisibleProperty = DependencyProperty.Register(nameof(ToolbarVisible), typeof(bool), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(true));
        public bool ToolbarVisible
        {
            get => (bool)GetValue(ToolbarVisibleProperty);
            set => SetValue(ToolbarVisibleProperty, value);
        }
        #endregion

        #region -- AssetListVisible --
        public static readonly DependencyProperty AssetListVisibleProperty = DependencyProperty.Register(nameof(AssetListVisible), typeof(bool), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(true));
        public bool AssetListVisible
        {
            get => (bool)GetValue(AssetListVisibleProperty);
            set => SetValue(AssetListVisibleProperty, value);
        }
        #endregion

        #region -- BookmarkContext --
        public static readonly DependencyProperty BookmarkContextProperty = DependencyProperty.Register(nameof(BookmarkContext), typeof(string), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata("", OnBookmarkContextChanged));
        public string BookmarkContext
        {
            get => (string)GetValue(BookmarkContextProperty);
            set => SetValue(BookmarkContextProperty, value);
        }
        private static void OnBookmarkContextChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            FrostyDataExplorer ctrl = o as FrostyDataExplorer;
            ctrl.m_bookmarkContext = BookmarkDb.GetContext(e.NewValue as string);
        }
        #endregion

        #region -- InitialHeight --
        public static readonly DependencyProperty InitialHeightProperty = DependencyProperty.Register(nameof(InitialHeight), typeof(GridLength), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(new GridLength(1, GridUnitType.Star)));
        public GridLength InitialHeight
        {
            get => (GridLength)GetValue(InitialHeightProperty);
            set => SetValue(InitialHeightProperty, value);
        }
        #endregion

        #region -- SelectedPath --
        public static readonly DependencyProperty SelectedPathProperty = DependencyProperty.Register(nameof(SelectedPath), typeof(string), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(""));
        public string SelectedPath
        {
            get => (string)GetValue(SelectedPathProperty);
            set => SetValue(SelectedPathProperty, value);
        }
        #endregion

        #region -- TileTemplate --
        public static readonly DependencyProperty TileTemplateProperty = DependencyProperty.Register(nameof(TileTemplate), typeof(DataTemplate), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(null));
        public DataTemplate TileTemplate
        {
            get => (DataTemplate)GetValue(TileTemplateProperty);
            set => SetValue(TileTemplateProperty, value);
        }
        #endregion

        #region -- TileZoom --
        public static readonly DependencyProperty TileZoomProperty = DependencyProperty.Register(nameof(TileZoom), typeof(double), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(50.0, (o, e) => ((FrostyDataExplorer)o).KeepTileOptions()));
        public double TileZoom
        {
            get => (double)GetValue(TileZoomProperty);
            set => SetValue(TileZoomProperty, value);
        }
        #endregion

        #region -- GridView --
        public static readonly DependencyProperty GridViewProperty = DependencyProperty.Register(nameof(GridView), typeof(bool), typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(true, OnGridViewChanged));
        public bool GridView
        {
            get => (bool)GetValue(GridViewProperty);
            set => SetValue(GridViewProperty, value);
        }
        private static void OnGridViewChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            FrostyDataExplorer ctrl = o as FrostyDataExplorer;
            ctrl.setCount = 0;
            if (ctrl.m_assetListView != null)
                ctrl.UpdateViewType();
            ctrl.KeepTileOptions();
        }
        #endregion

        #endregion

        #region -- Commands --

        #region Double Clicked
        public static readonly DependencyProperty OnDoubleClickedCommandProperty = DependencyProperty.Register(nameof(OnDoubleClickedCommand), typeof(ICommand), typeof(FrostyDataExplorer), new UIPropertyMetadata(null));

        public ICommand OnDoubleClickedCommand
        {
            get => (ICommand)GetValue(OnDoubleClickedCommandProperty);
            set => SetValue(OnDoubleClickedCommandProperty, value);
        }

        public ItemDoubleClickCommand DoubleClickCommand => new ItemDoubleClickCommand(DoubleClickSelectedAsset);
        #endregion

        #region OnFindOpenedAsset

        public ICommand FindOpenedAssetCommand => new RelayCommand(FindOpenedAsset);
        public ICommand ExpandAllCommand => new RelayCommand(ExpandAll);
        public ICommand CollapseAllCommand => new RelayCommand(CollapseAll);

        #endregion

        #endregion
        
        public event EventHandler<RoutedEventArgs> SelectedAssetDoubleClick;
        public event EventHandler<RoutedEventArgs> SelectionChanged;
        
        private TextBox m_filterTextBox;
        private TextBox m_keywordTextBox;
        private Button m_typePickerButton;
        private Popup m_typePickerPopup;
        private TextBox m_typeSearchTextBox;
        private ListBox m_typeList;
        private Button m_filterHelpButton;
        private Popup m_filterHelpPopup;
        private int m_typePopupClosedAt;
        private int m_helpPopupClosedAt;
        private readonly List<TypeChoice> m_typeChoices = new List<TypeChoice>();
        private readonly System.Collections.ObjectModel.ObservableCollection<TypeChoice> m_pickedTypes = new System.Collections.ObjectModel.ObservableCollection<TypeChoice>();
        private readonly HashSet<string> m_appliedTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool m_syncingTypeChoices;
        private TreeView m_assetTreeView;
        private ListView m_assetListView;

        private GridViewColumnHeader m_lastSortHeader;
        private ListSortDirection m_lastSortDirection;

        private readonly Dictionary<string, AssetPath> m_assetPathMapping = new Dictionary<string, AssetPath>(StringComparer.OrdinalIgnoreCase);

        private AssetPath m_selectedPath;
        
        private readonly List<FilterData> m_filter = new List<FilterData>();
        private string m_prevFilterText = "";
        private string[] m_keywords = new string[0];
        private string m_prevKeywordText = "";
        private string m_lastExpandSignature = "";
        private readonly HashSet<string> m_autoExpandedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> m_matchedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private BookmarkContext m_bookmarkContext;

        private GridView m_detailView;
        private PlainView m_tileView;

        static FrostyDataExplorer()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostyDataExplorer), new FrameworkPropertyMetadata(typeof(FrostyDataExplorer)));
        }

        public FrostyDataExplorer()
        {
            SetCurrentValue(ExpandMatchesProperty, ReadExpandMatchesConfig());
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            // [Fork] the other layout of the Editor brings a new template, and the search stays
            string filterText = m_filterTextBox?.Text ?? "", keywordText = m_keywordTextBox?.Text ?? "";
            IsVisibleChanged -= FrostyDataExplorer_IsVisibleChanged;

            m_filterTextBox = GetTemplateChild(PART_FilterTextBox) as TextBox;
            m_assetTreeView = GetTemplateChild(PART_AssetTreeView) as TreeView;
            m_assetListView = GetTemplateChild(PART_AssetListView) as ListView;

            m_assetTreeView.SelectedItemChanged += assetTreeView_SelectedItemChanged;
            m_assetTreeView.PreviewMouseRightButtonDown += assetTreeView_PreviewMouseRightButtonDown;
            m_filterTextBox.KeyUp += FilterTextBox_KeyUp;
            m_filterTextBox.LostFocus += FilterTextBox_LostFocus;
            m_filterTextBox.TextChanged += FilterTextBox_TextChanged;
            m_assetListView.SelectionChanged += assetListView_SelectionChanged;
            m_assetListView.PreviewMouseWheel += AssetList_MouseWheel;
            m_assetListView.KeyDown += AssetList_KeyDown;
            ViewList.OnMiddleClick(m_assetListView, item => AssetMiddleClick?.Invoke((AssetEntry)item));
            IsVisibleChanged += FrostyDataExplorer_IsVisibleChanged;

            m_keywordTextBox = GetTemplateChild(PART_KeywordTextBox) as TextBox;
            if (m_keywordTextBox != null)
            {
                m_keywordTextBox.KeyUp += FilterTextBox_KeyUp;
                m_keywordTextBox.LostFocus += FilterTextBox_LostFocus;
                m_keywordTextBox.TextChanged += FilterTextBox_TextChanged;
            }
            // the Content Browser has one box for both
            m_filterTextBox.Text = m_keywordTextBox == null ? (filterText + " " + keywordText).Trim() : filterText;
            if (m_keywordTextBox != null)
                m_keywordTextBox.Text = keywordText;
            foreach (TextBox box in new[] { m_filterTextBox, m_keywordTextBox })
            {
                if (box is FrostyWatermarkTextBox clearable)
                    clearable.Cleared += (s, e) => ApplyFilterIfChanged();
            }

            m_typePickerButton = GetTemplateChild(PART_TypePickerButton) as Button;
            m_typePickerPopup = GetTemplateChild(PART_TypePickerPopup) as Popup;
            m_typeSearchTextBox = GetTemplateChild(PART_TypeSearchTextBox) as TextBox;
            m_typeList = GetTemplateChild(PART_TypeList) as ListBox;
            if (m_typePickerButton != null && m_typePickerPopup != null)
            {
                m_typePickerButton.Click += TypePickerButton_Click;
                m_typePickerPopup.Closed += TypePickerPopup_Closed;
            }
            if (m_typeSearchTextBox != null)
            {
                m_typeSearchTextBox.TextChanged += (s, e) => CollectionViewSource.GetDefaultView(m_typeChoices)?.Refresh();
                m_typeSearchTextBox.PreviewKeyDown += TypeSearchTextBox_PreviewKeyDown;
            }
            if (m_typeList != null)
            {
                ICollectionView typeView = CollectionViewSource.GetDefaultView(m_typeChoices);
                typeView.Filter = TypeChoiceVisible;
                m_typeList.ItemsSource = typeView;
                m_typeList.AddHandler(KeyDownEvent, new KeyEventHandler(TypeList_KeyDown), true);
            }
            if (GetTemplateChild(PART_TypeClearButton) is Button typeClearButton)
                typeClearButton.Click += TypeClearButton_Click;
            if (GetTemplateChild(PART_TypeChips) is ItemsControl typeChips)
                typeChips.ItemsSource = m_pickedTypes;

            m_filterHelpButton = GetTemplateChild(PART_FilterHelpButton) as Button;
            m_filterHelpPopup = GetTemplateChild(PART_FilterHelpPopup) as Popup;
            if (m_filterHelpButton != null && m_filterHelpPopup != null)
            {
                m_filterHelpButton.Click += FilterHelpButton_Click;
                m_filterHelpPopup.Closed += (s, e) => m_helpPopupClosedAt = Environment.TickCount;
            }

            m_detailView = new GridView();
            m_tileView = new PlainView {ItemTemplate = TileTemplate};
            UpdateViewType();

            m_detailView.Columns.Add(new GridViewColumn() { Header = new GridViewColumnHeader() { Content = "Name", Tag = "DisplayName" }, CellTemplate = FindResource("DisplayNameCellTemplate") as DataTemplate });
            m_detailView.Columns.Add(new GridViewColumn() { Header = new GridViewColumnHeader() { Content = "Type", Tag = "Type" }, CellTemplate = FindResource("TypeCellTemplate") as DataTemplate });

            Binding b = new Binding("TileZoom") {Source = this};

            BindingOperations.SetBinding(m_tileView, PlainView.ItemWidthProperty, b);
            BindingOperations.SetBinding(m_tileView, PlainView.ItemHeightProperty, b);

            if (GetTemplateChild("gridHelper3") != null)
                m_detailView.Columns.Add(new GridViewColumn() { Header = new GridViewColumnHeader() { Content = "Folder", Tag = "Path" }, CellTemplate = FindResource("PathCellTemplate") as DataTemplate });

            int i = 0;
            foreach (GridViewColumn column in m_detailView.Columns)
            {
                b = new Binding("ActualWidth") { ElementName = "gridHelper" + (i + 1) };
                BindingOperations.SetBinding(column, GridViewColumn.WidthProperty, b);

                GridViewColumnHeader header = column.Header as GridViewColumnHeader;
                header.Click += assetListViewColumn_Click;

                if (i == 0)
                {
                    column.HeaderTemplate = FindResource("assetListViewAscendingSorting") as DataTemplate;
                    m_lastSortHeader = header;
                    m_lastSortDirection = ListSortDirection.Ascending;
                }
                i++;
            }

            // default listView sort to name. The Content Browser sorts by itself, this way takes half a minute for all assets of Veilguard
            if (!IsBrowser)
                m_assetListView.Items.SortDescriptions.Add(new SortDescription("DisplayName", m_lastSortDirection));
            if (MultiSelect)
                m_assetListView.SelectionMode = SelectionMode.Extended;

            m_assetTreeView.Items.SortDescriptions.Add(new SortDescription("PathName", ListSortDirection.Ascending));
            isSettingUp = true;
            if (m_assetPathMapping.Count == 0 && ItemsSource != null)
            {
                CreateAssetPathMapping();
                UpdateTreeView();
            }
            else if (m_assetPathMapping.Count > 0)
            {
                ApplyFilterIfChanged();
                UpdateTreeView();
            }
            isSettingUp = false;
            if (IsBrowser)
                SetUpBrowser();

            if (IsVisible && m_bookmarkContext != null)
            {
                BookmarkDb.CurrentContext = m_bookmarkContext;
            }
        }

        public void FindOpenedAsset(object obj)
        {
            SelectAsset(App.EditorWindow.GetOpenedAssetEntry());
        }
        
        private void UpdateViewType()
        {
            if (GridView)
            {
                m_assetListView.ItemContainerStyle = FindResource("DetailViewItemContainerStyle") as Style;
                m_assetListView.View = m_detailView;
                m_assetListView.Style = FindResource(new ComponentResourceKey(typeof(FrostyPropertyGrid), "DetailViewDefaultStyle")) as Style;
            }
            else
            {
                m_assetListView.ItemContainerStyle = FindResource("TileViewItemContainerStyle") as Style;
                m_assetListView.View = m_tileView;
                m_assetListView.Style = FindResource(new ComponentResourceKey(typeof(FrostyPropertyGrid), "TileViewDefaultStyle")) as Style;
            }
        }

        private void FrostyDataExplorer_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible && m_bookmarkContext != null)
            {
                BookmarkDb.CurrentContext = m_bookmarkContext;
            }
        }

        // [Fork] the Unreal layout brings a closed list to the front
        public event EventHandler<AssetEntry> AssetSought;

        public void SelectAsset(AssetEntry entry)
        {
            if (entry != null)
                AssetSought?.Invoke(this, entry);

            if (m_assetTreeView == null)
            {
                SelectedAsset = entry;
                return;
            }

            if (entry == null)
            {
                SelectedAsset = null;
                m_assetListView.SelectedItem = null;
                return;
            }

            SetValue(ShowOnlyModifiedProperty, false);
            if (IsBrowser)
            {
                AsOneStop(() =>
                {
                    ClearFilter();
                    BrowseTo(entry);
                });
                return;
            }
            ClearFilter();

            AssetPath selectedPath = m_assetPathMapping["/" + entry.Path];
            if (selectedPath.FullPath != "")
            {
                string[] tmp = selectedPath.FullPath.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                string totalPath = "";
                TreeViewItem tvi = null;

                foreach (string tmpStr in tmp)
                {
                    totalPath += "/" + tmpStr;
                    AssetPath path = m_assetPathMapping[totalPath];

                    if (tvi != null)
                    {
                        tvi.IsExpanded = true;
                        tvi.IsSelected = true;
                        tvi.Items.Refresh();
                        tvi.UpdateLayout();
                        tvi.BringIntoView();
                    }

                    tvi = (tvi == null)
                        ? (TreeViewItem)m_assetTreeView.ItemContainerGenerator.ContainerFromItem(path?.Clone)
                        : (TreeViewItem)tvi.ItemContainerGenerator.ContainerFromItem(path?.Clone);
                }
                if (tvi != null)
                {
                    tvi.BringIntoView();
                    tvi.IsSelected = true;
                }
            }
            else
            {
                TreeViewItem tvi = m_assetTreeView.ItemContainerGenerator.ContainerFromItem(selectedPath?.Clone) as TreeViewItem;
                if (tvi != null)
                {
                    tvi.BringIntoView();
                    tvi.IsSelected = true;
                }
            }

            selectedPath.IsSelected = true;
            m_assetListView.SelectedItem = entry;
            m_assetListView.ScrollIntoView(entry);
            SelectedAsset = entry;
        }

        // [Fork] Enter opens the picked asset like a double-click
        private void AssetList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None || SelectedAsset == null)
                return;
            e.Handled = true;
            DoubleClickSelectedAsset();
        }

        public void DoubleClickSelectedAsset()
        {
            if (SelectedAsset == null)
                return;

            OnDoubleClickedCommand?.Execute(new AssetDoubleClickedEventArgs(SelectedAsset));
            SelectedAssetDoubleClick?.Invoke(this, new RoutedEventArgs());
        }

        public void RefreshItems()
        {
            m_assetListView?.Items.Refresh();

        }

        public void RefreshAll(bool keepVisualState = false)
        {
            UpdateTreeView(keepVisualState);

            if (SelectedAssets != null)
            {
                foreach (var item in SelectedAssets)
                {
                    m_assetListView.SelectedItems.Add(item);
                }
            }
        }

        public void FocusFilter()
        {
            m_filterTextBox?.Focus();
        }

        private void assetTreeView_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            DependencyObject source = e.OriginalSource as DependencyObject;
            while (source != null && !(source is TreeViewItem))
                source = source is Visual || source is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);

            if (source is TreeViewItem item && FolderContextMenu != null)
                item.IsSelected = true;
        }

        // [Fork] for batch export: what the list has selected, whether a search or filter is on, and what it shows
        public List<AssetEntry> GetSelectedListAssets()
        {
            return m_assetListView?.SelectedItems.OfType<AssetEntry>().ToList() ?? new List<AssetEntry>();
        }

        public bool HasActiveSearch => m_filter.Count > 0 || m_keywords.Length > 0 || m_appliedTypes.Count > 0 || ShowOnlyModified;

        public bool IsShownBySearch(AssetEntry entry) => ShouldDisplayAsset(entry);

        // the tree picks its first row when the picked one goes
        private bool isFillingTree;

        private void assetTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            m_selectedPath = m_assetTreeView.SelectedItem as AssetPath;
            if (IsBrowser)
            {
                AssetPath folder = BaseOf(m_selectedPath);
                if (folder != null && folder != browsed && !isFillingTree)
                    OpenFolder(folder, true);
                return;
            }
            SelectedPath = string.IsNullOrEmpty(m_selectedPath?.FullPath) ? "" : m_selectedPath.FullPath.Remove(0, 1);

            UpdateListView(m_selectedPath);
        }

        private void ClearFilter()
        {
            bool changed = m_keywords.Length != 0 || m_appliedTypes.Count != 0;
            if (m_keywordTextBox != null)
            {
                m_keywordTextBox.Text = "";
                m_prevKeywordText = "";
            }
            m_keywords = new string[0];

            m_syncingTypeChoices = true;
            foreach (TypeChoice choice in m_typeChoices)
                choice.SetCheckedSilently(false);
            m_syncingTypeChoices = false;
            m_pickedTypes.Clear();
            m_appliedTypes.Clear();
            UpdateTypePickerLabel();

            if (m_prevFilterText != "" || m_filterTextBox.Text != "")
            {
                m_filterTextBox.Text = "";
                m_prevFilterText = m_filterTextBox.Text;
                BuildFilterData(m_filterTextBox.Text);
                changed = true;
            }

            if (changed)
            {
                UpdateTreeView();
                AddStop();
            }
        }

        private void ApplyFilterIfChanged()
        {
            typingTimer?.Stop();
            bool changed = false;
            if (m_filterTextBox.Text != m_prevFilterText)
            {
                m_prevFilterText = m_filterTextBox.Text;
                BuildFilterData(m_filterTextBox.Text);
                changed = true;
            }

            string keywordText = m_keywordTextBox?.Text ?? "";
            if (keywordText != m_prevKeywordText)
            {
                m_prevKeywordText = keywordText;
                m_keywords = keywordText.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                changed = true;
            }

            if (!m_appliedTypes.SetEquals(m_pickedTypes.Select(c => c.Name)))
            {
                m_appliedTypes.Clear();
                m_appliedTypes.UnionWith(m_pickedTypes.Select(c => c.Name));
                changed = true;
            }

            if (changed)
            {
                Mouse.OverrideCursor = Cursors.Wait;
                System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    UpdateTreeView();
                    searchTime = watch.ElapsedMilliseconds;
                    AddStop();
                }
                finally
                {
                    Dispatcher.BeginInvoke(new Action(() => Mouse.OverrideCursor = null), System.Windows.Threading.DispatcherPriority.ContextIdle);
                }
            }
        }

        private void FilterTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            ApplyFilterIfChanged();
            if (IsBrowser)
                LastSearches.Keep(SearchPlace, m_filterTextBox.Text);
        }

        private void FilterTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                ApplyFilterIfChanged();
                if (IsBrowser)
                    LastSearches.Keep(SearchPlace, m_filterTextBox.Text);
            }
        }

        #region -- Type picker --

        private void TypePickerButton_Click(object sender, RoutedEventArgs e)
        {
            // the click that closed the popup should not open it again
            if (Environment.TickCount - m_typePopupClosedAt < 250)
                return;

            if (m_typeSearchTextBox != null)
                m_typeSearchTextBox.Text = "";
            m_typePickerPopup.IsOpen = true;
            m_typeSearchTextBox?.Dispatcher.BeginInvoke(new Action(() => m_typeSearchTextBox.Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }

        private void TypePickerPopup_Closed(object sender, EventArgs e)
        {
            m_typePopupClosedAt = Environment.TickCount;
            ApplyFilterIfChanged();
        }

        private void TypeSearchTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if ((e.Key == Key.Enter || e.Key == Key.Escape) && m_typePickerPopup != null)
            {
                m_typePickerPopup.IsOpen = false;
                e.Handled = true;
            }
            else if (e.Key == Key.Down && m_typeList != null && m_typeList.Items.Count > 0)
            {
                m_typeList.SelectedIndex = 0;
                (m_typeList.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
                e.Handled = true;
            }
        }

        private void TypeList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space && m_typeList.SelectedItem is TypeChoice choice)
            {
                choice.IsChecked = !choice.IsChecked;
                e.Handled = true;
            }
        }

        private void TypeClearButton_Click(object sender, RoutedEventArgs e)
        {
            m_syncingTypeChoices = true;
            foreach (TypeChoice choice in m_typeChoices)
                choice.SetCheckedSilently(false);
            m_syncingTypeChoices = false;
            m_pickedTypes.Clear();
            UpdateTypePickerLabel();
        }

        private void RemovePickedType(TypeChoice choice)
        {
            if (choice == null)
                return;
            choice.IsChecked = false;
            if (m_typePickerPopup == null || !m_typePickerPopup.IsOpen)
                ApplyFilterIfChanged();
        }

        private bool TypeChoiceVisible(object item)
        {
            string search = m_typeSearchTextBox?.Text?.Trim() ?? "";
            if (search == "")
                return true;

            TypeChoice choice = (TypeChoice)item;
            return choice.IsChecked || choice.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void TypeChoice_CheckedChanged(object sender, EventArgs e)
        {
            if (m_syncingTypeChoices)
                return;

            TypeChoice choice = (TypeChoice)sender;
            if (choice.IsChecked)
            {
                if (!m_pickedTypes.Contains(choice))
                    m_pickedTypes.Add(choice);
            }
            else
            {
                m_pickedTypes.Remove(choice);
            }
            UpdateTypePickerLabel();
            // the type buttons of the Content Browser work at once
            if (IsBrowser && m_typePickerPopup?.IsOpen != true)
                ApplyFilterIfChanged();
        }

        private void BuildTypeChoices(Dictionary<string, int> typeCounts)
        {
            HashSet<string> picked = new HashSet<string>(m_pickedTypes.Select(c => c.Name), StringComparer.OrdinalIgnoreCase);
            foreach (TypeChoice choice in m_typeChoices)
                choice.CheckedChanged -= TypeChoice_CheckedChanged;
            m_typeChoices.Clear();
            m_pickedTypes.Clear();

            foreach (KeyValuePair<string, int> kvp in typeCounts.OrderBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase))
            {
                TypeChoice choice = new TypeChoice(kvp.Key, kvp.Value);
                if (picked.Contains(choice.Name))
                {
                    choice.SetCheckedSilently(true);
                    m_pickedTypes.Add(choice);
                }
                choice.CheckedChanged += TypeChoice_CheckedChanged;
                m_typeChoices.Add(choice);
            }

            // a type the new list doesn't have is dropped from the search too
            m_appliedTypes.IntersectWith(m_pickedTypes.Select(c => c.Name));

            CollectionViewSource.GetDefaultView(m_typeChoices)?.Refresh();
            UpdateTypePickerLabel();
            UpdateQuickTypes();
        }

        private void UpdateTypePickerLabel()
        {
            int count = m_pickedTypes.Count;
            TypePickerLabel = count == 0 ? "Types" : "Types (" + count + ")";
            HasPickedTypes = count != 0;
        }

        private void FilterHelpButton_Click(object sender, RoutedEventArgs e)
        {
            if (Environment.TickCount - m_helpPopupClosedAt < 250)
                return;
            m_filterHelpPopup.IsOpen = true;
        }

        #endregion

        private void assetListViewColumn_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is GridViewColumnHeader column))
                return;

            string sortBy = column.Tag.ToString();
            ListSortDirection sortDir = ListSortDirection.Ascending;
            if (column == m_lastSortHeader)
                sortDir = 1 - m_lastSortDirection;

            if (IsBrowser)
            {
                SortBrowser(sortBy, sortDir == ListSortDirection.Descending);
            }
            else
            {
                m_assetListView.Items.SortDescriptions.Clear();
                m_assetListView.Items.SortDescriptions.Add(new SortDescription(sortBy, sortDir));
            }

            if (m_lastSortHeader != null)
                m_lastSortHeader.Column.HeaderTemplate = FindResource("assetListViewNoSorting") as DataTemplate;

            column.Column.HeaderTemplate = (sortDir == ListSortDirection.Ascending)
                ? FindResource("assetListViewAscendingSorting") as DataTemplate
                : FindResource("assetListViewDescendingSorting") as DataTemplate;

            m_lastSortHeader = column;
            m_lastSortDirection = sortDir;
        }

        private void CreateAssetPathMapping()
        {
            if (m_assetTreeView == null) return;

            if (ItemsSource == null) return;

            AssetPath parent = new AssetPath("", "", null);
            AssetPath root = new AssetPath("![root]", "", null, true);
            parent.Children.Add(root);

            m_assetPathMapping.Add("__root__", parent);
            m_assetPathMapping.Add("/", root);
            Dictionary<string, int> typeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            // [Editor fix] the path is taken apart once per folder, not for each of its assets
            Dictionary<string, AssetPath> folders = new Dictionary<string, AssetPath>();

            foreach (AssetEntry entry in ItemsSource)
            {
                if (EntryFilterFunction != null && !EntryFilterFunction(entry)) { continue; }

                if (!string.IsNullOrEmpty(entry.Type))
                {
                    typeCounts.TryGetValue(entry.Type, out int typeCount);
                    typeCounts[entry.Type] = typeCount + 1;
                }

                string entryPath = entry.Path;
                if (folders.TryGetValue(entryPath, out AssetPath folder))
                {
                    folder.Entries.Add(entry);
                    continue;
                }

                string[] arr = entryPath.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                AssetPath next = arr.Length > 0 ? parent : root;

                foreach (string path in arr)
                {
                    string fullPath = next.FullPath + "/" + path;
                    AssetPath newPath = null;

                    if (!m_assetPathMapping.ContainsKey(fullPath))
                    {
                        newPath = new AssetPath(path, fullPath, next);
                        m_assetPathMapping.Add(fullPath, newPath);
                        next.Children.Add(newPath);
                    }
                    else
                    {
                        newPath = m_assetPathMapping[fullPath];

                        if (newPath == m_selectedPath)
                            m_selectedPath.IsSelected = true;
                    }

                    next = newPath;
                }

                next.Entries.Add(entry);
                folders.Add(entryPath, next);
            }

            BuildTypeChoices(typeCounts);
        }

        private bool ShouldDisplayAsset(AssetEntry entry)
        {
            return entry != null && (SearchFunction == null || SearchFunction(entry)) &&
                (!ShowOnlyModified || entry.IsModified) && (m_appliedTypes.Count == 0 || m_appliedTypes.Contains(entry.Type ?? "")) && FilterKeywords(entry.Name) && FilterText(entry.Name, entry);
        }

        private bool FilterKeywords(string name)
        {
            foreach (string keyword in m_keywords)
            {
                if (name.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) < 0)
                    return false;
            }
            return true;
        }

        private void UpdateTreeView(bool keepVisualState = true)
        {
            if (m_assetTreeView == null)
                return;

            if (!keepVisualState && m_selectedPath != null)
                m_selectedPath.IsSelected = false;

            if (ItemsSource == null)
                return;

            AssetPath root = m_assetPathMapping["__root__"];
            AssetPath newRoot = root.Search(ShouldDisplayAsset, keepVisualState);

            if (newRoot != null)
                UpdateMatchExpansion(newRoot);
            else
                ExpandLimitHit = false;

            m_assetTreeView.SelectedValuePath = String.Empty;
            isFillingTree = true;
            m_assetTreeView.ItemsSource = newRoot?.Children;
            isFillingTree = false;
            RefreshBrowser();
        }

        private static string PathKey(AssetPath path) => path.IsRoot ? "/" : path.FullPath;

        // [Fork] opens the tree to the matches of a new search, and closes what the last search opened
        private void UpdateMatchExpansion(AssetPath newRoot)
        {
            string signature = (m_filter.Count == 0 ? "" : m_prevFilterText.Trim()) + "\n" + string.Join(" ", m_keywords) + "\n" + string.Join(" ", m_appliedTypes.OrderBy(t => t, StringComparer.OrdinalIgnoreCase)) + "\n" + ShowOnlyModified;
            if (signature == m_lastExpandSignature)
            {
                if (ExpandMatches && ShowOnlyModified)
                    ExpandNewMatches(newRoot);
                return;
            }
            m_lastExpandSignature = signature;
            m_matchedPaths.Clear();

            if (m_autoExpandedPaths.Count > 0)
            {
                string keep = m_selectedPath != null ? PathKey(m_selectedPath) : null;
                foreach (string key in m_autoExpandedPaths)
                {
                    if (keep != null && (keep.Equals(key, StringComparison.OrdinalIgnoreCase) || keep.StartsWith(key + "/", StringComparison.OrdinalIgnoreCase)))
                        continue;
                    if (m_assetPathMapping.TryGetValue(key, out AssetPath basePath) && basePath.Clone != null)
                        basePath.Clone.IsExpanded = false;
                }
                m_autoExpandedPaths.Clear();
            }

            ExpandLimitHit = false;
            if (!ExpandMatches || !HasActiveSearch)
                return;

            ExpandLimitHit = ExpandBreadthFirst(newRoot.Children, ExpandMatchesRowBudget, m_autoExpandedPaths);
            if (ShowOnlyModified)
                m_matchedPaths.UnionWith(Below(newRoot).Select(PathKey));
        }

        // one more asset changed while only the changed ones show: opens the way to it and leaves the other folders alone
        private void ExpandNewMatches(AssetPath newRoot)
        {
            List<AssetPath> added = Below(newRoot).Where(path => m_matchedPaths.Add(PathKey(path))).ToList();
            if (added.Count > ExpandMatchesRowBudget)
                return;
            foreach (AssetPath path in added)
            {
                for (AssetPath above = path.Parent; above?.Clone != null; above = above.Parent)
                {
                    if (above.Clone.IsExpanded)
                        continue;
                    above.Clone.IsExpanded = true;
                    m_autoExpandedPaths.Add(PathKey(above));
                }
            }
        }

        private static IEnumerable<AssetPath> Below(AssetPath path) => path.Children.SelectMany(child => new[] { child }.Concat(Below(child)));

        // opens folders top down until the next one would pass the row budget; true when some stayed closed
        private bool ExpandBreadthFirst(IEnumerable<AssetPath> top, int rowBudget, HashSet<string> opened)
        {
            List<AssetPath> topList = top.OrderBy(c => c.PathName, StringComparer.OrdinalIgnoreCase).ToList();
            Queue<AssetPath> queue = new Queue<AssetPath>(topList);
            int visibleRows = topList.Count;
            bool limitHit = false;
            while (queue.Count > 0)
            {
                AssetPath path = queue.Dequeue();
                if (path.Children.Count == 0)
                    continue;

                if (!path.IsExpanded)
                {
                    if (visibleRows + path.Children.Count > rowBudget)
                    {
                        limitHit = true;
                        continue;
                    }
                    path.IsExpanded = true;
                    opened?.Add(PathKey(path));
                }
                visibleRows += path.Children.Count;

                foreach (AssetPath child in path.Children.OrderBy(c => c.PathName, StringComparer.OrdinalIgnoreCase))
                    queue.Enqueue(child);
            }
            return limitHit;
        }

        private void ExpandAll(object obj)
        {
            if (!(m_assetTreeView?.ItemsSource is IEnumerable<AssetPath> top))
                return;

            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                ExpandLimitHit = ExpandBreadthFirst(top, ExpandAllRowBudget, m_autoExpandedPaths);
            }
            finally
            {
                Dispatcher.BeginInvoke(new Action(() => Mouse.OverrideCursor = null), System.Windows.Threading.DispatcherPriority.ContextIdle);
            }
        }

        private void CollapseAll(object obj)
        {
            if (!(m_assetTreeView?.ItemsSource is IEnumerable<AssetPath> top))
                return;

            Stack<AssetPath> stack = new Stack<AssetPath>(top);
            while (stack.Count > 0)
            {
                AssetPath path = stack.Pop();
                if (path.IsExpanded)
                    path.IsExpanded = false;
                foreach (AssetPath child in path.Children)
                    stack.Push(child);
            }
            m_autoExpandedPaths.Clear();
            ExpandLimitHit = false;
        }

        private void UpdateListView(AssetPath path = null)
        {
            if (path == null)
            {
                m_assetListView.ItemsSource = null;
                return;
            }

            m_assetListView.ItemsSource = path.Entries;

            if (SelectedAsset != null)
            {
                m_assetListView.SelectedItem = SelectedAsset;
            }
            else if (SelectedAssets != null)
            {
                foreach (var item in SelectedAssets)
                {
                    m_assetListView.SelectedItems.Add(item);
                }
            }
        }

        private void assetListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            object selectedItem = null;
            if (MultiSelect)
            {
                List<AssetEntry> selectedItems = new List<AssetEntry>();
                foreach (AssetEntry entry in m_assetListView.SelectedItems)
                    selectedItems.Add(entry);

                if (selectedItems.Count > 0)
                {
                    selectedItem = selectedItems[0];
                    SetValue(SelectedAssetsProperty, selectedItems);
                }
            }
            else
            {
                selectedItem = m_assetListView.SelectedItem;
            }

            if (m_bookmarkContext != null)
            {
                // True: Only switch contexts when there is something to bookmark.
                // False: This context doesn't have anything to bookmark, but the active one still might.
                m_bookmarkContext.AvailableTarget = selectedItem != null ? new AssetBookmarkTarget(m_assetListView.SelectedItem as AssetEntry) : null;
            }

            SelectedAsset = selectedItem as AssetEntry;
            SelectionChanged?.Invoke(this, new RoutedEventArgs());
            UpdateCountText();
        }

        private void AssetList_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (IsBrowser && Keyboard.Modifiers == ModifierKeys.Control)
            {
                ZoomTiles(e.Delta);
                e.Handled = true;
            }
            else if (Keyboard.IsKeyDown(Key.LeftCtrl))
            {
                double newZoom = TileZoom + (e.Delta / 10.0);
                if (TileZoom == 50.0 && newZoom > TileZoom && GridView)
                {
                    GridView = false;
                    newZoom = 50.0;
                }
                else if (newZoom < 50.0)
                {
                    if (newZoom < TileZoom && !GridView)
                        GridView = true;

                    newZoom = 50.0;
                }
                else if (newZoom > 162.0)
                    newZoom = 162.0;
                TileZoom = newZoom;

                e.Handled = true;
            }
        }

        private bool FilterText(string inText, AssetEntry inEntry)
        {
            string type = inEntry.Type ?? "";

            if (m_filter.Count == 0)
                return true;

            bool retCode = false;
            foreach (FilterData filterData in m_filter)
            {
                bool nextRetCode = false;
                switch (filterData.Command)
                {
                    case FilterCommandType.Contains: nextRetCode = inText.IndexOf(filterData.Text, StringComparison.OrdinalIgnoreCase) >= 0; break;
                    case FilterCommandType.StartsWith: nextRetCode = inText.StartsWith(filterData.Text, StringComparison.OrdinalIgnoreCase); break;
                    case FilterCommandType.EndsWith: nextRetCode = inText.EndsWith(filterData.Text, StringComparison.OrdinalIgnoreCase); break;
                    case FilterCommandType.RegEx: nextRetCode = filterData.Regex != null && filterData.Regex.IsMatch(inText); break;
                    case FilterCommandType.Type: nextRetCode = type.Equals(filterData.Text, StringComparison.OrdinalIgnoreCase); break;
                    case FilterCommandType.Id:
                        if (inEntry is EbxAssetEntry entry)
                        {
                            nextRetCode = Guid.TryParse(filterData.Text, out Guid guid) && entry.Guid.Equals(guid);
                        }
                        else
                        {
                            if (ulong.TryParse(filterData.Text, System.Globalization.NumberStyles.HexNumber, null, out ulong resRid))
                                nextRetCode = (inEntry as ResAssetEntry)?.ResRid == resRid;

                            if (nextRetCode == true)
                            {
                            }
                        }
                        break;
                    case FilterCommandType.Hash:
                        {
                            if (int.TryParse(filterData.Text, System.Globalization.NumberStyles.HexNumber, null, out int hash))
                            {
                                if (inEntry is EbxAssetEntry || inEntry is ResAssetEntry)
                                {
                                    nextRetCode = Fnv1.HashString(inEntry.Name.ToLower()) == hash;
                                }
                            }
                        }
                        break;
                }

                if (filterData.Not)
                    nextRetCode = !nextRetCode;

                switch (filterData.Combine)
                {
                    case FilterCombineType.And: retCode &= nextRetCode; break;
                    case FilterCombineType.Or: retCode |= nextRetCode; break;
                }
            }

            return retCode;
        }

        private void BuildFilterData(string filterText)
        {
            m_filter.Clear();
            if (filterText == "")
                return;

            // [Fork] AND, OR, NOT and command names work in any case; plain words are contains terms
            string[] subStr = filterText.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            try
            {
                int i = 0;
                while (i < subStr.Length)
                {
                    FilterCombineType combine = FilterCombineType.Or;
                    bool not = false;

                    if (m_filter.Count == 0 && (subStr[i].Equals("AND", StringComparison.OrdinalIgnoreCase) || subStr[i].Equals("OR", StringComparison.OrdinalIgnoreCase)))
                    {
                        i++;
                        continue;
                    }

                    if (m_filter.Count != 0)
                    {
                        // two terms with nothing between them must both match
                        combine = FilterCombineType.And;
                        if (subStr[i].Equals("AND", StringComparison.OrdinalIgnoreCase))
                            i++;
                        else if (subStr[i].Equals("OR", StringComparison.OrdinalIgnoreCase))
                        {
                            combine = FilterCombineType.Or;
                            i++;
                        }
                    }

                    if (i < subStr.Length && subStr[i].Equals("NOT", StringComparison.OrdinalIgnoreCase))
                    {
                        not = true;
                        i++;
                    }

                    if (i >= subStr.Length)
                        break;

                    FilterCommandType command = FilterCommandType.Contains;
                    string token = subStr[i++];
                    string remaining;

                    string[] cmdArr = token.Split(new char[] { ':' }, StringSplitOptions.RemoveEmptyEntries);
                    if (cmdArr.Length > 1)
                    {
                        command = ParseCommand(cmdArr[0], false) ?? FilterCommandType.Contains;
                        remaining = cmdArr[1];
                    }
                    else if (ParseCommand(token.TrimEnd(':'), true) is FilterCommandType spaced && i < subStr.Length)
                    {
                        // "type TextureAsset" and "type: TextureAsset" still work
                        command = spaced;
                        remaining = subStr[i++];
                    }
                    else
                    {
                        remaining = token.Trim(':');
                    }

                    if (remaining == "")
                        continue;

                    FilterData data = new FilterData()
                    {
                        Text = remaining,
                        Command = command,
                        Combine = combine,
                        Not = not
                    };

                    if (command == FilterCommandType.RegEx)
                    {
                        try
                        {
                            data.Regex = new System.Text.RegularExpressions.Regex(remaining);
                        }
                        catch (ArgumentException)
                        {
                            data.Regex = new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(remaining));
                        }
                    }

                    m_filter.Add(data);
                }
            }
            catch (Exception)
            {
                m_filterTextBox.Text = "";
                m_prevFilterText = "";
                m_filter.Clear();
            }
        }

        private static FilterCommandType? ParseCommand(string cmdString, bool exact)
        {
            foreach (FilterCommandType value in Enum.GetValues(typeof(FilterCommandType)))
            {
                string name = value.ToString();
                if (exact ? cmdString.Equals(name, StringComparison.OrdinalIgnoreCase) : cmdString.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                    return value;
            }
            return null;
        }
    }
}
