using Frosty.Core;
using Frosty.Core.Mod;
using System.Collections.Generic;
using System.Linq;

namespace FrostyModManager
{
    public partial class MainWindow
    {
        // [DAI fix] mods that replace only part of another mod are logged, and shown in a box where they can be turned off or ignored
        // false means the player cancelled; action names the step that follows, null when nothing does
        private bool CheckModConflicts(string action, ICollection<IFrostyMod> onlyWith = null)
        {
            if (selectedPack == null)
                return true;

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
                return true;

            ModConflictsWindow win = new ModConflictsWindow(groups, () => ModConflicts.Find(selectedPack.AppliedMods, null), () =>
            {
                selectedPack.Refresh();
                appliedModsList.Items.Refresh();
            }, action) { Owner = this };
            win.ShowDialog();
            return action == null || win.Continue;
        }
    }
}
