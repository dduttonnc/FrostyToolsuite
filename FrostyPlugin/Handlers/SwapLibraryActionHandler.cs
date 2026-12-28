using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Frosty.Core.Handlers
{
    // [DAV fix] swap mods each carry the whole root description file; this adds every applied mod's Bundles entries to the game's own list instead of letting the top mod win
    public sealed class SwapLibraryActionHandler : IModCustomActionHandler
    {
        public const string DescriptionName = "levels/root/rootlevel/rootlevel/description";
        public const int ManyBundles = 200;

        public HandlerUsage Usage => HandlerUsage.Merge;

        private sealed class ModBundles
        {
            public string Mod;
            public byte[] Ebx;
        }

        private readonly Func<string> currentMod;

        public SwapLibraryActionHandler(Func<string> currentMod)
        {
            this.currentMod = currentMod;
        }

        public static bool IsDescription(string name) => string.Equals(name, DescriptionName, StringComparison.OrdinalIgnoreCase);

        public object Load(object existing, byte[] newData)
        {
            List<ModBundles> mods = existing as List<ModBundles> ?? new List<ModBundles>();
            string mod = currentMod?.Invoke() ?? "a mod";
            try
            {
                // read as ebx in Modify: the ebx reader needs the game's type descriptors, which aren't loaded yet here
                using (CasReader reader = new CasReader(new MemoryStream(newData)))
                    mods.Add(new ModBundles() { Mod = mod, Ebx = reader.Read() });
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Swap mods: couldn't read the root description file of {0}, so its bundles are left out ({1})", mod, e.Message);
            }
            return mods;
        }

        public void Modify(AssetEntry origEntry, AssetManager am, RuntimeResources runtimeResources, object data, out byte[] outData)
        {
            List<ModBundles> mods = (List<ModBundles>)data;
            EbxAssetEntry gameEntry = am.GetEbxEntry(origEntry.Name);
            EbxAsset asset = am.GetEbx(gameEntry, getUnmodifiedData: true);
            IList bundles = (IList)((dynamic)asset.RootObject).Bundles;

            List<string> gameNames = bundles.Cast<object>().Select(NameOf).ToList();
            HashSet<string> names = new HashSet<string>(gameNames, StringComparer.OrdinalIgnoreCase);
            int duplicates = 0;
            int read = 0;

            // the winning mod (loaded last) first, so a hand-made library in that spot keeps its order
            for (int i = mods.Count - 1; i >= 0; i--)
            {
                ModBundles mod = mods[i];
                List<object> entries;
                try
                {
                    using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(mod.Ebx), am.FileSystem))
                        entries = ((IEnumerable)((dynamic)reader.ReadAsset<EbxAsset>().RootObject).Bundles).Cast<object>().ToList();
                }
                catch (Exception e)
                {
                    App.Logger.LogWarning("Swap mods: couldn't read the root description file of {0}, so its bundles are left out ({1})", mod.Mod, e.Message);
                    continue;
                }

                read++;
                List<string> modNames = entries.Select(NameOf).ToList();
                if (modNames.Count < gameNames.Count || gameNames.Where((name, n) => !string.Equals(name, modNames[n], StringComparison.OrdinalIgnoreCase)).Any())
                    App.Logger.LogWarning("Swap mods: {0} doesn't start with the game's own {1} bundles (made for another game version?). Only the bundles it adds are used", mod.Mod, gameNames.Count);

                int added = 0;
                foreach (object entry in entries)
                {
                    string name = NameOf(entry).Trim();
                    if (name.Length == 0)
                    {
                        App.Logger.LogWarning("Swap mods: {0} has a bundle entry with no name, left out", mod.Mod);
                        continue;
                    }
                    if (!names.Add(name))
                    {
                        if (!gameNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                            duplicates++;
                        continue;
                    }
                    bundles.Add(Copy(entry, name));
                    added++;
                }
                App.Logger.Log("Swap mods: {0} adds {1} bundle(s)", mod.Mod, added);
            }

            if (read == 0 && mods.Count > 0)
            {
                // nothing could be combined, so the winning mod's own file is used, as without this option
                App.Logger.LogWarning("Swap mods: none of the root description files could be read, so only {0}'s bundles are used", mods[mods.Count - 1].Mod);
                byte[] winner = mods[mods.Count - 1].Ebx;
                origEntry.OriginalSize = winner.Length;
                outData = Utils.CompressFile(winner);
                origEntry.Size = outData.Length;
                origEntry.Sha1 = Utils.GenerateSha1(outData);
                return;
            }

            App.Logger.Log("Swap mods: combined {0} mods into one root description file with {1} bundles ({2} added, {3} duplicates skipped)", read, bundles.Count, bundles.Count - gameNames.Count, duplicates);
            if (bundles.Count >= ManyBundles)
                App.Logger.LogWarning("Swap mods: {0} bundles in the root description file. Around 200 or more, the game can lower mesh detail, break textures or fail to load", bundles.Count);

            EbxWriteFlags flags = ProfilesLibrary.EbxVersion == 6 ? EbxWriteFlags.DoNotSort : EbxWriteFlags.None;
            using (Stream original = am.GetAsset(gameEntry))
            using (EbxBaseWriter writer = EbxBaseWriter.CreateWriter(new MemoryStream(), flags))
            {
                writer.WriteAsset(asset, original);
                origEntry.OriginalSize = writer.Length;
                outData = Utils.CompressFile(writer.ToByteArray());
            }

            origEntry.Size = outData.Length;
            origEntry.Sha1 = Utils.GenerateSha1(outData);
        }

        public IEnumerable<string> GetResourceActions(string name, byte[] data)
        {
            return new List<string>();
        }

        private static string NameOf(object entry)
        {
            object name = entry?.GetType().GetProperty("Name")?.GetValue(entry);
            return name?.ToString() ?? "";
        }

        // a new entry per bundle, so nothing from the mods' own files ends up shared
        private static object Copy(object entry, string name)
        {
            Type type = entry.GetType();
            object copy = Activator.CreateInstance(type);
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0))
                property.SetValue(copy, property.GetValue(entry));
            type.GetProperty("Name").SetValue(copy, new CString(name));
            return copy;
        }
    }
}
