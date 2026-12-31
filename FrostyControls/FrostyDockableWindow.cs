using System;
using System.Windows;
using System.Windows.Interop;

namespace Frosty.Controls
{
    public class FrostyDockableWindow : FrostyWindow
    {
        public DependencyObject WindowParent { get; set; }

        // [Fork] shows the theme-colored app logo in place of the window's icon
        public static readonly DependencyProperty ShowAppLogoProperty = DependencyProperty.Register("ShowAppLogo", typeof(bool), typeof(FrostyDockableWindow), new FrameworkPropertyMetadata(false));
        public bool ShowAppLogo
        {
            get { return (bool)GetValue(ShowAppLogoProperty); }
            set { SetValue(ShowAppLogoProperty, value); }
        }

        static FrostyDockableWindow()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostyDockableWindow), new FrameworkPropertyMetadata(typeof(FrostyDockableWindow)));
        }

        public FrostyDockableWindow()
        {
            FrostyThemeManager.UsePopupBar(this);
            Created?.Invoke(this);
        }

        // [Fork] lets the Editor's Unreal layout give a window its look before anything in it is made
        public static Action<FrostyDockableWindow> Created { get; set; }

        protected override double CaptionAreaHeight => 22;

        // [Fork] these windows have no maximize button, so a title bar double-click maximized them by accident
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(IgnoreTitleDoubleClick);
        }

        private static IntPtr IgnoreTitleDoubleClick(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_NCLBUTTONDBLCLK = 0x00A3;
            const int HTCAPTION = 2;
            if (msg == WM_NCLBUTTONDBLCLK && wParam.ToInt32() == HTCAPTION)
                handled = true;
            return IntPtr.Zero;
        }
    }
}
