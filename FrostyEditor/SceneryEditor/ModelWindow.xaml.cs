using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Frosty.Controls;
using Frosty.Core;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    public partial class ModelWindow : FrostyDockableWindow
    {
        private const string All = "All Models";
        private const string Recent = "Recently Used";
        private const string RecentOption = "SceneryEditorRecentModels";
        private const string GroupOption = "SceneryEditorModelGroup";
        private const int MostRecent = 30;

        public class Group
        {
            public string Name { get; }
            public int Count { get; }
            public double Opacity => Count == 0 ? 0.4 : 1;

            public Group(string name, int count)
            {
                Name = name;
                Count = count;
            }
        }

        private readonly List<EbxAssetEntry> models;
        private readonly List<EbxAssetEntry> recent;
        private readonly HashSet<string> groups;
        private string group = All;
        private bool isListing;

        public EbxAssetEntry Model => modelList.SelectedItem as EbxAssetEntry;

        public ModelWindow(List<EbxAssetEntry> inModels, string selected, string room)
        {
            Resources.MergedDictionaries.Add(SceneryEditor.Look);
            InitializeComponent();
            roomText.Text = "For the room " + room + ". These models are loaded while the player is there, others wouldn't show up in the game.";
            models = inModels.OrderBy(m => m.Filename, StringComparer.OrdinalIgnoreCase).ToList();
            recent = RecentNames().Select(n => models.Find(m => m.Name == n)).Where(m => m != null).ToList();
            groups = new HashSet<string>(models.Select(GroupOf)) { All, Recent };
            EbxAssetEntry current = models.Find(m => m.Name == selected);
            string start = current != null ? GroupOf(current) : Config.Get(GroupOption, All);
            group = groups.Contains(start) && (start != Recent || recent.Count != 0) ? start : All;
            List(current);
            Loaded += (s, e) =>
            {
                filterBox.Focus();
                groupList.ScrollIntoView(groupList.SelectedItem);
                if (Model != null)
                    modelList.ScrollIntoView(Model);
            };
        }

        private static IEnumerable<string> RecentNames() => Config.Get(RecentOption, "", ConfigScope.Game).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);

        public static void Remember(EbxAssetEntry model)
        {
            Config.Add(RecentOption, string.Join("|", new[] { model.Name }.Concat(RecentNames().Where(n => n != model.Name)).Take(MostRecent)), ConfigScope.Game);
            Config.Save();
        }

        private static string GroupOf(EbxAssetEntry model) => ModelGroups.Of(model.Name);

        // the counts say where the words in the box are found
        private void List(EbxAssetEntry selected)
        {
            string[] words = filterBox.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool Fits(EbxAssetEntry model) => words.All(w => model.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) != -1);
            List<EbxAssetEntry> found = models.Where(Fits).ToList(), foundRecent = recent.Where(Fits).ToList();
            Dictionary<string, int> counts = found.GroupBy(GroupOf).ToDictionary(g => g.Key, g => g.Count());
            counts[All] = found.Count;
            counts[Recent] = foundRecent.Count;
            if (words.Length != 0 && !counts.ContainsKey(group) || group == Recent && foundRecent.Count == 0)
                group = All;

            isListing = true;
            List<Group> rows = new[] { All, Recent }.Concat(ModelGroups.Names).Where(groups.Contains).Select(n => new Group(n, counts.TryGetValue(n, out int count) ? count : 0)).ToList();
            groupList.ItemsSource = rows;
            groupList.SelectedItem = rows.Find(r => r.Name == group);
            List<EbxAssetEntry> shown = group == All ? found : group == Recent ? foundRecent : found.Where(m => GroupOf(m) == group).ToList();
            modelList.ItemsSource = shown;
            modelList.SelectedItem = shown.Contains(selected) ? selected : null;
            isListing = false;
            ShowPicked();
            if (Model != null)
                modelList.ScrollIntoView(Model);
            else if (shown.Count != 0)
                modelList.ScrollIntoView(shown[0]);
        }

        private void ShowPicked()
        {
            EbxAssetEntry model = Model;
            chooseButton.IsEnabled = model != null;
            sizeText.Text = "";
            // the first look at a model reads its files
            if (model != null)
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    if (model == Model)
                        sizeText.Text = SizeOf(model);
                }));
        }

        private static string SizeOf(EbxAssetEntry model)
        {
            Rect3D? box = Surroundings.Describe(null, Guid.Empty, model, Matrix3D.Identity, 0)?.Bounds;
            return box is Rect3D size ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} x {1:0.0} m, {2:0.0} m high", size.SizeX, size.SizeZ, size.SizeY) : "";
        }

        private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => List(Model);

        // down goes from the box into the list
        private void FilterBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Down || modelList.Items.Count == 0)
                return;
            if (Model == null)
                modelList.SelectedIndex = 0;
            modelList.ScrollIntoView(Model);
            modelList.UpdateLayout();
            (modelList.ItemContainerGenerator.ContainerFromItem(Model) as ListBoxItem)?.Focus();
            e.Handled = true;
        }

        private void GroupList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isListing || !(groupList.SelectedItem is Group picked))
                return;
            group = picked.Name;
            Config.Add(GroupOption, group);
            List(Model);
        }

        private void ModelList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!isListing)
                ShowPicked();
        }

        private void ModelList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (Model != null && ItemsControl.ContainerFromElement(modelList, (DependencyObject)e.OriginalSource) is ListBoxItem)
                DialogResult = true;
        }

        private void ChooseButton_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
