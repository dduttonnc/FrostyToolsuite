using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using FrostySdk;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Frosty.Core
{
    // [Fork] settings the Mod Manager and the Editor both use are kept in one file, so they can't differ between the two
    public static class SharedConfig
    {
        // the Editor's own switch for going back to separate settings
        public const string ShareKey = "ShareSettings";

        private const string FileName = "shared_config.json";

        // what the shared settings were when the tool last saved its own file
        private const string CheckKey = "SharedSettingsCheck";

        private static readonly HashSet<string> s_globalKeys = new HashSet<string>()
        {
            "UseSteamProtocol", "EarlyModLoader", "SteamNoRestart", "SteamNoRestartAsk", "DisableShaderCacheSymLink", "DisableLaunchProcessCheck", "TerminateStuckGame",
            "MaxCasFileSize", "UseAltSymLink", "MinFreeSpaceGB",
            "PrintLog", "DiagnosticLogging", "AutoLogCleanup", "LogCleanupDays",
            "Theme", "DragonAgeDayTheme", "ColumnDividers", "SmoothResize", "ProgressView",
            "WorkerThreads", "WorkerPriority",
            "ProfileCategories", "ProfileCategoryAssignments", "ProfileManualOrder",
            "UpdateCheck",
        };

        private static readonly HashSet<string> s_gameKeys = new HashSet<string>()
        {
            "CommandLineArgs",
            "DatapathFixEnabled", "DatapathFixFirstLaunch", "DatapathFixLinuxChecked", "DatapathFixTurnedOffFor",
            "PlatformLaunchingEnabled", "Platform", "ShouldRelaunchPlatform", "PlatformLaunchingChecked",
            DaiPatchVersion.VersionKey, DaiPatchVersion.AskKey, Windows.DaiPatchVersionOptionsData.ShadowRepairKey, Windows.DaiPatchVersionOptionsData.HairLodKey, Windows.DaiPatchVersionOptionsData.CombineBundleEditsKey, Windows.DaiPatchVersionOptionsData.CombineHairModsKey, "DaiHairSpots",
            Windows.VeilguardOptionsData.DepthRepairKey, Windows.VeilguardOptionsData.FillListIdsKey,
            Windows.BattlefrontOptionsData.ModelMemoryKey,
            Windows.DeadSpaceOptionsData.AddOnsKey, Windows.DeadSpaceOptionsData.SaveFilesKey, Windows.DeadSpaceOptionsData.FirstStartMessageKey, Windows.DeadSpaceOptionsData.SteamFirstKey, Windows.DeadSpaceOptionsData.SteamWaitKey,
            DeadSpaceOtherFrosty.CheckKey, DeadSpaceOtherFrosty.FilesNoAskKey, DeadSpaceOtherFrosty.DataNoAskKey,
            MirrorsEdgeOfflineFix.EnabledKey,
        };

        // stored for all games by older versions, see Config.IsPerGameOption
        private static readonly string[] s_oldGlobalGameKeys = { "DatapathFixEnabled", "DatapathFixFirstLaunch" };

        private class Data
        {
            public Dictionary<string, object> Global { get; set; } = new Dictionary<string, object>();
            public Dictionary<string, Dictionary<string, object>> Games { get; set; } = new Dictionary<string, Dictionary<string, object>>();
        }

        public static bool Enabled { get; private set; }

        // the last Refresh kept settings another Frosty version changed in the tool's own file
        public static bool TookOwnChanges { get; private set; }

        // the other tool saved a shared setting, or the Editor started sharing; raised on the UI thread
        public static event EventHandler Changed;

        private static readonly object s_lock = new object();
        private static Data s_data = new Data();
        // "<profile>\n<key>", with an empty profile for the settings of all games
        private static readonly HashSet<string> s_unsaved = new HashSet<string>();
        private static FileSystemWatcher s_watcher;
        private static Timer s_timer;
        private static bool s_warned;

        private static string FilePath => Path.Combine(App.GlobalSettingsPath, FileName);
        private static bool IsEditor => App.PluginManager == null || App.PluginManager.ManagerType == PluginManagerType.Editor;

        // called once the tool's own settings are loaded, and again when the Options window saves
        public static void Refresh(bool notify)
        {
            bool wanted = Config.Current != null && (!IsEditor || Config.Get<bool>(ShareKey, true));
            if (wanted == Enabled)
                return;

            if (!wanted)
            {
                Stop();
                return;
            }

            TookOwnChanges = false;
            try
            {
                lock (s_lock)
                {
                    Data data = Read();
                    if (data == null)
                    {
                        data = Seed();
                        Write(data);
                    }
                    else if (TakeOwnChanges(data))
                    {
                        Write(data);
                        TookOwnChanges = true;
                    }
                    s_data = data;
                    s_unsaved.Clear();
                    Enabled = true;
                }
            }
            catch (Exception e)
            {
                Warn(e);
                return;
            }

            CopyToOwn();
            Watch();
            if (notify)
                Post(RaiseChanged);
        }

        public static void Stop()
        {
            lock (s_lock)
            {
                Enabled = false;
                s_unsaved.Clear();
                s_data = new Data();
            }

            s_watcher?.Dispose();
            s_watcher = null;
            s_timer?.Dispose();
            s_timer = null;
        }

        internal static bool TryGet(string option, ConfigScope scope, string profile, out object value)
        {
            value = null;
            if (!Enabled || !IsShared(option, scope, profile))
                return false;

            lock (s_lock)
            {
                if (scope == ConfigScope.Global)
                    return s_data.Global.TryGetValue(option, out value);
                return s_data.Games.TryGetValue(profile, out Dictionary<string, object> game) && game.TryGetValue(option, out value);
            }
        }

        // a null value is kept as well: it tells the other tool the setting was removed
        internal static void Set(string option, ConfigScope scope, string profile, object value)
        {
            if (!Enabled || !IsShared(option, scope, profile))
                return;

            lock (s_lock)
            {
                Dictionary<string, object> values = GetValues(s_data, (scope == ConfigScope.Global) ? "" : profile, true);
                if (values.TryGetValue(option, out object old) && Same(old, value))
                    return;

                values[option] = value;
                s_unsaved.Add(((scope == ConfigScope.Global) ? "" : profile) + "\n" + option);
            }
        }

        internal static void Save()
        {
            if (!Enabled)
                return;

            lock (s_lock)
            {
                if (s_unsaved.Count == 0)
                    return;
            }
            Sync(true);
        }

        private static bool IsShared(string option, ConfigScope scope, string profile)
        {
            if (scope == ConfigScope.Global)
                return s_globalKeys.Contains(option);
            return scope == ConfigScope.Game && profile != null && s_gameKeys.Contains(option);
        }

        private static Dictionary<string, object> GetValues(Data data, string profile, bool create)
        {
            if (profile == "")
                return data.Global;

            if (!data.Games.TryGetValue(profile, out Dictionary<string, object> game) && create)
                data.Games.Add(profile, game = new Dictionary<string, object>());
            return game;
        }

        // reads the file again, keeping what this tool changed and hasn't saved yet
        private static void Sync(bool write)
        {
            bool changed;
            try
            {
                lock (s_lock)
                {
                    if (!Enabled)
                        return;

                    Data disk = Read();
                    if (disk == null)
                    {
                        disk = s_data;
                    }
                    else
                    {
                        foreach (string unsaved in s_unsaved)
                        {
                            string profile = unsaved.Substring(0, unsaved.IndexOf('\n'));
                            string option = unsaved.Substring(profile.Length + 1);
                            if (GetValues(s_data, profile, false).TryGetValue(option, out object value))
                                GetValues(disk, profile, true)[option] = value;
                        }
                    }

                    changed = !Same(disk, s_data);
                    s_data = disk;

                    if (write && s_unsaved.Count > 0)
                    {
                        Write(disk);
                        s_unsaved.Clear();
                    }
                }
            }
            catch (Exception e)
            {
                Warn(e);
                return;
            }

            if (changed)
            {
                Post(() =>
                {
                    CopyToOwn();
                    RaiseChanged();
                });
            }
        }

        // the first time, the file starts from what the Mod Manager has saved; anything else keeps coming from the tool's own file until it is saved
        private static Data Seed()
        {
            Data data = new Data();
            Config source = Config.Current;

            if (IsEditor)
            {
                try
                {
                    string path = Path.Combine(App.GlobalSettingsPath, "manager_config.json");
                    if (File.Exists(path))
                        source = JsonConvert.DeserializeObject<Config>(File.ReadAllText(path)) ?? source;
                }
                catch (Exception)
                {
                }
            }

            foreach (string key in s_globalKeys)
            {
                if (source.GlobalOptions.TryGetValue(key, out object value) && value != null)
                    data.Global.Add(key, value);
            }

            foreach (KeyValuePair<string, Config.GameOptions> game in source.Games)
            {
                Dictionary<string, object> values = GetValues(data, game.Key, true);
                foreach (string key in s_gameKeys)
                {
                    if (!game.Value.Options.TryGetValue(key, out object value) && s_oldGlobalGameKeys.Contains(key))
                        source.GlobalOptions.TryGetValue(key, out value);
                    if (value != null)
                        values.Add(key, value);
                }
            }
            return data;
        }

        internal static void StampOwn(Config config)
        {
            if (config != null)
                config.GlobalOptions[CheckKey] = JObject.FromObject(Fingerprints(config));
        }

        // an older Frosty only changes the tool's own file, so what differs from the last save there is kept instead of put back
        private static bool TakeOwnChanges(Data data)
        {
            Config own = Config.Current;
            if (!own.GlobalOptions.TryGetValue(CheckKey, out object stored) || !(stored is JObject check))
                return false;

            Dictionary<string, string> saved = check.ToObject<Dictionary<string, string>>();
            bool took = false;
            foreach (string key in s_globalKeys)
                took |= TakeOwn(data.Global, own.GlobalOptions, key, key, saved);

            foreach (KeyValuePair<string, Config.GameOptions> game in own.Games)
            {
                Dictionary<string, object> values = GetValues(data, game.Key, false) ?? new Dictionary<string, object>();
                bool tookGame = false;
                foreach (string key in s_gameKeys)
                    tookGame |= TakeOwn(values, game.Value.Options, key, game.Key + "/" + key, saved);

                if (tookGame && !data.Games.ContainsKey(game.Key))
                    data.Games.Add(game.Key, values);
                took |= tookGame;
            }
            return took;
        }

        private static bool TakeOwn(Dictionary<string, object> shared, Dictionary<string, object> own, string key, string checkKey, Dictionary<string, string> saved)
        {
            if (!own.TryGetValue(key, out object value) || value == null)
                return false;
            if (saved.TryGetValue(checkKey, out string print) && print == Fingerprint(value))
                return false;
            if (shared.TryGetValue(key, out object current) && Same(current, value))
                return false;

            shared[key] = value;
            return true;
        }

        private static Dictionary<string, string> Fingerprints(Config config)
        {
            Dictionary<string, string> prints = new Dictionary<string, string>();
            foreach (string key in s_globalKeys)
            {
                if (config.GlobalOptions.TryGetValue(key, out object value) && value != null)
                    prints[key] = Fingerprint(value);
            }

            foreach (KeyValuePair<string, Config.GameOptions> game in config.Games)
            {
                foreach (string key in s_gameKeys)
                {
                    if (game.Value.Options.TryGetValue(key, out object value) && value != null)
                        prints[game.Key + "/" + key] = Fingerprint(value);
                }
            }
            return prints;
        }

        private static string Fingerprint(object value)
        {
            using (SHA1 sha = SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(value))), 0, 6).Replace("-", "");
        }

        // the tool's own file keeps a copy, so turning sharing off (or an older version) carries on from the same values
        private static void CopyToOwn()
        {
            Config own = Config.Current;
            if (own == null)
                return;

            List<KeyValuePair<string, object>> global;
            Dictionary<string, List<KeyValuePair<string, object>>> games;
            lock (s_lock)
            {
                global = s_data.Global.Where(v => s_globalKeys.Contains(v.Key)).ToList();
                games = s_data.Games.ToDictionary(g => g.Key, g => g.Value.Where(v => s_gameKeys.Contains(v.Key)).ToList());
            }

            foreach (KeyValuePair<string, object> value in global)
                CopyValue(own.GlobalOptions, value);

            foreach (KeyValuePair<string, List<KeyValuePair<string, object>>> game in games)
            {
                if (!own.Games.TryGetValue(game.Key, out Config.GameOptions options))
                    continue;
                foreach (KeyValuePair<string, object> value in game.Value)
                    CopyValue(options.Options, value);
            }
        }

        private static void CopyValue(Dictionary<string, object> target, KeyValuePair<string, object> value)
        {
            if (value.Value == null)
                target.Remove(value.Key);
            else
                target[value.Key] = value.Value;
        }

        private static void Watch()
        {
            if (Application.Current == null || s_watcher != null)
                return;

            try
            {
                s_timer = new Timer(state => Post(() => Sync(false)), null, Timeout.Infinite, Timeout.Infinite);

                // a save can arrive as several events, so wait for them to settle
                FileSystemEventHandler handler = (s, e) =>
                {
                    try { s_timer?.Change(300, Timeout.Infinite); } catch (ObjectDisposedException) { }
                };

                s_watcher = new FileSystemWatcher(Path.GetFullPath(App.GlobalSettingsPath), FileName + "*")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime
                };
                s_watcher.Changed += handler;
                s_watcher.Created += handler;
                s_watcher.Renamed += (s, e) => handler(s, e);
                s_watcher.EnableRaisingEvents = true;
            }
            catch (Exception e)
            {
                Warn(e);
            }
        }

        private static void RaiseChanged()
        {
            if (Application.Current != null)
                Windows.BaseOptionsData.ApplySharedSettings();
            Changed?.Invoke(null, EventArgs.Empty);
        }

        // always queued, so nothing changes under a caller that is in the middle of saving
        private static void Post(Action action)
        {
            Application app = Application.Current;
            if (app == null)
                action();
            else
                app.Dispatcher.BeginInvoke(action);
        }

        private static Data Read()
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (!File.Exists(FilePath))
                        return null;

                    Data data = JsonConvert.DeserializeObject<Data>(File.ReadAllText(FilePath));
                    if (data == null)
                        return null;

                    data.Global = data.Global ?? new Dictionary<string, object>();
                    data.Games = data.Games ?? new Dictionary<string, Dictionary<string, object>>();
                    foreach (string game in data.Games.Keys.ToList())
                        data.Games[game] = data.Games[game] ?? new Dictionary<string, object>();
                    return data;
                }
                catch (JsonException)
                {
                    return null;
                }
                catch (IOException)
                {
                    // the other tool is writing it right now
                    if (attempt == 5)
                        throw;
                    Thread.Sleep(50);
                }
            }
        }

        private static void Write(Data data)
        {
            Directory.CreateDirectory(App.GlobalSettingsPath);

            // written beside it and swapped in, so the other tool never reads half a file
            string temp = FilePath + "." + Process.GetCurrentProcess().Id + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(data, Formatting.Indented));

            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (File.Exists(FilePath))
                        File.Replace(temp, FilePath, null);
                    else
                        File.Move(temp, FilePath);
                    return;
                }
                catch (IOException)
                {
                    // the other tool is reading it right now
                    if (attempt == 5)
                        throw;
                    Thread.Sleep(50);
                }
            }
        }

        private static bool Same(object a, object b) => JsonConvert.SerializeObject(a) == JsonConvert.SerializeObject(b);

        private static bool Same(Data a, Data b)
        {
            if (ReferenceEquals(a, b))
                return true;
            if (!Same(a.Global, b.Global) || a.Games.Count != b.Games.Count)
                return false;
            return a.Games.All(game => b.Games.TryGetValue(game.Key, out Dictionary<string, object> other) && Same(game.Value, other));
        }

        private static bool Same(Dictionary<string, object> a, Dictionary<string, object> b)
        {
            return a.Count == b.Count && a.All(value => b.TryGetValue(value.Key, out object other) && Same(value.Value, other));
        }

        private static void Warn(Exception e)
        {
            if (s_warned)
                return;
            s_warned = true;
            App.Logger?.LogWarning("Shared settings ({0}) couldn't be read or saved: {1}", FilePath, e.Message);
        }
    }
}
