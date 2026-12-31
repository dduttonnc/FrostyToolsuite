using Frosty.Controls;
using Frosty.Core;
using GongSolutions.Wpf.DragDrop;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace FrostyEditor.Windows
{
    // [Fork] the player's own groups for the game list, as in the Mod Manager
    public partial class LoadProfileWindow
    {
        private const string SortKey = "ProfileSort";
        private const string CategoryNamesKey = "ProfileCategories";
        private const string CategoryAssignmentsKey = "ProfileCategoryAssignments";
        private const string FoldedCategoriesKey = "ProfileFoldedCategories";
        private const string ManualOrderKey = "ProfileManualOrder";
        private const string TookKey = "ProfileTookManagerSettings";
        internal const string CategoryDragFormat = "FrostyProfileCategory";
        // a locked group in the Mod Manager
        private const string NotSupportedCategory = "Not Supported";
        internal const string UncategorizedCategory = "Uncategorized";

        private static readonly string[] sorts = { "AToZ", "ZToA", "Added", "Manual" };
        private readonly List<string> categoryNames = new List<string>();
        private readonly Dictionary<string, string> categoryAssignments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> foldedCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> manualOrder = new List<string>();
        private bool settingAllCategories;

        internal bool HasCategories => categoryNames.Count > 0;

        internal bool ManualSort => SortComboBox.SelectedIndex == Array.IndexOf(sorts, "Manual");

        private static bool SameCategory(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static bool IsBuiltInCategory(string name) => SameCategory(name, NotSupportedCategory) || SameCategory(name, UncategorizedCategory);

        private void SetUpCategories()
        {
            GongSolutions.Wpf.DragDrop.DragDrop.SetDragHandler(GameList, new GameDragHandler(this));
            GongSolutions.Wpf.DragDrop.DragDrop.SetDropHandler(GameList, new GameDropHandler(this));
            GameList.ContextMenu = new ContextMenu();
            ReadCategories();
        }

        private void ReadCategories()
        {
            categoryNames.Clear();
            categoryAssignments.Clear();
            manualOrder.Clear();
            foreach (string name in Config.Get<string>(CategoryNamesKey, "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!IsBuiltInCategory(name) && !categoryNames.Any(existing => SameCategory(existing, name)))
                    categoryNames.Add(name);
            }

            foreach (string entry in Config.Get<string>(CategoryAssignmentsKey, "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int split = entry.LastIndexOf(':');
                if (split > 0 && split < entry.Length - 1)
                    categoryAssignments[entry.Substring(0, split)] = entry.Substring(split + 1);
            }

            foldedCategories = new HashSet<string>(Config.Get<string>(FoldedCategoriesKey, "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
            manualOrder.AddRange(Config.Get<string>(ManualOrderKey, "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
        }

        // [Fork] the first time, the categories and the order of the games come from the Mod Manager
        private static void TakeManagerSettings()
        {
            string[] keys = { CategoryNamesKey, CategoryAssignmentsKey, ManualOrderKey, SortKey };
            if (!SharedConfig.Enabled || Config.Get(TookKey, false))
                return;

            Config.Add(TookKey, true);
            if (ManagerConfig() is Config manager && keys.All(key => Config.Get<string>(key, null) == null))
            {
                foreach (string key in keys)
                {
                    if (manager.GlobalOptions.TryGetValue(key, out object value) && value is string text && text.Length > 0)
                        Config.Add(key, text);
                }
            }
            Config.Save();
        }

        private static Config ManagerConfig()
        {
            try
            {
                string path = Path.Combine(Frosty.Core.App.GlobalSettingsPath, "manager_config.json");
                return File.Exists(path) ? JsonConvert.DeserializeObject<Config>(File.ReadAllText(path)) : null;
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("The Mod Manager's settings couldn't be read: {0}", e.Message);
                return null;
            }
        }

        internal string CategoryOf(FrostyConfiguration game)
        {
            if (game.ProfileName != null && categoryAssignments.TryGetValue(game.ProfileName, out string category))
            {
                string name = categoryNames.FirstOrDefault(existing => SameCategory(existing, category));
                if (name != null)
                    return name;
            }
            return UncategorizedCategory;
        }

        // no groups at all until there's a category to show, so the list looks as it always did
        private void ApplyCategories()
        {
            bool grouped = HasCategories;

            using (GameList.Items.DeferRefresh())
            {
                GameList.Items.GroupDescriptions.Clear();
                if (grouped)
                {
                    // named up front so an empty category still shows and can take a game
                    PropertyGroupDescription groups = new PropertyGroupDescription(null, new GameCategoryConverter(this), StringComparison.OrdinalIgnoreCase);
                    // the player's order; Sort only orders the games inside each category
                    foreach (string name in categoryNames)
                        groups.GroupNames.Add(name);
                    if (games.Any(x => CategoryOf(x) == UncategorizedCategory))
                        groups.GroupNames.Add(UncategorizedCategory);
                    GameList.Items.GroupDescriptions.Add(groups);
                }
            }

            foreach (Button button in new[] { SplitExpandAllButton, SplitCollapseAllButton, ShelvesExpandAllButton, ShelvesCollapseAllButton })
                button.Visibility = grouped ? Visibility.Visible : Visibility.Collapsed;
            ApplySort();
        }

        // Manual keeps the order the player dragged the games into
        private void ApplySort()
        {
            string sort = sorts[Math.Max(0, SortComboBox.SelectedIndex)];
            // filled from the order shown before, so switching to Manual keeps it
            if (sort == "Manual" && FillManualOrder())
                SaveManualOrder();

            ListCollectionView view = (ListCollectionView)CollectionViewSource.GetDefaultView(games);
            using (view.DeferRefresh())
            {
                view.CustomSort = null;
                view.SortDescriptions.Clear();
                if (sort == "Manual")
                {
                    view.CustomSort = new ManualGameOrder(this);
                }
                else if (sort != "Added")
                {
                    view.SortDescriptions.Add(new SortDescription(nameof(FrostyConfiguration.GameName), sort == "ZToA" ? ListSortDirection.Descending : ListSortDirection.Ascending));
                }
            }
        }

        // games without a place yet keep the order they're shown in
        private bool FillManualOrder()
        {
            bool added = false;
            foreach (FrostyConfiguration game in GameList.Items.OfType<FrostyConfiguration>())
            {
                if (game.ProfileName != null && !manualOrder.Contains(game.ProfileName, StringComparer.OrdinalIgnoreCase))
                {
                    manualOrder.Add(game.ProfileName);
                    added = true;
                }
            }
            return added;
        }

        internal int ManualIndex(FrostyConfiguration game)
        {
            int index = manualOrder.FindIndex(x => string.Equals(x, game.ProfileName, StringComparison.OrdinalIgnoreCase));
            return index < 0 ? manualOrder.Count + games.IndexOf(game) : index;
        }

        private void SaveManualOrder()
        {
            Config.Add(ManualOrderKey, string.Join("|", manualOrder));
            Config.Save();
        }

        private void SaveCategories()
        {
            Config.Add(CategoryNamesKey, string.Join("|", categoryNames));
            Config.Add(CategoryAssignmentsKey, string.Join("|", categoryAssignments.Select(pair => pair.Key + ":" + pair.Value)));
            Config.Add(FoldedCategoriesKey, string.Join("|", foldedCategories));
            Config.Save();

            object selected = GameList.SelectedItem;
            ApplyCategories();
            GameList.SelectedItem = selected;
            UpdateGameInfo();
        }

        // [Fork] the sort choice is remembered for next time
        private void SortComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            string sort = sorts[Math.Max(0, SortComboBox.SelectedIndex)];
            if (Config.Get(SortKey, "AToZ") != sort)
            {
                Config.Add(SortKey, sort);
                Config.Save();
            }
            ApplySort();
        }

        // dropped on a game while Sort is Manual: it goes before or after that game too
        internal void MoveGame(FrostyConfiguration game, string category, FrostyConfiguration nextTo, bool after)
        {
            if (game == null)
                return;

            if (ManualSort && nextTo != null && nextTo != game)
            {
                FillManualOrder();
                manualOrder.RemoveAll(x => string.Equals(x, game.ProfileName, StringComparison.OrdinalIgnoreCase));
                int index = manualOrder.FindIndex(x => string.Equals(x, nextTo.ProfileName, StringComparison.OrdinalIgnoreCase));
                manualOrder.Insert(index < 0 ? manualOrder.Count : index + (after ? 1 : 0), game.ProfileName);
                SaveManualOrder();
            }

            if (category != null && !SameCategory(CategoryOf(game), category))
            {
                MoveToCategory(game, category);
                return;
            }

            object selected = GameList.SelectedItem;
            ApplySort();
            GameList.SelectedItem = selected;
        }

        internal void MoveToCategory(FrostyConfiguration game, string category)
        {
            if (game == null || SameCategory(CategoryOf(game), category))
                return;

            if (SameCategory(category, UncategorizedCategory))
                categoryAssignments.Remove(game.ProfileName);
            else
                categoryAssignments[game.ProfileName] = category;

            // the game shows where it went
            foldedCategories.Remove(category);
            SaveCategories();
        }

        private string AskCategoryName(string title, string current)
        {
            // the lists of names are kept with | and : between them
            NameWindow window = new NameWindow(title, "Name of the category:", current ?? "", name => IsBuiltInCategory(name) ? "Frosty makes that category itself. Please pick another name."
                : name.IndexOfAny(new[] { '|', ':' }) >= 0 ? "The name can't have | or : in it."
                : current != null && !SameCategory(name, current) && categoryNames.Any(x => SameCategory(x, name)) ? "There's already a category with that name." : null) { Owner = this };
            return window.ShowDialog() == true ? window.PickedName : null;
        }

        private void NewCategory(FrostyConfiguration moveIn)
        {
            string name = AskCategoryName("New Category", null);
            if (string.IsNullOrEmpty(name))
                return;

            string existing = categoryNames.FirstOrDefault(x => SameCategory(x, name));
            if (existing == null)
                categoryNames.Add(name);
            name = existing ?? name;

            if (moveIn != null)
                categoryAssignments[moveIn.ProfileName] = name;
            foldedCategories.Remove(name);
            SaveCategories();
        }

        private void RenameCategory(string oldName)
        {
            string newName = AskCategoryName("Rename Category", oldName);
            if (string.IsNullOrEmpty(newName) || newName == oldName)
                return;

            int index = categoryNames.FindIndex(x => SameCategory(x, oldName));
            if (index < 0)
                return;
            categoryNames[index] = newName;

            foreach (string profile in categoryAssignments.Where(pair => SameCategory(pair.Value, oldName)).Select(pair => pair.Key).ToList())
                categoryAssignments[profile] = newName;
            if (foldedCategories.Remove(oldName))
                foldedCategories.Add(newName);
            SaveCategories();
        }

        // its games go back to Uncategorized
        private void DeleteCategory(string name)
        {
            categoryNames.RemoveAll(x => SameCategory(x, name));
            foreach (string profile in categoryAssignments.Where(pair => SameCategory(pair.Value, name)).Select(pair => pair.Key).ToList())
                categoryAssignments.Remove(profile);
            foldedCategories.Remove(name);
            SaveCategories();
        }

        private void MoveCategory(string name, int by)
        {
            int index = categoryNames.FindIndex(x => SameCategory(x, name));
            if (index < 0 || index + by < 0 || index + by >= categoryNames.Count)
                return;
            categoryNames.RemoveAt(index);
            categoryNames.Insert(index + by, name);
            SaveCategories();
        }

        // dropped on another category it takes that one's place; on Uncategorized or Not Supported it goes last
        internal void PlaceCategory(string name, string target)
        {
            string moving = categoryNames.FirstOrDefault(x => SameCategory(x, name));
            if (moving == null || SameCategory(moving, target))
                return;

            int index = categoryNames.FindIndex(x => SameCategory(x, target));
            categoryNames.Remove(moving);
            categoryNames.Insert(index < 0 ? categoryNames.Count : index, moving);
            SaveCategories();
        }

        private Point? headerDragStart;
        private FrameworkElement draggedHeader;

        private void CategoryHeader_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            headerDragStart = e.GetPosition(this);
            draggedHeader = (FrameworkElement)sender;
        }

        // the game drag leaves the headers out, so they start their own
        private void CategoryHeader_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (headerDragStart == null || e.LeftButton != MouseButtonState.Pressed)
            {
                headerDragStart = null;
                return;
            }

            Vector moved = e.GetPosition(this) - headerDragStart.Value;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;
            headerDragStart = null;

            FrameworkElement header = draggedHeader;
            if (!((header.DataContext as CollectionViewGroup)?.Name is string name) || IsBuiltInCategory(name))
                return;

            header.ReleaseMouseCapture();
            System.Windows.DragDrop.DoDragDrop(header, new DataObject(CategoryDragFormat, name), DragDropEffects.Move);
        }

        private void CategoryExpander_Loaded(object sender, RoutedEventArgs e)
        {
            Expander expander = (Expander)sender;
            if ((expander.DataContext as CollectionViewGroup)?.Name is string name && foldedCategories.Contains(name))
                expander.IsExpanded = false;
        }

        private void CategoryExpander_Toggled(object sender, RoutedEventArgs e)
        {
            Expander expander = (Expander)sender;
            if (e.OriginalSource != sender || settingAllCategories || !((expander.DataContext as CollectionViewGroup)?.Name is string name))
                return;

            if (expander.IsExpanded ? foldedCategories.Remove(name) : foldedCategories.Add(name))
            {
                Config.Add(FoldedCategoriesKey, string.Join("|", foldedCategories));
                Config.Save();
            }
        }

        private void SetAllCategoriesExpanded(bool expanded)
        {
            if (GameList.Items.Groups == null)
                return;

            settingAllCategories = true;
            try
            {
                foreach (CollectionViewGroup group in GameList.Items.Groups.OfType<CollectionViewGroup>())
                {
                    if (group.Name is string name)
                    {
                        if (expanded)
                            foldedCategories.Remove(name);
                        else
                            foldedCategories.Add(name);
                    }
                    if (GameList.ItemContainerGenerator.ContainerFromItem(group) is GroupItem item && FindChild<Expander>(item) is Expander expander)
                        expander.IsExpanded = expanded;
                }
            }
            finally
            {
                settingAllCategories = false;
            }

            Config.Add(FoldedCategoriesKey, string.Join("|", foldedCategories));
            Config.Save();
        }

        private void ExpandAllCategoriesButton_Click(object sender, RoutedEventArgs e) => SetAllCategoriesExpanded(true);

        private void CollapseAllCategoriesButton_Click(object sender, RoutedEventArgs e) => SetAllCategoriesExpanded(false);

        private void NewCategoryButton_Click(object sender, RoutedEventArgs e) => NewCategory(null);

        private static T FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                if (child is T found)
                    return found;
                if (FindChild<T>(child) is T deeper)
                    return deeper;
            }
            return null;
        }

        private static T FindParent<T>(DependencyObject source) where T : DependencyObject
        {
            while (source != null)
            {
                if (source is T found)
                    return found;
                source = ((source is Visual) ? VisualTreeHelper.GetParent(source) : null) ?? LogicalTreeHelper.GetParent(source);
            }
            return null;
        }

        // built each time it opens: on a game, on a category header, or on empty space
        private void GameList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            DependencyObject source = e.OriginalSource as DependencyObject;
            FrostyConfiguration game = (FindParent<ListBoxItem>(source)?.DataContext) as FrostyConfiguration;
            string category = game != null ? CategoryOf(game) : (FindParent<GroupItem>(source)?.DataContext as CollectionViewGroup)?.Name as string;

            ContextMenu menu = GameList.ContextMenu;
            menu.Items.Clear();

            if (game != null)
            {
                MenuItem move = new MenuItem { Header = "Move to Category" };
                foreach (string name in categoryNames.Append(UncategorizedCategory))
                {
                    string target = name;
                    MenuItem item = new MenuItem { Header = target.Replace("_", "__"), IsChecked = SameCategory(category, target), IsEnabled = !SameCategory(category, target) };
                    item.Click += (s, a) => MoveToCategory(game, target);
                    move.Items.Add(item);
                }
                move.Items.Add(new Separator());
                move.Items.Add(CategoryMenuItem("New Category...", () => NewCategory(game)));
                menu.Items.Add(move);
            }
            else
            {
                menu.Items.Add(CategoryMenuItem("New Category...", () => NewCategory(null)));
            }

            if (category != null && !IsBuiltInCategory(category))
            {
                int index = categoryNames.FindIndex(x => SameCategory(x, category));
                menu.Items.Add(new Separator());
                MenuItem up = CategoryMenuItem("Move Category Up", () => MoveCategory(category, -1));
                up.IsEnabled = index > 0;
                menu.Items.Add(up);
                MenuItem down = CategoryMenuItem("Move Category Down", () => MoveCategory(category, 1));
                down.IsEnabled = index >= 0 && index < categoryNames.Count - 1;
                menu.Items.Add(down);
                menu.Items.Add(new Separator());
                menu.Items.Add(CategoryMenuItem("Rename Category...", () => RenameCategory(category)));
                MenuItem delete = CategoryMenuItem("Delete Category", () => DeleteCategory(category));
                delete.ToolTip = "Removes this category. Its games go to Uncategorized.";
                menu.Items.Add(delete);
            }

            if (GameList.Items.Groups != null && GameList.Items.Groups.Count > 0)
            {
                menu.Items.Add(new Separator());
                menu.Items.Add(CategoryMenuItem("Expand All Categories", () => SetAllCategoriesExpanded(true)));
                menu.Items.Add(CategoryMenuItem("Collapse All Categories", () => SetAllCategoriesExpanded(false)));
            }
        }

        private static MenuItem CategoryMenuItem(string header, Action click)
        {
            MenuItem item = new MenuItem { Header = header };
            item.Click += (s, e) => click();
            return item;
        }
    }

    // [Fork] the category a game is listed under
    public class GameCategoryConverter : IValueConverter
    {
        private readonly LoadProfileWindow window;

        public GameCategoryConverter(LoadProfileWindow window) => this.window = window;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is FrostyConfiguration game ? window.CategoryOf(game) : LoadProfileWindow.UncategorizedCategory;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    // [Fork] nothing drags until there's a category or a Manual sort
    public class GameDragHandler : DefaultDragHandler
    {
        private readonly LoadProfileWindow window;

        public GameDragHandler(LoadProfileWindow window) => this.window = window;

        public override bool CanStartDrag(IDragInfo dragInfo)
        {
            // pressed on a header, the nearest game would come along
            if (!(dragInfo.VisualSourceItem is Visual row) || !(dragInfo.VisualSource.InputHitTest(dragInfo.DragStartPosition) is Visual pressed) || !row.IsAncestorOf(pressed))
                return false;
            return (window.HasCategories || window.ManualSort) && dragInfo.SourceItem is FrostyConfiguration && base.CanStartDrag(dragInfo);
        }
    }

    // [Fork] a game dropped on a category or a game in it moves there; with Manual sort it takes the target game's place, and a dragged header the other category's
    public class GameDropHandler : DefaultDropHandler
    {
        private readonly LoadProfileWindow window;

        public GameDropHandler(LoadProfileWindow window) => this.window = window;

        private static string DraggedCategory(IDropInfo dropInfo)
        {
            return (dropInfo.Data as IDataObject)?.GetDataPresent(LoadProfileWindow.CategoryDragFormat) == true ? (dropInfo.Data as IDataObject).GetData(LoadProfileWindow.CategoryDragFormat) as string : null;
        }

        private bool TryGetTarget(IDropInfo dropInfo, out FrostyConfiguration game, out string category, out FrostyConfiguration nextTo)
        {
            game = dropInfo.Data as FrostyConfiguration;
            category = dropInfo.TargetGroup?.Name as string;
            nextTo = window.ManualSort ? dropInfo.TargetItem as FrostyConfiguration : null;
            if (nextTo == game)
                nextTo = null;

            if (game == null)
                return false;
            return nextTo != null || (category != null && !string.Equals(category, window.CategoryOf(game), StringComparison.OrdinalIgnoreCase));
        }

        public override void DragOver(IDropInfo dropInfo)
        {
            string draggedCategory = DraggedCategory(dropInfo);
            if (draggedCategory != null)
            {
                bool moves = dropInfo.TargetGroup?.Name is string target && !string.Equals(target, draggedCategory, StringComparison.OrdinalIgnoreCase);
                dropInfo.Effects = moves ? DragDropEffects.Move : DragDropEffects.None;
                return;
            }

            if (TryGetTarget(dropInfo, out _, out _, out FrostyConfiguration nextTo))
            {
                dropInfo.Effects = DragDropEffects.Move;
                dropInfo.DropTargetAdorner = nextTo != null ? DropTargetAdorners.Insert : DropTargetAdorners.Highlight;
            }
            else
            {
                dropInfo.Effects = DragDropEffects.None;
            }
        }

        public override void Drop(IDropInfo dropInfo)
        {
            string draggedCategory = DraggedCategory(dropInfo);
            if (draggedCategory != null)
            {
                if (dropInfo.TargetGroup?.Name is string target)
                    window.PlaceCategory(draggedCategory, target);
                return;
            }

            if (TryGetTarget(dropInfo, out FrostyConfiguration game, out string category, out FrostyConfiguration nextTo))
                window.MoveGame(game, category, nextTo, dropInfo.InsertPosition.HasFlag(RelativeInsertPosition.AfterTargetItem));
        }
    }

    // [Fork] Manual sort: the order the player dragged the games into
    public class ManualGameOrder : System.Collections.IComparer
    {
        private readonly LoadProfileWindow window;

        public ManualGameOrder(LoadProfileWindow window) => this.window = window;

        public int Compare(object x, object y)
        {
            if (!(x is FrostyConfiguration a) || !(y is FrostyConfiguration b))
                return 0;
            return window.ManualIndex(a).CompareTo(window.ManualIndex(b));
        }
    }
}
