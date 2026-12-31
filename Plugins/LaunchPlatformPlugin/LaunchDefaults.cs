using Frosty.Core;
using FrostySdk;
using LaunchPlatformPlugin.Actions;
using LaunchPlatformPlugin.Options;

namespace LaunchPlatformPlugin
{
    // [SWBF2 fix] the EA app starts the game itself, and that first start gets no mods unless the EA app was started with the mod folder
    internal static class LaunchDefaults
    {
        // empty until the options were looked at once, so turning them off later sticks
        private const string CheckedKey = "PlatformLaunchingChecked";
        private const string SetByFrosty = "on";
        private const string PlayersChoice = "kept";

        public static void Apply()
        {
            if (App.FileSystemManager == null || !ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII) || Config.Get("DatapathFixEnabled", false))
                return;

            string state = Config.Get(CheckedKey, "", ConfigScope.Game);
            bool enabled = Config.Get("PlatformLaunchingEnabled", false, ConfigScope.Game);
            string platform = Config.Get("Platform", nameof(LaunchPlatform.Origin), ConfigScope.Game);

            if (state == "")
            {
                if (!IsEaAppCopy() || !LaunchExecutionAction.IsEaAppInstalled())
                    return;

                // OK in Options stores these for every game, so the old defaults aren't a choice
                bool untouched = !enabled && platform == nameof(LaunchPlatform.Origin) && !Config.Get("ShouldRelaunchPlatform", false, ConfigScope.Game);
                if (untouched)
                    Set(true, LaunchPlatform.EADesktop);
                Config.Add(CheckedKey, untouched ? SetByFrosty : PlayersChoice, ConfigScope.Game);
                Config.Save();
                if (untouched)
                    App.Logger.Log("Launch Platform turned on, so mods also load the first time the EA app starts the game. It can be turned off in Options > Launch Options");
            }
            else if (state == SetByFrosty && enabled && platform == nameof(LaunchPlatform.EADesktop) && IsSteamOrEpicCopy())
            {
                Set(false, LaunchPlatform.Origin);
                Config.Add(CheckedKey, "", ConfigScope.Game);
                Config.Save();
                App.Logger.Log("Launch Platform turned off again, because the game isn't an EA app copy any more");
            }
        }

        private static void Set(bool enabled, LaunchPlatform platform)
        {
            Config.Add("PlatformLaunchingEnabled", enabled, ConfigScope.Game);
            Config.Add("Platform", platform.ToString(), ConfigScope.Game);
            Config.Add("ShouldRelaunchPlatform", enabled, ConfigScope.Game);
        }

        // the EA app installs Epic copies too, and they look the same
        public static bool IsEaAppCopy()
        {
            return !WineSupport.IsWine && FrostyConfiguration.FindPlatform(App.FileSystemManager.BasePath) == "EA app" && !DatapathFixFiles.IsEpicLauncherInstalled();
        }

        private static bool IsSteamOrEpicCopy()
        {
            string store = FrostyConfiguration.FindPlatform(App.FileSystemManager.BasePath);
            return store == "Steam" || store == "Epic Games";
        }
    }
}
