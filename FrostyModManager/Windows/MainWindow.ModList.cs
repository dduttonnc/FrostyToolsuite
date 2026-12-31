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
    // [Fork] Available Mods: groups ignore upper and lower case, column widths and folded groups are remembered
    public partial class MainWindow
    {
        private const string ColumnWidthsKey = "AvailableModsColumnWidths";
        private const string FoldedGroupsKey = "AvailableModsFoldedGroups";

        private readonly ModCategoryGrouping modCategories = new ModCategoryGrouping();
        private readonly Dictionary<string, double> defaultColumnWidths = new Dictionary<string, double>();
        private HashSet<string> foldedModGroups;
        private GridView availableGridView;

        private void GroupAvailableMods()
        {
            if (foldedModGroups == null)
                foldedModGroups = new HashSet<string>(Config.Get<string>(FoldedGroupsKey, "", ConfigScope.Game).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);

            LoadManualCategories();
            modCategories.Manual = ManualCategories;
            modCategories.RootGroup = RootGroupWanted;
            modCategories.RootGroupLast = RootGroupLast;
            ModCategoryGrouping.Nested = modCategories.Manual;
            ModCategoryGrouping.Current = modCategories;
            modCategories.Update(availableMods);

            // no property name: the converter gets the mod itself
            PropertyGroupDescription groups = new PropertyGroupDescription(null, modCategories, StringComparison.OrdinalIgnoreCase) { CustomSort = modCategories.GroupOrder };
            if (modCategories.RootGroup && !V2FlatList)
                groups.GroupNames.Add(ModCategoryGrouping.RootDescriptionCategory);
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
                // [Fork] UIv2 with its category list shows the mods without groups
                if (!V2FlatList)
                    view.GroupDescriptions.Add(groups);
                v2Sort.Grouping = V2FlatList ? null : modCategories;
                view.CustomSort = AvailableModsSort(HasCategoryList ? (IComparer)v2Sort : modCategories);
            }

            GongSolutions.Wpf.DragDrop.DragDrop.SetIsDragSource(availableModsList, modCategories.Manual);
            GongSolutions.Wpf.DragDrop.DragDrop.SetIsDropTarget(availableModsList, modCategories.Manual);
            RefreshV2Categories();
        }

        #region -- [Fork] Manual categories: the player's own groups instead of the mod authors' --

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
            if (!ManualCategories || string.IsNullOrWhiteSpace(category) || IsNotInstalledGroup(category) || IsRootDescriptionGroup(category))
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

            List<IFrostyMod> mods = moveSelectedMods ? availableModsList.SelectedItems.OfType<IFrostyMod>().Distinct().ToList() : new List<IFrostyMod>();
            if (!modCategories.AllNames().Any(existing => SameCategory(existing, name)))
                modCategories.ManualNames.Add(name);
            modCategories.Aliases.Remove(name);
            foreach (IFrostyMod mod in mods.Where(mod => mod.Filename != null))
                modCategories.Assignments[mod.Filename] = name;
            SaveManualCategories();
        }

        // a subcategory is saved as its path, "Armor/Head/Hoods"; names the player types can't hold a /
        private const int MaxCategoryDepth = 5;

        private void NewSubcategory(string parent, bool moveSelectedMods)
        {
            if (ModCategoryGrouping.Depth(parent) >= MaxCategoryDepth)
                return;

            string name = AskCategoryName("New Subcategory in " + ModCategoryGrouping.LastPart(parent), null);
            if (string.IsNullOrEmpty(name))
                return;

            string path = parent + "/" + name;
            List<IFrostyMod> mods = moveSelectedMods ? availableModsList.SelectedItems.OfType<IFrostyMod>().Distinct().ToList() : new List<IFrostyMod>();
            if (!modCategories.ManualNames.Any(existing => SameCategory(existing, path)))
                modCategories.ManualNames.Add(path);
            modCategories.Aliases.Remove(path);
            foreach (IFrostyMod mod in mods.Where(mod => mod.Filename != null))
                modCategories.Assignments[mod.Filename] = path;

            // the new subcategory is shown, so its parents are opened
            if (foldedModGroups != null && foldedModGroups.RemoveWhere(folded => ModCategoryGrouping.IsSameOrInside(path, folded)) > 0)
                Config.Add(FoldedGroupsKey, string.Join("|", foldedModGroups), ConfigScope.Game);
            SaveManualCategories();
        }

        private static bool InTree(string path, string root) => ModCategoryGrouping.IsSameOrInside(path, root);

        // path moved from under root to under newRoot; flattened, everything lands in newRoot itself
        private static string MoveTree(string path, string root, string newRoot, bool flatten)
        {
            return (flatten || path.Length == root.Length) ? newRoot : newRoot + path.Substring(root.Length);
        }

        private void RenameCategory(string oldPath)
        {
            string parent = ModCategoryGrouping.ParentOf(oldPath);
            string oldName = ModCategoryGrouping.LastPart(oldPath);
            string newName = AskCategoryName(parent != null ? "Rename Subcategory" : "Rename Category", oldName);
            if (string.IsNullOrEmpty(newName) || newName == oldName)
                return;

            string newPath = parent != null ? parent + "/" + newName : newName;
            MoveCategoryTree(oldPath, newPath, false);
            if (!modCategories.ManualNames.Any(name => SameCategory(name, newPath)))
                modCategories.ManualNames.Add(newPath);
            SaveManualCategories();
        }

        // everything saved under oldRoot moves to newRoot (renamed, or flattened into a parent); null newRoot removes it
        private void MoveCategoryTree(string oldRoot, string newRoot, bool flatten)
        {
            foreach (KeyValuePair<string, string> pair in modCategories.Assignments.Where(pair => InTree(pair.Value, oldRoot)).ToList())
            {
                if (newRoot == null)
                    modCategories.Assignments.Remove(pair.Key);
                else
                    modCategories.Assignments[pair.Key] = MoveTree(pair.Value, oldRoot, newRoot, flatten);
            }

            // mods whose author used the old name follow it, also ones installed later
            string target = newRoot ?? ModCategoryGrouping.DefaultCategory;
            bool flat = flatten || newRoot == null;
            foreach (KeyValuePair<string, string> pair in modCategories.Aliases.Where(pair => InTree(pair.Value, oldRoot)).ToList())
                modCategories.Aliases[pair.Key] = MoveTree(pair.Value, oldRoot, target, flat);
            if (!flat)
                modCategories.Aliases.Remove(target);
            if (!SameCategory(oldRoot, target))
                modCategories.Aliases[oldRoot] = target;
            if (flatten)
            {
                // an author's deeper subcategory would otherwise come back one level up
                foreach (string path in availableMods.Select(mod => ModCategoryGrouping.Normalize(mod?.ModDetails?.Category)).Where(path => InTree(path, oldRoot) && !SameCategory(path, oldRoot)).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
                    modCategories.Aliases[path] = target;
            }

            List<string> names = modCategories.ManualNames.Where(name => InTree(name, oldRoot)).ToList();
            modCategories.ManualNames.RemoveAll(name => InTree(name, oldRoot));
            if (newRoot != null && !flatten)
                modCategories.ManualNames.AddRange(names.Select(name => MoveTree(name, oldRoot, newRoot, false)).Where(name => !modCategories.ManualNames.Any(own => SameCategory(own, name))));

            if (foldedModGroups != null)
            {
                List<string> folded = foldedModGroups.Where(name => InTree(name, oldRoot)).ToList();
                foldedModGroups.RemoveWhere(name => InTree(name, oldRoot));
                if (newRoot != null && !flatten)
                    foldedModGroups.UnionWith(folded.Select(name => MoveTree(name, oldRoot, newRoot, false)));
                Config.Add(FoldedGroupsKey, string.Join("|", foldedModGroups), ConfigScope.Game);
            }
        }

        // the default category only holds mods without one, so it can go once the player's own mods are out of it
        private bool CanDeleteCategory(string name)
        {
            return !SameCategory(name, ModCategoryGrouping.DefaultCategory)
                || modCategories.ManualNames.Any(own => InTree(own, name) && !SameCategory(own, name))
                || modCategories.Assignments.Values.Any(own => InTree(own, name));
        }

        // a subcategory's mods go up to its parent; for a whole category, mods the player moved in go back to their author's category and the author's own go to the default one
        private void DeleteCategory(string path)
        {
            string parent = ModCategoryGrouping.ParentOf(path);
            if (parent != null)
            {
                MoveCategoryTree(path, parent, true);
                // the parent keeps showing even when nothing else is in it
                if (!modCategories.ManualNames.Any(name => SameCategory(name, parent)))
                    modCategories.ManualNames.Add(parent);
            }
            else if (SameCategory(path, ModCategoryGrouping.DefaultCategory))
            {
                foreach (string file in modCategories.Assignments.Where(pair => InTree(pair.Value, path)).Select(pair => pair.Key).ToList())
                    modCategories.Assignments.Remove(file);
                modCategories.ManualNames.RemoveAll(name => InTree(name, path));
            }
            else
            {
                MoveCategoryTree(path, null, true);
            }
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
            DependencyObject container = clicked != null ? ItemsControl.ContainerFromElement(availableModsList, clicked) : null;
            string header = ((container as GroupItem)?.DataContext as CollectionViewGroup)?.Name as string;

            // [Fork] Input Mod Folders
            bool notInstalled = IsNotInstalledGroup(header) || (container as ListViewItem)?.DataContext is NotInstalledMod;
            if (notInstalled && InputFolders.Count > 0)
            {
                menu.Items.Add(CategoryMenuItem("Open in Drawer", OpenNotInstalledDrawer));
                menu.Items.Add(CategoryMenuItem("Read Input Folders Again", ReadInputFoldersAgain));
                menu.Items.Add(new Separator { Tag = CategoryMenuTag });
            }

            // [DAV fix] the Needs Custom Swap Library group, in either category mode
            if (IsRootDescriptionGroup(header))
            {
                AddRootGroupItems(menu.Items);
                menu.Items.Add(new Separator { Tag = CategoryMenuTag });
            }

            if (manual)
            {
                if (container is ListViewItem && availableModsList.SelectedItems.OfType<IFrostyMod>().Distinct().Any())
                {
                    MenuItem move = CategoryMenuItem("Move to Category", null);
                    AddMoveItems(move, null, modCategories.AllNames());
                    move.Items.Add(new Separator());
                    move.Items.Add(CategoryMenuItem("New Category...", () => NewCategory(true)));
                    DisableForNotInstalled(move, notInstalled);
                    menu.Items.Add(move);
                }
                else if (header != null && !notInstalled && !IsRootDescriptionGroup(header))
                {
                    AddCategoryItems(menu.Items, header);
                }

                MenuItem newCategory = CategoryMenuItem("New Category...", () => NewCategory(false));
                DisableForNotInstalled(newCategory, notInstalled);
                menu.Items.Add(newCategory);
                menu.Items.Add(new Separator { Tag = CategoryMenuTag });
            }

            menu.Items.Add(CategoryMenuItem("Expand All Categories", () => SetAllModGroupsExpanded(true)));
            menu.Items.Add(CategoryMenuItem("Collapse All Categories", () => SetAllModGroupsExpanded(false)));
            menu.Items.Add(new Separator { Tag = CategoryMenuTag });
            menu.Items.Add(ManualCategoriesMenuItem());
        }

        // [Fork] a Not Installed mod can't go in a category until it's installed
        private static void DisableForNotInstalled(MenuItem item, bool notInstalled)
        {
            if (!notInstalled)
                return;
            item.IsEnabled = false;
            item.ToolTip = "Install the mod first. Not Installed mods can't be put in a category.";
            ToolTipService.SetShowOnDisabled(item, true);
        }

        // also used by the UIv2 category list
        private void AddCategoryItems(ItemCollection items, string header)
        {
            bool sub = header.Contains("/");
            MenuItem newSub = CategoryMenuItem("New Subcategory...", () => NewSubcategory(header, false));
            newSub.IsEnabled = ModCategoryGrouping.Depth(header) < MaxCategoryDepth;
            if (!newSub.IsEnabled)
            {
                newSub.ToolTip = "Subcategories can go " + MaxCategoryDepth + " levels deep.";
                ToolTipService.SetShowOnDisabled(newSub, true);
            }
            items.Add(newSub);
            items.Add(CategoryMenuItem(sub ? "Rename Subcategory..." : "Rename Category...", () => RenameCategory(header)));
            MenuItem delete = CategoryMenuItem(sub ? "Delete Subcategory" : "Delete Category", () => DeleteCategory(header));
            delete.IsEnabled = sub || CanDeleteCategory(header);
            delete.ToolTip = sub
                ? "Removes this subcategory and the ones in it. Their mods go up to " + ModCategoryGrouping.LastPart(ModCategoryGrouping.ParentOf(header)) + "."
                : "Removes this category and its subcategories. Mods you moved into them go back to the category their author gave them. Mods their author put in them go to " + ModCategoryGrouping.DefaultCategory + ".";
            ToolTipService.SetShowOnDisabled(delete, true);
            items.Add(delete);
        }

        private MenuItem ManualCategoriesMenuItem()
        {
            bool manual = ManualCategories;
            MenuItem mode = CategoryMenuItem("Manual Categories", () => SetManualCategories(!manual));
            mode.IsChecked = manual;
            mode.ToolTip = "Group this list by categories you make yourself instead of the ones the mod authors set. Also under Options > Main Window.";
            return mode;
        }

        // one entry per category; a category with subcategories, or room for one, gets a submenu
        private void AddMoveItems(MenuItem parentItem, string parent, List<string> all)
        {
            foreach (string path in all.Where(path => SameCategory(ModCategoryGrouping.ParentOf(path), parent)))
            {
                string target = path;
                Action move = () => AssignModsToCategory(availableModsList.SelectedItems.OfType<IFrostyMod>().Distinct().ToList(), target);
                MenuItem item = CategoryMenuItem(MenuText(ModCategoryGrouping.LastPart(path)), null);
                bool hasSubs = all.Any(other => SameCategory(ModCategoryGrouping.ParentOf(other), path));
                bool canAdd = ModCategoryGrouping.Depth(path) < MaxCategoryDepth;
                if (!hasSubs && !canAdd)
                {
                    item.Click += (s, e) => move();
                }
                else
                {
                    item.Items.Add(CategoryMenuItem(MenuText(ModCategoryGrouping.LastPart(path)), move));
                    if (hasSubs)
                    {
                        item.Items.Add(new Separator());
                        AddMoveItems(item, path, all);
                    }
                    if (canAdd)
                    {
                        item.Items.Add(new Separator());
                        item.Items.Add(CategoryMenuItem("New Subcategory...", () => NewSubcategory(target, true)));
                    }
                }
                parentItem.Items.Add(item);
            }
        }

        // [Fork] menus treat "_" as a shortcut marker, so a name's own underscores are doubled to show them
        internal static string MenuText(string name) => name?.Replace("_", "__");

        private static MenuItem CategoryMenuItem(string header, Action click)
        {
            MenuItem item = new MenuItem { Header = header, Tag = CategoryMenuTag };
            if (click != null)
                item.Click += (s, e) => click();
            return item;
        }

        #endregion

        // the Filter box can hold text that the list doesn't follow yet
        private bool listSearched;

        // Not Installed starts folded every time Frosty opens
        private bool ModGroupOpen(string name)
        {
            return listSearched || foldedModGroups == null || (IsNotInstalledGroup(name) ? notInstalledOpen : !foldedModGroups.Contains(name));
        }

        // a subcategory inside a folded one
        private bool ModGroupHidden(string name)
        {
            if (!ModCategoryGrouping.Nested)
                return false;
            for (string parent = ModCategoryGrouping.ParentOf(name); parent != null; parent = ModCategoryGrouping.ParentOf(parent))
            {
                if (!ModGroupOpen(parent))
                    return true;
            }
            return false;
        }

        private void ModGroup_Loaded(object sender, RoutedEventArgs e)
        {
            Expander expander = (Expander)sender;
            if (!IsAvailableModsGroup(expander, out string name))
                return;
            // only the groups on screen are built, and one built again can come back with an old state, so it's set both ways
            expander.IsExpanded = ModGroupOpen(name);
            UpdateSubcategoryVisibility();
            DeselectHiddenMods();
        }

        private void ModGroup_Toggled(object sender, RoutedEventArgs e)
        {
            Expander expander = (Expander)sender;

            // not a mod collection's own expander
            if (e.OriginalSource != sender || !expander.IsLoaded || !IsAvailableModsGroup(expander, out string name))
                return;
            UpdateSubcategoryVisibility();
            if (IsNotInstalledGroup(name))
                NotInstalledGroupToggled(expander);
            // not while a search shows every group open
            else if (!listSearched && (expander.IsExpanded ? foldedModGroups.Remove(name) : foldedModGroups.Add(name)))
                Config.Add(FoldedGroupsKey, string.Join("|", foldedModGroups), ConfigScope.Game);
            DeselectHiddenMods();
        }

        private void CollectionMods_Toggled(object sender, RoutedEventArgs e)
        {
            Expander expander = (Expander)sender;
            if (e.OriginalSource != sender || !((expander.DataContext as FrostyModCollection)?.Filename is string file))
                return;
            if (expander.IsExpanded)
                CollectionOpenConverter.Open.Add(file);
            else
                CollectionOpenConverter.Open.Remove(file);
        }

        private bool deselectingHiddenMods;

        // [Fork] Shift and Ctrl+A also select what is inside folded categories. A single mod stays, its description is on screen
        private bool DeselectHiddenMods()
        {
            if (deselectingHiddenMods || foldedModGroups == null || availableModsList.SelectedItems.Count < 2)
                return false;

            ICollectionView view = CollectionViewSource.GetDefaultView(availableModsList.ItemsSource);
            if (view?.Groups == null)
                return false;

            List<string> folded = new List<string>();
            HashSet<object> shown = new HashSet<object>();
            foreach (CollectionViewGroup group in view.Groups.OfType<CollectionViewGroup>())
            {
                string path = group.Name as string;
                bool isFolded;
                if (listSearched)
                    isFolded = availableModsList.ItemContainerGenerator.ContainerFromItem(group) is GroupItem item && FindExpander(item) is Expander expander && !expander.IsExpanded;
                else
                    isFolded = IsNotInstalledGroup(path) ? !notInstalledOpen : foldedModGroups.Contains(path);

                if (isFolded)
                    folded.Add(path);
                else if (!ModCategoryGrouping.Nested || !folded.Any(parent => ModCategoryGrouping.IsSameOrInside(path, parent)))
                    shown.UnionWith(group.Items);
            }
            if (folded.Count == 0)
                return false;

            List<object> hidden = availableModsList.SelectedItems.Cast<object>().Where(mod => !shown.Contains(mod)).ToList();
            if (hidden.Count == 0)
                return false;

            deselectingHiddenMods = true;
            try
            {
                foreach (object mod in hidden)
                    availableModsList.SelectedItems.Remove(mod);
            }
            finally
            {
                deselectingHiddenMods = false;
            }
            ShowSelectedMod(availableModsList.SelectedItem as IFrostyMod);
            return true;
        }

        // subcategories are groups of their own, shown under their parent; a folded parent hides them
        private void UpdateSubcategoryVisibility()
        {
            ICollectionView view = CollectionViewSource.GetDefaultView(availableModsList.ItemsSource);
            if (view?.Groups == null)
                return;

            List<string> folded = new List<string>();
            foreach (CollectionViewGroup group in view.Groups.OfType<CollectionViewGroup>())
            {
                if (!(group.Name is string path) || !(availableModsList.ItemContainerGenerator.ContainerFromItem(group) is GroupItem item))
                    continue;

                bool hidden = ModCategoryGrouping.Nested && folded.Any(parent => ModCategoryGrouping.IsSameOrInside(path, parent) && !SameCategory(path, parent));
                item.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;

                Expander expander = FindExpander(item);
                bool isFolded = expander != null ? !expander.IsExpanded : foldedModGroups != null && !listSearched && foldedModGroups.Contains(path);
                if (isFolded)
                    folded.Add(path);
            }
        }

        // Expand All and Collapse All; each group's Expanded or Collapsed event remembers it, except while searching
        private void SetAllModGroupsExpanded(bool expanded)
        {
            ICollectionView view = CollectionViewSource.GetDefaultView(availableModsList.ItemsSource);
            if (view?.Groups == null)
            {
                if (V2FlatList)
                    SetAllV2CategoriesFolded(!expanded);
                return;
            }

            if (!listSearched && foldedModGroups != null)
            {
                foreach (string path in view.Groups.OfType<CollectionViewGroup>().Select(group => group.Name).OfType<string>().Where(path => !IsNotInstalledGroup(path)))
                {
                    if (expanded)
                        foldedModGroups.Remove(path);
                    else
                        foldedModGroups.Add(path);
                }
                Config.Add(FoldedGroupsKey, string.Join("|", foldedModGroups), ConfigScope.Game);

                // toggling the headers one by one would build the first rows of every category at once
                if (view.Groups.OfType<CollectionViewGroup>().Any(group => IsNotInstalledGroup(group.Name as string)))
                    SetNotInstalledOpen(expanded);
                view.Refresh();
                DeselectHiddenMods();
                return;
            }

            foreach (object group in view.Groups)
            {
                if (availableModsList.ItemContainerGenerator.ContainerFromItem(group) is GroupItem item && FindExpander(item) is Expander expander)
                    expander.IsExpanded = expanded;
            }
            UpdateSubcategoryVisibility();
            DeselectHiddenMods();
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
            availableGridView = (GridView)availableModsList.View;
            string[] saved = Config.Get<string>(ColumnWidthsKey, "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (GridViewColumn column in availableGridView.Columns)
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
            SaveWorkbenchColumns();
            List<string> widths = new List<string>();
            foreach (GridViewColumn column in availableGridView.Columns)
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
            if (workbench)
            {
                wb.ResetColumns();
                return;
            }

            foreach (GridViewColumn column in availableGridView.Columns)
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

        // Manual categories: "Armor/Head" is the subcategory Head in Armor
        public static bool Nested { get; set; }
        public static ModCategoryGrouping Current { get; set; }

        public static string Normalize(string path) => string.Join("/", (path ?? "").Split('/').Select(part => part.Trim()).Where(part => part != ""));

        public static int Depth(string path) => string.IsNullOrEmpty(path) ? 0 : path.Count(c => c == '/') + 1;

        public static string ParentOf(string path)
        {
            int split = path?.LastIndexOf('/') ?? -1;
            return split > 0 ? path.Substring(0, split) : null;
        }

        public static string LastPart(string path)
        {
            int split = path?.LastIndexOf('/') ?? -1;
            return split >= 0 ? path.Substring(split + 1) : path;
        }

        public static bool IsSameOrInside(string path, string root)
        {
            return path != null && root != null && (string.Equals(path, root, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase));
        }

        // part by part, so a category sorts right before its own subcategories
        public static int ComparePaths(string a, string b)
        {
            string[] x = (a ?? "").Split('/');
            string[] y = (b ?? "").Split('/');
            for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
            {
                int result = string.Compare(x[i], y[i], StringComparison.CurrentCultureIgnoreCase);
                if (result != 0)
                    return result;
            }
            return x.Length.CompareTo(y.Length);
        }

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

                // a subcategory's parents are shown even when nothing else is in them
                foreach (string path in names.Values.ToList())
                {
                    for (string parent = ParentOf(path); parent != null; parent = ParentOf(parent))
                    {
                        if (!names.ContainsKey(parent))
                            names[parent] = parent;
                    }
                }
            }
        }

        private string Clean(string category) => Manual ? Normalize(category) : (category ?? "").Trim();

        private string RawCategory(IFrostyMod mod)
        {
            if (!Manual)
                return mod?.ModDetails?.Category;
            if (mod?.Filename != null && Assignments.TryGetValue(mod.Filename, out string own))
                return Normalize(own);

            string category = Normalize(mod?.ModDetails?.Category);
            for (int i = 0; i < 8; i++)
            {
                if (Aliases.TryGetValue(category, out string shown))
                {
                    category = Normalize(shown);
                    continue;
                }

                // a renamed or deleted parent takes the author's subcategories with it
                string parent = ParentOf(category);
                while (parent != null && !Aliases.ContainsKey(parent))
                    parent = ParentOf(parent);
                if (parent == null)
                    break;

                string target = Normalize(Aliases[parent]);
                category = string.Equals(target, DefaultCategory, StringComparison.OrdinalIgnoreCase) ? target : target + category.Substring(parent.Length);
            }
            return category == "" ? DefaultCategory : category;
        }

        private string NameOf(string category)
        {
            category = Clean(category);
            return names.TryGetValue(category, out string name) ? name : category;
        }

        public string CategoryOf(IFrostyMod mod) => NameOf(RawCategory(mod));

        public List<string> AllNames()
        {
            List<string> all = names.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            all.Sort(ComparePaths);
            return all;
        }

        // [DAV fix] root description mods also get their own group at the top or bottom, keyed by a name no category can have since the player can rename it (RootGroupName)
        public const string RootDescriptionCategory = "<Root Description>";
        public bool RootGroup { get; set; }
        public bool RootGroupLast { get; set; }
        public bool InRootGroup(IFrostyMod mod) => RootGroup && MainWindow.HasRootDescription(mod);
        // the first group the mod is listed in, where the list scrolls to
        public string GroupOf(IFrostyMod mod) => InRootGroup(mod) && !RootGroupLast ? RootDescriptionCategory : CategoryOf(mod);

        // a list puts the mod in both groups
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is NotInstalledMod)
                return InputMods.Category;
            IFrostyMod mod = value as IFrostyMod;
            return InRootGroup(mod) ? (object)new[] { RootDescriptionCategory, CategoryOf(mod) } : CategoryOf(mod);
        }

        // group order: the swap library group first or last, Not Installed after the categories
        public IComparer GroupOrder => new GroupComparer(this);

        private class GroupComparer : IComparer
        {
            private readonly ModCategoryGrouping owner;
            public GroupComparer(ModCategoryGrouping owner) => this.owner = owner;

            private int Rank(string name) => name == RootDescriptionCategory ? (owner.RootGroupLast ? 3 : 0) : name == InputMods.Category ? 2 : 1;

            public int Compare(object x, object y)
            {
                string a = (x as CollectionViewGroup)?.Name as string;
                string b = (y as CollectionViewGroup)?.Name as string;
                int rank = Rank(a).CompareTo(Rank(b));
                if (rank != 0)
                    return rank;
                return owner.Manual ? ComparePaths(a, b) : string.Compare(a, b, StringComparison.CurrentCultureIgnoreCase);
            }
        }

        // [Fork] Not Installed rows always come last
        public static int CompareNotInstalled(object x, object y, out bool handled)
        {
            bool a = x is NotInstalledMod;
            bool b = y is NotInstalledMod;
            handled = a || b;
            if (a != b)
                return a ? 1 : -1;
            return handled ? string.Compare(((NotInstalledMod)x).ModDetails.Title, ((NotInstalledMod)y).ModDetails.Title, StringComparison.CurrentCultureIgnoreCase) : 0;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;

        public int Compare(object x, object y)
        {
            int notInstalled = CompareNotInstalled(x, y, out bool handled);
            if (handled)
                return notInstalled;

            IFrostyMod a = x as IFrostyMod;
            IFrostyMod b = y as IFrostyMod;

            int result = CompareCategories(a, b);
            return (result != 0) ? result : string.Compare(a?.ModDetails?.Title, b?.ModDetails?.Title, StringComparison.CurrentCulture);
        }

        public int CompareCategories(IFrostyMod a, IFrostyMod b)
        {
            return Manual ? ComparePaths(CategoryOf(a), CategoryOf(b)) : string.Compare(CategoryOf(a), CategoryOf(b), StringComparison.CurrentCultureIgnoreCase);
        }
    }

    // [Fork] a folded category is folded before its rows are built, not after
    public class ModGroupOpenConverter : IValueConverter
    {
        internal static Func<string, bool> IsOpen;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => !(value is string name) || IsOpen == null || IsOpen(name);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    // [Fork] and so is a subcategory inside a folded category
    public class ModGroupVisibilityConverter : IValueConverter
    {
        internal static Func<string, bool> IsHidden;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is string name && IsHidden?.Invoke(name) == true ? Visibility.Collapsed : Visibility.Visible;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    // [Fork] rows that scroll away are thrown out, so an opened collection is remembered here
    public class CollectionOpenConverter : IValueConverter
    {
        internal static readonly HashSet<string> Open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is string file && Open.Contains(file);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    // [Fork] a subcategory's header shows its own name, moved in one step per level
    public class ModGroupHeaderConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (parameter as string == "indent")
            {
                // the name of the group the row is in, since a mod can be in two
                string category = ModCategoryGrouping.Nested ? value as string : null;
                return new Thickness(18 * Math.Max(0, ModCategoryGrouping.Depth(category) - 1), 0, 16, 0);
            }

            string path = value as string;
            bool nested = ModCategoryGrouping.Nested && path != null;
            if (parameter as string == "margin")
            {
                double left = nested ? 18 * (ModCategoryGrouping.Depth(path) - 1) : 0;
                return OriginalLook.IsOn ? new Thickness(left + 1, 1, 1, 1) : new Thickness(left + 6, 5, 0, 3);
            }
            if (parameter as string == "tip")
                return path == ModCategoryGrouping.RootDescriptionCategory ? MainWindow.SwapLibraryGroupTip : null;
            if (parameter as string == "swapLink")
                return path == ModCategoryGrouping.RootDescriptionCategory && MainWindow.SwapLibraryTutorial != null && !MainWindow.SwapModsCombined ? Visibility.Visible : Visibility.Collapsed;
            if (path == ModCategoryGrouping.RootDescriptionCategory)
                return MainWindow.RootGroupName;
            return nested ? ModCategoryGrouping.LastPart(path) : value;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    // [Fork] Category header with its mod count; a category counts the mods in its subcategories too
    public class ModGroupCountConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(values[0] is CollectionViewGroup group))
                return null;

            string path = group.Name as string;
            if (path == InputMods.Category)
                return $"{path} ({group.Items.OfType<NotInstalledMod>().Count(mod => !mod.IsPlaceholder)})";

            // [Fork] Highlight New Mods
            string star = NewModGroupConverter.HasNew(group, values.Length > 2 ? values[2] as ItemCollection : null) ? "*" : "";
            if (path == ModCategoryGrouping.RootDescriptionCategory)
                return $"{MainWindow.RootGroupName} ({group.ItemCount}{star})";
            if (!ModCategoryGrouping.Nested || path == null)
                return $"{group.Name} ({group.ItemCount}{star})";

            int count = group.ItemCount;
            if (values.Length > 2 && values[2] is ItemCollection items && items.Groups != null)
                count = items.Groups.OfType<CollectionViewGroup>().Where(other => ModCategoryGrouping.IsSameOrInside(other.Name as string, path)).Sum(other => other.ItemCount);
            return $"{ModCategoryGrouping.LastPart(path)} ({count}{star})";
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => null;
    }

    // [Fork] Manual categories: mods dropped on a category, or on a mod in it, move to that category
    public class AvailableModsDropHandler : DefaultDropHandler
    {
        private static bool TryGetTarget(IDropInfo dropInfo, out MainWindow window, out string category, out List<IFrostyMod> mods)
        {
            window = Application.Current.MainWindow as MainWindow;
            category = dropInfo.TargetGroup?.Name as string;
            mods = dropInfo.Data is IFrostyMod single ? new List<IFrostyMod> { single } : (dropInfo.Data as IEnumerable)?.OfType<IFrostyMod>().ToList();
            return window != null && window.ManualCategories && category != null && category != ModCategoryGrouping.RootDescriptionCategory && mods != null && mods.Count > 0;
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
