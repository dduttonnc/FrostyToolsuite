using Frosty.Core.Controls;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FrostyEditor.Windows
{
    // [Fork] one changed asset or file of the project and what is changed about it, for My Changes and for the question before a revert
    public class ProjectChange
    {
        private static readonly Dictionary<ResourceType, string> names = new Dictionary<ResourceType, string>
        {
            { ResourceType.MeshSet, "mesh" }, { ResourceType.Texture, "texture" }, { ResourceType.DxTexture, "texture" }, { ResourceType.AtlasTexture, "texture" }, { ResourceType.SvgImage, "picture" },
            { ResourceType.ShaderBlockDepot, "shader data" }, { ResourceType.ShaderBlockDepotAsset, "shader data" }, { ResourceType.ShaderBlockDepotResource, "shader data" },
            { ResourceType.EAClothAssetData, "cloth" }, { ResourceType.EAClothData, "cloth" }, { ResourceType.EAClothEntityData, "cloth" }, { ResourceType.HavokClothPhysicsData, "cloth" }, { ResourceType.ClothColliderSetAssetData, "cloth" },
            { ResourceType.NewWaveResource, "sound" }, { ResourceType.AssetBank, "animations" }, { ResourceType.LocalizedStringResource, "texts" }, { ResourceType.CompiledLuaResource, "script" }, { ResourceType.LuaDataResource, "script" },
        };

        private static readonly string[] sounds = { "Sound", "Wave", "Harmony", "Octane" };

        // more than one only for texts
        public List<AssetEntry> Files { get; }
        public AssetEntry Entry => Files[0];
        public string Name => Files.Count > 1 ? "Game Texts" : NameOf(Entry);
        public List<string> Parts { get; }
        public string About { get; }
        public bool IsDirty { get; }
        public bool CanCompare { get; }

        // another number after each edit
        public int Edit { get; }

        private ProjectChange(List<AssetEntry> files)
        {
            Files = files;
            Parts = files.Count > 1 ? new List<string> { $"texts in {files.Count:N0} files" } : Describe(Entry);
            string about = string.Join(", ", Parts);
            About = char.ToUpper(about[0]) + about.Substring(1);
            IsDirty = files.Any(file => file.IsDirty);
            Edit = PictureOrder.StateOf(files);
            CanCompare = App.PluginManager.GetAssetDefinition(AssetOf(Entry)?.Type)?.CanCompare(AssetOf(Entry)) == true;
        }

        // one changed text can be in over eighty files, so all texts are one change
        public static List<ProjectChange> Gather(IEnumerable<AssetEntry> entries) =>
            entries.GroupBy(KeyOf).Select(files => new ProjectChange(files.OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase).ToList())).ToList();

        public static int Count(IEnumerable<AssetEntry> entries) => entries.Select(KeyOf).Distinct().Count();

        private static AssetEntry KeyOf(AssetEntry entry) => IsTexts(entry) ? null : entry;

        public static bool IsTexts(AssetEntry entry) => entry is ResAssetEntry res && res.ResType == (uint)ResourceType.LocalizedStringResource;

        // a resource can be changed without a link to the asset it belongs to
        public static AssetEntry AssetOf(AssetEntry entry) => entry is ResAssetEntry ? App.AssetManager.GetEbxEntry(entry.Name) : entry is EbxAssetEntry ? entry : null;

        // the changed files that no changed asset has, such as texts
        public static List<AssetEntry> FindOthers(IEnumerable<AssetEntry> assets)
        {
            List<AssetEntry> found = App.AssetManager.EnumerateCustomAssets("fs", true).Concat(App.AssetManager.EnumerateCustomAssets("legacy", true)).ToList();
            HashSet<AssetEntry> linked = new HashSet<AssetEntry>();
            Stack<AssetEntry> left = new Stack<AssetEntry>(assets.Concat(found));
            foreach (IEnumerable<AssetEntry> list in new IEnumerable<AssetEntry>[] { App.AssetManager.EnumerateRes(), App.AssetManager.EnumerateChunks() })
            {
                while (left.Count > 0)
                {
                    foreach (AssetEntry entry in left.Pop().LinkedAssets)
                    {
                        if (linked.Add(entry))
                            left.Push(entry);
                    }
                }
                foreach (AssetEntry entry in list)
                {
                    if (!entry.IsModified || linked.Contains(entry))
                        continue;
                    found.Add(entry);
                    left.Push(entry);
                }
            }
            return found;
        }

        // other assets with a changed file that a revert of these takes along
        public static List<AssetEntry> FindSharing(List<AssetEntry> entries)
        {
            HashSet<AssetEntry> files = WithFiles(entries);
            return App.AssetManager.EnumerateEbx().Where(entry => entry.IsModified && !files.Contains(entry) && WithFiles(new[] { entry }).Overlaps(files)).ToList<AssetEntry>();
        }

        private static HashSet<AssetEntry> WithFiles(IEnumerable<AssetEntry> entries)
        {
            HashSet<AssetEntry> files = new HashSet<AssetEntry>(entries);
            Stack<AssetEntry> left = new Stack<AssetEntry>(files);
            while (left.Count > 0)
            {
                foreach (AssetEntry entry in left.Pop().LinkedAssets)
                {
                    if (entry.IsModified && files.Add(entry))
                        left.Push(entry);
                }
            }
            return files;
        }

        // InitFS and legacy files with their ending
        private static string NameOf(AssetEntry entry) => entry.AssetType == "fs" || entry.AssetType == "legacy" ? entry.Name.Substring(entry.Name.LastIndexOf('/') + 1) : entry.Filename;

        // what a revert drops, never empty
        private static List<string> Describe(AssetEntry entry)
        {
            List<string> parts = new List<string>();
            HashSet<AssetEntry> seen = new HashSet<AssetEntry> { entry };
            int added = 0, removed = 0, legacy = 0;

            void Look(AssetEntry file, string name)
            {
                added = Math.Max(added, file.AddedBundles.Count);
                removed = Math.Max(removed, file.RemBundles.Count);
                if (file.IsLocked)
                    parts.Add("a mod's edit that is kept as it is");
                else if (file.HasModifiedData && !(file.IsAdded && entry.IsAdded))
                    parts.Add(name);
                foreach (AssetEntry other in file.LinkedAssets)
                {
                    if (!seen.Add(other) || !other.IsModified)
                        continue;
                    if (other.AssetType == "legacy")
                        legacy++;
                    else
                        Look(other, other is EbxAssetEntry ? other.Filename : PartOf(other, file, name));
                }
            }

            if (entry.IsAdded)
                parts.Add("new");
            Look(entry, PartOf(entry, null, null));
            if (legacy > 0)
                parts.Add(legacy == 1 ? "a legacy file" : $"{legacy:N0} legacy files");
            if (added > 0)
                parts.Add($"in {added:N0} {(entry.IsAdded ? "" : "more ")}{(added == 1 ? "bundle" : "bundles")}");
            if (removed > 0)
                parts.Add($"out of {removed:N0} {(removed == 1 ? "bundle" : "bundles")}");
            if (parts.Count == 0)
                parts.Add("changed");
            return parts.Distinct().ToList();
        }

        private static string PartOf(AssetEntry entry, AssetEntry parent, string parentName)
        {
            switch (entry)
            {
                case EbxAssetEntry _:
                    return "properties";
                case ResAssetEntry res:
                    return names.TryGetValue((ResourceType)res.ResType, out string name) ? name : AssetKind.Of(res.Type).Name.ToLower();
                case ChunkAssetEntry _:
                    if (parent is ResAssetEntry)
                        return parentName;
                    string type = parent?.Type ?? "";
                    return sounds.Any(type.Contains) ? "sound" : type.Contains("Movie") ? "movie" : "data";
                default:
                    return entry.AssetType == "fs" ? "InitFS file" : "legacy file";
            }
        }
    }
}
