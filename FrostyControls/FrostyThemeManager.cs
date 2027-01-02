using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Frosty.Controls
{
    public static class FrostyThemeManager
    {
        public const string DefaultTheme = "Dark";
        public static readonly string[] ThemeNames = { "Dark", "Light", "Frosty", "DarkFrosty", "Original", "Workbench", "Unreal", "DragonAge1", "DragonAge2", "DragonAge3", "DragonAge4" };
        public static readonly string[] ThemeDisplayNames = { "Dark", "Light", "Frosty", "Dark Frosty", "Original", "Workbench", "Unreal", "Dragon Age 1", "Dragon Age 2", "Dragon Age 3", "Dragon Age 4" };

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
        private static string lookTheme;
        private static ResourceDictionary lookControls;
        private static ResourceDictionary gammaColors;
        private static bool changingTogether;

        public static bool HasLook => lookControls != null;

        // [Fork] 1 shows a theme's own colors. Higher makes dark colors lighter and lower makes them darker, like the gamma of a monitor
        public const double MinGamma = 0.7;
        public const double MaxGamma = 1.5;
        public static double Gamma { get; private set; } = 1;

        public static void SetGamma(double gamma)
        {
            if (gamma == Gamma)
                return;

            Gamma = gamma;
            if (appliedTheme == null)
                return;

            ChangeTogether(() =>
            {
                AddGamma();
                FrostyIconSet.Refresh();
            });
            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }

        // the changed colors are a list of their own on top of the theme. At 1 there is none
        private static void AddGamma()
        {
            ResourceDictionary resources = Application.Current.Resources;
            if (gammaColors != null)
                resources.MergedDictionaries.Remove(gammaColors);
            gammaColors = null;
            if (Gamma == 1)
                return;

            ResourceDictionary colors = new ResourceDictionary();
            foreach (ResourceDictionary source in new[] { appliedTheme, lookControls })
            {
                foreach (string key in source?.Keys.OfType<string>() ?? Enumerable.Empty<string>())
                {
                    object value = source[key];
                    if (value is Color || value is SolidColorBrush || value is GradientBrush)
                        colors[key] = WithGamma(value);
                }
            }
            resources.MergedDictionaries.Add(colors);
            gammaColors = colors;
        }

        private static object WithGamma(object value)
        {
            if (Gamma == 1)
                return value;

            byte Channel(byte channel) => (byte)Math.Round(255 * Math.Pow(channel / 255.0, 1 / Gamma));
            Color Changed(Color color) => Color.FromArgb(color.A, Channel(color.R), Channel(color.G), Channel(color.B));

            if (value is Color plain)
                return Changed(plain);

            Brush brush = (value as Brush)?.Clone();
            if (brush is SolidColorBrush solid)
                solid.Color = Changed(solid.Color);
            else if (brush is GradientBrush gradient)
            {
                foreach (GradientStop stop in gradient.GradientStops)
                    stop.Color = Changed(stop.Color);
            }
            else
                return value;

            brush.Freeze();
            return brush;
        }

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

        // [Fork] a layout with its own control styles, which also locks the theme. null takes both away again
        public static void SetLook(string themeName, ResourceDictionary controls)
        {
            Application app = Application.Current;
            if (app == null)
                return;

            ChangeTogether(() =>
            {
                if (lookControls != null)
                    app.Resources.MergedDictionaries.Remove(lookControls);
                lookControls = null;
                lookTheme = themeName;
                if (themeName != null)
                    Apply(themeName);
                if (controls != null)
                {
                    app.Resources.MergedDictionaries.Add(controls);
                    ReadAllCopies(app.Resources, new HashSet<object>(controls.Keys.OfType<string>()));
                }
                lookControls = controls;
                AddGamma();
                FrostyIconSet.Refresh();
            });
        }

        // [Fork] a window that calls this before InitializeComponent keeps the usual controls
        public static void KeepUsualControls(FrameworkElement window)
        {
            if (lookControls == null)
                return;

            foreach (object key in lookControls.Keys)
            {
                object value = FindUsual(Application.Current.Resources, key);
                if (value != null)
                    window.Resources[key] = WithGamma(value);
            }
        }

        // [Fork] the Original look's buttons have the same gray as its bars, so they need a darker bar in pop-ups to be seen
        public static void UsePopupBar(FrameworkElement window)
        {
            if (lookControls?["PopupBarBrush"] is object bar)
                window.Resources["SurfaceAltBrush"] = WithGamma(bar);
        }

        private static object FindUsual(ResourceDictionary resources, object key)
        {
            for (int i = resources.MergedDictionaries.Count - 1; i >= 0; i--)
            {
                ResourceDictionary merged = resources.MergedDictionaries[i];
                if (merged != lookControls && merged != gammaColors && merged.Contains(key))
                    return merged[key];
            }
            return null;
        }

        // [Fork] as long as a dictionary below the theme has an unread copy of a color, WPF adds every use of it to one list and searches that list each time
        private static void ReadAllCopies(ResourceDictionary dictionary, HashSet<object> colors)
        {
            foreach (object key in dictionary.Keys)
            {
                if (colors.Contains(key))
                    GC.KeepAlive(dictionary[key]);
            }
            foreach (ResourceDictionary merged in dictionary.MergedDictionaries)
                ReadAllCopies(merged, colors);
        }

        // Added last so its keys win over the defaults merged into Generic.xaml; DynamicResource users update live.
        public static void Apply(string themeName)
        {
            Application app = Application.Current;
            if (app == null)
                return;

            themeName = lookTheme ?? themeName;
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
                ReadAllCopies(app.Resources, new HashSet<object>(theme.Keys.Cast<object>()));

                appliedTheme = theme;
                CurrentTheme = themeName;
                AddGamma();
                FrostyIconSet.Refresh();
            });
            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }
    }
}
