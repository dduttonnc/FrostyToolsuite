using FrostySdk;
using System;
using System.Collections.Generic;

namespace FrostyModManager
{
    // [DAI fix] short game names for messages
    public static class GameNames
    {
        private static readonly Dictionary<string, string> shortNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "DragonAgeInquisition", "DA:I" },
            { "Dragon Age The Veilguard", "DA:V" },
            { "MassEffectAndromeda", "MEA" },
            { "Dead Space", "Dead Space" },
            { "starwarsbattlefront", "SWBF (2015)" },
            { "starwarsbattlefrontii", "SWBF2" },
            { "MirrorsEdgeCatalyst", "MEC" },
            { "NeedForSpeedUnbound", "NFS:U" },
        };

        public static string Short(string profile)
        {
            if (string.IsNullOrEmpty(profile))
                return "another game";
            if (shortNames.TryGetValue(profile, out string name))
                return name;
            if (!ProfilesLibrary.HasProfile(profile))
                return profile;

            return ProfilesLibrary.AddYear(profile, ProfilesLibrary.FindDisplayName(profile).Replace("™", "").Replace("®", ""));
        }
    }
}
