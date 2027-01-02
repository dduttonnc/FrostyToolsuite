namespace FrostySdk
{
    // Raise a game's number in any release that changes what Frosty writes for that game; its older cache or ModData is then rebuilt once.
    public static class DataVersions
    {
        public static uint CacheRevision
        {
            get
            {
                switch ((ProfileVersion)ProfilesLibrary.DataVersion)
                {
                    case ProfileVersion.DragonAgeInquisition: return 0;
                    case ProfileVersion.MassEffectAndromeda: return 1;
                    case ProfileVersion.DragonAgeTheVeilguard: return 0;
                    default: return 0;
                }
            }
        }

        public static int ModDataVersion
        {
            get
            {
                switch ((ProfileVersion)ProfilesLibrary.DataVersion)
                {
                    case ProfileVersion.DragonAgeInquisition: return 15;
                    case ProfileVersion.MassEffectAndromeda: return 5;
                    case ProfileVersion.DragonAgeTheVeilguard: return 8;
                    case ProfileVersion.DeadSpace: return 6;
                    case ProfileVersion.NeedForSpeedUnbound: return 5;
                    case ProfileVersion.PlantsVsZombiesGardenWarfare2: return 2;
                    case ProfileVersion.StarWarsBattlefrontII: return 3;
                    default: return 2;
                }
            }
        }
    }
}
