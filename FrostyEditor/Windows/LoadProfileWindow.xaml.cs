using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.IO;
using FrostySdk;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FrostyEditor.Windows
{
    // [Fork] picks the game to edit, with the Mod Manager's Split View and Shelves. PrelaunchWindow2 is the window from before
    public partial class LoadProfileWindow
    {
        private const string BoxTitle = "Universal Frosty Editor";
        private const string LastGameKey = "ProfileLastGame";

        private readonly ObservableCollection<FrostyConfiguration> games = new ObservableCollection<FrostyConfiguration>();
        private readonly ItemsPanelTemplate rowPanel;

        // the player changed the layout, so nothing loads by itself
        internal static bool IsLayoutSwitch { get; private set; }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        public LoadProfileWindow()
        {
            InitializeComponent();
            rowPanel = GameList.ItemsPanel;
            layout = ReadLayout();
            TakeManagerSettings();
            SetUpCategories();
            ShowLayout();
            ApplyView(Config.Get(ViewKey, "Detailed") == "Simple");

            // no maximize button; a title bar double-click would maximize past the screen edges
            StateChanged += (s, e) =>
            {
                if (WindowState == WindowState.Maximized)
                    WindowState = WindowState.Normal;
            };

            // the Mod Manager changed the categories they share
            SharedConfig.Changed += SharedConfig_Changed;
            Closed += (s, e) => SharedConfig.Changed -= SharedConfig_Changed;
        }

        private void SharedConfig_Changed(object sender, EventArgs e)
        {
            FrostyConfiguration game = PickedGame;
            ReadCategories();
            ApplyCategories();
            GameList.SelectedItem = game;
        }

        private FrostyConfiguration PickedGame => GameList.SelectedItem as FrostyConfiguration;

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            SortComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(sorts, Config.Get(SortKey, "AToZ")));
            LayoutComboBox.SelectedIndex = layout;
            GameList.ItemsSource = games;
            RefreshGames();
            ShowGame(GameOf(Config.Get(LastGameKey, "")));
            if (games.Count == 0)
            {
                await FindGames();
                if (!IsVisible)
                    return;
            }

            if (IsLayoutSwitch)
            {
                IsLayoutSwitch = false;
                return;
            }

            // [Editor fix] a project opened from Explorer loads its own game, as in Frosty 1.0.6.3
            if (App.OpenProject)
            {
                await Task.Delay(1);
                if (OpenProject(App.LaunchArgs, false))
                    return;
            }

            // [Editor fix] Shift held at start shows the game list even when a game is remembered
            string remembered = Config.Get<string>("DefaultProfile2", null);
            if (!Config.Get<bool>("UseDefaultProfile2", false) || string.IsNullOrEmpty(remembered) || (GetAsyncKeyState(0x10) & 0x8000) != 0)
                return;

            if (GameOf(remembered) == null)
            {
                FrostyMessageBox.Show("There was an error when trying to load game using specified profile.", BoxTitle);
                return;
            }
            await Task.Delay(1);
            LoadGame(remembered);
        }

        private FrostyConfiguration GameOf(string profile) => games.FirstOrDefault(game => string.Equals(game.ProfileName, profile, StringComparison.OrdinalIgnoreCase));

        private void LoadGame(string profile)
        {
            if (!ProfilesLibrary.SelectProfile(profile))
            {
                FrostyMessageBox.Show("There was an error when trying to load game using specified profile.", BoxTitle);
                return;
            }

            if (RememberCheckBox.IsChecked == true)
            {
                Config.Add("UseDefaultProfile2", true);
                Config.Add("DefaultProfile2", profile);
            }
            Config.Add(LastGameKey, profile);
            Config.Save();

            App.InitDiscordRpc();
            App.UpdateDiscordRpc("Initializing");

            SplashWindow splash = new SplashWindow();
            Application.Current.MainWindow = splash;
            splash.Show();
            Close();
        }

        private void LoadPicked()
        {
            if (PickedGame is FrostyConfiguration game && ConfirmUntested(game))
                LoadGame(game.ProfileName);
        }

        // [DAI fix] DAI is supported again; [MEA fix] so is MEA
        private static readonly string[] testedProfiles = { "DragonAgeInquisition", "Dragon Age The Veilguard", "MassEffectAndromeda" };

        internal static bool IsTested(string profile) => testedProfiles.Contains(profile, StringComparer.OrdinalIgnoreCase);

        private static bool ConfirmUntested(FrostyConfiguration game)
        {
            return IsTested(game.ProfileName) || FrostyMessageBox.Show($"{game.GameName} hasn't been tested with this version of Frosty.\n\nTested games: Dragon Age\u2122: Inquisition, Dragon Age\u2122: The Veilguard and Mass Effect\u2122: Andromeda\n\nDo you wish to continue anyway?", "Untested Profile", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
        }

        #region -- Projects --

        public class RecentProject
        {
            public string Path { get; set; }
            public string Name { get; set; }
            public string Folder { get; set; }
            public string Changed { get; set; }
            public bool Exists { get; set; } = true;
            public string Tip => Exists ? "Open this project.\n" + Path : "This file isn't there anymore.\n" + Path;
        }

        private async void ShowProjects(FrostyConfiguration game)
        {
            List<string> paths = game == null ? new List<string>() : Config.Get("RecentProjects", new List<string>(), ConfigScope.Game, game.ProfileName);
            List<RecentProject> projects = paths.Where(path => !string.IsNullOrEmpty(path) && path.IndexOfAny(Path.GetInvalidPathChars()) < 0).Take(10)
                .Select(path => new RecentProject { Path = path, Name = Path.GetFileNameWithoutExtension(path), Folder = Path.GetDirectoryName(path) }).ToList();
            ShowProjects(projects);
            if (projects.Count == 0)
                return;

            // a drive that is asleep or gone can take a while to answer
            await Task.Run(() =>
            {
                foreach (RecentProject project in projects)
                {
                    try
                    {
                        FileInfo file = new FileInfo(project.Path);
                        project.Exists = file.Exists;
                        project.Changed = file.Exists ? file.LastWriteTime.ToString("g") : "not found";
                    }
                    catch (Exception)
                    {
                        project.Exists = false;
                    }
                }
            });
            if (PickedGame == game)
                ShowProjects(projects);
        }

        private void ShowProjects(List<RecentProject> projects)
        {
            SplitProjects.ItemsSource = projects.ToList();
            ShelvesProjects.ItemsSource = projects.ToList();
            SplitNoProjectsText.Visibility = projects.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShelvesProjectsLabel.Text = projects.Count > 0 ? "Recent projects" : PickedGame != null ? "No recent projects" : "";
        }

        private void ProjectButton_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is RecentProject project)
                OpenProject(project.Path, true);
        }

        private void OpenProjectButton_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = "*.fbproject (Frosty Project)|*.fbproject", Title = "Open Project" };
            if (dialog.ShowDialog(this) == true)
                OpenProject(dialog.FileName, true);
        }

        // false when the file can't be read at the start: the game loaded next says what is wrong with it
        private bool OpenProject(string path, bool isPicked)
        {
            string profile = ProjectFile.PeekProfile(path);
            if (profile == null)
            {
                if (isPicked)
                    FrostyMessageBox.Show($"{Path.GetFileName(path)} couldn't be read. It may be from an old version of Frosty or not a project at all.\n\nLoad the game first and open it from the File menu.", BoxTitle);
                return false;
            }

            FrostyConfiguration game = GameOf(profile);
            if (game == null)
            {
                FrostyMessageBox.Show($"{Path.GetFileName(path)} is a {ProfilesLibrary.FindDisplayName(profile)} project.\n\nPick that game, or add it to the list, to open the project.", BoxTitle);
                return true;
            }
            if (isPicked && !ConfirmUntested(game))
                return true;

            App.StartWith(path);
            LoadGame(game.ProfileName);
            return true;
        }

        #endregion

        private void GameList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateGameInfo();

        private void GameList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // a double-click on a category header isn't one on the game
            if (FindParent<ListBoxItem>(e.OriginalSource as DependencyObject) != null)
                LoadPicked();
        }

        private void GameList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || PickedGame == null)
                return;
            e.Handled = true;
            LoadPicked();
        }

        private void LoadButton_Click(object sender, RoutedEventArgs e) => LoadPicked();

        private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();

        #region -- The list of games --

        private void RefreshGames()
        {
            string picked = PickedGame?.ProfileName;
            games.Clear();
            foreach (string profile in Config.GameProfiles)
            {
                FrostyConfiguration game = ReadGame(profile);
                if (game != null)
                    games.Add(game);
            }
            ApplyCategories();
            GameList.SelectedItem = picked == null ? null : GameOf(picked);
            UpdateGameInfo();
        }

        // asks about a game that was moved or uninstalled, null leaves it out of the list
        private FrostyConfiguration ReadGame(string profile)
        {
            while (true)
            {
                try
                {
                    return new FrostyConfiguration(profile);
                }
                catch (FileNotFoundException)
                {
                }

                string name = ProfilesLibrary.FindDisplayName(profile);
                string folder = Config.Get("GamePath", "", ConfigScope.Game, profile);
                MessageBoxResult result = FrostyMessageBox.Show($"{name} could not be found in:\n{folder}\n\nIf the game was moved, click No and pick its .exe in the new folder.\n\nClick Yes to remove the game from this list. This deletes its bookmarks and its list of recent projects, your project files stay.\n\nClick Cancel to leave it out of the list for now. Nothing is deleted.", "Missing Profile", MessageBoxButton.YesNoCancel);
                if (result == MessageBoxResult.Yes)
                {
                    Config.RemoveGame(profile);
                    Config.Save();
                }
                if (result != MessageBoxResult.No || !ChangeFolder(profile, name))
                    return null;
            }
        }

        private void AddGame(string profile, string folder)
        {
            Config.AddGame(profile, folder);
            Config.Add("GamePath", folder, ConfigScope.Game, profile);
            Config.Save();
            games.Add(new FrostyConfiguration(profile));
        }

        private void AddButton_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = "*.exe (Game Executable)|*.exe", Title = "Choose Game Executable" };
            if (dialog.ShowDialog(this) != true)
                return;

            string profile = Path.GetFileNameWithoutExtension(dialog.FileName);
            if (!ProfilesLibrary.HasProfile(profile))
            {
                FrostyMessageBox.Show($"Frosty doesn't know a game called {Path.GetFileName(dialog.FileName)}.", BoxTitle);
                return;
            }
            if (GameOf(profile) is FrostyConfiguration known)
            {
                FrostyMessageBox.Show($"{known.GameName} is already in the list.", BoxTitle);
                ShowGame(known);
                return;
            }

            AddGame(profile, Path.GetDirectoryName(dialog.FileName));
            ApplyCategories();
            ShowGame(GameOf(profile));
        }

        private void ShowGame(FrostyConfiguration game)
        {
            GameList.SelectedItem = game;
            if (game != null)
                GameList.ScrollIntoView(game);
        }

        private void ModifyButton_Click(object sender, RoutedEventArgs e)
        {
            if (PickedGame is FrostyConfiguration game && ChangeFolder(game.ProfileName, game.GameName))
                RefreshGames();
        }

        private bool ChangeFolder(string profile, string name)
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = $"*.exe (Game Executable)|{profile}.exe", Title = $"Choose {name} Game Executable" };
            if (dialog.ShowDialog(this) != true)
                return false;

            Config.Add("GamePath", Path.GetDirectoryName(dialog.FileName), ConfigScope.Game, profile);
            Config.Save();
            return true;
        }

        private void RemoveButton_Click(object sender, RoutedEventArgs e)
        {
            if (!(PickedGame is FrostyConfiguration game))
                return;
            if (FrostyMessageBox.Show($"Are you sure you want to remove {game.GameName} from the list?\n\nThis deletes its bookmarks and its list of recent projects. Your project files and the game stay.\n\nIf the game was only moved, click No and use Modify, which keeps everything.", BoxTitle, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;

            Config.RemoveGame(game.ProfileName);
            Config.Save();
            // by name: a scan that ends meanwhile fills the list anew
            games.Remove(GameOf(game.ProfileName));
            ApplyCategories();
        }

        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
        {
            if (!(PickedGame is FrostyConfiguration game))
                return;
            if (Directory.Exists(game.GamePath))
                Process.Start("explorer.exe", $"\"{game.GamePath.TrimEnd('\\')}\"");
            else
                FrostyMessageBox.Show($"The folder for {game.GameName} could not be found.\n\n{game.GamePath}", BoxTitle);
        }

        private bool isScanning;

        private async Task FindGames()
        {
            if (isScanning)
                return;
            isScanning = true;
            try
            {
                Dictionary<string, string> found = await Task.Run(() => GameFinder.Find());
                foreach (KeyValuePair<string, string> game in found.Where(game => GameOf(game.Key) == null))
                    AddGame(game.Key, game.Value);
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Scan for games: {0}", e.Message);
            }
            finally
            {
                isScanning = false;
            }

            FrostyConfiguration picked = PickedGame;
            ApplyCategories();
            GameList.SelectedItem = picked;
            UpdateGameInfo();
        }

        private async void ScanForGames()
        {
            int before = games.Count;
            await FindGames();
            if (!IsVisible)
                return;
            int added = games.Count - before;
            FrostyMessageBox.Show(added == 0 ? "No other games were found. Add Game picks one by its .exe file." : added == 1 ? "1 game was added to the list." : $"{added} games were added to the list.", BoxTitle);
        }

        #endregion
    }
}
