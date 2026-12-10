using Frosty.Controls;
using Frosty.Core;
using FrostyModManager.Windows;
using FrostySdk;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace FrostyModManager
{
    // [DAI fix] Tools > Create Desktop Shortcut: the shortcut starts Frosty with -shortcut "<profile>" "<pack>", which quick launches the game without the Load Profile window
    public static class DesktopShortcut
    {
        public const string Argument = "-shortcut";

        private static Window host;

        public static void Create(string pack)
        {
            string profile = ProfilesLibrary.ProfileName;
            string game = GameName();
            string name = pack == "Default" ? $"{game} (Frosty Mods)" : $"{game} (Frosty Mods - {pack})";
            name = string.Join("", name.Split(Path.GetInvalidFileNameChars()));

            try
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name + ".lnk");
                if (File.Exists(path) && FrostyMessageBox.Show($"\"{name}\" is already on your desktop.\r\n\r\nReplace it?", "Universal Frosty Mod Manager", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                    return;

                string frosty = Assembly.GetEntryAssembly().Location;
                string gameExe = GameExe(profile);

                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(shellType);
                object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                try
                {
                    Type linkType = link.GetType();
                    linkType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { frosty });
                    linkType.InvokeMember("Arguments", BindingFlags.SetProperty, null, link, new object[] { $"{Argument} {Quote(profile)} {Quote(pack)}" });
                    linkType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(frosty) });
                    linkType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { (File.Exists(gameExe) ? gameExe : frosty) + ",0" });
                    linkType.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { $"Launches {game} with the Frosty pack \"{pack}\"" });
                    linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
                }
                finally
                {
                    Marshal.FinalReleaseComObject(link);
                    Marshal.FinalReleaseComObject(shell);
                }

                App.Logger.Log("Desktop shortcut created: {0}", path);
                FrostyMessageBox.Show($"\"{name}\" was added to your desktop.\r\n\r\nIt launches {game} with the \"{pack}\" pack. If ModData needs building, the Mod Manager opens first, builds it and then launches the game.", "Universal Frosty Mod Manager");
            }
            catch (Exception e)
            {
                App.Logger.LogError("The desktop shortcut couldn't be created: {0}", e.Message);
                FrostyMessageBox.Show($"The desktop shortcut couldn't be created.\r\n\r\n{e.Message}", "Universal Frosty Mod Manager");
            }
        }

        // started from a shortcut: only the Launching window shows
        public static void Run(string profile, string pack)
        {
            host = new Window
            {
                Title = "Universal Frosty Mod Manager",
                Icon = BitmapFrame.Create(new Uri("pack://application:,,,/FrostyCore;component/AppIcon.ico")),
                Width = 1,
                Height = 1,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = System.Windows.Media.Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                TaskbarItemInfo = new TaskbarItemInfo()
            };
            Application.Current.MainWindow = host;
            host.Show();

            try
            {
                if (!Launch(profile, pack))
                    Exit();
            }
            catch (Exception e)
            {
                App.Logger.LogError("Launch from the desktop shortcut failed: {0}", e.Message);
                DiagnosticLog.Log("Launch from the desktop shortcut failed: " + e);
                FrostyMessageBox.Show($"The game couldn't be launched.\r\n\r\n{e.Message}", "Universal Frosty Mod Manager");
                Exit();
            }
        }

        // nothing left open or hidden may keep Frosty running
        private static void Exit()
        {
            host.Close();
            Application.Current?.Shutdown();
        }

        // true while Frosty has more to do: it waits for the game to close or the Mod Manager is opening
        private static bool Launch(string profile, string pack)
        {
            string shortcutHelp = "Open Universal Frosty Mod Manager, pick the game and use Tools > Create Desktop Shortcut to make a new shortcut.";

            profile = Config.GameProfiles.FirstOrDefault(x => x.Equals(profile, StringComparison.OrdinalIgnoreCase)) ?? profile;
            if (!Config.GameProfiles.Contains(profile))
            {
                FrostyMessageBox.Show($"{profile} isn't set up in Frosty any more, so this shortcut can't launch it.\r\n\r\n{shortcutHelp}", "Universal Frosty Mod Manager");
                return false;
            }
            ProfilesLibrary.SelectProfile(profile);

            string game = GameName();
            if (PrelaunchWindow2.IsNotSupported(profile))
            {
                FrostyMessageBox.Show($"{game} isn't supported. {PrelaunchWindow2.NotSupportedReason(profile)}", "Not Supported");
                return false;
            }
            // [GW2 fix] same anti-cheat warning as the Mod Manager's Launch
            if (PrelaunchWindow2.HasAntiCheat(profile) && !GameWarnings.Confirm(null, GameWarnings.AntiCheat, profile, "Anti-cheat", PrelaunchWindow2.AntiCheatWarning(game), null, "Launch"))
                return false;
            string gameExe = GameExe(profile);
            if (!File.Exists(gameExe))
            {
                FrostyMessageBox.Show($"{game} wasn't found where Frosty expects it:\r\n\r\n{gameExe}\r\n\r\nIf the game was moved or uninstalled, open Frosty Mod Manager, select the game in the Load Profile window and click Modify to point it at the new folder. This shortcut then works again.", "Universal Frosty Mod Manager");
                return false;
            }

            if (!Config.EnumerateKeys(ConfigScope.Pack).Contains(pack))
            {
                FrostyMessageBox.Show($"The pack \"{pack}\" this shortcut launches is no longer in Frosty for {game}. It may have been renamed or removed.\r\n\r\n{shortcutHelp}", "Universal Frosty Mod Manager");
                return false;
            }

            host.Title = $"Universal Frosty Mod Manager - {game}";
            App.Logger.Log("Launching {0} with pack {1} from a desktop shortcut", game, pack);

            if (!QuickLaunch.EndOtherGames(profile, game, Config.GameProfiles.Select(x => new KeyValuePair<string, string>(x, ProductName(x)))))
                return false;

            QuickLaunch.Result result = QuickLaunch.Launch(pack, QuickLaunch.AppliedMods(pack));
            switch (result)
            {
                case QuickLaunch.Result.Launched:
                    DiagnosticReport.WatchGame();
                    if (!PostLaunch.NeededWhileGameRuns())
                    {
                        App.Logger.Log("{0} launched, Frosty is closing", game);
                        return false;
                    }

                    // Launch Platform closes the launchers, Dead Space saves its add-on files and Diagnostic Logging records the exit once the game closes
                    App.Logger.Log("Frosty stays open in the background and closes after {0} does", game);
                    host.Hide();
                    PostLaunch.CloseAfterGame(host, profile);
                    return true;

                case QuickLaunch.Result.NeedsBuild:
                    return OpenModManager(profile, pack);
            }
            return false;
        }

        // the Mod Manager builds ModData and then launches, same as Launch on the Load Profile window
        private static bool OpenModManager(string profile, string pack)
        {
            // from here on this is a full Mod Manager; checked before the pack is saved, since a copy that gets ended saves its own settings
            if (!SingleInstance.Check())
                return false;

            Config.Add("SelectedPack", pack, ConfigScope.Game);
            Config.Save();

            // plugins can't be loaded twice, so a fresh Frosty opens the Mod Manager
            if (QuickLaunch.LoadedProfile != null)
            {
                Process.Start(new ProcessStartInfo(Assembly.GetEntryAssembly().Location, $"-profile {Quote(profile)} -loadandplay") { WorkingDirectory = Environment.CurrentDirectory });
                return false;
            }

            App.LaunchAfterLoad = true;
            SplashWindow splash = new SplashWindow();
            Application.Current.MainWindow = splash;
            splash.Show();
            host.Close();
            return true;
        }

        // the name players know, without characters a file name can't have
        private static string GameName()
        {
            return Regex.Replace(ProfilesLibrary.DisplayName.Replace(":", ""), @"\s+", " ").Trim();
        }

        // GetProfileDisplayName would also switch the loaded profile
        private static string ProductName(string profile)
        {
            try
            {
                return new FrostyConfiguration(profile).GameName;
            }
            catch (Exception)
            {
                return profile;
            }
        }

        private static string GameExe(string profile)
        {
            return Path.Combine(Config.Get<string>("GamePath", "", ConfigScope.Game, profile), profile + ".exe");
        }

        // quoted so Windows hands it back unchanged, even with a trailing backslash or a quote inside
        private static string Quote(string value)
        {
            value = Regex.Replace(value, @"(\\*)""", @"$1$1\""");
            value = Regex.Replace(value, @"(\\+)$", "$1$1");
            return "\"" + value + "\"";
        }
    }
}
