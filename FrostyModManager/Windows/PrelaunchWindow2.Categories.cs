using Frosty.Controls;
using Frosty.Core;
using GongSolutions.Wpf.DragDrop;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace FrostyModManager.Windows
{
    // [DAI fix] Load Profile categories: the player's own groups for the game list, with a locked Not Supported group
    public partial class PrelaunchWindow2
    {
        internal const string CategoryNamesKey = "ProfileCategories";
        private const string CategoryAssignmentsKey = "ProfileCategoryAssignments";
        private const string FoldedCategoriesKey = "ProfileFoldedCategories";
        private const string ManualOrderKey = "ProfileManualOrder";
        internal const string CategoryDragFormat = "FrostyProfileCategory";
        internal const string NotSupportedCategory = "Not Supported";
        internal const string UncategorizedCategory = "Uncategorized";

        private readonly List<string> categoryNames = new List<string>();
        private readonly Dictionary<string, string> categoryAssignments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> foldedCategories;
        private readonly List<string> manualOrder = new List<string>();
        private bool settingAllCategories;

        internal bool HasCategories => categoryNames.Count > 0;

        internal bool ManualSort => SortComboBox.SelectedIndex == Array.IndexOf(profileSorts, "Manual");

        private static bool SameCategory(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static bool IsBuiltInCategory(string name) => SameCategory(name, NotSupportedCategory) || SameCategory(name, UncategorizedCategory);

        private void SetUpCategories()
        {
            GongSolutions.Wpf.DragDrop.DragDrop.SetDragHandler(ConfigurationListView, new GameDragHandler(this));
            GongSolutions.Wpf.DragDrop.DragDrop.SetDropHandler(ConfigurationListView, new GameDropHandler(this));
            ConfigurationListView.ContextMenu = new ContextMenu();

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

        internal string CategoryOf(FrostyConfiguration configuration)
        {
            if (configuration.NotSupported)
                return NotSupportedCategory;
            if (configuration.ProfileName != null && categoryAssignments.TryGetValue(configuration.ProfileName, out string category))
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
            bool grouped = CategoriesShown && (HasCategories || configurations.Any(x => x.NotSupported));

            using (ConfigurationListView.Items.DeferRefresh())
            {
                ConfigurationListView.Items.GroupDescriptions.Clear();
                if (grouped)
                {
                    // named up front so an empty category still shows and can take a game
                    PropertyGroupDescription groups = new PropertyGroupDescription(null, new GameCategoryConverter(this), StringComparison.OrdinalIgnoreCase);
                    // the player's order; Sort only orders the games inside each category
                    foreach (string name in categoryNames)
                        groups.GroupNames.Add(name);
                    if (configurations.Any(x => CategoryOf(x) == UncategorizedCategory))
                        groups.GroupNames.Add(UncategorizedCategory);
                    if (configurations.Any(x => x.NotSupported))
                        groups.GroupNames.Add(NotSupportedCategory);
                    ConfigurationListView.Items.GroupDescriptions.Add(groups);
                }
            }

            foreach (Button button in new[] { V3ExpandAllButton, V3CollapseAllButton, V4ExpandAllButton, V4CollapseAllButton })
                button.Visibility = grouped ? Visibility.Visible : Visibility.Collapsed;
            ApplySort();
        }

        // Manual keeps the order the player dragged the games into
        private void ApplySort()
        {
            if (ConfigurationListView.ItemsSource == null)
                return;

            string sort = profileSorts[Math.Max(0, SortComboBox.SelectedIndex)];
            // filled from the order shown before, so switching to Manual keeps it
            if (sort == "Manual" && FillManualOrder())
                SaveManualOrder();

            ListCollectionView view = (ListCollectionView)CollectionViewSource.GetDefaultView(ConfigurationListView.ItemsSource);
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
            foreach (FrostyConfiguration configuration in ConfigurationListView.Items.OfType<FrostyConfiguration>())
            {
                if (configuration.ProfileName != null && !manualOrder.Contains(configuration.ProfileName, StringComparer.OrdinalIgnoreCase))
                {
                    manualOrder.Add(configuration.ProfileName);
                    added = true;
                }
            }
            return added;
        }

        internal int ManualIndex(FrostyConfiguration configuration)
        {
            int index = manualOrder.FindIndex(x => string.Equals(x, configuration.ProfileName, StringComparison.OrdinalIgnoreCase));
            return index < 0 ? manualOrder.Count + configurations.IndexOf(configuration) : index;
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

            object selected = ConfigurationListView.SelectedItem;
            ApplyCategories();
            ConfigurationListView.SelectedItem = selected;
            UpdateGameInfo();
        }

        // dropped on a game while Sort is Manual: it goes before or after that game too
        internal void MoveGame(FrostyConfiguration configuration, string category, FrostyConfiguration nextTo, bool after)
        {
            if (configuration == null || configuration.NotSupported)
                return;

            if (ManualSort && nextTo != null && nextTo != configuration)
            {
                FillManualOrder();
                manualOrder.RemoveAll(x => string.Equals(x, configuration.ProfileName, StringComparison.OrdinalIgnoreCase));
                int index = manualOrder.FindIndex(x => string.Equals(x, nextTo.ProfileName, StringComparison.OrdinalIgnoreCase));
                manualOrder.Insert(index < 0 ? manualOrder.Count : index + (after ? 1 : 0), configuration.ProfileName);
                SaveManualOrder();
            }

            if (category != null && !SameCategory(CategoryOf(configuration), category))
            {
                MoveToCategory(configuration, category);
                return;
            }

            object selected = ConfigurationListView.SelectedItem;
            ApplySort();
            ConfigurationListView.SelectedItem = selected;
        }

        internal void MoveToCategory(FrostyConfiguration configuration, string category)
        {
            if (configuration == null || configuration.NotSupported || SameCategory(category, NotSupportedCategory) || SameCategory(CategoryOf(configuration), category))
                return;

            if (SameCategory(category, UncategorizedCategory))
                categoryAssignments.Remove(configuration.ProfileName);
            else
                categoryAssignments[configuration.ProfileName] = category;

            // the game shows where it went
            foldedCategories.Remove(category);
            SaveCategories();
        }

        private string AskCategoryName(string title, string current)
        {
            while (true)
            {
                SeparatorWindow win = new SeparatorWindow { Title = title, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                if (!string.IsNullOrEmpty(current))
                    win.nameSeparatorTextBox.WatermarkText = "";
                win.nameSeparatorTextBox.Text = current ?? "";
                win.Loaded += (s, e) =>
                {
                    win.nameSeparatorTextBox.Focus();
                    win.nameSeparatorTextBox.SelectAll();
                };
                if (win.ShowDialog() != true)
                    return null;

                string name = win.NameSeparator.Trim();
                if (!IsBuiltInCategory(name))
                    return name;

                FrostyMessageBox.Show($"\"{name}\" is a category Frosty makes itself. Please pick another name.", "Universal Frosty Mod Manager");
                current = name;
            }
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

            if (moveIn != null && !moveIn.NotSupported)
                categoryAssignments[moveIn.ProfileName] = name;
            foldedCategories.Remove(name);
            SaveCategories();
        }

        private void RenameCategory(string oldName)
        {
            string newName = AskCategoryName("Rename Category", oldName);
            if (string.IsNullOrEmpty(newName) || newName == oldName)
                return;

            if (!SameCategory(newName, oldName) && categoryNames.Any(x => SameCategory(x, newName)))
            {
                FrostyMessageBox.Show($"There's already a category called \"{newName}\".", "Universal Frosty Mod Manager");
                return;
            }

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

        private void CategoryHeader_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            headerDragStart = e.GetPosition(this);
        }

        // headers are buttons, which the game drag ignores, so they start their own drag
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

            FrameworkElement header = (FrameworkElement)sender;
            if (!((header.DataContext as CollectionViewGroup)?.Name is string name) || IsBuiltInCategory(name))
                return;

            header.ReleaseMouseCapture();
            System.Windows.DragDrop.DoDragDrop(header, new DataObject(CategoryDragFormat, name), DragDropEffects.Move);
        }

        private void CategoryExpander_Loaded(object sender, RoutedEventArgs e)
        {
            Expander expander = (Expander)sender;
            if ((expander.DataContext as CollectionViewGroup)?.Name is string name && foldedCategories != null && foldedCategories.Contains(name))
                expander.IsExpanded = false;
        }

        private void CategoryExpander_Toggled(object sender, RoutedEventArgs e)
        {
            Expander expander = (Expander)sender;
            if (e.OriginalSource != sender || settingAllCategories || foldedCategories == null || !((expander.DataContext as CollectionViewGroup)?.Name is string name))
                return;

            if (expander.IsExpanded ? foldedCategories.Remove(name) : foldedCategories.Add(name))
            {
                Config.Add(FoldedCategoriesKey, string.Join("|", foldedCategories));
                Config.Save();
            }
        }

        private void SetAllCategoriesExpanded(bool expanded)
        {
            if (ConfigurationListView.Items.Groups == null || foldedCategories == null)
                return;

            settingAllCategories = true;
            try
            {
                foreach (CollectionViewGroup group in ConfigurationListView.Items.Groups.OfType<CollectionViewGroup>())
                {
                    if (group.Name is string name)
                    {
                        if (expanded)
                            foldedCategories.Remove(name);
                        else
                            foldedCategories.Add(name);
                    }
                    if (ConfigurationListView.ItemContainerGenerator.ContainerFromItem(group) is GroupItem item && FindChild<Expander>(item) is Expander expander)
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
        private void ConfigurationListView_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (!CategoriesShown)
            {
                e.Handled = true;
                return;
            }

            DependencyObject source = e.OriginalSource as DependencyObject;
            FrostyConfiguration game = (FindParent<ListBoxItem>(source)?.DataContext) as FrostyConfiguration;
            string category = game != null ? CategoryOf(game) : (FindParent<GroupItem>(source)?.DataContext as CollectionViewGroup)?.Name as string;

            ContextMenu menu = ConfigurationListView.ContextMenu;
            menu.Items.Clear();

            if (game != null)
            {
                MenuItem move = new MenuItem { Header = "Move to Category" };
                if (game.NotSupported)
                {
                    move.IsEnabled = false;
                    move.ToolTip = "Games that aren't supported always stay in Not Supported.";
                    ToolTipService.SetShowOnDisabled(move, true);
                }
                else
                {
                    foreach (string name in categoryNames.Append(UncategorizedCategory))
                    {
                        string target = name;
                        MenuItem item = new MenuItem { Header = MainWindow.MenuText(target), IsChecked = SameCategory(category, target), IsEnabled = !SameCategory(category, target) };
                        item.Click += (s, a) => MoveToCategory(game, target);
                        move.Items.Add(item);
                    }
                    move.Items.Add(new Separator());
                    move.Items.Add(CategoryMenuItem("New Category...", () => NewCategory(game)));
                }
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

            if (ConfigurationListView.Items.Groups != null && ConfigurationListView.Items.Groups.Count > 0)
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

    // [DAI fix] the category a game is listed under
    public class GameCategoryConverter : IValueConverter
    {
        private readonly PrelaunchWindow2 window;

        public GameCategoryConverter(PrelaunchWindow2 window) => this.window = window;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is FrostyConfiguration configuration ? window.CategoryOf(configuration) : PrelaunchWindow2.UncategorizedCategory;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    // [DAI fix] games that aren't supported can't be dragged, and nothing drags until there's a category or a Manual sort
    public class GameDragHandler : DefaultDragHandler
    {
        private readonly PrelaunchWindow2 window;

        public GameDragHandler(PrelaunchWindow2 window) => this.window = window;

        public override bool CanStartDrag(IDragInfo dragInfo)
        {
            return window.CategoriesShown && (window.HasCategories || window.ManualSort) && dragInfo.SourceItem is FrostyConfiguration configuration && !configuration.NotSupported && base.CanStartDrag(dragInfo);
        }
    }

    // [DAI fix] a game dropped on a category, or on a game in it, moves there; Not Supported takes no games.
    // With Sort on Manual a game dropped on another game takes its place, and a dragged category header takes the other category's place
    public class GameDropHandler : DefaultDropHandler
    {
        private readonly PrelaunchWindow2 window;

        public GameDropHandler(PrelaunchWindow2 window) => this.window = window;

        private static string DraggedCategory(IDropInfo dropInfo)
        {
            return (dropInfo.Data as IDataObject)?.GetDataPresent(PrelaunchWindow2.CategoryDragFormat) == true ? (dropInfo.Data as IDataObject).GetData(PrelaunchWindow2.CategoryDragFormat) as string : null;
        }

        private bool TryGetTarget(IDropInfo dropInfo, out FrostyConfiguration game, out string category, out FrostyConfiguration nextTo)
        {
            game = dropInfo.Data as FrostyConfiguration;
            category = dropInfo.TargetGroup?.Name as string;
            nextTo = window.ManualSort ? dropInfo.TargetItem as FrostyConfiguration : null;
            if (nextTo == game)
                nextTo = null;

            if (game == null || game.NotSupported || string.Equals(category, PrelaunchWindow2.NotSupportedCategory, StringComparison.OrdinalIgnoreCase))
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

    // [DAI fix] Manual sort: the order the player dragged the games into
    public class ManualGameOrder : System.Collections.IComparer
    {
        private readonly PrelaunchWindow2 window;

        public ManualGameOrder(PrelaunchWindow2 window) => this.window = window;

        public int Compare(object x, object y)
        {
            if (!(x is FrostyConfiguration a) || !(y is FrostyConfiguration b))
                return 0;
            return window.ManualIndex(a).CompareTo(window.ManualIndex(b));
        }
    }
}
