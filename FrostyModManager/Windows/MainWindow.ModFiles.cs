using Frosty.Core;
using Frosty.Controls;
using Frosty.Core.Mod;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace FrostyModManager
{
    // [DAI fix] which file a mod is: Show in Folder, and the Applied Mods selection found in Available Mods
    public partial class MainWindow
    {
        internal const string FollowSelectionKey = "AppliedSelectsAvailable";

        internal static bool HasModFile(IFrostyMod mod) => !string.IsNullOrEmpty(mod?.Path);

        internal static void ShowModInFolder(IFrostyMod mod)
        {
            if (HasModFile(mod))
                ShowFileInFolder(mod.Path, mod.Filename);
        }

        internal static void ShowFileInFolder(string path, string name)
        {
            try
            {
                path = Path.GetFullPath(path);
                if (File.Exists(path))
                    Process.Start("explorer.exe", $"/select,\"{path}\"");
                else
                    FrostyMessageBox.Show($"\"{name}\" is no longer in its folder.\r\n\r\n{Path.GetDirectoryName(path)}", "Universal Frosty Mod Manager");
            }
            catch (Exception ex)
            {
                FrostyMessageBox.Show($"The folder could not be opened.\r\n\r\n{path}\r\n\r\n{ex.Message}", "Universal Frosty Mod Manager");
            }
        }

        private void availableModsShowInFolderMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (availableModsList.SelectedItem is NotInstalledMod notInstalled)
                ShowFileInFolder(notInstalled.Path, notInstalled.Filename);
            else
                ShowModInFolder(availableModsList.SelectedItem as IFrostyMod);
        }

        private void appliedModsShowInFolderMenuItem_Click(object sender, RoutedEventArgs e)
            => ShowModInFolder((appliedModsList.SelectedItem as FrostyAppliedMod)?.Mod);

        // only for the player's own clicks and arrow keys, not selections made in code
        private void FollowAppliedSelection()
        {
            if (!appliedModsList.IsKeyboardFocusWithin || appliedModsList.SelectedItems.Count != 1 || !Config.Get<bool>(FollowSelectionKey, false))
                return;

            IFrostyMod mod = (appliedModsList.SelectedItem as FrostyAppliedMod)?.Mod;
            if (mod == null || availableModsList.ItemsSource == null)
                return;

            // a mod from a collection is shown as its collection
            if (!availableMods.Contains(mod))
                mod = availableMods.OfType<FrostyModCollection>().FirstOrDefault(collection => collection.Mods.Contains(mod as FrostyMod));
            if (mod == null)
                return;

            if (V2FlatList && !V2CategoryMatch(mod))
                SelectV2Category(modCategories.CategoryOf(mod));

            // hidden by the Filter box or the applied filter buttons
            if (!availableModsList.Items.Contains(mod))
                return;

            if (!V2FlatList)
                UnfoldModGroup(modCategories.CategoryOf(mod));

            SelectForCode(mod);
            Dispatcher.BeginInvoke(new Action(() => availableModsList.ScrollIntoView(mod)), DispatcherPriority.Loaded);
        }

        // opens the category and every category it's in
        private void UnfoldModGroup(string path)
        {
            ICollectionView view = CollectionViewSource.GetDefaultView(availableModsList.ItemsSource);
            if (view?.Groups == null || path == null)
                return;

            bool searching = availableModsFilterTextBox.Text != "";
            bool changed = false;
            foreach (CollectionViewGroup group in view.Groups.OfType<CollectionViewGroup>())
            {
                if (!(group.Name is string name) || !(ModCategoryGrouping.Nested ? ModCategoryGrouping.IsSameOrInside(path, name) : SameCategory(path, name)))
                    continue;

                if (availableModsList.ItemContainerGenerator.ContainerFromItem(group) is GroupItem item && FindExpander(item) is Expander expander)
                    expander.IsExpanded = true;
                else if (!searching && foldedModGroups != null && foldedModGroups.Remove(name))
                    changed = true;
            }

            if (changed)
                Config.Add(FoldedGroupsKey, string.Join("|", foldedModGroups), ConfigScope.Game);
            UpdateSubcategoryVisibility();
        }

        private void SelectV2Category(string path)
        {
            UnfoldV2Parents(path);
            if (!(v2CategoryList.ItemsSource is IEnumerable<V2Category> categories))
                return;

            V2Category category = categories.FirstOrDefault(c => c.Path != null && SameCategory(c.Path, path)) ?? categories.FirstOrDefault(c => c.Path == null);
            if (category != null)
                v2CategoryList.SelectedItem = category;
        }
    }
}
