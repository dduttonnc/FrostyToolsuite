using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Frosty.Core.Controls
{
    // [Fork] one line of a list under a round button of a viewer
    public class ViewChoice
    {
        public string Name { get; set; }
        public string Detail { get; set; }
    }

    // [Fork] around the Viewbox of a picture. In the Unreal layout the wheel zooms and a drag moves the picture
    public class PictureView : Decorator
    {
        private const double SmallestZoom = 0.1;
        private const double BiggestZoom = 64;
        private const double SquareSize = 16;

        public static readonly DependencyProperty ShowCheckerboardProperty = DependencyProperty.Register("ShowCheckerboard", typeof(bool), typeof(PictureView), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        public bool ShowCheckerboard { get => (bool)GetValue(ShowCheckerboardProperty); set => SetValue(ShowCheckerboardProperty, value); }

        public static readonly DependencyProperty InfoProperty = DependencyProperty.Register("Info", typeof(string), typeof(PictureView), new FrameworkPropertyMetadata("", (d, e) => ((PictureView)d).ShowStats()));
        public string Info { get => (string)GetValue(InfoProperty); set => SetValue(InfoProperty, value); }

        private static readonly DependencyPropertyKey StatsTextKey = DependencyProperty.RegisterReadOnly("StatsText", typeof(string), typeof(PictureView), new FrameworkPropertyMetadata(""));
        public static readonly DependencyProperty StatsTextProperty = StatsTextKey.DependencyProperty;
        public string StatsText { get => (string)GetValue(StatsTextProperty); private set => SetValue(StatsTextKey, value); }

        // where the line of Compare is, as a part of this control's width
        public static readonly DependencyProperty LinePositionProperty = DependencyProperty.Register("LinePosition", typeof(double), typeof(PictureView), new FrameworkPropertyMetadata(0.5, (d, e) => ((PictureView)d).PlaceLine(((PictureView)d).ActualWidth)));
        public double LinePosition { get => (double)GetValue(LinePositionProperty); set => SetValue(LinePositionProperty, value); }

        // the same line as a part of the picture's width, which also changes when the picture moves under it
        public double PictureLine { get; private set; } = 0.5;
        public event EventHandler PictureLineChanged;

        public ICommand FitCommand { get; }

        private readonly ScaleTransform scale = new ScaleTransform();
        private readonly TranslateTransform move = new TranslateTransform();
        private double zoom = 1;
        private Point? dragStart;
        private Vector dragFrom;
        private DrawingBrush squares;
        private FrameworkElement sized;

        private bool CanZoom => EditorLook.GetIsUnreal(this);
        private UIElement Picture
        {
            get
            {
                UIElement picture = Child is Viewbox box ? box.Child : Child;
                return picture is Panel panel ? panel.Children.OfType<FrostyViewport>().FirstOrDefault() ?? picture : picture;
            }
        }

        public PictureView()
        {
            ClipToBounds = true;
            FitCommand = new RelayCommand(o => Fit());
            ShowStats();
        }

        public void Fit() => Show(1, new Vector());

        private void Show(double newZoom, Vector newMove)
        {
            zoom = newZoom;
            scale.ScaleX = scale.ScaleY = zoom;
            move.X = newMove.X;
            move.Y = newMove.Y;

            if (Child != null && Child.RenderTransform == Transform.Identity)
            {
                TransformGroup group = new TransformGroup();
                group.Children.Add(scale);
                group.Children.Add(move);
                Child.RenderTransformOrigin = new Point(0.5, 0.5);
                Child.RenderTransform = group;
            }
            ShowStats();
            InvalidateVisual();
        }

        private void ShowStats()
        {
            string text = zoom.ToString("#,0%") + " of the window";
            StatsText = string.IsNullOrEmpty(Info) ? text : Info + Environment.NewLine + text;
        }

        // where the picture lies in this control
        private Rect GetPictureArea()
        {
            UIElement picture = Picture;
            if (picture == null || picture.RenderSize.Width <= 0 || !IsAncestorOf(picture))
                return Rect.Empty;
            return picture.TransformToAncestor(this).TransformBounds(new Rect(picture.RenderSize));
        }

        private void PlaceLine(double width)
        {
            Rect area = GetPictureArea();
            if (area.IsEmpty || area.Width <= 0)
                return;
            double line = Math.Max(0, Math.Min(1, (LinePosition * width - area.X) / area.Width));
            if (line == PictureLine)
                return;
            PictureLine = line;
            PictureLineChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override Size ArrangeOverride(Size arrangeSize)
        {
            Size size = base.ArrangeOverride(arrangeSize);
            if (Picture is UIElement picture)
            {
                // the picture can get its size later, such as in a new window
                if (sized != picture)
                {
                    if (sized != null)
                        sized.SizeChanged -= Picture_SizeChanged;
                    sized = picture as FrameworkElement;
                    if (sized != null)
                        sized.SizeChanged += Picture_SizeChanged;
                }
                Rect area = GetPictureArea();
                bool isBig = CanZoom && !area.IsEmpty && area.Width / picture.RenderSize.Width >= 3;
                RenderOptions.SetBitmapScalingMode(picture, isBig ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.Unspecified);
            }
            InvalidateVisual();
            PlaceLine(arrangeSize.Width);
            return size;
        }

        private void Picture_SizeChanged(object sender, SizeChangedEventArgs e) => InvalidateArrange();

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

            if (!ShowCheckerboard || !CanZoom)
                return;
            Rect area = GetPictureArea();
            if (area.IsEmpty)
                return;

            if (squares == null)
            {
                GeometryGroup dark = new GeometryGroup();
                dark.Children.Add(new RectangleGeometry(new Rect(0, 0, 1, 1)));
                dark.Children.Add(new RectangleGeometry(new Rect(1, 1, 1, 1)));
                DrawingGroup drawing = new DrawingGroup();
                drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C)), null, new RectangleGeometry(new Rect(0, 0, 2, 2))));
                drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x5C, 0x5C, 0x5C)), null, dark));
                squares = new DrawingBrush(drawing) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute };
            }
            squares.Viewport = new Rect(area.X, area.Y, SquareSize * 2, SquareSize * 2);
            area.Intersect(new Rect(RenderSize));
            if (!area.IsEmpty)
                dc.DrawRectangle(squares, null, area);
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == EditorLook.IsUnrealProperty)
                Fit();
        }

        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            base.OnPreviewMouseWheel(e);
            if (!CanZoom || Child == null)
                return;

            double newZoom = Math.Max(SmallestZoom, Math.Min(BiggestZoom, zoom * Math.Pow(1.2, e.Delta / 120.0)));
            if (Math.Abs(newZoom - 1) < 0.02)
                newZoom = 1;

            // what is under the mouse stays there
            Vector mouse = e.GetPosition(this) - new Point(ActualWidth / 2, ActualHeight / 2);
            Vector moved = new Vector(move.X, move.Y);
            Show(newZoom, mouse - (mouse - moved) * (newZoom / zoom));
            e.Handled = true;
        }

        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            if (!CanZoom || (e.ChangedButton != MouseButton.Left && e.ChangedButton != MouseButton.Middle))
                return;

            if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2)
            {
                Fit();
                return;
            }
            dragStart = e.GetPosition(this);
            dragFrom = new Vector(move.X, move.Y);
            CaptureMouse();
            Cursor = Cursors.SizeAll;
            e.Handled = true;
        }

        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            if (dragStart != null)
                Show(zoom, dragFrom + (e.GetPosition(this) - dragStart.Value));
        }

        protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseUp(e);
            if (dragStart != null && (e.ChangedButton == MouseButton.Left || e.ChangedButton == MouseButton.Middle))
                ReleaseMouseCapture();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            dragStart = null;
            Cursor = null;
        }
    }
}
