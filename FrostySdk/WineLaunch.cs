using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FrostySdk
{
    // [Linux fix] Wine uses its own copy of a DLL that it also ships (cryptbase, version) unless the
    // registry asks for the game folder's copy first, so Frosty's loader DLLs were skipped on Linux
    public static class WineLaunch
    {
        public enum PrefixResult { Added, AlreadySet, FrostysOwn, NoPrefix, Failed }

        private const string NativeFirst = "native,builtin";

        // Frosty's own Wine prefix: covers games Frosty starts itself
        public static string PreferGameFolderDlls(string exeName, IList<string> dlls)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Wine\AppDefaults\" + exeName + @"\DllOverrides"))
                {
                    List<string> changed = new List<string>();
                    foreach (string dll in dlls)
                    {
                        if (IsNativeFirst(key.GetValue(dll) as string))
                            continue;
                        key.SetValue(dll, NativeFirst);
                        changed.Add(dll);
                    }
                    return changed.Count == 0
                        ? $"Linux: {string.Join(" and ", dlls)} from the game folder already load first in Frosty's own Proton setup"
                        : $"Linux: set {string.Join(" and ", changed)} to load from the game folder first in Frosty's own Proton setup";
                }
            }
            catch (Exception e)
            {
                return $"Linux: could not set the DLL load order in Frosty's own Proton setup ({e.Message})";
            }
        }

        // Proton sets this; plain Wine (Lutris, Bottles) has no steam:// handler that reaches Linux Steam
        public static bool IsProton => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STEAM_COMPAT_CLIENT_INSTALL_PATH"));

        // a game in a Linux Steam library's steamapps\common\<installdir> with a matching appmanifest is a Steam copy
        public static bool FindSteamApp(string gamePath, out string appId, out string steamApps)
        {
            appId = null;
            steamApps = null;
            if (!IsProton)
                return false;
            try
            {
                DirectoryInfo game = new DirectoryInfo(gamePath.TrimEnd('\\', '/'));
                DirectoryInfo common = game.Parent;
                DirectoryInfo apps = common?.Parent;
                if (apps?.Parent == null || !common.Name.Equals("common", StringComparison.OrdinalIgnoreCase)
                    || !apps.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase))
                    return false;

                string library = Normalize(apps.Parent.FullName);
                if (!WineSupport.SteamLibraries().Any(l => Normalize(l) == library))
                    return false;

                foreach (FileInfo manifest in apps.EnumerateFiles("appmanifest_*.acf"))
                {
                    string text = File.ReadAllText(manifest.FullName);
                    Match dir = Regex.Match(text, "\"installdir\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
                    Match id = Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase);
                    if (dir.Success && id.Success && dir.Groups[1].Value.Equals(game.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        appId = id.Groups[1].Value;
                        steamApps = apps.FullName;
                        return true;
                    }
                }
            }
            catch (Exception e)
            {
                DiagnosticLog.Log($"Linux: could not look for the game's Steam app id ({e.Message})");
            }
            return false;
        }

        // the game's own Proton prefix: Steam starts the game there. Wine reads user.reg when the prefix starts,
        // and a key that appears twice is merged, so a new section at the end is enough.
        public static PrefixResult PreferGameFolderDllsInSteamPrefix(string steamApps, string appId, string exeName, IList<string> dlls, out string detail)
        {
            detail = null;
            try
            {
                string prefix = FindPrefix(steamApps, appId);
                if (prefix == null)
                {
                    detail = $"Linux: the game's Proton setup isn't there yet (no compatdata\\{appId} in any Steam library)";
                    return PrefixResult.NoPrefix;
                }
                string userReg = Path.Combine(prefix, "user.reg");

                if (exeName.Any(c => c > 0x7e || c < 0x20 || c == '\\' || c == '[' || c == ']' || c == '"'))
                {
                    detail = $"Linux: can't write the game's exe name '{exeName}' to the game's Proton setup";
                    return PrefixResult.Failed;
                }

                string text = File.ReadAllText(userReg);
                List<string> missing = dlls.Where(dll => !IsNativeFirst(ReadOverride(text, exeName, dll))).ToList();
                if (missing.Count == 0)
                {
                    detail = $"Linux: {string.Join(" and ", dlls)} from the game folder already load first in the game's Proton setup";
                    return PrefixResult.AlreadySet;
                }

                if (IsFrostysOwnPrefix(prefix))
                {
                    detail = "Linux: Frosty runs in the game's own Proton setup, so the setting above covers it";
                    return PrefixResult.FrostysOwn;
                }

                string backup = userReg + ".frosty-backup";
                if (!File.Exists(backup))
                    File.Copy(userReg, backup);

                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                StringBuilder section = new StringBuilder();
                if (text.Length > 0 && !text.EndsWith("\n"))
                    section.Append('\n');
                section.Append('\n').Append("[Software\\\\Wine\\\\AppDefaults\\\\").Append(exeName).Append("\\\\DllOverrides] ").Append(now).Append('\n');
                foreach (string dll in missing)
                    section.Append('"').Append(dll).Append("\"=\"").Append(NativeFirst).Append("\"\n");
                File.AppendAllText(userReg, section.ToString(), new UTF8Encoding(false));

                detail = $"Linux: set {string.Join(" and ", missing)} to load from the game folder first in the game's Proton setup ({userReg})";
                return PrefixResult.Added;
            }
            catch (Exception e)
            {
                detail = $"Linux: could not set the DLL load order in the game's Proton setup ({e.Message})";
                return PrefixResult.Failed;
            }
        }

        // Steam keeps a game's prefix in the library it's installed in, but look in the others too
        private static string FindPrefix(string steamApps, string appId)
        {
            List<string> candidates = new List<string> { steamApps };
            foreach (string library in WineSupport.SteamLibraries())
                candidates.Add(Path.Combine(library, "steamapps"));
            foreach (string apps in candidates)
            {
                string prefix = Path.Combine(apps, "compatdata", appId, "pfx");
                if (File.Exists(Path.Combine(prefix, "user.reg")))
                    return prefix;
            }
            return null;
        }

        private static string Normalize(string path) => Path.GetFullPath(path).TrimEnd('\\', '/').ToLowerInvariant();

        public static string SteamLaunchOptions(IList<string> dlls, string modDirName)
            => $"WINEDLLOVERRIDES=\"{string.Join(",", dlls)}=n,b\" %command% -dataPath \"{modDirName.Replace('\\', '/').Trim('/')}\"";

        private static bool IsNativeFirst(string value)
            => !string.IsNullOrEmpty(value) && value.TrimStart().StartsWith("n", StringComparison.OrdinalIgnoreCase);

        // the last value for this exe's DllOverrides key wins, as when Wine loads the file
        private static string ReadOverride(string userReg, string exeName, string dll)
        {
            string header = "[Software\\\\Wine\\\\AppDefaults\\\\" + exeName + "\\\\DllOverrides]";
            string valuePrefix = "\"" + dll + "\"=";
            string found = null;
            bool inSection = false;
            foreach (string raw in userReg.Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("["))
                {
                    inSection = line.StartsWith(header, StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (inSection && line.StartsWith(valuePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    string value = line.Substring(valuePrefix.Length);
                    int end = value.LastIndexOf('"');
                    found = value.StartsWith("\"") && end > 0 ? value.Substring(1, end - 1) : value.Trim('"');
                }
            }
            return found;
        }

        // a file made in our C: drive shows up in the prefix's drive_c only if both are the same prefix
        private static bool IsFrostysOwnPrefix(string prefix)
        {
            string marker = @"C:\frosty-prefix-check-" + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(marker, "");
                return File.Exists(Path.Combine(prefix, "drive_c", Path.GetFileName(marker)));
            }
            catch (Exception)
            {
                return false;
            }
            finally
            {
                try { File.Delete(marker); } catch (Exception) { }
            }
        }
    }
}
