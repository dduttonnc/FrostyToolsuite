using Frosty.Core;
using Frosty.Core.Mod;
using Frosty.Core.Windows;
using FrostySdk;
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
    // [Fork] Available Mods: filter while typing, the Needs Custom Swap Library filter and sorting by column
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
            Activated += (s, e) => ReadInputFoldersOnReturn();
            UpdateFilterWatermark();
        }

        #region -- Live filters --

        private bool filterRefreshQueued;

        // the Applied filters and the Applied column sort follow the pack; many changes at once refresh once
        private void AppliedModsChangedForFilter()
        {
            bool applied = appliedModsFilterButton.IsChecked == true || notAppliedModsFilterButton.IsChecked == true || columnSort.Column == "Applied";
            if (applied)
                QueueFilterRefresh();
        }

        private void QueueFilterRefresh()
        {
            if (filterRefreshQueued || availableModsList.ItemsSource == null)
                return;

            filterRefreshQueued = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                filterRefreshQueued = false;
                RefreshFilter();
            }), DispatcherPriority.Background);
        }

        // files deleted from or added to the input folders while Frosty was in the background; the list updates if anything changed
        private void ReadInputFoldersOnReturn()
        {
            if (inputSources != null && !inputScanning && !deletingMods && InputFolders.Count > 0 && (DateTime.Now - lastInputScan).TotalSeconds > 5)
                StartInputModScan();
        }

        #endregion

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
            string start = HasPages ? "Search mods" : "Filter";
            availableModsFilterTextBox.WatermarkText = FilterAsYouType ? start : start + ", then press Enter";
        }

        private const string RootGroupKey = "RootDescriptionGroup";
        private const string RootGroupLastKey = "RootDescriptionGroupLast";
        private const string RootGroupNameKey = "RootDescriptionGroupName";
        internal static string DefaultRootGroupName => SwapModsCombined ? "Swap Mods" : "Needs Custom Swap Library";
        private static bool RootDescriptionGroupOn => Config.Get<bool>(RootGroupKey, true);
        private static bool RootGroupLast => Config.Get<bool>(RootGroupLastKey, false);
        private static bool IsRootDescriptionGroup(string name) => name == ModCategoryGrouping.RootDescriptionCategory;

        // [DAV fix] the player can rename the group; an empty name goes back to the default
        internal static string RootGroupName
        {
            get
            {
                string name = Config.Get<string>(RootGroupNameKey, "");
                return string.IsNullOrWhiteSpace(name) ? DefaultRootGroupName : name;
            }
        }

        // [DAV fix] Combine Swap Mods merges their bundles while applying mods, so no custom swap library is needed
        internal static bool SwapModsCombined => ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) && Config.Get<bool>(VeilguardOptionsData.CombineSwapModsKey, true);

        internal static string SwapLibraryGroupTip => (SwapModsCombined
            ? "These mods change the root description file. When you apply two or more of them, Frosty combines their bundles (Combine Swap Mods, experimental).\nIf one doesn't show in game, turn that off in Options > Dragon Age The Veilguard and make a custom swap library."
            : "These mods change the root description file. Each works on its own.\nTwo or more together can make bodies invisible in game, unless you make a custom swap library for them.")
            + "\n\nRight-click to rename this group. Move it to the bottom or turn it off in Options > Main Window > Mod Lists.";

        // [DAV fix] Naerys's guide to making a custom swap library, shown in Frosty with a link to her online copy; null hides the links
        internal static readonly Guide SwapLibraryTutorial = Guide.VeilguardSwapLibrary;

        // [DAV fix] ebx that two applied mods can't both change without a custom swap library; another game is one more line
        private static readonly Dictionary<ProfileVersion, string[]> SwapLibraryFiles = new Dictionary<ProfileVersion, string[]>
        {
            { ProfileVersion.DragonAgeTheVeilguard, new[] { "levels/root/rootlevel/rootlevel/description" } },
        };

        internal static string[] SwapLibraryFilesForGame()
        {
            return SwapLibraryFiles.Where(pair => ProfilesLibrary.IsLoaded(pair.Key)).SelectMany(pair => pair.Value).ToArray();
        }

        internal static bool HasRootDescription(IFrostyMod mod)
        {
            return mod?.ModDetails != null && (mod.ModDetails.HasRootResource || (mod is FrostyModCollection collection && collection.Mods.Any(m => m.ModDetails.HasRootResource)));
        }

        // [DAV fix] one such mod works on its own, so the group and filter only show for two or more
        private static int SwapLibraryModCount(IEnumerable<IFrostyMod> mods)
        {
            return mods.Sum(mod => mod is FrostyModCollection collection ? collection.Mods.Count(m => m.ModDetails.HasRootResource) : (mod?.ModDetails?.HasRootResource == true ? 1 : 0));
        }

        private bool NeedsSwapLibrary => availableMods != null && SwapLibraryModCount(availableMods) >= 2;

        private bool RootGroupWanted => RootDescriptionGroupOn && NeedsSwapLibrary;

        private void RenameRootGroup()
        {
            string name = AskCategoryName("Rename Group", RootGroupName);
            if (name == null || name == RootGroupName)
                return;

            Config.Add(RootGroupNameKey, name == DefaultRootGroupName ? "" : name);
            Config.Save();
            GroupAvailableMods();
        }

        // the group can be renamed but not deleted; it's turned off in Options
        private void AddRootGroupItems(ItemCollection items)
        {
            items.Add(CategoryMenuItem("Rename Group...", RenameRootGroup));
            MenuItem reset = CategoryMenuItem("Use the Default Name", () =>
            {
                Config.Add(RootGroupNameKey, "");
                Config.Save();
                GroupAvailableMods();
            });
            reset.IsEnabled = RootGroupName != DefaultRootGroupName;
            reset.ToolTip = "Names the group " + DefaultRootGroupName + " again.";
            ToolTipService.SetShowOnDisabled(reset, true);
            items.Add(reset);
            MenuItem delete = CategoryMenuItem("Delete Group", null);
            delete.IsEnabled = false;
            delete.ToolTip = "This group is made by Frosty, so it can't be deleted.\nTo turn it off, untick Needs Custom Swap Library Group in Options > Main Window > Mod Lists.";
            ToolTipService.SetShowOnDisabled(delete, true);
            items.Add(delete);
            if (SwapLibraryTutorial != null)
                items.Add(CategoryMenuItem("How to Make a Custom Swap Library", OpenSwapLibraryTutorial));
        }

        internal static void OpenSwapLibraryTutorial()
        {
            if (SwapLibraryTutorial == null)
                return;
            try
            {
                GuideWindow.Show(SwapLibraryTutorial);
            }
            catch (Exception e)
            {
                App.Logger.Log("Couldn't open the guide {0} ({1})", SwapLibraryTutorial.Title, e.Message);
            }
        }

        private void SwapLibraryLink_Click(object sender, RoutedEventArgs e) => OpenSwapLibraryTutorial();

        // only shown while two or more mods have the flag; the group follows installs and removals
        private void UpdateRootDescriptionButton()
        {
            bool needed = NeedsSwapLibrary;
            if (!needed)
                rootDescriptionFilterButton.IsChecked = false;
            rootDescriptionFilterButton.Visibility = needed ? Visibility.Visible : Visibility.Collapsed;
            if (foldedModGroups != null && RootGroupWanted != modCategories.RootGroup)
                Dispatcher.BeginInvoke(new Action(GroupAvailableMods), DispatcherPriority.Background);
        }

        private void rootDescriptionFilterButton_Click(object sender, RoutedEventArgs e) => RefreshFilter();

        #endregion

        #region -- Clear New --

        private void UpdateClearNewButton()
        {
            clearNewButton.Visibility = NewMods.Current.AnyNew ? Visibility.Visible : Visibility.Collapsed;
            if (workbench)
                UpdateWorkbenchNew();
            if (unreal)
                UpdateUnrealNew();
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

        private GridView ShownGridView => workbench ? wb.CollectionView : availableGridView;

        private bool ColumnsShown => unreal ? !unrealTiles : !V2FlatList;

        // first click sorts, second reverses, third goes back to the normal order
        private void AvailableColumnHeader_Click(object sender, RoutedEventArgs e)
        {
            if (!(e.OriginalSource is GridViewColumnHeader header) || header.Column == null || ShownGridView?.Columns.Contains(header.Column) != true || !(header.Column.Header is string title))
                return;
            string name = ModColumnSort.KeyOf(title);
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
            view.CustomSort = AvailableModsSort(HasCategoryList ? (IComparer)v2Sort : modCategories);
        }

        private IComparer AvailableModsSort(IComparer normal)
        {
            UpdateSortArrows();
            if (!ColumnsShown || columnSort.Column == null || (columnSort.Column == "Author" && !workbench))
                return normal;

            columnSort.Normal = normal;
            columnSort.Grouping = V2FlatList ? null : modCategories;
            return columnSort;
        }

        private void UpdateSortArrows()
        {
            if (ShownGridView == null)
                return;

            foreach (GridViewColumn column in workbench ? wb.Columns : (IEnumerable<GridViewColumn>)ShownGridView.Columns)
            {
                bool sorted = ColumnsShown && column.Header is string title && ModColumnSort.KeyOf(title) == columnSort.Column;
                column.HeaderTemplate = !sorted ? null : (DataTemplate)FindResource(columnSort.Descending ? "SortedDownHeaderTemplate" : "SortedUpHeaderTemplate");
            }
        }

        #endregion
    }

    // [Fork] Available Mods sorted by a column, inside each category; ties keep the normal order
    internal class ModColumnSort : IComparer
    {
        public static readonly string[] Columns = { "Title", "Version", "Applied", "Flags", "Link", "Author" };

        // the Workbench columns have other names
        public static string KeyOf(string header) => header == "Name" ? "Title" : header == "In pack" ? "Applied" : header;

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
                case "Author":
                    return string.Compare(a?.ModDetails?.Author, b?.ModDetails?.Author, StringComparison.CurrentCultureIgnoreCase);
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
