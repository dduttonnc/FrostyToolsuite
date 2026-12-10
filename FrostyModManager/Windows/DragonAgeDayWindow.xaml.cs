using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Navigation;
using System.Windows.Shapes;
using Frosty.Controls;
using Frosty.Core;

namespace FrostyModManager.Windows
{
    // [DAI fix] countdown to Dragon Age Day, shown at startup from December 1 to 4
    public partial class DragonAgeDayWindow : Window
    {
        // the 'Dragon Age Day Window' option
        private const string ShowKey = "DragonAgeDaySplash";

        private const string ThemeKey = "DragonAgeDayTheme";
        private const string ThemeOff = "Off";

        private readonly int daysToGo = FrostyThemeManager.DaysToDragonAgeDay;
        private readonly string dayTheme;

        public DragonAgeDayWindow()
        {
            InitializeComponent();

            // the box shows the option as it is; unticking goes back to the theme picked before, or the default
            string saved = Config.Get<string>(ThemeKey, FrostyThemeManager.DragonAgeDayDefaultTheme);
            dayTheme = (saved == ThemeOff) ? FrostyThemeManager.DragonAgeDayDefaultTheme : saved;
            themeOffCheckBox.IsChecked = saved == ThemeOff;

            if (daysToGo > 0)
            {
                countText.Text = daysToGo.ToString();
                countLabel.Text = (daysToGo == 1) ? "D A Y   T O   G O" : "D A Y S   T O   G O";
            }
            else
            {
                titleText.Text = "Happy Dragon Age Day!";
                countLabel.Text = "I T ' S   T O D A Y";
                countText.Visibility = Visibility.Collapsed;
                dragonMark.Visibility = Visibility.Visible;
            }
        }

        public static bool ShouldShow()
        {
            return FrostyThemeManager.IsDragonAgeDayEvent && !App.LaunchGameImmediately && Config.Get<bool>(ShowKey, true);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (daysToGo == 0)
                StartCelebration();
        }

        // December 4 only: the dragon appears, the ring turns, the glow pulses and embers rise
        private void StartCelebration()
        {
            TimeSpan appear = TimeSpan.FromSeconds(0.9);
            DoubleAnimation grow = new DoubleAnimation(0.6, 1, appear) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 } };
            dragonScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            dragonScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            dragonMark.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, appear));

            ringRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(14)) { RepeatBehavior = RepeatBehavior.Forever });
            glow.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 0.55, TimeSpan.FromSeconds(1.8)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });

            Color[] colors =
            {
                Color.FromRgb(0xD4, 0x20, 0x2F), Color.FromRgb(0xF0, 0xB9, 0x5A), Color.FromRgb(0x3F, 0xE0, 0x70),
                Color.FromRgb(0x3F, 0xE0, 0xC5), Color.FromRgb(0xA9, 0x74, 0xFF),
            };
            Random random = new Random();
            for (int i = 0; i < 30; i++)
            {
                double size = 3 + random.NextDouble() * 4;
                Ellipse ember = new Ellipse { Width = size, Height = size, Fill = new SolidColorBrush(colors[i % colors.Length]), Opacity = 0 };
                Canvas.SetLeft(ember, 20 + random.NextDouble() * 720);
                Canvas.SetTop(ember, 500);
                emberCanvas.Children.Add(ember);

                TimeSpan begin = TimeSpan.FromSeconds(random.NextDouble() * 6);
                TimeSpan rise = TimeSpan.FromSeconds(4 + random.NextDouble() * 4);
                ember.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(500, 60 + random.NextDouble() * 220, rise) { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever });

                DoubleAnimationUsingKeyFrames fade = new DoubleAnimationUsingKeyFrames { Duration = rise, BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever };
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromPercent(0.2)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                ember.BeginAnimation(OpacityProperty, fade);
            }
        }

        private void ThemeOffCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded)
                return;

            Config.Add(ThemeKey, themeOffCheckBox.IsChecked == true ? ThemeOff : dayTheme);
            Config.Save();
            Frosty.Core.Windows.ModManagerOptionsData.ApplyTheme();
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            if (hideCheckBox.IsChecked == true)
            {
                Config.Add(ShowKey, false);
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
