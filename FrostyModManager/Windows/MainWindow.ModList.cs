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
        private const string CategoryMenuTag = "category";

        private bool manualCategoriesLoaded;

        internal bool ManualCategories => Config.Get<bool>(ManualCategoriesKey, false);

        private static bool SameCategory(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private void LoadManualCategories()
        {
            if (manualCategoriesLoaded)
                return;
            manualCategoriesLoaded = true;

            foreach (string entry in Config.Get<string>(CategoryAssignmentsKey, "", ConfigScope.Game).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int split = entry.IndexOf(':');
                if (split > 0 && split < entry.Length - 1)
                    modCategories.Assignments[entry.Substring(0, split)] = entry.Substring(split + 1);
            }
            modCategories.ManualNames.AddRange(Config.Get<string>(CategoryNamesKey, "", ConfigScope.Game).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
        }

        private void SaveManualCategories()
        {
            Config.Add(CategoryAssignmentsKey, string.Join("|", modCategories.Assignments.Select(pair => pair.Key + ":" + pair.Value)), ConfigScope.Game);
            Config.Add(CategoryNamesKey, string.Join("|", modCategories.ManualNames), ConfigScope.Game);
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
            win.nameSeparatorTextBox.Text = current ?? "";
            win.nameSeparatorTextBox.SelectAll();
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
            foreach (IFrostyMod mod in mods.Where(mod => mod.Filename != null))
                modCategories.Assignments[mod.Filename] = name;
            SaveManualCategories();
        }

        private void RenameCategory(string oldName)
        {
            string newName = AskCategoryName("Rename Category", oldName);
            if (string.IsNullOrEmpty(newName) || newName == oldName)
                return;

            foreach (IFrostyMod mod in availableMods.Where(mod => mod.Filename != null && SameCategory(modCategories.CategoryOf(mod), oldName)).ToList())
                modCategories.Assignments[mod.Filename] = newName;
            // mods that are not installed right now keep following the category
            foreach (string file in modCategories.Assignments.Where(pair => SameCategory(pair.Value, oldName)).Select(pair => pair.Key).ToList())
                modCategories.Assignments[file] = newName;

            modCategories.ManualNames.RemoveAll(name => SameCategory(name, oldName) || SameCategory(name, newName));
            modCategories.ManualNames.Add(newName);

            if (foldedModGroups != null && foldedModGroups.Remove(oldName))
            {
                foldedModGroups.Add(newName);
                Config.Add(FoldedGroupsKey, string.Join("|", foldedModGroups), ConfigScope.Game);
            }
            SaveManualCategories();
        }

        // a category the player made, or moved mods into; an author's own category goes away by itself once it is empty
        private bool IsOwnCategory(string name)
        {
            return modCategories.ManualNames.Any(own => SameCategory(own, name)) || modCategories.Assignments.Values.Any(own => SameCategory(own, name));
        }

        private void DeleteCategory(string name)
        {
            foreach (string file in modCategories.Assignments.Where(pair => SameCategory(pair.Value, name)).Select(pair => pair.Key).ToList())
                modCategories.Assignments.Remove(file);
            modCategories.ManualNames.RemoveAll(own => SameCategory(own, name));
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
                    delete.IsEnabled = IsOwnCategory(header);
                    delete.ToolTip = "Removes a category you made. Its mods go back to the category their author gave them.";
                    ToolTipService.SetShowOnDisabled(delete, true);
                    menu.Items.Add(delete);
                }

                menu.Items.Add(CategoryMenuItem("New Category...", () => NewCategory(false)));
                menu.Items.Add(new Separator { Tag = CategoryMenuTag });
            }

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
            if (Manual && mod?.Filename != null && Assignments.TryGetValue(mod.Filename, out string own))
                return own;
            return mod?.ModDetails?.Category;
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
