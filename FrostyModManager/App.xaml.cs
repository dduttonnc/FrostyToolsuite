using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Managers;
using Frosty.Core.Windows;
using FrostyCore;
using FrostySdk;
using FrostySdk.Interfaces;
using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security;
using System.Text;
using System.Windows;

namespace FrostyModManager
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App
    {
        public static ILogger Logger { get => Frosty.Core.App.Logger; private set => Frosty.Core.App.Logger = value; }
        
        public static string SelectedPack { get => Frosty.Core.App.SelectedPack; set => Frosty.Core.App.SelectedPack = value; }

        public static bool LaunchGameImmediately 
        { 
            get => launchGameImmediately;
            set => launchGameImmediately = value;
        }

        public static string LaunchProfile { get; private set; }

        // [Fork] set when the Mod Manager restarts itself into the same game
        public static string StartProfile { get; private set; }

        // [Fork] Launch on the Load Profile window: StartPlay repeats it after a restart, LaunchAfterLoad launches once the Mod Manager has loaded
        public static bool StartPlay { get; private set; }
        public static bool LaunchAfterLoad { get; set; }
        public static string LaunchArgs { get; private set; }

        // [Fork] Shift held at start shows the game list even when a game is remembered
        public static bool ShiftAtStart { get; private set; }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        public static bool ShiftHeld() => (GetAsyncKeyState(0x10) & 0x8000) != 0;

        public static PluginManager PluginManager { get => Frosty.Core.App.PluginManager; private set => Frosty.Core.App.PluginManager = value; }
        public static NotificationManager NotificationManager { get => Frosty.Core.App.NotificationManager; private set => Frosty.Core.App.NotificationManager = value; }

        private List<FrostyConfiguration> configs = new List<FrostyConfiguration>();
        private FrostyConfiguration defaultConfig = null;

        private Config ini = new Config();

        private static bool launchGameImmediately;

        public App()
        {
            Assembly entryAssembly = Assembly.GetEntryAssembly();
            // [Fork] the fork's own version (e.g. 1.8) when one is set
            string version = entryAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? entryAssembly.GetName().Version.ToString();
            Frosty.Core.App.Version = version + " - " + Frosty.Core.App.BuildVersion;

            Frosty.Core.App.IsEditor = false;
            Frosty.Core.App.Title = "Universal Frosty Mod Manager";

            Logger = new FrostyLogger();
            Logger.Log("Universal Frosty Mod Manager v{0}", Frosty.Core.App.Version);
            if (WineSupport.IsWine)
            {
                Logger.Log(WineSupport.Describe());
                string xalia = WineSupport.EndXalia();
                if (xalia != null)
                    Logger.Log("{0}", xalia);

                // [Linux fix] backups and safety copies use the Linux user's own Documents, not the one inside the prefix
                try
                {
                    string documents = WineSupport.HostDocuments;
                    Logger.Log((documents != null) ? "Linux: backups and safety copies use {0}" : "Linux: your Linux home folder wasn't found, so safety copies stay in the Documents folder Wine gives Frosty", documents);
                    int moved = BackupTools.MoveLinuxSafetyCopies(out string safetyFolder);
                    if (moved > 0)
                        Logger.Log("Linux: moved {0} 'Settings before restore' {1} to {2}", moved, (moved == 1) ? "copy" : "copies", safetyFolder);
                }
                catch (Exception e)
                {
                    Logger.Log("Linux: could not check where backups go ({0})", e.Message);
                }
            }

            FileUnblocker.UnblockDirectory(".\\");
            AppDomain.CurrentDomain.AssemblyResolve += CurrentDomain_AssemblyResolve;

            TypeLibrary.Initialize();
            PluginManager = new PluginManager(Logger, PluginManagerType.ModManager);
            ProfilesLibrary.Initialize(PluginManager.Profiles);

            NotificationManager = new NotificationManager();

            // for displaying exception box on all unhandled exceptions
            DispatcherUnhandledException += App_DispatcherUnhandledException;
            // [Fork] errors on other threads, and access violations, closed Frosty with nothing in the log
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;

#if FROSTY_DEVELOPER
            Frosty.Core.App.Version += " (Developer)";
#elif FROSTY_ALPHA
            Frosty.Core.App.Version += $" (ALPHA {Frosty.Core.App.Version})";
#elif FROSTY_BETA
            Frosty.Core.App.Version += $" (BETA {Frosty.Core.App.Version})";
#endif
        }

        private static void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            Exception exp = e.Exception;
            DiagnosticLog.Detail("Unhandled error: " + exp);
            TrayIcon.Remove();

            FrostyExceptionBox.Show(exp, "Universal Frosty Mod Manager");
            Environment.Exit(0);
        }

        [HandleProcessCorruptedStateExceptions, SecurityCritical]
        private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            try
            {
                DiagnosticLog.WriteLine($"[{DateTime.Now.ToLongTimeString()}]: [Core] (ERROR) Frosty closed because of an error it couldn't recover from: {e.ExceptionObject}");
                DiagnosticLog.Flush();
            }
            catch
            {
            }
        }

        private static Assembly CurrentDomain_AssemblyResolve(object sender, ResolveEventArgs args)
        {
            string dllName = args.Name.Contains(",") ? args.Name.Substring(0, args.Name.IndexOf(',')) : args.Name;
            if (dllName.StartsWith("SharpDX") || dllName.StartsWith("Newtonsoft") || dllName.StartsWith("Ookii") || dllName == "Mono.Cecil" || dllName.StartsWith("GongSolutions") && !dllName.EndsWith(".resources"))
            {
                FileInfo fi = new FileInfo(Assembly.GetExecutingAssembly().FullName);
                return Assembly.LoadFile(fi.DirectoryName + "/ThirdParty/" + dllName + ".dll");
            }

            if (dllName.Equals("EbxClasses"))
            {
                FileInfo fi = new FileInfo(Assembly.GetExecutingAssembly().FullName);
                return Assembly.LoadFile(fi.DirectoryName + "/Profiles/" + ProfilesLibrary.SDKFilename + ".dll");
            }

            if (PluginManager != null)
            {
                if (dllName.StartsWith("GongSolutions"))
                {
                    FileInfo fi = new FileInfo(Assembly.GetExecutingAssembly().FullName);
                    return PluginManager.GetPluginAssembly(fi.DirectoryName + "/ThirdParty/" + dllName);
                }
                
                return PluginManager.GetPluginAssembly(dllName);
            }

            return null;
        }

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            ShiftAtStart = ShiftHeld();

            if (!File.Exists($"{Frosty.Core.App.GlobalSettingsPath}/manager_config.json"))
            {
                Config.UpgradeConfigs();
            }

            Config.Load();
            // [Fork] CPU Threads and CPU Priority options
            Frosty.Core.Windows.ModManagerOptionsData.ApplyPerformanceSettings();
            Frosty.Core.Windows.ModManagerOptionsData.ApplyCacheFolder();
            Frosty.Core.Windows.ModManagerOptionsData.ApplyLogCleanup();
            // [Fork] the log is always saved to the Logs folder
            DiagnosticLog.StartLogFile(DiagnosticLog.LogsFolder, (Logger as FrostyLogger)?.LogText);
            System.Threading.Tasks.Task.Run(() => DiagnosticReport.LogPreviousCrash());
            Frosty.Core.Windows.ModManagerOptionsData.ApplyDiagnosticSetting();
            // [MEC fix] older builds shipped the offline fix dll, which antivirus flags
            MirrorsEdgeOfflineFix.RemoveOldShippedCopy();
            Frosty.Core.Windows.ModManagerOptionsData.ApplyTheme();
            OriginalLook.Apply();
            // [Fork] Icons and Font Size options
            Frosty.Core.Windows.ModManagerOptionsData.ApplyIconSet();
            Frosty.Core.Windows.ModManagerOptionsData.ApplyFontSize();
            Frosty.Core.Windows.ModManagerOptionsData.ApplyColumnDividers();
            Frosty.Core.Windows.ModManagerOptionsData.ApplySmoothResize();
            Frosty.Core.Windows.ModManagerOptionsData.ApplyModTooltips();
            Frosty.Core.Windows.ModManagerOptionsData.ApplyToolbarTools();
            Frosty.Core.Windows.ModManagerOptionsData.ApplyShortcutButton();
            Frosty.Core.Windows.ModManagerOptionsData.ApplyPaneArt();
            Frosty.Core.Windows.ModManagerOptionsData.ApplyLogWrap();

            // [Fork] Single Instance option; a desktop shortcut still launches while Frosty is open
            bool shortcut = e.Args.Length > 2 && e.Args[0] == DesktopShortcut.Argument;
            if (!shortcut && !SingleInstance.Check())
            {
                Current.Shutdown();
                return;
            }

            StringBuilder sb = new StringBuilder();
            if (e.Args.Length > 0)
            {
                string arg = e.Args[0];
                if (arg == "-launch")
                {
                    if (e.Args.Length < 2)
                    {
                        FrostyMessageBox.Show("-launch argument found, but missing profile name", "Universal Frosty Mod Manager");
                        Current.Shutdown();
                        return;
                    }

                    launchGameImmediately = true;
                    LaunchProfile = e.Args[1];

                    for (int i = 2; i < e.Args.Length; i++)
                    {
                        arg = e.Args[i];
                        sb.Append(arg + " ");
                    }
                }
                // [Fork] desktop shortcut: -shortcut "<profile>" "<pack>" [game args]
                else if (arg == DesktopShortcut.Argument && e.Args.Length > 2)
                {
                    for (int i = 3; i < e.Args.Length; i++)
                        sb.Append(e.Args[i] + " ");
                    LaunchArgs = sb.ToString().Trim();

                    string profile = e.Args[1];
                    string pack = e.Args[2];
                    Dispatcher.BeginInvoke(new Action(() => DesktopShortcut.Run(profile, pack)));
                    return;
                }
                else if (arg == "-profile" && e.Args.Length > 1)
                {
                    StartProfile = e.Args[1];
                    string then = e.Args.Length > 2 ? e.Args[2] : "";
                    StartPlay = then == "-play";
                    LaunchAfterLoad = then == "-loadandplay";
                }
            }

            LaunchArgs = sb.ToString().Trim();

            // [Fork] set here so a desktop shortcut can start without the Load Profile window
            StartupUri = new Uri("/FrostyModManager;component/Windows/PrelaunchWindow2.xaml", UriKind.Relative);
        }

        public static void CheckVersion()
        {
            //bool checkPrerelease = Config.Get<bool>("UpdateCheckPrerelease", false);
            Version localVersion = new Version(Frosty.Core.App.BuildVersion);

            try
            {
                if (UpdateCheckerUtils.CheckVersion(false, localVersion))
                {
                    System.Threading.Tasks.Task.Run(() =>
                    {
                        Current.Dispatcher.Invoke(delegate {
                            SystemSounds.Exclamation.Play();
                            UpdateCheckerWindow win = new UpdateCheckerWindow { Owner = Current.MainWindow };
                            if (win.ShowDialog() == true)
                            {
                                System.Diagnostics.Process.Start(UpdateCheckerUtils.ReleasesUrl);
                            }
                        });
                    });
                }
            }
            catch (Exception e)
            {
                // [Fork] a failed update check is logged instead of shown at every startup
                Frosty.Core.App.Logger?.Log("Update check skipped: {0}", e.Message);
            }
        }
    }
}
