using Frosty.Controls;
using Frosty.Core.Controls;
using Frosty.Core.Misc;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace Frosty.Core.Windows
{
    // [Fork] the Mod Manager's Options page: groups in a sidebar, the picked one's settings on the right. The Editor has it in both layouts, with icons
    public partial class OptionsWindow
    {
        public class SidebarEntry
        {
            public string Name { get; set; }
            public string Group { get; set; }
            // line icon, only in the Editor
            public string Icon { get; set; }
            public FrostyPropertyGrid Grid { get; set; }
            // null shows the whole page
            public string[] Categories { get; set; }

            public bool HasMatch => Grid.Categories.Any(c => !c.IsHidden && (Categories == null || Categories.Contains(c.DisplayName)));
        }

        private const string ManagerGroup = "MOD MANAGER";
        private const string EditorGroup = "EDITOR";
        private const string GameGroup = "GAME";
        private const string PluginGroup = "PLUGINS";
        private const string SidebarPageKey = "OptionsSidebarPage";

        // sidebar entries for the Mod Manager page: name, then the groups of ModManagerOptionsData it shows
        private static readonly string[][] managerEntries =
        {
            new[] { "Launch & Startup", "Launch", "Startup and Loading" },
            new[] { "Mods", "Mods & ModData" },
            new[] { "Main Window", "Main Window" },
            new[] { "Appearance", "Theme", "Dragon Age Day" },
            new[] { "System", "Performance", "Logging", "Updates" },
        };

        private static readonly string[][] editorEntries =
        {
            new[] { "Editor", "Editor", "Autosave", "Text Editor" },
            new[] { "Layout and Theme", "Interface" },
            new[] { "Mods and Launch", "Mod Settings", "Launch", "Mods & ModData" },
            new[] { "System", "Performance", "Logging", "Updates", "Export to XML", "Discord RPC" },
        };

        private static readonly Type[] gamePageTypes = { typeof(DaiPatchVersionOptionsData), typeof(VeilguardOptionsData), typeof(DeadSpaceOptionsData), typeof(MirrorsEdgeOptionsData), typeof(BattlefrontOptionsData) };

        private static readonly Dictionary<string, string> entryIcons = new Dictionary<string, string>
        {
            { "Editor", "pencil" }, { "Layout and Theme", "layout-dashboard" }, { "Mods and Launch", "play" }, { "System", "gauge" }, { "Bioware Localization Options", "languages" }, { "Launch Options", "play" },
            { "Mesh Options", "box" }, { "Sound Options", "audio-lines" },
        };

        private readonly bool isEditor = App.PluginManager.IsManagerType(PluginManagerType.Editor);
        private string SizeKey => isEditor ? "OptionsUnrealWindow" : "OptionsSidebarWindow";
        private readonly ObservableCollection<SidebarEntry> sidebarEntries = new ObservableCollection<SidebarEntry>();
        private ListCollectionView sidebarView;
        private SidebarEntry pickedEntry;
        private string openedSidebarPage;
        private DispatcherTimer searchTimer;
        private bool searching;
        private bool selectingForSearch;
        private string searchText = "";

        public class Setting
        {
            public string Name { get; set; }
            public string About { get; set; }
            // the entry in the sidebar, and the title above the setting
            public string Page { get; set; }
            public string Group { get; set; }
        }

        // the setting to open with, null for the page from last time
        public Setting Start { get; set; }

        // every setting of every page, for a search from outside
        public static List<Setting> ListSettings()
        {
            List<Setting> found = new List<Setting>();
            foreach (OptionsExtension data in CreateOptions())
            {
                string[][] layout = (data as IPropertyGridLayout)?.GetCategoryLayout();
                foreach (PropertyInfo setting in data.GetType().GetProperties())
                {
                    if (setting.GetCustomAttribute<FrostySdk.Attributes.IsHiddenAttribute>() != null || setting.GetIndexParameters().Length > 0)
                        continue;
                    string group = layout?.FirstOrDefault(row => row.Skip(1).Contains(setting.Name))?[0] ?? setting.GetCustomAttribute<FrostySdk.Attributes.CategoryAttribute>()?.Name ?? "Misc";
                    group = group.Split('/')[0];
                    found.Add(new Setting
                    {
                        Name = setting.GetCustomAttribute<FrostySdk.Attributes.DisplayNameAttribute>()?.Name ?? setting.Name,
                        About = setting.GetCustomAttribute<FrostySdk.Attributes.DescriptionAttribute>()?.Description ?? "",
                        Group = group,
                        Page = data is EditorOptionsData ? editorEntries.FirstOrDefault(row => row.Skip(1).Contains(group))?[0] ?? group : HeaderOf(data),
                    });
                }
            }
            return found;
        }

        private static string HeaderOf(OptionsExtension data) => (string)new OptionsDisplayNameToStringConverter().Convert(data, null, null, null);

        private void SetUpSidebar()
        {
            if (isEditor)
            {
                Width = 940;
                Height = 700;
                sidebarColumn.Width = new GridLength(228);
                sidebarGlass.Visibility = Visibility.Collapsed;
                sidebarSearchBox.WatermarkText = "Search every setting";
            }

            sidebarView = new ListCollectionView(sidebarEntries);
            sidebarView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SidebarEntry.Group)));
            sidebarView.Filter = entry => searchText.Length == 0 || ((SidebarEntry)entry).HasMatch;
            sidebarList.ItemsSource = sidebarView;

            searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            searchTimer.Tick += SearchTimer_Tick;
            openedSidebarPage = Config.Get<string>(SidebarPageKey, "");
        }

        private void AddSidebarPage(string header, FrostyPropertyGrid pg, OptionsExtension optionData)
        {
            pg.Visibility = Visibility.Collapsed;
            sidebarPageHost.Children.Add(pg);

            if (!(optionData is ModManagerOptionsData) && !(optionData is EditorOptionsData))
            {
                string group = gamePageTypes.Contains(optionData.GetType()) ? GameGroup : PluginGroup;
                sidebarEntries.Add(new SidebarEntry { Name = header, Group = group, Grid = pg, Icon = IconOf(header, group == GameGroup ? "gamepad-2" : "puzzle") });
                return;
            }

            // every group of the page gets an entry, the ones not in the table their own
            List<string> groups = pg.GetCategoryNames().Where(name => !name.Contains("/")).ToList();
            string[][] table = isEditor ? editorEntries : managerEntries;
            string mainGroup = isEditor ? EditorGroup : ManagerGroup;
            foreach (string[] row in table)
            {
                string[] shown = row.Skip(1).Where(groups.Contains).ToArray();
                if (shown.Length > 0)
                    sidebarEntries.Add(new SidebarEntry { Name = row[0], Group = mainGroup, Grid = pg, Categories = shown, Icon = IconOf(row[0], "settings") });
            }
            foreach (string name in groups.Where(name => !table.Any(row => row.Skip(1).Contains(name))))
                sidebarEntries.Add(new SidebarEntry { Name = name, Group = mainGroup, Grid = pg, Categories = new[] { name }, Icon = IconOf(name, "settings") });
        }

        private string IconOf(string entry, string other) => !isEditor ? null : entryIcons.TryGetValue(entry, out string icon) ? icon : other;

        // [Fork] the Original layout has its own colors, so the themes are greyed out while it is picked
        private static void LockThemes(FrostyPropertyGrid pg)
        {
            List<FrostyPropertyGridItemData> settings = pg.Categories.SelectMany(group => group.Children).ToList();
            FrostyPropertyGridItemData layout = settings.First(item => item.Name == nameof(ModManagerOptionsData.Layout));
            List<FrostyPropertyGridItemData> themes = settings.Where(item => item.Name == nameof(BaseOptionsData.Theme) || item.Name == nameof(BaseOptionsData.DragonAgeDayTheme)).ToList();

            void Update()
            {
                bool original = ((CustomComboData<string, string>)layout.Value).SelectedValue == ModManagerOptionsData.OriginalLayout;
                foreach (FrostyPropertyGridItemData theme in themes)
                    theme.IsEnabled = !original;
            }

            layout.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == "Value")
                    Update();
            };
            Update();
        }

        // [Fork] the colors change while the Gamma slider moves
        private void FollowGamma(FrostyPropertyGrid pg)
        {
            FrostyPropertyGridItemData gamma = pg.Categories.SelectMany(group => group.Children).First(item => item.Name == nameof(ModManagerOptionsData.Gamma));

            void Update()
            {
                FrostyThemeManager.SetGamma((double)gamma.Value);
                FrostyThemeManager.KeepUsualControls(this);
            }

            gamma.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == "Value")
                    Update();
            };
            Update();
        }

        private void ClearSidebar()
        {
            pickedEntry = null;
            sidebarEntries.Clear();
            sidebarPageHost.Children.Clear();
        }

        private void ReselectSidebar(string name)
        {
            SidebarEntry entry = sidebarView.Cast<SidebarEntry>().FirstOrDefault(e => e.Name == name) ?? sidebarView.Cast<SidebarEntry>().FirstOrDefault();
            sidebarList.SelectedItem = entry;
            if (searchText.Length > 0)
                RestartSearch();
        }

        private void sidebarList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(sidebarList.SelectedItem is SidebarEntry entry))
                return;

            if (!selectingForSearch)
                pickedEntry = entry;
            ShowEntry(entry);
        }

        private void ShowEntry(SidebarEntry entry)
        {
            foreach (FrostyPropertyGrid pg in sidebarPageHost.Children)
                pg.Visibility = (pg == entry?.Grid) ? Visibility.Visible : Visibility.Collapsed;
            entry?.Grid.ShowCategories(entry.Categories);
        }

        private bool SaveSidebarPage()
        {
            if (pickedEntry == null || pickedEntry.Name == openedSidebarPage)
                return false;
            Config.Add(SidebarPageKey, pickedEntry.Name);
            return true;
        }

        private void OptionsWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                sidebarSearchBox.Focus();
                sidebarSearchBox.SelectAll();
                e.Handled = true;
            }
        }

        private void sidebarSearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && sidebarSearchBox.Text.Length > 0)
            {
                sidebarSearchBox.Text = "";
                e.Handled = true;
            }
        }

        private void sidebarSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            RestartSearch();
        }

        private void RestartSearch()
        {
            if (searchTimer == null)
                return;
            searchTimer.Stop();
            searchTimer.Start();
        }

        private async void SearchTimer_Tick(object sender, EventArgs e)
        {
            searchTimer.Stop();
            if (searching)
            {
                // try again once the running search is done; the pages may have been reloaded
                searchTimer.Start();
                return;
            }

            // typing goes on while the pages filter, so go again until the text stays the same
            searching = true;
            string text;
            do
            {
                text = sidebarSearchBox.Text.Trim();
                foreach (FrostyPropertyGrid pg in pages.Select(page => page.Value).ToList())
                    await pg.FilterAsync(text);
            }
            while (text != sidebarSearchBox.Text.Trim());
            searching = false;

            searchText = text;
            sidebarView.Refresh();

            // the player's own pick comes back when the search is cleared
            SidebarEntry entry = (pickedEntry != null && sidebarView.Contains(pickedEntry)) ? pickedEntry : sidebarView.Cast<SidebarEntry>().FirstOrDefault();
            selectingForSearch = true;
            sidebarList.SelectedItem = entry;
            selectingForSearch = false;

            sidebarNoMatch.Visibility = (entry == null) ? Visibility.Visible : Visibility.Collapsed;
            sidebarPageHost.Visibility = (entry == null) ? Visibility.Collapsed : Visibility.Visible;
            ShowEntry(entry);
        }
    }
}
