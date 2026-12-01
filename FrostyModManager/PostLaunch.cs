using Frosty.Core;
using Frosty.Core.Windows;
using FrostySdk;
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace FrostyModManager
{
    // [DAI fix] Post Launch Behavior option: what Frosty's window does once the game has been launched
    public static class PostLaunch
    {
        // the Launch Platform watcher can wait this long for the game to come back after its first process closes
        private const int NeverPlayedWaitSeconds = 190;
        private const int ClosedWaitSeconds = 20;
        private const int PlayedSeconds = 30;

        public static void Apply(Window window, string profile, Action launchAgain)
        {
            switch (ModManagerOptionsData.GetPostLaunchBehavior())
            {
                case ModManagerOptionsData.PostLaunchNothing:
                    break;

                case ModManagerOptionsData.PostLaunchTerminate:
                    if (NeededWhileGameRuns())
                    {
                        App.Logger.Log("Frosty stays open in the background and closes after {0} does", ProfilesLibrary.DisplayName);
                        window.Hide();
                        CloseAfterGame(window, profile);
                    }
                    else
                    {
                        window.Close();
                    }
                    break;

                case ModManagerOptionsData.PostLaunchTray:
                    TrayIcon.Show(window, ProfilesLibrary.DisplayName, launchAgain);
                    break;

                default:
                    window.WindowState = WindowState.Minimized;
                    break;
            }
        }

        // once the game closes, Launch Platform closes the launchers, Dead Space saves its add-on files and Diagnostic Logging records how the game exited
        public static bool NeededWhileGameRuns()
        {
            return DiagnosticLog.Enabled
                || Config.Get("PlatformLaunchingEnabled", false, ConfigScope.Game)
                || ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace);
        }

        private static IDisposable waitingMark;

        // closes the window, and Frosty with it, when the game has been gone for a while
        public static void CloseAfterGame(Window window, string profile)
        {
            waitingMark = InstanceMarks.Set(InstanceMarks.WaitingForGame);
            Stopwatch sinceSeen = Stopwatch.StartNew();
            Stopwatch running = new Stopwatch();
            bool played = false;

            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (s, e) =>
            {
                if (QuickLaunch.IsRunning(profile))
                {
                    sinceSeen.Restart();
                    running.Start();
                    played |= running.Elapsed.TotalSeconds >= PlayedSeconds;
                    return;
                }

                running.Reset();
                if (sinceSeen.Elapsed.TotalSeconds >= (played ? ClosedWaitSeconds : NeverPlayedWaitSeconds))
                {
                    timer.Stop();
                    App.Logger.Log("{0} closed, Frosty is closing too", profile);
                    window.Close();
                    // nothing left open or hidden may keep Frosty running
                    Application.Current?.Shutdown();
                }
            };
            timer.Start();
        }
    }
}
