using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace FrostyModManager.Controls
{
    // [Fork] the Unreal layout's mod tiles: rows of equal tiles, and only the ones on or next to the screen exist
    public class ModTilesPanel : VirtualizingPanel, IScrollInfo
    {
        public static readonly DependencyProperty MinTileWidthProperty = DependencyProperty.Register(nameof(MinTileWidth), typeof(double), typeof(ModTilesPanel), new FrameworkPropertyMetadata(150.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
        public double MinTileWidth { get => (double)GetValue(MinTileWidthProperty); set => SetValue(MinTileWidthProperty, value); }

        public static readonly DependencyProperty TileHeightProperty = DependencyProperty.Register(nameof(TileHeight), typeof(double), typeof(ModTilesPanel), new FrameworkPropertyMetadata(178.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
        public double TileHeight { get => (double)GetValue(TileHeightProperty); set => SetValue(TileHeightProperty, value); }

        private const double WheelStep = 90;
        private const double LineStep = 30;

        private Size extent;
        private Size viewport;
        private double offset;
        private int columns = 1;
        private int firstShown; // stays in view when the number of columns changes
        private double tileWidth;

        protected override Size MeasureOverride(Size availableSize)
        {
            // the generator only works once the children were asked for
            UIElementCollection children = InternalChildren;
            IItemContainerGenerator generator = ItemContainerGenerator;
            int count = ItemsControl.GetItemsOwner(this)?.Items.Count ?? 0;

            double width = double.IsInfinity(availableSize.Width) ? MinTileWidth * 4 : availableSize.Width;
            double height = double.IsInfinity(availableSize.Height) ? TileHeight * 4 : availableSize.Height;
            int newColumns = Math.Max(1, (int)(width / MinTileWidth));
            if (newColumns != columns)
            {
                offset = firstShown / newColumns * TileHeight + offset % TileHeight;
                columns = newColumns;
            }
            tileWidth = Math.Floor(width / columns);
            UpdateScrollInfo(new Size(width, height), new Size(width, (count + columns - 1) / columns * TileHeight));

            int firstRow = (int)(offset / TileHeight) - 1;
            int lastRow = (int)((offset + height) / TileHeight) + 1;
            int first = Math.Max(0, firstRow * columns);
            int last = Math.Min(count - 1, (lastRow + 1) * columns - 1);

            RemoveOutside(first, last);

            Size tile = new Size(tileWidth, TileHeight);
            if (last >= first)
            {
                GeneratorPosition start = generator.GeneratorPositionFromIndex(first);
                int childIndex = start.Offset == 0 ? start.Index : start.Index + 1;
                using (generator.StartAt(start, GeneratorDirection.Forward, true))
                {
                    for (int i = first; i <= last; i++, childIndex++)
                    {
                        if (!(generator.GenerateNext(out bool isNew) is UIElement child))
                            break;
                        if (isNew)
                        {
                            if (childIndex >= children.Count)
                                AddInternalChild(child);
                            else
                                InsertInternalChild(childIndex, child);
                            generator.PrepareItemContainer(child);
                        }
                    }
                }
            }
            foreach (UIElement child in children)
                child.Measure(tile);

            return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, double.IsInfinity(availableSize.Height) ? extent.Height : availableSize.Height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                int index = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
                InternalChildren[i].Arrange(TileBounds(index));
            }
            return finalSize;
        }

        private Rect TileBounds(int index) => new Rect(index % columns * tileWidth, index / columns * TileHeight - offset, tileWidth, TileHeight);

        private void RemoveOutside(int first, int last)
        {
            for (int i = InternalChildren.Count - 1; i >= 0; i--)
            {
                GeneratorPosition position = new GeneratorPosition(i, 0);
                int index = ItemContainerGenerator.IndexFromGeneratorPosition(position);
                // the tile with the keyboard focus stays, or the arrow keys would lose their place
                if ((index >= first && index <= last) || (index >= 0 && InternalChildren[i].IsKeyboardFocusWithin))
                    continue;
                ItemContainerGenerator.Remove(position, 1);
                RemoveInternalChildRange(i, 1);
            }
        }

        protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
        {
            switch (args.Action)
            {
                case NotifyCollectionChangedAction.Remove:
                case NotifyCollectionChangedAction.Replace:
                case NotifyCollectionChangedAction.Move:
                    if (args.ItemUICount > 0)
                        RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
                    break;
            }
            InvalidateMeasure();
        }

        protected override void BringIndexIntoView(int index)
        {
            if (index < 0)
                return;
            ShowRow(index);
            UpdateLayout();
        }

        private void ShowRow(int index)
        {
            double top = index / columns * TileHeight;
            if (top < offset || viewport.Height < TileHeight)
                SetVerticalOffset(top);
            else if (top + TileHeight > offset + viewport.Height)
                SetVerticalOffset(top + TileHeight - viewport.Height);
        }

        #region -- IScrollInfo --

        public ScrollViewer ScrollOwner { get; set; }
        public bool CanHorizontallyScroll { get; set; }
        public bool CanVerticallyScroll { get; set; }
        public double ExtentWidth => extent.Width;
        public double ExtentHeight => extent.Height;
        public double ViewportWidth => viewport.Width;
        public double ViewportHeight => viewport.Height;
        public double HorizontalOffset => 0;
        public double VerticalOffset => offset;

        private void UpdateScrollInfo(Size newViewport, Size newExtent)
        {
            double newOffset = Math.Max(0, Math.Min(offset, newExtent.Height - newViewport.Height));
            if (newViewport == viewport && newExtent == extent && newOffset == offset)
                return;
            viewport = newViewport;
            extent = newExtent;
            if (newOffset < offset)
                firstShown = (int)(newOffset / TileHeight) * columns;
            offset = newOffset;
            ScrollOwner?.InvalidateScrollInfo();
        }

        public void SetVerticalOffset(double value)
        {
            value = Math.Max(0, Math.Min(value, extent.Height - viewport.Height));
            if (value == offset || double.IsNaN(value))
                return;
            offset = value;
            firstShown = (int)(offset / TileHeight) * columns;
            ScrollOwner?.InvalidateScrollInfo();
            InvalidateMeasure();
        }

        public Rect MakeVisible(Visual visual, Rect rectangle)
        {
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                if (InternalChildren[i] != visual && !InternalChildren[i].IsAncestorOf(visual))
                    continue;
                int index = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
                ShowRow(index);
                return TileBounds(index);
            }
            return rectangle;
        }

        public void SetHorizontalOffset(double value) { }
        public void LineUp() => SetVerticalOffset(offset - LineStep);
        public void LineDown() => SetVerticalOffset(offset + LineStep);
        public void MouseWheelUp() => SetVerticalOffset(offset - WheelStep);
        public void MouseWheelDown() => SetVerticalOffset(offset + WheelStep);
        public void PageUp() => SetVerticalOffset(offset - viewport.Height);
        public void PageDown() => SetVerticalOffset(offset + viewport.Height);
        public void LineLeft() { }
        public void LineRight() { }
        public void PageLeft() { }
        public void PageRight() { }
        public void MouseWheelLeft() { }
        public void MouseWheelRight() { }

        #endregion
    }
}
