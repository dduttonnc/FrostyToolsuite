using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using System.Collections.Generic;
using System.Linq;

namespace FrostyModManager
{
    public partial class MainWindow
    {
        // [Fork] mods that replace only part of another mod are logged, and shown in a box where they can be turned off or ignored
        // false means the player cancelled; action names the step that follows, null when nothing does.
        // [DAV fix] withSwapLibrary: the swap library warning goes in the same box, or on its own when there are no conflicts
        private bool CheckModConflicts(string action, ICollection<IFrostyMod> onlyWith = null, bool withSwapLibrary = false)
        {
            if (selectedPack == null)
                return true;

            List<string> swapMods = withSwapLibrary ? SwapLibraryWarningMods() : null;

            List<string> log = (action != null) ? new List<string>() : null;
            List<ModConflictGroup> groups = ModConflicts.Find(selectedPack.AppliedMods, log);
            if (log != null)
            {
                foreach (string line in log)
                    App.Logger.Log(line);
            }

            if (onlyWith != null)
                groups = groups.Where(group => group.Mods.Any(mod => onlyWith.Any(added => added.Filename == mod.Applied.Mod.Filename))).ToList();
            if (groups.Count == 0 || !ModConflicts.Enabled || App.LaunchGameImmediately)
                return CheckSwapLibrary(action, swapMods);

            ModConflictsWindow win = new ModConflictsWindow(groups, () => ModConflicts.Find(selectedPack.AppliedMods, null), () =>
            {
                selectedPack.Refresh();
                appliedModsList.Items.Refresh();
            }, action, swapMods != null ? SwapLibraryWarningMods : (System.Func<List<string>>)null) { Owner = this };
            // the same arrow as in the mod list, Windows' own one is white
            win.Resources[typeof(System.Windows.Controls.Expander)] = Resources[typeof(System.Windows.Controls.Expander)];
            win.ShowDialog();
            return action == null || win.Continue;
        }

        // [DAV fix] the applied mods that change the root description file, when there are two or more and the warning is on; else null
        private List<string> SwapLibraryWarningMods()
        {
            if (selectedPack == null || App.LaunchGameImmediately || GameWarnings.IsTurnedOff(GameWarnings.SwapLibrary, ProfilesLibrary.ProfileName))
                return null;

            List<string> mods = new List<string>();
            foreach (FrostyAppliedMod applied in selectedPack.AppliedMods.Where(applied => applied.Mod != null && applied.WillApply))
            {
                if (applied.Mod is FrostyModCollection collection)
                    mods.AddRange(collection.Mods.Where(mod => mod.ModDetails.HasRootResource).Select(mod => mod.ModDetails.Title));
                else if (applied.Mod.ModDetails.HasRootResource)
                    mods.Add(applied.Mod.ModDetails.Title);
            }
            return mods.Count >= 2 ? mods : null;
        }

        internal static string SwapLibraryTitle => SwapModsCombined ? "Swap Mods Combined" : "Custom Swap Library Needed";

        internal static string SwapLibraryWarning(int count)
        {
            string start = count == 2 ? "These 2 applied mods both change" : $"These {count} applied mods all change";
            if (SwapModsCombined)
                return start + " the root description file. Frosty combines their bundles for you while applying mods (Combine Swap Mods, experimental).\r\n\r\n"
                    + "If one of them doesn't show in game, turn off Combine Swap Mods in Options > Dragon Age The Veilguard and make a custom swap library.";

            return start + " the root description file. Each works on its own, but together they can make bodies invisible in game unless you make a custom swap library for them.\r\n\r\n"
                + (count == 2 ? "To use only one of them, turn the other one off in Applied Mods." : "To use only one of them, turn the others off in Applied Mods.");
        }

        // [DAV fix] one mod that changes the root description file works; two or more need a custom swap library
        private bool CheckSwapLibrary(string action, List<string> mods)
        {
            if (mods == null)
                return true;

            return GameWarnings.Confirm(this, GameWarnings.SwapLibrary, ProfilesLibrary.ProfileName, SwapLibraryTitle, SwapLibraryWarning(mods.Count),
                mods, action, "Cancel", SwapLibraryTutorial != null ? "How to make a custom swap library" : null, OpenSwapLibraryTutorial);
        }

        // [Fork] Frosty never gets around anti-cheat; the player is told before mods are applied
        private bool CheckAntiCheat(string action)
        {
            string profile = ProfilesLibrary.ProfileName;
            if (App.LaunchGameImmediately || !Windows.PrelaunchWindow2.HasAntiCheat(profile))
                return true;

            return GameWarnings.Confirm(this, GameWarnings.AntiCheat, profile, "Anti-cheat", Windows.PrelaunchWindow2.AntiCheatWarning(ProfilesLibrary.DisplayName), null, action);
        }

        // [DAI fix] asked while ModData is built; true fixes the hair now and turns the option on
        private bool AskHairLodFix(List<string> mods)
        {
            if (App.LaunchGameImmediately || GameWarnings.IsTurnedOff(GameWarnings.HairLods, ProfilesLibrary.ProfileName))
                return false;

            GameWarningWindow win = new GameWarningWindow("Hair Needs Mesh Quality Ultra",
                (mods.Count == 1 ? "This hair mod only replaces" : $"These {mods.Count} hair mods only replace") + " the most detailed version of the hair, so the game's own hair shows when Mesh Quality is below Ultra, and on characters further from the camera.\r\n\r\n"
                + "Frosty can make the hair show on every Mesh Quality setting by copying it into every detail level while it applies mods. This doesn't repair the mod files: they stay as they are, and the change is only made in the game's ModData.\r\n\r\n"
                + "Turn On Hair Fix also turns on Fix Hair Mods That Need Ultra in Options (Dragon Age Inquisition > Mods), so it stays on for every launch. You can turn it off there at any time.\r\n\r\n"
                + "This is experimental and has only been tested with a few hair mods. Please let us know how it works for yours.",
                mods, "Turn On Hair Fix", "Not Now", null, null);
            System.Windows.Window owner = System.Windows.Application.Current.Windows.OfType<System.Windows.Window>().FirstOrDefault(w => w.IsActive) ?? this;
            if (owner.IsLoaded)
                win.Owner = owner;
            else
                win.WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen;
            win.ShowDialog();

            if (win.DontWarnAgain)
                GameWarnings.TurnOff(GameWarnings.HairLods, ProfilesLibrary.ProfileName);
            if (!win.Continue)
                return false;

            Config.Add(Frosty.Core.Windows.DaiPatchVersionOptionsData.HairLodKey, true, ConfigScope.Game);
            Config.Save();
            return true;
        }

        // [MEC fix] Frosty no longer includes the offline fix, so the player is told where to get it
        private bool CheckMecOfflineFix(string action)
        {
            if (App.LaunchGameImmediately || !ProfilesLibrary.IsLoaded(ProfileVersion.MirrorsEdgeCatalyst) || !MirrorsEdgeOfflineFix.Enabled
                || MirrorsEdgeOfflineFix.HasLocalCopy || MirrorsEdgeOfflineFix.IsInstalled(fs.BasePath))
                return true;

            return GameWarnings.Confirm(this, GameWarnings.MecOfflineFix, ProfilesLibrary.ProfileName, "Offline Fix Needed",
                "Since EA shut down its servers, Mirror's Edge Catalyst gets stuck on the server warning when it starts. xpawelsky's offline fix gets it past the warning, and Frosty no longer includes it.\r\n\r\n"
                + "Get it from the link below and follow its install steps, then launch again. Frosty leaves it in the game folder.",
                null, action, "Cancel", "Get the offline fix (xpawelsky's GitHub page)", OpenMecOfflineFixPage);
        }

        private bool CheckCryptBase(string action)
        {
            return App.LaunchGameImmediately || GameWarnings.ConfirmCryptBaseMissing(this, fs.BasePath, action);
        }

        private static void OpenMecOfflineFixPage()
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(MirrorsEdgeOfflineFix.DownloadUrl) { UseShellExecute = true });
            }
            catch (System.Exception e)
            {
                App.Logger.Log("Couldn't open {0} ({1})", MirrorsEdgeOfflineFix.DownloadUrl, e.Message);
            }
        }
    }
}
