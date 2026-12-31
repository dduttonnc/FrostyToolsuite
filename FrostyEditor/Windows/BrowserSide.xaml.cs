using Frosty.Core;
using Frosty.Core.Bookmarks;
using Frosty.Core.Controls;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace FrostyEditor.Windows
{
    // [Fork] bookmarks and the project's changes above the folders of the Content Browser
    public partial class BrowserSide : UserControl
    {
        private const string ShownKey = "ContentBrowserBookmarks";
        private readonly FrostyDataExplorer explorer;

        public event EventHandler AddBookmark;

        public BrowserSide(FrostyDataExplorer explorer, BookmarkContext context)
        {
            this.explorer = explorer;
            InitializeComponent();
            BookmarksToggle.IsChecked = Config.Get(ShownKey, true);
            ChangedToggle.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(explorer.ShowOnlyModified)) { Source = explorer, Mode = BindingMode.OneWay });
            ChangedToggle.Click += (s, e) => explorer.ToggleChanged();
            ShowBookmarks();
            Tree.Context = context;
            RefreshBookmarks();
        }

        public void RefreshBookmarks()
        {
            Tree.Refresh();
            NoBookmarks.Visibility = Tree.HasItems ? Visibility.Collapsed : Visibility.Visible;
        }

        public void SetChanged(uint count) => ChangedToggle.Tag = count.ToString("N0");

        private void ShowBookmarks() => BookmarksArea.Visibility = BookmarksToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        private void BookmarksToggle_Click(object sender, RoutedEventArgs e)
        {
            Config.Add(ShownKey, BookmarksToggle.IsChecked == true);
            ShowBookmarks();
        }

        private void AddButton_Click(object sender, RoutedEventArgs e) => AddBookmark?.Invoke(this, EventArgs.Empty);

        private void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (!Tree.IsPicking && e.NewValue is BookmarkItem item && !item.IsFolder)
                item.Target.NavigateTo(false);
        }
    }

    // the name a bookmark was given, else the one of its asset
    public class BookmarkNameConverter : IValueConverter
    {
        public static readonly BookmarkNameConverter Instance = new BookmarkNameConverter();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is BookmarkItem item))
                return "";
            return item.IsNamed ? item.Name : NameOf(item);
        }

        public static string NameOf(BookmarkItem item) => item.Text.Substring(item.Text.LastIndexOf('/') + 1);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
