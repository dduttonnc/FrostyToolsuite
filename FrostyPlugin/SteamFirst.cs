using Frosty.Core.Windows;
using FrostySdk;
using FrostySdk.Interfaces;
using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Frosty.Core
{
    // [DS fix] Frosty starts Dead Space's exe itself, and the game stops with "Unable to initialize SteamAPI" if Steam isn't up and signed in by then
    public static class SteamFirst
    {
        public const int DefaultWaitSeconds = 60;
        public const int MinWaitSeconds = 5;
        public const int MaxWaitSeconds = 600;

        // Steam answers games a moment after it signs in
        private const int SettleSeconds = 3;
        private const int GoneSeconds = 5;

        private const string SteamKey = @"HKEY_CURRENT_USER\Software\Valve\Steam";
        private const string ActiveProcessKey = SteamKey + @"\ActiveProcess";

        // an EA app copy doesn't have the file; on Linux, Steam runs outside Frosty's Proton setup
        public static bool IsSteamCopy(string gamePath)
        {
            try
            {
                return !WineSupport.IsWine && File.Exists(Path.Combine(gamePath ?? "", "steam_api64.dll"));
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static int ClampWait(int seconds) => Math.Max(MinWaitSeconds, Math.Min(MaxWaitSeconds, seconds));

        // returns once Steam is signed in or the longest wait is over; the game is launched either way
        public static void Wait(string gamePath, ILogger logger, CancellationToken cancelToken)
        {
            if (!IsSteamCopy(gamePath))
                return;
            if (!Config.Get<bool>(DeadSpaceOptionsData.SteamFirstKey, true, ConfigScope.Game))
            {
                DiagnosticLog.Log("Launch Steam First is off");
                return;
            }

            bool running = FindSteam(out bool ready);
            if (ready)
            {
                DiagnosticLog.Log("Launch Steam First: Steam is running and signed in");
                return;
            }

            if (running)
                App.Logger.Log("Launch Steam First: Steam is open but not signed in yet, waiting for it");
            else if (!Start())
                return;

            int longest = ClampWait(Config.Get<int>(DeadSpaceOptionsData.SteamWaitKey, DefaultWaitSeconds, ConfigScope.Game));
            bool startedAgain = false;
            Stopwatch gone = new Stopwatch();
            Stopwatch watch = Stopwatch.StartNew();
            while (true)
            {
                running = FindSteam(out ready);
                if (ready)
                    break;

                if (watch.Elapsed.TotalSeconds >= longest)
                {
                    App.Logger.LogWarning("Launch Steam First: Steam wasn't signed in after {0} seconds, launching anyway. If Dead Space can't start, sign in to Steam or raise Longest Wait for Steam in Options > Dead Space.", longest);
                    return;
                }

                // Steam was still closing when Launch was clicked; an update also closes it, but only for a moment
                if (running)
                    gone.Reset();
                else
                    gone.Start();
                if (!startedAgain && gone.Elapsed.TotalSeconds >= GoneSeconds)
                {
                    startedAgain = true;
                    if (!Start())
                        return;
                }

                logger.Log($"Waiting for Steam to sign in ({(int)watch.Elapsed.TotalSeconds}s)");
                Pause(500, cancelToken);
            }

            App.Logger.Log("Launch Steam First: Steam signed in after {0:0.0} seconds", watch.Elapsed.TotalSeconds);
            logger.Log("Steam is ready");
            Pause(SettleSeconds * 1000, cancelToken);
        }

        private static void Pause(int milliseconds, CancellationToken cancelToken)
        {
            cancelToken.WaitHandle.WaitOne(milliseconds);
            cancelToken.ThrowIfCancellationRequested();
        }

        private static bool Start()
        {
            string exe = FindExe();
            if (exe == null)
            {
                App.Logger.LogWarning("Launch Steam First: couldn't find Steam on this PC. If Dead Space can't start, start Steam and launch again.");
                return false;
            }

            App.Logger.Log("Launch Steam First: starting Steam");
            try
            {
                // -silent keeps Steam's main window from opening over the game
                using (Process.Start(new ProcessStartInfo(exe, "-silent") { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) }))
                {
                }
                return true;
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Launch Steam First: couldn't start Steam ({0}). If Dead Space can't start, start Steam and launch again.", e.Message);
                return false;
            }
        }

        private static string FindExe()
        {
            string[] candidates =
            {
                ReadValue(SteamKey, "SteamExe") as string,
                ExeIn(ReadValue(SteamKey, "SteamPath") as string),
                ExeIn(ReadValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath") as string),
            };
            foreach (string candidate in candidates)
            {
                if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate))
                    return Path.GetFullPath(candidate);
            }
            return null;
        }

        private static string ExeIn(string folder) => string.IsNullOrEmpty(folder) ? null : folder.TrimEnd('\\', '/') + "\\steam.exe";

        // only this Windows session's Steam counts
        private static bool FindSteam(out bool ready)
        {
            ready = false;
            bool found = false;

            // ActiveUser is 0 while Steam starts, at its sign-in window and after it closes; the pid rules out values left by a crash
            bool signedIn = ReadValue(ActiveProcessKey, "ActiveUser") is int user && user != 0;
            int activePid = ReadValue(ActiveProcessKey, "pid") is int pid ? pid : 0;
            using (Process current = Process.GetCurrentProcess())
            {
                foreach (Process process in Process.GetProcessesByName("steam"))
                {
                    using (process)
                    {
                        try
                        {
                            if (process.SessionId != current.SessionId)
                                continue;
                            found = true;
                            ready |= signedIn && process.Id == activePid;
                        }
                        catch (Exception)
                        {
                        }
                    }
                }
            }
            return found;
        }

        private static object ReadValue(string key, string name)
        {
            try
            {
                return Registry.GetValue(key, name, null);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
