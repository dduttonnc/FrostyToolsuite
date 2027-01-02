using Frosty.Core;
using Frosty.Core.Controls.Editors;
using Frosty.Core.Misc;
using FrostySdk.Attributes;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LaunchPlatformPlugin.Options
{
    public enum LaunchPlatform
    {
        Origin,
        EADesktop,
        Steam,
        EpicGamesLauncher
    }

    public class FrostyPlatformDataEditor : FrostyCustomComboDataEditor<string, string>
    {
    }

    [DisplayName("Launch Options")]
    public class LaunchOptions : OptionsExtension
    {
        [Category("General")]
        [Description("Starts the launcher below before the game, so the launcher passes your mods on to the game. Skipped while DatapathFix is enabled for this game. Star Wars Battlefront II copies from the EA app start with this on, because mods are missing in the game's first start without it.")]
        [DisplayName("Platform Launching Enabled")]
        [EbxFieldMeta(FrostySdk.IO.EbxFieldType.Boolean)]
        public bool PlatformLaunchingEnabled { get; set; } = false;

        [Category("General")]
        [Description("The launcher Frosty should start the game with.")]
        [EbxFieldMeta(FrostySdk.IO.EbxFieldType.Struct)]
        [Editor(typeof(FrostyPlatformDataEditor))]
        [DependsOn("PlatformLaunchingEnabled")]
        public CustomComboData<string, string> Platform { get; set; }

        [Category("Exit Settings")]
        [DisplayName("Keep Platform Launched")]
        [Description("Keeps the platform launched after exiting the game even if it was not launched before.")]
        [EbxFieldMeta(FrostySdk.IO.EbxFieldType.Boolean)]
        [DependsOn("PlatformLaunchingEnabled")]
        public bool ShouldRelaunchPlatform { get; set; } = false;

        // [Fork] "Origin" saved with launching off only means that nobody picked a platform
        private bool nothingPicked;

        public override void Load()
        {
            ShouldRelaunchPlatform = Config.Get("ShouldRelaunchPlatform", false, ConfigScope.Game);
            PlatformLaunchingEnabled = Config.Get("PlatformLaunchingEnabled", false, ConfigScope.Game);

            string origin = nameof(LaunchPlatform.Origin);
            string saved = Config.Get("Platform", origin, ConfigScope.Game);
            nothingPicked = saved == origin && !PlatformLaunchingEnabled;

            // EA replaced Origin with the EA app, so only someone who still uses it sees it
            List<string> platforms = Enum.GetNames(typeof(LaunchPlatform)).Where(x => x != origin || (saved == origin && PlatformLaunchingEnabled)).ToList();
            List<string> names = platforms.Select(x => x == origin ? "Origin (old, replaced by EADesktop)" : x).ToList();
            Platform = new CustomComboData<string, string>(platforms, names) { SelectedIndex = Math.Max(0, platforms.IndexOf(nothingPicked ? nameof(LaunchPlatform.EADesktop) : saved)) };
        }

        public override void Save()
        {
            string platform = Platform.SelectedValue;
            if (nothingPicked && !PlatformLaunchingEnabled && platform == nameof(LaunchPlatform.EADesktop))
                platform = nameof(LaunchPlatform.Origin);
            else
                nothingPicked = false;

            Config.Add("Platform", platform, ConfigScope.Game);
            Config.Add("ShouldRelaunchPlatform", ShouldRelaunchPlatform, ConfigScope.Game);
            Config.Add("PlatformLaunchingEnabled", PlatformLaunchingEnabled, ConfigScope.Game);
        }
    }
}
