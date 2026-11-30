using FrostySdk;
using System;
using System.IO;
using System.Text;

namespace Frosty.Core
{
    // [MEC fix] the game hangs at start on EA's shut down servers; xpawelsky's fix DLL (ThirdParty\MecOfflineFix) makes those server calls fail at once
    public static class MirrorsEdgeOfflineFix
    {
        public const string EnabledKey = "MirrorsEdgeOfflineFix";

        private const string DllName = "Engine.BuildInfo_Win64_retail.dll";
        private const string OriginalName = "Engine.BuildInfo_Win64_retail_original.dll";

        public static bool Enabled => Config.Get<bool>(EnabledKey, true, ConfigScope.Game);

        public static void Install(string gamePath)
        {
            string source = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ThirdParty", "MecOfflineFix", DllName);
            string gameDll = Path.Combine(gamePath, DllName);
            string original = Path.Combine(gamePath, OriginalName);

            try
            {
                if (!File.Exists(source))
                {
                    App.Logger.LogWarning("Offline Server Fix not installed: ThirdParty\\MecOfflineFix\\" + DllName + " is missing from Frosty's folder");
                    return;
                }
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
