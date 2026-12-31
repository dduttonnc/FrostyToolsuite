using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using FrostySdk;
using Microsoft.Win32;

namespace Frosty.Core
{
    // [Fork] DatapathFix swaps the game's exe for a small one and doesn't undo that when a launch fails or it is turned off, so the small one stayed in place
    public static class DatapathFixFiles
    {
        // the plugin's own limit for telling its exe from a game's
        private const long MaxSwappedInSize = 1000000;

        private const int MoveReplaceExisting = 1;
        private const int MoveWriteThrough = 8;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string existingFileName, string newFileName, int flags);

        // the copy found if it loads mods without DatapathFix, null if it needs it or that can't be told
        public static string FindCopyWithoutNeed(string gamePath)
        {
            if (Directory.Exists(Path.Combine(gamePath, ".egstore")))
                return null;

            bool hasAppId = File.Exists(Path.Combine(gamePath, "steam_appid.txt"));
            bool launchesThroughSteam = hasAppId && ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition, ProfileVersion.MassEffectAndromeda);
            if (hasAppId || gamePath.Replace('/', '\\').IndexOf("\\steamapps\\", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // Dead Space ignores -dataPath
                if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
                    return "Steam";

                // the same test as LaunchGame's; in the game's own Proton setup or plain Wine, the game may still go through an EA app there
                if (WineSupport.IsWine)
                {
                    bool isOn = Config.Get("DatapathFixEnabled", false);
                    bool startsInSteam = WineLaunch.IsSteamCopyOutsideItsPrefix(gamePath) && !Config.Get("PlatformLaunchingEnabled", false, ConfigScope.Game)
                        && !(isOn && Config.Get("UseSteamProtocol", false));
                    return startsInSteam || (launchesThroughSteam && !isOn) ? "Steam" : null;
                }

                // Veilguard doesn't use the EA app there; for other games it drops -dataPath
                return launchesThroughSteam || ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) ? "Steam" : null;
            }

            // the EA app installs Epic copies too, and they look the same
            if (!WineSupport.IsWine && Directory.Exists(Path.Combine(gamePath, "__Installer")) && !IsEpicLauncherInstalled())
                return "EA app";
            return null;
        }

        public static bool IsEpicLauncherInstalled()
        {
            try
            {
                foreach (string name in new[] { @"SOFTWARE\WOW6432Node\EpicGames\Unreal Engine", @"SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher", @"SOFTWARE\Classes\com.epicgames.launcher" })
                {
                    using (RegistryKey key = Registry.LocalMachine.OpenSubKey(name))
                    {
                        if (key != null)
                            return true;
                    }
                }
                return Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher"));
            }
            catch (Exception)
            {
                return true;
            }
        }

        // 'used' is false when DatapathFix is off, so another tool's .orig.exe is left alone
        public static void CleanUp(string gamePath, string exeName, bool used)
        {
            string game = Path.Combine(gamePath, exeName);
            string exe = game + ".exe";
            string original = game + ".orig.exe";
            string originalPar = game + ".orig.par";
            string arguments = Path.Combine(gamePath, "tmp");
            try
            {
                if (File.Exists(original))
                {
                    if (IsSwappedIn(original))
                        Delete(original);
                    else if (!File.Exists(exe))
                    {
                        // another Frosty program may be swapping the exe right now
                        Thread.Sleep(2000);
                        if (File.Exists(exe) || !File.Exists(original))
                            return;
                        PutBack(original, exe, 0);
                    }
                    else
                    {
                        bool madeByPlugin = used || File.Exists(originalPar) || IsArgumentsFile(arguments);
                        // an antivirus can leave DatapathFix's exe empty or unreadable
                        if (new FileInfo(exe).Length >= MaxSwappedInSize)
                        {
                            if (madeByPlugin)
                                MoveAway(original, exe);
                        }
                        else if ((madeByPlugin && new FileInfo(original).Length >= MaxSwappedInSize) || IsSwappedIn(exe))
                            PutBack(original, exe, MoveReplaceExisting);
                    }
                }

                if (IsSwappedIn(exe))
                {
                    App.Logger.LogWarning("{0} is DatapathFix's file and the game's own is missing. Repair the game in Steam, Epic or the EA app", Path.GetFileName(exe));
                    return;
                }
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("DatapathFix's files couldn't be cleaned up: {0}. If the game is still running, close it. If not, restart your PC or check your antivirus, then launch again", e.Message.Trim().TrimEnd('.'));
                return;
            }

            TryCleanUp(() =>
            {
                if (IsSwappedIn(game + ".old"))
                    Delete(game + ".old");
            });
            TryCleanUp(() =>
            {
                if (File.Exists(originalPar) && File.Exists(game + ".par"))
                    Delete(originalPar);
                else if (File.Exists(originalPar))
                    File.Move(originalPar, game + ".par");
            });
            TryCleanUp(() =>
            {
                if (IsArgumentsFile(arguments))
                    Delete(arguments);
            });
        }

        private static void TryCleanUp(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                DiagnosticLog.Log($"DatapathFix leftovers: {e.Message}");
            }
        }

        private static void PutBack(string original, string exe, int flags)
        {
            if (File.Exists(exe))
                File.SetAttributes(exe, FileAttributes.Normal);
            // one step, so the game is never without an exe
            if (!MoveFileEx(original, exe, flags | MoveWriteThrough))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            App.Logger.Log("DatapathFix: put the game's own {0} back", Path.GetFileName(exe));
        }

        // a store's repair makes a new exe next to it, and then DatapathFix fails on every launch
        private static void MoveAway(string original, string exe)
        {
            string backup = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Backups", "DatapathFix", DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
            Directory.CreateDirectory(backup);
            File.Move(original, Path.Combine(backup, Path.GetFileName(original)));
            App.Logger.Log("DatapathFix: moved {0}, an extra copy of the game's exe, to {1}", Path.GetFileName(original), backup);
        }

        private static void Delete(string file)
        {
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
        }

        private static bool IsSwappedIn(string file)
        {
            FileInfo info = new FileInfo(file);
            return info.Exists && info.Length < MaxSwappedInSize && Encoding.ASCII.GetString(File.ReadAllBytes(file)).Contains("DatapathFix");
        }

        private static bool IsArgumentsFile(string file)
        {
            FileInfo info = new FileInfo(file);
            return info.Exists && info.Length < 65536 && File.ReadAllText(file).StartsWith("-dataPath ", StringComparison.OrdinalIgnoreCase);
        }
    }
}
