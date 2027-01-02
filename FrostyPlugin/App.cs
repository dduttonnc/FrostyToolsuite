using Frosty.Core.Interfaces;
using Frosty.Core.Managers;
using FrostySdk;
using FrostySdk.Interfaces;
using FrostySdk.Managers;
using System;
using System.Windows;
using Frosty.Controls;
using Frosty.Core.Windows;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FrostySdk.Managers.Entries;

namespace Frosty.Core
{
    public sealed class App
    {
        // managers
        public static AssetManager AssetManager;
        public static ResourceManager ResourceManager;
        public static FileSystemManager FileSystemManager;
        public static PluginManager PluginManager;
        public static NotificationManager NotificationManager;

        public static List<int> WhitelistedBundles = new List<int>();

        public static EbxAssetEntry SelectedAsset;
        public static string SelectedProfile;
        public static string SelectedPack;
        public static ILogger Logger;

        // [Fork] Discord links: this fork's own server and the original Frosty team's
        public static readonly bool ShowDiscordLinks = true;

        public static bool IsEditor = true;
        public static string Title = "Universal Frosty Editor";

        public static string Version = "";
        public static readonly int MinorVersion = 1;
        // [Fork] the Scenery Editor's build number, which the testers' builds are named after. Empty in the Mod Manager
        public static string SceneryBuild = "";

        // [Fork] only for showing. Version stays as it is, mods and backups store it
        public static string FullVersion
        {
            get
            {
                int at = Version.IndexOf(" - " + BuildVersion, StringComparison.Ordinal);
                return at < 0 ? Version : Version.Insert(at, CommitText());
            }
        }

        private static string CommitText()
        {
            // written by GitVersion.targets
            Dictionary<string, string> git = typeof(App).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Where(data => data.Key.StartsWith("Git", StringComparison.Ordinal)).ToDictionary(data => data.Key, data => data.Value);
            string Get(string key) => git.TryGetValue(key, out string value) ? value : "";

            string commit = Get("GitCommit") == "" ? "commit unknown" : Get("GitCommit") + (Get("GitChanges") == "true" ? " + local changes" : "");
            return (Get("GitCount") == "" ? "" : "." + Get("GitCount")) + " (" + (SceneryBuild == "" ? "" : "SE " + SceneryBuild + ", ") + commit + ")";
        }

        public static readonly string BuildVersion = "2026.12.30.2";

        public static string ProfileSettingsPath => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "/Frosty/" + ProfilesLibrary.ProfileName;
        public static string GlobalSettingsPath => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "/Frosty";

        public static IEditorWindow EditorWindow => Application.Current.MainWindow as IEditorWindow;

        // [Fork] owns the dialogs and messages, since an owned window pulls its owner to the front
        public static Window WorkWindow
        {
            get => workWindow != null && workWindow.IsVisible && workWindow.WindowState != WindowState.Minimized ? workWindow : Application.Current.MainWindow;
            set => workWindow = value;
        }

        private static Window workWindow;

        public static void ClearProfileData()
        {
            // clear out all global managers
            AssetManager = null;
            ResourceManager = null;
            FileSystemManager = null;

            PluginManager.Clear();
            
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        public static bool LoadProfile(string profile)
        {
            // load profiles
            if (!ProfilesLibrary.SelectProfile(profile))
            {
                FrostyMessageBox.Show("There was an error when trying to load game using specified profile.", Title);
                return false;
            }

            if (!IsEditor && !ProfilesLibrary.EnableExecution)
            {
                FrostyMessageBox.Show("The selected profile is a read-only profile, and therefore cannot be loaded in the mod manager", "Universal Frosty Mod Manager");
                return false;
            }
            
            // open profile task window
            return FrostyProfileTaskWindow.Show(Application.Current.MainWindow);
        }
    }
}
