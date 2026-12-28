using Frosty.Core;
using Frosty.Core.Mod;
using Frosty.ModSupport;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FrostyModManager
{
    public class ModConflictFile
    {
        public string Name { get; set; }
        public string Winner { get; set; }
        public string Losers { get; set; }
        public string Text => (Losers == "") ? $"{Name}  ({Winner})" : $"{Name}  ({Winner} wins over {Losers})";
    }

    public class ModConflictMod
    {
        public FrostyAppliedMod Applied { get; set; }
        public string Title { get; set; }
        public string Detail { get; set; }
    }

    public class ModConflictGroup
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public string IgnoreKey { get; set; }
        public List<ModConflictMod> Mods { get; } = new List<ModConflictMod>();
        public List<ModConflictFile> Files { get; } = new List<ModConflictFile>();
        public string FilesHeader => $"Files ({Files.Count})";
    }

    // finds applied mods that change the same meshes and textures, where the winner replaces only part of the other mod
    public static class ModConflicts
    {
        private const string IgnoredOption = "IgnoredModConflicts";

        private class Entry
        {
            public FrostyAppliedMod Applied;
            public string Title;
            public string FileName;
            public Dictionary<string, Sha1> Files = new Dictionary<string, Sha1>();
            public Dictionary<string, Sha1> Chunks = new Dictionary<string, Sha1>();
            public HashSet<string> Looks = new HashSet<string>();
        }

        private class ModFile
        {
            public string Name;
            public Sha1 Sha1;
            public bool IsLook;
            public bool IsChunk;
        }

        private static readonly Dictionary<string, KeyValuePair<DateTime, List<ModFile>>> cache = new Dictionary<string, KeyValuePair<DateTime, List<ModFile>>>();

        public static bool Enabled => Config.Get<bool>("WarnModConflicts", true);

        public static List<ModConflictGroup> Find(IEnumerable<FrostyAppliedMod> appliedMods, List<string> log)
        {
            bool combined = DaiBundleLists.Enabled;
            List<Entry> entries = new List<Entry>();
            foreach (FrostyAppliedMod applied in appliedMods)
            {
                if (applied.Mod == null || !applied.WillApply)
                    continue;

                Entry entry = new Entry { Applied = applied, Title = applied.Mod.ModDetails.Title, FileName = applied.Mod.Filename };
                IEnumerable<FrostyMod> mods = (applied.Mod is FrostyModCollection collection) ? collection.Mods : new List<FrostyMod> { applied.Mod as FrostyMod };
                foreach (FrostyMod mod in mods)
                {
                    if (mod == null)
                        continue;
                    foreach (ModFile file in ReadFiles(mod))
                    {
                        // [DAI fix] these are combined, so no mod loses them
                        if (combined && DaiBundleLists.IsAreaFile(file.Name))
                            continue;
                        (file.IsChunk ? entry.Chunks : entry.Files)[file.Name] = file.Sha1;
                        if (file.IsLook)
                            entry.Looks.Add(file.Name);
                    }
                }
                entries.Add(entry);
            }

            // the last mod in the list is applied last and wins
            Dictionary<string, List<int>> owners = new Dictionary<string, List<int>>();
            for (int i = 0; i < entries.Count; i++)
            {
                foreach (string file in entries[i].Files.Keys)
                {
                    if (!owners.TryGetValue(file, out List<int> list))
                        owners.Add(file, list = new List<int>());
                    list.Add(i);
                }
            }

            Dictionary<string, ModConflictGroup> groups = new Dictionary<string, ModConflictGroup>();
            Dictionary<string, HashSet<int>> groupMods = new Dictionary<string, HashSet<int>>();
            for (int hi = 1; hi < entries.Count; hi++)
            {
                for (int lo = 0; lo < hi; lo++)
                {
                    // two different textures can have the same header, only their chunks tell them apart
                    bool sameChunks = !entries[lo].Chunks.Any(chunk => entries[hi].Chunks.TryGetValue(chunk.Key, out Sha1 sha1) && !IsSame(sha1, chunk.Value));
                    List<string> shared = entries[lo].Files.Where(file => entries[hi].Files.TryGetValue(file.Key, out Sha1 sha1) && !(sameChunks && IsSame(sha1, file.Value))).Select(file => file.Key).ToList();
                    if (shared.Count == 0)
                        continue;

                    HashSet<string> partial = new HashSet<string>();
                    foreach (string folder in shared.Where(file => entries[lo].Looks.Contains(file)).Select(GroupOf).Distinct())
                    {
                        // the lower mod still shows through when it keeps a mesh or texture of its own in the same folder
                        if (entries[lo].Looks.Any(file => GroupOf(file) == folder && owners[file].Last() == lo))
                            partial.Add(folder);
                    }

                    log?.Add($"Mod conflict: '{entries[hi].Title}' wins {shared.Count} file(s) over '{entries[lo].Title}'" + (partial.Count > 0 ? " and replaces only part of it" : ""));
                    foreach (string folder in partial)
                    {
                        if (!groupMods.TryGetValue(folder, out HashSet<int> mods))
                            groupMods.Add(folder, mods = new HashSet<int>());
                        mods.Add(lo);
                        mods.Add(hi);
                    }
                }
            }

            HashSet<string> ignored = new HashSet<string>(Config.Get<string>(IgnoredOption, "", ConfigScope.Game).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
            List<ModConflictGroup> result = new List<ModConflictGroup>();
            foreach (KeyValuePair<string, HashSet<int>> pair in groupMods.OrderBy(pair => pair.Key))
            {
                List<int> mods = pair.Value.OrderByDescending(i => i).ToList();
                int slash = pair.Key.LastIndexOf('/');
                ModConflictGroup group = new ModConflictGroup
                {
                    Name = (slash >= 0) ? pair.Key.Substring(slash + 1) : pair.Key,
                    Path = pair.Key,
                    IgnoreKey = pair.Key + "|" + string.Join("|", mods.Select(i => entries[i].FileName).OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
                };

                HashSet<string> files = new HashSet<string>();
                foreach (int i in mods)
                    files.UnionWith(entries[i].Looks.Where(file => GroupOf(file) == pair.Key));
                foreach (string file in files.OrderBy(file => file))
                {
                    List<int> list = owners[file];
                    group.Files.Add(new ModConflictFile
                    {
                        Name = file.Substring(file.LastIndexOf('/') + 1),
                        Winner = entries[list.Last()].Title,
                        Losers = string.Join(", ", list.Take(list.Count - 1).Reverse().Select(i => entries[i].Title))
                    });
                    log?.Add($"Mod conflict: {file}: '{entries[list.Last()].Title}'" + (list.Count > 1 ? " wins over " + string.Join(", ", list.Take(list.Count - 1).Reverse().Select(i => "'" + entries[i].Title + "'")) : " only"));
                }
                foreach (int i in mods)
                {
                    int total = files.Count(file => entries[i].Files.ContainsKey(file));
                    int wins = files.Count(file => owners[file].Last() == i);
                    group.Mods.Add(new ModConflictMod { Applied = entries[i].Applied, Title = entries[i].Title, Detail = $"shows {wins} of its {total} file(s) here" });
                }

                if (!ignored.Contains(group.IgnoreKey))
                    result.Add(group);
            }
            return result;
        }

        public static void Ignore(ModConflictGroup group)
        {
            List<string> ignored = Config.Get<string>(IgnoredOption, "", ConfigScope.Game).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            if (!ignored.Contains(group.IgnoreKey))
                ignored.Add(group.IgnoreKey);
            Config.Add(IgnoredOption, string.Join("\n", ignored), ConfigScope.Game);
            Config.Save();
        }

        // folder above 'textures', 'models' and the like, so one outfit or character is one group
        private static string GroupOf(string file)
        {
            string[] parts = file.Split('/');
            return (parts.Length > 3) ? string.Join("/", parts, 1, parts.Length - 3) : string.Join("/", parts, 1, Math.Max(parts.Length - 2, 1));
        }

        private static bool IsLook(uint resType) => resType == (uint)ResourceType.DxTexture || resType == (uint)ResourceType.Texture || resType == (uint)ResourceType.MeshSet;

        private static bool IsSame(Sha1 a, Sha1 b) => a == b && a != Sha1.Zero;

        // each file as type/name
        private static List<ModFile> ReadFiles(FrostyMod mod)
        {
            DateTime stamp;
            try
            {
                stamp = File.GetLastWriteTimeUtc(mod.Path);
            }
            catch (Exception)
            {
                return new List<ModFile>();
            }
            if (cache.TryGetValue(mod.Path, out KeyValuePair<DateTime, List<ModFile>> cached) && cached.Key == stamp)
                return cached.Value;

            List<ModFile> files = new List<ModFile>();
            try
            {
                if (mod.NewFormat)
                {
                    foreach (BaseModResource resource in mod.Resources)
                    {
                        // [Fork] bundle edits list files without data of their own, those change nothing in the other mod
                        if (resource.HasHandler || !resource.IsModified || (resource.Type != ModResourceType.Ebx && resource.Type != ModResourceType.Res && resource.Type != ModResourceType.Chunk))
                            continue;
                        bool look = resource is ResResource res && IsLook(res.ResType);
                        files.Add(new ModFile { Name = resource.Type.ToString().ToLower() + "/" + resource.Name.ToLower(), Sha1 = resource.Sha1, IsLook = look, IsChunk = resource.Type == ModResourceType.Chunk });
                    }
                }
                else
                {
                    DbObject modObj;
                    using (DbReader reader = new DbReader(new FileStream(mod.Path, FileMode.Open, FileAccess.Read), null))
                        modObj = reader.ReadDbObject();
                    foreach (DbObject resource in modObj.GetValue<DbObject>("resources"))
                    {
                        string type = resource.GetValue<string>("type", "");
                        if ((type != "ebx" && type != "res" && type != "chunk") || resource.GetValue<bool>("isRemoval", false))
                            continue;
                        bool look = type == "res" && IsLook((uint)resource.GetValue<int>("resType", 0));
                        files.Add(new ModFile { Name = type + "/" + resource.GetValue<string>("name", "").ToLower(), Sha1 = resource.GetValue<Sha1>("sha1"), IsLook = look, IsChunk = type == "chunk" });
                    }
                }
            }
            catch (Exception)
            {
                files.Clear();
            }

            cache[mod.Path] = new KeyValuePair<DateTime, List<ModFile>>(stamp, files);
            return files;
        }
    }
}
