using Frosty.Controls;
using Frosty.Core;
using Frosty.ModSupport;
using FrostySdk;
using FrostySdk.Interfaces;
using LaunchPlatformPlugin.Options;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace LaunchPlatformPlugin.Actions
{
    public abstract class Platform
    {
        /// <summary>
        /// The installation path of the platform.
        /// </summary>
        public string Path { get; set; }

        /// <summary>
        /// The name of the process when opened.
        /// </summary>
        public abstract string ProcessName { get; }

        /// <summary>
        /// The registry key for the platform, used to get the installation path.
        /// </summary>
        public abstract string RegistryKey { get; }

        /// <summary>
        /// The registry value for the platform, used to get the installation path.
        /// </summary>
        public abstract string RegistryValue { get; }

        /// <summary>
        /// Appended onto the registry path if it doesn't include the direct executable path.
        /// </summary>
        public abstract string AdditionalExecutablePath { get; }
    }

    public class OriginPlatform : Platform
    {
        public override string ProcessName => "Origin";
        public override string RegistryKey => "Electronic Arts\\EA Core";
        public override string RegistryValue => "EADM6InstallDir";
        public override string AdditionalExecutablePath => "\\Origin.exe";
    }
    public class EADesktopPlatform : Platform
    {
        public override string ProcessName => "EADesktop";
        public override string RegistryKey => "Electronic Arts\\EA Desktop";
        public override string RegistryValue => "DesktopAppPath";
        public override string AdditionalExecutablePath => "";
    }
    public class SteamPlatform : Platform
    {
        public override string ProcessName => "steam";
        public override string RegistryKey => "Valve\\Steam";
        public override string RegistryValue => "InstallPath";
        public override string AdditionalExecutablePath => "\\steam.exe";
    }
    public class EpicGamesPlatform : Platform
    {
        public override string ProcessName => "EpicGamesLauncher";
        public override string RegistryKey => "EpicGames\\Unreal Engine";
        public override string RegistryValue => "INSTALLDIR";
        public override string AdditionalExecutablePath => "\\Launcher\\Portal\\Binaries\\Win32\\EpicGamesLauncher.exe";
    }

    public class LaunchExecutionAction : ExecutionAction
    {

        private readonly Dictionary<LaunchPlatform, Platform> m_platforms = new Dictionary<LaunchPlatform, Platform>
        {
            { LaunchPlatform.Origin, new OriginPlatform() },
            { LaunchPlatform.EADesktop, new EADesktopPlatform() },
            { LaunchPlatform.Steam, new SteamPlatform() },
            { LaunchPlatform.EpicGamesLauncher, new EpicGamesPlatform() },
        };
        private Platform m_selectedPlatform;
        private bool m_shouldRelaunchPlatform = false;
        private int m_launchId;
        private readonly object m_launchLock = new object();

        // the EA app or Steam can relaunch the game after its first process closes, once the EA app has started and signed in
        private const int RelaunchWaitSeconds = 180;
        private const int ClosedWaitSeconds = 10;
        private const int PlayedSeconds = 30;

        // the launcher may still be updating or signing in when Frosty stops waiting for the game
        private const int SlowLauncherSeconds = 900;

        // [Fork] the launch waited forever when the launcher or the game didn't start, or hung while starting
        private const int PlatformWaitSeconds = 180;
        private const int IdleWaitSeconds = 30;

        // the EA app starts the game within seconds, unless it's stuck
        private const int AskRestartSeconds = 60;
        private const int CloseWaitMilliseconds = 5000;

        public LaunchExecutionAction()
        {
            ApplyDefaults();
        }

        public override Action<ILogger, PluginManagerType, CancellationToken> PreLaunchAction => new Action<ILogger, PluginManagerType, CancellationToken>((ILogger logger, PluginManagerType type, CancellationToken cancelToken) =>
        {
            // a watcher from the last launch must not close the launchers this one uses
            lock (m_launchLock)
                m_launchId++;

            m_selectedPlatform = null;

            // DatapathFix may have been turned off since the game was loaded
            ApplyDefaults();

            // only run platform launch system when PlatformLaunchingEnabled is true
            if (Config.Get("PlatformLaunchingEnabled", false, ConfigScope.Game))
            {
                if (IsDatapathFixEnabled())
                {
                    App.Logger.LogWarning("Launch Platform skipped: DatapathFix is enabled for this game, and the two can't be used together");
                    return;
                }

                var platform = (LaunchPlatform)Enum.Parse(typeof(LaunchPlatform), Config.Get("Platform", "Origin", ConfigScope.Game));
                Platform selected = m_platforms[platform];

                // get platform path
                selected.Path = FindPlatformPath(selected);
                if (!File.Exists(selected.Path))
                {
                    App.Logger.LogWarning("Launch Platform skipped: {0} wasn't found on this PC. Pick another platform in Options > Launch Options, or turn Platform Launching off", platform);
                    return;
                }
                m_selectedPlatform = selected;

                // check if platform is already launched
                logger.Log("Checking if platform is executing");
                Process process = GetProcessByName(m_platforms[platform].ProcessName);
                m_shouldRelaunchPlatform = Config.Get("ShouldRelaunchPlatform", false, ConfigScope.Game) || process != null;

                // kill all the other platform processes
                KillPlatformProcesses();

                try
                {
                    StartPlatform(platform, logger, cancelToken);
                }
                catch (OperationCanceledException)
                {
                }
            }
        });

        private void StartPlatform(LaunchPlatform platform, ILogger logger, CancellationToken cancelToken)
        {
            logger.Log("Executing platform with custom enviroment");
            // origin doesn't need these modifications to launch with mods
            if (platform != LaunchPlatform.Origin)
            {
                // run platfrom with the needed environmental variables
                string modPath = $"ModData\\{App.SelectedPack}";
                // [Fork] App.FileSystem is now App.FileSystemManager; the 1.0.6.3 DLL crashed on the old name
                RunPlatformProcess(m_selectedPlatform.Path, App.FileSystemManager.BasePath + modPath);
            }
            else
            {
                // run origin like normal
                FrostyModExecutor.ExecuteProcess(m_selectedPlatform.Path, "");
            }

            logger.Log("Waiting for platform");
            if (WaitForProcess(m_selectedPlatform.ProcessName, cancelToken, Stopwatch.StartNew(), PlatformWaitSeconds, true, logger) == null)
                App.Logger.LogWarning("Launch Platform: {0} didn't start within {1} seconds, launching the game anyway", m_selectedPlatform.ProcessName, PlatformWaitSeconds);
        }

        // [Fork] after many launches the EA app can get stuck and never start the game
        private void AskRestartEaApp(ILogger logger, CancellationToken cancelToken, ref bool ask)
        {
            string gameName = ProfilesLibrary.ProfileName;
            MessageBoxResult answer = FrostyMessageBox.ShowYesNo("The game hasn't started after a minute, so the EA app may be stuck.\r\n\r\nDo you want Frosty to restart the EA app and launch the game again? If the EA app is still updating or signing in, keep waiting.",
                "Game Not Started", "Restart EA App", "Keep Waiting", () => cancelToken.IsCancellationRequested || IsGameRunning(gameName));
            cancelToken.ThrowIfCancellationRequested();

            // closing the EA app would close the game too
            if (answer == MessageBoxResult.Yes && IsGameRunning(gameName))
                return;

            if (answer != MessageBoxResult.Yes)
            {
                ask = answer == MessageBoxResult.None;
                return;
            }

            App.Logger.Log("Restarting the EA app and launching the game again");
            logger.Log("Restarting the EA app");
            if (!KillPlatformProcess(LaunchPlatform.EADesktop))
            {
                ask = false;
                return;
            }

            StartPlatform(LaunchPlatform.EADesktop, logger, cancelToken);
            cancelToken.ThrowIfCancellationRequested();
            if (!IsGameRunning(gameName))
                FrostyModExecutor.LaunchGameAgain();
        }

        public override Action<ILogger, PluginManagerType, CancellationToken> PostLaunchAction => new Action<ILogger, PluginManagerType, CancellationToken>((ILogger logger, PluginManagerType type, CancellationToken cancelToken) =>
        {
            // only run platform launch system when PlatformLaunchingEnabled is true
            if (Config.Get("PlatformLaunchingEnabled", false, ConfigScope.Game) && !IsDatapathFixEnabled() && m_selectedPlatform != null)
            {
                var platform = (LaunchPlatform)Enum.Parse(typeof(LaunchPlatform), Config.Get("Platform", "Origin", ConfigScope.Game));

                // origin doesn't need these modifications to launch with mods
                if (platform != LaunchPlatform.Origin)
                {
                    logger.Log("Waiting for game to launch");

                    // find game process to check when it closes
                    try
                    {
                        Process gameProcess = null;
                        Stopwatch watch = Stopwatch.StartNew();
                        bool ask = platform == LaunchPlatform.EADesktop && FrostyModExecutor.CanLaunchGameAgain && !WineSupport.IsWine;

                        // needed to weed out false launch by Steam
                        while (gameProcess == null || HasExited(gameProcess))
                        {
                            gameProcess = WaitForProcess(ProfilesLibrary.ProfileName, cancelToken, watch, ask ? AskRestartSeconds : RelaunchWaitSeconds, false, logger);
                            if (gameProcess == null)
                            {
                                if (ask)
                                {
                                    AskRestartEaApp(logger, cancelToken, ref ask);
                                    logger.Log("Waiting for game to launch");
                                    watch.Restart();
                                    continue;
                                }

                                App.Logger.LogWarning("Launch Platform: the game still isn't running after {0} seconds, so Frosty stopped waiting for it", RelaunchWaitSeconds);
                                break;
                            }

                            // the EA app may be about to start the next one
                            if (HasExited(gameProcess))
                                watch.Restart();
                        }

                        // [Fork] watching only this process closed Steam and the EA app as soon as it handed the launch over to them
                        int launchId = Volatile.Read(ref m_launchId);
                        string gameName = ProfilesLibrary.ProfileName;
                        Platform selectedPlatform = m_selectedPlatform;
                        bool relaunch = m_shouldRelaunchPlatform;
                        bool found = gameProcess != null;
                        new Thread(() =>
                        {
                            try
                            {
                                CloseLaunchersAfterGame(gameName, launchId, selectedPlatform, relaunch, found);
                            }
                            catch (Exception e)
                            {
                                // an exception on this thread would close Frosty
                                App.Logger.LogWarning("Launch Platform couldn't close the launchers: {0}", e.Message);
                            }
                        }) { IsBackground = true, Name = "Launch Platform game watcher" }.Start();

                    }
                    catch (OperationCanceledException)
                    {
                    }
                }
            }
        });

        // [Fork] DatapathFix relaunches the game through its stub exe; closing the launchers when the stub exits breaks that relaunch
        private static bool IsDatapathFixEnabled()
        {
            return Config.Get("DatapathFixEnabled", false)
                && App.PluginManager.ExecutionActions.Any(a => a.GetType().FullName == "DatapathFixPlugin.Actions.LaunchExecutionAction");
        }

        // Closes and relaunches platform process without the environmental variables, once no copy of the game is running
        private void CloseLaunchersAfterGame(string gameName, int launchId, Platform selectedPlatform, bool relaunch, bool found)
        {
            Stopwatch notRunning = Stopwatch.StartNew();
            Stopwatch running = new Stopwatch();
            bool played = false;
            int startSeconds = found ? RelaunchWaitSeconds : SlowLauncherSeconds;

            while (notRunning.Elapsed.TotalSeconds < (played ? ClosedWaitSeconds : startSeconds))
            {
                Thread.Sleep(1000);

                if (launchId != Volatile.Read(ref m_launchId))
                    return;

                if (IsGameRunning(gameName))
                {
                    notRunning.Restart();
                    running.Start();
                    found = true;
                    startSeconds = RelaunchWaitSeconds;
                    played |= running.Elapsed.TotalSeconds >= PlayedSeconds;
                }
                else
                {
                    running.Reset();
                }
            }

            // the player may be using the launcher for something else by now
            if (!found)
                return;

            lock (m_launchLock)
            {
                // a newer launch has taken over the launchers
                if (launchId != m_launchId)
                    return;

                string reason = played ? $"{gameName} closed" : $"{gameName} hasn't run for {startSeconds}s";
                DiagnosticLog.Log($"Launch Platform: {reason}, closing the launchers{(relaunch ? " and starting " + selectedPlatform.ProcessName + " again" : "")}");
                KillPlatformProcesses();
                if (relaunch)
                {
                    FrostyModExecutor.ExecuteProcess(selectedPlatform.Path, "");
                }
            }
        }

        private static bool HasExited(Process process)
        {
            try
            {
                return process.HasExited;
            }
            catch (Win32Exception)
            {
                // Windows doesn't let Frosty look at a game that runs as admin
                return false;
            }
        }

        private static bool IsGameRunning(string name)
        {
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    try
                    {
                        if (process.ProcessName.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                    catch (Exception)
                    {
                    }
                }
            }
            return false;
        }

        private void RunPlatformProcess(string platformPath, string gamePath)
        {
            // add environmental variables
            Dictionary<string, string> env = new Dictionary<string, string>();
            env.Add("GAME_DATA_DIR", gamePath);

            // open platform process
            FrostyModExecutor.ExecuteProcess(platformPath, "", false, false, env);
        }

        private static string FindPlatformPath(Platform platform)
        {
            using (RegistryKey lmKey = Registry.LocalMachine.OpenSubKey($"SOFTWARE\\WOW6432Node\\{platform.RegistryKey}"))
            {
                return (lmKey != null ? (string)lmKey.GetValue(platform.RegistryValue) : null) + platform.AdditionalExecutablePath;
            }
        }

        internal static bool IsEaAppInstalled()
        {
            return File.Exists(FindPlatformPath(new EADesktopPlatform()));
        }

        private static void ApplyDefaults()
        {
            try
            {
                LaunchDefaults.Apply();
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Launch Platform couldn't check its settings: {0}", e.Message);
            }
        }

        private Process GetProcessByName(string name)
        {
            Process[] processes = Process.GetProcessesByName(name);
            if (processes.Length > 0)
            {
                return processes[0];
            }
            else
            {
                return null;
            }
        }

        // null once 'watch' reaches the longest wait
        private Process WaitForProcess(string name, CancellationToken cancelToken, Stopwatch watch, int longestSeconds, bool exactMatch = false, ILogger logger = null)
        {
            Process foundProcess = null;
            while (watch.Elapsed.TotalSeconds < longestSeconds)
            {
                cancelToken.ThrowIfCancellationRequested();

                foreach (var process in Process.GetProcesses())
                {
                    try
                    {
                        cancelToken.ThrowIfCancellationRequested();

                        if (process.ProcessName.StartsWith(name, StringComparison.OrdinalIgnoreCase) &&
                            (!exactMatch || process.ProcessName.Equals(name, StringComparison.OrdinalIgnoreCase)))
                        {
                            foundProcess = process;
                            break;
                        }
                    }
                    catch (Exception)
                    {
                    }
                }

                if (foundProcess != null)
                {
                    logger?.Log($"Waiting for {foundProcess.ProcessName}");
                    try
                    {
                        Stopwatch idleWatch = Stopwatch.StartNew();
                        while (!foundProcess.WaitForInputIdle(250) && !HasExited(foundProcess) && idleWatch.Elapsed.TotalSeconds < IdleWaitSeconds)
                            cancelToken.ThrowIfCancellationRequested();
                    }
                    catch (Exception e) when (e is InvalidOperationException || e is Win32Exception)
                    {
                        // not a graphic UI, or Windows doesn't let Frosty look at it
                    }

                    return foundProcess;
                }

                Thread.Sleep(100);
            }
            return null;
        }

        // false when it's still running, e.g. started as admin
        private bool KillPlatformProcess(LaunchPlatform platform)
        {
            string name = m_platforms[platform].ProcessName;
            bool closed = true;
            foreach (Process process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    try
                    {
                        // another Windows user's launcher
                        if (process.SessionId != Process.GetCurrentProcess().SessionId)
                            continue;

                        try
                        {
                            process.Kill();
                        }
                        catch (Win32Exception)
                        {
                            // may be closing already
                        }

                        // [Fork] a launcher started while the old one is still closing hands over to that one
                        closed &= process.WaitForExit(CloseWaitMilliseconds);
                    }
                    catch (InvalidOperationException)
                    {
                        // already closed
                    }
                    catch (Win32Exception)
                    {
                        closed = false;
                    }
                }
            }

            if (!closed)
                App.Logger.LogWarning("Launch Platform couldn't close {0}. If the game doesn't start or has no mods, close it yourself and launch again", name);
            return closed;
        }

        private void KillPlatformProcesses()
        {
            KillPlatformProcess(LaunchPlatform.Origin);
            // [Fork] an EA app copy has nothing to do with Steam, which may be in use for something else
            if (m_selectedPlatform != m_platforms[LaunchPlatform.EADesktop] || !LaunchDefaults.IsEaAppCopy())
                KillPlatformProcess(LaunchPlatform.Steam);
            KillPlatformProcess(LaunchPlatform.EpicGamesLauncher);
            KillPlatformProcess(LaunchPlatform.EADesktop);
        }
    }
}
