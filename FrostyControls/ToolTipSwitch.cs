using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Frosty.Controls
{
    // [Fork] .NET Framework 4.8.1 keeps a tooltip open while the mouse moves near it, also over the next button. This changes to that button's own
    public static class ToolTipSwitch
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenPoint
        {
            public int X, Y;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out ScreenPoint point);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(ScreenPoint point);

        private static readonly TimeSpan CrossingTime = TimeSpan.FromSeconds(1);

        private static ToolTip open;
        private static UIElement owner;
        private static DateTime closed;
        private static ScreenPoint last;

        public static void Start()
        {
            EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler((s, e) =>
            {
                open = (ToolTip)s;
                // one that was opened by hand is left alone
                owner = open.PlacementTarget is UIElement element && HasToolTip(element) ? element : null;
                closed = DateTime.MaxValue;
            }));
            // before WPF looks at the mouse itself
            InputManager.Current.PreProcessInput += (s, e) =>
            {
                if (open != null && e.StagingItem.Input.RoutedEvent.Name == "PreviewInputReport")
                    Check();
            };
        }

        private static void Check()
        {
            if (owner == null || !open.IsOpen && (closed == DateTime.MaxValue || DateTime.Now - closed > CrossingTime))
            {
                open = null;
                return;
            }
            if (Mouse.LeftButton == MouseButtonState.Pressed || !GetCursorPos(out ScreenPoint at) || at.X == last.X && at.Y == last.Y)
                return;
            last = at;
            if (!(HwndSource.FromHwnd(WindowFromPoint(at))?.RootVisual is Visual root))
                return;

            DependencyObject next = FindNext(root, root.PointFromScreen(new Point(at.X, at.Y)));
            if (next == null)
                return;
            if (!HasToolTip(next))
            {
                if (open.IsOpen)
                {
                    closed = DateTime.Now;
                    open.IsOpen = false;
                }
            }
            else
            {
                // with these WPF changes to the next one at once, not when the mouse has stopped
                ForNow(owner, ToolTipService.BetweenShowDelayProperty, 0);
                ForNow(next, ToolTipService.InitialShowDelayProperty, 0);
                open = null;
            }
        }

        private static void ForNow(DependencyObject element, DependencyProperty property, int value)
        {
            object was = element.ReadLocalValue(property);
            element.SetValue(property, value);
            element.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (was == DependencyProperty.UnsetValue)
                    element.ClearValue(property);
                else
                    element.SetValue(property, was);
            }));
        }

        private static bool HasToolTip(DependencyObject element)
        {
            return ToolTipService.GetToolTip(element) != null && ToolTipService.GetIsEnabled(element) && (!(element is UIElement ui) || ui.IsEnabled || ToolTipService.GetShowOnDisabled(element));
        }

        // null while the mouse is still on the owner, or on nothing that matters
        private static DependencyObject FindNext(Visual root, Point point)
        {
            DependencyObject hit = null;
            VisualTreeHelper.HitTest(root,
                target => target is UIElement element && (!element.IsVisible || !element.IsHitTestVisible) ? HitTestFilterBehavior.ContinueSkipSelfAndChildren : HitTestFilterBehavior.Continue,
                result =>
                {
                    hit = result.VisualHit;
                    return HitTestResultBehavior.Stop;
                }, new PointHitTestParameters(point));

            DependencyObject found = null;
            for (DependencyObject element = hit; element != null; element = VisualTreeHelper.GetParent(element))
            {
                if (element == owner)
                    return found != null && HasToolTip(found) ? found : null;
                if (found == null && (HasToolTip(element) || element is ButtonBase || element is Selector || element is ListBoxItem || element is TreeViewItem || element is TabItem || element is MenuItem || element is TextBoxBase))
                    found = element;
            }
            return found;
        }
    }
}
