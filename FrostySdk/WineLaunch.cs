using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FrostySdk
{
    // [Linux fix] Wine prefers its own cryptbase and version DLLs unless the registry asks for the game folder's, so Frosty's loader DLLs were skipped on Linux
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

        // false too when Frosty itself runs in the game's Proton prefix
        public static bool IsSteamCopyOutsideItsPrefix(string gamePath)
        {
            if (!FindSteamApp(gamePath, out string appId, out string steamApps))
                return false;
            string prefix = FindPrefix(steamApps, appId);
            return prefix == null || !IsFrostysOwnPrefix(prefix);
        }

        // the game's own Proton prefix, where Steam starts it; Wine reads user.reg at prefix start and merges a repeated key, so a new section at the end is enough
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

        // the game's Launch Options in Steam already pass this ModData folder, so no arguments are needed (Steam asks about outside arguments)
        public static bool LaunchOptionsHaveDataPath(string appId, string modDirName, out string detail)
        {
            detail = null;
            try
            {
                string config = FindLocalConfig();
                if (config == null)
                {
                    detail = "Linux: could not find Steam's settings for the signed-in user, so the game's Launch Options were not checked";
                    return false;
                }

                string options = Find(ParseVdf(File.ReadAllText(config)), "UserLocalConfigStore", "Software", "Valve", "Steam", "apps", appId, "LaunchOptions") as string;
                return DataPathInOptions(options, modDirName, out detail);
            }
            catch (Exception e)
            {
                detail = $"Linux: could not read the game's Launch Options from Steam ({e.Message})";
                return false;
            }
        }

        private static bool DataPathInOptions(string options, string modDirName, out string detail)
        {
            detail = null;
            if (string.IsNullOrWhiteSpace(options))
                return false;

            string args = options;
            int command = options.IndexOf("%command%", StringComparison.OrdinalIgnoreCase);
            if (command >= 0)
                args = options.Substring(command + "%command%".Length);

            MatchCollection found = Regex.Matches(args, "(?:^|\\s)-dataPath\\s+(?:\"([^\"]*)\"|(\\S+))", RegexOptions.IgnoreCase);
            if (found.Count == 0)
                return false;

            Match last = found[found.Count - 1];
            string set = last.Groups[1].Success ? last.Groups[1].Value : last.Groups[2].Value;
            if (NormalizeDataPath(set) == NormalizeDataPath(modDirName))
            {
                detail = $"Linux: the game's Launch Options in Steam already have -dataPath \"{set}\", so Frosty starts it with no arguments";
                return true;
            }
            detail = $"Linux: the game's Launch Options in Steam have -dataPath \"{set}\", not this pack's \"{modDirName.Replace('\\', '/')}\", so Frosty passes -dataPath itself";
            return false;
        }

        private static string NormalizeDataPath(string path) => path.Replace('\\', '/').Trim().Trim('/').ToLowerInvariant();

        // localconfig.vdf of the most recent Steam user, or the newest one if loginusers.vdf doesn't say
        private static string FindLocalConfig()
        {
            string client = Environment.GetEnvironmentVariable("STEAM_COMPAT_CLIENT_INSTALL_PATH");
            string root = string.IsNullOrEmpty(client) ? null : WineSupport.ToWindowsPath(client);
            string userData = root == null ? null : Path.Combine(root, "userdata");
            if (userData == null || !Directory.Exists(userData))
                return null;

            string loginUsers = Path.Combine(root, "config", "loginusers.vdf");
            if (File.Exists(loginUsers) && Find(ParseVdf(File.ReadAllText(loginUsers)), "users") is Dictionary<string, object> users)
            {
                foreach (KeyValuePair<string, object> user in users)
                {
                    if (user.Value is Dictionary<string, object> values && values.TryGetValue("MostRecent", out object recent) && recent as string == "1"
                        && ulong.TryParse(user.Key, out ulong steamId) && steamId > SteamIdBase)
                    {
                        string config = Path.Combine(userData, (steamId - SteamIdBase).ToString(), "config", "localconfig.vdf");
                        if (File.Exists(config))
                            return config;
                    }
                }
            }

            return new DirectoryInfo(userData).EnumerateDirectories()
                .Select(d => new FileInfo(Path.Combine(d.FullName, "config", "localconfig.vdf")))
                .Where(f => f.Exists)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault()?.FullName;
        }

        private const ulong SteamIdBase = 76561197960265728;

        private static object Find(Dictionary<string, object> node, params string[] keys)
        {
            object current = node;
            foreach (string key in keys)
            {
                if (!(current is Dictionary<string, object> dict) || !dict.TryGetValue(key, out current))
                    return null;
            }
            return current;
        }

        // Steam's text KeyValues: "key" "value" or "key" { ... }, keys compared without case
        private static Dictionary<string, object> ParseVdf(string text)
        {
            Stack<Dictionary<string, object>> stack = new Stack<Dictionary<string, object>>();
            Dictionary<string, object> root = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            stack.Push(root);
            string pendingKey = null;
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                }
                else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    while (i < text.Length && text[i] != '\n')
                        i++;
                }
                else if (c == '{')
                {
                    Dictionary<string, object> child = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    if (pendingKey != null)
                        stack.Peek()[pendingKey] = child;
                    stack.Push(child);
                    pendingKey = null;
                    i++;
                }
                else if (c == '}')
                {
                    if (stack.Count > 1)
                        stack.Pop();
                    pendingKey = null;
                    i++;
                }
                else
                {
                    string token = ReadToken(text, ref i);
                    if (pendingKey == null)
                    {
                        pendingKey = token;
                    }
                    else
                    {
                        stack.Peek()[pendingKey] = token;
                        pendingKey = null;
                    }
                }
            }
            return root;
        }

        private static string ReadToken(string text, ref int i)
        {
            StringBuilder token = new StringBuilder();
            if (text[i] != '"')
            {
                while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != '{' && text[i] != '}' && text[i] != '"')
                    token.Append(text[i++]);
                return token.ToString();
            }

            i++;
            while (i < text.Length && text[i] != '"')
            {
                if (text[i] == '\\' && i + 1 < text.Length)
                {
                    char next = text[i + 1];
                    token.Append(next == 'n' ? '\n' : next == 't' ? '\t' : next);
                    i += 2;
                }
                else
                {
                    token.Append(text[i++]);
                }
            }
            i++;
            return token.ToString();
        }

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
