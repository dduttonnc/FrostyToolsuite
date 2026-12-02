using Frosty.Core;
using Frosty.Core.Mod;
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

            modCategories.Update(availableMods);

            ListCollectionView view = (ListCollectionView)CollectionViewSource.GetDefaultView(availableModsList.ItemsSource);
            using (view.DeferRefresh())
            {
                view.GroupDescriptions.Clear();
                view.GroupDescriptions.Add(new PropertyGroupDescription("ModDetails.Category", modCategories, StringComparison.OrdinalIgnoreCase));
                view.CustomSort = modCategories;
            }
        }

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

        public void Update(IEnumerable<IFrostyMod> mods)
        {
            names.Clear();
            foreach (IGrouping<string, string> spellings in mods.Select(mod => Clean(mod?.ModDetails?.Category)).GroupBy(category => category, StringComparer.OrdinalIgnoreCase))
                names[spellings.Key] = spellings.GroupBy(category => category).OrderByDescending(same => same.Count()).ThenBy(same => same.Key, StringComparer.Ordinal).First().Key;
        }

        private static string Clean(string category) => (category ?? "").Trim();

        private string NameOf(string category)
        {
            category = Clean(category);
            return names.TryGetValue(category, out string name) ? name : category;
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => NameOf(value as string);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;

        public int Compare(object x, object y)
        {
            FrostyModDetails a = (x as IFrostyMod)?.ModDetails;
            FrostyModDetails b = (y as IFrostyMod)?.ModDetails;

            int result = string.Compare(NameOf(a?.Category), NameOf(b?.Category), StringComparison.CurrentCultureIgnoreCase);
            return (result != 0) ? result : string.Compare(a?.Title, b?.Title, StringComparison.CurrentCulture);
        }
    }
}
