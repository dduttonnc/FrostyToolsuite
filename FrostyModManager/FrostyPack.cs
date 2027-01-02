using System;
using Frosty.Core;
using Frosty.Core.Mod;
using System.Collections.Generic;
using System.Text;
using System.Windows;

namespace FrostyModManager
{
    public class FrostyPack
    {
        public string Name { get; }
        public List<FrostyAppliedMod> AppliedMods { get; } = new List<FrostyAppliedMod>();
        public event RoutedEventHandler AppliedModsUpdated;

        public FrostyPack(string inName)
        {
            Name = inName;
        }

        public void Refresh()
        {
            Config.Add(Name, ToConfigString(), ConfigScope.Pack);
            Config.Save();
            AppliedModsUpdated?.Invoke(this, new RoutedEventArgs());
        }

        public void AddMod(IFrostyMod mod, bool isEnabled = true, string backupFileName = "")
        {
            if (AddEntry(mod, isEnabled, backupFileName))
                Refresh();
        }

        // [Fork] many mods at once save the pack and update the lists once, not once per mod
        public void AddMods(IEnumerable<IFrostyMod> mods)
        {
            bool added = false;
            foreach (IFrostyMod mod in mods)
                added |= AddEntry(mod, true, "");
            if (added)
                Refresh();
        }

        // [Fork] startup load: entries only, the caller writes every pack and saves the config once
        public bool LoadMod(IFrostyMod mod, bool isEnabled, string backupFileName) => AddEntry(mod, isEnabled, backupFileName);

        public FrostyAppliedMod Find(IFrostyMod mod) => AppliedMods.Find(a => a.Mod != null && (a.Mod == mod || string.Equals(a.Mod.Path, mod.Path, StringComparison.OrdinalIgnoreCase)));

        public void WriteToConfig() => Config.Add(Name, ToConfigString(), ConfigScope.Pack);

        private bool AddEntry(IFrostyMod mod, bool isEnabled, string backupFileName)
        {
            if (DaiOfficialPatch.Is(mod))
                return false;

            int index = AppliedMods.FindIndex((FrostyAppliedMod a) => a.Mod != null ? a.Mod == mod || (mod != null && string.Equals(a.Mod.Path, mod.Path, StringComparison.OrdinalIgnoreCase)) : a.ModName == backupFileName);
            if (index != -1)
                return false;

            // if mod is null and couldn't be found, create a FrostyAppliedMod with IsFound to false
            if (mod != null)
                AppliedMods.Add(new FrostyAppliedMod(mod, isEnabled));
            else
                AppliedMods.Add(new FrostyAppliedMod(backupFileName, isEnabled));
            return true;
        }

        // [DAI fix] for Reconfigure: keeps the load order position and enabled state
        public bool ReplaceMod(IFrostyMod oldMod, IFrostyMod newMod)
        {
            int index = AppliedMods.FindIndex((FrostyAppliedMod a) => a.Mod == oldMod);
            if (index == -1)
                return false;

            AppliedMods[index] = new FrostyAppliedMod(newMod, AppliedMods[index].IsEnabled);
            Refresh();
            return true;
        }

        public void RemoveMod(FrostyAppliedMod mod)
        {
            AppliedMods.Remove(mod);
            Config.Add(Name, ToConfigString(), ConfigScope.Pack);
            Config.Save();
            AppliedModsUpdated?.Invoke(this, new RoutedEventArgs());
        }

        public void RemoveMods(IEnumerable<FrostyAppliedMod> mods)
        {
            bool removed = false;
            foreach (FrostyAppliedMod mod in mods)
                removed |= AppliedMods.Remove(mod);
            if (removed)
                Refresh();
        }

        public void MoveModUp(FrostyAppliedMod mod)
        {
            int index = AppliedMods.FindIndex((FrostyAppliedMod a) => a == mod);

            if (index <= 0)
                return;

            AppliedMods.RemoveAt(index);
            AppliedMods.Insert(--index, mod);

            Config.Add(Name, ToConfigString(), ConfigScope.Pack);
            AppliedModsUpdated?.Invoke(this, new RoutedEventArgs());
        }

        public void MoveModTop(FrostyAppliedMod mod)
        {
            int index = AppliedMods.FindIndex((FrostyAppliedMod a) => a == mod);

            AppliedMods.RemoveAt(index);
            index = 0;
            AppliedMods.Insert(index, mod);

            Config.Add(Name, ToConfigString(), ConfigScope.Pack);
            AppliedModsUpdated?.Invoke(this, new RoutedEventArgs());
        }

        public void MoveModDown(FrostyAppliedMod mod)
        {
            int index = AppliedMods.FindIndex((FrostyAppliedMod a) => a == mod);

            if (index >= AppliedMods.Count - 1)
                return;

            AppliedMods.RemoveAt(index);
            AppliedMods.Insert(++index, mod);

            Config.Add(Name, ToConfigString(), ConfigScope.Pack);
            AppliedModsUpdated?.Invoke(this, new RoutedEventArgs());
        }

        public void MoveModBottom(FrostyAppliedMod mod)
        {
            int index = AppliedMods.FindIndex((FrostyAppliedMod a) => a == mod);

            if (index >= AppliedMods.Count)
                return;

            AppliedMods.RemoveAt(index);
            index = AppliedMods.Count;
            AppliedMods.Insert(index, mod);

            Config.Add(Name, ToConfigString(), ConfigScope.Pack);
            AppliedModsUpdated?.Invoke(this, new RoutedEventArgs());
        }

        public void MoveModsUp(dynamic mods)
        {
            List<int> indices = new List<int>(mods.Count);
            foreach (FrostyAppliedMod mod in mods)
            {
                int index = AppliedMods.FindIndex((FrostyAppliedMod a) => a == mod);

                if (index <= 0)
                    return;

                indices.Add(index);
            }
            indices.Sort();

            for (int i = 0; i < indices.Count; i++)
            {
                FrostyAppliedMod mod = AppliedMods[indices[i]];
                AppliedMods.RemoveAt(indices[i]);
                AppliedMods.Insert(indices[i] - 1, mod);
            }

            Config.Add(Name, ToConfigString(), ConfigScope.Pack);
            Config.Save();
            AppliedModsUpdated?.Invoke(this, new RoutedEventArgs());
        }

        public void MoveModsTop(dynamic mods)
        {
            List<int> indices = new List<int>(mods.Count);
            foreach (FrostyAppliedMod mod in mods)
            {
                int index = AppliedMods.FindIndex((FrostyAppliedMod a) => a == mod);

                if (index <= 0)
                    return;

                indices.Add(index);
            }
            indices.Sort();

            for (int i = 0; i < indices.Count; i++)
            {
                FrostyAppliedMod mod = AppliedMods[indices[i]];
                AppliedMods.RemoveAt(indices[i]);
                AppliedMods.Insert(i, mod);
            }

            Config.Add(Name, ToConfigString(), ConfigScope.Pack);
            Config.Save();
            AppliedModsUpdated?.Invoke(this, new RoutedEventArgs());
        }

        public void MoveModsDown(dynamic mods)
        {
            List<int> indices = new List<int>(mods.Count);
            foreach (FrostyAppliedMod mod in mods)
            {
                int index = AppliedMods.FindIndex((FrostyAppliedMod a) => a == mod);

                if (index >= AppliedMods.Count - 1)
                    return;

                indices.Add(index);
            }
            indices.Sort();

            for (int i = indices.Count - 1; i >= 0; i--)
            {
                FrostyAppliedMod mod = AppliedMods[indices[i]];
                AppliedMods.RemoveAt(indices[i]);
                AppliedMods.Insert(indices[i] + 1, mod);
            }

            Config.Add(Name, ToConfigString(), ConfigScope.Pack);
            Config.Save();
            AppliedModsUpdated?.Invoke(this, new RoutedEventArgs());
        }

        public void MoveModsBottom(dynamic mods)
        {
            List<int> indices = new List<int>(mods.Count);
            foreach (FrostyAppliedMod mod in mods)
            {
                int index = AppliedMods.FindIndex((FrostyAppliedMod a) => a == mod);

                if (index >= AppliedMods.Count - 1)
                    return;

                indices.Add(index);
            }
            indices.Sort();

            for (int i = indices.Count - 1; i >= 0; i--)
            {
                FrostyAppliedMod mod = AppliedMods[indices[i]];
                AppliedMods.RemoveAt(indices[i]);
                AppliedMods.Insert(AppliedMods.Count, mod);
            }

            Config.Add(Name, ToConfigString(), ConfigScope.Pack);
            Config.Save();
            AppliedModsUpdated?.Invoke(this, new RoutedEventArgs());
        }

        private string ToConfigString()
        {
            StringBuilder sb = new StringBuilder();
            if (AppliedMods.Count > 0)
            {
                foreach (FrostyAppliedMod mod in AppliedMods)
                {
                    // append backup file name is mod isn't found
                    if (mod.Mod != null)
                        sb.Append(mod.Mod.Filename + ":" + mod.IsEnabled + "|");
                    else
                        sb.Append(mod.BackupFileName + ":" + mod.IsEnabled + "|");
                }

                sb.Remove(sb.Length - 1, 1);
            }
            return sb.ToString();
        }
    }
}
