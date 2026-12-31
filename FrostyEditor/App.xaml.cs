using System;
using System.IO;
using System.Reflection;
using System.Windows;
using FrostySdk.Managers;
using FrostySdk;
using FrostyEditor.Windows;
using Frosty.Controls;
using FrostySdk.Interfaces;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Managers;
using FrostyCore;
using FrostySdk.Managers.Entries;
using Frosty.Core.Windows;
using System.Media;
using System.Runtime.ExceptionServices;
using System.Security;
using System.Threading;
using System.Windows.Threading;

namespace FrostyEditor
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App
    {
        public static AssetManager AssetManager { get => Frosty.Core.App.AssetManager; set => Frosty.Core.App.AssetManager = value; }
        public static ResourceManager ResourceManager { get => Frosty.Core.App.ResourceManager; set => Frosty.Core.App.ResourceManager = value; }
        public static FileSystemManager FileSystem { get => Frosty.Core.App.FileSystemManager; set => Frosty.Core.App.FileSystemManager = value; }
        public static PluginManager PluginManager { get => Frosty.Core.App.PluginManager; private set => Frosty.Core.App.PluginManager = value; }
        public static NotificationManager NotificationManager { get => Frosty.Core.App.NotificationManager; private set => Frosty.Core.App.NotificationManager = value; }

        public static EbxAssetEntry SelectedAsset { get => Frosty.Core.App.SelectedAsset; set => Frosty.Core.App.SelectedAsset = value; }
        public static ILogger Logger { get => Frosty.Core.App.Logger; private set => Frosty.Core.App.Logger = value; }

        public static string SelectedPack { get => Frosty.Core.App.SelectedPack; set => Frosty.Core.App.SelectedPack = value; }

        private static long startTime;

        public static bool OpenProject {
            get => m_openProject;
            set => m_openProject = value;
        }

        public static string LaunchArgs { get; private set; }

        // the Editor opens with this project
        internal static void StartWith(string project)
        {
            OpenProject = true;
            LaunchArgs = project;
        }

        private static bool m_openProject;

        private FrostyConfiguration m_defaultConfig;

        // [Editor fix] for the crash copy, since Application.MainWindow can only be read on the main thread
        internal static MainWindow EditorWindow;

        private bool m_crashShown;

        public App()
        {
            Assembly entryAssembly = Assembly.GetEntryAssembly();
            // [Fork] same fork version as the Mod Manager
            string version = entryAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? entryAssembly.GetName().Version.ToString();
            Frosty.Core.App.Version = version + " - " + Frosty.Core.App.BuildVersion;

            Environment.CurrentDirectory = AppDomain.CurrentDomain.BaseDirectory;

            Logger = new FrostyLogger();
            Logger.Log("Universal Frosty Editor v{0}", Frosty.Core.App.Version);

            FileUnblocker.UnblockDirectory(".\\");
            AppDomain.CurrentDomain.AssemblyResolve += CurrentDomain_AssemblyResolve;

            TypeLibrary.Initialize();
            PluginManager = new PluginManager(Logger, PluginManagerType.Editor, ReplacedPlugins.Skip);
            ProfilesLibrary.Initialize(PluginManager.Profiles);

            NotificationManager = new NotificationManager();

#if !FROSTY_DEVELOPER
            // for displaying exception box on all unhandled exceptions
            DispatcherUnhandledException += App_DispatcherUnhandledException;
            // [Editor fix] errors on other threads closed the Editor with no message, crash copy or crash log
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
#endif
            Exit += Application_Exit;

#if FROSTY_DEVELOPER
            Frosty.Core.App.Version += " (Developer)";
#elif FROSTY_ALPHA
            Frosty.Core.App.Version += $" (ALPHA {Frosty.Core.App.Version})";
#elif FROSTY_BETA
            Frosty.Core.App.Version += $" (BETA {Frosty.Core.App.Version})";
#endif
        }

        private void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            if (Scenery.SceneryEditorWindow.Catches(e.Exception))
            {
                e.Handled = true;
                return;
            }
            ShowCrash(e.Exception);
        }

        private void ShowCrash(Exception exp)
        {
            m_crashShown = true;

            if (MainWindow is MainWindow win)
                win.SaveCrashCopy();

            try
            {
                FrostyExceptionBox.Show(exp, "Universal Frosty Editor");
            }
            catch (Exception)
            {
                ShowCrashWithoutWindow(exp);
            }
            Environment.Exit(0);
        }

        [HandleProcessCorruptedStateExceptions, SecurityCritical]
        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception exp = e.ExceptionObject as Exception ?? new Exception("Unknown error");

            try
            {
                // [Editor fix] 5 seconds for a stuck main thread to answer, not for the crash window
                Dispatcher.Invoke(() =>
                {
                    if (!m_crashShown)
                        ShowCrash(exp);
                }, DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(5));

                // [Editor fix] returning here would close the crash window of an earlier error
                if (!Dispatcher.CheckAccess())
                    Thread.Sleep(Timeout.Infinite);
            }
            catch (Exception)
            {
                // [Editor fix] the Editor was already closing, so only the log is written
                if (Dispatcher.HasShutdownStarted)
                {
                    FrostyExceptionBox.WriteCrashLog(exp);
                    return;
                }

                EditorWindow?.SaveCrashCopy();
                ShowCrashWithoutWindow(exp);
            }
        }

        private static void ShowCrashWithoutWindow(Exception exp)
        {
            try
            {
                FrostyExceptionBox.WriteCrashLog(exp);
            }
            catch
            {
            }
            MessageBox.Show("The Editor ran into an error and has to close.\n\n" + exp.Message + "\n\nThe newest file in the CrashLogs folder has the details. If you had unsaved work, it also says where the copy was saved.",
                "Universal Frosty Editor", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private static Assembly CurrentDomain_AssemblyResolve(object sender, ResolveEventArgs args)
        {
            string dllName = args.Name.Contains(",") ? args.Name.Substring(0, args.Name.IndexOf(',')) : args.Name;
            if (dllName.StartsWith("SharpDX") || dllName.StartsWith("Newtonsoft") || dllName.StartsWith("Ookii") || dllName == "GongSolutions.WPF.DragDrop" || dllName == "Mono.Cecil")
            {
                FileInfo fi = new FileInfo(Assembly.GetExecutingAssembly().FullName);
                return Assembly.LoadFile(fi.DirectoryName + "/ThirdParty/" + dllName + ".dll");
            }
            
            if (dllName.Equals("EbxClasses"))
            {
                FileInfo fi = new FileInfo(Assembly.GetExecutingAssembly().FullName);
                return Assembly.LoadFile(fi.DirectoryName + "/Profiles/" + ProfilesLibrary.SDKFilename + ".dll");
            }
            
            if (dllName.Equals("AssetBankClasses"))
            {
                FileInfo fi = new FileInfo(Assembly.GetExecutingAssembly().FullName);
                return Assembly.LoadFile(fi.DirectoryName + "/AssetBankProfiles/" + ProfilesLibrary.SDKFilename + ".dll");
            }
            
            if (PluginManager != null)
            {
                if (PluginManager.IsThirdPartyDll(dllName))
                {
                    FileInfo fi = new FileInfo(Assembly.GetExecutingAssembly().FullName);
                    return Assembly.LoadFile(fi.DirectoryName + "/ThirdParty/" + dllName + ".dll");
                }

                return PluginManager.GetPluginAssembly(dllName);
            }

            return null;
        }

        public static void UpdateDiscordRpc(string state)
        {
            if (!Config.Get<bool>("DiscordRPCEnabled", false))
                return;

            bool enabled = Config.Get<bool>("DiscordRPCHideProject", false);

            DiscordRichPresence discordPresence = new DiscordRichPresence
            {
                details = ProfilesLibrary.DisplayName?.Replace("™", ""),
                state = state,
                startTimestamp = startTime,
                largeImageKey = "frostylogobig",
                largeImageText = "Universal Frosty Editor v" + Frosty.Core.App.Version.Replace(" (Developer)", "")
            };

            if (Current.MainWindow is MainWindow && !enabled)
            {
                if (ProfilesLibrary.EnableExecution)
                {
                    discordPresence.smallImageKey = "frostyprojectsmall";
                    discordPresence.smallImageText = (Current.MainWindow as MainWindow)?.Project.DisplayName.Replace(".fbproject", "");
                }
                else
                {
                    discordPresence.smallImageKey = "frostyreadonlysmall";
                    discordPresence.smallImageText = "Read-Only Profile";
                }
            }

            DiscordRPC.Discord_UpdatePresence(ref discordPresence);
        }

        public static void InitDiscordRpc()
        {
            if (Config.Get<bool>("DiscordRPCEnabled", false))
            {
                DiscordEventHandlers handlers = new DiscordEventHandlers
                {
                    ready = System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate<ReadyCallback>(DiscordReady),
                    disconnected = System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate<DisconnectedCallback>(DiscordDisconnected),
                    errored = System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate<ErroredCallback>(DiscordErrored),
                    joinGame = System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate<JoinGameCallback>(DiscordJoinGame),
                    spectateGame = System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate<SpectateGameCallback>(DiscordSpectateGame),
                    joinRequest = System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate<JoinRequestCallback>(DiscordJoinRequest)
                };

                startTime = DateTimeOffset.Now.ToUnixTimeSeconds();
                DiscordRPC.Discord_Initialize("478035914132815883", ref handlers, 1);
            }
        }

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            if (!File.Exists($"{Frosty.Core.App.GlobalSettingsPath}/editor_config.json"))
            {
                FrostyEditor.Windows.SetupWindow.IsNewUser = !File.Exists("config.json");
                Config.UpgradeConfigs();
            }

            Config.Load();

            // [Fork] the settings the Editor shares with the Mod Manager
            EditorOptionsData.ApplyPerformanceSettings();
            EditorOptionsData.ApplyCacheFolder();
            EditorOptionsData.ApplyLogCleanup();
            // [Fork] the log is always saved to the Logs folder, like in the Mod Manager
            FrostySdk.DiagnosticLog.StartLogFile(FrostySdk.DiagnosticLog.LogsFolder, (Logger as FrostyCore.FrostyLogger)?.LogText);
            EditorOptionsData.ApplyDiagnosticSetting();
            EditorOptionsData.ApplyTheme();
            EditorOptionsData.ApplyColumnDividers();
            EditorOptionsData.ApplySmoothResize();
            FrostyWindow.HasWideEdges = true;
            FrostyWindow.SmoothAllEdges = true;
            ToolTipSwitch.Start();
            if (LoadProfileWindow.ReadLayout() == LoadProfileWindow.OriginalLayout)
                StartupUri = new Uri("/FrostyEditor;component/Windows/PrelaunchWindow2.xaml", UriKind.Relative);

            //check args to see if it is loading a project
            if (e.Args.Length > 0) {
                string arg = e.Args[0];
                
                if (arg.Contains(".fbproject"))
                {
                    m_openProject = true;
                    LaunchArgs = arg;
                }
            }
        }

        private static void Application_Exit(object sender, ExitEventArgs e)
        {
            // disable DiscordRPC
            if (Config.Current != null && Config.Get<bool>("DiscordRPCEnabled", false))
            {
                DiscordRPC.Discord_Shutdown();
            }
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
                            UpdateCheckerWindow win = new UpdateCheckerWindow();
                            win.Owner = Current.MainWindow;
                            if (win.ShowDialog() == true)
                            {
                                System.Diagnostics.Process.Start(UpdateCheckerUtils.UpdateUrl);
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

        private static void DiscordReady(DiscordUser user)
        {
            //throw new NotImplementedException();
        }

        private static void DiscordDisconnected(int errorCode, string message)
        {
            //throw new NotImplementedException();
        }

        private static void DiscordErrored(int errorCode, string message)
        {
            //throw new NotImplementedException();
        }

        private static void DiscordJoinGame(string joinSecret)
        {
            //throw new NotImplementedException();
        }

        private static void DiscordSpectateGame(string spectateSecret)
        {
            //throw new NotImplementedException();
        }

        private static void DiscordJoinRequest(DiscordUser request)
        {
            //throw new NotImplementedException();
        }
    }
}
