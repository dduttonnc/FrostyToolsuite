using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Frosty.Core.Controls
{
    // [Fork] lies over a viewer that shows two versions of an asset, the game's left of the line and yours right of it
    public class CompareLine : Grid
    {
        private const double Edge = 0.03;
        private const double KnobSize = 31;

        public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register("IsOpen", typeof(bool), typeof(CompareLine),
            new FrameworkPropertyMetadata(false, (o, e) => ((CompareLine)o).Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed));
        public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }

        // the part of the width that is left of the line, 0 to 1
        public static readonly DependencyProperty PositionProperty = DependencyProperty.Register("Position", typeof(double), typeof(CompareLine),
            new FrameworkPropertyMetadata(0.5, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsArrange, null, (o, value) => Math.Max(Edge, Math.Min(1 - Edge, (double)value))));
        public double Position { get => (double)GetValue(PositionProperty); set => SetValue(PositionProperty, value); }

        // a few words about each version, such as its size
        public static readonly DependencyProperty GameNoteProperty = DependencyProperty.Register("GameNote", typeof(string), typeof(CompareLine), new FrameworkPropertyMetadata("", (o, e) => Show(((CompareLine)o).gameNote, (string)e.NewValue)));
        public string GameNote { get => (string)GetValue(GameNoteProperty); set => SetValue(GameNoteProperty, value); }

        public static readonly DependencyProperty OwnNoteProperty = DependencyProperty.Register("OwnNote", typeof(string), typeof(CompareLine), new FrameworkPropertyMetadata("", (o, e) => Show(((CompareLine)o).ownNote, (string)e.NewValue)));
        public string OwnNote { get => (string)GetValue(OwnNoteProperty); set => SetValue(OwnNoteProperty, value); }

        // the view under the line, so the mouse wheel does the same on the line as beside it
        public static readonly DependencyProperty ViewProperty = DependencyProperty.Register("View", typeof(UIElement), typeof(CompareLine));
        public UIElement View { get => (UIElement)GetValue(ViewProperty); set => SetValue(ViewProperty, value); }

        private readonly Grid handle;
        private readonly TranslateTransform place = new TranslateTransform();
        private readonly Border gameLabel, ownLabel;
        private readonly TextBlock gameNote = Note(), ownNote = Note();
        private double grabbedAt;

        public CompareLine()
        {
            Visibility = Visibility.Collapsed;
            ClipToBounds = true;

            // the dark edges and the dark arrows keep the line in sight on a white picture
            handle = new Grid { Width = KnobSize, HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = place, Cursor = Cursors.SizeWE, ToolTip = "Drag it to see more of one version. A double-click puts it back in the middle" };
            handle.Children.Add(new Border { Width = 13, Background = Brushes.Transparent });
            handle.Children.Add(new Border { Width = 5, Background = Frozen(0x80, 0, 0, 0), Child = new Border { Width = 3, Background = Brushes.White } });
            handle.Children.Add(new Ellipse { Height = KnobSize, Fill = Brushes.White, Stroke = Frozen(0x80, 0, 0, 0), StrokeThickness = 1 });
            handle.Children.Add(new Path
            {
                Data = Geometry.Parse("M 12,10.5 L 7,15.5 L 12,20.5 M 19,10.5 L 24,15.5 L 19,20.5"), Stroke = Frozen(0xFF, 0x30, 0x30, 0x30), StrokeThickness = 2,
                Width = KnobSize, Height = KnobSize, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
            });

            gameLabel = Label("The game's version", gameNote, HorizontalAlignment.Left);
            ownLabel = Label("Your version", ownNote, HorizontalAlignment.Right);
            Children.Add(gameLabel);
            Children.Add(ownLabel);
            Children.Add(handle);

            handle.MouseLeftButtonDown += Handle_MouseLeftButtonDown;
            handle.MouseMove += Handle_MouseMove;
            handle.MouseLeftButtonUp += (s, e) => handle.ReleaseMouseCapture();
            handle.MouseWheel += Handle_MouseWheel;
        }

        protected override Size ArrangeOverride(Size arrangeSize)
        {
            double x = Math.Round(Position * arrangeSize.Width);
            place.X = x - Math.Floor(KnobSize / 2);

            // a label goes once the line is over it, it would lie on the other version
            gameLabel.Opacity = x < gameLabel.DesiredSize.Width ? 0 : 1;
            ownLabel.Opacity = arrangeSize.Width - x < ownLabel.DesiredSize.Width ? 0 : 1;
            return base.ArrangeOverride(arrangeSize);
        }

        private void Handle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                SetCurrentValue(PositionProperty, 0.5);
                return;
            }
            grabbedAt = e.GetPosition(this).X - Position * ActualWidth;
            handle.CaptureMouse();
        }

        private void Handle_MouseMove(object sender, MouseEventArgs e)
        {
            if (handle.IsMouseCaptured && ActualWidth > 0)
                SetCurrentValue(PositionProperty, (e.GetPosition(this).X - grabbedAt) / ActualWidth);
        }

        private void Handle_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (View == null)
                return;

            e.Handled = true;
            foreach (RoutedEvent wheel in new[] { PreviewMouseWheelEvent, MouseWheelEvent })
            {
                MouseWheelEventArgs passed = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = wheel };
                View.RaiseEvent(passed);
                if (passed.Handled)
                    return;
            }
        }

        private static Border Label(string title, TextBlock note, HorizontalAlignment side)
        {
            StackPanel text = new StackPanel();
            text.Children.Add(new TextBlock { Text = title, FontSize = 13, Foreground = Brushes.White });
            text.Children.Add(note);
            return new Border
            {
                Child = text, Background = Frozen(0xE0, 0x12, 0x12, 0x12), CornerRadius = new CornerRadius(4), Padding = new Thickness(12, 4, 12, 5), Margin = new Thickness(14),
                HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false
            };
        }

        private static TextBlock Note() => new TextBlock { FontSize = 12, Foreground = Frozen(0xFF, 0xB8, 0xB8, 0xB8), Visibility = Visibility.Collapsed };

        private static void Show(TextBlock note, string text)
        {
            note.Text = text;
            note.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private static Brush Frozen(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
