using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Frosty.Core.Controls
{
    public class VirtualizingTilePanel : VirtualizingPanel, IScrollInfo
    {
        public VirtualizingTilePanel()
        {
            // For use in the IScrollInfo implementation
            this.RenderTransform = _trans;
        }

        // Dependency property that controls the size of the child elements
        public static readonly DependencyProperty ChildSizeProperty
           = DependencyProperty.RegisterAttached("ChildSize", typeof(double), typeof(VirtualizingTilePanel),
              new FrameworkPropertyMetadata(200.0d, FrameworkPropertyMetadataOptions.AffectsMeasure |
              FrameworkPropertyMetadataOptions.AffectsArrange));

        // Accessor for the child size dependency property
        public double ChildSize
        {
            get => (double)GetValue(ChildSizeProperty);
            set => SetValue(ChildSizeProperty, value);
        }

        // [Fork] room under the picture, and how far one step of the mouse wheel goes
        public double ExtraHeight { get; set; } = 40;
        public double WheelStep { get; set; } = 10;

        // [Fork] for rows of text in one or more sets beside each other: how wide a set is at least
        public double LeastWidth { get; set; }

        public static readonly RoutedEvent FitChangedEvent = EventManager.RegisterRoutedEvent("FitChanged", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(VirtualizingTilePanel));
        public int PerRow => childrenPerRow;
        public double TileWidth => actualChildWidth;

        // [Fork] an asset that is out of sight can be scrolled to
        protected override void BringIndexIntoView(int index)
        {
            if (childrenPerRow == 0 || actualChildHeight <= 0)
                return;
            ShowRow(index / childrenPerRow);
            UpdateLayout();
        }

        private void ShowRow(int row)
        {
            double top = row * actualChildHeight;
            if (top < _offset.Y)
                SetVerticalOffset(top);
            else if (top + actualChildHeight > _offset.Y + _viewport.Height)
                // the top of the tile where there's no room for all of it
                SetVerticalOffset(Math.Min(top, top + actualChildHeight - _viewport.Height));
        }

        private double actualChildWidth;
        private double actualChildHeight;
        private int childrenPerRow;

        /// <summary>
        /// Measure the children
        /// </summary>
        /// <param name="availableSize">Size available</param>
        /// <returns>Size desired</returns>
        protected override Size MeasureOverride(Size availableSize)
        {
            UpdateScrollInfo(availableSize);

            // Figure out range that's visible based on layout algorithm
            GetVisibleRange(out int firstVisibleItemIndex, out int lastVisibleItemIndex);

            // We need to access InternalChildren before the generator to work around a bug
            UIElementCollection children = this.InternalChildren;
            IItemContainerGenerator generator = this.ItemContainerGenerator;

            // [Editor fix] tiles that go out of sight are used again for the ones that come in. Each was built from nothing before, which made scrolling lag
            CleanUpItems(firstVisibleItemIndex, lastVisibleItemIndex);

            if (lastVisibleItemIndex >= firstVisibleItemIndex)
            {
                GeneratorPosition startPos = generator.GeneratorPositionFromIndex(firstVisibleItemIndex);
                using (generator.StartAt(startPos, GeneratorDirection.Forward, true))
                {
                    for (int itemIndex = firstVisibleItemIndex; itemIndex <= lastVisibleItemIndex; ++itemIndex)
                    {
                        if (!(generator.GenerateNext(out _) is UIElement child))
                            break;
                        // the generator doesn't call a tile new that it uses again
                        if (!places.ContainsKey(child))
                        {
                            if (VisualTreeHelper.GetParent(child) == null)
                                AddInternalChild(child);
                            generator.PrepareItemContainer(child);
                            places[child] = itemIndex;
                            child.Measure(GetChildSize());
                        }
                    }
                }
            }

            for (int i = children.Count - 1; i >= 0; i--)
            {
                if (!places.ContainsKey(children[i]))
                    RemoveInternalChildRange(i, 1);
            }

            return availableSize;
        }

        /// <summary>
        /// Arrange the children
        /// </summary>
        /// <param name="finalSize">Size available</param>
        /// <returns>Size used</returns>
        protected override Size ArrangeOverride(Size finalSize)
        {
            UpdateScrollInfo(finalSize);

            foreach (UIElement child in InternalChildren)
            {
                if (places.TryGetValue(child, out int itemIndex))
                    ArrangeChild(itemIndex, child, finalSize);
            }

            return finalSize;
        }

        // the item each tile shows. The tiles themselves are in no order
        private readonly Dictionary<UIElement, int> places = new Dictionary<UIElement, int>();

        private void CleanUpItems(int minDesiredGenerated, int maxDesiredGenerated)
        {
            IItemContainerGenerator generator = this.ItemContainerGenerator;
            ItemsControl owner = ItemsControl.GetItemsOwner(this);
            IRecyclingItemContainerGenerator recycling = GetVirtualizationMode(owner) == VirtualizationMode.Recycling ? generator as IRecyclingItemContainerGenerator : null;

            places.Clear();
            foreach (UIElement child in InternalChildren)
            {
                int itemIndex = owner.ItemContainerGenerator.IndexFromContainer(child);
                if (itemIndex < 0)
                    continue;
                // the arrow keys go on from the tile with the focus, also when it is out of sight
                if ((itemIndex >= minDesiredGenerated && itemIndex <= maxDesiredGenerated) || child.IsKeyboardFocusWithin)
                {
                    places[child] = itemIndex;
                    child.Measure(GetChildSize());
                    continue;
                }
                GeneratorPosition position = generator.GeneratorPositionFromIndex(itemIndex);
                if (recycling != null)
                    recycling.Recycle(position, 1);
                else
                    generator.Remove(position, 1);
            }
        }

        // a changed list measures again, and that takes out the tiles without an item
        protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
        {
            places.Clear();
            InvalidateMeasure();
        }

        #region Layout specific code
        // I've isolated the layout specific code to this region. If you want to do something other than tiling, this is
        // where you'll make your changes

        /// <summary>
        /// Calculate the extent of the view based on the available size
        /// </summary>
        /// <param name="availableSize">available size</param>
        /// <param name="itemCount">number of data items</param>
        /// <returns></returns>
        private Size CalculateExtent(Size availableSize, int itemCount)
        {
            int before = childrenPerRow;
            double widthBefore = actualChildWidth, dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            childrenPerRow = CalculateChildrenPerRow(availableSize);

            // whole pixels, or the text of some tiles is blurred
            actualChildWidth = Math.Floor(availableSize.Width / childrenPerRow * dpi) / dpi;
            actualChildHeight = Math.Round((ChildSize + ExtraHeight) * dpi) / dpi;
            if (before != childrenPerRow || widthBefore != actualChildWidth)
                RaiseEvent(new RoutedEventArgs(FitChangedEvent, this));

            // See how big we are
            return new Size(childrenPerRow * actualChildWidth,
                actualChildHeight * Math.Ceiling((double)itemCount / childrenPerRow));
        }

        /// <summary>
        /// Get the range of children that are visible
        /// </summary>
        /// <param name="firstVisibleItemIndex">The item index of the first visible item</param>
        /// <param name="lastVisibleItemIndex">The item index of the last visible item</param>
        private void GetVisibleRange(out int firstVisibleItemIndex, out int lastVisibleItemIndex)
        {
            firstVisibleItemIndex = (int)Math.Floor(_offset.Y / actualChildHeight) * childrenPerRow;
            lastVisibleItemIndex = (int)Math.Ceiling((_offset.Y + _viewport.Height) / actualChildHeight) * childrenPerRow - 1;

            ItemsControl itemsControl = ItemsControl.GetItemsOwner(this);
            int itemCount = itemsControl.HasItems ? itemsControl.Items.Count : 0;
            if (lastVisibleItemIndex >= itemCount)
                lastVisibleItemIndex = itemCount - 1;

        }

        /// <summary>
        /// Get the size of the children. We assume they are all the same
        /// </summary>
        /// <returns>The size</returns>
        private Size GetChildSize()
        {
            return new Size(actualChildWidth, actualChildHeight);
        }

        /// <summary>
        /// Position a child
        /// </summary>
        /// <param name="itemIndex">The data item index of the child</param>
        /// <param name="child">The element to position</param>
        /// <param name="finalSize">The size of the panel</param>
        private void ArrangeChild(int itemIndex, UIElement child, Size finalSize)
        {
            int row = itemIndex / childrenPerRow;
            int column = itemIndex % childrenPerRow;

            child.Arrange(new Rect(column * actualChildWidth, row * actualChildHeight, actualChildWidth, actualChildHeight));
        }

        /// <summary>
        /// Helper function for tiling layout
        /// </summary>
        /// <param name="availableSize">Size available</param>
        /// <returns></returns>
        private int CalculateChildrenPerRow(Size availableSize)
        {
            // Figure out how many children fit on each row
            int childrenPerRow;
            if (availableSize.Width == Double.PositiveInfinity)
                childrenPerRow = this.Children.Count;
            else
                childrenPerRow = Math.Max(1, (int)Math.Floor(availableSize.Width / (LeastWidth > 0 ? LeastWidth : ChildSize)));
            return childrenPerRow;
        }

        #endregion

        #region IScrollInfo implementation
        // See Ben Constable's series of posts at http://blogs.msdn.com/bencon/


        private void UpdateScrollInfo(Size availableSize)
        {
            // See how many items there are
            ItemsControl itemsControl = ItemsControl.GetItemsOwner(this);
            int itemCount = itemsControl.HasItems ? itemsControl.Items.Count : 0;

            Size extent = CalculateExtent(availableSize, itemCount);
            // Update extent
            if (extent != _extent)
            {
                _extent = extent;
                _owner?.InvalidateScrollInfo();
            }

            // Update viewport
            if (availableSize != _viewport)
            {
                _viewport = availableSize;
                _owner?.InvalidateScrollInfo();
            }

            // [Editor fix] a shorter list kept the old place, which cut off its first tiles
            double last = Math.Max(0, _extent.Height - _viewport.Height);
            if (_offset.Y > last)
            {
                _offset.Y = last;
                _trans.Y = -last;
                _owner?.InvalidateScrollInfo();
            }
        }

        public ScrollViewer ScrollOwner
        {
            get => _owner;
            set => _owner = value;
        }

        public bool CanHorizontallyScroll
        {
            get => _canHScroll;
            set => _canHScroll = value;
        }

        public bool CanVerticallyScroll
        {
            get => _canVScroll;
            set => _canVScroll = value;
        }

        public double HorizontalOffset => _offset.X;
        public double VerticalOffset => _offset.Y;
        public double ExtentHeight => _extent.Height;
        public double ExtentWidth => _extent.Width;
        public double ViewportHeight => _viewport.Height;
        public double ViewportWidth => _viewport.Width;

        public void LineUp()   => SetVerticalOffset(this.VerticalOffset - 10);
        public void LineDown() => SetVerticalOffset(this.VerticalOffset + 10);

        public void PageUp()   => SetVerticalOffset(this.VerticalOffset - _viewport.Height);
        public void PageDown() => SetVerticalOffset(this.VerticalOffset + _viewport.Height);

        public void MouseWheelUp()   => SetVerticalOffset(this.VerticalOffset - WheelStep);
        public void MouseWheelDown() => SetVerticalOffset(this.VerticalOffset + WheelStep);

        public Rect MakeVisible(Visual visual, Rect rectangle)
        {
            foreach (UIElement child in InternalChildren)
            {
                if (child == visual || child.IsAncestorOf(visual))
                {
                    int itemIndex = ItemsControl.GetItemsOwner(this).ItemContainerGenerator.IndexFromContainer(child);
                    if (itemIndex >= 0)
                        ShowRow(itemIndex / Math.Max(1, childrenPerRow));
                    return rectangle;
                }
            }
            return new Rect();
        }

        // [Editor fix] scrolling sideways, or to the very end, showed an error for each step
        public void LineLeft() { }
        public void LineRight() { }

        public void MouseWheelLeft() { }
        public void MouseWheelRight() { }

        public void PageLeft() { }
        public void PageRight() { }

        public void SetHorizontalOffset(double offset) { }
        public void SetVerticalOffset(double offset)
        {
            if (offset < 0 || _viewport.Height >= _extent.Height)
            {
                offset = 0;
            }
            else
            {
                if (offset + _viewport.Height >= _extent.Height)
                {
                    offset = _extent.Height - _viewport.Height;
                }
            }

            _offset.Y = offset;

            _owner?.InvalidateScrollInfo();

            _trans.Y = -offset;

            // Force us to realize the correct children
            InvalidateMeasure();
        }

        private TranslateTransform _trans = new TranslateTransform();
        private ScrollViewer _owner;
        private bool _canHScroll = false;
        private bool _canVScroll = false;
        private Size _extent = new Size(0, 0);
        private Size _viewport = new Size(0, 0);
        private Point _offset;

        #endregion

    }
}
