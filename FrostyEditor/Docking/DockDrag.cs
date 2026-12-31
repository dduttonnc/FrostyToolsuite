using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace FrostyEditor.Docking
{
    // [Fork] moves a panel by its tab: into another row of tabs, beside another panel, or out into its own window
    internal class DockDrag
    {
        private readonly DockManager manager;
        private readonly DockTab tab;
        private readonly Window window;
        private readonly Window ghost;
        private readonly TextBlock hint = new TextBlock { FontSize = 12, Margin = new Thickness(10, 0, 0, 0) };
        private readonly DockOutline outline = new DockOutline();
        private readonly Vector? grabbed;
        private readonly DockScreen.Edges? started;
        private DockLanding landing;
        private DockTarget target;
        private DockSite shown;
        private bool isOver;

        public static void Start(DockManager manager, DockTab tab, Point from) => new DockDrag(manager, tab, from).Run();

        private DockDrag(DockManager manager, DockTab tab, Point from)
        {
            this.manager = manager;
            this.tab = tab;
            window = Window.GetWindow(tab);
            if (manager.OwnWindow(tab.Piece.Id) is DockWindow own && !own.IsFull)
            {
                started = new DockScreen.Edges(own.Bounds);
                grabbed = from - new Point(own.Bounds.X, own.Bounds.Y);
            }

            TextBlock title = new TextBlock { Text = tab.Piece.Title, FontWeight = FontWeights.SemiBold };
            title.SetResourceReference(TextBlock.ForegroundProperty, "FontColor");
            hint.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryFontBrush");
            Border box = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(10) };
            box.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            box.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            box.Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.5, Color = Colors.Black };
            box.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { title, hint } };
            ghost = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                ShowActivated = false,
                Topmost = true,
                IsHitTestVisible = false,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -10000,
                Top = -10000,
                Content = box
            };
        }

        private void Run()
        {
            if (!tab.CaptureMouse())
            {
                ghost.Close();
                outline.Close();
                return;
            }
            tab.MouseMove += Tab_MouseMove;
            tab.PreviewMouseLeftButtonUp += Tab_MouseUp;
            tab.LostMouseCapture += Tab_LostCapture;
            window.PreviewKeyDown += Window_KeyDown;
            ghost.Show();
            Follow();
        }

        private void Tab_MouseMove(object sender, MouseEventArgs e) => Follow();

        private void Follow()
        {
            Point at = DockScreen.Cursor;
            DockScreen.MoveTo(ghost, (int)at.X + 8, (int)at.Y + 10);

            target = null;
            // a panel alone in its window takes the window along
            DockWindow own = manager.OwnWindow(tab.Piece.Id);
            if (Keyboard.Modifiers != ModifierKeys.Control)
            {
                System.IntPtr under = DockScreen.WindowAt(at);
                foreach (DockSite site in manager.Sites.Where(site => own == null || site != own.Site))
                {
                    if (PresentationSource.FromVisual(site) is HwndSource source && source.Handle == under)
                        target = site.FindTarget(site.PointFromScreen(at), tab.Piece);
                }
            }

            double scale = DockScreen.ScaleOf(window);
            landing = DockSnap.Land(own, DockSnap.Move(own, new DockScreen.Edges(manager.PlaceAt(tab.Piece.Id, at, grabbed)), scale), started, scale);
            // between two windows it goes there and not into one of them
            if (landing.IsInsert && target?.Site.IsFloating != false)
                target = null;

            if (shown != null && shown != target?.Site)
                shown.ShowPreview(null);
            shown = target?.Site;
            shown?.ShowPreview(target);
            hint.Text = target?.Text ?? (landing.IsInsert ? "Insert here" : "Its own window");
            outline.ShowAt(target == null ? landing.Place : (DockScreen.Edges?)null, landing.IsInsert);
        }

        private void Tab_MouseUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            Follow();
            DockTarget drop = target;
            Stop();
            if (drop != null)
                manager.Dock(tab.Piece.Id, drop);
            else
                manager.Float(tab.Piece.Id, landing);
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Stop();
            }
            else if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl || e.Key == Key.LeftShift || e.Key == Key.RightShift || e.Key == Key.System)
            {
                Follow();
            }
        }

        private void Tab_LostCapture(object sender, MouseEventArgs e) => Stop();

        private void Stop()
        {
            if (isOver)
                return;
            isOver = true;
            tab.MouseMove -= Tab_MouseMove;
            tab.PreviewMouseLeftButtonUp -= Tab_MouseUp;
            tab.LostMouseCapture -= Tab_LostCapture;
            window.PreviewKeyDown -= Window_KeyDown;
            DockSnap.LetGo(window);
            tab.ReleaseMouseCapture();
            shown?.ShowPreview(null);
            ghost.Close();
            outline.Close();
        }
    }
}
