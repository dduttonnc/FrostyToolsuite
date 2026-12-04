using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;

namespace Frosty.Controls
{
    // [DAI fix] Font Size option: every window is drawn larger or smaller, so nothing gets cut off
    public static class FrostyFontScale
    {
        public const double MinScale = 0.7;
        public const double MaxScale = 3.0;

        public static double Scale { get; private set; } = 1.0;

        // old scale, new scale
        public static event Action<double, double> ScaleChanged;

        // for a window that sets its own size, such as one that remembers it
        public static readonly DependencyProperty KeepSizeProperty = DependencyProperty.RegisterAttached("KeepSize", typeof(bool), typeof(FrostyFontScale), new PropertyMetadata(false));
        public static bool GetKeepSize(DependencyObject window) => (bool)window.GetValue(KeepSizeProperty);
        public static void SetKeepSize(DependencyObject window, bool value) => window.SetValue(KeepSizeProperty, value);

        private static readonly DependencyProperty AppliedScaleProperty = DependencyProperty.RegisterAttached("AppliedScale", typeof(double), typeof(FrostyFontScale), new PropertyMetadata(1.0));

        private static bool handlerAdded;

        public static void Apply(double scale)
        {
            if (double.IsNaN(scale) || scale < MinScale || scale > MaxScale)
                scale = 1.0;

            double old = Scale;
            if (scale == old)
                return;
            Scale = scale;

            if (!handlerAdded)
            {
                handlerAdded = true;
                EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(Window_Loaded));
            }

            Application app = Application.Current;
            if (app != null && app.CheckAccess())
            {
                foreach (Window window in app.Windows)
                {
                    if (window.IsLoaded)
                        Apply(window);
                }
            }

            ScaleChanged?.Invoke(old, scale);
        }

        private static void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is Window window && ReferenceEquals(e.OriginalSource, window))
                Apply(window);
        }

        private static void Apply(Window window)
        {
            try
            {
                double applied = (double)window.GetValue(AppliedScaleProperty);
                if (applied == Scale)
                    return;

                // the frame of a maximized Frosty window is set on WindowBorder, which must stay unscaled
                FrameworkElement root = window.Template?.FindName("WindowBorder", window) as FrameworkElement;
                if (root == null && VisualTreeHelper.GetChildrenCount(window) > 0)
                    root = VisualTreeHelper.GetChild(window, 0) as FrameworkElement;
                if (root == null)
                    return;

                double ratio = Scale / applied;
                Size before = new Size(window.ActualWidth, window.ActualHeight);

                root.LayoutTransform = (Scale == 1.0) ? null : new ScaleTransform(Scale, Scale);
                window.SetValue(AppliedScaleProperty, Scale);

                WindowChrome chrome = WindowChrome.GetWindowChrome(window);
                if (chrome != null && !chrome.IsFrozen)
                    chrome.CaptionHeight *= ratio;

                if (!GetKeepSize(window))
                    Resize(window, ratio);

                if (window.WindowState != WindowState.Normal || window.WindowStartupLocation == WindowStartupLocation.Manual)
                    return;

                // stays centered where it opened
                window.UpdateLayout();
                double left = window.Left - (window.ActualWidth - before.Width) / 2;
                double top = window.Top - (window.ActualHeight - before.Height) / 2;
                if (!double.IsNaN(left) && !double.IsNaN(top))
                {
                    window.Left = left;
                    window.Top = Math.Max(top, Math.Min(window.Top, SystemParameters.VirtualScreenTop));
                }
            }
            catch (Exception)
            {
                // the window stays as it is
            }
        }

        private static void Resize(Window window, double ratio)
        {
            bool autoWidth = window.SizeToContent == SizeToContent.Width || window.SizeToContent == SizeToContent.WidthAndHeight;
            bool autoHeight = window.SizeToContent == SizeToContent.Height || window.SizeToContent == SizeToContent.WidthAndHeight;
            Rect screen = SystemParameters.WorkArea;

            if (!double.IsInfinity(window.MaxWidth))
                window.MaxWidth *= ratio;
            if (!double.IsInfinity(window.MaxHeight))
                window.MaxHeight *= ratio;
            if (window.MinWidth > 0)
                window.MinWidth = Math.Min(window.MinWidth * ratio, Math.Max(window.MinWidth, screen.Width));
            if (window.MinHeight > 0)
                window.MinHeight = Math.Min(window.MinHeight * ratio, Math.Max(window.MinHeight, screen.Height));

            if (window.WindowState != WindowState.Normal)
                return;

            // a window without a set size has the one Windows gave it; never grown past the screen
            double width = double.IsNaN(window.Width) ? window.ActualWidth : window.Width;
            double height = double.IsNaN(window.Height) ? window.ActualHeight : window.Height;
            if (!autoWidth && width > 0)
                window.Width = Math.Min(width * ratio, Math.Max(width, screen.Width));
            if (!autoHeight && height > 0)
                window.Height = Math.Min(height * ratio, Math.Max(height, screen.Height));
        }
    }
}
