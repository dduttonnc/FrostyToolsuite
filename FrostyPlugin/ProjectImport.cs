using Frosty.Core.IO;
using Frosty.Core.Legacy;
using Frosty.Hash;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using FrostySdk.Resources;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Frosty.Core
{
    // [Editor fix] brings the edits of another project into the open one
    public sealed partial class ProjectImport
    {
        public enum ItemStatus
        {
            New,
            Edited,
            AlsoEdited,
            CantImport,
            Plugin
        }

        // one row of the import list: an asset with the res, chunks and legacy files linked to it
        public sealed class Item
        {
            public string Name { get; internal set; }
            public string Type { get; internal set; }
            public ItemStatus Status { get; internal set; }
            public string Reason { get; internal set; }
            public ProjectImport Owner { get; internal set; }

            // rows of other imported projects that edit the same assets: only one of them can be imported
            public List<Item> SharedWith { get; } = new List<Item>();

            // [DAI fix] a hair mesh a mod changes only on LOD0; FixHair copies LOD0 into its other LODs on import
            public bool CanFixHair { get; internal set; }
            public bool FixHair { get; set; }

            internal readonly List<object> Records = new List<object>();
        }

        public sealed class Result
        {
            public int Imported;
            public bool AddedAssets;
            public List<string> Warnings = new List<string>();
            // assets that can't be read completely, left out of the import
            public List<string> Unreadable = new List<string>();
            // assets of a mod that can't be read, carried along as they are
            public List<string> Locked = new List<string>();
        }

        private sealed class LegacyRecord
        {
            public string Name;
            public List<ProjectFile.LinkedAsset> Linked = new List<ProjectFile.LinkedAsset>();
            public Guid ChunkId;
            public long Offset;
            public long CompressedOffset;
            public long CompressedSize;
            public long Size;
        }

        // what an entry looked like before the import, to put back if it fails
        private sealed class Snapshot
        {
            public AssetEntry Entry;
            public bool WasAdded;
            public ModifiedAssetEntry Modified;
            public List<int> Bundles;
            public List<AssetEntry> Linked;
            public List<int> SuperBundles;
            public int H32;
            public int FirstMip;
            public string Type;
            public List<LegacyFileEntry.ChunkCollectorInstance> Instances;
        }

        public string FilePath { get; }
        public string DisplayName => Path.GetFileName(FilePath);
        public ProjectFile Project { get; }

        // projects from early Editors are read into an index on the fly, the file itself is never changed
        public bool IsEarlyProject => earlyVersion != 0;
        public uint FormatVersion => IsMod ? modVersion : IsEarlyProject ? earlyVersion : Project.Version;
        public string SavedBy => IsMod ? (modKind == ".daimod" ? "the DAI modding tool" : "a Frosty Editor") : IsEarlyProject ? "an early Frosty Editor" : Project.Format.Editor;
        public List<Item> Items { get; } = new List<Item>();

        // set for old projects: the user is asked before going on
        public string Warning { get; private set; }

        // edits to assets the loaded game doesn't have
        public List<string> Missing { get; } = new List<string>();

        private readonly long fileLength;
        private readonly DateTime fileTime;

        private readonly List<LegacyRecord> legacy = new List<LegacyRecord>();
        private readonly Dictionary<Guid, List<string>> extraSuperBundles = new Dictionary<Guid, List<string>>();
        private long pluginOffset = -1;
        private int pluginCount;

        private uint earlyVersion;
        private List<byte[]> earlyData;

        private readonly HashSet<string> addedEbx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> addedRes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<Guid> addedChunks = new HashSet<Guid>();

        private ProjectImport(string path, ProjectFile file)
        {
            FilePath = path;
            Project = file;

            FileInfo info = new FileInfo(path);
            fileLength = info.Length;
            fileTime = info.LastWriteTimeUtc;
        }

        // Throws InvalidDataException with a readable reason when the project can't be imported.
        public static ProjectImport Open(string path, string openProject)
        {
            if (!string.IsNullOrEmpty(openProject) && string.Equals(Path.GetFullPath(path), Path.GetFullPath(openProject), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("it is the project you have open");

            if (IsModFile(path))
                return OpenMod(path);

            ProjectImport import;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (!ProjectFile.IsBinaryProject(stream))
                {
                    ProjectFile early = ReadEarlyProject(stream, null, out uint version);
                    if (!string.Equals(early.Profile, ProfilesLibrary.ProfileName, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(string.Format("it is a {0} project, and {1} is loaded", ProfilesLibrary.FindDisplayName(early.Profile), ProfilesLibrary.DisplayName));

                    import = new ProjectImport(path, early) { earlyVersion = version };
                    import.BuildItems();
                    return import;
                }

                ProjectFile file = ProjectFile.Read(stream);
                if (!string.Equals(file.Profile, ProfilesLibrary.ProfileName, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(string.Format("it is a {0} project, and {1} is loaded", ProfilesLibrary.FindDisplayName(file.Profile), ProfilesLibrary.DisplayName));

                if (file.HasNewerKept)
                    App.Logger.LogWarning("{0} has locked assets saved by a newer Editor. They can't be imported.", Path.GetFileName(path));

                import = new ProjectImport(path, file);
                import.ReadCustomActions(stream);
            }

            import.BuildItems();
            return import;
        }

        // [Editor fix] reads an early Editor's project (DbObject, format 2 to 8) like FrostyProject.LegacyLoad; data is kept only when given, as a list the spans point into
        private static ProjectFile ReadEarlyProject(Stream stream, List<byte[]> data, out uint version)
        {
            DbObject project;
            try
            {
                // a DbObject starts with an unnamed object whose size fits the file
                NativeReader check = new NativeReader(stream);
                if (stream.Length < 16 || check.ReadByte() != 0x82 || check.Read7BitEncodedLong() > stream.Length)
                    throw new InvalidDataException("it is not a Frosty project");
                stream.Position = 0;

                project = new DbReader(stream, null).ReadDbObject();
                version = (uint)project.GetValue<int>("version");
            }
            catch (Exception e) when (!(e is InvalidDataException))
            {
                throw new InvalidDataException("it is not a Frosty project, or it is damaged", e);
            }
            if (version < 2 || version > 8 || !project.HasValue("gameProfile"))
                throw new InvalidDataException("it is not a Frosty project, or it is damaged");

            ProjectFile file = ProjectFile.CreateEmpty(project.GetValue<string>("gameProfile"));
            uint projectVersion = version;

            int kept = 0;
            ProjectFile.Span Keep(byte[] bytes)
            {
                data?.Add(bytes);
                return new ProjectFile.Span { Offset = ++kept, Length = bytes.Length };
            }

            List<string> Bundles(DbObject asset)
            {
                List<string> names = new List<string>();
                DbObject bundles = asset.GetValue<DbObject>("bundles");
                if (bundles != null)
                {
                    foreach (string name in bundles)
                        names.Add(name);
                }
                return names;
            }

            List<ProjectFile.LinkedAsset> Links(DbObject asset)
            {
                List<ProjectFile.LinkedAsset> links = new List<ProjectFile.LinkedAsset>();
                if (projectVersion == 2)
                {
                    // format 2 kept one linked asset
                    string type = asset.GetValue<string>("linkedAssetType");
                    if (type == "res")
                        links.Add(new ProjectFile.LinkedAsset { Type = "res", Name = asset.GetValue<string>("linkedAssetId") });
                    else if (type == "chunk")
                        links.Add(new ProjectFile.LinkedAsset { Type = "chunk", Id = asset.GetValue<Guid>("linkedAssetId") });
                    return links;
                }

                DbObject linked = asset.GetValue<DbObject>("linkedAssets");
                if (linked == null)
                    return links;
                foreach (DbObject link in linked)
                {
                    string type = link.GetValue<string>("type");
                    if (type == "chunk")
                        links.Add(new ProjectFile.LinkedAsset { Type = "chunk", Id = link.GetValue<Guid>("id") });
                    else
                        links.Add(new ProjectFile.LinkedAsset { Type = type, Name = link.GetValue<string>("id") });
                }
                return links;
            }

            DbObject added = project.GetValue<DbObject>("added");
            if (added != null)
            {
                DbObject superBundles = added.GetValue<DbObject>("superbundles");
                if (superBundles != null && superBundles.Count > 0)
                    throw new InvalidDataException("it was saved by an early Frosty Editor and adds superbundles, which can't be imported. Open it on its own, save it, then import the saved copy");

                foreach (DbObject bundle in added.GetValue<DbObject>("bundles") ?? new DbObject(false))
                    file.AddedBundles.Add(new ProjectFile.AddedBundle { Name = bundle.GetValue<string>("name"), SuperBundle = bundle.GetValue<string>("superbundle"), Type = bundle.GetValue<int>("type") });
                foreach (DbObject ebx in added.GetValue<DbObject>("ebx") ?? new DbObject(false))
                    file.AddedEbxAssets.Add(new ProjectFile.AddedEbx { Name = ebx.GetValue<string>("name"), Guid = ebx.GetValue<Guid>("guid") });
                foreach (DbObject res in added.GetValue<DbObject>("res") ?? new DbObject(false))
                    file.AddedResAssets.Add(new ProjectFile.AddedRes { Name = res.GetValue<string>("name"), ResRid = (ulong)res.GetValue<long>("resRid"), ResType = (uint)res.GetValue<int>("resType") });
                foreach (DbObject chunk in added.GetValue<DbObject>("chunks") ?? new DbObject(false))
                    file.AddedChunks.Add(new ProjectFile.AddedChunk { Id = chunk.GetValue<Guid>("id"), H32 = chunk.GetValue<int>("H32") });
            }

            DbObject modified = project.GetValue<DbObject>("modified") ?? project;

            // before format 6 only chunks could be added
            if (version < 6)
            {
                foreach (DbObject chunk in modified.GetValue<DbObject>("chunks") ?? new DbObject(false))
                {
                    if (chunk.GetValue<bool>("added"))
                        file.AddedChunks.Add(new ProjectFile.AddedChunk { Id = chunk.GetValue<Guid>("id") });
                }
            }

            foreach (DbObject ebx in modified.GetValue<DbObject>("ebx") ?? new DbObject(false))
            {
                ProjectFile.EbxRecord record = new ProjectFile.EbxRecord
                {
                    Name = ebx.GetValue<string>("name"),
                    Linked = Links(ebx),
                    Bundles = Bundles(ebx),
                    IsModified = ebx.HasValue("data"),
                    IsTransientModified = ebx.HasValue("transient")
                };
                if (record.IsModified)
                {
                    byte[] bytes = ebx.GetValue<byte[]>("data");

                    // before format 7 ebx was kept compressed
                    if (version < 7 && data != null)
                    {
                        try
                        {
                            using (CasReader reader = new CasReader(new MemoryStream(bytes)))
                                bytes = reader.Read();
                        }
                        catch (Exception e)
                        {
                            throw new InvalidDataException(string.Format("the edits to {0} could not be read: {1}", record.Name, e.Message), e);
                        }
                    }
                    record.Data = Keep(bytes);
                }
                file.Ebx.Add(record);
            }

            foreach (DbObject res in modified.GetValue<DbObject>("res") ?? new DbObject(false))
            {
                ProjectFile.ResRecord record = new ProjectFile.ResRecord
                {
                    Name = res.GetValue<string>("name"),
                    Linked = Links(res),
                    Bundles = Bundles(res),
                    IsModified = res.HasValue("data")
                };
                if (record.IsModified)
                {
                    record.Sha1 = res.GetValue<Sha1>("sha1");
                    record.OriginalSize = res.GetValue<long>("originalSize");
                    record.ResMeta = res.GetValue<byte[]>("meta");
                    record.Data = Keep(res.GetValue<byte[]>("data"));
                }
                file.Res.Add(record);
            }

            foreach (DbObject chunk in modified.GetValue<DbObject>("chunks") ?? new DbObject(false))
            {
                ProjectFile.ChunkRecord record = new ProjectFile.ChunkRecord
                {
                    Id = chunk.GetValue<Guid>("id"),
                    Bundles = Bundles(chunk),
                    IsModified = chunk.HasValue("data"),
                    FirstMip = chunk.GetValue<int>("firstMip", -1),
                    H32 = chunk.GetValue<int>("h32", 0)
                };
                if (record.IsModified)
                {
                    record.Sha1 = chunk.GetValue<Sha1>("sha1");
                    record.LogicalOffset = chunk.GetValue<uint>("logicalOffset");
                    record.LogicalSize = chunk.GetValue<uint>("logicalSize");
                    record.RangeStart = chunk.GetValue<uint>("rangeStart");
                    record.RangeEnd = chunk.GetValue<uint>("rangeEnd");
                    record.AddToChunkBundle = chunk.GetValue<bool>("addToChunkBundle", true);
                    record.Data = Keep(chunk.GetValue<byte[]>("data"));
                }
                file.Chunks.Add(record);
            }

            // before format 8 an edited chunk took the hash of the asset that links it
            if (version < 8)
            {
                Dictionary<Guid, ProjectFile.ChunkRecord> chunks = file.Chunks.Where(c => c.IsModified).GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());
                IEnumerable<(string Name, List<ProjectFile.LinkedAsset> Linked)> owners = file.Ebx.Select(e => (e.Name, e.Linked)).Concat(file.Res.Select(r => (r.Name, r.Linked)));
                foreach ((string Name, List<ProjectFile.LinkedAsset> Linked) owner in owners)
                {
                    foreach (ProjectFile.LinkedAsset link in owner.Linked.Where(l => l.Type == "chunk"))
                    {
                        if (chunks.TryGetValue(link.Id, out ProjectFile.ChunkRecord chunk))
                            chunk.H32 = Fnv1.HashString(owner.Name.ToLower());
                    }
                }
            }

            return file;
        }

        private void ReadCustomActions(Stream stream)
        {
            if (Project.CustomActionOffset < 0)
                return;

            // 9 to 11 stored legacy files under old chunk ids, only a full load can fix those
            if (Project.Version < 12)
            {
                Warning = string.Format("{0} was saved by an older Frosty Editor (project format {1}). Its legacy file edits can't be imported and are left out, and its other edits may not come over right.\n\nTo be safe, open it on its own and save it first, then import the saved copy.", DisplayName, Project.Version);
                return;
            }

            try
            {
                NativeReader reader = new FrostyProject.ProjectReader(stream) { Position = Project.CustomActionOffset };
                if (!ReadActionList(reader))
                    return;

                ProjectFile.Extra extra = ProjectFile.ReadExtra(reader, out bool _);
                if (extra == null)
                    return;

                foreach (ProjectFile.ChunkRecord chunk in extra.Chunks)
                    extraSuperBundles[chunk.Id] = chunk.SuperBundles;

                ReadActionList(reader);
            }
            catch (Exception e) when (e is EndOfStreamException || e is InvalidDataException)
            {
                App.Logger.LogWarning("{0}: the legacy file and plugin edits could not be read and are left out", DisplayName);
            }
        }

        // false at the first plugin edits, as nothing after them can be read without the plugin
        private bool ReadActionList(NativeReader reader)
        {
            int count = reader.ReadInt();
            for (int i = 0; i < count; i++)
            {
                long position = reader.Position;
                string type = reader.ReadNullTerminatedString();
                if (type != "legacy")
                {
                    // plugins write a count first, so an empty list can be stepped over
                    if (reader.ReadInt() == 0)
                        continue;

                    pluginOffset = position;
                    pluginCount = count - i;
                    Items.Add(new Item { Name = "Edits saved by plugins", Type = type, Status = ItemStatus.Plugin, Owner = this });
                    return false;
                }

                int numItems = reader.ReadInt();
                for (int j = 0; j < numItems; j++)
                {
                    LegacyRecord record = new LegacyRecord { Name = reader.ReadNullTerminatedString() };
                    int numLinked = reader.ReadInt();
                    for (int k = 0; k < numLinked; k++)
                    {
                        ProjectFile.LinkedAsset linked = new ProjectFile.LinkedAsset { Type = reader.ReadNullTerminatedString() };
                        if (linked.Type == "chunk")
                            linked.Id = reader.ReadGuid();
                        else
                            linked.Name = reader.ReadNullTerminatedString();
                        record.Linked.Add(linked);
                    }
                    record.ChunkId = reader.ReadGuid();
                    record.Offset = reader.ReadLong();
                    record.CompressedOffset = reader.ReadLong();
                    record.CompressedSize = reader.ReadLong();
                    record.Size = reader.ReadLong();
                    legacy.Add(record);
                }
            }
            return true;
        }

        private void BuildItems()
        {
            foreach (ProjectFile.AddedEbx ebx in Project.AddedEbxAssets)
                addedEbx.Add(ebx.Name);
            foreach (ProjectFile.AddedRes res in Project.AddedResAssets)
                addedRes.Add(res.Name);
            foreach (ProjectFile.AddedChunk chunk in Project.AddedChunks)
                addedChunks.Add(chunk.Id);

            Dictionary<string, ProjectFile.EbxRecord> ebxByName = new Dictionary<string, ProjectFile.EbxRecord>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, ProjectFile.ResRecord> resByName = new Dictionary<string, ProjectFile.ResRecord>(StringComparer.OrdinalIgnoreCase);
            Dictionary<Guid, ProjectFile.ChunkRecord> chunkById = new Dictionary<Guid, ProjectFile.ChunkRecord>();
            foreach (ProjectFile.EbxRecord record in Project.Ebx)
                ebxByName[record.Name] = record;
            foreach (ProjectFile.ResRecord record in Project.Res)
                resByName[record.Name] = record;
            foreach (ProjectFile.ChunkRecord record in Project.Chunks)
                chunkById[record.Id] = record;

            HashSet<object> claimed = new HashSet<object>();
            List<Item> items = new List<Item>();

            void Collect(Item item, object record, List<ProjectFile.LinkedAsset> links)
            {
                if (item.Records.Contains(record))
                    return;
                item.Records.Add(record);
                claimed.Add(record);
                if (links == null)
                    return;

                foreach (ProjectFile.LinkedAsset link in links)
                {
                    if (link.Type == "chunk" && chunkById.TryGetValue(link.Id, out ProjectFile.ChunkRecord chunk))
                        Collect(item, chunk, null);
                    else if (link.Type == "res" && resByName.TryGetValue(link.Name, out ProjectFile.ResRecord res))
                        Collect(item, res, res.Linked);
                    else if (link.Type == "ebx" && ebxByName.TryGetValue(link.Name, out ProjectFile.EbxRecord ebx))
                        Collect(item, ebx, ebx.Linked);
                }
            }

            foreach (ProjectFile.EbxRecord record in Project.Ebx)
            {
                Item item = new Item { Name = record.Name, Type = App.AssetManager.GetEbxEntry(record.Name)?.Type ?? "" };
                Collect(item, record, record.Linked);
                items.Add(item);
            }
            foreach (ProjectFile.ResRecord record in Project.Res.Where(r => !claimed.Contains(r)).ToList())
            {
                ResAssetEntry entry = App.AssetManager.GetResEntry(record.Name);
                Item item = new Item { Name = record.Name, Type = entry?.Type ?? "Res" };
                Collect(item, record, record.Linked);
                items.Add(item);
            }
            foreach (LegacyRecord record in legacy)
            {
                Item item = new Item { Name = record.Name, Type = "Legacy file" };
                Collect(item, record, record.Linked);
                items.Add(item);
            }
            foreach (ProjectFile.ChunkRecord record in Project.Chunks.Where(c => !claimed.Contains(c)).ToList())
            {
                Item item = new Item { Name = record.Id.ToString(), Type = "Chunk" };
                Collect(item, record, null);
                items.Add(item);
            }

            foreach (Item item in items)
            {
                item.Owner = this;
                foreach (object record in item.Records.Where(IsMissing).ToList())
                {
                    item.Records.Remove(record);
                    if (record is ProjectFile.EbxRecord ebx && ebx.IsModified)
                        Missing.Add(ebx.Name);
                    else if (record is ProjectFile.ResRecord res && res.IsModified)
                        Missing.Add(res.Name);
                    else if (record is LegacyRecord legacyRecord)
                        Missing.Add(legacyRecord.Name);
                }

                if (item.Records.Count > 0)
                    item.Status = GetStatus(item);
            }

            Items.InsertRange(0, items.Where(i => i.Records.Count > 0)
                .OrderBy(i => i.Status == ItemStatus.AlsoEdited ? 0 : 1)
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase));
        }

        private bool IsMissing(object record)
        {
            switch (record)
            {
                case ProjectFile.EbxRecord ebx:
                    return App.AssetManager.GetEbxEntry(ebx.Name) == null && !addedEbx.Contains(ebx.Name);
                case ProjectFile.ResRecord res:
                    return App.AssetManager.GetResEntry(res.Name) == null && !addedRes.Contains(res.Name);
                case ProjectFile.ChunkRecord chunk:
                    // a missing edited chunk is added, as when the project is opened
                    return App.AssetManager.GetChunkEntry(chunk.Id) == null && !addedChunks.Contains(chunk.Id) && !chunk.IsModified;
                case LegacyRecord legacyRecord:
                    return App.AssetManager.GetCustomAssetEntry<LegacyFileEntry>("legacy", legacyRecord.Name) == null;
            }
            return true;
        }

        private ItemStatus GetStatus(Item item)
        {
            bool isNew = false;
            bool alsoEdited = false;

            for (int i = 0; i < item.Records.Count; i++)
            {
                object record = item.Records[i];
                AssetEntry entry = null;
                bool hasData = false;

                switch (record)
                {
                    case ProjectFile.EbxRecord ebx:
                        entry = App.AssetManager.GetEbxEntry(ebx.Name);
                        hasData = ebx.IsModified;
                        if (entry == null)
                        {
                            Guid guid = Project.AddedEbxAssets.First(a => string.Equals(a.Name, ebx.Name, StringComparison.OrdinalIgnoreCase)).Guid;
                            if (App.AssetManager.GetEbxEntry(guid) != null)
                            {
                                item.Reason = "Can't import: an asset with another name uses its ID";
                                return ItemStatus.CantImport;
                            }
                        }
                        break;
                    case ProjectFile.ResRecord res:
                        entry = App.AssetManager.GetResEntry(res.Name);
                        hasData = res.IsModified;
                        if (entry == null)
                        {
                            ulong rid = Project.AddedResAssets.First(a => string.Equals(a.Name, res.Name, StringComparison.OrdinalIgnoreCase)).ResRid;
                            if (App.AssetManager.GetResEntry(rid) != null)
                            {
                                item.Reason = "Can't import: a res with another name uses its ID";
                                return ItemStatus.CantImport;
                            }
                        }
                        break;
                    case ProjectFile.ChunkRecord chunk:
                        entry = App.AssetManager.GetChunkEntry(chunk.Id);
                        hasData = chunk.IsModified;
                        break;
                    case LegacyRecord legacyRecord:
                        if (App.AssetManager.GetCustomAssetEntry<LegacyFileEntry>("legacy", legacyRecord.Name).IsModified)
                            alsoEdited = true;
                        continue;
                }

                // the row is named after its first record
                if (entry == null && i == 0)
                    isNew = true;
                if (entry != null && hasData && (entry.HasModifiedData || entry.IsLocked))
                    alsoEdited = true;
            }

            if (alsoEdited)
                return ItemStatus.AlsoEdited;
            return isNew ? ItemStatus.New : ItemStatus.Edited;
        }

        // ebx names the chosen items change, so their open tabs can be closed first
        public HashSet<string> ChangedEbx(IEnumerable<Item> chosen)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Item item in chosen)
            {
                foreach (object record in item.Records)
                {
                    if (record is ProjectFile.EbxRecord ebx)
                        names.Add(ebx.Name);
                }
            }
            return names;
        }

        // what a row writes to, so rows of two imported projects that edit the same asset can be found
        private IEnumerable<string> Keys(Item item)
        {
            foreach (object record in item.Records)
            {
                switch (record)
                {
                    case ProjectFile.EbxRecord ebx:
                        bool newEbx = addedEbx.Contains(ebx.Name);
                        if (ebx.IsModified || newEbx)
                            yield return "ebx:" + ebx.Name.ToLowerInvariant();
                        if (newEbx)
                            yield return "guid:" + Project.AddedEbxAssets.First(a => string.Equals(a.Name, ebx.Name, StringComparison.OrdinalIgnoreCase)).Guid;
                        break;
                    case ProjectFile.ResRecord res:
                        bool newRes = addedRes.Contains(res.Name);
                        if (res.IsModified || newRes)
                            yield return "res:" + res.Name.ToLowerInvariant();
                        if (newRes)
                            yield return "rid:" + Project.AddedResAssets.First(a => string.Equals(a.Name, res.Name, StringComparison.OrdinalIgnoreCase)).ResRid;
                        break;
                    case ProjectFile.ChunkRecord chunk:
                        if (chunk.IsModified || addedChunks.Contains(chunk.Id))
                            yield return "chunk:" + chunk.Id;
                        break;
                    case LegacyRecord legacyRecord:
                        yield return "legacy:" + legacyRecord.Name.ToLowerInvariant();
                        break;
                }
            }
        }

        // fills Item.SharedWith for rows that edit an asset another of the projects edits too
        public static void FindShared(IList<ProjectImport> imports)
        {
            Dictionary<string, List<Item>> byKey = new Dictionary<string, List<Item>>();
            foreach (ProjectImport import in imports)
            {
                foreach (Item item in import.Items.Where(i => i.Status != ItemStatus.Plugin && i.Status != ItemStatus.CantImport))
                {
                    foreach (string key in import.Keys(item).Distinct())
                    {
                        if (!byKey.TryGetValue(key, out List<Item> list))
                            byKey.Add(key, list = new List<Item>());
                        list.Add(item);
                    }
                }
            }

            foreach (List<Item> list in byKey.Values.Where(l => l.Count > 1))
            {
                foreach (Item item in list)
                {
                    foreach (Item other in list)
                    {
                        if (other.Owner != item.Owner && !item.SharedWith.Contains(other))
                            item.SharedWith.Add(other);
                    }
                }
            }
        }

        public Result Apply(IEnumerable<Item> chosen, Action<string, double> progress)
        {
            return Apply(new List<(ProjectImport, List<Item>)> { (this, chosen.ToList()) }, progress);
        }

        // every project's edits are read before anything changes, then merged in list order; a failure puts the open project back
        public static Result Apply(IList<(ProjectImport Import, List<Item> Items)> parts, Action<string, double> progress)
        {
            parts = parts.Where(p => p.Items.Count > 0).ToList();
            foreach (ProjectImport import in parts.Select(p => p.Import))
            {
                FileInfo info = new FileInfo(import.FilePath);
                if (!info.Exists || info.Length != import.fileLength || info.LastWriteTimeUtc != import.fileTime)
                    throw new InvalidDataException(string.Format("{0} was changed after it was picked. Import it again", import.DisplayName));
            }

            Result result = new Result { Imported = parts.Sum(p => p.Items.Count) };
            List<List<object>> records = parts.Select(p => p.Items.SelectMany(i => i.Records).Distinct().ToList()).ToList();
            List<Dictionary<object, object>> data = new List<Dictionary<object, object>>();

            for (int i = 0; i < parts.Count; i++)
            {
                ProjectImport import = parts[i].Import;
                if (parts.Count > 1)
                    progress(string.Format("Reading {0}", import.DisplayName), i * 90.0 / parts.Count);
                using (FileStream stream = new FileStream(import.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    try
                    {
                        if (import.IsMod)
                        {
                            import.modData = ReadMod(import.FilePath, stream).Data;
                        }
                        else if (import.IsEarlyProject)
                        {
                            import.earlyData = new List<byte[]>();
                            ReadEarlyProject(stream, import.earlyData, out uint _);
                        }
                        List<object> unreadable = new List<object>();
                        data.Add(import.ReadData(stream, records[i], progress, i * 90.0 / parts.Count, 90.0 / parts.Count, result, unreadable));
                        if (unreadable.Count > 0)
                        {
                            // the rest of that row stays out too, so a mesh or texture isn't half imported, and so does a row that shares an edit with it
                            HashSet<object> drop = new HashSet<object>(unreadable);
                            List<Item> dropped;
                            while ((dropped = parts[i].Items.Where(item => item.Records.Any(drop.Contains)).ToList()).Count > 0)
                            {
                                foreach (Item item in dropped)
                                {
                                    if (!item.Records.Any(unreadable.Contains))
                                        result.Unreadable.Add(string.Format("{0} in {1}: it shares an edit with an asset that was left out, so it was left out too", item.Name, import.DisplayName));
                                    drop.UnionWith(item.Records);
                                    parts[i].Items.Remove(item);
                                }
                                result.Imported -= dropped.Count;
                            }
                            records[i].RemoveAll(drop.Contains);
                        }
                    }
                    finally
                    {
                        import.earlyData = null;
                        import.modData = null;
                    }
                }
            }

            List<Snapshot> undo = new List<Snapshot>();
            List<BundleEntry> newBundles = new List<BundleEntry>();
            try
            {
                progress("Merging edits", 90.0);
                for (int i = 0; i < parts.Count; i++)
                    parts[i].Import.ApplyRecords(records[i], data[i], undo, newBundles, result);
                for (int i = 0; i < parts.Count; i++)
                    parts[i].Import.FixHairLods(parts[i].Items, undo, result);
            }
            catch
            {
                Undo(undo, newBundles);
                throw;
            }

            foreach (Snapshot snapshot in undo)
            {
                if (!(snapshot.Entry is LegacyFileEntry))
                    snapshot.Entry.IsDirty = true;
            }

            // [DAI fix]
            int moved = DaiTextureChunks.MoveToGameChunks();
            if (moved > 0)
                App.Logger.Log("Moved {0} imported textures onto the game's own chunks so they work on Low and Very Low.", moved);

            foreach ((ProjectImport Import, List<Item> Items) part in parts)
            {
                if (part.Import.pluginOffset < 0 || !part.Items.Any(i => i.Status == ItemStatus.Plugin))
                    continue;
                using (FileStream stream = new FileStream(part.Import.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    part.Import.ApplyPluginEdits(stream, result);
            }
            return result;
        }

        private Dictionary<object, object> ReadData(Stream stream, List<object> records, Action<string, double> progress, double start, double span, Result result, List<object> unreadable)
        {
            Dictionary<object, object> data = new Dictionary<object, object>();
            int done = 0;
            int shown = -1;

            void LeaveOut(object record, string reason)
            {
                unreadable.Add(record);
                result.Unreadable.Add(string.Format("{0} in {1}: {2}, so it was left out with the rest of its row", RecordName(record), DisplayName, reason));
            }

            foreach (object record in records)
            {
                int percent = (int)(start + ++done * span / Math.Max(1, records.Count));
                if (percent != shown)
                {
                    shown = percent;
                    progress(null, percent);
                }
                try
                {
                    switch (record)
                    {
                        case ProjectFile.EbxRecord ebx when ebx.IsModified:
                            byte[] ebxData = ReadBytes(stream, ebx.Data);
                            if (ebx.Kept != null)
                            {
                                ebx.Kept.Data = ebxData;
                                data[record] = ebx.Kept;
                            }
                            else if (IsMod)
                            {
                                data[record] = ReadModEbx(ebxData);
                            }
                            else if (IsEarlyProject)
                            {
                                using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(ebxData), App.FileSystemManager))
                                    data[record] = reader.ReadAsset<EbxAsset>();
                            }
                            else if (ebx.IsCustomHandler)
                            {
                                data[record] = ModifiedResource.Read(ebxData);
                            }
                            else
                            {
                                using (EbxReader reader = EbxReader.CreateProjectReader(new MemoryStream(ebxData), App.FileSystemManager, Project.Version))
                                    data[record] = reader.ReadAsset<EbxAsset>();
                            }
                            // a save would refuse it, and a mod export would stop at it
                            if (data[record] is EbxAsset asset && asset.HasReadErrors)
                                LeaveOut(record, "it can't be read completely (" + asset.ReadErrors[0].TrimEnd('.') + ")");
                            break;

                        case ProjectFile.ResRecord res when res.IsModified:
                            byte[] resData = ReadBytes(stream, res.Data);
                            if (res.Kept != null)
                            {
                                res.Kept.Data = resData;
                                data[record] = res.Kept;
                                break;
                            }
                            data[record] = res.Sha1 == Sha1.Zero && !IsEarlyProject ? (object)ModifiedResource.Read(resData) : resData;
                            break;

                        case ProjectFile.ChunkRecord chunk when chunk.IsModified:
                            data[record] = ReadBytes(stream, chunk.Data);
                            break;
                    }
                }
                catch (EbxMissingTypeException e) when (record is ProjectFile.EbxRecord)
                {
                    LeaveOut(record, e.Message);
                }
                catch (Exception e)
                {
                    // a res handled by a plugin that isn't installed lands here too
                    throw new InvalidDataException(string.Format("the edits to {0} in {1} could not be read: {2}", RecordName(record), DisplayName, e.Message), e);
                }
            }
            return data;
        }

        private byte[] ReadBytes(Stream stream, ProjectFile.Span span)
        {
            if (IsMod)
                return modData[(int)span.Offset - 1]();
            return IsEarlyProject ? earlyData[(int)span.Offset - 1] : Project.ReadData(stream, span);
        }

        private static string RecordName(object record)
        {
            switch (record)
            {
                case ProjectFile.EbxRecord ebx: return ebx.Name;
                case ProjectFile.ResRecord res: return res.Name;
                case ProjectFile.ChunkRecord chunk: return "chunk " + chunk.Id;
            }
            return "";
        }

        private void ApplyRecords(List<object> records, Dictionary<object, object> data, List<Snapshot> undo, List<BundleEntry> newBundles, Result result)
        {
            foreach (ProjectFile.AddedBundle bundle in Project.AddedBundles)
            {
                if (App.AssetManager.GetBundleId(bundle.Name) == -1)
                    newBundles.Add(App.AssetManager.AddBundle(bundle.Name, (BundleType)bundle.Type, App.AssetManager.GetSuperBundleId(bundle.SuperBundle)));
            }

            // new assets first, so links to them can be found
            foreach (object record in records)
            {
                AssetEntry entry = null;
                if (record is ProjectFile.EbxRecord ebx && App.AssetManager.GetEbxEntry(ebx.Name) == null)
                {
                    ProjectFile.AddedEbx added = Project.AddedEbxAssets.First(a => string.Equals(a.Name, ebx.Name, StringComparison.OrdinalIgnoreCase));
                    EbxAssetEntry newEntry = new EbxAssetEntry { Name = added.Name, Guid = added.Guid };
                    App.AssetManager.AddEbx(newEntry);
                    entry = newEntry;
                }
                else if (record is ProjectFile.ResRecord res && App.AssetManager.GetResEntry(res.Name) == null)
                {
                    ProjectFile.AddedRes added = Project.AddedResAssets.First(a => string.Equals(a.Name, res.Name, StringComparison.OrdinalIgnoreCase));
                    ResAssetEntry newEntry = new ResAssetEntry { Name = added.Name, ResRid = added.ResRid, ResType = added.ResType, ResMeta = added.ResMeta };
                    App.AssetManager.AddRes(newEntry);
                    entry = newEntry;
                }
                else if (record is ProjectFile.ChunkRecord chunk && App.AssetManager.GetChunkEntry(chunk.Id) == null)
                {
                    ChunkAssetEntry newEntry = new ChunkAssetEntry { Id = chunk.Id, H32 = Project.AddedChunks.FirstOrDefault(a => a.Id == chunk.Id)?.H32 ?? chunk.H32 };
                    App.AssetManager.AddChunk(newEntry);
                    entry = newEntry;
                }

                if (entry != null)
                {
                    undo.Add(new Snapshot { Entry = entry, WasAdded = true });
                    result.AddedAssets = true;
                }
            }

            Dictionary<int, AssetEntry> h32map = new Dictionary<int, AssetEntry>();

            foreach (ProjectFile.EbxRecord record in records.OfType<ProjectFile.EbxRecord>())
            {
                EbxAssetEntry entry = App.AssetManager.GetEbxEntry(record.Name);
                Remember(entry, undo);
                AddLinksAndBundles(entry, record.Linked, record.Bundles);

                if (record.IsModified)
                {
                    entry.ModifiedEntry = new ModifiedAssetEntry
                    {
                        IsTransientModified = record.IsTransientModified,
                        UserData = record.UserData
                    };

                    if (data[record] is KeptAssetData kept)
                    {
                        Lock(entry, kept, result);
                    }
                    else if (data[record] is EbxAsset asset)
                    {
                        entry.ModifiedEntry.DataObject = asset;
                        if (entry.IsAdded)
                            entry.Type = asset.RootObject.GetType().Name;
                        entry.ModifiedEntry.DependentAssets.AddRange(asset.Dependencies);
                    }
                    else
                    {
                        entry.ModifiedEntry.DataObject = data[record];
                    }
                    entry.OnModified();
                }

                int hash = Fnv1.HashString(entry.Name);
                if (!h32map.ContainsKey(hash))
                    h32map.Add(hash, entry);
            }

            foreach (ProjectFile.ResRecord record in records.OfType<ProjectFile.ResRecord>())
            {
                ResAssetEntry entry = App.AssetManager.GetResEntry(record.Name);
                Remember(entry, undo);
                AddLinksAndBundles(entry, record.Linked, record.Bundles);

                if (record.IsModified)
                {
                    entry.ModifiedEntry = new ModifiedAssetEntry
                    {
                        Sha1 = record.Sha1,
                        OriginalSize = record.OriginalSize,
                        ResMeta = record.ResMeta,
                        UserData = record.UserData
                    };

                    if (data[record] is KeptAssetData kept)
                        Lock(entry, kept, result);
                    else if (data[record] is ModifiedResource modified)
                        entry.ModifiedEntry.DataObject = modified;
                    else
                        entry.ModifiedEntry.Data = (byte[])data[record];
                    entry.OnModified();
                }

                int hash = Fnv1.HashString(entry.Name);
                if (!h32map.ContainsKey(hash))
                    h32map.Add(hash, entry);
            }

            foreach (ProjectFile.ChunkRecord record in records.OfType<ProjectFile.ChunkRecord>())
            {
                ChunkAssetEntry entry = App.AssetManager.GetChunkEntry(record.Id);
                bool isMissing = undo.Any(s => s.WasAdded && s.Entry == entry) && !addedChunks.Contains(record.Id);
                Remember(entry, undo);

                // a chunk the game doesn't have takes the bundles of the asset it belongs to, as when the project is opened
                if (isMissing && h32map.TryGetValue(record.H32, out AssetEntry owner))
                {
                    foreach (int bundleId in owner.Bundles)
                        entry.AddToBundle(bundleId);
                }

                AddLinksAndBundles(entry, null, record.Bundles);

                List<string> superBundles = new List<string>(record.SuperBundles);
                if (extraSuperBundles.TryGetValue(record.Id, out List<string> extra))
                    superBundles.AddRange(extra);
                foreach (string name in superBundles)
                {
                    int sbid = App.AssetManager.GetSuperBundleId(name);
                    if (sbid != -1 && !entry.AddedSuperBundles.Contains(sbid))
                        entry.AddedSuperBundles.Add(sbid);
                }

                if (record.IsModified)
                {
                    entry.ModifiedEntry = new ModifiedAssetEntry
                    {
                        Sha1 = record.Sha1,
                        LogicalOffset = record.LogicalOffset,
                        LogicalSize = record.LogicalSize,
                        RangeStart = record.RangeStart,
                        RangeEnd = record.RangeEnd,
                        FirstMip = record.FirstMip,
                        H32 = record.H32,
                        AddToChunkBundle = record.AddToChunkBundle,
                        UserData = record.UserData,
                        Data = (byte[])data[record]
                    };
                    entry.OnModified();
                }
                else if (!entry.HasModifiedData)
                {
                    entry.H32 = record.H32;
                    entry.FirstMip = record.FirstMip;
                }
            }

            foreach (LegacyRecord record in records.OfType<LegacyRecord>())
            {
                LegacyFileEntry entry = App.AssetManager.GetCustomAssetEntry<LegacyFileEntry>("legacy", record.Name);
                Remember(entry, undo);
                AddLinksAndBundles(entry, record.Linked, null);

                foreach (LegacyFileEntry.ChunkCollectorInstance inst in entry.CollectorInstances)
                {
                    inst.ModifiedEntry = new LegacyFileEntry.ChunkCollectorInstance
                    {
                        ChunkId = record.ChunkId,
                        Offset = record.Offset,
                        CompressedOffset = record.CompressedOffset,
                        CompressedSize = record.CompressedSize,
                        Size = record.Size
                    };
                }
            }
        }

        private void Lock(AssetEntry entry, KeptAssetData kept, Result result)
        {
            entry.Lock(kept);
            result.Locked.Add(string.Format("{0} in {1}: {2}. It is locked: you can't edit it, and it goes into your mod unchanged", entry.Name, DisplayName, kept.Reason));
        }

        private static void Remember(AssetEntry entry, List<Snapshot> undo)
        {
            if (undo.Any(s => s.Entry == entry))
                return;

            Snapshot snapshot = new Snapshot
            {
                Entry = entry,
                Modified = entry.ModifiedEntry,
                Bundles = new List<int>(entry.AddedBundles),
                Linked = new List<AssetEntry>(entry.LinkedAssets),
                Type = entry is EbxAssetEntry ? entry.Type : null
            };
            if (entry is ChunkAssetEntry chunk)
            {
                snapshot.SuperBundles = new List<int>(chunk.AddedSuperBundles);
                snapshot.H32 = chunk.H32;
                snapshot.FirstMip = chunk.FirstMip;
            }
            if (entry is LegacyFileEntry legacyEntry)
                snapshot.Instances = legacyEntry.CollectorInstances.Select(inst => inst.ModifiedEntry).ToList();
            undo.Add(snapshot);
        }

        private static void Undo(List<Snapshot> undo, List<BundleEntry> newBundles)
        {
            for (int i = undo.Count - 1; i >= 0; i--)
            {
                Snapshot snapshot = undo[i];
                AssetEntry entry = snapshot.Entry;

                if (snapshot.WasAdded)
                {
                    // RevertAsset takes an added entry out of the lists, once it counts as edited
                    entry.LinkedAssets.Clear();
                    entry.ModifiedEntry = entry.ModifiedEntry ?? new ModifiedAssetEntry();
                    App.AssetManager.RevertAsset(entry);
                    continue;
                }

                entry.ModifiedEntry = snapshot.Modified;
                entry.AddedBundles.Clear();
                entry.AddedBundles.AddRange(snapshot.Bundles);
                entry.LinkedAssets.Clear();
                entry.LinkedAssets.AddRange(snapshot.Linked);
                if (snapshot.Type != null)
                    entry.Type = snapshot.Type;

                if (entry is ChunkAssetEntry chunk)
                {
                    chunk.AddedSuperBundles.Clear();
                    chunk.AddedSuperBundles.AddRange(snapshot.SuperBundles);
                    chunk.H32 = snapshot.H32;
                    chunk.FirstMip = snapshot.FirstMip;
                }
                if (entry is LegacyFileEntry legacyEntry)
                {
                    for (int j = 0; j < legacyEntry.CollectorInstances.Count; j++)
                        legacyEntry.CollectorInstances[j].ModifiedEntry = snapshot.Instances[j];
                }
            }

            for (int i = newBundles.Count - 1; i >= 0; i--)
                App.AssetManager.RevertBundle(newBundles[i]);

            // [Editor fix] so an open text database shows the old texts again
            foreach (Snapshot snapshot in undo.Where(s => !s.WasAdded))
                snapshot.Entry.OnModified();
        }

        private static void AddLinksAndBundles(AssetEntry entry, List<ProjectFile.LinkedAsset> links, List<string> bundles)
        {
            if (links != null)
            {
                foreach (AssetEntry linked in FrostyProject.ResolveLinkedAssets(links))
                {
                    if (linked != entry && !entry.LinkedAssets.Contains(linked))
                        entry.LinkedAssets.Add(linked);
                }
            }
            if (bundles != null)
            {
                foreach (int bid in FrostyProject.ResolveBundles(bundles))
                {
                    if (!entry.AddedBundles.Contains(bid))
                        entry.AddedBundles.Add(bid);
                }
            }
        }

        // plugins load their own edits, so these come last and can't be taken back
        private void ApplyPluginEdits(Stream stream, Result result)
        {
            try
            {
                NativeReader reader = new FrostyProject.ProjectReader(stream) { Position = pluginOffset };
                for (int i = 0; i < pluginCount; i++)
                {
                    string type = reader.ReadNullTerminatedString();
                    long position = reader.Position;
                    foreach (string handlerType in App.PluginManager.CustomAssetHandlers)
                        App.PluginManager.GetCustomAssetHandler(handlerType).LoadFromProject(Project.Version, reader, type);

                    if (reader.Position == position)
                    {
                        result.Warnings.Add(string.Format("{0}: '{1}' edits made with a plugin this Editor does not have were left out", DisplayName, type));
                        return;
                    }
                }
            }
            catch (Exception e)
            {
                result.Warnings.Add(string.Format("{0}: the plugin edits could not all be imported: {1}", DisplayName, e.Message));
            }
        }
    }
}
