using System.Windows;

namespace Frosty.Controls
{
    public class FrostyDockableWindow : FrostyWindow
    {
        public DependencyObject WindowParent { get; set; }

        // [DAI fix] shows the theme-colored app logo in place of the window's icon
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
        }

        protected override double CaptionAreaHeight => 22;
    }
}
