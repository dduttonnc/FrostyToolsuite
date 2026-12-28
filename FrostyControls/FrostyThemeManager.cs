using System;
using System.Windows;

namespace Frosty.Controls
{
    public static class FrostyThemeManager
    {
        public const string DefaultTheme = "Dark";
        public static readonly string[] ThemeNames = { "Dark", "Light", "Frosty", "DarkFrosty", "Original", "DragonAge1", "DragonAge2", "DragonAge3", "DragonAge4" };
        public static readonly string[] ThemeDisplayNames = { "Dark", "Light", "Frosty", "Dark Frosty", "Original", "Dragon Age 1", "Dragon Age 2", "Dragon Age 3", "Dragon Age 4" };

        // [Fork] themes offered for Dragon Age Day, December 4
        public static readonly string[] DragonAgeDayThemes = { "DragonAge1", "DragonAge2", "DragonAge3", "DragonAge4" };
        public const string DragonAgeDayDefaultTheme = "DragonAge4";
        public const string DragonAgeDayArgument = "-dragonageday";

        // day of December, 0 in other months. For testing, -dragonageday acts as December 4 and -dragonageday1 to -dragonageday3 as those days
        private static int DecemberDay
        {
            get
            {
                foreach (string arg in Environment.GetCommandLineArgs())
                {
                    if (arg == DragonAgeDayArgument)
                        return 4;
                    if (arg.Length == DragonAgeDayArgument.Length + 1 && arg.StartsWith(DragonAgeDayArgument) && arg[arg.Length - 1] >= '1' && arg[arg.Length - 1] <= '4')
                        return arg[arg.Length - 1] - '0';
                }

                DateTime today = DateTime.Now;
                return (today.Month == 12) ? today.Day : 0;
            }
        }

        // the event runs from December 1 to Dragon Age Day
        public static bool IsDragonAgeDayEvent => DecemberDay >= 1 && DecemberDay <= 4;
        public static int DaysToDragonAgeDay => 4 - DecemberDay;

        public static string CurrentTheme { get; private set; } = DefaultTheme;

        public static event EventHandler ThemeChanged;

        private static ResourceDictionary appliedTheme;
        private static bool changingTogether;

        // [Fork] each change to the application's resources goes through every element of every window, so a switch makes them all at once
        public static void ChangeTogether(Action change)
        {
            ResourceDictionary resources = Application.Current?.Resources;
            if (resources == null || changingTogether)
            {
                change();
                return;
            }

            changingTogether = true;
            resources.BeginInit();
            try
            {
                change();
            }
            finally
            {
                changingTogether = false;
                resources.EndInit();
            }
        }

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

            ChangeTogether(() =>
            {
                if (appliedTheme != null)
                    app.Resources.MergedDictionaries.Remove(appliedTheme);
                app.Resources.MergedDictionaries.Add(theme);

                appliedTheme = theme;
                CurrentTheme = themeName;
                FrostyIconSet.Refresh();
            });
            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }
    }
}
