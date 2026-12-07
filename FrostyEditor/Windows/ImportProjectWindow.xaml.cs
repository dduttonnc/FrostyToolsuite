using Frosty.Core;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace FrostyEditor.Windows
{
    // [Editor fix] lists what another project would bring in, so the user can pick
    public partial class ImportProjectWindow
    {
        public sealed class Row : INotifyPropertyChanged
        {
            public ProjectImport.Item Item { get; }
            public string Name => Item.Name;
            public string Type => Item.Type;
            public bool CanImport => Item.Status != ProjectImport.ItemStatus.CantImport;
            public bool IsWarning => Item.Status == ProjectImport.ItemStatus.AlsoEdited || Item.Status == ProjectImport.ItemStatus.CantImport;

            public string StatusText
            {
                get
                {
                    switch (Item.Status)
                    {
                        case ProjectImport.ItemStatus.New: return "New";
                        case ProjectImport.ItemStatus.AlsoEdited: return IsChecked ? "Replaces your edits" : "Keeps your edits";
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
            public bool IsChecked
            {
                get => isChecked;
                set
                {
                    value &= CanImport;
                    if (isChecked == value)
                        return;
                    isChecked = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
                }
            }

            public event PropertyChangedEventHandler PropertyChanged;

            // edits in both projects start unticked, so yours are kept unless you choose otherwise
            public Row(ProjectImport.Item item)
            {
                Item = item;
                isChecked = CanImport && item.Status != ProjectImport.ItemStatus.AlsoEdited;
            }
        }

        public IEnumerable<ProjectImport.Item> Chosen => rows.Where(r => r.IsChecked).Select(r => r.Item);
        public bool MakeBackup => backupCheckBox.IsChecked == true;

        private readonly List<Row> rows;
        private readonly ICollectionView view;
        private readonly int conflicts;

        public ImportProjectWindow(ProjectImport import, bool canBackup)
        {
            InitializeComponent();

            rows = import.Items.Select(i => new Row(i)).ToList();
            foreach (Row row in rows)
                row.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(Row.IsChecked)) UpdateCounts(); };

            view = CollectionViewSource.GetDefaultView(rows);
            itemList.ItemsSource = view;

            conflicts = rows.Count(r => r.Item.Status == ProjectImport.ItemStatus.AlsoEdited);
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

        private void UpdateCounts()
        {
            int count = rows.Count(r => r.IsChecked);
            countText.Text = string.Format("{0} of {1} ticked", count, rows.Count(r => r.CanImport));
            importButton.IsEnabled = count > 0;
        }

        private IEnumerable<Row> Shown => view.Cast<Row>();

        private void filterTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            string filter = filterTextBox.Text.Trim();
            view.Filter = filter == "" ? null : (Predicate<object>)(o => ((Row)o).Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void tickAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (Row row in Shown)
                row.IsChecked = true;
        }

        private void untickAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (Row row in Shown)
                row.IsChecked = false;
        }

        private void overwriteCheckBox_Click(object sender, RoutedEventArgs e)
        {
            bool replace = overwriteCheckBox.IsChecked == true;
            foreach (Row row in rows.Where(r => r.Item.Status == ProjectImport.ItemStatus.AlsoEdited))
                row.IsChecked = replace;
        }

        // Space ticks or unticks the selected rows
        private void itemList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Space || itemList.SelectedItems.Count == 0)
                return;

            List<Row> selected = itemList.SelectedItems.Cast<Row>().ToList();
            bool tick = selected.Any(r => !r.IsChecked);
            foreach (Row row in selected)
                row.IsChecked = tick;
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
