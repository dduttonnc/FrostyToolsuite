using FrostySdk;
using FrostySdk.Managers;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace Frosty.Core
{
    // [Fork] what Diagnostic Logging adds about the PC, the game install and the launched game
    public static class DiagnosticReport
    {
        public static void LogProfile()
        {
            if (!DiagnosticLog.Enabled || !ProfilesLibrary.HasLoadedProfile || App.FileSystemManager == null)
                return;

            Run(LogSystem);
            Run(LogSecurity);
            Run(LogGame);
            Run(LogGameFolderFiles);
            Run(() => LogCacheFile("Cache"));
            Run(LogPlugins);
            Run(LogSettings);
            Run(LogModDataFolders);
        }

        public static void LogCacheFile(string label)
        {
            if (!DiagnosticLog.Enabled || !ProfilesLibrary.HasLoadedProfile)
                return;

            string path = "Caches/" + ProfilesLibrary.CacheName + ".cache";
            string builtFor = "";
            if (File.Exists(path))
            {
                using (BinaryReader reader = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)))
                {
                    // magic, version, profile hash, then the game version it was built from
                    if (reader.BaseStream.Length >= 20)
                    {
                        reader.BaseStream.Position = 8;
                        uint version = reader.ReadUInt32();
                        reader.ReadInt32();
                        builtFor = $", format {version}, built for game version {DiagnosticLog.DescribeGameVersion(reader.ReadUInt32())}";
                    }
                }
            }
            DiagnosticLog.Log($"{label}: {DiagnosticLog.DescribeFile(Path.GetFullPath(path))}{builtFor}");
        }

        // [Fork] a crash that closed Frosty with no log line (e.g. inside Windows' own code) is read back from the Windows event log on the next start
        public static void LogPreviousCrash()
        {
            try
            {
                string current = DiagnosticLog.LogFilePath;
                if (current == null)
                    return;

                string currentName = Path.GetFileNameWithoutExtension(current);
                DateTime? lastRun = Directory.GetFiles(Path.GetDirectoryName(current), "Log_*.txt")
                    .Select(Path.GetFileNameWithoutExtension)
                    .Where(n => string.CompareOrdinal(n, currentName) < 0)
                    .Select(n => DateTime.TryParseExact(n.Substring(4), "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t) ? t : (DateTime?)null)
                    .Max();
                if (lastRun == null)
                    return;

                string exePath;
                using (Process self = Process.GetCurrentProcess())
                    exePath = self.MainModule.FileName;
                string exeName = Path.GetFileName(exePath);

                // Application Error (1000) names the crashing module; .NET Runtime (1026) has the error and its stack
                List<(DateTime time, string module, string code, string offset, string text)> crashes = new List<(DateTime, string, string, string, string)>();
                List<(DateTime time, string error, string text)> errors = new List<(DateTime, string, string)>();

                long ms = Math.Max(1000, (long)(DateTime.Now - lastRun.Value).TotalMilliseconds);
                string xpath = $"*[System[Provider[@Name='Application Error' or @Name='.NET Runtime'] and (EventID=1000 or EventID=1026) and TimeCreated[timediff(@SystemTime) <= {ms}]]]";
                using (EventLogReader reader = new EventLogReader(new EventLogQuery("Application", PathType.LogName, xpath)))
                {
                    for (EventRecord record = reader.ReadEvent(); record != null; record = reader.ReadEvent())
                    {
                        using (record)
                        {
                            string Property(int i) => (i < record.Properties.Count) ? record.Properties[i].Value?.ToString() ?? "" : "";
                            DateTime time = record.TimeCreated ?? DateTime.Now;

                            if (record.Id == 1000)
                            {
                                if (!string.Equals(Property(10), exePath, StringComparison.OrdinalIgnoreCase))
                                    continue;
                                crashes.Add((time, Property(3), Property(6).Replace("0x", ""), Property(7).Replace("0x", ""), record.FormatDescription()));
                            }
                            else if (Property(0).IndexOf("Application: " + exeName, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                string text = record.FormatDescription() ?? Property(0);
                                string error = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(l => l.StartsWith("Exception Info:"))?.Substring(15).Trim();
                                errors.Add((time, error ?? "unhandled error", text));
                            }
                        }
                    }
                }

                foreach (var crash in crashes)
                {
                    var error = errors.FirstOrDefault(e => Math.Abs((e.time - crash.time).TotalSeconds) < 30);
                    if (error.text != null)
                        errors.Remove(error);

                    App.Logger.LogWarning("Frosty closed unexpectedly last time, at {0:yyyy-MM-dd HH:mm:ss}: {1}crash in {2} (exception code 0x{3}, offset 0x{4}). From the Windows event log; details below in the log file", crash.time, (error.text != null) ? error.error + ", " : "", crash.module, crash.code, crash.offset);
                    WriteEventText(error.text);
                    WriteEventText(crash.text);
                }

                // no Application Error entry (e.g. Windows Error Reporting turned off); can't tell which Frosty folder it was
                foreach (var error in errors)
                {
                    App.Logger.LogWarning("A Frosty Mod Manager closed unexpectedly at {0:yyyy-MM-dd HH:mm:ss}: {1}. From the Windows event log; details below in the log file", error.time, error.error);
                    WriteEventText(error.text);
                }
            }
            catch (Exception e)
            {
                DiagnosticLog.Log("Could not read the Windows event log for an earlier crash: " + e.Message);
            }
        }

        private static void WriteEventText(string text)
        {
            if (text == null)
                return;
            foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                DiagnosticLog.WriteLine("    " + line.TrimEnd());
        }

        public static void WatchGame()
        {
            if (!DiagnosticLog.Enabled || !ProfilesLibrary.HasLoadedProfile)
                return;

            string name = ProfilesLibrary.ProfileName;
            string gameFolder = App.FileSystemManager?.BasePath;
            new Thread(() => Run(() => Watch(name, gameFolder))) { IsBackground = true, Name = "Diagnostics game watcher" }.Start();
        }

        private static void Run(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                DiagnosticLog.Log($"({action.Method.Name} failed: {e.Message})");
            }
        }

        private static void LogSystem()
        {
            DiagnosticLog.Log($"Frosty {App.FullVersion}, running from {AppDomain.CurrentDomain.BaseDirectory} ({DescribeDrive(AppDomain.CurrentDomain.BaseDirectory)})");
            if (WineSupport.IsWine)
                DiagnosticLog.Log($"{WineSupport.Describe()} Frosty's folder on Linux: {WineSupport.ToUnixPath(AppDomain.CurrentDomain.BaseDirectory)}");

            string windows = Environment.OSVersion.VersionString;
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                if (key != null)
                {
                    // [DAI fix] Windows 11 still has "Windows 10" as its product name in the registry
                    string product = key.GetValue("ProductName") as string ?? "Windows";
                    if (int.TryParse(key.GetValue("CurrentBuild") as string, out int build) && build >= 22000)
                        product = product.Replace("Windows 10", "Windows 11");
                    windows = $"{product} {key.GetValue("DisplayVersion") ?? key.GetValue("ReleaseId")} (build {key.GetValue("CurrentBuild")}.{key.GetValue("UBR")})";
                }
            }

            string memory = "unknown";
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem"))
            {
                foreach (ManagementBaseObject obj in searcher.Get())
                    memory = DiagnosticLog.Size(Convert.ToInt64(obj["TotalPhysicalMemory"]));
            }

            bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            DiagnosticLog.Log($"Windows: {windows}, {(Environment.Is64BitOperatingSystem ? "64" : "32")}-bit, {Environment.ProcessorCount} logical processors, {memory} RAM, Frosty running as administrator: {(admin ? "yes" : "no")}");
        }

        // antivirus and Windows protection settings can block or break a game started with mods
        private static void LogSecurity()
        {
            List<string> products = new List<string>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState, pathToSignedProductExe FROM AntiVirusProduct"))
                {
                    foreach (ManagementBaseObject obj in searcher.Get())
                    {
                        uint state = Convert.ToUInt32(obj["productState"]);
                        string on = ((state >> 12) & 0xF) == 1 ? "on" : "off";
                        string current = ((state >> 4) & 0xF) == 0 ? "up to date" : "out of date";
                        products.Add($"{obj["displayName"]} ({on}, {current}, {obj["pathToSignedProductExe"]})");
                    }
                }
                DiagnosticLog.Log($"Antivirus: {(products.Count > 0 ? string.Join("; ", products) : "none registered with Windows Security")}");
            }
            catch (Exception e)
            {
                // Windows Server has no Security Center
                DiagnosticLog.Log("Antivirus: could not be read (" + e.Message.Trim() + ")");
            }

            object folderAccess = ReadRegistry(@"SOFTWARE\Policies\Microsoft\Windows Defender\Windows Defender Exploit Guard\Controlled Folder Access", "EnableControlledFolderAccess")
                ?? ReadRegistry(@"SOFTWARE\Microsoft\Windows Defender\Windows Defender Exploit Guard\Controlled Folder Access", "EnableControlledFolderAccess");
            string folderAccessText = (folderAccess == null) ? "not set" : (Convert.ToInt32(folderAccess) == 1) ? "ON" : (Convert.ToInt32(folderAccess) == 2) ? "audit only" : "off";
            object systemMitigations = ReadRegistry(@"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "MitigationOptions");
            DiagnosticLog.Log($"Windows Defender Controlled folder access: {folderAccessText}; system-wide Exploit protection overrides: {(systemMitigations == null ? "none" : "set")}");

            if (!ProfilesLibrary.HasLoadedProfile || App.FileSystemManager == null)
                return;

            // per-program Exploit protection, debugger hooks and compatibility mode for the game exe
            string exeName = ProfilesLibrary.ProfileName + ".exe";
            List<string> options = new List<string>();
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\" + exeName))
            {
                if (key != null)
                {
                    options.AddRange(key.GetValueNames().Where(n => n.Length > 0).Select(n => $"{n}={DescribeRegistryValue(key.GetValue(n))}"));
                    foreach (string sub in key.GetSubKeyNames())
                    {
                        using (RegistryKey filter = key.OpenSubKey(sub))
                            options.Add($"{sub}: {string.Join(", ", filter.GetValueNames().Select(n => $"{n}={DescribeRegistryValue(filter.GetValue(n))}"))}");
                    }
                }
            }
            DiagnosticLog.Log($"Windows program settings for {exeName}: {(options.Count > 0 ? string.Join("; ", options) : "none")}");

            string exe = Path.GetFullPath(Path.Combine(App.FileSystemManager.BasePath, exeName));
            string frosty = System.Reflection.Assembly.GetEntryAssembly()?.Location ?? "";
            // a launcher in compatibility mode passes it on to the game it starts
            string[] launchers = { "steam.exe", "EADesktop.exe", "EALauncher.exe", "Origin.exe", "EpicGamesLauncher.exe" };
            List<string> layers = new List<string>();
            foreach (RegistryKey hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using (RegistryKey key = hive.OpenSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers"))
                {
                    foreach (string name in key?.GetValueNames() ?? new string[0])
                    {
                        if (name.Equals(exe, StringComparison.OrdinalIgnoreCase) || name.Equals(frosty, StringComparison.OrdinalIgnoreCase)
                            || launchers.Contains(Path.GetFileName(name), StringComparer.OrdinalIgnoreCase))
                            layers.Add($"{Path.GetFileName(name)} ({(hive == Registry.CurrentUser ? "this user" : "all users")}): {key.GetValue(name)}");
                    }
                }
            }
            string inherited = Environment.GetEnvironmentVariable("__COMPAT_LAYER");
            if (!string.IsNullOrEmpty(inherited))
                layers.Add("Frosty was started with: " + inherited);
            DiagnosticLog.Log($"Compatibility settings (Properties > Compatibility): {(layers.Count > 0 ? string.Join("; ", layers) : "none")}");
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
                DiagnosticLog.Log($"Steam's compatibility mode (passed on to a game it restarts): {SteamCompatMode.Find() ?? "none found"}");
        }

        private static object ReadRegistry(string path, string name)
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(path))
                    return key?.GetValue(name);
            }
            catch
            {
                return null;
            }
        }

        private static string DescribeRegistryValue(object value)
        {
            if (value is byte[] bytes)
                return BitConverter.ToString(bytes).Replace("-", "");
            if (value is string[] lines)
                return string.Join("|", lines);
            return value?.ToString() ?? "";
        }

        private static void LogGame()
        {
            FileSystemManager fs = App.FileSystemManager;
            DiagnosticLog.Log($"Profile: {ProfilesLibrary.ProfileName} ({ProfilesLibrary.DisplayName}), cache revision {DataVersions.CacheRevision}, ModData version {DataVersions.ModDataVersion}");
            DiagnosticLog.Log($"Game folder: {fs.BasePath} ({DescribeDrive(fs.BasePath)})");

            string exe = Path.Combine(fs.BasePath, ProfilesLibrary.ProfileName + ".exe");
            string exeVersion = File.Exists(exe) ? ", file version " + FileVersionInfo.GetVersionInfo(exe).FileVersion : "";
            DiagnosticLog.Log($"Game exe: {DiagnosticLog.DescribeFile(exe)}{exeVersion}");

            string known = "";
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) && !GameVersions.DragonAgeTheVeilguardSteam.Contains((int)fs.Head) && !GameVersions.DragonAgeTheVeilguardEA.Contains((int)fs.Head))
                known = " - not a Veilguard version this Frosty knows";
            DiagnosticLog.Log($"Game version (from layout.toc): {DiagnosticLog.DescribeGameVersion(fs.Head)}{known}");

            uint sdkVersion = TypeLibrary.GetSdkVersion();
            DiagnosticLog.Log($"SDK: {DiagnosticLog.DescribeFile(Path.GetFullPath("Profiles/" + ProfilesLibrary.SDKFilename + ".dll"))}, made for game version {DiagnosticLog.DescribeGameVersion(sdkVersion)} ({(sdkVersion == fs.Head ? "matches" : "DOES NOT match")} the game)");

            if (ProfilesLibrary.RequiresKey)
                DiagnosticLog.Log($"Encryption key file: {DiagnosticLog.DescribeFile(Path.GetFullPath(ProfilesLibrary.CacheName + ".key"))}");

            List<string> sources = new List<string>();
            foreach (FileSystemSource source in ProfilesLibrary.Sources)
                sources.Add(source.Path + (Directory.Exists(fs.BasePath + source.Path) ? "" : " (missing)"));
            DiagnosticLog.Log($"Data folders: {string.Join(", ", sources)}; {fs.SuperBundleCount} superbundles, {fs.Catalogs.Count()} catalogs");

            string[] markers = { "steam_appid.txt", "steam_api64.dll", ".egstore", "EOSSDK-Win64-Shipping.dll", "__Installer", "CryptBase.dll", "Engine.BuildInfo_Win64_retail_original.dll", "bcrypt.dll", "d3d11.dll", "dxgi.dll", "dinput8.dll", "version.dll", "DAVE.asi", "DAVExtender", ProfilesLibrary.ProfileName + ".orig.exe", "DatapathFix.exe", "tmp" };
            List<string> found = markers.Where(m => File.Exists(Path.Combine(fs.BasePath, m)) || Directory.Exists(Path.Combine(fs.BasePath, m))).ToList();
            string steamAppId = Path.Combine(fs.BasePath, "steam_appid.txt");
            if (File.Exists(steamAppId))
                found[found.IndexOf("steam_appid.txt")] = $"steam_appid.txt ({File.ReadLines(steamAppId).FirstOrDefault()?.Trim()})";
            DiagnosticLog.Log($"Platform and loader files in the game folder: {(found.Count > 0 ? string.Join(", ", found) : "none")}");
        }

        private static void LogGameFolderFiles()
        {
            string basePath = App.FileSystemManager.BasePath;
            string[] extensions = { ".dll", ".asi", ".exe", ".ini", ".cfg", ".txt" };
            IEnumerable<string> files = new DirectoryInfo(basePath).GetFiles()
                .Where(f => extensions.Contains(f.Extension.ToLowerInvariant()))
                .OrderBy(f => f.Name)
                .Select(f => $"{f.Name} ({DiagnosticLog.Size(f.Length)}, {f.LastWriteTime:yyyy-MM-dd})");
            DiagnosticLog.Log($"Game folder files: {string.Join(", ", files)}");
        }

        private static void LogPlugins()
        {
            DiagnosticLog.Log($"Plugins loaded for this game: {string.Join(", ", App.PluginManager.LoadedPlugins.Select(p => $"{p.Name} v{p.Version} ({p.FileName}{(p.Adapted ? ", adapted from an older Frosty" : "")})"))}");
            DiagnosticLog.Log($"Launch actions: {string.Join(", ", App.PluginManager.ExecutionActions.Select(a => a.GetType().FullName).DefaultIfEmpty("none"))}");
        }

        private static void LogSettings()
        {
            string[] global = { "WorkerThreads", "WorkerPriority", "MaxCasFileSize", "MinFreeSpaceGB", "UseSteamProtocol", "DatapathFixEnabled", "DisableLaunchProcessCheck", "TerminateStuckGame", "SteamNoRestart",
                "EarlyModLoader", "DisableShaderCacheSymLink", "UseAltSymLink", "PrintLog", "UseCustomModsDirectory", "CustomModsDirectory", "ApplyModOrder", "ProgressView" };
            string[] game = { "CommandLineArgs", "PlatformLaunchingEnabled", "Platform", "ShouldRelaunchPlatform", "BattlefrontMoreModelMemory" };

            IEnumerable<string> values = global.Select(k => $"{k}={Config.Get<object>(k, null) ?? "(default)"}")
                .Concat(game.Select(k => $"{k}={Config.Get<object>(k, null, ConfigScope.Game) ?? "(default)"}"));
            DiagnosticLog.Log($"Settings ({Path.GetFullPath(App.GlobalSettingsPath + (App.IsEditor ? "/editor_config.json" : "/manager_config.json"))}{(SharedConfig.Enabled ? ", shared_config.json" : "")}): {string.Join(", ", values)}");
        }

        private static void LogModDataFolders()
        {
            string modData = Path.Combine(App.FileSystemManager.BasePath, "ModData");
            if (!Directory.Exists(modData))
            {
                DiagnosticLog.Log($"ModData: {modData} doesn't exist yet");
                return;
            }

            foreach (DirectoryInfo pack in new DirectoryInfo(modData).GetDirectories())
            {
                // where FrostyModExecutor puts them: Update\Patch\Data (DAI and other old games), Data (Veilguard), Patch (MEA and the rest)
                string[] candidates = { Path.Combine(pack.FullName, "Update", "Patch", "Data"), Path.Combine(pack.FullName, "Data"), Path.Combine(pack.FullName, "Patch") };
                string dataPath = candidates.FirstOrDefault(c => File.Exists(Path.Combine(c, "mods.json"))) ?? candidates[0];
                string modsJson = Path.Combine(dataPath, "mods.json");
                string version = Path.Combine(dataPath, "moddata_version.txt");
                DiagnosticLog.Log($"ModData pack '{pack.Name}': {pack.FullName}, made {pack.LastWriteTime:yyyy-MM-dd HH:mm}, mods.json {(File.Exists(modsJson) ? "found" : "missing")}, moddata_version {(File.Exists(version) ? string.Join(", ", File.ReadAllLines(version).Select(l => l.Trim()).Where(l => l.Length > 0)) : "missing")}");
            }
        }

        private static string DescribeDrive(string path)
        {
            try
            {
                DriveInfo drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path)));
                return $"drive {drive.Name} {drive.DriveFormat}, {DiagnosticLog.Size(drive.AvailableFreeSpace)} free";
            }
            catch (Exception e)
            {
                // e.g. a network (UNC) path, which DriveInfo doesn't accept
                return "drive unknown: " + e.Message;
            }
        }

        private const uint Synchronize = 0x00100000;
        private const uint QueryLimitedInformation = 0x1000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

        [DllImport("kernel32.dll")]
        private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32.dll")]
        private static extern bool GetExitCodeProcess(IntPtr handle, out uint exitCode);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        private static int s_watchGeneration;
        private static readonly HashSet<int> s_watchedProcesses = new HashSet<int>();

        // follows the game, and any copy that relaunches it (Steam or the EA app can restart it)
        private static void Watch(string name, string gameFolder)
        {
            // a newer launch takes over, so each game process is only logged once
            int generation = Interlocked.Increment(ref s_watchGeneration);
            TimeSpan wait = TimeSpan.FromSeconds(90);
            HashSet<int> seen = new HashSet<int>();
            int running = 0;
            long lastChange = Stopwatch.GetTimestamp();

            while (seen.Count < 10)
            {
                if (generation != Volatile.Read(ref s_watchGeneration))
                    return;

                foreach (Process process in Process.GetProcessesByName(name))
                {
                    using (process)
                    {
                        if (!seen.Add(process.Id))
                            continue;
                        lock (s_watchedProcesses)
                        {
                            if (!s_watchedProcesses.Add(process.Id))
                                continue;
                        }

                        int processId = process.Id;
                        IntPtr handle = OpenProcess(Synchronize | QueryLimitedInformation, false, processId);
                        int openError = Marshal.GetLastWin32Error();
                        DateTime started;
                        try { started = process.StartTime; } catch { started = DateTime.Now; }

                        Interlocked.Increment(ref running);
                        new Thread(() =>
                        {
                            Run(() => WatchProcess(name, gameFolder, processId, handle, openError, started));
                            Interlocked.Exchange(ref lastChange, Stopwatch.GetTimestamp());
                            Interlocked.Decrement(ref running);
                        }) { IsBackground = true, Name = "Diagnostics game watcher" }.Start();
                    }
                }

                double idleSeconds = (Stopwatch.GetTimestamp() - Interlocked.Read(ref lastChange)) / (double)Stopwatch.Frequency;
                if (Volatile.Read(ref running) == 0 && idleSeconds > wait.TotalSeconds)
                    break;
                Thread.Sleep(250);
            }

            DiagnosticLog.Log((seen.Count == 0) ? $"{name}.exe wasn't seen running within {wait.TotalSeconds:0}s of the launch" : $"No other {name}.exe started within {wait.TotalSeconds:0}s of the last one closing");
        }

        private const uint WaitTimeout = 0x00000102;

        private static void WatchProcess(string name, string gameFolder, int processId, IntPtr handle, int openError, DateTime started)
        {
            DiagnosticLog.Log($"Game process {processId} started at {started:HH:mm:ss}, command line: {GetCommandLine(processId) ?? "(couldn't be read)"}");
            ModuleSampler modules = new ModuleSampler(processId, gameFolder);
            modules.Sample();

            string exit;
            bool normal = false;
            bool relaunch = false;
            bool missed = false;
            if (handle != IntPtr.Zero)
            {
                while (WaitForSingleObject(handle, modules.NextWait) == WaitTimeout)
                    modules.Sample();
                if (GetExitCodeProcess(handle, out uint code))
                {
                    exit = DescribeExitCode(code);
                    relaunch = code == EaRelaunchCode;
                    normal = code == 0 || relaunch;
                }
                else
                    exit = "an unknown exit code";
                CloseHandle(handle);
            }
            else
            {
                while (IsRunning(processId))
                {
                    Thread.Sleep((int)Math.Min(modules.NextWait, 1000));
                    modules.Sample();
                }
                // error 87: it had already closed, as the EA app's first copy of the game does within a second
                missed = openError == 87;
                exit = missed ? "an exit code Frosty was too late to read (if another copy starts right after, this was the EA app's copy protection restarting the game)" : $"an unknown exit code (Windows error {openError} opening the process)";
            }

            modules.Report("before it closed", relaunch || missed);
            DiagnosticLog.Log($"Game process {processId} exited after {(DateTime.Now - started).TotalSeconds:0}s with {exit}");
            if (!normal)
                LogCrashReports(name + ".exe", gameFolder, processId, started.AddSeconds(-5), missed);
        }

        // DLLs seen in the game while it starts; overlays, antivirus hooks and mod loaders show up here
        private sealed class ModuleSampler
        {
            private readonly int m_processId;
            private readonly string m_gameFolder;
            private readonly HashSet<string> m_modules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly Stopwatch m_timer = Stopwatch.StartNew();
            private string m_error;
            private bool m_done;

            public ModuleSampler(int processId, string gameFolder)
            {
                m_processId = processId;
                m_gameFolder = gameFolder;
            }

            public uint NextWait => m_done ? uint.MaxValue : (m_timer.Elapsed.TotalSeconds < 10) ? 200u : 2000u;

            public void Sample()
            {
                if (m_done)
                    return;

                try
                {
                    using (Process process = Process.GetProcessById(m_processId))
                    {
                        foreach (ProcessModule module in process.Modules)
                        {
                            using (module)
                                m_modules.Add(module.FileName);
                        }
                    }
                }
                catch (Exception e)
                {
                    m_error = e.Message;
                }

                if (m_timer.Elapsed.TotalSeconds > 120)
                    Report("in its first 2 minutes", false);
            }

            public void Report(string when, bool quietIfEmpty)
            {
                if (m_done)
                    return;
                m_done = true;

                if (m_modules.Count == 0)
                {
                    if (!quietIfEmpty)
                        DiagnosticLog.Log($"Game process {m_processId}: its DLL list couldn't be read ({m_error ?? "it closed too soon"})");
                    return;
                }

                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
                List<string> fromOthers = new List<string>();
                List<string> fromGame = new List<string>();
                List<string> fromWindows = new List<string>();
                bool hookLoaded = false;
                // [DAV fix] early mod loader and compatibility mode, both decide if the bypass loads in time
                bool earlyLoaderLoaded = false;
                bool compatMode = false;

                foreach (string path in m_modules.OrderBy(p => p))
                {
                    string company = "";
                    string version = "";
                    try
                    {
                        FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
                        company = info.CompanyName?.Trim() ?? "";
                        version = info.FileVersion?.Trim() ?? "";
                    }
                    catch
                    {
                    }

                    string text = $"{path} ({(version.Length > 0 ? "v" + version : "no version")}{(company.Length > 0 ? ", " + company : "")})";
                    bool inWindows = path.StartsWith(windows, StringComparison.OrdinalIgnoreCase);
                    if (!inWindows && Path.GetFileName(path).Equals("CryptBase.dll", StringComparison.OrdinalIgnoreCase))
                        hookLoaded = true;
                    if (!inWindows && Path.GetFileName(path).Equals("version.dll", StringComparison.OrdinalIgnoreCase))
                        earlyLoaderLoaded = true;
                    if (inWindows && (Path.GetFileName(path).Equals("AcLayers.dll", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path).Equals("AcGenral.dll", StringComparison.OrdinalIgnoreCase)))
                        compatMode = true;

                    if (!string.IsNullOrEmpty(m_gameFolder) && path.StartsWith(m_gameFolder, StringComparison.OrdinalIgnoreCase))
                        fromGame.Add(text);
                    else if (inWindows && company.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0)
                        fromWindows.Add(text);
                    else
                        fromOthers.Add(text);
                }

                DiagnosticLog.Log($"Game process {m_processId} loaded {m_modules.Count} DLLs {when}: {fromOthers.Count} from other programs and drivers, {fromGame.Count} from the game folder, {fromWindows.Count} part of Windows; the list is in the diagnostic log file, other programs first");
                foreach (string text in fromOthers)
                    DiagnosticLog.Detail("  DLL (other program) " + text);
                foreach (string text in fromGame)
                    DiagnosticLog.Detail("  DLL (game folder) " + text);
                foreach (string text in fromWindows)
                    DiagnosticLog.Detail("  DLL (Windows) " + text);

                if (!string.IsNullOrEmpty(m_gameFolder) && File.Exists(Path.Combine(m_gameFolder, "CryptBase.dll")))
                    DiagnosticLog.Log($"Frosty's CryptBase.dll {(hookLoaded ? "was loaded by the game" : "was NOT loaded by the game")}");
                if (!string.IsNullOrEmpty(m_gameFolder) && File.Exists(Path.Combine(m_gameFolder, "version.dll.frosty")))
                    DiagnosticLog.Log($"Frosty's early mod loader (version.dll) {(earlyLoaderLoaded ? "was loaded by the game" : "was NOT loaded by the game")}");
                if (compatMode)
                    DiagnosticLog.Log("Windows compatibility mode was active in the game (AcLayers.dll or AcGenral.dll loaded). It is set on the game exe or on the launcher that started it (Properties > Compatibility) and Frosty's loader files may not load with it on." + (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) ? " On Steam, Skip Steam Restart (Options > Dragon Age The Veilguard) works around it." : ""));
            }
        }

        private static bool IsRunning(int processId)
        {
            try
            {
                using (Process.GetProcessById(processId))
                    return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static string GetCommandLine(int processId)
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher($"SELECT CommandLine FROM Win32_Process WHERE ProcessId = {processId}"))
                {
                    foreach (ManagementBaseObject obj in searcher.Get())
                        return obj["CommandLine"] as string;
                }
            }
            catch
            {
            }
            return null;
        }

        private const uint EaRelaunchCode = 0x000186AA;

        private static string DescribeExitCode(uint code)
        {
            string meaning;
            switch (code)
            {
                case 0: meaning = "normal exit"; break;
                case 1: meaning = "ended from outside, e.g. Task Manager, or the game reported an error"; break;
                // [DAV fix] Alt+F4 can end Veilguard with it too, without a dump
                case 0xC0000005: meaning = ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) ? "access violation: a crash, or Alt+F4 if no crash dump is listed below" : "access violation, a crash"; break;
                case 0xC0000409: meaning = "stack buffer overrun or fail-fast, a crash"; break;
                case 0xC0000374: meaning = "heap corruption, a crash"; break;
                case 0xC000001D: meaning = "illegal instruction, a crash"; break;
                case 0xC0000135: meaning = "a DLL was not found"; break;
                case 0xC000007B: meaning = "a 32/64-bit DLL mismatch"; break;
                case 0xC0000142: meaning = "a DLL failed to initialize"; break;
                case 0x80000003: meaning = "breakpoint, a crash"; break;
                case 0xE06D7363: meaning = "unhandled C++ exception, a crash"; break;
                case 0x40010004: meaning = "closed by Windows or another program"; break;
                case EaRelaunchCode: meaning = "the EA app's copy protection restarting the game, normal"; break;
                default: meaning = null; break;
            }
            return $"exit code 0x{code:X8}" + ((meaning != null) ? $" ({meaning})" : "");
        }

        // Windows Error Reporting names the module that crashed; the game can also leave a crash dump
        private static void LogCrashReports(string exeName, string gameFolder, int processId, DateTime since, bool onlyIfFound)
        {
            string prefix = $"Game process {processId}: ";
            string[] sources = { "Application Error", "Application Hang", "Windows Error Reporting" };
            Stopwatch timer = Stopwatch.StartNew();
            bool found = false;

            // the report can take a few seconds to appear
            while (!found && timer.Elapsed < TimeSpan.FromSeconds(20))
            {
                Thread.Sleep(3000);
                using (EventLog log = new EventLog("Application"))
                {
                    EventLogEntryCollection entries = log.Entries;
                    for (int i = entries.Count - 1; i >= 0 && i >= entries.Count - 500; i--)
                    {
                        EventLogEntry entry = entries[i];
                        if (entry.TimeGenerated < since)
                            break;
                        if (!sources.Contains(entry.Source) || entry.Message.IndexOf(exeName, StringComparison.OrdinalIgnoreCase) < 0)
                            continue;

                        string[] fields = entry.ReplacementStrings;
                        if (entry.Source == "Application Error" && (entry.InstanceId & 0xFFFF) == 1000 && fields != null && fields.Length >= 8)
                        {
                            string modulePath = (fields.Length > 11) ? fields[11] : fields[3];
                            DiagnosticLog.Log($"{prefix}crash at {entry.TimeGenerated:HH:mm:ss}, faulting module {fields[3]} v{fields[4]} at offset 0x{fields[7].Replace("0x", "")}, exception code 0x{fields[6].Replace("0x", "")}; module path {modulePath}{((fields.Length > 8) ? "; process id in the report 0x" + fields[8].Replace("0x", "") : "")}");
                        }

                        string message = string.Join(" | ", entry.Message.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()));
                        DiagnosticLog.Log($"{prefix}Windows event log ({entry.Source}, {entry.TimeGenerated:HH:mm:ss}): {((message.Length > 1500) ? message.Substring(0, 1500) + "..." : message)}");
                        found = true;
                    }
                }
            }

            if (!found && !onlyIfFound)
                DiagnosticLog.Log(prefix + "no crash report in the Windows event log");

            bool reportFound = false;
            Run(() => reportFound = LogErrorReports(exeName, prefix, since));
            Run(() => LogCrashDumps(gameFolder, prefix, since, onlyIfFound));

            if (!found && !reportFound && !onlyIfFound)
            {
                object disabled = ReadRegistry(@"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled") ?? ReadRegistry(@"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled");
                DiagnosticLog.Log($"{prefix}Windows Error Reporting is {((disabled != null && Convert.ToInt32(disabled) == 1) ? "turned OFF on this PC, so Windows can't name the crashing module" : "on")}; with no report, the game may have handled the error itself and closed");
            }
        }

        // the report folders keep the crash details even when the event log entry is missing
        private static bool LogErrorReports(string exeName, string prefix, DateTime since)
        {
            string[] roots =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            };

            bool found = false;
            foreach (string root in roots)
            {
                foreach (string kind in new[] { "ReportArchive", "ReportQueue" })
                {
                    DirectoryInfo folder = new DirectoryInfo(Path.Combine(root, "Microsoft", "Windows", "WER", kind));
                    if (!folder.Exists)
                        continue;

                    IEnumerable<DirectoryInfo> reports;
                    try
                    {
                        reports = folder.GetDirectories().Where(d => d.CreationTime >= since).ToList();
                    }
                    catch (UnauthorizedAccessException)
                    {
                        continue;
                    }

                    foreach (DirectoryInfo report in reports)
                    {
                        string wer = Path.Combine(report.FullName, "Report.wer");
                        if (!File.Exists(wer))
                            continue;

                        string[] lines = File.ReadAllLines(wer);
                        if (!lines.Any(l => l.IndexOf(exeName, StringComparison.OrdinalIgnoreCase) >= 0))
                            continue;

                        // Sig[n].Name / Sig[n].Value pairs, e.g. Fault Module Name, Exception Code, Exception Offset
                        Dictionary<string, string> values = lines.Select(l => l.Split(new[] { '=' }, 2)).Where(p => p.Length == 2).GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.First()[1]);
                        List<string> signature = new List<string>();
                        for (int i = 0; values.ContainsKey($"Sig[{i}].Name"); i++)
                            signature.Add($"{values[$"Sig[{i}].Name"]}={(values.TryGetValue($"Sig[{i}].Value", out string v) ? v : "")}");

                        string eventType = values.TryGetValue("EventType", out string type) ? type : "?";
                        DiagnosticLog.Log($"{prefix}Windows error report {report.FullName} ({eventType}): {string.Join(", ", signature)}");
                        found = true;
                    }
                }
            }
            return found;
        }

        private static void LogCrashDumps(string gameFolder, string prefix, DateTime since, bool onlyIfFound)
        {
            List<string> folders = new List<string>
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps"),
                Path.GetTempPath()
            };
            if (!string.IsNullOrEmpty(gameFolder))
                folders.Add(gameFolder);
            // [DAV fix] Veilguard writes its own here
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
                folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "BioWare", "Dragon Age The Veilguard", "CrashDumps"));

            List<string> dumps = new List<string>();
            foreach (string folder in folders.Where(Directory.Exists))
            {
                try
                {
                    dumps.AddRange(new DirectoryInfo(folder).GetFiles("*.*dmp").Where(f => f.LastWriteTime >= since).Select(f => $"{f.FullName} ({DiagnosticLog.Size(f.Length)})"));
                }
                catch (Exception e)
                {
                    DiagnosticLog.Detail($"  couldn't look for crash dumps in {folder}: {e.Message}");
                }
            }
            if (dumps.Count > 0 || !onlyIfFound)
                DiagnosticLog.Log($"{prefix}crash dump files written since it started: {(dumps.Count > 0 ? string.Join("; ", dumps) : "none")}");
        }
    }
}
