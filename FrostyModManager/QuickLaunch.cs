using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Windows;
using Frosty.ModSupport;
using FrostyModManager.Controls;
using FrostySdk;
using FrostySdk.Managers;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace FrostyModManager
{
    // [Fork] Launch on the Load Profile window and desktop shortcuts: starts the game with a pack when ModData is already built, without loading the cache or the mod list
    public static class QuickLaunch
    {
        public enum Result
        {
            Launched,
            NeedsBuild,
            Cancelled
        }

        // plugins stay loaded for the first game launched this way, so another game or the Mod Manager itself needs a fresh Frosty
        public static string LoadedProfile { get; private set; }

        private static string ModsFolder()
        {
            string custom = Config.Get<string>("CustomModsDirectory", "");
            if (Config.Get<bool>("UseCustomModsDirectory", false) && Directory.Exists(custom))
                return new DirectoryInfo(Path.Combine(custom, ProfilesLibrary.ProfileName)).FullName;
            return new DirectoryInfo(Path.Combine("Mods", ProfilesLibrary.ProfileName)).FullName;
        }

        // the pack the Mod Manager opens with
        public static string SelectedPack()
        {
            List<string> packs = Config.EnumerateKeys(ConfigScope.Pack).ToList();
            string selected = Config.Get<string>("SelectedPack", "", ConfigScope.Game);
            return packs.Contains(selected) ? selected : packs.FirstOrDefault() ?? "Default";
        }

        // the pack's enabled mods that are still in the mods folder, in the order they are applied
        public static List<string> AppliedMods(string pack)
        {
            List<string> mods = new List<string>();
            string folder = ModsFolder();
            foreach (string entry in Config.Get(pack, "", ConfigScope.Pack).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] pair = entry.Split(new[] { ':' }, StringSplitOptions.RemoveEmptyEntries);
                if (pair.Length == 2 && bool.TryParse(pair[1], out bool enabled) && enabled && File.Exists(Path.Combine(folder, pair[0])))
                    mods.Add(pair[0]);
            }
            return mods;
        }

        // the EA app signs you out when a second game is launched while one is running, so the running one is ended first if the player agrees
        public static bool EndOtherGames(string profile, string nextGame, IEnumerable<KeyValuePair<string, string>> games)
        {
            foreach (KeyValuePair<string, string> other in games.Where(x => x.Key != profile && IsRunning(x.Key)).ToList())
            {
                bool ended = false;
                FrostyTaskWindow.Show("Launching", "", (task) =>
                {
                    ended = new FrostyModExecutor { Logger = task.TaskLogger }.EndRunningGame(true, other.Key, other.Value, nextGame);

                    // the EA app needs a moment after a game closes
                    if (ended)
                    {
                        task.Update("Waiting a moment before launching");
                        Thread.Sleep(3000);
                    }
                });
                if (!ended)
                    return false;
            }
            return true;
        }

        public static bool IsRunning(string processName)
        {
            Process[] processes = Process.GetProcessesByName(processName);
            foreach (Process process in processes)
                process.Dispose();
            return processes.Length > 0;
        }

        public static Result Launch(string pack, List<string> mods)
        {
            Result result = Result.Cancelled;
            string packFolder = pack.CleanPackName();
            string modsFolder = ModsFolder();
            string args = (Config.Get<string>("CommandLineArgs", "", ConfigScope.Game) + " " + App.LaunchArgs).Trim();
            CancellationTokenSource cancelToken = new CancellationTokenSource();

            SplashHeader header = null;
            if (ModManagerOptionsData.IsDetailedProgressView())
            {
                header = new SplashHeader();
                header.ShowProfile();
            }

            FrostyTaskWindow.ShowWithHeader("Launching", "", header, (task) =>
            {
                bool checking = true;
                bool launching = false;
                try
                {
                    FileSystemManager fs = new FileSystemManager(Config.Get<string>("GamePath", "", ConfigScope.Game));
                    foreach (FileSystemSource source in ProfilesLibrary.Sources)
                        fs.AddSource(source.Path, source.SubDirs);
                    fs.Initialize(KeyManager.Instance.GetKey("Key1"));

                    FrostyModExecutor check = new FrostyModExecutor { CheckOnly = true };
                    if (check.Run(fs, cancelToken.Token, task.TaskLogger, modsFolder, packFolder, args, mods.ToArray()) != 0)
                    {
                        App.Logger.Log("ModData for pack {0} needs building, so the Mod Manager loads first", pack);
                        result = Result.NeedsBuild;
                        return;
                    }

                    checking = false;

                    // asked before the plugins load, so Cancel leaves Frosty as it was
                    bool cancelled = false;
                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        cancelled = !GameWarnings.ConfirmCryptBaseMissing(task, fs.BasePath, "Launch") || !MainWindow.AskDaiSavePatchVersion();
                        if (!cancelled)
                            MainWindow.AskSteamNoRestart();
                        Config.Save();
                    });
                    if (cancelled)
                    {
                        App.Logger.Log("Launch Cancelled");
                        return;
                    }

                    // set before the plugins load: DatapathFix reads the game folder as it loads
                    Frosty.Core.App.FileSystemManager = fs;
                    App.SelectedPack = packFolder;
                    if (LoadedProfile == null)
                    {
                        LoadedProfile = ProfilesLibrary.ProfileName;
                        TypeLibrary.Initialize();
                        App.PluginManager.Initialize();
                        DiagnosticReport.LogProfile();
                    }

                    launching = true;
                    App.PluginManager.RunPreLaunchActions(task.TaskLogger, PluginManagerType.ModManager, cancelToken.Token);

                    FrostyModExecutor executor = new FrostyModExecutor { NoBuild = true };
                    int retCode = executor.Run(fs, cancelToken.Token, task.TaskLogger, modsFolder, packFolder, args, mods.ToArray());
                    if (executor.NeedsBuild)
                    {
                        result = Result.NeedsBuild;
                        return;
                    }

                    // nothing was launched, so Launch Platform must not wait for the game
                    if (retCode != 0 && !FrostyModExecutor.IsGameRunning())
                        cancelToken.Cancel();

                    App.PluginManager.RunPostLaunchActions(task.TaskLogger, PluginManagerType.ModManager, cancelToken.Token);
                    if (retCode == 0)
                        result = Result.Launched;
                }
                catch (OperationCanceledException)
                {
                    if (launching)
                        App.PluginManager.RunPostLaunchActions(task.TaskLogger, PluginManagerType.ModManager, cancelToken.Token);
                    App.Logger.Log("Launch Cancelled");
                }
                catch (Exception e)
                {
                    App.Logger.LogError("Quick launch failed: {0}", e.Message);
                    DiagnosticLog.Log("Quick launch failed: " + e);

                    // the Mod Manager shows what is wrong with the game folder or ModData
                    if (checking)
                        result = Result.NeedsBuild;
                    else
                        FrostyMessageBox.Show($"The game couldn't be launched.\r\n\r\n{e.Message}", "Universal Frosty Mod Manager");
                }
            }, showCancelButton: true, cancelCallback: (task) => cancelToken.Cancel());

            return result;
        }
    }
}
