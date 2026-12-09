using Frosty.Controls;
using Ookii.Dialogs.Wpf;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
            folderList.ItemsSource = folders;
            UpdateButtons();
        }

        private List<FolderRow> Selected => folderList.SelectedItems.OfType<FolderRow>().ToList();

        private void UpdateButtons()
        {
            int count = Selected.Count;
            changeButton.IsEnabled = count == 1;
            removeButton.IsEnabled = count > 0;
            openButton.IsEnabled = Selected.Any(folder => folder.Exists);
        }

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

        public class FolderRow
        {
            public string Path { get; }
            public bool Exists { get; }
            public Visibility MissingVisibility => Exists ? Visibility.Collapsed : Visibility.Visible;

            public FolderRow(string path)
            {
                Path = path;
                Exists = Directory.Exists(path);
            }
        }
    }
}
