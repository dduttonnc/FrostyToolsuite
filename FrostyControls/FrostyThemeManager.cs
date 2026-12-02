using System;
using System.Windows;

namespace Frosty.Controls
{
    public static class FrostyThemeManager
    {
        public const string DefaultTheme = "Dark";
        public static readonly string[] ThemeNames = { "Dark", "Light", "Frosty", "DarkFrosty", "Original", "DragonAge1", "DragonAge2", "DragonAge3", "DragonAge4" };
        public static readonly string[] ThemeDisplayNames = { "Dark", "Light", "Frosty", "Dark Frosty", "Original", "Dragon Age 1", "Dragon Age 2", "Dragon Age 3", "Dragon Age 4" };

        // [DAI fix] themes offered for Dragon Age Day, December 4
        public static readonly string[] DragonAgeDayThemes = { "DragonAge1", "DragonAge2", "DragonAge3", "DragonAge4" };
        public const string DragonAgeDayArgument = "-dragonageday";

        // the launch argument acts as if it were Dragon Age Day, for testing
        public static bool IsDragonAgeDayTest => Array.IndexOf(Environment.GetCommandLineArgs(), DragonAgeDayArgument) >= 0;

        public static bool IsDragonAgeDay
        {
            get
            {
                DateTime today = DateTime.Now;
                return (today.Month == 12 && today.Day == 4) || IsDragonAgeDayTest;
            }
        }

        public static string CurrentTheme { get; private set; } = DefaultTheme;

        public static event EventHandler ThemeChanged;

        private static ResourceDictionary appliedTheme;

        // Added last so its keys win over the defaults merged into Generic.xaml; DynamicResource users update live.
        public static void Apply(string themeName)
        {
            Application app = Application.Current;
            if (app == null)
                return;

            if (Array.IndexOf(ThemeNames, themeName) < 0)
                themeName = DefaultTheme;

            if (appliedTheme != null && themeName == CurrentTheme)
                return;

            ResourceDictionary theme = new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/FrostyControls;component/Themes/Colors/" + themeName + ".xaml", UriKind.Absolute)
            };

            if (appliedTheme != null)
                app.Resources.MergedDictionaries.Remove(appliedTheme);
            app.Resources.MergedDictionaries.Add(theme);

            appliedTheme = theme;
            CurrentTheme = themeName;
            FrostyIconTint.Refresh();
            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }
    }
}
