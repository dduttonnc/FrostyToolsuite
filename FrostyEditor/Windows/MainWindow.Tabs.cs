using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Windows;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace FrostyEditor.Windows
{
    // [Fork] the tab that is used again while looking around, and the right-click menu of the tabs
    public partial class MainWindow
    {
        private const int MaxClosedTabs = 30;

        // the tab with its name in italics, whose place the next asset takes
        private FrostyTabItem previewTab;
        private readonly List<ClosedTab> closedTabs = new List<ClosedTab>();

        private class ClosedTab
        {
            public AssetEntry Entry;
            public bool IsUnmodified;
        }

        private FrostyTabItem HomeTab => (FrostyTabItem)TabControl.Items[0];

        private IEnumerable<FrostyTabItem> OpenTabs => TabControl.Items.OfType<FrostyTabItem>().Skip(1);

        private static bool IsUnfinished(FrostyTabItem tab) => (tab.Content as FrostyAssetEditor)?.IsUnfinished == true;

        private static bool IsChanged(FrostyTabItem tab)
        {
            AssetEntry entry = (tab.Content as FrostyAssetEditor)?.AssetEntry;
            return IsUnfinished(tab) || entry != null && (entry.IsModified || entry.IsDirty);
        }

        private static bool IsUnchangedAsset(FrostyTabItem tab) => tab.Content is FrostyAssetEditor && !IsChanged(tab);

        // A window that comes to the front gives the focus back to what had it last, and a tab with the focus is picked. So the tab from before came back
        private static void KeepPicked(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (!(e.NewFocus is TabItem tab) || tab.IsSelected || tab.IsMouseOver && Mouse.LeftButton == MouseButtonState.Pressed
                || e.OldFocus is DependencyObject old && GetWindow(old) == sender || !(ItemsControl.ItemsControlFromItemContainer(tab) is TabControl tabs))
                return;
            e.Handled = true;
            (tabs.ItemContainerGenerator.ContainerFromItem(tabs.SelectedItem) as TabItem)?.Focus();
        }

        #region -- Preview tab --

        private void AddAssetTab(FrostyTabItem tab)
        {
            ConnectTab(tab);

            bool isUsed = EditorOptionsData.GetPreviewTab();
            if (previewTab != null && !isUsed)
                KeepTab(previewTab);
            if (!isUsed || isNewTab || reopenPlace > 0 || IsChanged(tab))
            {
                AddTab(tab);
                return;
            }

            // a value that is still being typed there makes it a normal tab
            if (previewTab != null)
                CommitTyped();
            if (previewTab != null && IsChanged(previewTab))
                KeepTab(previewTab);

            FrostyTabItem old = previewTab != null && TabControl.Items.Contains(previewTab) ? previewTab : null;
            SharePlace(tab);
            if (old == null)
            {
                AddTab(tab);
                return;
            }

            TabControl.Items.Insert(TabControl.Items.IndexOf(old), tab);
            // the click that opened the new asset may have come from the old tab, so that one closes right after it
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                if (old.IsPreview && TabControl.Items.Contains(old))
                    CloseTab(old);
            }));
        }

        private void SharePlace(FrostyTabItem tab)
        {
            previewTab = tab;
            tab.IsPreview = true;
            tab.ToolTip = ((FrostyAssetEditor)tab.Content).AssetEntry.Name + "\nThe next asset you open takes this tab. Click the pin to keep it.";
        }

        // the pin of a tab, or its double-click and right-click menu
        private void UnkeepTab(FrostyTabItem tab)
        {
            CommitTyped();
            RefreshTabTitle(tab);
            if (!tab.HasPin)
                return;
            // there is one shared tab, so the other one stays
            if (previewTab != null)
                KeepTab(previewTab);
            SharePlace(tab);
        }

        private void KeepTab(FrostyTabItem tab)
        {
            if (previewTab == tab)
                previewTab = null;
            if (!tab.IsPreview)
                return;
            tab.IsPreview = false;
            tab.ClearValue(ToolTipProperty);
        }

        #endregion

        #region -- New tab --

        private bool isNewTab;

        private void OpenInNewTab(AssetEntry entry)
        {
            isNewTab = true;
            try
            {
                OpenAsset(entry, entry is EbxAssetEntry);
            }
            finally
            {
                isNewTab = false;
            }
            // it was open in the shared tab already
            if (previewTab != null && previewTab.IsSelected && ((FrostyAssetEditor)previewTab.Content).AssetEntry.Name == entry.Name)
                KeepTab(previewTab);
        }

        // only where assets share a tab, else Open does the same
        internal static void AddNewTabEntry(ItemCollection items, AssetEntry entry)
        {
            if (entry != null && EditorOptionsData.GetPreviewTab())
                items.Add(Entry("Open in New Tab", "file-plus-2", () => EditorLinks.OpenInNewTab(entry), "Middle click"));
        }

        private void contextMenuOpenInNewTab_Loaded(object sender, RoutedEventArgs e)
        {
            ((MenuItem)sender).Visibility = EditorOptionsData.GetPreviewTab() ? Visibility.Visible : Visibility.Collapsed;
        }

        #endregion

        #region -- Back and forward --

        private const int MostPlaces = 50;

        // an asset, whose tab may be closed by now, or the open tab of a tool
        private class TabPlace
        {
            public AssetEntry Entry;
            public bool IsUnmodified;
            public FrostyTabItem Tool;

            public bool IsSame(TabPlace other) => other != null && Entry == other.Entry && IsUnmodified == other.IsUnmodified && Tool == other.Tool;
        }

        private readonly List<TabPlace> places = new List<TabPlace>();
        private int placeAt = -1;

        private TabPlace PlaceInFront()
        {
            FrostyTabItem tab = TabControl.SelectedItem as FrostyTabItem;
            if (tab == null || tab == HomeTab)
                return null;
            return tab.Content is FrostyAssetEditor editor ? new TabPlace { Entry = editor.AssetEntry, IsUnmodified = editor.IsReadOnly } : new TabPlace { Tool = tab };
        }

        private void Places_TabChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.OriginalSource != TabControl || isMovingTab)
                return;
            ForgetGonePlaces();
            TabPlace now = PlaceInFront();
            if (now == null || placeAt >= 0 && places[placeAt].IsSame(now))
                return;
            places.RemoveRange(placeAt + 1, places.Count - placeAt - 1);
            places.Add(now);
            if (places.Count > MostPlaces)
                places.RemoveAt(0);
            placeAt = places.Count - 1;
        }

        private void ForgetGonePlaces()
        {
            void Forget(Func<int, bool> isUseless)
            {
                for (int i = places.Count - 1; i >= 0; i--)
                {
                    if (!isUseless(i))
                        continue;
                    places.RemoveAt(i);
                    if (placeAt >= i)
                        placeAt--;
                }
            }

            Forget(i => places[i].Tool != null ? !TabControl.Items.Contains(places[i].Tool) : IsGone(places[i].Entry));
            // two visits with nothing between them any more
            Forget(i => i > 0 && places[i - 1].IsSame(places[i]));
            // the first one is gone, but others are there
            if (placeAt < 0 && places.Count > 0)
                placeAt = 0;
        }

        private void GoToPlace(int step)
        {
            CommitTyped();
            ForgetGonePlaces();
            // from the Home tab, back means the last file
            bool isThere = placeAt >= 0 && places[placeAt].IsSame(PlaceInFront());
            int to = isThere || step > 0 ? placeAt + step : placeAt;
            if (to < 0 || to >= places.Count)
                return;

            TabPlace place = places[to];
            placeAt = to;
            if (place.Tool != null)
                ShowTab(place.Tool);
            else
                OpenAsset(place.Entry, place.Entry is EbxAssetEntry, place.IsUnmodified);

            // it didn't open, or not like that any more
            if (placeAt != to || to >= places.Count || places[to].IsSame(PlaceInFront()))
                return;
            places.RemoveAt(to);
            if (!isThere || step > 0)
                placeAt--;
        }

        // for a tab that closes only to open again. The one beside it comes to the front in between
        private Action HoldPlaces()
        {
            List<TabPlace> held = places.ToList();
            int heldAt = placeAt;
            return () =>
            {
                places.Clear();
                places.AddRange(held);
                placeAt = heldAt;
            };
        }

        // the two buttons at the side of a mouse: folders and searches over the Content Browser, else the open files
        private void MouseBackOrForward(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.XButton1 && e.ChangedButton != MouseButton.XButton2)
                return;
            e.Handled = true;
            bool isBack = e.ChangedButton == MouseButton.XButton1;
            FrostyDataExplorer list = new[] { dataExplorer, legacyExplorer }.FirstOrDefault(explorer => explorer.IsBrowser && explorer.IsMouseOver);
            if (list == null)
            {
                GoToPlace(isBack ? -1 : 1);
                return;
            }
            ICommand go = isBack ? list.BackCommand : list.ForwardCommand;
            if (go.CanExecute(null))
                go.Execute(null);
        }

        #endregion

        #region -- Closing --

        private void ConnectTab(FrostyTabItem tab)
        {
            tab.HeaderDoubleClick += (s, e) => KeepTab(tab);
            tab.PinClick += (s, e) =>
            {
                if (tab.IsPreview)
                    KeepTab(tab);
                else
                    UnkeepTab(tab);
            };
            tab.RightMouseButtonClick += (s, e) =>
            {
                e.Handled = true;
                ShowTabMenu(tab);
            };
        }

        private void CloseTab(FrostyTabItem tab)
        {
            if (tab.Content is FrostyAssetEditor editor)
                ShutdownEditorAndRemoveTab(editor, tab);
            else
                RemoveTab(tab);
        }

        private void CloseTabs(Func<FrostyTabItem, bool> isMeant)
        {
            // [Editor fix] a value that was still being typed counts too
            CommitTyped();
            List<FrostyTabItem> meant = OpenTabs.Where(isMeant).ToList();
            List<FrostyTabItem> closed = meant.Where(tab => !IsUnfinished(tab)).ToList();

            // else each tab behind the one in front would come up and load before it closes too
            if (closed.Contains(TabControl.SelectedItem))
            {
                List<FrostyTabItem> left = OpenTabs.ToList();
                int place = left.IndexOf((FrostyTabItem)TabControl.SelectedItem);
                FrostyTabItem next = left.Skip(place).Concat(left.Take(place).Reverse()).FirstOrDefault(tab => !closed.Contains(tab)) ?? HomeTab;
                next.Visibility = Visibility.Visible;
                next.IsSelected = true;
            }
            foreach (FrostyTabItem tab in closed)
            {
                RememberClosed(tab);
                CloseTab(tab);
            }

            FrostyTabItem unfinished = meant.FirstOrDefault(IsUnfinished);
            if (unfinished == null)
                return;
            unfinished.IsSelected = true;
            FrostyMessageBox.Show(string.Format("{0} stays open. It has text that isn't in your project yet: press Compile to take it over, or close the tab with its X to drop it.", ((FrostyAssetEditor)unfinished.Content).AssetEntry.Filename), "Universal Frosty Editor");
        }

        private void RememberClosed(FrostyTabItem tab)
        {
            if (!(tab.Content is FrostyAssetEditor editor) || editor.AssetEntry == null)
                return;
            closedTabs.RemoveAll(closed => closed.Entry == editor.AssetEntry);
            closedTabs.Add(new ClosedTab { Entry = editor.AssetEntry, IsUnmodified = editor.IsReadOnly });
            if (closedTabs.Count > MaxClosedTabs)
                closedTabs.RemoveAt(0);
        }

        private static bool IsGone(AssetEntry entry) => entry is EbxAssetEntry ebx ? App.AssetManager.GetEbxEntry(ebx.Name) != ebx : entry.IsAdded;

        private bool IsStillThere(ClosedTab closed) => !IsGone(closed.Entry) && GetAssetTabs(closed.Entry).Count == 0;

        private void ReopenClosedTab()
        {
            closedTabs.RemoveAll(closed => !IsStillThere(closed));
            ClosedTab last = closedTabs.LastOrDefault();
            if (last == null)
                return;
            closedTabs.Remove(last);
            // at the end and as a normal tab
            reopenPlace = TabControl.Items.Count;
            OpenAsset(last.Entry, last.Entry is EbxAssetEntry, last.IsUnmodified);
            reopenPlace = 0;
        }

        private void ShowTabMenu(FrostyTabItem tab)
        {
            ContextMenu list = new ContextMenu { PlacementTarget = tab, Placement = PlacementMode.MousePoint };
            void Add(string text, string icon, Action action, bool isEnabled = true, string keys = null, string about = null)
            {
                MenuItem item = Entry(text, unreal ? icon : null, action, keys);
                item.IsEnabled = isEnabled;
                item.ToolTip = about;
                list.Items.Add(item);
            }

            bool isHome = tab == HomeTab;
            if (!isHome)
            {
                Add("Close", "x", () =>
                {
                    CommitTyped();
                    RememberClosed(tab);
                    CloseTab(tab);
                }, true, "Ctrl+W");
                Add("Close Others", null, () =>
                {
                    CommitTyped();
                    tab.IsSelected = true;
                    CloseTabs(other => other != tab);
                }, OpenTabs.Any(other => other != tab));
            }
            Add("Close Unchanged", null, () => CloseTabs(IsUnchangedAsset), OpenTabs.Any(IsUnchangedAsset), null, "Assets your project changes stay open, and so do tools such as the Bundle Editor");
            Add("Close All", null, () => CloseTabs(other => true), OpenTabs.Any(), "Ctrl+D", "Nothing gets lost: your changes are in the project as soon as you make them");
            Add("Reopen Closed Tab", "rotate-ccw", ReopenClosedTab, closedTabs.Any(IsStillThere), "Ctrl+Shift+T");

            AssetEntry entry = (tab.Content as FrostyAssetEditor)?.AssetEntry;
            if (tab.IsPreview || entry != null)
                list.Items.Add(new Separator());
            if (tab.IsPreview)
                Add("Keep This Tab", "pin", () => KeepTab(tab), true, null, "The next asset you open gets a tab of its own");
            else if (tab.HasPin)
                Add("Stop Keeping This Tab", "pin-off", () => UnkeepTab(tab), true, null, "The next asset you open takes its place");
            if (entry != null)
            {
                if (unreal)
                    Add("Show in Content Browser", "locate", () => LocateAsset(entry));
                Add("Copy Path", "clipboard", () => CopyPath(entry));
            }
            list.IsOpen = true;
        }

        #endregion
    }
}
