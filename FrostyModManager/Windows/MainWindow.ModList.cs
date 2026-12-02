using Frosty.Core;
using Frosty.Core.Mod;
using GongSolutions.Wpf.DragDrop;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.ComponentModel;

namespace FrostyModManager
{
    // [DAI fix] Available Mods: groups ignore upper and lower case, column widths and folded groups are remembered
    public partial class MainWindow
    {
        private const string ColumnWidthsKey = "AvailableModsColumnWidths";
        private const string FoldedGroupsKey = "AvailableModsFoldedGroups";

        private readonly ModCategoryGrouping modCategories = new ModCategoryGrouping();
        private readonly Dictionary<string, double> defaultColumnWidths = new Dictionary<string, double>();
        private HashSet<string> foldedModGroups;

        private void GroupAvailableMods()
        {
            if (foldedModGroups == null)
                foldedModGroups = new HashSet<string>(Config.Get<string>(FoldedGroupsKey, "", ConfigScope.Game).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);

            LoadManualCategories();
            modCategories.Manual = ManualCategories;
            modCategories.Update(availableMods);

            // no property name: the converter gets the mod itself
            PropertyGroupDescription groups = new PropertyGroupDescription(null, modCategories, StringComparison.OrdinalIgnoreCase);
            if (modCategories.Manual)
            {
                // named up front so a category without mods is still shown
                foreach (string name in modCategories.AllNames())
                    groups.GroupNames.Add(name);
            }

            ListCollectionView view = (ListCollectionView)CollectionViewSource.GetDefaultView(availableModsList.ItemsSource);
            using (view.DeferRefresh())
            {
                view.GroupDescriptions.Clear();
                view.GroupDescriptions.Add(groups);
                view.CustomSort = modCategories;
            }

            GongSolutions.Wpf.DragDrop.DragDrop.SetIsDragSource(availableModsList, modCategories.Manual);
            GongSolutions.Wpf.DragDrop.DragDrop.SetIsDropTarget(availableModsList, modCategories.Manual);
        }

        #region -- [DAI fix] Manual categories: the player's own groups instead of the mod authors' --

        private const string ManualCategoriesKey = "ManualModCategories";
        private const string CategoryAssignmentsKey = "ModCategoryAssignments";
        private const string CategoryNamesKey = "ModCategoryNames";
        private const string CategoryAliasesKey = "ModCategoryAliases";
        private const string CategoryMenuTag = "category";

        private bool manualCategoriesLoaded;

        internal bool ManualCategories => Config.Get<bool>(ManualCategoriesKey, false);

        private static bool SameCategory(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private void LoadManualCategories()
        {
            if (manualCategoriesLoaded)
                return;
            manualCategoriesLoaded = true;

            ReadPairs(CategoryAssignmentsKey, modCategories.Assignments, false);
            ReadPairs(CategoryAliasesKey, modCategories.Aliases, true);
            modCategories.ManualNames.AddRange(Config.Get<string>(CategoryNamesKey, "", ConfigScope.Game).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Select(UnescapeName));
        }

        // an author's category can hold any character, the entries are split on |
        private static string EscapeName(string name) => name.Replace("%", "%25").Replace("|", "%7C");
        private static string UnescapeName(string name) => name.Replace("%7C", "|").Replace("%25", "%");

        // a file name has no colon, and neither has a name the player typed, so the colon to split on is the first or the last one
        private static void ReadPairs(string key, Dictionary<string, string> pairs, bool splitAtLast)
        {
            foreach (string entry in Config.Get<string>(key, "", ConfigScope.Game).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int split = splitAtLast ? entry.LastIndexOf(':') : entry.IndexOf(':');
                if (split > 0 && split < entry.Length - 1)
                    pairs[UnescapeName(entry.Substring(0, split))] = UnescapeName(entry.Substring(split + 1));
            }
        }

        private void SaveManualCategories()
        {
            Config.Add(CategoryAssignmentsKey, string.Join("|", modCategories.Assignments.Select(pair => EscapeName(pair.Key) + ":" + EscapeName(pair.Value))), ConfigScope.Game);
            Config.Add(CategoryAliasesKey, string.Join("|", modCategories.Aliases.Select(pair => EscapeName(pair.Key) + ":" + EscapeName(pair.Value))), ConfigScope.Game);
            Config.Add(CategoryNamesKey, string.Join("|", modCategories.ManualNames.Select(EscapeName)), ConfigScope.Game);
            Config.Save();
            GroupAvailableMods();
        }

        internal void AssignModsToCategory(IEnumerable<IFrostyMod> mods, string category)
        {
            if (!ManualCategories || string.IsNullOrWhiteSpace(category))
                return;

            bool changed = false;
            foreach (IFrostyMod mod in mods)
            {
                if (mod?.Filename == null || SameCategory(modCategories.CategoryOf(mod), category))
                    continue;
                modCategories.Assignments[mod.Filename] = category;
                changed = true;
            }

            if (changed)
                SaveManualCategories();
        }

        private string AskCategoryName(string title, string current)
        {
            Windows.SeparatorWindow win = new Windows.SeparatorWindow { Title = title };
            // the greyed out "Name" hint showed on top of a filled in name
            if (!string.IsNullOrEmpty(current))
                win.nameSeparatorTextBox.WatermarkText = "";
            win.nameSeparatorTextBox.Text = current ?? "";
            win.Loaded += (s, e) =>
            {
                win.nameSeparatorTextBox.Focus();
                win.nameSeparatorTextBox.SelectAll();
            };
            return win.ShowDialog() == true ? win.NameSeparator.Trim() : null;
        }

        private void NewCategory(bool moveSelectedMods)
        {
            string name = AskCategoryName("New Category", null);
            if (string.IsNullOrEmpty(name))
                return;

            List<IFrostyMod> mods = moveSelectedMods ? availableModsList.SelectedItems.OfType<IFrostyMod>().ToList() : new List<IFrostyMod>();
            if (!modCategories.AllNames().Any(existing => SameCategory(existing, name)))
                modCategories.ManualNames.Add(name);
            modCategories.Aliases.Remove(name);
            foreach (IFrostyMod mod in mods.Where(mod => mod.Filename != null))
                modCategories.Assignments[mod.Filename] = name;
            SaveManualCategories();
        }

        private void RenameCategory(string oldName)
        {
            string newName = AskCategoryName("Rename Category", oldName);
            if (string.IsNullOrEmpty(newName) || newName == oldName)
                return;

            foreach (string file in modCategories.Assignments.Where(pair => SameCategory(pair.Value, oldName)).Select(pair => pair.Key).ToList())
                modCategories.Assignments[file] = newName;
            // mods whose author used the old name follow it, also ones installed later
            modCategories.Aliases.Remove(newName);
            if (!SameCategory(oldName, newName))
                modCategories.Aliases[oldName] = newName;

            modCategories.ManualNames.RemoveAll(name => SameCategory(name, oldName) || SameCategory(name, newName));
            modCategories.ManualNames.Add(newName);

            if (foldedModGroups != null && foldedModGroups.Remove(oldName))
            {
                foldedModGroups.Add(newName);
                Config.Add(FoldedGroupsKey, string.Join("|", foldedModGroups), ConfigScope.Game);
            }
            SaveManualCategories();
        }

        // the default category only holds mods without one, so it can go once the player's own mods are out of it
        private bool CanDeleteCategory(string name)
        {
            return !SameCategory(name, ModCategoryGrouping.DefaultCategory)
                || modCategories.ManualNames.Any(own => SameCategory(own, name))
                || modCategories.Assignments.Values.Any(own => SameCategory(own, name));
        }

        // mods the player moved in go back to their author's category, mods the author put in it go to the default category
        private void DeleteCategory(string name)
        {
            foreach (string file in modCategories.Assignments.Where(pair => SameCategory(pair.Value, name)).Select(pair => pair.Key).ToList())
                modCategories.Assignments.Remove(file);
            modCategories.ManualNames.RemoveAll(own => SameCategory(own, name));
            if (!SameCategory(name, ModCategoryGrouping.DefaultCategory))
                modCategories.Aliases[name] = ModCategoryGrouping.DefaultCategory;

            if (foldedModGroups != null && foldedModGroups.Remove(name))
                Config.Add(FoldedGroupsKey, string.Join("|", foldedModGroups), ConfigScope.Game);
            SaveManualCategories();
        }

        private void SetManualCategories(bool manual)
        {
            Config.Add(ManualCategoriesKey, manual);
            Config.Save();
            GroupAvailableMods();
        }

        // the category part of the Available Mods right-click menu, rebuilt each time it opens
        private void BuildCategoryMenu(DependencyObject clicked)
        {
            ContextMenu menu = availableModsList.ContextMenu;
            for (int i = menu.Items.Count - 1; i >= 0; i--)
            {
                if ((menu.Items[i] as FrameworkElement)?.Tag as string == CategoryMenuTag)
                    menu.Items.RemoveAt(i);
            }

            bool manual = ManualCategories;
            if (manual)
            {
                DependencyObject container = clicked != null ? ItemsControl.ContainerFromElement(availableModsList, clicked) : null;
                string header = ((container as GroupItem)?.DataContext as CollectionViewGroup)?.Name as string;

                if (container is ListViewItem && availableModsList.SelectedItems.Count > 0)
                {
                    MenuItem move = CategoryMenuItem("Move to Category", null);
                    foreach (string name in modCategories.AllNames())
                    {
                        string target = name;
                        move.Items.Add(CategoryMenuItem(name, () => AssignModsToCategory(availableModsList.SelectedItems.OfType<IFrostyMod>().ToList(), target)));
                    }
                    move.Items.Add(new Separator());
                    move.Items.Add(CategoryMenuItem("New Category...", () => NewCategory(true)));
                    menu.Items.Add(move);
                }
                else if (header != null)
                {
                    menu.Items.Add(CategoryMenuItem("Rename Category...", () => RenameCategory(header)));
                    MenuItem delete = CategoryMenuItem("Delete Category", () => DeleteCategory(header));
                    delete.IsEnabled = CanDeleteCategory(header);
                    delete.ToolTip = "Removes this category. Mods you moved into it go back to the category their author gave them. Mods their author put in it go to " + ModCategoryGrouping.DefaultCategory + ".";
                    ToolTipService.SetShowOnDisabled(delete, true);
                    menu.Items.Add(delete);
                }

                menu.Items.Add(CategoryMenuItem("New Category...", () => NewCategory(false)));
                menu.Items.Add(new Separator { Tag = CategoryMenuTag });
            }

            menu.Items.Add(CategoryMenuItem("Expand All Categories", () => SetAllModGroupsExpanded(true)));
            menu.Items.Add(CategoryMenuItem("Collapse All Categories", () => SetAllModGroupsExpanded(false)));
            menu.Items.Add(new Separator { Tag = CategoryMenuTag });

            MenuItem mode = CategoryMenuItem("Manual Categories", () => SetManualCategories(!manual));
            mode.IsChecked = manual;
            mode.ToolTip = "Group this list by categories you make yourself instead of the ones the mod authors set. Also under Options > Main Window.";
            menu.Items.Add(mode);
        }

        private static MenuItem CategoryMenuItem(string header, Action click)
        {
            MenuItem item = new MenuItem { Header = header, Tag = CategoryMenuTag };
            if (click != null)
                item.Click += (s, e) => click();
            return item;
        }

        #endregion

        private void ModGroup_Loaded(object sender, RoutedEventArgs e)
        {
            Expander expander = (Expander)sender;
            if (IsAvailableModsGroup(expander, out string name) && availableModsFilterTextBox.Text == "" && foldedModGroups.Contains(name))
                expander.IsExpanded = false;
        }

        private void ModGroup_Toggled(object sender, RoutedEventArgs e)
        {
            Expander expander = (Expander)sender;

            // not a mod collection's own expander, and not while a search shows every group open
            if (e.OriginalSource != sender || !expander.IsLoaded || availableModsFilterTextBox.Text != "" || !IsAvailableModsGroup(expander, out string name))
                return;

            if (expander.IsExpanded ? foldedModGroups.Remove(name) : foldedModGroups.Add(name))
                Config.Add(FoldedGroupsKey, string.Join("|", foldedModGroups), ConfigScope.Game);
        }

        // Expand All and Collapse All; each group's Expanded or Collapsed event remembers it, except while searching
        private void SetAllModGroupsExpanded(bool expanded)
        {
            ICollectionView view = CollectionViewSource.GetDefaultView(availableModsList.ItemsSource);
            if (view?.Groups == null)
                return;

            foreach (object group in view.Groups)
            {
                if (availableModsList.ItemContainerGenerator.ContainerFromItem(group) is GroupItem item && FindExpander(item) is Expander expander)
                    expander.IsExpanded = expanded;
            }
        }

        private static Expander FindExpander(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                if (child is Expander expander)
                    return expander;
                if (FindExpander(child) is Expander found)
                    return found;
            }
            return null;
        }

        private void availableExpandAll_Click(object sender, RoutedEventArgs e) => SetAllModGroupsExpanded(true);

        private void availableCollapseAll_Click(object sender, RoutedEventArgs e) => SetAllModGroupsExpanded(false);

        private bool IsAvailableModsGroup(Expander expander, out string name)
        {
            name = (expander.DataContext as CollectionViewGroup)?.Name as string;
            return name != null && foldedModGroups != null && ItemsControl.ItemsControlFromItemContainer(expander.TemplatedParent) == availableModsList;
        }

        private void LoadColumnWidths()
        {
            string[] saved = Config.Get<string>(ColumnWidthsKey, "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (GridViewColumn column in ((GridView)availableModsList.View).Columns)
            {
                string header = column.Header as string;
                if (header == null)
                    continue;

                defaultColumnWidths[header] = column.Width;
                string entry = saved.FirstOrDefault(s => s.StartsWith(header + "="));
                if (entry != null && double.TryParse(entry.Substring(header.Length + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double width) && width >= 0 && width <= 4000)
                    column.Width = width;
            }
        }

        private void SaveColumnWidths()
        {
            List<string> widths = new List<string>();
            foreach (GridViewColumn column in ((GridView)availableModsList.View).Columns)
            {
                // a double-clicked divider leaves Width unset and the column sized to its content
                double width = double.IsNaN(column.Width) ? column.ActualWidth : column.Width;
                if (column.Header is string header && !double.IsNaN(width))
                    widths.Add(header + "=" + Math.Round(width).ToString(CultureInfo.InvariantCulture));
            }
            Config.Add(ColumnWidthsKey, string.Join("|", widths));
        }

        private void resetColumnsMenuItem_Click(object sender, RoutedEventArgs e)
        {
            foreach (GridViewColumn column in ((GridView)availableModsList.View).Columns)
            {
                if (column.Header is string header && defaultColumnWidths.TryGetValue(header, out double width))
                    column.Width = width;
            }
        }
    }

    // one group per category whatever its upper and lower case, named the way most mods spell it
    internal class ModCategoryGrouping : IValueConverter, IComparer
    {
        private readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Manual categories: the player's category per mod file, and the categories the player made
        public bool Manual { get; set; }
        public Dictionary<string, string> Assignments { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<string> ManualNames { get; } = new List<string>();
        // an author's category the player renamed or deleted, and where its mods are shown instead
        public Dictionary<string, string> Aliases { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // FrostyModDetails gives this to mods without a category
        public const string DefaultCategory = "Misc";

        public void Update(IEnumerable<IFrostyMod> mods)
        {
            names.Clear();
            foreach (IGrouping<string, string> spellings in mods.Select(mod => Clean(RawCategory(mod))).GroupBy(category => category, StringComparer.OrdinalIgnoreCase))
                names[spellings.Key] = spellings.GroupBy(category => category).OrderByDescending(same => same.Count()).ThenBy(same => same.Key, StringComparer.Ordinal).First().Key;

            if (Manual)
            {
                // the player's own spelling wins
                foreach (string name in ManualNames.Select(Clean).Where(name => name != ""))
                    names[name] = name;
            }
        }

        private static string Clean(string category) => (category ?? "").Trim();

        private string RawCategory(IFrostyMod mod)
        {
            if (!Manual)
                return mod?.ModDetails?.Category;
            if (mod?.Filename != null && Assignments.TryGetValue(mod.Filename, out string own))
                return own;

            string category = Clean(mod?.ModDetails?.Category);
            for (int i = 0; i < 8 && Aliases.TryGetValue(category, out string shown); i++)
                category = Clean(shown);
            return category;
        }

        private string NameOf(string category)
        {
            category = Clean(category);
            return names.TryGetValue(category, out string name) ? name : category;
        }

        public string CategoryOf(IFrostyMod mod) => NameOf(RawCategory(mod));

        public List<string> AllNames() => names.Values.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToList();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => CategoryOf(value as IFrostyMod);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;

        public int Compare(object x, object y)
        {
            IFrostyMod a = x as IFrostyMod;
            IFrostyMod b = y as IFrostyMod;

            int result = string.Compare(CategoryOf(a), CategoryOf(b), StringComparison.CurrentCultureIgnoreCase);
            return (result != 0) ? result : string.Compare(a?.ModDetails?.Title, b?.ModDetails?.Title, StringComparison.CurrentCulture);
        }
    }

    // [DAI fix] Manual categories: mods dropped on a category, or on a mod in it, move to that category
    public class AvailableModsDropHandler : DefaultDropHandler
    {
        private static bool TryGetTarget(IDropInfo dropInfo, out MainWindow window, out string category, out List<IFrostyMod> mods)
        {
            window = Application.Current.MainWindow as MainWindow;
            category = dropInfo.TargetGroup?.Name as string;
            mods = dropInfo.Data is IFrostyMod single ? new List<IFrostyMod> { single } : (dropInfo.Data as IEnumerable)?.OfType<IFrostyMod>().ToList();
            return window != null && window.ManualCategories && category != null && mods != null && mods.Count > 0;
        }

        public override void DragOver(IDropInfo dropInfo)
        {
            if (TryGetTarget(dropInfo, out _, out _, out _))
            {
                dropInfo.Effects = DragDropEffects.Move;
                dropInfo.DropTargetAdorner = DropTargetAdorners.Highlight;
            }
            else if ((dropInfo.Data as IDataObject)?.GetDataPresent(DataFormats.FileDrop) == true)
            {
                // mod files dragged in from Explorer are for the window
                dropInfo.Effects = DragDropEffects.Copy;
                dropInfo.NotHandled = true;
            }
        }

        public override void Drop(IDropInfo dropInfo)
        {
            if (TryGetTarget(dropInfo, out MainWindow window, out string category, out List<IFrostyMod> mods))
                window.AssignModsToCategory(mods, category);
            else
                dropInfo.NotHandled = true;
        }
    }
}
