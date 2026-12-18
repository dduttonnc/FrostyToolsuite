using Frosty.Core.Mod;
using FrostySdk;

namespace Frosty.Core.IO
{
    // What the Editor saves for the loaded game: the project layout and mod version that game's usual Frosty reads.
    public sealed class SaveFormat
    {
        public const string AlwaysNewestKey = "AlwaysSaveNewestFormat";

        public ProjectFormat Project { get; }
        public uint ModVersion { get; }
        // the Frosty that reads what this format saves
        public string Reader { get; }

        // 1.0.6 rules: one custom data entry in the project, no initfs, Dex or superbundle data in the mod, chunks go in the chunks bundle
        public bool IsFrosty106 => ModVersion == 5;

        private SaveFormat(ProjectFormat project, uint modVersion, string reader)
        {
            Project = project;
            ModVersion = modVersion;
            Reader = reader;
        }

        public static readonly SaveFormat Frosty106 = new SaveFormat(ProjectFormat.Frosty106Layout, 5, "Frosty 1.0.6");
        public static readonly SaveFormat Newest = new SaveFormat(ProjectFormat.NewestLayout, FrostyMod.Version, "this Frosty and the Veilguard Frosty");

        // games whose mods and projects are made for Frosty 1.0.6. More games join as they are tested
        private static readonly ProfileVersion[] s_frosty106Games =
        {
            ProfileVersion.DragonAgeInquisition,
            ProfileVersion.MassEffectAndromeda,
        };

        public static SaveFormat Current
        {
            get
            {
                if (Config.Get<bool>(AlwaysNewestKey, false))
                    return Newest;
                return ProfilesLibrary.IsLoaded(s_frosty106Games) ? Frosty106 : Newest;
            }
        }
    }
}
