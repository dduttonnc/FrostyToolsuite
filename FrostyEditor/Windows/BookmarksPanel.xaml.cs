using Frosty.Core.Bookmarks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace FrostyEditor.Windows
{
    // [Fork] the bookmarks as a panel of the Unreal layout
    public partial class BookmarksPanel : UserControl
    {
        public event EventHandler AddBookmark;

        // the bookmarks of the other explorer were asked for
        public event EventHandler ListPicked;

        public BookmarkContext Context => Tree.Context;

        public BookmarksPanel(IEnumerable<BookmarkContext> contexts)
        {
            InitializeComponent();
            SetLists(contexts);
        }

        public void SetLists(IEnumerable<BookmarkContext> contexts)
        {
            Lists.ItemsSource = contexts.ToList();
            Lists.Visibility = Lists.Items.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            ShowContext(BookmarkDb.CurrentContext);
        }

        // the list goes with the explorer that was used last
        public void ShowContext(BookmarkContext context) => Lists.SelectedItem = Lists.Items.Contains(context) ? context : Lists.Items[0];

        public void Refresh()
        {
            Tree.Refresh();
            ShowNothing();
        }

        private void ShowNothing()
        {
            Nothing.Text = FilterBox.Text.Trim().Length > 0 ? "No bookmark has that in its name." : "Ctrl+B bookmarks the assets picked in the Content Browser.";
            Nothing.Visibility = Tree.HasItems ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Lists_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Tree.Context = Lists.SelectedItem as BookmarkContext;
            if (IsLoaded && Lists.IsKeyboardFocusWithin && BookmarkDb.CurrentContext != Tree.Context)
                ListPicked?.Invoke(this, EventArgs.Empty);
            ShowNothing();
        }

        private void FilterBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            Tree.Filter = FilterBox.Text;
            ShowNothing();
        }

        private void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e) => RenameButton.IsEnabled = RemoveButton.IsEnabled = Tree.Picked != null;

        private void Add_Click(object sender, RoutedEventArgs e) => AddBookmark?.Invoke(this, EventArgs.Empty);

        private void AddFolder_Click(object sender, RoutedEventArgs e) => Tree.AddFolder();

        private void Rename_Click(object sender, RoutedEventArgs e) => Tree.Rename(Tree.Picked);

        private void Remove_Click(object sender, RoutedEventArgs e) => Tree.Remove(Tree.Picked);
    }
}
