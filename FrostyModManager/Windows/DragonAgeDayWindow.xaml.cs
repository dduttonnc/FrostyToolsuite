using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Navigation;
using Frosty.Controls;
using Frosty.Core;

namespace FrostyModManager.Windows
{
    // [DAI fix] greeting shown at startup on Dragon Age Day, December 4
    public partial class DragonAgeDayWindow : Window
    {
        private const string HiddenYearKey = "DragonAgeDaySplashHiddenYear";

        public DragonAgeDayWindow()
        {
            InitializeComponent();
        }

        public static bool ShouldShow()
        {
            if (!FrostyThemeManager.IsDragonAgeDay || App.LaunchGameImmediately)
                return false;

            // the test argument shows it even after 'Don't show this again today'
            return FrostyThemeManager.IsDragonAgeDayTest || Config.Get<string>(HiddenYearKey, "") != DateTime.Now.Year.ToString();
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            if (hideCheckBox.IsChecked == true)
            {
                Config.Add(HiddenYearKey, DateTime.Now.Year.ToString());
                Config.Save();
            }
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            try
            {
                Process.Start(e.Uri.AbsoluteUri);
            }
            catch (Exception)
            {
                // no browser set up
            }
            e.Handled = true;
        }
    }
}
