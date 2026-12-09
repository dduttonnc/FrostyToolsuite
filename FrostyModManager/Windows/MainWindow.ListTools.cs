using Frosty.Core;
using Frosty.Core.Mod;
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace FrostyModManager
{
    // [DAI fix] Available Mods: filter while typing, the Root Description File filter and sorting by column
    public partial class MainWindow
    {
        internal const string FilterAsYouTypeKey = "FilterAsYouType";
        private const string ColumnSortKey = "AvailableModsSort";

        private DispatcherTimer filterTimer;
        private readonly ModColumnSort columnSort = new ModColumnSort();

        private static bool FilterAsYouType => Config.Get<bool>(FilterAsYouTypeKey, true);

        private void InitListTools()
        {
            string[] saved = Config.Get<string>(ColumnSortKey, "").Split('|');
            columnSort.Column = ModColumnSort.Columns.Contains(saved[0]) ? saved[0] : null;
            columnSort.Descending = saved.Length > 1 && saved[1] == "desc";
            columnSort.IsApplied = mod => selectedPack != null && selectedPack.AppliedMods.Exists(x => x.ModName == mod.ModDetails.Title);
            availableModsList.AddHandler(GridViewColumnHeader.ClickEvent, new RoutedEventHandler(AvailableColumnHeader_Click));
            NewMods.Current.PropertyChanged += (s, e) => UpdateClearNewButton();
            availableModsList.Loaded += (s, e) => BuildOnlyVisibleRows();
            UpdateFilterWatermark();
        }

        // the theme's GridView template turns content scrolling off, so the list built every row on each sort or filter;
        // with it back on only the rows on screen are built (the list keeps pixel scrolling)
        private void BuildOnlyVisibleRows()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                ScrollViewer viewer = FindDescendant<ScrollViewer>(availableModsList);
                if (viewer?.Template?.FindName("PART_ScrollContentPresenter", viewer) is ScrollContentPresenter presenter && !presenter.CanContentScroll)
                    presenter.CanContentScroll = true;
            }), DispatcherPriority.Loaded);
        }

        #region -- Filter --

        private void availableModsFilter_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!FilterAsYouType)
                return;

            if (filterTimer == null)
            {
                filterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                filterTimer.Tick += (s, a) =>
                {
                    filterTimer.Stop();
                    RefreshFilter();
                };
            }
            filterTimer.Stop();
            filterTimer.Start();
        }

        private void availableModsFilter_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                filterTimer?.Stop();
                RefreshFilter();
            }
            else if (e.Key == Key.Escape && availableModsFilterTextBox.Text != "")
            {
                filterTimer?.Stop();
                availableModsFilterTextBox.Text = "";
                RefreshFilter();
            }
        }

        // after Options and layout changes
        private void UpdateFilterWatermark()
        {
            string start = v2 ? "Search mods" : "Filter";
            availableModsFilterTextBox.WatermarkText = FilterAsYouType ? start : start + ", then press Enter";
        }

        private const string RootGroupKey = "RootDescriptionGroup";
        private static bool RootDescriptionGroupOn => Config.Get<bool>(RootGroupKey, true);
        private static bool IsRootDescriptionGroup(string name) => name == ModCategoryGrouping.RootDescriptionCategory;

        internal static bool HasRootDescription(IFrostyMod mod)
        {
            return mod?.ModDetails != null && (mod.ModDetails.HasRootResource || (mod is FrostyModCollection collection && collection.Mods.Any(m => m.ModDetails.HasRootResource)));
        }

        // only shown while a mod has the flag, so other games don't get an empty filter
        private void UpdateRootDescriptionButton()
        {
            bool any = availableMods != null && availableMods.Any(HasRootDescription);
            if (!any)
                rootDescriptionFilterButton.IsChecked = false;
            rootDescriptionFilterButton.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        }

        private void rootDescriptionFilterButton_Click(object sender, RoutedEventArgs e) => RefreshFilter();

        #endregion

        #region -- Clear New --

        private void UpdateClearNewButton()
        {
            clearNewButton.Visibility = NewMods.Current.AnyNew ? Visibility.Visible : Visibility.Collapsed;
        }

        private void clearNewButton_Click(object sender, RoutedEventArgs e)
        {
            if (!NewMods.Current.Clear())
                return;

            SaveNewMods();
            RefreshV2Categories();
        }

        #endregion

        #region -- Sorting by column --

        private bool ColumnsShown => !V2FlatList;

        // first click sorts, second reverses, third goes back to the normal order
        private void AvailableColumnHeader_Click(object sender, RoutedEventArgs e)
        {
            if (!(e.OriginalSource is GridViewColumnHeader header) || header.Column == null || availableGridView == null || !availableGridView.Columns.Contains(header.Column) || !(header.Column.Header is string name))
                return;
            e.Handled = true;

            if (columnSort.Column != name)
            {
                columnSort.Column = name;
                columnSort.Descending = false;
            }
            else if (!columnSort.Descending)
            {
                columnSort.Descending = true;
            }
            else
            {
                columnSort.Column = null;
            }

            Config.Add(ColumnSortKey, columnSort.Column == null ? "" : columnSort.Column + (columnSort.Descending ? "|desc" : "|asc"));
            Config.Save();

            // only the order changes, so the groups aren't rebuilt
            ListCollectionView view = (ListCollectionView)CollectionViewSource.GetDefaultView(availableModsList.ItemsSource);
            view.CustomSort = AvailableModsSort(v2 ? (IComparer)v2Sort : modCategories);
        }

        private IComparer AvailableModsSort(IComparer normal)
        {
            UpdateSortArrows();
            if (!ColumnsShown || columnSort.Column == null)
                return normal;

            columnSort.Normal = normal;
            columnSort.Grouping = modCategories;
            return columnSort;
        }

        private void UpdateSortArrows()
        {
            if (availableGridView == null)
                return;

            foreach (GridViewColumn column in availableGridView.Columns)
            {
                bool sorted = ColumnsShown && column.Header is string name && name == columnSort.Column;
                column.HeaderTemplate = !sorted ? null : (DataTemplate)FindResource(columnSort.Descending ? "SortedDownHeaderTemplate" : "SortedUpHeaderTemplate");
            }
        }

        #endregion
    }

    // [DAI fix] Available Mods sorted by a column, inside each category; ties keep the normal order
    internal class ModColumnSort : IComparer
    {
        public static readonly string[] Columns = { "Title", "Version", "Applied", "Flags", "Link" };

        public string Column { get; set; }
        public bool Descending { get; set; }
        public IComparer Normal { get; set; }
        public ModCategoryGrouping Grouping { get; set; }
        public Func<IFrostyMod, bool> IsApplied { get; set; }

        public int Compare(object x, object y)
        {
            int notInstalled = ModCategoryGrouping.CompareNotInstalled(x, y, out bool handled);
            if (handled)
                return notInstalled;

            IFrostyMod a = x as IFrostyMod;
            IFrostyMod b = y as IFrostyMod;

            int result = Grouping?.CompareCategories(a, b) ?? 0;
            if (result != 0)
                return result;

            result = CompareColumn(a, b);
            if (result != 0)
                return Descending ? -result : result;

            return Normal?.Compare(x, y) ?? 0;
        }

        // yes/no columns put the mods that have it first
        private int CompareColumn(IFrostyMod a, IFrostyMod b)
        {
            switch (Column)
            {
                case "Title":
                    return string.Compare(a?.ModDetails?.Title, b?.ModDetails?.Title, StringComparison.CurrentCultureIgnoreCase);
                case "Version":
                    return CompareVersions(a?.ModDetails?.Version, b?.ModDetails?.Version);
                case "Applied":
                    return Has(b, IsApplied).CompareTo(Has(a, IsApplied));
                case "Flags":
                    return Flags(b).CompareTo(Flags(a));
                case "Link":
                    int link = Has(b, m => m.ModDetails.HasLink).CompareTo(Has(a, m => m.ModDetails.HasLink));
                    return link != 0 ? link : string.Compare(a?.ModDetails?.LinkID, b?.ModDetails?.LinkID, StringComparison.OrdinalIgnoreCase);
            }
            return 0;
        }

        private static bool Has(IFrostyMod mod, Func<IFrostyMod, bool> test) => mod?.ModDetails != null && test != null && test(mod);

        private static int Flags(IFrostyMod mod) => (MainWindow.HasRootDescription(mod) ? 2 : 0) + (mod?.ModDetails?.HasDexResource == true ? 1 : 0);

        // numbers inside versions compare as numbers, so 1.10 comes after 1.9
        internal static int CompareVersions(string a, string b)
        {
            bool emptyA = string.IsNullOrWhiteSpace(a), emptyB = string.IsNullOrWhiteSpace(b);
            if (emptyA || emptyB)
                return emptyA == emptyB ? 0 : emptyA ? 1 : -1;

            string[] partsA = Regex.Split(a.Trim(), @"(\d+)");
            string[] partsB = Regex.Split(b.Trim(), @"(\d+)");
            for (int i = 0; i < Math.Min(partsA.Length, partsB.Length); i++)
            {
                int result;
                if (i % 2 == 1 && partsA[i].Length < 10 && partsB[i].Length < 10)
                    result = long.Parse(partsA[i]).CompareTo(long.Parse(partsB[i]));
                else
                    result = string.Compare(partsA[i], partsB[i], StringComparison.OrdinalIgnoreCase);
                if (result != 0)
                    return result;
            }
            return partsA.Length.CompareTo(partsB.Length);
        }
    }
}
