using Frosty.Controls;
using Ookii.Dialogs.Wpf;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Frosty.Core.Windows
{
    // [DAI fix] edits a list of folders one at a time (Input Mod Folders)
    public partial class FolderListWindow
    {
        public List<string> Folders => folders.Select(folder => folder.Path).ToList();

        // returns why a folder can't be added, or null
        public Func<string, string> FolderCheck { get; set; }

        private readonly ObservableCollection<FolderRow> folders;

        public FolderListWindow(string title, string hint, IEnumerable<string> current)
        {
            InitializeComponent();
            Title = title;
            hintText.Text = hint;
            folders = new ObservableCollection<FolderRow>(current.Select(folder => new FolderRow(folder)));
            folders.CollectionChanged += (s, e) => Renumber();
            Renumber();
            folderList.ItemsSource = folders;
            UpdateButtons();
        }

        private void Renumber()
        {
            for (int i = 0; i < folders.Count; i++)
                folders[i].Number = (i + 1) + ".";
        }

        private List<FolderRow> Selected => folderList.SelectedItems.OfType<FolderRow>().ToList();

        private void UpdateButtons()
        {
            int count = Selected.Count;
            changeButton.IsEnabled = count == 1;
            removeButton.IsEnabled = count > 0;
            openButton.IsEnabled = Selected.Any(folder => folder.Exists);

            List<int> picked = Selected.Select(folder => folders.IndexOf(folder)).OrderBy(index => index).ToList();
            upButton.IsEnabled = picked.Count > 0 && picked[picked.Count - 1] >= picked.Count;
            downButton.IsEnabled = picked.Count > 0 && picked[0] < folders.Count - picked.Count;
        }

        #region -- Order --

        private void upButton_Click(object sender, RoutedEventArgs e) => MoveSelected(-1);

        private void downButton_Click(object sender, RoutedEventArgs e) => MoveSelected(1);

        // the row next to each block of selected rows jumps over it; moving a selected row itself would rebuild it and drop the keyboard focus
        private void MoveSelected(int step)
        {
            HashSet<FolderRow> picked = new HashSet<FolderRow>(Selected);
            if (picked.Count == 0)
                return;

            if (step < 0)
            {
                for (int i = 1; i < folders.Count; i++)
                {
                    if (!picked.Contains(folders[i]) || picked.Contains(folders[i - 1]))
                        continue;
                    int end = i;
                    while (end + 1 < folders.Count && picked.Contains(folders[end + 1]))
                        end++;
                    folders.Move(i - 1, end);
                    i = end;
                }
                folderList.ScrollIntoView(folders.First(picked.Contains));
            }
            else
            {
                for (int i = folders.Count - 2; i >= 0; i--)
                {
                    if (!picked.Contains(folders[i]) || picked.Contains(folders[i + 1]))
                        continue;
                    int start = i;
                    while (start > 0 && picked.Contains(folders[start - 1]))
                        start--;
                    folders.Move(i + 1, start);
                    i = start;
                }
                folderList.ScrollIntoView(folders.Last(picked.Contains));
            }
            UpdateButtons();
        }

        private FolderRow dragRow;
        private Point dragStart;
        private bool dragging;

        private ListBoxItem RowItemAt(object element)
        {
            return element is DependencyObject source ? ItemsControl.ContainerFromElement(folderList, source) as ListBoxItem : null;
        }

        private FolderRow RowOf(ListBoxItem item) => item == null ? null : folderList.ItemContainerGenerator.ItemFromContainer(item) as FolderRow;

        private void folderList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            EndDrag();
            if (e.ClickCount != 1 || Keyboard.Modifiers != ModifierKeys.None)
                return;
            dragRow = RowOf(RowItemAt(e.OriginalSource));
            dragStart = e.GetPosition(folderList);
        }

        // the rows a dragged row is pulled halfway over step past it; no OLE drag, so it works under Wine too
        private void folderList_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (dragRow == null)
                return;
            if (e.LeftButton != MouseButtonState.Pressed || !folders.Contains(dragRow))
            {
                EndDrag();
                return;
            }

            Point point = e.GetPosition(folderList);
            if (!dragging)
            {
                if (Math.Abs(point.Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
                    return;
                dragging = true;
                folderList.ReleaseMouseCapture();
                folderList.Cursor = Cursors.SizeNS;
                if (folderList.SelectedItems.Count != 1 || folderList.SelectedItem != dragRow)
                    folderList.SelectedItem = dragRow;
            }

            ListBoxItem over = RowItemAt(folderList.InputHitTest(point));
            FolderRow target = RowOf(over);
            if (target == null || target == dragRow)
                return;

            int from = folders.IndexOf(dragRow);
            int to = folders.IndexOf(target);
            double y = e.GetPosition(over).Y;
            if (to > from ? y < over.ActualHeight / 2 : y > over.ActualHeight / 2)
                return;

            for (; from < to; from++)
                folders.Move(from + 1, from);
            for (; from > to; from--)
                folders.Move(from - 1, from);
            UpdateButtons();
        }

        private void folderList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => EndDrag();

        private void EndDrag()
        {
            dragRow = null;
            dragging = false;
            folderList.Cursor = null;
        }

        #endregion

        private string PickFolder(string start)
        {
            VistaFolderBrowserDialog dialog = new VistaFolderBrowserDialog();
            if (!string.IsNullOrEmpty(start) && Directory.Exists(start))
                dialog.SelectedPath = start.TrimEnd('\\') + "\\";
            if (dialog.ShowDialog(this) != true)
                return null;

            string problem = FolderCheck?.Invoke(dialog.SelectedPath);
            if (problem != null)
            {
                FrostyMessageBox.Show(problem, Title);
                return null;
            }
            return dialog.SelectedPath;
        }

        private bool IsListed(string path, FolderRow except = null)
        {
            return folders.Any(folder => folder != except && string.Equals(folder.Path.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
        }

        private void addButton_Click(object sender, RoutedEventArgs e)
        {
            string path = PickFolder(Selected.FirstOrDefault()?.Path);
            if (path == null)
                return;

            FolderRow row = folders.FirstOrDefault(folder => string.Equals(folder.Path.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            if (row == null)
            {
                row = new FolderRow(path);
                folders.Add(row);
            }
            folderList.SelectedItem = row;
            folderList.ScrollIntoView(row);
        }

        private void changeButton_Click(object sender, RoutedEventArgs e) => ChangeSelected();

        private void ChangeSelected()
        {
            if (Selected.Count != 1)
                return;

            FolderRow old = Selected[0];
            string path = PickFolder(old.Path);
            if (path == null)
                return;

            int index = folders.IndexOf(old);
            folders.RemoveAt(index);
            if (IsListed(path))
                return;

            FolderRow row = new FolderRow(path);
            folders.Insert(index, row);
            folderList.SelectedItem = row;
        }

        private void removeButton_Click(object sender, RoutedEventArgs e) => RemoveSelected();

        private void RemoveSelected()
        {
            int index = folderList.SelectedIndex;
            foreach (FolderRow row in Selected)
                folders.Remove(row);
            if (folders.Count > 0)
                folderList.SelectedIndex = Math.Min(Math.Max(index, 0), folders.Count - 1);
        }

        private void openButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (FolderRow row in Selected.Where(folder => folder.Exists))
                Process.Start("explorer.exe", $"\"{row.Path}\"");
        }

        private void folderList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();

        private void folderList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ItemsControl.ContainerFromElement(folderList, e.OriginalSource as DependencyObject) is ListBoxItem)
                ChangeSelected();
        }

        private void folderList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Delete && Selected.Count > 0)
            {
                RemoveSelected();
                e.Handled = true;
            }
        }

        // on the window, so Alt+Up and Alt+Down also work right after a click on Move Up or Move Down
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.System && (e.SystemKey == Key.Up || e.SystemKey == Key.Down) && Keyboard.Modifiers == ModifierKeys.Alt)
            {
                MoveSelected(e.SystemKey == Key.Up ? -1 : 1);
                e.Handled = true;
            }
        }

        private void doneButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }

        private void cancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        public class FolderRow : INotifyPropertyChanged
        {
            public string Path { get; }
            public bool Exists { get; }
            public Visibility MissingVisibility => Exists ? Visibility.Collapsed : Visibility.Visible;

            private string number;
            public string Number
            {
                get => number;
                set
                {
                    if (number == value)
                        return;
                    number = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Number)));
                }
            }

            public event PropertyChangedEventHandler PropertyChanged;

            public FolderRow(string path)
            {
                Path = path;
                Exists = Directory.Exists(path);
            }
        }
    }
}
