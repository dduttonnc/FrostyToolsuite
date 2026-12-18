using Frosty.Core;
using Frosty.ModSupport;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace FrostyModManager
{
    // [Fork] warnings the player can turn off per game; Options > Mods & ModData brings them all back
    internal static class GameWarnings
    {
        internal const string Untested = "NoWarnUntested";
        internal const string AntiCheat = "NoWarnAntiCheat";
        internal const string SwapLibrary = "NoWarnSwapLibrary";
        internal const string MecOfflineFix = "NoWarnMecOfflineFix";
        internal const string HairLods = "NoWarnHairLods";
        internal const string DeleteEverywhere = "NoWarnDeleteEverywhere";
        internal const string DeleteReport = "NoDeleteEverywhereReport";

        private static HashSet<string> TurnedOff(string key)
        {
            return new HashSet<string>(Config.Get<string>(key, "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
        }

        internal static bool IsTurnedOff(string key, string profile) => profile != null && TurnedOff(key).Contains(profile);

        internal static void TurnOff(string key, string profile)
        {
            HashSet<string> profiles = TurnedOff(key);
            if (profile == null || !profiles.Add(profile))
                return;
            Config.Add(key, string.Join("|", profiles));
            Config.Save();
        }

        // [Fork] can't be turned off, since a launch without CryptBase.dll hangs or crashes the game
        internal static bool ConfirmCryptBaseMissing(Window owner, string gamePath, string action)
        {
            if (!FrostyModExecutor.CryptBaseMissing(gamePath))
                return true;

            GameWarningWindow win = new GameWarningWindow("CryptBase.dll Is Missing",
                "CryptBase.dll is missing from Frosty's ThirdParty folder and from the game folder. Without it the game won't accept the mods, and it may hang in the background or crash.\r\n\r\n"
                + "Antivirus programs sometimes delete it. Get it back from the Frosty download, allow it in your antivirus, then launch again.",
                null, action + " Anyway", "Cancel", null, null);
            win.CancelByDefault();
            if (owner != null && owner.IsLoaded)
                win.Owner = owner;
            else
                win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            win.ShowDialog();
            return win.Continue;
        }

        // false means the player cancelled
        internal static bool Confirm(Window owner, string key, string profile, string title, string text, IEnumerable<string> items = null, string continueText = "Continue", string cancelText = "Cancel", string linkText = null, Action openLink = null)
        {
            if (IsTurnedOff(key, profile))
                return true;

            GameWarningWindow win = new GameWarningWindow(title, text, items, continueText, cancelText, linkText, openLink);
            if (owner != null && owner.IsLoaded)
                win.Owner = owner;
            else
                win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            win.ShowDialog();

            if (win.Continue && win.DontWarnAgain)
                TurnOff(key, profile);
            return win.Continue;
        }
    }
}
