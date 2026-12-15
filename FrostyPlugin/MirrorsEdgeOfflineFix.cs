using FrostySdk;
using System;
using System.IO;
using System.Text;

namespace Frosty.Core
{
    // [MEC fix] the game hangs at start on EA's shut down servers; xpawelsky's fix DLL (no longer shipped: antivirus false positives) makes those calls fail at once
    public static class MirrorsEdgeOfflineFix
    {
        public const string EnabledKey = "MirrorsEdgeOfflineFix";

        private const string DllName = "Engine.BuildInfo_Win64_retail.dll";
        private const string OriginalName = "Engine.BuildInfo_Win64_retail_original.dll";

        public const string DownloadUrl = "https://github.com/xpawelsky/me-catalyst-offline-menu-fix";

        public static bool Enabled => Config.Get<bool>(EnabledKey, true, ConfigScope.Game);

        private static string LocalCopy => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ThirdParty", "MecOfflineFix", DllName);

        public static bool HasLocalCopy => File.Exists(LocalCopy);

        // [MEC fix] the copy older builds shipped; matched by size so a player's own copy stays and antivirus isn't triggered by opening it
        private const long ShippedDllSize = 30720;
        private static readonly long[] ShippedLicenseSizes = { 2911, 2851 };

        public static void RemoveOldShippedCopy()
        {
            try
            {
                string folder = Path.GetDirectoryName(LocalCopy);
                if (!Directory.Exists(folder))
                    return;

                bool removed = DeleteIfSize(LocalCopy, ShippedDllSize);
                removed &= DeleteIfSize(Path.Combine(folder, "LICENSE.txt"), ShippedLicenseSizes);
                if (removed && Directory.GetFileSystemEntries(folder).Length == 0)
                    Directory.Delete(folder);
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Could not check ThirdParty\\MecOfflineFix for the old offline fix: {0}", e.Message);
            }
        }

        // false only when the file matched but couldn't be deleted
        private static bool DeleteIfSize(string path, params long[] sizes)
        {
            try
            {
                FileInfo file = new FileInfo(path);
                if (!file.Exists || Array.IndexOf(sizes, file.Length) < 0)
                    return true;

                file.Attributes = FileAttributes.Normal;
                file.Delete();
                App.Logger.Log("Removed the old {0} from ThirdParty\\MecOfflineFix (no longer included with Frosty)", file.Name);
                return true;
            }
            catch (FileNotFoundException)
            {
                return true;
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Could not delete the old {0}: {1}. Please delete the ThirdParty\\MecOfflineFix folder yourself, some antivirus programs flag it", Path.GetFileName(path), e.Message);
                return false;
            }
        }

        public static bool IsInstalled(string gamePath)
        {
            string gameDll = Path.Combine(gamePath, DllName);
            try
            {
                return File.Exists(gameDll) && IsFix(gameDll);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        public static void Install(string gamePath)
        {
            string source = LocalCopy;
            string gameDll = Path.Combine(gamePath, DllName);
            string original = Path.Combine(gamePath, OriginalName);

            try
            {
                if (!File.Exists(gameDll))
                {
                    App.Logger.LogWarning("Offline Server Fix not installed: " + DllName + " was not found in the game folder");
                    return;
                }

                if (IsFix(gameDll))
                {
                    if (!File.Exists(original))
                        App.Logger.LogWarning("Offline Server Fix: " + OriginalName + " is missing from the game folder, the game may not start. Repair the game to get it back");
                    DiagnosticLog.Log("Offline Server Fix is already in the game folder");
                    return;
                }
                if (!File.Exists(source))
                {
                    App.Logger.LogWarning("Offline Server Fix isn't in the game folder, so the game may get stuck on the server warning. Get xpawelsky's fix from " + DownloadUrl);
                    return;
                }

                // the game's own DLL, also after a repair or update; copied first so the game is never left without it
                CopyOver(gameDll, original);
                CopyOver(source, gameDll);
                App.Logger.Log("Offline Server Fix installed in the game folder");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                App.Logger.LogWarning("Offline Server Fix could not be installed: " + e.Message);
            }
        }

        public static void Remove(string gamePath)
        {
            string gameDll = Path.Combine(gamePath, DllName);
            string original = Path.Combine(gamePath, OriginalName);

            try
            {
                if (File.Exists(gameDll) && !IsFix(gameDll))
                    return;

                if (!File.Exists(original))
                {
                    App.Logger.LogWarning("Offline Server Fix could not be removed: " + OriginalName + " is missing from the game folder. Repair the game to get its own file back");
                    return;
                }

                CopyOver(original, gameDll);
                File.Delete(original);
                App.Logger.Log("Offline Server Fix removed from the game folder");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                App.Logger.LogWarning("Offline Server Fix could not be removed: " + e.Message);
            }
        }

        // any build of the fix loads the game's own DLL by this name
        private static bool IsFix(string path)
        {
            if (new FileInfo(path).Length > 4 * 1024 * 1024)
                return false;
            return Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(path)).IndexOf(OriginalName, StringComparison.Ordinal) >= 0;
        }

        private static void CopyOver(string source, string dest)
        {
            if (File.Exists(dest))
                File.SetAttributes(dest, FileAttributes.Normal);
            File.Copy(source, dest, true);
            File.SetAttributes(dest, FileAttributes.Normal);
        }
    }
}
