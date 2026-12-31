using Frosty.Controls;
using Frosty.Core.Commands;
using Frosty.Core.Controls;
using FrostySdk;
using FrostySdk.IO;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using FrostySdk.Managers.Entries;

namespace Frosty.Core.Windows
{
    class AssetInstanceInfo
    {
        public string Id { get; set; }
        public string Type { get; set; }
        public string Guid { get; set; }
        public object Data { get; private set; }

        public AssetInstanceInfo(dynamic inData)
        {
            Type type = inData.GetType();
            Id = inData.__Id;
            Type = type.Name;
            Guid = inData.GetInstanceGuid().ToString();
            Data = inData;
        }
    }

    /// <summary>
    /// Interaction logic for AssetInstancesWindow.xaml
    /// </summary>
    public partial class AssetInstancesWindow
    {
        public object SelectedItem { get; private set; }
        public ItemDoubleClickCommand DoubleClickCommand { get; private set; }
        public List<object> NewlyCreatedObjects { get; private set; } = new List<object>();
        public List<object> DeletedObjects { get; private set; } = new List<object>();
        public bool Modified { get; private set; } = false;

        private GridViewColumnHeader lastSortHeader;
        private ListSortDirection lastSortDirection;
        private string filterText = "";
        private ObservableCollection<AssetInstanceInfo> instances;
        private object rootObject;
        private EbxAsset asset;
        private EbxAssetEntry entry;
        private bool isReadOnly;
        private readonly ListBox list;

        public static readonly DependencyProperty SortProperty = DependencyProperty.Register("Sort", typeof(string), typeof(AssetInstancesWindow), new FrameworkPropertyMetadata("", (o, e) => ((AssetInstancesWindow)o).SortRows()));
        public string Sort
        {
            get => (string)GetValue(SortProperty);
            set => SetValue(SortProperty, value);
        }

        public AssetInstancesWindow(IEnumerable objects, object inSelected, EbxAsset inAsset, EbxAssetEntry inEntry, bool inIsReadOnly)
        {
            InitializeComponent();
            isReadOnly = inIsReadOnly;
            DoubleClickCommand = new ItemDoubleClickCommand(DoubleClickSelectedAsset);

            bool isUnreal = EditorLook.GetIsUnreal(this);
            list = isUnreal ? rowList : instancesListView;
            if (isUnreal)
            {
                Title = "View Instances";
                Width = 760;
                Height = 560;
                usualView.Visibility = Visibility.Collapsed;
                unrealView.Visibility = Visibility.Visible;
                ViewList.SetOpenCommand(rowList, DoubleClickCommand);
            }

            instances = new ObservableCollection<AssetInstanceInfo>();
            AssetInstanceInfo selectedInfo = null;

            foreach (object obj in objects)
            {
                AssetInstanceInfo info = new AssetInstanceInfo(obj);
                instances.Add(info);

                if (info.Data == inSelected)
                    selectedInfo = info;
            }

            list.ItemsSource = instances;
            list.Items.Filter = InstanceFilter;
            list.SelectedItem = selectedInfo;
            list.ScrollIntoView(selectedInfo);
            instances.CollectionChanged += (s, e) => ShowCount();
            ShowCount();

            Owner = Application.Current.MainWindow;

            foreach (GridViewColumn column in (instancesListView.View as GridView).Columns)
            {
                GridViewColumnHeader header = column.Header as GridViewColumnHeader;
                header.Click += instancesListView_Click;
            }

            asset = inAsset;
            entry = inEntry;
            rootObject = asset.RootObject;
            
            if (isReadOnly)
            {
                foreach (Button button in new[] { createInstanceButton, deleteInstanceButton, renameInstanceButton, duplicateInstanceButton, createButton, deleteButton, renameButton, duplicateButton })
                    button.IsEnabled = false;
            }
        }

        private void ShowCount()
        {
            string all = instances.Count == 1 ? "1 instance" : $"{instances.Count:N0} instances";
            countText.Text = filterText == "" ? all : $"{instances.Count(InstanceFilter):N0} of {all}";
        }

        private void SortRows()
        {
            list.Items.SortDescriptions.Clear();
            if (Sort != "")
                list.Items.SortDescriptions.Add(new SortDescription(Sort.TrimStart('-'), Sort[0] == '-' ? ListSortDirection.Descending : ListSortDirection.Ascending));
        }

        private void cancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void selectButton_Click(object sender, RoutedEventArgs e)
        {
            if (list.SelectedItem is AssetInstanceInfo info)
                SelectedItem = info.Data;
            DialogResult = true;
            Close();
        }

        private void instancesListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            selectButton.IsEnabled = pickButton.IsEnabled = list.SelectedItem != null;

            // [Editor fix] a change made in a read-only tab would replace the edits of the asset
            bool canEdit = !isReadOnly && list.SelectedItem != null;
            foreach (Button button in new[] { deleteInstanceButton, renameInstanceButton, duplicateInstanceButton, deleteButton, renameButton, duplicateButton })
                button.IsEnabled = canEdit;
        }

        private void instancesListView_Click(object sender, RoutedEventArgs e)
        {
            GridViewColumnHeader column = sender as GridViewColumnHeader;
            if (column.Column == null)
                return;

            string sortBy = column.Tag.ToString();
            ListSortDirection sortDir = ListSortDirection.Ascending;
            if (column == lastSortHeader)
                sortDir = 1 - lastSortDirection;

            instancesListView.Items.SortDescriptions.Clear();
            instancesListView.Items.SortDescriptions.Add(new SortDescription(sortBy, sortDir));
            
            if (lastSortHeader != null)
                lastSortHeader.Column.HeaderTemplate = FindResource("assetListViewNoSorting") as DataTemplate;

            column.Column.HeaderTemplate = (sortDir == ListSortDirection.Ascending)
                ? FindResource("assetListViewAscendingSorting") as DataTemplate
                : FindResource("assetListViewDescendingSorting") as DataTemplate;

            lastSortHeader = column;
            lastSortDirection = sortDir;
        }

        private void DoubleClickSelectedAsset()
        {
            if (list.SelectedItem is AssetInstanceInfo info)
                SelectedItem = info.Data;
            DialogResult = true;
            Close();
        }

        // [Editor fix] the list only changed after Enter or a click somewhere else
        private void Filter_TextChanged(object sender, TextChangedEventArgs e)
        {
            filterText = ((TextBox)sender).Text.ToLower();
            CollectionViewSource.GetDefaultView(instances).Refresh();
            ShowCount();
        }

        private bool InstanceFilter(object item)
        {
            if (string.IsNullOrEmpty(filterText))
                return true;

            string[] arr = filterText.Split(':');
            // [Editor fix] "guid" or "type" without a colon crashed, now it searches the names
            if (arr.Length > 1 && arr[0].Equals("guid"))
                return ((item as AssetInstanceInfo).Guid.IndexOf(arr[1].Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
            else if (arr.Length > 1 && arr[0].Equals("type"))
                return ((item as AssetInstanceInfo).Type.IndexOf(arr[1].Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
            else
                return ((item as AssetInstanceInfo).Id.IndexOf(arr[0].Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void CreateInstanceButton_Click(object sender, RoutedEventArgs e)
        {
            ClassSelector win = new ClassSelector(TypeLibrary.GetTypes("Asset"), allowAssets: true);
            if (win.ShowDialog() == true)
            {
                Type selectedType = win.SelectedClass;
                if (selectedType != null)
                {
                    dynamic obj = TypeLibrary.CreateObject(selectedType.Name);

                    NewlyCreatedObjects.Add(obj);
                    AddRow(obj);
                }
            }
        }

        private void DeleteInstanceButton_Click(object sender, RoutedEventArgs e)
        {
            AssetInstanceInfo selectedObj = list.SelectedItem as AssetInstanceInfo;
            if (selectedObj == null)
                return;

            if (selectedObj.Data == rootObject)
            {
                FrostyMessageBox.Show("Cannot remove the primary instance", "Universal Frosty Editor");
                return;
            }

            // [Editor fix] the asset can't be updated while something links to an instance that is gone
            List<Tuple<object, object>> allLinks = asset.GetLinks(asset.RootObjects.Union(NewlyCreatedObjects).Except(DeletedObjects));
            ILookup<object, object> links = allLinks.ToLookup(l => l.Item1, l => l.Item2);
            ILookup<object, object> users = allLinks.ToLookup(l => l.Item2, l => l.Item1);

            List<object> Follow(ILookup<object, object> next)
            {
                List<object> found = new List<object> { selectedObj.Data };
                HashSet<object> seen = new HashSet<object>(found);
                for (int i = 0; i < found.Count; i++)
                    found.AddRange(next[found[i]].Where(seen.Add));
                return found;
            }

            string Names(List<object> objs)
            {
                string names = string.Join("\r\n", objs.Take(5).Select(o => new AssetInstanceInfo(o)).Select(i => i.Id + " (" + i.Guid + ")"));
                return objs.Count > 5 ? names + "\r\nand " + (objs.Count - 5) + " more" : names;
            }

            // [Editor fix] instances that link here go along when only this one leads to them
            List<object> goAlong = Follow(users);
            if (goAlong.Contains(rootObject) || goAlong.Except(Follow(links)).Any())
            {
                FrostyMessageBox.Show("This instance can't be deleted yet. It is still used by:\r\n\r\n" + Names(users[selectedObj.Data].Where(o => o != selectedObj.Data).ToList()) + "\r\n\r\nRemove it from there or delete those instances first.", "Universal Frosty Editor");
                return;
            }

            List<object> listed = goAlong.Where(o => o != selectedObj.Data && instances.Any(i => i.Data == o)).ToList();
            if (listed.Count > 0 && FrostyMessageBox.Show("Deleting it also deletes these, because nothing else uses them:\r\n\r\n" + Names(listed) + "\r\n\r\nDelete it anyway?", "Universal Frosty Editor", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;

            foreach (object obj in goAlong.Skip(1))
            {
                DeletedObjects.Add(obj);
                instances.Remove(instances.FirstOrDefault(info => info.Data == obj));
            }

            instances.Remove(selectedObj);

            foreach (object obj in NewlyCreatedObjects)
            {
                if (selectedObj.Data == obj)
                {
                    NewlyCreatedObjects.Remove(obj);

                    // [Editor fix] a duplicate is already in the asset
                    DeletedObjects.Add(obj);
                    return;
                }
            }

            DeletedObjects.Add(selectedObj.Data);
            Modified = true;
        }

        private void RenameInstanceButton_Click(object sender, RoutedEventArgs e)
        {
            AssetInstanceInfo selectedObj = list.SelectedItem as AssetInstanceInfo;
            dynamic obj = selectedObj.Data;

            RenameInstanceWindow win = new RenameInstanceWindow(obj.__Id);
            if (win.ShowDialog() == true)
            {
                obj.__Id = win.InstanceName;
                asset.Renames++;
                selectedObj.Id = win.InstanceName;
                list.Items.Refresh();

                Modified = true;
            }
        }

        private void DuplicateInstanceButton_Click(object sender, RoutedEventArgs e)
        {
            AssetInstanceInfo selectedObj = list.SelectedItem as AssetInstanceInfo;
            dynamic obj = selectedObj.Data;
            List<object> oldObjs = asset.Objects.ToList();

            bool copied = false;
            FrostyTaskWindow.Show(this, "Duplicating instance", "This may take a while for large assets", (FrostyTaskWindow owner) =>
            {
                FrostyClipboard.Current.SetData(obj);
                obj = FrostyClipboard.Current.GetData(asset, entry);
                copied = true;
            });

            // [Editor fix] a failed copy must not add the original a second time
            if (!copied)
                return;

            // [Editor fix] a parent that was copied along would block Delete, and take the new instance with it later
            object[] copy = { obj };
            foreach (object extra in asset.Objects.Except(oldObjs).Except(copy).Except(asset.GetLinks(copy).Select(l => l.Item2)).ToList())
            {
                while (asset.Objects.Contains(extra))
                    asset.RemoveObject(extra);
            }

            NewlyCreatedObjects.Add(obj);
            AddRow(obj);
        }

        private void AddRow(object obj)
        {
            AssetInstanceInfo info = new AssetInstanceInfo(obj);
            instances.Add(info);
            Modified = true;
            if (list != rowList || !InstanceFilter(info))
                return;
            list.SelectedItem = info;
            list.ScrollIntoView(info);
        }
    }
}
