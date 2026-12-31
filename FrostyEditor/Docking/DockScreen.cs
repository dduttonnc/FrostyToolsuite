using Frosty.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Screen = System.Windows.Forms.Screen;

namespace FrostyEditor.Docking
{
    // [Fork] places in screen pixels, since monitors can differ in scale
    internal static class DockScreen
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Edges
        {
            public int Left, Top, Right, Bottom;

            public int Width => Right - Left;
            public int Height => Bottom - Top;
            public Int32Rect Bounds => new Int32Rect(Left, Top, Math.Max(0, Width), Math.Max(0, Height));

            public Edges(Int32Rect bounds)
            {
                Left = bounds.X;
                Top = bounds.Y;
                Right = bounds.X + bounds.Width;
                Bottom = bounds.Y + bounds.Height;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Spot
        {
            public int X, Y;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr handle, out Edges edges);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out Spot spot);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Spot spot);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr handle, uint flags);

        [DllImport("user32.dll")]
        private static extern bool EnableWindow(IntPtr handle, bool isEnabled);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr handle, uint which);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr handle, int which);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr handle, int which, int value);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int key);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr DefWindowProc(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

        // Windows puts a window on half of the monitor at the edges, where a panel goes beside the others. It only does that with one that can be maximized
        public static IntPtr DragWithoutSnap(IntPtr handle, int message, IntPtr wParam, IntPtr lParam)
        {
            const int Style = -16, MaximizeBox = 0x10000;
            SetWindowLong(handle, Style, GetWindowLong(handle, Style) & ~MaximizeBox);
            try
            {
                return DefWindowProc(handle, message, wParam, lParam);
            }
            finally
            {
                SetWindowLong(handle, Style, GetWindowLong(handle, Style) | MaximizeBox);
            }
        }

        // the end of a drag, or a move with the Windows key and an arrow. Windows sends neither when it moves a window itself
        public static bool IsMovedByHand(int message, IntPtr lParam)
        {
            const int Changed = 0x0047, EndOfDrag = 0x0232, LeftKey = 0x5B, RightKey = 0x5C;
            if (message == EndOfDrag)
                return true;
            return message == Changed && (GetAsyncKeyState(LeftKey) < 0 || GetAsyncKeyState(RightKey) < 0) && ((uint)Marshal.ReadInt32(lParam, 2 * IntPtr.Size + 16) & (NoSize | NoMove)) != (NoSize | NoMove);
        }

        private const uint NoSize = 0x0001, NoMove = 0x0002, NoZOrder = 0x0004, NoActivate = 0x0010, FrameChanged = 0x0020;

        // still down when a drag ends means that it was called off
        public static bool IsLeftDown => GetKeyState(1) < 0;

        public static Point Cursor => GetCursorPos(out Spot spot) ? new Point(spot.X, spot.Y) : new Point();

        public static IntPtr WindowAt(Point point) => GetAncestor(WindowFromPoint(new Spot { X = (int)point.X, Y = (int)point.Y }), 2);

        public static Edges GetEdges(Window window)
        {
            GetWindowRect(new WindowInteropHelper(window).Handle, out Edges edges);
            return edges;
        }

        public static Int32Rect GetBounds(Window window)
        {
            return GetEdges(window).Bounds;
        }

        public static void SetBounds(Window window, Int32Rect bounds)
        {
            // moving to a monitor with another scale resizes the window, so the second call sets the size again
            IntPtr handle = new WindowInteropHelper(window).Handle;
            for (int i = 0; i < 2 && handle != IntPtr.Zero; i++)
                SetWindowPos(handle, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, NoZOrder | NoActivate);
        }

        // asks the window again how much of it is frame
        public static void RefreshFrame(Window window)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle != IntPtr.Zero)
                SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, NoSize | NoMove | NoZOrder | NoActivate | FrameChanged);
        }

        public static void MoveTo(Window window, int x, int y)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle != IntPtr.Zero)
                SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, NoSize | NoZOrder | NoActivate);
        }

        public static void BringToTop(Window window)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle != IntPtr.Zero)
                SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, NoSize | NoMove | NoActivate);
        }

        public static void LetMouseThrough(Window window)
        {
            const int Style = -20, Transparent = 0x20, NoFocus = 0x08000000;
            IntPtr handle = new WindowInteropHelper(window).Handle;
            SetWindowLong(handle, Style, GetWindowLong(handle, Style) | Transparent | NoFocus);
        }

        public static double ScaleOf(Window window) => PresentationSource.FromVisual(window)?.CompositionTarget?.TransformToDevice.M11 ?? 1;

        // for a window that opens while a dialog is up, WPF only locks the ones from before
        public static void Lock(Window window, bool isLocked)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle != IntPtr.Zero)
                EnableWindow(handle, !isLocked);
        }

        // the main monitor first, the others from left to right
        public static List<Screen> Screens => Screen.AllScreens.OrderBy(screen => screen.Primary ? 0 : 1).ThenBy(screen => screen.Bounds.X).ThenBy(screen => screen.Bounds.Y).ToList();

        // each set of monitors has a setup of its own
        public static string Arrangement => NamesOf(Screens);

        private static string NameOf(Screen screen) => string.Format(CultureInfo.InvariantCulture, "{0}x{1}@{2},{3}", screen.Bounds.Width, screen.Bounds.Height, screen.Bounds.X, screen.Bounds.Y);

        private const string FreeKey = "EditorFreeMonitors";

        public static Screen ScreenOf(Window window) => Screen.FromHandle(new WindowInteropHelper(window).Handle);

        public static Screen ScreenOf(Int32Rect bounds) => Screen.FromRectangle(Of(bounds));

        // the mouse only gets to a monitor that has a part of an edge in common with another one. The display of a sound bar is often put at a corner, so that the mouse can't get lost there
        public static List<Screen> Reachable
        {
            get
            {
                List<Screen> all = Screens, found = new List<Screen> { all[0] };
                for (int i = 0; i < found.Count; i++)
                    found.AddRange(all.Where(screen => !found.Contains(screen) && IsBeside(found[i].Bounds, screen.Bounds)).ToList());
                return all.Where(found.Contains).ToList();
            }
        }

        private static bool IsBeside(System.Drawing.Rectangle a, System.Drawing.Rectangle b)
        {
            int high = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top), wide = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
            return ((a.Right == b.Left || b.Right == a.Left) && high >= 32) || ((a.Bottom == b.Top || b.Bottom == a.Top) && wide >= 32);
        }

        // false on a monitor that is gone too
        public static bool IsReachable(Int32Rect bounds)
        {
            Screen its = Screen.FromRectangle(Of(bounds));
            return its.Bounds.IntersectsWith(Of(bounds)) && Reachable.Contains(its);
        }

        public static Screen NearestTo(Int32Rect bounds)
        {
            Screen its = Screen.FromRectangle(Of(bounds));
            List<Screen> screens = Reachable;
            return screens.Contains(its) ? its : screens.OrderBy(screen => Distance(screen.WorkingArea, Of(bounds))).First();
        }

        // where panels go by themselves: the monitor of the Editor first, then the biggest, without those that stay free
        public static List<Screen> UsedBy(Window editor)
        {
            Screen its = ScreenOf(editor);
            return new[] { its }.Concat(Reachable.Where(screen => !screen.Equals(its) && !IsFree(screen)).OrderByDescending(screen => (long)screen.Bounds.Width * screen.Bounds.Height)).ToList();
        }

        // the monitors that the Scenery Editor is on, except the one with the main window. Panels over it would hide all of it
        public static List<Screen> TakenFrom(Window editor)
        {
            List<Screen> its = Application.Current.Windows.OfType<Scenery.SceneryEditorWindow>().Where(window => window.IsVisible && window.WindowState != WindowState.Minimized).Select(ScreenOf).ToList();
            return Reachable.Where(screen => its.Contains(screen) && !screen.Equals(ScreenOf(editor))).ToList();
        }

        public static string NamesOf(IEnumerable<Screen> screens) => string.Join(" ", screens.Select(NameOf));

        // a very small one, such as that of a sound bar, has to be picked first
        private static bool IsFree(Screen screen)
        {
            string[] picked = Config.Get<string>(FreeKey, "").Split(' ');
            return picked.Contains(NameOf(screen)) || (screen.Bounds.Height <= 720 && !picked.Contains("+" + NameOf(screen)));
        }

        public static void SetFree(Screen screen, bool isFree)
        {
            List<string> picked = Config.Get<string>(FreeKey, "").Split(' ').Where(name => name.Length > 0 && name.TrimStart('+') != NameOf(screen)).ToList();
            picked.Add((isFree ? "" : "+") + NameOf(screen));
            Config.Add(FreeKey, string.Join(" ", picked));
        }

        private static System.Drawing.Rectangle Of(Int32Rect bounds) => new System.Drawing.Rectangle(bounds.X, bounds.Y, Math.Max(1, bounds.Width), Math.Max(1, bounds.Height));

        // above it, and over a good part of it
        public static bool IsCovering(Window other, Window window)
        {
            Edges its = GetEdges(window), over = GetEdges(other);
            long width = Math.Min(its.Right, over.Right) - Math.Max(its.Left, over.Left), height = Math.Min(its.Bottom, over.Bottom) - Math.Max(its.Top, over.Top);
            if (width <= 0 || height <= 0 || width * height * 5 < (long)its.Width * its.Height)
                return false;
            const uint Above = 3;
            IntPtr wanted = new WindowInteropHelper(other).Handle;
            for (IntPtr handle = GetWindow(new WindowInteropHelper(window).Handle, Above); handle != IntPtr.Zero; handle = GetWindow(handle, Above))
            {
                if (handle == wanted)
                    return true;
            }
            return false;
        }

        public static Int32Rect AreaOf(Int32Rect bounds)
        {
            System.Drawing.Rectangle area = Screen.FromRectangle(Of(bounds)).WorkingArea;
            return new Int32Rect(area.X, area.Y, area.Width, area.Height);
        }

        // the same part of another monitor
        public static Int32Rect OnMonitor(Int32Rect bounds, Int32Rect area)
        {
            Int32Rect from = AreaOf(bounds);
            double wide = (double)area.Width / from.Width, high = (double)area.Height / from.Height;
            return from == area ? bounds : new Int32Rect(area.X + (int)((bounds.X - from.X) * wide), area.Y + (int)((bounds.Y - from.Y) * high), (int)(bounds.Width * wide), (int)(bounds.Height * high));
        }

        // a window from a monitor that is gone, or that the mouse can't get to, comes to the nearest one
        public static Int32Rect OnScreen(Int32Rect bounds)
        {
            System.Drawing.Rectangle title = new System.Drawing.Rectangle(bounds.X, bounds.Y, Math.Max(1, bounds.Width), 32);
            List<Screen> screens = Reachable;
            bool isSeen = screens.Any(screen =>
            {
                System.Drawing.Rectangle seen = System.Drawing.Rectangle.Intersect(screen.WorkingArea, title);
                return seen.Width >= Math.Min(160, title.Width) && seen.Height >= 16;
            });
            if (isSeen)
                return bounds;

            System.Drawing.Rectangle area = NearestTo(bounds).WorkingArea;
            int width = Math.Min(bounds.Width, area.Width);
            int height = Math.Min(bounds.Height, area.Height);
            return new Int32Rect(Math.Max(area.X, Math.Min(bounds.X, area.X + area.Width - width)), Math.Max(area.Y, Math.Min(bounds.Y, area.Y + area.Height - height)), width, height);
        }

        private static int Distance(System.Drawing.Rectangle a, System.Drawing.Rectangle b) => Math.Max(0, Math.Max(a.Left - b.Right, b.Left - a.Right)) + Math.Max(0, Math.Max(a.Top - b.Bottom, b.Top - a.Bottom));
    }
}
