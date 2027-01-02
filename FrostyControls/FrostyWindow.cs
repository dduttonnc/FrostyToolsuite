using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace Frosty.Controls
{
    #region -- Win32 Native --
    internal static class Native
    {
        public const Int32 MONITOR_DEFAULTTOPRIMARY = 0x00000001;
        public const Int32 MONITOR_DEFAULTTONEAREST = 0x00000002;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct MONITORINFO
        {
            public int Size;
            public RECT Monitor;
            public RECT WorkArea;
            public uint Flags;

            public static MONITORINFO Default
            {
                get
                {
                    MONITORINFO mi = new MONITORINFO {Size = 40};
                    return mi;
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct NCCALCSIZE_PARAMS
        {
            public RECT rgrc1;
            public RECT rgrc2;
            public RECT rgrc3;
            public IntPtr lppos;
        }

        [Flags]
        public enum SetWindowPosFlags : uint
        {
            SWP_ASYNCWINDOWPOS = 0x4000,
            SWP_DEFERERASE = 0x2000,
            SWP_DRAWFRAME = 0x0020,
            SWP_FRAMECHANGED = 0x0020,
            SWP_HIDEWINDOW = 0x0080,
            SWP_NOACTIVATE = 0x0010,
            SWP_NOCOPYBITS = 0x0100,
            SWP_NOMOVE = 0x0002,
            SWP_NOOWNERZORDER = 0x0200,
            SWP_NOREDRAW = 0x0008,
            SWP_NOREPOSITION = 0x0200,
            SWP_NOSENDCHANGING = 0x0400,
            SWP_NOSIZE = 0x0001,
            SWP_NOZORDER = 0x0004,
            SWP_SHOWWINDOW = 0x0040,
        }

        [DllImport("user32", EntryPoint = "GetWindowRect")]
        public static extern bool GetWindowRect(IntPtr hWnd, ref RECT lpRect);

        [DllImport("dwmapi.dll", EntryPoint = "DwmFlush")]
        public static extern int DwmFlush();

        [DllImport("dwmapi.dll", EntryPoint = "DwmSetWindowAttribute")]
        public static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);

        [DllImport("user32.dll", EntryPoint = "SetWindowPos", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, SetWindowPosFlags uFlags);

        [DllImport("Shcore.dll", EntryPoint = "SetProcessDpiAwareness")]
        public static extern int SetProcessDpiAwareness(int value);

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "MonitorFromWindow")]
        public static extern IntPtr MonitorFromWindow(IntPtr handle, Int32 flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfo")]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32", SetLastError = true, EntryPoint = "FindWindow")]
        static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", EntryPoint = "ShowWindow")]
        private static extern int ShowWindow(IntPtr hwnd, int command);
    }
    #endregion

    #region -- Window Button Commands --
    public class WindowCloseCommand : ICommand
    {
        public bool CanExecute(object parameter)
        {
            return true;
        }

#pragma warning disable 67
        public event EventHandler CanExecuteChanged;
#pragma warning restore 67

        public void Execute(object parameter)
        {
            if (parameter is Window window)
            {
                window.Close();
            }
        }
    }

    public class WindowMaximizeCommand : ICommand
    {
        public bool CanExecute(object parameter)
        {
            return true;
        }

#pragma warning disable 67
        public event EventHandler CanExecuteChanged;
#pragma warning restore 67

        public void Execute(object parameter)
        {
            if (parameter is Window window)
            {
                window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            }
        }
    }

    public class WindowMinimizeCommand : ICommand
    {
        public bool CanExecute(object parameter)
        {
            return true;
        }

#pragma warning disable 67
        public event EventHandler CanExecuteChanged;
#pragma warning restore 67

        public void Execute(object parameter)
        {
            if (parameter is Window window)
            {
                window.WindowState = WindowState.Minimized;
            }
        }
    }
    #endregion

    public class FrostyWindow : Window
    {
        private class WindowStateToThicknessConverter : IValueConverter
        {
            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                FrostyWindow win = parameter as FrostyWindow;
                WindowState state = (WindowState)value;

                if (state == WindowState.Maximized)
                {
                    IntPtr handle = (new WindowInteropHelper(win)).Handle;
                    Native.RECT rect = new Native.RECT();
                    Native.MONITORINFO monitorInfo = Native.MONITORINFO.Default;

                    Native.GetWindowRect(handle, ref rect);

                    double dpiX = 1.0 / win.winDpiScale.DpiScaleX;
                    double dpiY = 1.0 / win.winDpiScale.DpiScaleY;

                    // obtain monitor info that the application is currently on
                    IntPtr monitor = Native.MonitorFromWindow(handle, Native.MONITOR_DEFAULTTONEAREST);
                    Native.GetMonitorInfo(monitor, ref monitorInfo);

                    // a maximized window hangs a few pixels over the work area on each side, and that part must stay empty
                    double insetLX = Math.Max(0, monitorInfo.WorkArea.left - rect.left);
                    double insetTY = Math.Max(0, monitorInfo.WorkArea.top - rect.top);
                    double insetRX = Math.Max(0, rect.right - monitorInfo.WorkArea.right);
                    double insetBY = Math.Max(0, rect.bottom - monitorInfo.WorkArea.bottom);

                    return new Thickness(insetLX * dpiX, insetTY * dpiY, insetRX * dpiX, insetBY * dpiY);
                }

                return new Thickness(0);
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                throw new NotImplementedException();
            }
        }

//#if FROSTY_ALPHA
//        public string UserName
//        {
//            get
//            {
//                byte[][] blackList = new byte[][] 
//                {
//                    //new byte[] { 0x7c, 0x7d, 0x6a, 0x6a, 0x71, 0x7b, 0x73, 0x15, 0x68, 0x7b },
//                    //new byte[] { 0x74, 0x79, 0x68, 0x6c, 0x77, 0x68, 0x15, 0x76, 0x77, 0x0a, 0x0f, 0x6a, 0x68, 0x09, 0x00 }
//                };

//                string value = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
//                byte[] xValue = xForm(value.ToUpper());

//                foreach (byte[] s in blackList)
//                {
//                    if (s.Length < xValue.Length)
//                    {
//                        bool bMatch = true;
//                        for (int i = 0; i < s.Length; i++)
//                        {
//                            if (s[i] != xValue[i])
//                            {
//                                bMatch = false;
//                                break;
//                            }
//                        }

//                        if (bMatch)
//                        {
//                            Application.Current.Shutdown();
//                        }
//                    }
//                }

//                return value;
//            }
//        }

//        private byte[] xForm(string inStr)
//        {
//            byte[] outStr = new byte[inStr.Length];
//            for (int i = 0; i < inStr.Length; i++)
//                outStr[i] = (byte)(inStr[i] ^ 0x38);
//            return outStr;
//        }
//#endif

        public event EventHandler FrostyLoaded;

        // [Fork] shown in the title bar beside the icon, such as a menu; the title then moves to the right
        public static readonly DependencyProperty TitleBarContentProperty = DependencyProperty.Register("TitleBarContent", typeof(object), typeof(FrostyWindow), new FrameworkPropertyMetadata(null));
        public object TitleBarContent
        {
            get => GetValue(TitleBarContentProperty);
            set => SetValue(TitleBarContentProperty, value);
        }

        private DpiScale winDpiScale = new DpiScale(1, 1);
        private Grid windowBorder;

        static FrostyWindow()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostyWindow), new FrameworkPropertyMetadata(typeof(FrostyWindow)));
        }

        public FrostyWindow()
        {
            WindowChrome chrome = new WindowChrome
            {
                NonClientFrameEdges = NonClientFrameEdges.None,
                GlassFrameThickness = new Thickness(1),
                UseAeroCaptionButtons = false,
                CornerRadius = new CornerRadius(0),
                CaptionHeight = CaptionAreaHeight
            };
            WindowChrome.SetWindowChrome(this, chrome);
            
            Loaded += FrostyWindow_Initialized;
            ContentRendered += (sender, e) => FrostyLoaded?.Invoke(sender, e);
            SizeChanged += (sender, e) => RefreshMaximizedMargin();
            LocationChanged += (sender, e) => RefreshMaximizedMargin();
            ContentRendered += (sender, e) => RefreshMaximizedMargin();
        }

        // [Fork] a window maximized before it shows got its margin from the normal size, so the content sat small in one corner
        private void RefreshMaximizedMargin()
        {
            if (windowBorder != null && WindowState == WindowState.Maximized)
                BindingOperations.GetBindingExpression(windowBorder, Grid.MarginProperty)?.UpdateTarget();
        }

        // [Fork] height of the title bar in the template; below it is the window's content, not the caption
        protected virtual double CaptionAreaHeight => 32;

        // [Fork] dragging the left or top edge showed the old frame at the new place (ghosting), and the X covered the top right corner
        public static bool SmoothResize { get; set; } = true;

        // [Fork] all edges are as easy to grab as those of other Windows programs. The Editor turns it on
        public static bool HasWideEdges { get; set; }

        // [Fork] SmoothResize for all edges, and what isn't drawn yet has the color of the window. The Editor turns it on
        public static bool SmoothAllEdges { get; set; }

        private const int WM_GETOBJECT = 0x003D;
        private const int WM_NCCALCSIZE = 0x0083;
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_NCRBUTTONUP = 0x00A5;
        private const int WM_SIZING = 0x0214;
        private const int WM_ENTERSIZEMOVE = 0x0231;
        private const int WM_EXITSIZEMOVE = 0x0232;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int WVR_VALIDRECTS = 0x0400;
        private const int WVR_REDRAW = 0x0300;
        private const int HTCLIENT = 1;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        // test switches: -resizetest1 only changes the client area, -resizetest2 only waits for the screen refresh
        private static readonly int resizeTest = Array.IndexOf(Environment.GetCommandLineArgs(), "-resizetest1") >= 0 ? 1 : (Array.IndexOf(Environment.GetCommandLineArgs(), "-resizetest2") >= 0 ? 2 : 0);
        private bool isSmoothEdge;
        private bool isPlaceSent;

        // [Fork] the border of the window beside it is pulled, and this one gives way
        public bool IsSizedAlong { get; set; }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            // added after the window chrome's own hook, so this one gets each message first
            HwndSource source = PresentationSource.FromVisual(this) as HwndSource;
            source?.AddHook(ResizeWndProc);
            if (source != null && SmoothAllEdges)
                SetFrameColor(source.Handle);
        }

        private IntPtr ResizeWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // [Linux fix] Proton's helpers (Xalia, on-screen keyboard) ask every window for its controls, which can freeze a new one
            if (msg == WM_GETOBJECT && FrostySdk.WineSupport.IsWine)
            {
                handled = true;
                return IntPtr.Zero;
            }

            // [Fork] some programs send a place above the main monitor without its sign, and .NET's window frame throws an overflow error on it
            if (msg == WM_NCHITTEST || msg == WM_NCRBUTTONUP)
            {
                IntPtr place = new IntPtr(unchecked((int)lParam.ToInt64()));
                if (place != lParam)
                {
                    handled = true;
                    // a tool that sits in the window itself could take the sign away again every time
                    if (isPlaceSent)
                        return new IntPtr(msg == WM_NCHITTEST ? HTCLIENT : 0);
                    isPlaceSent = true;
                    try
                    {
                        return Native.SendMessage(hwnd, msg, wParam, place);
                    }
                    finally
                    {
                        isPlaceSent = false;
                    }
                }
            }

            if (msg == WM_SIZING)
            {
                // WMSZ_LEFT, WMSZ_TOP, WMSZ_TOPLEFT, WMSZ_TOPRIGHT and WMSZ_BOTTOMLEFT move the window's top left corner
                int edge = wParam.ToInt32();
                isSmoothEdge = SmoothAllEdges || edge == 1 || edge == 3 || edge == 4 || edge == 5 || edge == 7;
            }
            else if (msg == WM_ENTERSIZEMOVE)
            {
                if (SmoothAllEdges)
                    SetFrameColor(hwnd);
            }
            else if (msg == WM_EXITSIZEMOVE)
            {
                bool wasSmoothEdge = isSmoothEdge;
                isSmoothEdge = false;
                // the inside is still one pixel taller than the window, see below
                if (wasSmoothEdge && SmoothAllEdges)
                    Native.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, Native.SetWindowPosFlags.SWP_FRAMECHANGED | Native.SetWindowPosFlags.SWP_NOMOVE | Native.SetWindowPosFlags.SWP_NOSIZE | Native.SetWindowPosFlags.SWP_NOZORDER | Native.SetWindowPosFlags.SWP_NOACTIVATE);
            }
            else if (msg == WM_NCCALCSIZE)
            {
                if (SmoothResize && (isSmoothEdge || IsSizedAlong) && wParam != IntPtr.Zero && WindowState == WindowState.Normal)
                {
                    // the new size starts right after a screen refresh, so the new frame has the most time to be ready
                    if (resizeTest != 1 && !IsSizedAlong)
                        Native.DwmFlush();
                    if (resizeTest == 2)
                        return IntPtr.Zero;

                    // known workaround: with a client area one pixel off the window, Windows shows the new size and the new frame together
                    Native.RECT client = (Native.RECT)Marshal.PtrToStructure(lParam, typeof(Native.RECT));
                    client.bottom += 1;
                    Marshal.StructureToPtr(client, lParam, false);
                    handled = true;
                    return new IntPtr(WVR_VALIDRECTS | WVR_REDRAW);
                }
            }
            else if (msg == WM_NCHITTEST)
            {
                int hit = EdgeHitTest(hwnd, lParam);
                if (hit != 0)
                {
                    handled = true;
                    return new IntPtr(hit);
                }
            }
            return IntPtr.Zero;
        }

        // Windows 11 fills a part that isn't drawn yet with the color of its title bars, which can be bright blue
        private void SetFrameColor(IntPtr hwnd)
        {
            Brush brush = TryFindResource("WindowBackground") as Brush ?? Background;
            Color color = brush is SolidColorBrush solid ? solid.Color : brush is GradientBrush gradient && gradient.GradientStops.Count > 0 ? gradient.GradientStops[0].Color : Colors.Black;
            int value = color.R | color.G << 8 | color.B << 16;
            Native.DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref value, sizeof(int));
        }

        // the top edge and the top right corner also resize where the caption buttons cover them
        private int EdgeHitTest(IntPtr hwnd, IntPtr lParam)
        {
            if (WindowState != WindowState.Normal || (ResizeMode != ResizeMode.CanResize && ResizeMode != ResizeMode.CanResizeWithGrip))
                return 0;

            Native.RECT rect = new Native.RECT();
            if (!Native.GetWindowRect(hwnd, ref rect))
                return 0;

            int x = unchecked((short)(lParam.ToInt64() & 0xFFFF));
            int y = unchecked((short)((lParam.ToInt64() >> 16) & 0xFFFF));
            int grip = (int)Math.Round(4 * winDpiScale.DpiScaleX);
            int corner = grip * 3;
            if (x < rect.left || x >= rect.right || y < rect.top || y >= rect.bottom)
                return 0;

            if (HasWideEdges)
            {
                int left = x - rect.left, right = rect.right - 1 - x, top = y - rect.top, bottom = rect.bottom - 1 - y;
                int nearest = Math.Min(Math.Min(left, right), Math.Min(top, bottom));
                // a scroll bar or a button at the edge keeps most of its size
                bool isGrip = nearest < (int)Math.Round(3 * winDpiScale.DpiScaleX) || nearest < (int)Math.Round(7 * winDpiScale.DpiScaleX) && !IsOnControl(new Point(x, y));
                if (isGrip)
                {
                    int reach = (int)Math.Round(16 * winDpiScale.DpiScaleX);
                    if (top < reach && nearest != bottom)
                        return left < reach ? HTTOPLEFT : right < reach ? HTTOPRIGHT : HTTOP;
                    if (bottom < reach)
                        return left < reach ? HTBOTTOMLEFT : right < reach ? HTBOTTOMRIGHT : HTBOTTOM;
                    return left == nearest ? HTLEFT : HTRIGHT;
                }
            }

            if (y < rect.top + grip)
                return (x >= rect.right - corner) ? HTTOPRIGHT : ((x < rect.left + corner) ? HTTOPLEFT : HTTOP);
            if (x >= rect.right - grip && y < rect.top + (int)Math.Round(CaptionAreaHeight * FrostyFontScale.Scale * winDpiScale.DpiScaleY))
                return (y < rect.top + corner) ? HTTOPRIGHT : HTRIGHT;
            return 0;
        }

        private bool IsOnControl(Point screen)
        {
            DependencyObject at = InputHitTest(PointFromScreen(screen)) as DependencyObject;
            while (at != null && at != this)
            {
                if (at is ScrollBar || at is ButtonBase || at is MenuItem || at is TextBoxBase || at is ComboBox || at is Slider)
                    return true;
                at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at);
            }
            return false;
        }

        public override void OnApplyTemplate()
        {
            // grab Dpi from the presentation source (just in case the initial OnDpiChanged is not called)
            PresentationSource presentationsource = PresentationSource.FromVisual(this);
            winDpiScale = new DpiScale(presentationsource.CompositionTarget.TransformToDevice.M11, presentationsource.CompositionTarget.TransformToDevice.M22);

            base.OnApplyTemplate();
            windowBorder = GetTemplateChild("WindowBorder") as Grid;

            if (windowBorder != null)
            {
                Binding b = new Binding("WindowState")
                {
                    Source = this,
                    Mode = BindingMode.OneWay,
                    Converter = new WindowStateToThicknessConverter(),
                    ConverterParameter = this
                };
                BindingOperations.SetBinding(windowBorder, Grid.MarginProperty, b);
            }
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            winDpiScale = newDpi;

            // make sure to have a fallback in case Dpi is set incorrectly
            if (winDpiScale.DpiScaleX < 1.0 || winDpiScale.DpiScaleY < 1.0)
                winDpiScale = new DpiScale(1.0, 1.0);

            if (windowBorder != null && WindowState == WindowState.Maximized)
            {
                Native.RECT windowRect = new Native.RECT();
                Native.GetWindowRect(new WindowInteropHelper(this).Handle, ref windowRect);

                Width = (windowRect.right - windowRect.left) * winDpiScale.DpiScaleX;
                Height = (windowRect.bottom - windowRect.top) * winDpiScale.DpiScaleX;

                WindowState = WindowState.Normal;
            }

            base.OnDpiChanged(oldDpi, newDpi);
        }

        private void FrostyWindow_Initialized(object sender, EventArgs e)
        {
            // [Fork] a window with a title bar of its own may not have these buttons
            Button minimizeButton = FindChild<Button>(this, "minimizeButton");
            Button maximizeButton = FindChild<Button>(this, "maximizeButton");
            if (minimizeButton != null && ResizeMode == ResizeMode.NoResize)
                minimizeButton.Visibility = Visibility.Collapsed;
            if (maximizeButton != null && (ResizeMode == ResizeMode.NoResize || ResizeMode == ResizeMode.CanMinimize))
                maximizeButton.Visibility = Visibility.Collapsed;

            if (WindowState == WindowState.Maximized)
                OnStateChanged(new EventArgs());
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            UpdateState();
        }

        private void UpdateState()
        {
            if (WindowState == WindowState.Maximized)
            {
                WindowChrome chrome = WindowChrome.GetWindowChrome(this);
                chrome.ResizeBorderThickness = new Thickness(0);

                Button restoreButton = FindChild<Button>(this, "restoreButton");
                Button maximizeButton = FindChild<Button>(this, "maximizeButton");

                if (maximizeButton != null) maximizeButton.Visibility = Visibility.Collapsed;
                if (restoreButton != null) restoreButton.Visibility = Visibility.Visible;
            }
            else if (WindowState == WindowState.Normal)
            {
                WindowChrome chrome = WindowChrome.GetWindowChrome(this);
                chrome.ResizeBorderThickness = new Thickness(2);

                Button restoreButton = FindChild<Button>(this, "restoreButton");
                Button maximizeButton = FindChild<Button>(this, "maximizeButton");

                if (maximizeButton != null) maximizeButton.Visibility = Visibility.Visible;
                if (restoreButton != null) restoreButton.Visibility = Visibility.Collapsed;
            }
        }

        private T FindChild<T>(DependencyObject parent, string childName) where T : DependencyObject
        {
            if (parent == null)
                return null;

            T foundChild = null;
            int childrenCount = VisualTreeHelper.GetChildrenCount(parent);

            for (int i = 0; i < childrenCount; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);

                if (!(child is T))
                {
                    foundChild = FindChild<T>(child, childName);
                    if (foundChild != null)
                        break;
                }
                else if (!string.IsNullOrEmpty(childName))
                {
                    if (child is FrameworkElement frameworkElement && frameworkElement.Name == childName)
                    {
                        foundChild = (T)child;
                        break;
                    }
                }
                else
                {
                    foundChild = (T)child;
                    break;
                }
            }

            return foundChild;
        }
    }
}
