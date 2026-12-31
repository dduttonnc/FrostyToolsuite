using Frosty.Controls;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace FrostyEditor.Docking
{
    // [Fork] a window with panels in it. With one group its tabs are the title bar
    public class DockWindow : FrostyWindow
    {
        private const int WM_NCLBUTTONDOWN = 0x00A1, WM_NCRBUTTONUP = 0x00A5, WM_SIZING = 0x0214, WM_MOVING = 0x0216, WM_ENTERSIZEMOVE = 0x0231, WM_EXITSIZEMOVE = 0x0232;

        public static readonly DependencyProperty CaptionTextProperty = DependencyProperty.Register("CaptionText", typeof(string), typeof(DockWindow), new PropertyMetadata(null));
        public string CaptionText
        {
            get => (string)GetValue(CaptionTextProperty);
            set => SetValue(CaptionTextProperty, value);
        }

        // the open assets always need a window, so theirs has no X
        public static readonly DependencyProperty HasDocumentsProperty = DependencyProperty.Register("HasDocuments", typeof(bool), typeof(DockWindow), new PropertyMetadata(false));
        public bool HasDocuments
        {
            get => (bool)GetValue(HasDocumentsProperty);
            set => SetValue(HasDocumentsProperty, value);
        }

        private readonly DockManager manager;
        private Int32Rect bounds;
        private bool isDiscarded;
        private bool openMaximized;
        // dragged with the mouse, and without the half monitors of Windows
        private bool isByMouse, isOurs;
        private Vector grabbed;
        private int grabbedWidth;
        private DockScreen.Edges started, snapped;
        private DockLanding landing;
        private DockBorders borders;
        private DockOutline outline;
        private Button back;

        public DockSite Site { get; }
        public bool IsFull => WindowState == WindowState.Maximized || (WindowState == WindowState.Normal && !IsLoaded && openMaximized);

        // where it is, or goes back to from filling the monitor
        public Int32Rect Bounds
        {
            get
            {
                if (IsVisible && WindowState == WindowState.Normal)
                    bounds = DockScreen.GetBounds(this);
                return bounds;
            }
        }

        public DockWindow(DockManager manager, Int32Rect bounds, bool isMaximized)
        {
            this.manager = manager;
            this.bounds = bounds;
            openMaximized = isMaximized;
            Site = new DockSite(manager, this);
            Content = Site;
            Owner = manager.Owner;
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            MinWidth = 180;
            MinHeight = 90;
            FrostyFontScale.SetKeepSize(this, true);
            SetResourceReference(StyleProperty, "DockWindowStyle");
            SourceInitialized += DockWindow_SourceInitialized;
            StateChanged += (s, e) =>
            {
                if (WindowState != WindowState.Minimized)
                    manager.OnChanged();
            };
        }

        private void DockWindow_SourceInitialized(object sender, EventArgs e)
        {
            DockScreen.SetBounds(this, bounds);
            (PresentationSource.FromVisual(this) as HwndSource)?.AddHook(MoveWndProc);
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
            {
                if (isDiscarded)
                    return;
                if (WindowState == WindowState.Normal)
                    DockScreen.SetBounds(this, bounds);
                if (openMaximized)
                    WindowState = WindowState.Maximized;
                openMaximized = false;
            }));
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            back = GetTemplateChild("PART_DockBack") as Button;
            if (back == null)
                return;
            back.Click += (s, e) => manager.DockBack(this);
            ShowBackTip();
        }

        private void ShowBackTip()
        {
            if (back != null)
                back.ToolTip = HasDocuments ? "Everything back into one window" : manager.IsApart ? "Into the window with the open assets" : "Back into the main window";
        }

        public void Refresh()
        {
            if (Site.Root == null)
                return;
            Site.Refresh();

            List<DockTabs> groups = Site.Root.Groups.Where(group => group.IsShown).ToList();
            bool isSingle = groups.Count == 1;
            foreach (DockTabs group in Site.Root.Groups)
            {
                group.TabsView.InCaption = isSingle && group == groups[0];
                foreach (DockPiece piece in group.Ids.Select(manager.Find).Where(piece => piece != null))
                    piece.InCaption = isSingle && group.IsDocuments;
            }
            Title = string.Join(", ", groups.SelectMany(group => group.Shown).Select(piece => piece.Title));
            CaptionText = isSingle ? null : Title;
            HasDocuments = Site.Root.HasDocuments;
            ShowBackTip();

            if (groups.Count == 0)
            {
                if (IsVisible)
                {
                    Int32Rect last = Bounds;
                    Hide();
                    bounds = last;
                }
            }
            else if (!IsVisible)
            {
                if (new WindowInteropHelper(this).Handle == IntPtr.Zero)
                {
                    // its size from the start, or everything in it is laid out twice
                    double scale = DockScreen.ScaleOf(manager.Owner);
                    Width = bounds.Width / scale;
                    Height = bounds.Height / scale;
                }
                else if (WindowState == WindowState.Normal)
                    DockScreen.SetBounds(this, bounds);
                // WPF refuses to show a maximized window without activating it
                ShowActivated = WindowState == WindowState.Maximized;
                Show();
            }
        }

        // Alt+F4 and the X close the panels, not the window: it keeps its place for later
        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (isDiscarded)
                return;
            e.Cancel = true;
            Dispatcher.BeginInvoke(new Action(() => manager.CloseWindow(this)));
        }

        internal void Discard()
        {
            isDiscarded = true;
            Close();
        }

        public void MoveTo(Int32Rect place)
        {
            bounds = place;
            openMaximized = false;
            if (WindowState != WindowState.Normal)
                WindowState = WindowState.Normal;
            DockScreen.SetBounds(this, place);
        }

        public void MoveTo(System.Drawing.Rectangle area)
        {
            bool wasFull = WindowState == WindowState.Maximized;
            if (wasFull)
                WindowState = WindowState.Normal;
            Int32Rect old = Bounds;
            Int32Rect from = DockScreen.AreaOf(old);
            int width = Math.Min(old.Width, area.Width), height = Math.Min(old.Height, area.Height);
            int x = Math.Max(area.X, Math.Min(area.X + old.X - from.X, area.Right - width));
            int y = Math.Max(area.Y, Math.Min(area.Y + old.Y - from.Y, area.Bottom - height));
            bounds = new Int32Rect(x, y, width, height);
            DockScreen.SetBounds(this, bounds);
            if (wasFull)
                WindowState = WindowState.Maximized;
            manager.OnArranged();
        }

        public void BringOnScreen()
        {
            // Windows 11 minimizes what was on a monitor that went away, and a panel has no button on the taskbar
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Int32Rect now = Bounds;
            Int32Rect wanted = DockScreen.OnScreen(now);
            if (wanted != now)
            {
                bounds = wanted;
                DockScreen.SetBounds(this, wanted);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            // a monitor can go away while it is dragged
            EndDrag();
        }

        private void EndDrag()
        {
            outline?.Close();
            outline = null;
            borders?.LetGo();
            borders = null;
            landing = null;
        }

        private void Land(DockLanding there)
        {
            if (IsVisible && WindowState == WindowState.Normal)
            {
                DockScreen.SetBounds(this, there.Place.Bounds);
                manager.MakeRoom(there);
            }
            manager.OnChanged();
        }

        // what WM_SIZING moves
        private static IEnumerable<DockSide> SidesOf(int edge)
        {
            if (edge == 1 || edge == 4 || edge == 7)
                yield return DockSide.Left;
            if (edge == 2 || edge == 5 || edge == 8)
                yield return DockSide.Right;
            if (edge == 3 || edge == 4 || edge == 5)
                yield return DockSide.Top;
            if (edge == 6 || edge == 7 || edge == 8)
                yield return DockSide.Bottom;
        }

        private IntPtr MoveWndProc(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != WM_EXITSIZEMOVE && DockScreen.IsMovedByHand(message, lParam))
                Dispatcher.BeginInvoke(new Action(manager.OnArranged));
            switch (message)
            {
                case WM_ENTERSIZEMOVE:
                    DockScreen.Edges start = DockScreen.GetEdges(this);
                    grabbed = DockScreen.Cursor - new Point(start.Left, start.Top);
                    grabbedWidth = start.Width;
                    started = snapped = start;
                    isByMouse = DockScreen.IsLeftDown;
                    EndDrag();
                    break;
                case WM_NCLBUTTONDOWN:
                    const int Caption = 2;
                    if (wParam.ToInt32() != Caption || WindowState != WindowState.Normal || Frosty.Core.Windows.EditorOptionsData.GetSnapping() == Frosty.Core.Windows.EditorOptionsData.SnapOff)
                        break;
                    handled = isOurs = true;
                    try
                    {
                        return DockScreen.DragWithoutSnap(handle, message, wParam, lParam);
                    }
                    finally
                    {
                        isOurs = false;
                    }
                case WM_MOVING:
                case WM_SIZING:
                    DockScreen.Edges edges = (DockScreen.Edges)Marshal.PtrToStructure(lParam, typeof(DockScreen.Edges));
                    if (message == WM_MOVING)
                    {
                        int width = edges.Width, height = edges.Height;
                        // Windows gives it another size when it was maximized or comes to a monitor with another scale
                        if (width != grabbedWidth && grabbedWidth > 0)
                            grabbed.X = grabbed.X * width / grabbedWidth;
                        grabbedWidth = width;
                        // from the cursor, or a window that clicked to another could never leave it
                        Point corner = DockScreen.Cursor - grabbed;
                        edges.Left = (int)corner.X;
                        edges.Top = (int)corner.Y;
                        edges.Right = edges.Left + width;
                        edges.Bottom = edges.Top + height;
                    }
                    double scale = DockScreen.ScaleOf(this);
                    if (message == WM_MOVING)
                    {
                        snapped = edges = DockSnap.Move(this, edges, scale);
                        landing = DockSnap.Land(this, edges, started, scale, isOurs);
                        bool isElsewhere = landing.IsInsert || landing.Place.Bounds != snapped.Bounds;
                        if (outline == null && isElsewhere)
                            outline = new DockOutline();
                        outline?.ShowAt(isElsewhere ? landing.Place : (DockScreen.Edges?)null, landing.IsInsert);
                    }
                    else
                    {
                        int edge = wParam.ToInt32();
                        borders = borders ?? new DockBorders(this, SidesOf(edge));
                        edges = borders.Pull(DockSnap.Resize(this, DockSnap.IsOn ? borders.Along : new Window[0], edges, scale, edge), !DockSnap.IsOn);
                    }
                    Marshal.StructureToPtr(edges, lParam, false);
                    handled = true;
                    return new IntPtr(1);
                case WM_EXITSIZEMOVE:
                    DockSnap.LetGo(this);
                    // Alt can come after the last move
                    if (landing is DockLanding there && isByMouse && !DockScreen.IsLeftDown && DockSnap.IsOn && (there.IsInsert || there.Place.Bounds != snapped.Bounds))
                        Dispatcher.BeginInvoke(new Action(() => Land(there)));
                    if (borders is DockBorders pulled)
                    {
                        borders = null;
                        bool isAlone = !DockSnap.IsOn;
                        // later, because Esc first puts it back to where it was
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (DockScreen.GetBounds(this) == started.Bounds)
                                pulled.Reset();
                            else if (isAlone)
                                pulled.Pull(DockScreen.GetEdges(this), true);
                            pulled.LetGo();
                        }));
                    }
                    EndDrag();
                    // a click on the title bar comes here too
                    if (DockScreen.GetBounds(this) != started.Bounds)
                        manager.OnArranged();
                    break;
                case WM_NCRBUTTONUP:
                    handled = true;
                    manager.OpenMenu(this, Site.Root?.Groups.Where(group => group.IsShown).Select(group => group.Front).FirstOrDefault(), this);
                    break;
            }
            return IntPtr.Zero;
        }

    }
}
