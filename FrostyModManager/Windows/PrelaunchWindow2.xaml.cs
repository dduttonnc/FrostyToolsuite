using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.IO;
using FrostySdk;
using Microsoft.Win32;
using Frosty.Controls;
using Frosty.Core;
using System.Linq;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using Frosty.Core.Windows;
using Frosty.ModSupport;
using Newtonsoft.Json.Linq;

namespace FrostyModManager.Windows
{
    /// <summary>
    /// Interaction logic for PrelaunchWindow2.xaml
    /// </summary>
    public partial class PrelaunchWindow2
    {
        private ObservableCollection<FrostyConfiguration> configurations = new ObservableCollection<FrostyConfiguration>();
        private FrostyConfiguration defaultConfiguration;
        private static readonly string[] profileSorts = { "AToZ", "ZToA", "Added", "Manual" };
        private bool simpleView;
        private bool restarting;
        private readonly ItemsPanelTemplate rowPanel;

        public PrelaunchWindow2()
        {
            FrostyThemeManager.KeepUsualControls(this);
            InitializeComponent();

            // the Launching window shows its progress on this window's taskbar button
            TaskbarProgress.For(this);

            rowPanel = ConfigurationListView.ItemsPanel;
            SetUpCategories();
            layout = ReadLayout();
            ShowLayout();
            ApplyView(!Frosty.Core.Windows.ModManagerOptionsData.IsDetailedProfileView());

            // no maximize button; a title bar double-click would maximize past the screen edges
            StateChanged += (s, e) =>
            {
                if (WindowState == WindowState.Maximized)
                    WindowState = WindowState.Normal;
            };
        }

        // [Fork] Load Profile View option: Simple brings back the old icon grid
        private void ApplyView(bool simple)
        {
            simpleView = simple;
            ApplyLayoutTemplates();
            rowPatchComboBox = null;
            UpdateViewToggles();

            // each view has its own size, in each layout
            Width = layoutWidths[layout] * SizeScale;
            Height = (simple ? layoutSimpleHeights[layout] : layoutDetailedHeights[layout]) * SizeScale;
            RestoreSize();
        }

        // [Fork] View dropdown: the same setting as Load Profile View in Options
        private void ViewComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            bool simple = ViewComboBox.SelectedIndex == 1;
            if (simple == simpleView)
                return;

            SaveSize();
            ApplyView(simple);
            UpdateGameInfo();

            Config.Add("ProfileView", simple ? "Simple" : "Detailed");
            Config.Save();
        }

        // icons alone don't say which game it is, so the simple view names it at the top as before
        private void UpdateGameInfo()
        {
            FrostyConfiguration selected = ConfigurationListView.SelectedItem as FrostyConfiguration;
            FrostyConfiguration configuration = (simpleView && layout == OriginalLayout) ? selected : null;
            ProfileNameTextBlock.Text = configuration?.ListName;
            ProfilePathTextBlock.Text = configuration?.Location;
            GameInfoStackPanel.Visibility = (configuration != null) ? Visibility.Visible : Visibility.Collapsed;
            SelectGameTextBlock.Visibility = (configuration != null) ? Visibility.Collapsed : Visibility.Visible;
            FillPatchComboBox(SimplePatchComboBox, configuration);
            FillShadowPanel(SimpleShadowPanel, configuration);
            FillEarlyLoaderPanel(SimpleEarlyLoaderPanel, configuration);
            FillDepthRepairPanel(SimpleDepthRepairPanel, configuration);
            FillSteamRestartPanel(SimpleSteamRestartPanel, configuration);
            FillSteamFirstPanel(SimpleSteamFirstPanel, configuration);
            UpdateLayoutGameInfo(selected);
            ScheduleMinSize();
        }

        // [Fork] the window is resizable and keeps its size between sessions (one size per view), like the Options window
        private Size openedSize;
        private string SizeKey => (layout == OriginalLayout ? "ProfileWindow" : "ProfileWindow" + layoutNames[layout]) + (simpleView ? "Simple" : "");

        // [Fork] sizes are saved as they are at 100% Font Size; the window is scaled as it loads, so only a loaded one scales here
        private double SizeScale => IsLoaded ? FrostyFontScale.Scale : 1.0;

        private void RestoreSize()
        {
            Rect workArea = SystemParameters.WorkArea;
            double scale = SizeScale;
            int width = Config.Get<int>(SizeKey + "Width", 0);
            int height = Config.Get<int>(SizeKey + "Height", 0);

            if (width > 0)
                Width = Math.Max(MinWidth, Math.Min(width * scale, workArea.Width));
            if (height > 0)
                Height = Math.Max(MinHeight, Math.Min(height * scale, workArea.Height));

            openedSize = new Size(Math.Round(Width / scale), Math.Round(Height / scale));
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            // already saved; saving again could clash with the restarted Mod Manager reading it
            if (!restarting)
                SaveSize();
        }

        private void SaveSize()
        {
            if (WindowState != WindowState.Normal)
                return;

            double scale = FrostyFontScale.Scale;
            int width = (int)Math.Round(ActualWidth / scale);
            int height = (int)Math.Round(ActualHeight / scale);
            int slack = (scale == 1.0) ? 0 : 1;

            if (Math.Abs(width - openedSize.Width) > slack || Math.Abs(height - openedSize.Height) > slack)
            {
                Config.Add(SizeKey + "Width", width);
                Config.Add(SizeKey + "Height", height);
                Config.Save();
            }
        }

        private void LaunchConfiguration(string profile)
        {
            // load profiles
            if (!ProfilesLibrary.SelectProfile(profile))
            {
                FrostyMessageBox.Show("There was an error when trying to load game using specified profile.", "Universal Frosty Mod Manager");
                Close();
                return;
            }
            
            RememberProfile(profile);

            // launch splash
            SplashWindow splash = new SplashWindow();
            Application.Current.MainWindow = splash;
            splash.Show();
            Close();
        }

        private void RememberProfile(string profile)
        {
            if (RememberProfileCheckBox.IsChecked == true)
            {
                Config.Add("UseDefaultProfile2", true);
                Config.Add("DefaultProfile2", profile);
                Config.Save();
            }
        }

        #region -- [Fork] Launch and Open Folder --

        private void LaunchGameButton_OnClick(object sender, RoutedEventArgs e)
        {
            if (ConfigurationListView.SelectedItem is FrostyConfiguration configuration && !BlockNotSupported(configuration) && ConfirmUntested(configuration) && ConfirmAntiCheat(configuration))
                LaunchGame(configuration.ProfileName);
        }

        // confirmed: the 0 mods question was answered before Frosty restarted
        private void LaunchGame(string profile, bool confirmed = false)
        {
            ProfilesLibrary.SelectProfile(profile);
            string pack = QuickLaunch.SelectedPack();
            List<string> mods = QuickLaunch.AppliedMods(pack);

            if (mods.Count == 0 && !confirmed)
            {
                MessageBoxResult answer = FrostyMessageBox.Show($"Are you sure you want to launch the game with 0 mods?\r\n\r\nPack \"{pack}\" has no mods turned on. No opens the Mod Manager for {ProfilesLibrary.DisplayName} instead.", "Universal Frosty Mod Manager", MessageBoxButton.YesNo);
                if (answer == MessageBoxResult.No)
                    OpenModManager(profile, false);
                if (answer != MessageBoxResult.Yes)
                    return;
            }

            if (!EndOtherGames(profile))
                return;

            if (QuickLaunch.LoadedProfile != null && QuickLaunch.LoadedProfile != profile)
            {
                RestartInto(profile, "-play");
                return;
            }

            QuickLaunch.Result result = QuickLaunch.Launch(pack, mods);

            // the launch may have asked about a higher patch for DAI saves
            RefreshPatchComboBox();

            switch (result)
            {
                case QuickLaunch.Result.Launched:
                    RememberProfile(profile);
                    DiagnosticReport.WatchGame();
                    PostLaunch.Apply(this, profile, () => LaunchGame(profile));
                    break;
                case QuickLaunch.Result.NeedsBuild:
                    OpenModManager(profile, true);
                    break;
            }
        }

        private bool EndOtherGames(string profile)
        {
            string nextGame = configurations.FirstOrDefault(x => x.ProfileName == profile)?.GameName ?? ProfilesLibrary.DisplayName;
            return QuickLaunch.EndOtherGames(profile, nextGame, configurations.Select(x => new KeyValuePair<string, string>(x.ProfileName, x.GameName)));
        }

        private void OpenModManager(string profile, bool launchAfter)
        {
            // plugins are already loaded for the game launched from here, and can't be loaded twice
            if (QuickLaunch.LoadedProfile != null)
            {
                RestartInto(profile, launchAfter ? "-loadandplay" : "");
                return;
            }

            App.LaunchAfterLoad = launchAfter;
            LaunchConfiguration(profile);
        }

        // Frosty starts again straight into this game: -play launches it from this window, -loadandplay from the Mod Manager
        private void RestartInto(string profile, string then)
        {
            RememberProfile(profile);
            SaveSize();
            Config.Save();
            Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, $"-profile \"{profile}\" {then}".Trim()) { WorkingDirectory = Environment.CurrentDirectory });
            restarting = true;
            Close();
        }

        private void OpenFolderButton_OnClick(object sender, RoutedEventArgs e)
        {
            if (!(ConfigurationListView.SelectedItem is FrostyConfiguration configuration))
                return;

            if (!Directory.Exists(configuration.GamePath))
            {
                FrostyMessageBox.Show($"The folder for {configuration.GameName} could not be found.\r\n\r\n{configuration.GamePath}", "Universal Frosty Mod Manager");
                return;
            }
            Process.Start("explorer.exe", $"\"{configuration.GamePath.TrimEnd('\\')}\"");
        }

        #endregion

        #region -- [DAI fix] DAI save patch and shadow repair dropdowns --

        private const string DaiProfile = "DragonAgeInquisition";
        private const string DavProfile = "Dragon Age The Veilguard";
        private const string DeadSpaceProfile = "Dead Space";
        private ComboBox rowPatchComboBox;
        private SortedDictionary<int, int> daiSaves;
        private bool fillingPatch;

        private void PatchComboBox_Loaded(object sender, RoutedEventArgs e)
        {
            ComboBox combo = (ComboBox)sender;
            rowPatchComboBox = combo;
            FillPatchComboBox(combo, combo.DataContext as FrostyConfiguration);
        }

        private void FillPatchComboBox(ComboBox combo, FrostyConfiguration configuration)
        {
            int gamePatch = (configuration?.ProfileName == DaiProfile) ? DaiPatchVersion.GetGamePatchVersion(configuration.GamePath) : -1;
            if (gamePatch < 0)
            {
                combo.Visibility = Visibility.Collapsed;
                return;
            }

            int chosen = Math.Max(gamePatch, Config.Get<int>(DaiPatchVersion.VersionKey, 0, ConfigScope.Game, DaiProfile));
            if (daiSaves == null)
                daiSaves = DaiPatchVersion.ScanSaves();

            fillingPatch = true;
            combo.Items.Clear();
            foreach (KeyValuePair<int, string> choice in DaiPatchVersion.GetChoices(gamePatch, chosen, daiSaves))
            {
                combo.Items.Add(new ComboBoxItem { Content = choice.Value, Tag = choice.Key });
                if (choice.Key == ((chosen > gamePatch) ? chosen : 0))
                    combo.SelectedIndex = combo.Items.Count - 1;
            }
            combo.Visibility = Visibility.Visible;
            fillingPatch = false;
        }

        private void RefreshPatchComboBox()
        {
            daiSaves = null;
            ComboBox selectedCombo = SelectedGamePatchComboBox();
            if (selectedCombo != null)
                FillPatchComboBox(selectedCombo, ConfigurationListView.SelectedItem as FrostyConfiguration);
            if (rowPatchComboBox != null && !simpleView && layout == OriginalLayout)
                FillPatchComboBox(rowPatchComboBox, rowPatchComboBox.DataContext as FrostyConfiguration);
        }

        private void PatchComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // it would reach the game list's handler otherwise
            e.Handled = true;

            ComboBox combo = (ComboBox)sender;
            if (fillingPatch || !(combo.SelectedItem is ComboBoxItem item))
                return;

            // after the dropdown has closed, since a question may be shown
            int picked = (int)item.Tag;
            Dispatcher.BeginInvoke(new Action(() => SavePatchChoice(combo, picked)));
        }

        private void SavePatchChoice(ComboBox combo, int picked)
        {
            FrostyConfiguration dai = configurations.FirstOrDefault(x => x.ProfileName == DaiProfile);
            int gamePatch = (dai != null) ? DaiPatchVersion.GetGamePatchVersion(dai.GamePath) : -1;
            if (gamePatch < 0)
                return;

            int reported = Math.Max(gamePatch, Config.Get<int>(DaiPatchVersion.VersionKey, 0, ConfigScope.Game, DaiProfile));
            int wanted = Math.Max(gamePatch, picked);
            if (wanted == reported)
                return;

            // same warning as Options when lowering it
            if (wanted < reported && FrostyMessageBox.Show(DaiPatchVersion.LoweringWarning(reported, wanted), "Dragon Age Inquisition", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            {
                FillPatchComboBox(combo, dai);
                return;
            }

            Config.Add(DaiPatchVersion.VersionKey, picked, ConfigScope.Game, DaiProfile);
            Config.Save();
        }

        private bool fillingShadow;

        private void ShadowPanel_Loaded(object sender, RoutedEventArgs e)
        {
            StackPanel panel = (StackPanel)sender;
            FillShadowPanel(panel, panel.DataContext as FrostyConfiguration);
        }

        // Yes / No for the same setting as the Fix Stretched Mod Outfits checkbox in Options
        private void FillShadowPanel(StackPanel panel, FrostyConfiguration configuration)
        {
            if (configuration?.ProfileName != DaiProfile)
            {
                panel.Visibility = Visibility.Collapsed;
                return;
            }

            fillingShadow = true;
            panel.Children.OfType<ComboBox>().First().SelectedIndex = Config.Get<bool>(DaiPatchVersionOptionsData.ShadowRepairKey, true, ConfigScope.Game, DaiProfile) ? 0 : 1;
            panel.Visibility = Visibility.Visible;
            fillingShadow = false;
        }

        private void ShadowComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            e.Handled = true;

            ComboBox combo = (ComboBox)sender;
            if (fillingShadow || combo.SelectedIndex < 0)
                return;

            Config.Add(DaiPatchVersionOptionsData.ShadowRepairKey, combo.SelectedIndex == 0, ConfigScope.Game, DaiProfile);
            Config.Save();
        }

        private bool fillingDepthRepair;

        private void DepthRepairPanel_Loaded(object sender, RoutedEventArgs e)
        {
            StackPanel panel = (StackPanel)sender;
            FillDepthRepairPanel(panel, panel.DataContext as FrostyConfiguration);
        }

        // [DAV fix] Repair Blurry Mod Outfits in Options > Dragon Age The Veilguard
        private void FillDepthRepairPanel(StackPanel panel, FrostyConfiguration configuration)
        {
            if (configuration?.ProfileName != DavProfile)
            {
                panel.Visibility = Visibility.Collapsed;
                return;
            }

            fillingDepthRepair = true;
            try
            {
                int mode = Config.Get<int>(VeilguardOptionsData.DepthRepairKey, 0, ConfigScope.Game, DavProfile);
                panel.Children.OfType<ComboBox>().First().SelectedIndex = (mode > 0) ? 0 : 1;
                panel.Visibility = Visibility.Visible;
            }
            finally
            {
                fillingDepthRepair = false;
            }
        }

        private void DepthRepairComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            e.Handled = true;

            ComboBox combo = (ComboBox)sender;
            if (fillingDepthRepair || combo.SelectedIndex < 0)
                return;

            Config.Add(VeilguardOptionsData.DepthRepairKey, (combo.SelectedIndex == 0) ? 1 : 0, ConfigScope.Game, DavProfile);
            Config.Save();
        }

        private bool fillingEarlyLoader;

        private void EarlyLoaderPanel_Loaded(object sender, RoutedEventArgs e)
        {
            StackPanel panel = (StackPanel)sender;
            FillEarlyLoaderPanel(panel, panel.DataContext as FrostyConfiguration);
        }

        // [DAV fix] Yes / No for Early Mod Loader in Options > Dragon Age The Veilguard
        private void FillEarlyLoaderPanel(StackPanel panel, FrostyConfiguration configuration)
        {
            if (configuration?.ProfileName != DavProfile)
            {
                panel.Visibility = Visibility.Collapsed;
                return;
            }

            fillingEarlyLoader = true;
            panel.Children.OfType<ComboBox>().First().SelectedIndex = Config.Get<bool>("EarlyModLoader", true) ? 0 : 1;
            panel.Visibility = Visibility.Visible;
            fillingEarlyLoader = false;
        }

        private void EarlyLoaderComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            e.Handled = true;

            ComboBox combo = (ComboBox)sender;
            if (fillingEarlyLoader || combo.SelectedIndex < 0)
                return;

            Config.Add("EarlyModLoader", combo.SelectedIndex == 0);
            Config.Save();
        }

        private void SteamRestartPanel_Loaded(object sender, RoutedEventArgs e)
        {
            StackPanel panel = (StackPanel)sender;
            FillSteamRestartPanel(panel, panel.DataContext as FrostyConfiguration);
        }

        // [DAV fix] Yes / No for Skip Steam Restart, Steam copies only
        private void FillSteamRestartPanel(StackPanel panel, FrostyConfiguration configuration)
        {
            if (configuration?.ProfileName != DavProfile || configuration.Platform != "Steam")
            {
                panel.Visibility = Visibility.Collapsed;
                return;
            }

            fillingEarlyLoader = true;
            panel.Children.OfType<ComboBox>().First().SelectedIndex = Config.Get<bool>("SteamNoRestart", false) ? 0 : 1;
            panel.Visibility = Visibility.Visible;
            fillingEarlyLoader = false;
        }

        private void SteamRestartComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            e.Handled = true;

            ComboBox combo = (ComboBox)sender;
            if (fillingEarlyLoader || combo.SelectedIndex < 0)
                return;

            Config.Add("SteamNoRestart", combo.SelectedIndex == 0);
            Config.Save();
        }

        private bool fillingSteamFirst;

        private void SteamFirstPanel_Loaded(object sender, RoutedEventArgs e)
        {
            StackPanel panel = (StackPanel)sender;
            FillSteamFirstPanel(panel, panel.DataContext as FrostyConfiguration);
        }

        // [DS fix] Yes / No for Launch Steam First in Options > Dead Space, Steam copies only
        private void FillSteamFirstPanel(StackPanel panel, FrostyConfiguration configuration)
        {
            if (configuration?.ProfileName != DeadSpaceProfile || !SteamFirst.IsSteamCopy(configuration.GamePath))
            {
                panel.Visibility = Visibility.Collapsed;
                return;
            }

            fillingSteamFirst = true;
            panel.Children.OfType<ComboBox>().First().SelectedIndex = Config.Get<bool>(DeadSpaceOptionsData.SteamFirstKey, true, ConfigScope.Game, DeadSpaceProfile) ? 0 : 1;
            panel.Visibility = Visibility.Visible;
            fillingSteamFirst = false;
        }

        private void SteamFirstComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            e.Handled = true;

            ComboBox combo = (ComboBox)sender;
            if (fillingSteamFirst || combo.SelectedIndex < 0)
                return;

            Config.Add(DeadSpaceOptionsData.SteamFirstKey, combo.SelectedIndex == 0, ConfigScope.Game, DeadSpaceProfile);
            Config.Save();
        }

        // using the dropdown counts as clicking the game
        private void PatchComboBox_DropDownOpened(object sender, EventArgs e)
        {
            if (((ComboBox)sender).DataContext is FrostyConfiguration configuration)
                ConfigurationListView.SelectedItem = configuration;
        }

        // the wheel scrolls the game list and doesn't change the patch by accident
        private void PatchComboBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            ComboBox combo = (ComboBox)sender;
            if (combo.IsDropDownOpen)
                return;

            e.Handled = true;
            (VisualTreeHelper.GetParent(combo) as UIElement)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
        }

        private static bool IsInComboBox(DependencyObject source)
        {
            while (source != null)
            {
                if (source is ComboBox || source is ComboBoxItem)
                    return true;
                source = ((source is Visual) ? VisualTreeHelper.GetParent(source) : null) ?? LogicalTreeHelper.GetParent(source);
            }
            return false;
        }

        #endregion

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            ModifyConfigurationButton.IsEnabled = false;
            RemoveConfigurationButton.IsEnabled = false;
            LaunchConfigurationButton.IsEnabled = false;
            LaunchGameButton.IsEnabled = false;
            OpenFolderButton.IsEnabled = false;
            SortComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(profileSorts, Config.Get("ProfileSort", "AToZ")));
            if (!CategoriesShown && ManualSort)
                SortComboBox.SelectedIndex = Array.IndexOf(profileSorts, "AToZ");
            ViewComboBox.SelectedIndex = simpleView ? 1 : 0;
            LayoutComboBox.SelectedIndex = layout;
            ScheduleMinSize();

            for (int i = 1; i <= Environment.ProcessorCount; i++)
                ThreadsComboBox.Items.Add(new ComboBoxItem { Content = (i == WorkerPool.DefaultThreads) ? i + " (default)" : i.ToString(), Tag = i });
            ThreadsComboBox.SelectedIndex = Math.Min(WorkerPool.MaxThreads, ThreadsComboBox.Items.Count) - 1;
            ThreadsComboBox.ToolTip = "CPU threads Frosty uses to build its cache and apply mods. The same setting as in Options > Performance.";
            FillShelvesThreadsComboBox();

            RefreshConfigurationList();

            if (ConfigurationListView.Items.Count == 0)
            {
                try
                {
                    await ScanGames();
                    // nothing found: a refresh would only ask about the missing game again
                    if (configurations.Count > 0)
                        RefreshConfigurationList();
                }
                catch
                {
                    // do nothing
                }
            }

            // [Fork] Frosty restarting itself goes straight back to the same game
            FrostyConfiguration restartGame = configurations.FirstOrDefault(x => x.ProfileName == App.StartProfile);
            if (restartGame != null && BlockNotSupported(restartGame))
                restartGame = null;
            if (restartGame != null)
            {
                await Task.Delay(1);
                if (App.StartPlay)
                {
                    LaunchGame(restartGame.ProfileName, true);
                    return;
                }
                LaunchConfiguration(restartGame.ProfileName);
                Close();
                return;
            }

            // [Fork] Dragon Age Day countdown, December 1 to 4
            if (DragonAgeDayWindow.ShouldShow())
            {
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                new DragonAgeDayWindow { Owner = this }.ShowDialog();
            }

            if (Config.Get<bool>("UseDefaultProfile2", false) && !App.ShiftAtStart && !App.ShiftHeld())
            {
                string defaultConfigurationName = Config.Get<string>("DefaultProfile2", null);

                if (!string.IsNullOrEmpty(defaultConfigurationName))
                {
                    defaultConfiguration = configurations.FirstOrDefault(x => x.ProfileName == defaultConfigurationName);

                    if (defaultConfiguration == null)
                    {
                        FrostyMessageBox.Show("There was an error when trying to load game using specified profile.", "Universal Frosty Mod Manager");
                        return;
                    }
                    if (BlockNotSupported(defaultConfiguration))
                        return;

                    await Task.Delay(1);
                    LaunchConfiguration(defaultConfiguration.ProfileName);
                    Close();
                }
            }
        }

        private void LaunchConfigurationButton_OnClick(object sender, RoutedEventArgs e)
        {
            SelectConfiguration();
        }

        private void ConfigurationListView_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            FrostyConfiguration configuration = ConfigurationListView.SelectedItem as FrostyConfiguration;
            bool selected = configuration != null;
            ModifyConfigurationButton.IsEnabled = selected;
            RemoveConfigurationButton.IsEnabled = selected;
            LaunchConfigurationButton.IsEnabled = selected && !configuration.NotSupported;
            LaunchGameButton.IsEnabled = selected && !configuration.NotSupported;
            OpenFolderButton.IsEnabled = selected;
            UpdateGameInfo();
        }

        // [Fork] the sort choice is remembered for next time
        private void SortComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            string sort = profileSorts[Math.Max(0, SortComboBox.SelectedIndex)];
            if (Config.Get("ProfileSort", "AToZ") != sort)
            {
                Config.Add("ProfileSort", sort);
                Config.Save();
            }

            ApplySort();
        }

        // [Fork] CPU Threads dropdown: the same setting as in Options
        private void ThreadsComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(ThreadsComboBox.SelectedItem is ComboBoxItem item) || (int)item.Tag == WorkerPool.MaxThreads)
                return;

            Config.Add("WorkerThreads", item.Tag.ToString());
            Config.Save();
            ModManagerOptionsData.ApplyPerformanceSettings();
        }

        private void ConfigurationListView_OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // [Fork] a double-click on the patch dropdown or a category header isn't a double-click on the game
            if (IsInComboBox(e.OriginalSource as DependencyObject) || FindParent<ListBoxItem>(e.OriginalSource as DependencyObject) == null)
                return;

            SelectConfiguration();
        }

        private void AddConfigurationButton_OnClick(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog
            {
                Filter = "*.exe (Game Executable)|*.exe",
                Title = "Choose Game Executable"
            };

            if (ofd.ShowDialog() == false)
            {
                FrostyMessageBox.Show("No game executable chosen.", "Universal Frosty Mod Manager");
                return;
            }

            FileInfo fi = new FileInfo(ofd.FileName);

            // try to load game profile
            if (!ProfilesLibrary.HasProfile(fi.Name.Remove(fi.Name.Length - 4)))
            {
                FrostyMessageBox.Show("There was an error when trying to load game using specified profile.", "Universal Frosty Mod Manager");
                return;
            }

            // make sure config doesnt already exist
            foreach (FrostyConfiguration configuration in configurations)
            {
                if (configuration.ProfileName == fi.Name.Remove(fi.Name.Length - 4))
                {
                    FrostyMessageBox.Show($"{configuration.GameName} already has a profile.", "Universal Frosty Mod Manager");
                    return;
                }
            }

            // create
            AddGame(fi.Name.Remove(fi.Name.Length - 4), fi.DirectoryName);

            ConfigurationListView.Items.Refresh();
            ApplyCategories();
        }

        private void ScanButton_OnClick(object sender, RoutedEventArgs e)
        {
            ScanGames().ContinueWith(t =>
            {
                // Refresh the configuration list after scanning is done
                RefreshConfigurationList();
            });
        }

        private void IterateSubKeys(RegistryKey subKey, ref int totalCount)
        {
            // [Fork] one unreadable key or folder no longer stops the whole scan
            foreach (string subKeyName in subKey.GetSubKeyNames())
            {
                try
                {
                    using (RegistryKey child = subKey.OpenSubKey(subKeyName))
                    {
                        if (child != null)
                            IterateSubKeys(child, ref totalCount);
                    }
                }
                catch (Exception)
                {
                    // do nothing
                }
            }

            foreach (string subKeyValue in subKey.GetValueNames())
            {
                if (subKeyValue.IndexOf("Install Dir", StringComparison.OrdinalIgnoreCase) != -1)
                {
                    string installDir = subKey.GetValue("Install Dir") as string;
                    if (string.IsNullOrEmpty(installDir))
                        continue;

                    totalCount += AddGamesInFolder(installDir);
                }
            }
        }

        // [Fork] a saved game that isn't in the list was moved: it gets the new folder and keeps its packs
        private void AddGame(string profile, string folder)
        {
            Config.AddGame(profile, folder);
            Config.Add("GamePath", folder, ConfigScope.Game, profile);
            Config.Save();
            configurations.Add(new FrostyConfiguration(profile) { NotSupported = IsNotSupported(profile), AntiCheat = HasAntiCheat(profile) });
        }

        private int AddGamesInFolder(string folder)
        {
            int count = 0;
            try
            {
                if (!Directory.Exists(folder))
                    return 0;

                foreach (string filename in Directory.EnumerateFiles(folder, "*.exe"))
                {
                    FileInfo fi = new FileInfo(filename);
                    string profileName = Path.GetFileNameWithoutExtension(fi.Name);
                    if (!ProfilesLibrary.HasProfile(profileName))
                        continue;

                    // [Fork] the 2008 Dead Space has the same exe name as the remake
                    if (!File.Exists(Path.Combine(fi.DirectoryName, "Data", "layout.toc")))
                    {
                        App.Logger?.Log("Scan: skipped {0}, there's no Data\\layout.toc next to it", fi.FullName);
                        continue;
                    }

                    bool added = Application.Current.Dispatcher.Invoke(() =>
                    {
                        if (configurations.Any(c => c.ProfileName == profileName))
                            return false;

                        AddGame(profileName, fi.DirectoryName);
                        return true;
                    });
                    if (added)
                        count++;
                }
            }
            catch (Exception e)
            {
                App.Logger?.Log("Scan: couldn't look in {0} ({1})", folder, e.Message);
            }
            return count;
        }

        // [Fork] Steam and Epic copies are found too, since most of them never write the "Install Dir" value the registry scan looks for
        private static List<string> GetLauncherGameFolders()
        {
            List<string> folders = new List<string>();

            foreach (string library in GetSteamLibraries())
            {
                try
                {
                    string common = Path.Combine(library, "steamapps", "common");
                    if (Directory.Exists(common))
                        folders.AddRange(Directory.EnumerateDirectories(common));
                }
                catch (Exception e)
                {
                    App.Logger?.Log("Scan: couldn't read the Steam library {0} ({1})", library, e.Message);
                }
            }

            try
            {
                string manifests = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
                if (Directory.Exists(manifests))
                {
                    foreach (string item in Directory.EnumerateFiles(manifests, "*.item"))
                    {
                        try
                        {
                            string location = JObject.Parse(File.ReadAllText(item))["InstallLocation"]?.ToString();
                            if (!string.IsNullOrEmpty(location))
                                folders.Add(location);
                        }
                        catch (Exception e)
                        {
                            App.Logger?.Log("Scan: couldn't read the Epic manifest {0} ({1})", Path.GetFileName(item), e.Message);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                App.Logger?.Log("Scan: couldn't read the Epic manifests ({0})", e.Message);
            }

            return folders;
        }

        private static List<string> GetSteamLibraries()
        {
            List<string> libraries = new List<string>();

            // [Linux fix] under Proton the registry only knows Proton's own Steam folder, not the real libraries
            if (WineSupport.IsWine)
            {
                foreach (string library in WineSupport.SteamLibraries().Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    App.Logger?.Log("Scan: Linux Steam library {0}", library);
                    libraries.Add(library);
                }
            }

            try
            {
                string steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (string.IsNullOrEmpty(steamPath))
                    steamPath = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
                if (string.IsNullOrEmpty(steamPath))
                    return libraries;

                steamPath = steamPath.Replace('/', '\\');
                libraries.Add(steamPath);

                // newer files list each library as "path", older ones as "1", "2"...
                string libraryFile = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                if (File.Exists(libraryFile))
                {
                    foreach (Match match in Regex.Matches(File.ReadAllText(libraryFile), "\"(?:path|\\d+)\"\\s+\"([A-Za-z]:\\\\[^\"]*)\""))
                        libraries.Add(match.Groups[1].Value.Replace("\\\\", "\\"));
                }
            }
            catch (Exception e)
            {
                App.Logger?.Log("Scan: couldn't read the Steam library list ({0})", e.Message);
            }

            return libraries.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void RemoveConfigurationButton_OnClick(object sender, RoutedEventArgs e)
        {
            if (!(ConfigurationListView.SelectedItem is FrostyConfiguration selectedItem))
                return;

            if (FrostyMessageBox.Show($"Are you sure you want to remove {selectedItem.GameName}?\r\n\r\nThis deletes its packs, load orders and mod categories. The mod files stay.\r\n\r\nIf the game was only moved, click No and use Modify, which keeps everything.", "Universal Frosty Mod Manager", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                Config.RemoveGame(selectedItem.ProfileName);

                // by name: a scan that ends meanwhile fills the list anew
                configurations.Remove(configurations.FirstOrDefault(c => c.ProfileName == selectedItem.ProfileName));
                ConfigurationListView.Items.Refresh();
                ApplyCategories();

                ConfigurationListView.SelectedIndex = -1;
                Config.Save();
            }
        }
        
        private void ModifyConfigurationButton_OnClick(object sender, RoutedEventArgs e)
        {
            if (!(ConfigurationListView.SelectedItem is FrostyConfiguration selectedItem))
                return;

            if (FrostyMessageBox.Show("Are you sure you want to change the game path for this profile?", "Universal Frosty Mod Manager", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                if (ChangeGamePath(selectedItem.ProfileName, selectedItem.GameName))
                    RefreshConfigurationList();
            }
        }

        private void RefreshConfigurationList()
        {
            Dispatcher.Invoke(() =>
            {
                configurations.Clear();
                rowPatchComboBox = null;
                daiSaves = null;

                List<string> profiles = Config.GameProfiles;
                for (int i = 0; i < profiles.Count; i++)
                {
                    string profile = profiles[i];
                    try
                    {
                        configurations.Add(new FrostyConfiguration(profile) { NotSupported = IsNotSupported(profile), AntiCheat = HasAntiCheat(profile) });
                    }
                    catch (FileNotFoundException)
                    {
                        string displayName = ProfilesLibrary.FindDisplayName(profile);
                        string folder = Config.Get<string>("GamePath", "", ConfigScope.Game, profile);
                        
                        MessageBoxResult result = FrostyMessageBox.Show($"{displayName} could not be found in:\r\n{folder}\r\n\r\nIf the game was moved, click No and pick its .exe in the new folder. Its packs stay as they are.\r\n\r\nClick Yes to remove the game from Frosty. This deletes its packs, load orders and mod categories. The mod files stay.\r\n\r\nClick Cancel to leave it out of the list for now. Nothing is deleted.", "Missing Profile", MessageBoxButton.YesNoCancel);

                        if (result == MessageBoxResult.Yes)
                        {
                            Config.RemoveGame(profile);
                            Config.Save();
                        }
                        else if (result == MessageBoxResult.No && ChangeGamePath(profile, displayName))
                        {
                            // the same game again, from its new folder
                            i--;
                        }
                    }
                }

                ConfigurationListView.ItemsSource = configurations;
                ApplyCategories();
            });
        }
        
        private bool ChangeGamePath(string profile, string displayName)
        {
            OpenFileDialog ofd = new OpenFileDialog
            {
                Filter = $"*.exe (Game Executable)|{profile}.exe",
                Title = $"Choose {displayName} Game Executable"
            };

            if (ofd.ShowDialog() == false)
            {
                FrostyMessageBox.Show("No game executable chosen.", "Universal Frosty Mod Manager");
                return false;
            }

            FileInfo fi = new FileInfo(ofd.FileName);

            // try to load game profile
            if (!ProfilesLibrary.HasProfile(profile))
            {
                FrostyMessageBox.Show("There was an error when trying to load game using specified profile.", "Universal Frosty Mod Manager");
                return false;
            }
            
            Config.Add("GamePath", fi.DirectoryName, ConfigScope.Game, profile);
            Config.Save();
            return true;
        }

        private void SelectConfiguration()
        {
            if (ConfigurationListView.SelectedIndex == -1)
                return;

            if (ConfigurationListView.SelectedItem is FrostyConfiguration configuration && !BlockNotSupported(configuration) && ConfirmUntested(configuration))
                OpenModManager(configuration.ProfileName, false);
            ConfigurationListView.SelectedIndex = -1;
        }

        // [Fork] online-only games that will never get mod support: Garden Warfare, Anthem, NFS Edge, Battlefield 2042
        private static readonly string[] notSupportedProfiles = { "PVZ.Main_Win64_Retail", "Anthem", "NFSOL", "BF2042" };

        // [GW2 fix] games with single player that use EA's anti-cheat: they load, with a warning. Frosty never gets around anti-cheat
        private static readonly string[] antiCheatProfiles = { "GW2.Main_Win64_Retail", "bf1", "bfv" };

        public static bool IsNotSupported(string profile) => profile != null && notSupportedProfiles.Contains(profile, StringComparer.OrdinalIgnoreCase);

        public static string NotSupportedReason(string profile) => "It's an online-only game, so Frosty won't load mods for it.";

        internal static string NotSupportedShort(string profile) => "online only";

        public static bool HasAntiCheat(string profile) => profile != null && antiCheatProfiles.Contains(profile, StringComparer.OrdinalIgnoreCase);

        public static string AntiCheatWarning(string gameName)
        {
            return $"{gameName} uses EA's anti-cheat (Javelin). Mods may not load, and running modified files could put your EA account at risk. Frosty does not bypass or disable anti-cheat.\r\n\r\nContinue at your own risk?";
        }

        private bool ConfirmAntiCheat(FrostyConfiguration configuration)
        {
            if (!HasAntiCheat(configuration.ProfileName))
                return true;
            return GameWarnings.Confirm(this, GameWarnings.AntiCheat, configuration.ProfileName, "Anti-cheat", AntiCheatWarning(configuration.GameName), null, "Launch");
        }

        private void SupportedGamesButton_Click(object sender, RoutedEventArgs e)
        {
            new SupportedGamesWindow { Owner = this }.ShowDialog();
        }

        private static bool BlockNotSupported(FrostyConfiguration configuration)
        {
            if (!configuration.NotSupported)
                return false;

            FrostyMessageBox.Show($"{configuration.GameName} isn't supported. {NotSupportedReason(configuration.ProfileName)}", "Not Supported");
            return true;
        }

        // [DAI fix] DAI is supported again; [MEA fix] so is MEA; [DS fix] and Dead Space; [SWBF2 fix] and Battlefront II; [MEC fix] and Mirror's Edge Catalyst; [NFSU fix] and NFS Unbound; [SWBF fix] and Battlefront (2015)
        private static readonly (string Profile, string ShortName)[] testedProfiles =
        {
            ("DragonAgeInquisition", "DA:I"),
            ("Dragon Age The Veilguard", "DA:V"),
            ("MassEffectAndromeda", "MEA"),
            ("Dead Space", "DS"),
            ("starwarsbattlefront", "SWBF"),
            ("starwarsbattlefrontii", "SWBF2"),
            ("MirrorsEdgeCatalyst", "MEC"),
            ("NeedForSpeedUnbound", "NFS:U"),
        };

        internal static bool IsTested(string profile) => profile != null && testedProfiles.Any(t => string.Equals(t.Profile, profile, StringComparison.OrdinalIgnoreCase));

        // [Fork] "Don't warn me again for this game" turns it off for that game
        private bool ConfirmUntested(FrostyConfiguration configuration)
        {
            if (IsTested(configuration.ProfileName))
                return true;

            return GameWarnings.Confirm(this, GameWarnings.Untested, configuration.ProfileName, "Untested Profile", $"{configuration.GameName} hasn't been tested with this version of Frosty.\n\nTested games: {string.Join(", ", testedProfiles.Select(t => t.ShortName))}\n\nDo you wish to continue anyway?", null, "Yes", "No");
        }

        private async Task ScanGames()
        {
            ScanButton.IsEnabled = false;

            try
            {
                await Task.Run((() =>
                {
                    int totalCount = 0;
                    try
                    {
                        using (RegistryKey lmKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\WOW6432Node"))
                        {
                            if (lmKey != null)
                                IterateSubKeys(lmKey, ref totalCount);
                        }
                    }
                    catch (Exception e)
                    {
                        App.Logger?.Log("Scan: couldn't read the registry ({0})", e.Message);
                    }

                    foreach (string folder in GetLauncherGameFolders())
                        totalCount += AddGamesInFolder(folder);

                    App.Logger?.Log("Scan: {0} new game(s) added", totalCount);
                }));
            }
            finally
            {
                ScanButton.IsEnabled = true;
            }
        }

        private void CancelButton_OnClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void RestoreBackupButton_OnClick(object sender, RoutedEventArgs e)
        {
            // mods only: no setting changed, so nothing to restart for
            if (BackupTools.Restore(out bool modsOnly, true) == null || modsOnly)
                return;

            BackupTools.Restart(null);
            restarting = true;
            Close();
        }
    }
}
