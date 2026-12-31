using Frosty.Controls;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Frosty.Core.Controls
{
    // [Fork] a box over a view with what the keys and the mouse do there, like the one of the Scenery Editor. It only shows where all of it fits
    public class ViewKeyHelp : Decorator
    {
        private static readonly Brush KeyBrush = Frozen(0xFF, 0xF0, 0xBE, 0x4A), WordBrush = Frozen(0xFF, 0xF0, 0xF0, 0xF0), BackBrush = Frozen(0xDB, 0x16, 0x16, 0x16), HotBrush = Frozen(0xFF, 0x50, 0x50, 0x50);

        public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register("IsOpen", typeof(bool), typeof(ViewKeyHelp),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (o, e) => ((ViewKeyHelp)o).Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed));
        public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }

        private readonly TextBlock title = Block(14, WordBrush), keys = Block(13, KeyBrush), words = Block(13, WordBrush), end = Block(11, WordBrush);
        private bool hasRoom;

        // keys and words have a line each for every control
        public string Title { get => title.Text; set => title.Text = value; }
        public string Keys { get => keys.Text; set => keys.Text = value; }
        public string Words { get => words.Text; set => words.Text = value; }
        public string End { get => end.Text; set => end.Text = value; }

        public ViewKeyHelp()
        {
            ClipToBounds = true;
            title.FontWeight = FontWeights.Bold;
            title.Margin = new Thickness(0, 0, 34, 7);
            words.Margin = new Thickness(18, 0, 0, 0);
            end.Margin = new Thickness(0, 7, 0, 0);
            end.Opacity = 0.75;

            DockPanel text = new DockPanel { Margin = new Thickness(14, 9, 14, 9), IsHitTestVisible = false };
            foreach (var (block, side) in new[] { (title, Dock.Top), (end, Dock.Bottom), (keys, Dock.Left), (words, Dock.Left) })
            {
                DockPanel.SetDock(block, side);
                text.Children.Add(block);
            }

            // a click or a drag goes through the box to the view, only the x takes it
            Border close = new Border
            {
                Width = 26, Height = 26, Margin = new Thickness(5), CornerRadius = new CornerRadius(3), Background = Brushes.Transparent, ToolTip = "Close this box",
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Arrow,
                Child = new FrostyLineIcon { Kind = "x", Foreground = WordBrush, Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            close.MouseEnter += (s, e) => close.Background = HotBrush;
            close.MouseLeave += (s, e) => close.Background = Brushes.Transparent;
            close.MouseLeftButtonDown += (s, e) => { e.Handled = true; SetCurrentValue(IsOpenProperty, false); };

            Grid all = new Grid();
            all.Children.Add(new Border { Background = BackBrush, BorderBrush = KeyBrush, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(5), IsHitTestVisible = false });
            all.Children.Add(text);
            all.Children.Add(close);
            Child = all;
        }

        protected override Size MeasureOverride(Size constraint)
        {
            Child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size size = Child.DesiredSize;
            hasRoom = size.Width <= constraint.Width && size.Height <= constraint.Height;
            return hasRoom ? size : new Size();
        }

        protected override Size ArrangeOverride(Size arrangeSize)
        {
            Child.Arrange(new Rect(Child.DesiredSize));
            return hasRoom ? Child.DesiredSize : new Size();
        }

        private static TextBlock Block(double size, Brush brush) => new TextBlock { FontSize = size, Foreground = brush, LineHeight = Math.Round(size * 1.5) };

        private static Brush Frozen(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
