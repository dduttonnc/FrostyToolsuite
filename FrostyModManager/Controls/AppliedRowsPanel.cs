using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FrostyModManager.Controls
{
    // [Fork] stacks the applied mods like a DockPanel, from the bottom up with Dock.Bottom, but only rows on or near the screen get their contents
    public class AppliedRowsPanel : DockPanel
    {
        private const double FirstRowHeight = 24;
        private const double UnknownViewport = 1000;

        private static readonly DependencyProperty LastHeightProperty = DependencyProperty.RegisterAttached("LastHeight", typeof(double), typeof(AppliedRowsPanel), new PropertyMetadata(double.NaN));

        // for rows that never had contents: the usual height of separators (true) and mods (false)
        private readonly Dictionary<bool, double> usualHeights = new Dictionary<bool, double>();
        private ScrollViewer viewer;
        private double builtTop;
        private double builtBottom;

        protected override Size MeasureOverride(Size constraint)
        {
            FollowViewer();

            double viewport = viewer != null && viewer.ViewportHeight > 0 ? viewer.ViewportHeight : UnknownViewport;
            double offset = viewer?.VerticalOffset ?? 0;
            Size available = new Size(constraint.Width, double.PositiveInfinity);
            List<UIElement> rows = RowsFromTop();
            double width = 0;
            double total = 0;
            bool changed = true;

            // new rows can be taller or shorter than expected, which moves the ones below into or out of sight
            for (int pass = 0; pass < 4; pass++)
            {
                bool usualChanged = UpdateUsualHeight(rows, true) | UpdateUsualHeight(rows, false);
                if (!changed && !usualChanged)
                    break;

                changed = false;
                width = total = 0;
                foreach (UIElement row in rows)
                    total += RowHeight(row);

                // the list can have become shorter than where it was scrolled to
                double top = Math.Max(0, Math.Min(offset, total - viewport));
                builtTop = top - viewport / 2;
                builtBottom = top + viewport * 1.5;

                double y = 0;
                foreach (UIElement row in rows)
                {
                    double height = RowHeight(row);
                    bool near = y + height >= builtTop && y <= builtBottom;
                    bool far = y + height < top - viewport * 2 || y > top + viewport * 3;
                    if (near)
                        SetBuilt(row, true);
                    else if (far || !row.IsMeasureValid)
                        SetBuilt(row, false);

                    row.Measure(available);
                    if (IsBuilt(row) && row.Visibility != Visibility.Collapsed)
                    {
                        row.SetValue(LastHeightProperty, row.DesiredSize.Height);
                        changed |= !IsSame(row.DesiredSize.Height, height);
                    }
                    width = Math.Max(width, row.DesiredSize.Width);
                    y += RowHeight(row);
                }
                total = y;
            }

            return new Size(width, total);
        }

        protected override Size ArrangeOverride(Size arrangeSize)
        {
            List<UIElement> rows = RowsFromTop();
            double y = 0;
            if (FromBottom)
            {
                y = arrangeSize.Height;
                foreach (UIElement row in rows)
                    y -= RowHeight(row);
            }

            foreach (UIElement row in rows)
            {
                double height = RowHeight(row);
                row.Arrange(new Rect(0, y, arrangeSize.Width, height));
                y += height;
            }
            return arrangeSize;
        }

        private bool FromBottom => InternalChildren.Count > 0 && GetDock(InternalChildren[0]) == Dock.Bottom;

        private List<UIElement> RowsFromTop()
        {
            List<UIElement> rows = new List<UIElement>(InternalChildren.Count);
            foreach (UIElement row in InternalChildren)
                rows.Add(row);
            if (FromBottom)
                rows.Reverse();
            return rows;
        }

        private double RowHeight(UIElement row)
        {
            if (row.Visibility == Visibility.Collapsed)
                return 0;
            double last = (double)row.GetValue(LastHeightProperty);
            if (!double.IsNaN(last))
                return last;
            return usualHeights.TryGetValue(IsSeparator(row), out double height) || usualHeights.TryGetValue(!IsSeparator(row), out height) ? height : FirstRowHeight;
        }

        // stays as it is while any row still has that height, so one tall row can't move the whole list
        private bool UpdateUsualHeight(List<UIElement> rows, bool separators)
        {
            List<double> heights = rows.Where(row => IsBuilt(row) && row.Visibility != Visibility.Collapsed && IsSeparator(row) == separators)
                .Select(row => (double)row.GetValue(LastHeightProperty)).Where(height => !double.IsNaN(height)).ToList();
            if (heights.Count == 0 || (usualHeights.TryGetValue(separators, out double usual) && heights.Any(height => IsSame(height, usual))))
                return false;

            usualHeights[separators] = heights.GroupBy(height => Math.Round(height, 2)).OrderByDescending(group => group.Count()).First().First();
            return true;
        }

        private static bool IsSame(double a, double b) => Math.Abs(a - b) < 0.01;

        private static bool IsSeparator(UIElement row) => (row as ContentControl)?.Content is FrostyAppliedMod mod && mod.IsSeparator;

        // a row without a template has no contents, but keeps its place, selection and tooltip
        private static bool IsBuilt(UIElement row) => row.ReadLocalValue(Control.TemplateProperty) == DependencyProperty.UnsetValue;

        private static void SetBuilt(UIElement row, bool built)
        {
            if (built == IsBuilt(row))
                return;
            if (built)
                row.ClearValue(Control.TemplateProperty);
            else if (!row.IsKeyboardFocusWithin && !row.IsMouseCaptureWithin)
                row.SetValue(Control.TemplateProperty, null);
        }

        private void FollowViewer()
        {
            DependencyObject parent = VisualTreeHelper.GetParent(this);
            while (parent != null && !(parent is ScrollViewer))
                parent = VisualTreeHelper.GetParent(parent);
            if (parent == viewer)
                return;

            if (viewer != null)
                viewer.ScrollChanged -= Viewer_ScrollChanged;
            viewer = (ScrollViewer)parent;
            if (viewer != null)
                viewer.ScrollChanged += Viewer_ScrollChanged;
        }

        private void Viewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (e.OriginalSource == viewer && (viewer.VerticalOffset < builtTop || viewer.VerticalOffset + viewer.ViewportHeight > builtBottom))
                InvalidateMeasure();
        }
    }
}
