using Frosty.Controls;
using FrostyEditor.Docking;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FrostyEditor.Tours
{
    // [Fork] the small window next to the place a tour talks about
    public partial class TourWindow : Window
    {
        private const double Edge = 16, PointerSize = 8;

        public event Action<int> Asked;
        public event Action<Tour> TourPicked;

        // dragged out of the way, so it stays there until the next stop
        public bool IsPutAside { get; private set; }

        private double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX;

        public TourWindow()
        {
            InitializeComponent();
        }

        public void Show(Tour tour, int at, int count, TourStop stop, bool showsBefore, bool isLast)
        {
            tourText.Text = tour.Title;
            countText.Text = at + 1 + " of " + count;
            titleText.Text = stop.Title;
            Write(bodyText, stop.Text);
            Write(beforeText, showsBefore && stop.Before != null ? "Before: " + stop.Before : null);
            tryRow.Visibility = stop.Try == null ? Visibility.Collapsed : Visibility.Visible;
            ShowTried(stop, false);
            moreRows.Children.Clear();

            endButton.Visibility = Visibility.Visible;
            backButton.Visibility = at > 0 ? Visibility.Visible : Visibility.Collapsed;
            backButton.IsEnabled = nextButton.IsEnabled = true;
            nextButton.Content = isLast ? "Finish" : "Next";
        }

        public void ShowWaiting(string text)
        {
            Write(bodyText, text);
            tryRow.Visibility = beforeText.Visibility = Visibility.Collapsed;
            backButton.IsEnabled = nextButton.IsEnabled = false;
        }

        public void ShowTried(TourStop stop, bool isTried)
        {
            string color = isTried ? "SuccessBrush" : "AccentTextBrush";
            tryText.Text = (isTried ? "Done: " : "Try it: ") + stop.Try;
            tryText.SetResourceReference(TextBlock.ForegroundProperty, color);
            tryIcon.Kind = isTried ? "check" : "mouse-pointer-click";
            tryIcon.SetResourceReference(FrostyLineIcon.ForegroundProperty, color);
        }

        public void ShowEnd(Tour tour, List<Tour> more)
        {
            tourText.Text = tour.Title;
            countText.Text = "";
            titleText.Text = "That's all of it";
            Write(bodyText, more.Count > 0 ? "There's a short tour for these too:" : "Help > Guided Tours has every tour again.");
            Write(beforeText, null);
            tryRow.Visibility = Visibility.Collapsed;
            moreRows.Children.Clear();
            foreach (Tour other in more)
            {
                StackPanel text = new StackPanel();
                TextBlock title = new TextBlock { Text = other.Title, FontWeight = FontWeights.SemiBold };
                title.SetResourceReference(TextBlock.ForegroundProperty, "HeaderFontBrush");
                TextBlock about = new TextBlock { Text = other.About, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) };
                about.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryFontBrush");
                text.Children.Add(title);
                text.Children.Add(about);
                Button row = new Button { Style = (Style)FindResource("TourRow"), Content = text };
                row.Click += (s, e) => TourPicked?.Invoke(other);
                moreRows.Children.Add(row);
            }
            endButton.Visibility = Visibility.Collapsed;
            backButton.Visibility = Visibility.Visible;
            backButton.IsEnabled = nextButton.IsEnabled = true;
            nextButton.Content = "Done";
        }

        private static void Write(TextBlock block, string text)
        {
            block.Text = text ?? "";
            block.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        // with the keyboard on the main button again, so that Enter and the arrows work
        public void TakeFocus()
        {
            Activate();
            nextButton.Focus();
        }

        #region -- Place --

        // next to the place, on the first side with enough room, all in pixels of the screen
        public void PutNextTo(Int32Rect place, Int32Rect window)
        {
            Int32Rect area = DockScreen.AreaOf(place);
            GoTo(area);
            UpdateLayout();

            double scale = Scale;
            Int32Rect bounds = DockScreen.GetBounds(this);
            int edge = (int)Math.Round(Edge * scale), gap = (int)Math.Round((PointerSize + 3) * scale);
            int width = bounds.Width - 2 * edge, height = bounds.Height - 2 * edge;
            bool isFlat = place.Height < height * 0.6;
            Dock[] sides = isFlat ? new[] { Dock.Bottom, Dock.Top, Dock.Right, Dock.Left } : new[] { Dock.Right, Dock.Left, Dock.Bottom, Dock.Top };

            // inside the Editor's window if there is room, or it would lie on whatever is behind it
            foreach (Int32Rect room in new[] { Common(area, window), area })
            {
                foreach (Dock side in sides)
                {
                    if (!Fits(side, place, room, width + gap, height + gap) || room.Width < width || room.Height < height)
                        continue;
                    int x = side == Dock.Right ? place.X + place.Width + gap : side == Dock.Left ? place.X - gap - width : Within(place.X + (place.Width - width) / 2, room.X, room.X + room.Width - width);
                    int y = side == Dock.Bottom ? place.Y + place.Height + gap : side == Dock.Top ? place.Y - gap - height : Within(place.Y + (place.Height - height) / 2, room.Y, room.Y + room.Height - height);
                    int middle = side == Dock.Right || side == Dock.Left ? place.Y + place.Height / 2 - y : place.X + place.Width / 2 - x;
                    DrawPointer(side, middle / scale, width / scale, height / scale);
                    DockScreen.MoveTo(this, x - edge, y - edge);
                    return;
                }
            }

            // the place fills the monitor
            DrawPointer(null, 0, 0, 0);
            int inset = (int)Math.Round(26 * scale);
            Int32Rect seen = Common(area, place);
            DockScreen.MoveTo(this, seen.X + seen.Width - width - inset - edge, seen.Y + seen.Height - height - inset - edge);
        }

        public void PutInMiddle(Int32Rect window)
        {
            Int32Rect area = Common(DockScreen.AreaOf(window), window);
            GoTo(area);
            UpdateLayout();
            DrawPointer(null, 0, 0, 0);
            Int32Rect bounds = DockScreen.GetBounds(this);
            // the Editor can be only a bar at the top
            if (area.Height < bounds.Height)
                area = DockScreen.AreaOf(window);
            DockScreen.MoveTo(this, area.X + (area.Width - bounds.Width) / 2, area.Y + (area.Height - bounds.Height) / 2);
        }

        // on the right monitor first, since its scaling decides about the size
        private void GoTo(Int32Rect area)
        {
            Int32Rect bounds = DockScreen.GetBounds(this);
            int x = bounds.X + bounds.Width / 2, y = bounds.Y + bounds.Height / 2;
            if (x < area.X || x >= area.X + area.Width || y < area.Y || y >= area.Y + area.Height)
                DockScreen.MoveTo(this, area.X + (area.Width - bounds.Width) / 2, area.Y + (area.Height - bounds.Height) / 2);
        }

        private static bool Fits(Dock side, Int32Rect place, Int32Rect room, int width, int height)
        {
            switch (side)
            {
                case Dock.Right: return place.X + place.Width + width <= room.X + room.Width && place.X + place.Width >= room.X;
                case Dock.Left: return place.X - width >= room.X && place.X <= room.X + room.Width;
                case Dock.Bottom: return place.Y + place.Height + height <= room.Y + room.Height && place.Y + place.Height >= room.Y;
                default: return place.Y - height >= room.Y && place.Y <= room.Y + room.Height;
            }
        }

        private static int Within(int value, int least, int most) => Math.Max(least, Math.Min(value, most));

        private static Int32Rect Common(Int32Rect a, Int32Rect b)
        {
            int left = Math.Max(a.X, b.X), top = Math.Max(a.Y, b.Y);
            int right = Math.Min(a.X + a.Width, b.X + b.Width), bottom = Math.Min(a.Y + a.Height, b.Y + b.Height);
            return right > left && bottom > top ? new Int32Rect(left, top, right - left, bottom - top) : a;
        }

        // the small arrow at the edge, "side" is where the window is, seen from the place
        private void DrawPointer(Dock? side, double middle, double width, double height)
        {
            pointer.Visibility = side == null ? Visibility.Collapsed : Visibility.Visible;
            if (side == null)
                return;
            double length = side == Dock.Left || side == Dock.Right ? height : width;
            middle = Math.Max(PointerSize + 9, Math.Min(middle, length - PointerSize - 9));
            // one pixel into the window, over its line
            Point first, tip, last;
            switch (side)
            {
                case Dock.Right: first = new Point(1, middle - PointerSize); tip = new Point(-PointerSize, middle); last = new Point(1, middle + PointerSize); break;
                case Dock.Left: first = new Point(width - 1, middle - PointerSize); tip = new Point(width + PointerSize, middle); last = new Point(width - 1, middle + PointerSize); break;
                case Dock.Bottom: first = new Point(middle - PointerSize, 1); tip = new Point(middle, -PointerSize); last = new Point(middle + PointerSize, 1); break;
                default: first = new Point(middle - PointerSize, height - 1); tip = new Point(middle, height + PointerSize); last = new Point(middle + PointerSize, height - 1); break;
            }
            PathFigure figure = new PathFigure { StartPoint = first };
            figure.Segments.Add(new LineSegment(tip, true));
            figure.Segments.Add(new LineSegment(last, true));
            PathGeometry shape = new PathGeometry(new[] { figure });
            shape.Freeze();
            pointer.Data = shape;
        }

        #endregion

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Handled || Keyboard.Modifiers != ModifierKeys.None)
                return;
            if (e.Key == Key.Escape)
                Asked?.Invoke(0);
            else if (e.Key == Key.Right && nextButton.IsEnabled)
                Asked?.Invoke(1);
            else if (e.Key == Key.Left && backButton.IsVisible && backButton.IsEnabled)
                Asked?.Invoke(-1);
            else
                return;
            e.Handled = true;
        }

        // can be moved out of the way
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (e.ButtonState != MouseButtonState.Pressed)
                return;
            bool wasPutAside = IsPutAside;
            Point from = new Point(Left, Top);
            IsPutAside = true;
            DragMove();
            IsPutAside = wasPutAside || new Point(Left, Top) != from;
            if (IsPutAside)
                pointer.Visibility = Visibility.Collapsed;
        }

        private void End_Click(object sender, RoutedEventArgs e) => Asked?.Invoke(0);

        private void Back_Click(object sender, RoutedEventArgs e) => Asked?.Invoke(-1);

        private void Next_Click(object sender, RoutedEventArgs e) => Asked?.Invoke(1);
    }
}
