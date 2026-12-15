using Frosty.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace FrostyModManager
{
    // [DAI fix] warnings the player can turn off per game; Options > Mods & ModData brings them all back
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
