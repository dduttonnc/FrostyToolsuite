using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Bookmarks;
using Frosty.Core.Controls;
using Frosty.Core.Windows;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FrostyEditor.Windows
{
    // [Fork] the bookmarks in the Content Browser and in their own panel
    public class BookmarkTree : TreeView
    {
        private BookmarkContext context;
        private string filter = "";

        // the list was changed here, so it has to be stored and shown again
        public event EventHandler Changed;
        public Action<AssetEntry> Locate { get; set; }

        public BookmarkContext Context
        {
            get => context;
            set
            {
                context = value;
                Refresh();
            }
        }

        public string Filter
        {
            get => filter;
            set
            {
                filter = (value ?? "").Trim();
                Refresh();
            }
        }

        // true while a row gets picked by the program or by a right click
        public bool IsPicking { get; private set; }

        public BookmarkItem Picked => SelectedItem as BookmarkItem;

        // new bookmarks go into the picked folder, or beside the picked bookmark
        public BookmarkItem PickedFolder => Picked == null || Picked.IsFolder ? Picked : Picked.Parent;

        public BookmarkTree()
        {
            ContextMenu = new ContextMenu();
            MouseDoubleClick += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Left && RowAt(e.OriginalSource) != null)
                    Open(Picked);
            };
        }

        private object middlePressed;

        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            middlePressed = e.ChangedButton == MouseButton.Middle ? RowAt(e.OriginalSource) : null;
        }

        protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseUp(e);
            if (e.ChangedButton != MouseButton.Middle || !(RowAt(e.OriginalSource) is TreeViewItem row) || row != middlePressed)
                return;
            e.Handled = true;
            if (((row.DataContext as BookmarkItem)?.Target as AssetBookmarkTarget)?.Asset is AssetEntry entry)
                EditorLinks.OpenInNewTab(entry);
        }

        public void Refresh()
        {
            BookmarkItem picked = Picked;
            IsPicking = true;
            ItemsSource = null;
            IsPicking = false;
            if (context == null)
                return;
            ItemsSource = filter.Length == 0 ? context.Bookmarks : Matches(context.Bookmarks, false).ToList();
            Pick(picked);
        }

        public void Pick(BookmarkItem item)
        {
            if (item == null)
                return;
            UpdateLayout();
            TreeViewItem row = RowOf(item);
            if (row == null)
                return;
            PickRow(row);
            row.BringIntoView();
        }

        private void PickRow(TreeViewItem row)
        {
            IsPicking = true;
            row.IsSelected = true;
            IsPicking = false;
        }

        private IEnumerable<BookmarkItem> Matches(IEnumerable<BookmarkItem> items, bool inMatch)
        {
            foreach (BookmarkItem item in items)
            {
                bool isMatch = inMatch || Contains(item.Name) || (!item.IsFolder && Contains(item.Text));
                if (!item.IsFolder && isMatch)
                    yield return item;
                foreach (BookmarkItem child in Matches(item.Children, isMatch))
                    yield return child;
            }
        }

        private bool Contains(string text) => (text ?? "").IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

        private TreeViewItem RowOf(BookmarkItem item)
        {
            ItemsControl owner = item.Parent == null || filter.Length > 0 ? this : (ItemsControl)RowOf(item.Parent);
            return owner?.ItemContainerGenerator.ContainerFromItem(item) as TreeViewItem;
        }

        private static TreeViewItem RowAt(object source)
        {
            DependencyObject part = source as DependencyObject;
            while (part != null && !(part is TreeViewItem) && !(part is BookmarkTree))
                part = part is Visual ? VisualTreeHelper.GetParent(part) : LogicalTreeHelper.GetParent(part);
            return part as TreeViewItem;
        }

        #region -- Actions --

        public void Open(BookmarkItem item)
        {
            if (item == null || item.IsFolder)
                return;
            if (item.Target is AssetBookmarkTarget asset && asset.Asset == null)
                App.NotificationManager.Show(asset.Text + " isn't in the game any more");
            else
                item.Target.NavigateTo(true);
        }

        public void Rename(BookmarkItem item)
        {
            if (item == null)
                return;
            string old = item.IsNamed ? item.Name : BookmarkNameConverter.NameOf(item);
            NameWindow window = new NameWindow(item.IsFolder ? "Rename Folder" : "Rename Bookmark", item.IsFolder ? "New name of the folder" : "Name in the list. The asset keeps its own name", old) { Owner = Window.GetWindow(this) };
            if (window.ShowDialog() != true || window.PickedName == old)
                return;
            item.Name = window.PickedName;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Remove(BookmarkItem item)
        {
            if (item == null)
                return;
            if (item.Children.Count > 0 && FrostyMessageBox.Show("Remove the folder \"" + item.Name + "\" with every bookmark in it?", "Universal Frosty Editor", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;
            (item.Parent?.Children ?? context.Bookmarks).Remove(item);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void AddFolder()
        {
            NameWindow window = new NameWindow("New Folder", "Name of the folder", "New Folder") { Owner = Window.GetWindow(this) };
            if (window.ShowDialog() != true)
                return;
            BookmarkItem parent = PickedFolder;
            BookmarkItem folder = new BookmarkItem(new FolderBookmarkTarget(), parent) { Name = window.PickedName };
            (parent?.Children ?? context.Bookmarks).Add(folder);
            if (parent != null)
                parent.IsExpanded = true;
            Changed?.Invoke(this, EventArgs.Empty);
            Pick(folder);
        }

        #endregion

        protected override void OnContextMenuOpening(ContextMenuEventArgs e)
        {
            base.OnContextMenuOpening(e);
            // -1 is the menu key, which works on the picked row
            BookmarkItem item = Picked;
            if (e.CursorLeft >= 0)
            {
                TreeViewItem row = RowAt(e.OriginalSource);
                if (row != null)
                    PickRow(row);
                item = row == null ? null : Picked;
            }

            ItemCollection items = ContextMenu.Items;
            items.Clear();
            if (item != null)
            {
                if (!item.IsFolder)
                {
                    items.Add(MainWindow.Entry("Open", "external-link", () => Open(item)));
                    MainWindow.AddNewTabEntry(items, (item.Target as AssetBookmarkTarget)?.Asset);
                    if ((item.Target as AssetBookmarkTarget)?.Asset is AssetEntry entry && Locate != null)
                        items.Add(MainWindow.Entry("Show in Content Browser", "locate", () => Locate(entry)));
                    items.Add(new Separator());
                }
                items.Add(MainWindow.Entry("Rename...", "pencil", () => Rename(item), "F2"));
                items.Add(MainWindow.Entry("Remove", "trash-2", () => Remove(item), "Del"));
                items.Add(new Separator());
            }
            items.Add(MainWindow.Entry("New Folder...", "folder-plus", AddFolder));
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            // a click below the list picks nothing, so that new bookmarks go to the top level again
            if (RowAt(e.OriginalSource) == null && Picked != null && RowOf(Picked) is TreeViewItem row)
                row.IsSelected = false;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.None && Picked != null)
            {
                e.Handled = true;
                switch (e.Key)
                {
                    case Key.Enter: Open(Picked); return;
                    case Key.F2: Rename(Picked); return;
                    case Key.Delete: Remove(Picked); return;
                }
                e.Handled = false;
            }
            base.OnKeyDown(e);
        }
    }
}
