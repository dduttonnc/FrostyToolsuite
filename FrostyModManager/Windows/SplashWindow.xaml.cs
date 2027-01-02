using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Legacy;
using Frosty.Core.Windows;
using FrostySdk;
using FrostySdk.Converters;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace FrostyModManager.Windows
{
    /// <summary>
    /// Interaction logic for SplashWindow.xaml
    /// </summary>
    public partial class SplashWindow
    {
        private class SplashWindowLogger : ILogger, ILoadingListLogger, INotifyPropertyChanged
        {
            private SplashWindow parent;

            private double progress;
            private string status;
            private string loadingList = "";
            private readonly DetailsSizer loadingListSizer = new DetailsSizer();
            private bool detailed = ModManagerOptionsData.IsDetailedProgressView();

            public event PropertyChangedEventHandler PropertyChanged;

            /// <summary>
            /// The progress of the current task.
            /// </summary>
            public double Progress {
                get {
                    return progress;
                }
                set {
                    if (value != progress)
                    {
                        progress = value;
                        NotifyPropertyChanged();
                    }
                }
            }

            /// <summary>
            /// The splash window's status.
            /// </summary>
            public string Status {
                get {
                    return status;
                }
                set {
                    if (value != status)
                    {
                        status = value;
                        NotifyPropertyChanged();
                    }
                }
            }

            public string LoadingList {
                get {
                    return loadingList;
                }
                set {
                    if (value != loadingList)
                    {
                        loadingList = value;
                        if (loadingListSizer.Grow(loadingList))
                            NotifyPropertyChanged(nameof(LoadingListRoom));
                        NotifyPropertyChanged();
                    }
                }
            }

            public string LoadingListRoom => loadingListSizer.Text;

            public SplashWindowLogger(SplashWindow inParent)
            {
                parent = inParent;

                // Utilize DataBindings to eliminate need for Dispatcher
                BindingOperations.SetBinding(parent.logTextBox, TextBlock.TextProperty, new Binding("Status")
                {
                    Source = this
                });
                BindingOperations.SetBinding(parent.loadingListTextBlock, TextBlock.TextProperty, new Binding("LoadingList")
                {
                    Source = this
                });
                BindingOperations.SetBinding(parent.loadingListSizer, TextBlock.TextProperty, new Binding("LoadingListRoom")
                {
                    Source = this
                });
                BindingOperations.SetBinding(parent.progressBar, ProgressBar.ValueProperty, new Binding("Progress")
                {
                    Source = this
                });

                TaskbarProgress.For(parent).ProgressState = TaskbarItemProgressState.Normal;

                BindingOperations.SetBinding(TaskbarProgress.For(parent), TaskbarItemInfo.ProgressValueProperty, new Binding("Progress")
                {
                    Converter = new DelegateBasedValueConverter(),
                    ConverterParameter = new Func<object, object>(delegate (object value) {
                        return (double)value / 100.0;
                    }),
                    Source = this,
                });
            }

            private void NotifyPropertyChanged([CallerMemberName] string propertyName = "")
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }

            public void Log(string text, params object[] vars)
            {
                string fullText = string.Format(text, vars);

                if (fullText.StartsWith("progress:"))
                {
                    fullText = fullText.Replace("progress:", "");
                    Progress = double.Parse(fullText);
                }
                else
                {
                    Status = fullText;
                }
            }

            public void LogLoadingList(string text)
            {
                if (detailed)
                    LoadingList = text;
            }

            public void LogError(string text, params object[] vars)
            {
            }

            public void LogWarning(string text, params object[] vars)
            {
            }
        }

        public SplashWindow()
        {
            FrostyThemeManager.KeepUsualControls(this);
            InitializeComponent();

            // [Fork] also holds the height if a line comes out taller than the hidden ones
            loadingListPanel.SizeChanged += (s, e) => loadingListPanel.MinHeight = Math.Max(loadingListPanel.MinHeight, e.NewSize.Height);

            // [Fork] the window grows while data loads; keep it centered
            SizeChanged += (s, e) =>
            {
                if (e.HeightChanged && e.PreviousSize.Height > 0)
                    Top -= (e.NewSize.Height - e.PreviousSize.Height) / 2;
            };

            TaskbarProgress.For(this);
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // load encryption key for profiles that require it
            if (ProfilesLibrary.RequiresKey)
            {
                byte[] keyData = null;
                if (!File.Exists(ProfilesLibrary.CacheName + ".key"))
                {
                    // prompt for encryption key
                    KeyPromptWindow keyPromptWin = new KeyPromptWindow();
                    if (keyPromptWin.ShowDialog() == false)
                    {
                        FrostyMessageBox.Show("Encryption key not entered. Unable to load profile.", "Universal Frosty Mod Manager");
                        Close();
                        return;
                    }

                    keyData = keyPromptWin.EncryptionKey;
                    using (NativeWriter writer = new NativeWriter(new FileStream(ProfilesLibrary.CacheName + ".key", FileMode.Create)))
                        writer.Write(keyData);
                }
                else
                {
                    // otherwise just read the key from file
                    keyData = NativeReader.ReadInStream(new FileStream(ProfilesLibrary.CacheName + ".key", FileMode.Open, FileAccess.Read));
                }

                // add primary encryption key
                byte[] key = new byte[0x10];

                try
                {
                    Array.Copy(keyData, key, 0x10);
                    KeyManager.Instance.AddKey("Key1", key);
                }
                catch
                {
                    File.Delete(ProfilesLibrary.CacheName + ".key");
                    FrostyMessageBox.Show("Encryption key is invalid. Unable to load profile.", "Universal Frosty Mod Manager");
                    Close();
                    return;
                }

                if (keyData.Length > 0x10)
                {
                    try
                    {
                        // add additional encryption keys
                        key = new byte[0x10];
                        Array.Copy(keyData, 0x10, key, 0, 0x10);
                        KeyManager.Instance.AddKey("Key2", key);

                        key = new byte[0x4000];
                        Array.Copy(keyData, 0x20, key, 0, 0x4000);
                        KeyManager.Instance.AddKey("Key3", key);
                    }
                    catch
                    {
                        File.Delete(ProfilesLibrary.CacheName + ".key");
                        FrostyMessageBox.Show("Encryption key is invalid. Unable to load profile.", "Universal Frosty Mod Manager");
                        Close();
                        return;
                    }
                }
            }

            Config.Save();

            App.Logger.Log("Loading profile for " + ProfilesLibrary.DisplayName);

            header.ShowProfile();

            DirectoryInfo di = new DirectoryInfo("Caches");
            if (!Directory.Exists(di.FullName))
            {
                Directory.CreateDirectory(di.FullName);
            }

            // move any existing cache/sbdata.cas file over to the new caches directory
            foreach (var cacheName in Directory.EnumerateFiles(new FileInfo(Assembly.GetEntryAssembly().FullName).DirectoryName, "*.cache"))
            {
                FileInfo fi = new FileInfo(cacheName);
                File.Move(fi.FullName, ".\\Caches\\" + fi.Name);

                string sbDataName = fi.FullName.Replace(".cache", ".sbdata");
                if (File.Exists(sbDataName))
                    File.Move(sbDataName, ".\\Caches\\" + fi.Name.Replace(".cache", ".sbdata"));
            }

            // [DS fix] before the cache loads, so one built from another Frosty version's modded game files can be rebuilt
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
            {
                string gamePath = Config.Get<string>("GamePath", null, ConfigScope.Game);
                Frosty.Core.DeadSpaceOtherFrosty.Result check = await Task.Run(() => Frosty.Core.DeadSpaceOtherFrosty.CheckOnLoad(gamePath));
                if (check == Frosty.Core.DeadSpaceOtherFrosty.Result.CloseFrosty)
                {
                    Close();
                    return;
                }
                if (check == Frosty.Core.DeadSpaceOtherFrosty.Result.RebuildCache)
                    CacheTools.DeleteGameCache(ProfilesLibrary.CacheName);
            }

            ILogger logger = new SplashWindowLogger(this);
            AssetManagerImportResult result = new AssetManagerImportResult();

            // [Fork] Diagnostic Logging: the cache as found, before loading may rebuild it
            DiagnosticReport.LogCacheFile("Cache before loading");

            // load data from game or cache
            System.Diagnostics.Stopwatch loadWatch = System.Diagnostics.Stopwatch.StartNew();
            GameDrive.Log = text =>
            {
                logger.Log(text);
                App.Logger.Log(text);
            };
            try
            {
                await LoadData(logger, KeyManager.Instance.GetKey("Key1"), result);
            }
            catch (IOException error) when (error is DriveNotAnsweringException || GameDrive.IsDriveError(error))
            {
                await DriveNotAnswering(error);
                return;
            }
            App.Logger.Log($"Loading the game data took {loadWatch.Elapsed.TotalSeconds:0.0}s ({WorkerPool.MaxThreads} CPU threads){(LoadTimings.CacheBuilt ? ", cache built" : "")}");
            foreach (string line in LoadTimings.Report(WorkerPool.MaxThreads))
                App.Logger.Log(line);

            // check to make sure SDK is up to date
            if (TypeLibrary.GetSdkVersion() != Frosty.Core.App.FileSystemManager.Head)
            {
                var skipSdkUpdate = new List<ProfileVersion>
                {
                    ProfileVersion.Anthem,
                    // [GW2 fix] its anti-cheat stops the SDK dump, so the bundled SDK is used
                    ProfileVersion.PlantsVsZombiesGardenWarfare2
                };

                // requires updating
                if (!skipSdkUpdate.Contains((ProfileVersion)ProfilesLibrary.DataVersion) && UpdateSdk())
                {
                    Close();
                }
                if (ProfilesLibrary.EbxVersion > 4)
                {
                    // initialze assetmanager anyways
                    try
                    {
                        await FinishLoadingData(logger, result);
                    }
                    catch (IOException error) when (error is DriveNotAnsweringException || GameDrive.IsDriveError(error))
                    {
                        await DriveNotAnswering(error);
                        return;
                    }
                }
            }

            DiagnosticReport.LogProfile();

            // show the main editor window
            MainWindow win = new MainWindow();
            Application.Current.MainWindow = win;
            win.Show();

            App.Logger.Log("Initialization complete");
            App.NotificationManager.Show("Initialization complete");

            // [Fork] the managers kept this window in memory through its logger
            Frosty.Core.App.AssetManager.ClearLogger();
            Frosty.Core.App.ResourceManager.ClearLogger();
            GameDrive.Log = text => App.Logger.Log(text);

            Close();
        }

        // [Fork] a clear message instead of the error window. Try Again restarts Frosty, since half of the game is loaded
        private async Task DriveNotAnswering(IOException error)
        {
            App.Logger.Log("Loading stopped: {0} (0x{1:X8})", error.Message, error.HResult);

            string what = (error is DriveNotAnsweringException drive)
                ? $"Drive {drive.Drive} stopped responding while Frosty was reading this file:\r\n\r\n{drive.FilePath}\r\n\r\nFrosty tried again a few times, but the drive still didn't answer."
                : $"A drive stopped responding while Frosty was loading {ProfilesLibrary.DisplayName}.";
            string gamePath = Config.Get<string>("GamePath", null, ConfigScope.Game);
            MessageBoxResult answer;
            bool found;
            do
            {
                answer = FrostyMessageBox.ShowYesNo($"{what} Your game files weren't changed.\r\n\r\nMake sure the drive is connected, then click Try Again. If it keeps happening, restart your PC and check the drive and its cable.",
                    "Drive Not Responding", "Try Again", "Close Frosty", () => false);

                // without the game folder a restart would offer to remove the game from the list
                found = answer != MessageBoxResult.Yes || await Task.Run(() => Directory.Exists(gamePath));
                what = $"Frosty still can't find the game folder:\r\n\r\n{gamePath}\r\n\r\nThe drive isn't answering yet.";
            }
            while (!found);

            if (answer == MessageBoxResult.Yes)
            {
                string args = App.LaunchGameImmediately
                    ? $"-launch \"{App.LaunchProfile}\" {App.LaunchArgs}"
                    : $"-profile \"{ProfilesLibrary.ProfileName}\" {(App.LaunchAfterLoad ? "-loadandplay" : "")}";
                Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, args.Trim()) { WorkingDirectory = Environment.CurrentDirectory });
            }
            Close();
        }

        private static async Task<int> LoadData(ILogger logger, byte[] key, AssetManagerImportResult result)
        {
            await Task.Run(() =>
            {
                string basePath = Config.Get<string>("GamePath", null, ConfigScope.Game);

                LoadTimings.Reset();
                long stepStart = LoadTimings.Now;
                Frosty.Core.App.FileSystemManager = new FileSystemManager(basePath);
                foreach (FileSystemSource source in ProfilesLibrary.Sources)
                {
                    Frosty.Core.App.FileSystemManager.AddSource(source.Path, source.SubDirs);
                }
                Frosty.Core.App.FileSystemManager.Initialize(key);
                LoadTimings.Add(LoadTimings.Step.FileSystem, stepStart);

                stepStart = LoadTimings.Now;
                Frosty.Core.App.ResourceManager = new ResourceManager(Frosty.Core.App.FileSystemManager);
                Frosty.Core.App.ResourceManager.SetLogger(logger);
                Frosty.Core.App.ResourceManager.Initialize();
                LoadTimings.Add(LoadTimings.Step.Catalogs, stepStart);

                Frosty.Core.App.AssetManager = new AssetManager(Frosty.Core.App.FileSystemManager, Frosty.Core.App.ResourceManager);

                // Initialize plugin extensions
                stepStart = LoadTimings.Now;
                TypeLibrary.Initialize();
                App.PluginManager.Initialize();
                LoadTimings.Add(LoadTimings.Step.TypesAndPlugins, stepStart);

                // load legacy asset manager if profile uses legacy system
                if (ProfilesLibrary.IsLoaded(ProfileVersion.Fifa17,
                        ProfileVersion.Fifa18,
                        ProfileVersion.Madden19,
                        ProfileVersion.Fifa19,
                        ProfileVersion.Madden20,
                        ProfileVersion.Fifa20,
                        ProfileVersion.PlantsVsZombiesBattleforNeighborville))
                {
                    Frosty.Core.App.AssetManager.RegisterCustomAssetManager("legacy", typeof(LegacyFileManager));
                }
                else if (ProfilesLibrary.IsLoaded(ProfileVersion.Fifa21, ProfileVersion.Madden22, ProfileVersion.Fifa22,
                    ProfileVersion.Madden23, ProfileVersion.Fifa23))
                {
                    Frosty.Core.App.AssetManager.RegisterCustomAssetManager("legacy", typeof(LegacyFileManagerV2));
                }

                // ensure mods folder is created
                DirectoryInfo di = new DirectoryInfo("Mods/" + ProfilesLibrary.ProfileName);
                if (!di.Exists)
                {
                    Directory.CreateDirectory(di.FullName);
                }

                // newer ebx formats need the SDK for the types, so update the SDK before generating the cache
                if (ProfilesLibrary.EbxVersion > 4)
                {
                    if (TypeLibrary.GetSdkVersion() != Frosty.Core.App.FileSystemManager.Head)
                    {
                        return;
                    }
                }

                Frosty.Core.App.AssetManager.SetLogger(logger);
                Frosty.Core.App.AssetManager.Initialize(false, result);
            });

            return 0;
        }

        private void Grid_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            DragMove();
        }

        private bool UpdateSdk()
        {
            SdkUpdateWindow sdkWin = new SdkUpdateWindow(this);
            if (sdkWin.ShowDialog() == true)
            {
                return true;
            }

            if (TypeLibrary.GetSdkVersion() == 0)
            {
                MessageBoxResult result = FrostyMessageBox.Show("Missing SDK.\nPlease generate a SDK for this game.", "Frosty", MessageBoxButton.OK);
                if (result == MessageBoxResult.OK)
                {
                    return UpdateSdk();
                }
                return true;
            }
            return false;
        }

        private static async Task<int> FinishLoadingData(ILogger logger, AssetManagerImportResult result)
        {
            await Task.Run(() =>
            {
                Frosty.Core.App.AssetManager.SetLogger(logger);
                Frosty.Core.App.AssetManager.Initialize(false, result);
            });

            return 0;
        }
    }
}
