using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.IO;
using Frosty.Core.Windows;
using FrostyEditor.Docking;
using FrostyEditor.Tours;
using FrostySdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Screen = System.Windows.Forms.Screen;

namespace FrostyEditor.Windows
{
    // [Fork] a few questions at the very first start. Every choice works at once and is an ordinary option as well
    public partial class SetupWindow : FrostyWindow
    {
        private const string DoneKey = "FirstSetupDone";
        private const int Welcome = 0, Layout = 1, Monitors = 2, Files = 3, Ready = 4;
        private static readonly string[] stepNames = { "Welcome", "Layout", "Monitors and windows", "Look and files", "Ready" };

        // there were no settings of the Editor on this PC before this start
        public static bool IsNewUser { get; set; }

        public static bool IsWanted => !Config.Get<bool>(DoneKey, false);

        private readonly MainWindow main;
        private int step;
        private bool isApart, startsTour;

        protected override double CaptionAreaHeight => 44;

        private bool IsUnreal => EditorOptionsData.GetLayout() == EditorOptionsData.UnrealLayout;

        private IEnumerable<int> Steps => IsUnreal ? new[] { Welcome, Layout, Monitors, Files, Ready } : new[] { Welcome, Layout, Files, Ready };

        public SetupWindow(MainWindow main)
        {
            this.main = main;
            Owner = main;
            InitializeComponent();

            loadedText.Text = ProfilesLibrary.DisplayName + " is loaded. This takes about a minute, and you can change all of it later in Options.";
            knowsButton.IsChecked = !IsNewUser;
            newButton.IsChecked = IsNewUser;
            projectPanel.Visibility = WineSupport.IsWine ? Visibility.Collapsed : Visibility.Visible;
            isApart = main.IsApart;
            ShowStep(Welcome);
            SourceInitialized += (s, e) => Place();
            Loaded += (s, e) => Place();
        }

        public static void Open(MainWindow main)
        {
            TourGuide.End();
            main.IsDimmed = true;
            SetupWindow setup = new SetupWindow(main);
            setup.ShowDialog();
            main.IsDimmed = false;
            Config.Add(MainWindow.TourNamesKey, setup.knowsButton.IsChecked == true);
            Notices.Remember(DoneKey, true);
            if (setup.startsTour)
                main.StartTours(setup.PickedTours.ToList());
            else
                App.NotificationManager.Show("Help > First Start Setup brings that window back");
        }

        // in the middle of the monitor the Editor is on
        private void Place()
        {
            Int32Rect area = DockScreen.AreaOf(DockScreen.GetBounds(main));
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            MaxWidth = area.Width / scale - 16;
            MaxHeight = area.Height / scale - 16;
            Int32Rect bounds = DockScreen.GetBounds(this);
            DockScreen.MoveTo(this, area.X + (area.Width - bounds.Width) / 2, area.Y + (area.Height - bounds.Height) / 2);
        }

        // windows that have just opened are on top of this one
        private void ComeForward()
        {
            Activate();
            DockScreen.BringToTop(this);
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => DockScreen.BringToTop(this)));
        }

        #region -- Steps --

        private void ShowStep(int value)
        {
            step = value;
            for (int i = 0; i < pages.Children.Count; i++)
                pages.Children[i].Visibility = i == step ? Visibility.Visible : Visibility.Collapsed;
            body.ScrollToTop();

            if (step == Layout)
                (IsUnreal ? unrealButton : originalButton).IsChecked = true;
            else if (step == Monitors)
                FillMonitors();
            else if (step == Files)
                FillFiles();
            else if (step == Ready)
                FillReady();
            RefreshFrame();
        }

        private void RefreshFrame()
        {
            List<int> steps = Steps.ToList();
            int at = steps.IndexOf(step);
            stepRow.Children.Clear();
            for (int i = 0; i < steps.Count; i++)
            {
                StackPanel item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(9, 0, 9, 0) };
                TextBlock name = new TextBlock { Text = stepNames[steps[i]], VerticalAlignment = VerticalAlignment.Center };
                string color = i < at ? "SuccessBrush" : i == at ? "HeaderFontBrush" : "SecondaryFontBrush";
                name.SetResourceReference(TextBlock.ForegroundProperty, color);
                if (i < at)
                {
                    FrostyLineIcon done = new FrostyLineIcon { Kind = "check", Width = 12, Height = 12, Margin = new Thickness(0, 0, 7, 0) };
                    done.SetResourceReference(FrostyLineIcon.ForegroundProperty, color);
                    item.Children.Add(done);
                }
                else
                {
                    TextBlock number = new TextBlock { Text = (i + 1).ToString(), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                    number.SetResourceReference(TextBlock.ForegroundProperty, color);
                    item.Children.Add(number);
                }
                item.Children.Add(name);
                stepRow.Children.Add(item);
            }

            bool isSkipping = step == Welcome && skipBox.IsChecked == true, isLast = step == Ready;
            backButton.Visibility = step == Welcome ? Visibility.Hidden : Visibility.Visible;
            restButton.Visibility = isLast || isSkipping ? Visibility.Collapsed : Visibility.Visible;
            nextButton.Content = isSkipping ? "Go to the Editor" : isLast ? "Open the Editor" : "Next";
            restButton.Content = "Skip the Rest";
            if (isLast && PickedTours.Any())
            {
                nextButton.Content = PickedTours.Count() == 1 ? "Start the Tour" : "Start the Tours";
                restButton.Content = "No Tour, Open the Editor";
                restButton.Visibility = Visibility.Visible;
            }
        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            List<int> steps = Steps.ToList();
            int next = steps.IndexOf(step) + 1;
            if (next == steps.Count || (step == Welcome && skipBox.IsChecked == true))
            {
                startsTour = next == steps.Count && PickedTours.Any();
                Close();
                return;
            }
            ShowStep(steps[next]);
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            List<int> steps = Steps.ToList();
            ShowStep(steps[Math.Max(0, steps.IndexOf(step) - 1)]);
        }

        private void End_Click(object sender, RoutedEventArgs e) => Close();

        private void Know_Click(object sender, RoutedEventArgs e)
        {
            skipBox.IsChecked = false;
            RefreshFrame();
        }

        private void Skip_Click(object sender, RoutedEventArgs e) => RefreshFrame();

        #endregion

        #region -- Layout --

        public static string ThemeOf(bool unreal) => EditorOptionsData.GetThemeOf(unreal ? EditorOptionsData.UnrealLayout : EditorOptionsData.OriginalLayout);

        private void Layout_Click(object sender, RoutedEventArgs e)
        {
            bool wasUnreal = IsUnreal;
            main.SetLayout(unrealButton.IsChecked == true ? EditorOptionsData.UnrealLayout : EditorOptionsData.OriginalLayout);
            // with more than one monitor the panels start in windows of their own
            if (IsUnreal && !wasUnreal)
            {
                isApart = main.IsApart || DockScreen.UsedBy(main).Count > 1;
                main.SetApart(isApart, false);
            }
            RefreshFrame();
            ComeForward();
        }

        #endregion

        #region -- Monitors and windows --

        private void FillMonitors()
        {
            int count = DockScreen.Screens.Count;
            monitorText.Text = count > 1 ? "Windows says you have " + count + " monitors. Click one to leave it free for something else." : "Windows says you have one monitor.";
            apartText.Text = count > 1 ? "They spread over the monitors you picked. Drag them anywhere, they click together." : "Drag them anywhere, they click together. Makes the most sense with two or more monitors.";
            oneButton.IsChecked = !isApart;
            apartButton.IsChecked = isApart;
            DrawMonitors();
        }

        private void DrawMonitors()
        {
            desk.Children.Clear();
            // numbered as in the menu for a panel
            List<Screen> reachable = DockScreen.Reachable, screens = reachable.Concat(DockScreen.Screens.Where(screen => !reachable.Contains(screen))).ToList();
            int left = screens.Min(screen => screen.Bounds.Left), top = screens.Min(screen => screen.Bounds.Top);
            int right = screens.Max(screen => screen.Bounds.Right), bottom = screens.Max(screen => screen.Bounds.Bottom);
            double scale = Math.Min(980.0 / (right - left), 238.0 / (bottom - top));
            desk.Width = (right - left) * scale;
            desk.Height = (bottom - top) * scale;

            List<Screen> used = DockScreen.UsedBy(main);
            List<KeyValuePair<string, Int32Rect>> windows = main.GetWindowPlan(isApart).ToList();
            string empty = ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition ? "Free for the Scenery Editor or an asset" : "Free for an asset";
            for (int i = 0; i < screens.Count; i++)
            {
                Screen screen = screens[i];
                bool isMain = screen.Equals(used[0]), isLost = !isMain && !reachable.Contains(screen), isSmall = screen.Bounds.Height * scale < 80;
                ToggleButton monitor = new ToggleButton
                {
                    Style = (Style)FindResource("Monitor"),
                    IsChecked = used.Contains(screen),
                    Tag = isLost ? "The mouse can't get here" : !used.Contains(screen) ? "Left free" : windows.Any(window => screen.Bounds.Contains(window.Value.X + window.Value.Width / 2, window.Value.Y + window.Value.Height / 2)) ? null : empty,
                    IsHitTestVisible = !isMain && !isLost,
                    Focusable = !isMain && !isLost,
                    ToolTip = used.Contains(screen) ? "Leave this monitor free" : "Use this monitor",
                    // the number is in the top left corner
                    Padding = isSmall ? new Thickness(4, 18, 4, 3) : new Thickness(8),
                    FontSize = isSmall ? 11 : FontSize
                };
                monitor.Click += (s, e) =>
                {
                    DockScreen.SetFree(screen, monitor.IsChecked != true);
                    main.SetApart(isApart, true);
                    DrawMonitors();
                    ComeForward();
                };
                PutOnDesk(monitor, new Int32Rect(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height), left, top, scale, 0);
            }

            foreach (KeyValuePair<string, Int32Rect> window in windows)
            {
                Border part = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2), IsHitTestVisible = false };
                part.SetResourceReference(Border.BackgroundProperty, "SurfaceAltBrush");
                part.SetResourceReference(Border.BorderBrushProperty, "ControlBorderHoverBrush");
                if (window.Value.Width * scale > 54 && window.Value.Height * scale > 17)
                    part.Child = new TextBlock { Text = window.Key, FontSize = 11, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                PutOnDesk(part, window.Value, left, top, scale, 1);
            }

            for (int i = 0; i < screens.Count && screens.Count > 1; i++)
            {
                Border badge = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), IsHitTestVisible = false, Child = new TextBlock { Text = (i + 1).ToString(), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                badge.SetResourceReference(Border.BackgroundProperty, "WindowBackground");
                Canvas.SetLeft(badge, (screens[i].Bounds.Left - left) * scale + 5);
                Canvas.SetTop(badge, (screens[i].Bounds.Top - top) * scale + 5);
                desk.Children.Add(badge);
            }
        }

        private void PutOnDesk(FrameworkElement element, Int32Rect place, int left, int top, double scale, double inset)
        {
            element.Width = Math.Max(1, place.Width * scale - inset * 2);
            element.Height = Math.Max(1, place.Height * scale - inset * 2);
            Canvas.SetLeft(element, (place.X - left) * scale + inset);
            Canvas.SetTop(element, (place.Y - top) * scale + inset);
            desk.Children.Add(element);
        }

        private void Windows_Click(object sender, RoutedEventArgs e)
        {
            isApart = apartButton.IsChecked == true;
            main.SetApart(isApart, true);
            DrawMonitors();
            ComeForward();
        }

        #endregion

        #region -- Look and files --

        private void FillFiles()
        {
            themeText.Text = IsUnreal ? "The Unreal layout keeps its own theme. The Scenery Editor keeps its own dark look." : "The same themes as in the Mod Manager. The Scenery Editor keeps its own dark look.";
            string picked = ThemeOf(IsUnreal);
            themeList.Items.Clear();
            for (int i = 0; i < FrostyThemeManager.ThemeNames.Length; i++)
            {
                string name = FrostyThemeManager.ThemeNames[i];
                ResourceDictionary colors = LayoutPicture.GetColors(name);
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
                StackPanel dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 3, 3) };
                foreach (string key in new[] { "ControlBackground", "AccentBrush" })
                    dots.Children.Add(new Border { Width = 9, Height = 8, CornerRadius = new CornerRadius(2), Margin = new Thickness(2, 0, 0, 0), Background = (Brush)colors[key] });
                row.Children.Add(new Border { Width = 32, Height = 24, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), BorderBrush = (Brush)colors["ControlBorderBrush"], Background = (Brush)colors["WindowBackground"], Child = dots });
                row.Children.Add(new TextBlock { Text = FrostyThemeManager.ThemeDisplayNames[i], Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });

                RadioButton theme = new RadioButton { Style = (Style)FindResource("Card"), GroupName = "theme", Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(4), Content = row, IsChecked = name == picked };
                theme.Click += (s, e) => EditorOptionsData.SetTheme(name);
                themeList.Items.Add(theme);
            }

            shareBox.IsChecked = Config.Get<bool>(SharedConfig.ShareKey, true);
            autosaveBox.IsChecked = Config.Get<bool>("AutosaveEnabled", true);
            autosaveTitle.Text = "Autosave every " + Config.Get<int>("AutosavePeriod", 5) + " minutes";
            autosaveText.Text = "Keeps the last " + Config.Get<int>("AutosaveMaxCount", 10) + " in the Autosave folder.";
            projectBox.IsChecked = EditorOptionsData.OpensProjects();
            FillCacheFolder();
        }

        private void FillCacheFolder()
        {
            string folder = Config.Get<string>("SharedCacheFolder", "");
            cacheBox.IsChecked = folder != "";
            cacheText.Text = folder != "" ? folder + ", from the next start on." : "Then a new version of Frosty can use them too, and a game's first start is only slow once.";
        }

        private void Files_Click(object sender, RoutedEventArgs e)
        {
            bool isOn = ((CheckBox)sender).IsChecked == true;
            if (sender == shareBox)
            {
                Config.Add(SharedConfig.ShareKey, isOn);
                Config.Save();
                SharedConfig.Refresh(true);
            }
            else if (sender == autosaveBox)
                main.SetAutosave(isOn);
            else if (sender == cacheBox)
            {
                FrostyOpenFolderDialog dialog = new FrostyOpenFolderDialog("Pick a folder for the caches", "SharedCache");
                Config.Add("SharedCacheFolder", isOn && dialog.ShowDialog() ? dialog.SelectedPath : "");
                Config.Save();
                FillCacheFolder();
            }
            else
            {
                EditorOptionsData.SetOpensProjects(isOn);
                projectBox.IsChecked = EditorOptionsData.OpensProjects();
            }
        }

        #endregion

        #region -- Ready --

        private const string ContentDrawer = "Ctrl+Space";
        private const string Drawer = "Takes you to the Content Browser's search. The button at the bottom left hides the browser and brings it back";

        private static readonly string[,] moved =
        {
            { "Data Explorer", "Content Browser, along the bottom, as tiles or as a list" },
            { "Properties", "Details" },
            { "Variations, Mesh and Scene tabs", "Variations, Parts and Preview Scene" },
            { "Log, Bookmarks, Bundles, References", "Panels next to the Content Browser" },
            { "View > Scenery Editor, Bundle Editor", "Buttons in the toolbar" },
            { "File > Export to Mod", "A button next to Launch" },
            { "New", "Drag a panel by its tab to any place, or out of the window. Layout at the bottom right has ready-made arrangements" },
            { ContentDrawer, Drawer },
            { "Options > Interface > Theme", "The Themes menu at the top, also to go back to the Original layout" }
        };

        private static readonly string[,] basics =
        {
            { "Content Browser", "Find any mesh, texture, sound or text of the game, and double-click to open it" },
            { ContentDrawer, Drawer },
            { "Middle of the window", "What you opened: meshes in 3D, textures as a picture, sounds with their tracks" },
            { "Details", "Change the values of what you opened" },
            { "Panels", "Drag one by its tab to any place. Layout at the bottom right has ready-made arrangements" },
            { "Launch", "Start the game with your project to test it" },
            { "Export to Mod", "Turn your project into a mod for the Mod Manager" }
        };

        private void FillReady()
        {
            bool knows = knowsButton.IsChecked == true;
            readyTitle.Text = !IsUnreal && knows ? "You're ready" : knows ? "Where things went" : "What you'll use most";
            readyText.Text = !IsUnreal && knows ? "Nothing has moved. You can try the other layout any time in the Themes menu at the top." : knows ? "The same functions, some in new places." : "A few parts to start with, the rest can wait.";

            string[,] rows = !IsUnreal && knows ? new string[0, 2] : knows ? moved : basics;
            readyTable.Children.Clear();
            readyTable.RowDefinitions.Clear();
            readyTable.ColumnDefinitions.Clear();
            readyTable.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            readyTable.ColumnDefinitions.Add(new ColumnDefinition());
            int row = 0;
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                string place = rows[i, 0], text = rows[i, 1];
                if (!IsUnreal && (place == ContentDrawer || place == "Panels"))
                    continue;
                if (!IsUnreal)
                    place = place.Replace("Content Browser", "Data Explorer").Replace("Details", "Properties").Replace("Export to Mod", "File > Export to Mod");
                if (ProfilesLibrary.DataVersion != (int)ProfileVersion.DragonAgeInquisition)
                    place = place.Replace("View > Scenery Editor, Bundle Editor", "View > Bundle Editor");
                readyTable.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Border line = new Border { BorderThickness = new Thickness(0, 0, 0, 1) };
                line.SetResourceReference(Border.BorderBrushProperty, "SurfaceAltBrush");
                Grid.SetRow(line, row);
                Grid.SetColumnSpan(line, 2);
                TextBlock before = new TextBlock { Text = place, Margin = new Thickness(0, 8, 34, 8) };
                before.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryFontBrush");
                Grid.SetRow(before, row);
                TextBlock now = new TextBlock { Text = text, Margin = new Thickness(0, 8, 0, 8), TextWrapping = TextWrapping.Wrap };
                Grid.SetRow(now, row++);
                Grid.SetColumn(now, 1);
                readyTable.Children.Add(line);
                readyTable.Children.Add(before);
                readyTable.Children.Add(now);
            }

            if (tourList.Children.Count > 0 && toursFor == IsUnreal && toursKnow == knows)
                return;
            toursFor = IsUnreal;
            toursKnow = knows;
            tourList.Children.Clear();
            foreach (Tour tour in main.GetTours())
            {
                StackPanel text = new StackPanel { Margin = new Thickness(3, 0, 0, 0) };
                StackPanel head = new StackPanel { Orientation = Orientation.Horizontal };
                head.Children.Add(new TextBlock { Text = tour.Title, Style = (Style)FindResource("CardTitle"), FontSize = 13 });
                head.Children.Add(new TextBlock { Text = tour.Stops.Count + " stops", Style = (Style)FindResource("Small"), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
                text.Children.Add(head);
                text.Children.Add(new TextBlock { Text = tour.About, Style = (Style)FindResource("Small") });
                // nothing has moved for someone who stays with the layout they know
                CheckBox box = new CheckBox { Content = text, Tag = tour.Id, IsChecked = tour.Id == MainWindow.EditorTourId && (IsUnreal || !knows), Margin = new Thickness(0, 0, 0, 13) };
                box.Click += (s, e) => RefreshFrame();
                tourList.Children.Add(box);
            }
        }

        private bool toursFor, toursKnow;

        private IEnumerable<string> PickedTours => tourList.Children.OfType<CheckBox>().Where(box => box.IsChecked == true).Select(box => (string)box.Tag);

        #endregion
    }
}
