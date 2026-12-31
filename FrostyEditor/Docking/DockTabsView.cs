using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FrostyEditor.Docking
{
    // [Fork] the small tab of a panel
    public class DockTab : Control
    {
        public static readonly DependencyProperty IsFrontProperty = DependencyProperty.Register("IsFront", typeof(bool), typeof(DockTab), new FrameworkPropertyMetadata(false));
        public bool IsFront
        {
            get => (bool)GetValue(IsFrontProperty);
            set => SetValue(IsFrontProperty, value);
        }

        // 0 shows the icon and the name, 1 the name, 2 the icon only, for a strip without the room
        public static readonly DependencyProperty LevelProperty = DependencyProperty.Register("Level", typeof(int), typeof(DockTab), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsMeasure));
        public int Level
        {
            get => (int)GetValue(LevelProperty);
            set => SetValue(LevelProperty, value);
        }

        private readonly DockManager manager;
        private Point pressedAt, grabbedAt;
        private bool pressed;

        public DockPiece Piece { get; }
        public DockTabs Group { get; }

        public DockTab(DockManager manager, DockTabs group, DockPiece piece)
        {
            this.manager = manager;
            Group = group;
            Piece = piece;
            DataContext = piece;
            ToolTip = piece.Title + ": " + piece.About + ".\r\nDrag it to move the panel";
            SetResourceReference(StyleProperty, "DockTabStyle");
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(this, true);
        }

        // as wide as DockTabStyle makes it at that level
        public double WidthAt(int level)
        {
            const double Edges = 16, Icon = 21, Close = 19;
            if (level == 2)
                return Edges + Icon;
            FormattedText text = new FormattedText(Piece.Title, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), FontSize, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            return Edges + Math.Ceiling(text.WidthIncludingTrailingWhitespace) + 1 + Close + (level == 0 ? Icon : 0);
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            if (GetTemplateChild("PART_Close") is Button close)
                close.Click += (s, e) => manager.Close(Piece.Id);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            manager.Pick(Group, Piece);
            pressedAt = e.GetPosition(null);
            grabbedAt = DockScreen.Cursor;
            pressed = CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!pressed || e.LeftButton != MouseButtonState.Pressed)
                return;
            Vector moved = e.GetPosition(null) - pressedAt;
            if (Math.Abs(moved.X) < 5 && Math.Abs(moved.Y) < 5)
                return;
            pressed = false;
            ReleaseMouseCapture();
            DockDrag.Start(manager, this, grabbedAt);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            pressed = false;
            ReleaseMouseCapture();
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.ChangedButton == MouseButton.Middle)
                manager.Close(Piece.Id);
            else if (e.ChangedButton == MouseButton.Right)
            {
                manager.OpenTabMenu(this);
                e.Handled = true;
            }
        }
    }

    // tabs side by side: with less room they lose the icon first, then the name, then they get narrow
    public class DockStrip : Panel
    {
        protected override Size MeasureOverride(Size available)
        {
            List<DockTab> tabs = Children.OfType<DockTab>().ToList();
            // worked out from the text: trying the levels on the tabs would start the next layout pass, without an end
            int level = 0;
            while (level < 2 && tabs.Sum(tab => tab.WidthAt(level)) > available.Width)
                level++;

            // the picked one keeps its name as long as there's room for it
            bool isNamed = level < 2 || tabs.Sum(tab => tab.WidthAt(tab.IsFront ? 1 : 2)) <= available.Width;
            double width = 0, height = 0;
            foreach (DockTab tab in tabs)
            {
                tab.Level = isNamed && level == 2 && tab.IsFront ? 1 : level;
                tab.Measure(new Size(double.PositiveInfinity, available.Height));
                width += tab.DesiredSize.Width;
                height = Math.Max(height, tab.DesiredSize.Height);
            }
            return new Size(Math.Min(width, available.Width), height);
        }

        protected override Size ArrangeOverride(Size final)
        {
            double needed = Children.OfType<UIElement>().Sum(child => child.DesiredSize.Width);
            double shrink = needed > final.Width && needed > 0 ? final.Width / needed : 1;
            double x = 0;
            foreach (UIElement child in Children)
            {
                double width = child.DesiredSize.Width * shrink;
                child.Arrange(new Rect(x, 0, width, final.Height));
                x += width;
            }
            return final;
        }
    }

    // [Fork] a group of panels: their tabs, and under them the picked one
    public class DockTabsView : Grid
    {
        private readonly DockManager manager;
        private readonly DockTabs group;
        private readonly Border strip = new Border();
        private readonly DockStrip tabs = new DockStrip();
        private readonly Border body = new Border();
        private readonly Grid pages = new Grid();
        private bool inCaption;

        public FrameworkElement Strip => strip;

        // in a floating window of its own the strip is the title bar
        public bool InCaption
        {
            get => inCaption;
            set
            {
                inCaption = value;
                strip.Height = value ? 32 : 29;
                tabs.Margin = value ? new Thickness(6, 3, 126, 0) : new Thickness(2, 0, 2, 0);
                strip.IsHitTestVisible = true;
            }
        }

        public DockTabsView(DockManager manager, DockTabs group)
        {
            this.manager = manager;
            this.group = group;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());
            strip.SetResourceReference(Border.BackgroundProperty, "WindowBackground");
            strip.Child = tabs;
            tabs.VerticalAlignment = VerticalAlignment.Bottom;
            tabs.HorizontalAlignment = HorizontalAlignment.Left;
            body.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            body.Child = pages;
            SetRow(body, 1);
            Children.Add(strip);
            Children.Add(body);
            InCaption = false;
        }

        public void Refresh()
        {
            foreach (DockPiece piece in group.Ids.Select(manager.Find).Where(piece => piece != null))
            {
                // the main window keeps the place of a panel that has a window of its own
                if (piece.Host.Parent == pages || piece.IsBorrowed || (group.Site?.IsFloating != true && manager.WindowOf(piece.Id) != null))
                    continue;
                (piece.Host.Parent as Panel)?.Children.Remove(piece.Host);
                pages.Children.Add(piece.Host);
            }

            DockPiece front = group.Front;
            foreach (FrameworkElement page in pages.Children)
                page.Visibility = page == front?.Host ? Visibility.Visible : Visibility.Collapsed;

            strip.Visibility = group.IsDocuments ? Visibility.Collapsed : Visibility.Visible;
            List<DockPiece> shown = group.Shown.ToList();
            if (!tabs.Children.OfType<DockTab>().Select(tab => tab.Piece).SequenceEqual(shown))
            {
                tabs.Children.Clear();
                foreach (DockPiece piece in shown)
                    tabs.Children.Add(new DockTab(manager, group, piece));
            }
            foreach (DockTab tab in tabs.Children)
                tab.IsFront = tab.Piece == front;
            tabs.InvalidateMeasure();
        }

        // where a panel dropped on the strip at x goes
        public int IndexAt(double x)
        {
            foreach (DockTab tab in tabs.Children)
            {
                double left = tab.TranslatePoint(new Point(0, 0), this).X;
                if (x < left + tab.ActualWidth / 2)
                    return group.Ids.IndexOf(tab.Piece.Id);
            }
            return group.Ids.Count;
        }

        public double EdgeOf(int index)
        {
            double right = tabs.TranslatePoint(new Point(0, 0), this).X;
            foreach (DockTab tab in tabs.Children)
            {
                double left = tab.TranslatePoint(new Point(0, 0), this).X;
                if (group.Ids.IndexOf(tab.Piece.Id) >= index)
                    return left;
                right = left + tab.ActualWidth;
            }
            return right;
        }
    }
}
