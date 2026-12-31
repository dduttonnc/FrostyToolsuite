using Frosty.Core.Mod;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace FrostyModManager.Controls
{
    // [Fork] WPF guesses the height of categories it hasn't drawn yet and forgets the others on every refresh, so the scroll bar kept jumping. Here they are worked out
    public class ModListView : ListView, IContainItemStorage
    {
        private enum GroupState { Open, Folded, Hidden }

        private class Stored
        {
            public GroupState State;
            public int Count;
            public readonly Dictionary<DependencyProperty, object> Values = new Dictionary<DependencyProperty, object>();
        }

        private static readonly object NoItem = new object();

        private readonly Dictionary<object, Stored> storage = new Dictionary<object, Stored>();
        private double headerHeight = double.NaN;
        private double rowHeight = double.NaN;
        private double width;

        internal Func<string, bool> IsGroupOpen;
        internal Func<string, bool> IsGroupHidden;

        // the rows of another layout have another height
        internal void ForgetHeights()
        {
            storage.Clear();
            headerHeight = rowHeight = double.NaN;
        }

        private GroupState StateOf(CollectionViewGroup group)
        {
            if (!(group.Name is string name))
                return GroupState.Open;
            if (IsGroupHidden?.Invoke(name) == true)
                return GroupState.Hidden;
            return IsGroupOpen?.Invoke(name) == false ? GroupState.Folded : GroupState.Open;
        }

        object IContainItemStorage.ReadItemValue(object item, DependencyProperty dp)
        {
            object value = null;
            if (storage.TryGetValue(item ?? NoItem, out Stored stored))
                stored.Values.TryGetValue(dp, out value);
            // the name of WPF's own property; without a match it guesses as before
            if (!(item is CollectionViewGroup group) || dp.Name != "ContainerSize")
                return value;

            GroupState state = StateOf(group);
            if (value != null && stored.State == state && stored.Count == group.ItemCount)
                return value;
            if (state == GroupState.Hidden)
                return new Size(width, 0);
            if (double.IsNaN(headerHeight) || (state == GroupState.Open && double.IsNaN(rowHeight)))
                return value;
            return new Size(width, headerHeight + (state == GroupState.Open ? group.ItemCount * rowHeight : 0));
        }

        void IContainItemStorage.StoreItemValue(object item, DependencyProperty dp, object value)
        {
            if (!storage.TryGetValue(item ?? NoItem, out Stored stored))
                storage[item ?? NoItem] = stored = new Stored();
            stored.Values[dp] = value;
            if (dp.Name == "ContainerSize" && value is Size size && item is CollectionViewGroup group)
                Learn(stored, group, size);
        }

        private void Learn(Stored stored, CollectionViewGroup group, Size size)
        {
            stored.State = StateOf(group);
            stored.Count = group.ItemCount;
            width = Math.Max(width, size.Width);
            if (stored.State == GroupState.Hidden || !(ItemContainerGenerator.ContainerFromItem(group) is GroupItem container) || !(container is IHierarchicalVirtualizationAndScrollInfo info))
                return;

            double rows = stored.State == GroupState.Open ? info.ItemDesiredSizes.PixelSize.Height : 0;
            // from a drawn row, because WPF only guesses the others; collections can be open and taller
            ListViewItem row = info.ItemsHost?.Children.OfType<ListViewItem>().FirstOrDefault(item => item.DesiredSize.Height > 0 && !(item.Content is FrostyModCollection));
            if (row != null)
                rowHeight = row.DesiredSize.Height;
            if (size.Height > rows && (rows > 0 || stored.State == GroupState.Folded))
                headerHeight = size.Height - rows;
        }

        void IContainItemStorage.ClearItemValue(object item, DependencyProperty dp)
        {
            if (storage.TryGetValue(item ?? NoItem, out Stored stored))
                stored.Values.Remove(dp);
        }

        void IContainItemStorage.ClearValue(DependencyProperty dp)
        {
            foreach (Stored stored in storage.Values)
                stored.Values.Remove(dp);
        }

        void IContainItemStorage.Clear() => storage.Clear();
    }

    // WPF starts out taking every category for as tall as the first one, until it has drawn one that isn't
    public class ModGroupsPanel : VirtualizingStackPanel
    {
        private static readonly PropertyInfo SameHeights = typeof(VirtualizingStackPanel).GetProperty("AreContainersUniformlySized", BindingFlags.Instance | BindingFlags.NonPublic);

        public ModGroupsPanel()
        {
            SameHeights?.SetValue(this, false);
        }

        // a refresh adds the categories one by one, and WPF can crash when it works out what is on screen in between
        protected override bool ShouldItemsChangeAffectLayoutCore(bool areItemChangesLocal, ItemsChangedEventArgs args) => true;
    }
}
