using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FrostyEditor.Tours
{
    // [Fork] darkens a window during a guided tour, all but the place the tour talks about
    internal class TourShade : FrameworkElement
    {
        private static readonly Brush dark = Frozen(new SolidColorBrush(Color.FromArgb(138, 0, 0, 0)));

        private static readonly DependencyProperty HoleProperty = DependencyProperty.Register("Hole", typeof(Rect), typeof(TourShade), new FrameworkPropertyMetadata(Rect.Empty, FrameworkPropertyMetadataOptions.AffectsRender));
        private Rect wanted = Rect.Empty;

        private TourShade()
        {
            IsHitTestVisible = false;
            Focusable = false;
            Grid.SetRowSpan(this, 99);
            Grid.SetColumnSpan(this, 99);
            Panel.SetZIndex(this, 9999);
        }

        // over the whole window with its title bar
        public static TourShade Over(Window window)
        {
            Grid root = RootOf(window);
            if (root == null)
                return null;
            TourShade shade = new TourShade();
            root.Children.Add(shade);
            return shade;
        }

        public static Grid RootOf(Window window)
        {
            DependencyObject part = window;
            while (part != null && !(part is Grid))
                part = VisualTreeHelper.GetChildrenCount(part) > 0 ? VisualTreeHelper.GetChild(part, 0) : null;
            return part as Grid;
        }

        public void Remove() => (Parent as Panel)?.Children.Remove(this);

        public void Show(Rect hole, bool glides)
        {
            if (hole == wanted)
                return;
            bool canGlide = glides && !wanted.IsEmpty && !hole.IsEmpty && SystemParameters.ClientAreaAnimation;
            wanted = hole;
            if (!canGlide)
            {
                BeginAnimation(HoleProperty, null);
                SetValue(HoleProperty, hole);
                return;
            }
            BeginAnimation(HoleProperty, new RectAnimation(hole, TimeSpan.FromMilliseconds(220)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        }

        protected override void OnRender(DrawingContext drawing)
        {
            Rect all = new Rect(RenderSize), hole = (Rect)GetValue(HoleProperty);
            hole.Intersect(all);
            if (hole.IsEmpty || hole.Width < 1 || hole.Height < 1)
            {
                drawing.DrawRectangle(dark, null, all);
                return;
            }

            // whole pixels, or the frame gets blurry
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            double Whole(double value) => Math.Round(value * scale) / scale;
            hole = new Rect(new Point(Whole(hole.Left), Whole(hole.Top)), new Point(Whole(hole.Right), Whole(hole.Bottom)));
            drawing.DrawGeometry(dark, null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), new RectangleGeometry(hole, 4, 4)));

            Brush accent = TryFindResource("AccentTextBrush") as Brush ?? Brushes.DodgerBlue;
            double line = Whole(2);
            if (hole.Width > line && hole.Height > line)
                drawing.DrawRoundedRectangle(null, new Pen(accent, line), Rect.Inflate(hole, -line / 2, -line / 2), 4, 4);
        }

        private static Brush Frozen(Brush brush)
        {
            brush.Freeze();
            return brush;
        }
    }
}
