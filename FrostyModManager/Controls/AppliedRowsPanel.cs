using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace FrostyModManager.Controls
{
    // [Fork] stacks the applied mods like a DockPanel, from the bottom up with Dock.Bottom. Rows near the screen get their contents first, the others while Frosty is idle and the mouse is over the list
    public class AppliedRowsPanel : DockPanel
    {
        private const double FirstRowHeight = 24;
        private const double UnknownViewport = 1000;
        private const int ManyRows = 20;
        private const int IdleMilliseconds = 10;

        // by mod, because a refresh of the list makes new rows and the list would jump
        private readonly ConditionalWeakTable<object, StrongBox<double>> lastHeights = new ConditionalWeakTable<object, StrongBox<double>>();

        // for rows that never had contents: the usual height of separators (true) and mods (false)
        private readonly Dictionary<bool, double> usualHeights = new Dictionary<bool, double>();
        private ScrollViewer viewer;
        private double builtTop;
        private double builtBottom;
        private double lastWidth = double.NaN;
        private double idleOffset = double.NaN;
        private bool buildingWhenIdle;
        private readonly DispatcherTimer idleTimer;

        public AppliedRowsPanel()
        {
            idleTimer = new DispatcherTimer(DispatcherPriority.ContextIdle);
            idleTimer.Tick += (s, e) => BuildWhenIdle();
        }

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

            // a new theme, layout or list: starting over is faster than updating rows nobody sees
            bool startOver = rows.Count(row => row.Visibility != Visibility.Collapsed && IsBuilt(row) && !row.IsMeasureValid) > ManyRows;
            lastWidth = constraint.Width;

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
                    if (near)
                        SetBuilt(row, true);
                    else if (startOver)
                        SetBuilt(row, false);

                    // the others take over a new width when they come near
                    if (near || !row.IsMeasureValid)
                        row.Measure(available);
                    if (IsBuilt(row) && row.Visibility != Visibility.Collapsed)
                    {
                        SetLastHeight(row, row.DesiredSize.Height);
                        changed |= !IsSame(row.DesiredSize.Height, height);
                    }
                    width = Math.Max(width, row.DesiredSize.Width);
                    y += RowHeight(row);
                }
                total = y;
                startOver = false;
            }

            if (!buildingWhenIdle)
                WaitForIdle();
            buildingWhenIdle = false;
            return new Size(Math.Min(width, constraint.Width), total); // the far rows still have their old width
        }

        private void WaitForIdle()
        {
            idleTimer.Stop();
            if (viewer == null || !viewer.IsMouseOver || !InternalChildren.Cast<UIElement>().Any(NeedsContents))
                return;
            idleTimer.Interval = TimeSpan.FromMilliseconds(200);
            idleTimer.Start();
        }

        // the scroll bar can only be dragged smoothly over rows that have their contents
        private void BuildWhenIdle()
        {
            if (viewer == null || !viewer.IsMouseOver || !IsMeasureValid)
            {
                idleTimer.Stop();
                return;
            }

            Stopwatch time = Stopwatch.StartNew();
            Size available = new Size(lastWidth, double.PositiveInfinity);
            List<UIElement> rows = RowsFromTop();
            double y = 0;
            int first = rows.FindIndex(row => (y += RowHeight(row)) > viewer.VerticalOffset);
            double movedDown = 0;
            int built = 0;
            foreach (int i in Enumerable.Range(0, rows.Count).Where(i => NeedsContents(rows[i])).OrderBy(i => Math.Abs(i - first)).ToList())
            {
                double height = RowHeight(rows[i]);
                SetBuilt(rows[i], true);
                rows[i].Measure(available);
                SetLastHeight(rows[i], rows[i].DesiredSize.Height);
                if (i < first)
                    movedDown += rows[i].DesiredSize.Height - height;
                if (++built >= ManyRows / 2 || time.ElapsedMilliseconds >= IdleMilliseconds)
                    break;
            }

            if (built == 0)
            {
                idleTimer.Stop();
                return;
            }

            idleTimer.Interval = TimeSpan.FromMilliseconds(1);
            buildingWhenIdle = true;
            InvalidateMeasure();
            if (!IsSame(movedDown, 0))
            {
                idleOffset = viewer.VerticalOffset + movedDown;
                viewer.ScrollToVerticalOffset(idleOffset);
            }
        }

        private static bool NeedsContents(UIElement row) => row.Visibility != Visibility.Collapsed && !IsBuilt(row);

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
                bool near = y + height >= builtTop && y <= builtBottom;
                double rowWidth = near || !row.IsArrangeValid || row.RenderSize.Width == 0 ? arrangeSize.Width : row.RenderSize.Width;
                row.Arrange(new Rect(0, y, rowWidth, height));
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

        private static object KeyOf(UIElement row) => (row as ContentControl)?.Content ?? row;

        private double LastHeight(UIElement row) => lastHeights.TryGetValue(KeyOf(row), out StrongBox<double> height) ? height.Value : double.NaN;

        private void SetLastHeight(UIElement row, double height) => lastHeights.GetOrCreateValue(KeyOf(row)).Value = height;

        private double RowHeight(UIElement row)
        {
            if (row.Visibility == Visibility.Collapsed)
                return 0;
            double last = LastHeight(row);
            if (!double.IsNaN(last))
                return last;
            return usualHeights.TryGetValue(IsSeparator(row), out double height) || usualHeights.TryGetValue(!IsSeparator(row), out height) ? height : FirstRowHeight;
        }

        // stays as it is while any row still has that height, so one tall row can't move the whole list
        private bool UpdateUsualHeight(List<UIElement> rows, bool separators)
        {
            List<double> heights = rows.Where(row => IsBuilt(row) && row.Visibility != Visibility.Collapsed && IsSeparator(row) == separators)
                .Select(LastHeight).Where(height => !double.IsNaN(height)).ToList();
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
            {
                viewer.ScrollChanged -= Viewer_ScrollChanged;
                viewer.MouseEnter -= Viewer_MouseEnter;
            }
            viewer = (ScrollViewer)parent;
            if (viewer != null)
            {
                viewer.ScrollChanged += Viewer_ScrollChanged;
                viewer.MouseEnter += Viewer_MouseEnter;
            }
        }

        private void Viewer_MouseEnter(object sender, MouseEventArgs e) => WaitForIdle();

        private void Viewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (e.OriginalSource != viewer)
                return;
            if (idleTimer.IsEnabled && e.VerticalChange != 0 && !IsSame(e.VerticalOffset, idleOffset))
                WaitForIdle();
            if (viewer.VerticalOffset < builtTop || viewer.VerticalOffset + viewer.ViewportHeight > builtBottom)
                InvalidateMeasure();
        }
    }
}
