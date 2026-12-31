using Frosty.Core.IO;
using Frosty.Core.Mod;
using Frosty.Hash;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using FrostySdk.Resources;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

namespace Frosty.Core
{
    // [Editor fix] reads a .fbmod or .daimod into a project index, so its edits import like a project's
    public sealed partial class ProjectImport
    {
        public bool IsMod => modKind != null;
        public string ModTitle { get; private set; }
        public string ModAuthor { get; private set; }
        public string ModVersion { get; private set; }
        public string ModCategory { get; private set; }
        public string ModDescription { get; private set; }
        public string ModLink { get; private set; }

        // edits a project can't hold, with the reason; logged when the mod is read
        public List<string> LeftOut { get; } = new List<string>();

        private string modKind;
        private uint modVersion;
        private List<Func<byte[]>> modData;
        private Dictionary<string, List<Guid>> lod0OnlyHair = new Dictionary<string, List<Guid>>(StringComparer.OrdinalIgnoreCase);

        public static bool IsModFile(string path)
        {
            string ext = Path.GetExtension(path);
            return string.Equals(ext, ".fbmod", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".daimod", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasNoImportMarker(BaseModResource[] resources)
        {
            return resources.Any(r => r.Type == ModResourceType.Embedded && r.Name == FrostyMod.NoImportMarker);
        }

        public sealed class ImportOffException : IOException
        {
            public ImportOffException() : base("its creator turned off importing for this mod") { }
        }

        // lets File > Open refuse the mod before the open project is closed
        public static bool IsRefused(string path)
        {
            try
            {
                return OpenMod(path).Items.Count == 0;
            }
            catch (Exception)
            {
                return true;
            }
        }

        private sealed class ModContents
        {
            public ProjectFile File;
            public List<Func<byte[]>> Data = new List<Func<byte[]>>();
            public List<string> LeftOut = new List<string>();
            public string Kind;
            public uint Version;
            public string Title;
            public string Author;
            public string ModVersion = "";
            public string Category = "";
            public string Description = "";
            public string Link = "";

            // bundle names each record goes in, before the ones the game already has it in are taken out
            public Dictionary<object, List<string>> Bundles = new Dictionary<object, List<string>>();

            // hair meshes the mod changes only on LOD0, with their LOD chunks
            public Dictionary<string, List<Guid>> Lod0OnlyHair = new Dictionary<string, List<Guid>>(StringComparer.OrdinalIgnoreCase);

            public ProjectFile.Span Keep(Func<byte[]> load)
            {
                Data.Add(load);
                return new ProjectFile.Span { Offset = Data.Count };
            }

            public byte[] Load(ProjectFile.Span span) => Data[(int)span.Offset - 1]();
            public void Replace(ProjectFile.Span span, byte[] bytes) => Data[(int)span.Offset - 1] = () => bytes;
        }

        private static ProjectImport OpenMod(string path)
        {
            ModContents mod;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                mod = ReadMod(path, stream);

            ProjectImport import = new ProjectImport(path, mod.File) { modKind = mod.Kind, modVersion = mod.Version, ModTitle = mod.Title, ModAuthor = mod.Author,
                ModVersion = mod.ModVersion, ModCategory = mod.Category, ModDescription = mod.Description, ModLink = mod.Link };
            import.LeftOut.AddRange(mod.LeftOut);
            import.lod0OnlyHair = mod.Lod0OnlyHair;
            import.BuildItems();
            foreach (Item item in import.Items)
                item.CanFixHair = item.Status != ItemStatus.CantImport && item.Records.OfType<ProjectFile.ResRecord>().Any(r => import.HairInItem(item, r));
            return import;
        }

        // the icon and up to four screenshots, null where there is none
        public byte[][] ReadModImages()
        {
            if (modKind != ".fbmod")
                return new byte[0][];
            using (FrostyModReader reader = new FrostyModReader(new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read)))
            {
                if (!reader.IsValid)
                    return new byte[0][];
                reader.ReadModDetails();
                return reader.ReadResources().Take(5).Where(r => r.Type == ModResourceType.Embedded).Select(reader.GetResourceData).ToArray();
            }
        }

        // Throws InvalidDataException with a readable reason. Data is read from the stream when asked for.
        private static ModContents ReadMod(string path, Stream stream)
        {
            ModContents mod = new ModContents { File = ProjectFile.CreateEmpty(ProfilesLibrary.ProfileName) };
            if (string.Equals(Path.GetExtension(path), ".daimod", StringComparison.OrdinalIgnoreCase))
                ReadDaimod(stream, mod);
            else
                ReadFbmod(path, stream, mod);

            FinishMod(mod);
            return mod;
        }

        private static byte[] Decompress(byte[] data)
        {
            using (CasReader reader = new CasReader(new MemoryStream(data)))
                return reader.Read();
        }

        private static void ReadFbmod(string path, Stream stream, ModContents mod)
        {
            mod.Kind = ".fbmod";
            FrostyModReader reader = new FrostyModReader(stream);
            if (!reader.IsValid)
            {
                stream.Position = 0;
                byte[] magic = new byte[8];
                if (stream.Read(magic, 0, 8) != 8 || BitConverter.ToUInt64(magic, 0) != FrostyMod.Magic)
                {
                    if (ReadOldFbmod(path, stream, mod))
                        return;
                    throw new InvalidDataException("it is not a Frosty mod, or it is damaged");
                }
                if (reader.Version > FrostyMod.Version)
                    throw new InvalidDataException("it was made by a newer Frosty Editor");
                throw new InvalidDataException(string.Format("it is a {0} mod, and {1} is loaded", ProfilesLibrary.FindDisplayName(reader.ProfileName), ProfilesLibrary.DisplayName));
            }

            const string damaged = "the file is damaged or was not downloaded completely";
            if (reader.IsCutShort)
                throw new InvalidDataException(damaged);

            mod.Version = reader.Version;
            FrostyModDetails details = reader.ReadModDetails();
            mod.Title = details.Title;
            mod.Author = details.Author;
            mod.ModVersion = details.Version ?? "";
            mod.Category = details.Category ?? "";
            mod.Description = details.Description ?? "";
            mod.Link = details.Link ?? "";
            BaseModResource[] resources = reader.ReadResources();
            if (HasNoImportMarker(resources))
                throw new ImportOffException();
            if (!reader.HasAllData())
                throw new InvalidDataException(damaged);

            Dictionary<int, string> bundleNames = new Dictionary<int, string>();
            foreach (BundleEntry bundle in App.AssetManager.EnumerateBundles())
                bundleNames[Fnv1.HashString(bundle.Name.ToLower())] = bundle.Name;
            Dictionary<int, string> superBundleNames = new Dictionary<int, string>();
            foreach (SuperBundleEntry superBundle in App.AssetManager.EnumerateSuperBundles())
                superBundleNames[Fnv1a.HashString(superBundle.Name.ToLower())] = superBundle.Name;

            foreach (BundleResource resource in resources.OfType<BundleResource>())
            {
                BundleEntry bundle = new BundleEntry();
                resource.FillAssetEntry(bundle);
                if (!superBundleNames.TryGetValue(bundle.SuperBundleId, out string superBundle))
                {
                    mod.LeftOut.Add(string.Format("the new bundle {0}: its superbundle is not in the game", bundle.Name));
                    continue;
                }
                mod.File.AddedBundles.Add(new ProjectFile.AddedBundle { Name = bundle.Name, SuperBundle = superBundle, Type = (int)BundleType.SubLevel });
                bundleNames[Fnv1.HashString(bundle.Name.ToLower())] = bundle.Name;
            }

            int chunksBundle = Fnv1.HashString("chunks");
            List<string> Bundles(BaseModResource resource)
            {
                List<string> names = new List<string>();
                foreach (int hash in resource.AddedBundles)
                {
                    if (hash == chunksBundle)
                        continue;
                    if (bundleNames.TryGetValue(hash, out string name))
                        names.Add(name);
                    else
                        mod.LeftOut.Add(string.Format("{0}: a bundle it is added to is not in the game ({1:x8})", resource.Name, hash));
                }
                return names;
            }

            Func<byte[]> Loader(BaseModResource resource) => () => reader.GetResourceData(resource);

            Dictionary<string, bool> ebxAdded = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (EbxResource ebx in resources.OfType<EbxResource>())
                ebxAdded[ebx.Name] = ebx.IsAdded;

            // [Editor fix] Frosty 1.0.6 mods, ours for its games too, don't say which res are new (FrostyModWriter)
            bool IsNewRes(ResResource res)
            {
                if (res.IsAdded || !res.IsModified || res.HasHandler)
                    return res.IsAdded;
                // its ebx has the same name, or the start of it
                string owner = res.Name;
                while (owner != "" && !ebxAdded.ContainsKey(owner))
                    owner = owner.Substring(0, Math.Max(owner.LastIndexOfAny(new[] { '_', '/' }), 0));
                if (owner != "" && ebxAdded[owner])
                    return true;
                // an edit to a DLC that isn't installed
                if (mod.Version > 5 || (owner != "" && App.AssetManager.GetEbxEntry(owner) == null))
                    return false;
                return res.AddedBundles.Any(bundleNames.ContainsKey);
            }

            foreach (BaseModResource resource in resources)
            {
                switch (resource)
                {
                    case EbxResource ebx:
                    {
                        if (ebx.HasHandler)
                        {
                            mod.LeftOut.Add(string.Format("{0}: saved by a plugin in its own mod format", ebx.Name));
                            continue;
                        }

                        string name = App.AssetManager.GetEbxEntry(ebx.Name)?.Name ?? ebx.Name;
                        ProjectFile.EbxRecord record = new ProjectFile.EbxRecord { Name = name, IsModified = ebx.IsModified, UserData = ebx.UserData ?? "", Linked = new List<ProjectFile.LinkedAsset>() };
                        if (record.IsModified)
                        {
                            Func<byte[]> load = Loader(ebx);
                            record.Data = mod.Keep(load);
                            if (ebx.IsAdded && App.AssetManager.GetEbxEntry(name) == null)
                                mod.File.AddedEbxAssets.Add(new ProjectFile.AddedEbx { Name = name, Guid = ReadEbxGuid(Decompress(mod.Load(record.Data))) });
                        }
                        mod.File.Ebx.Add(record);
                        mod.Bundles[record] = Bundles(ebx);
                        break;
                    }

                    case ResResource res:
                    {
                        ResAssetEntry entry = new ResAssetEntry();
                        res.FillAssetEntry(entry);
                        string name = App.AssetManager.GetResEntry(res.Name)?.Name ?? res.Name;
                        ProjectFile.ResRecord record = new ProjectFile.ResRecord { Name = name, IsModified = res.IsModified, UserData = res.UserData ?? "", Linked = new List<ProjectFile.LinkedAsset>() };
                        if (record.IsModified)
                        {
                            record.ResMeta = entry.ResMeta;
                            record.OriginalSize = res.Size;
                            record.Data = mod.Keep(Loader(res));
                            if (res.HasHandler)
                            {
                                // the plugin's own edit list, read by the plugin when imported. [Fork] without the plugin it is kept as it is
                                string reason = null;
                                if (App.PluginManager?.GetCustomHandler((ResourceType)entry.ResType) == null)
                                {
                                    reason = "it was saved by a plugin that isn't loaded for this game";
                                }
                                else
                                {
                                    try
                                    {
                                        ModifiedResource.Read(mod.Load(record.Data));
                                    }
                                    catch (Exception)
                                    {
                                        reason = "it was saved by a plugin this Editor doesn't have";
                                    }
                                }
                                if (reason != null)
                                    record.Kept = new KeptAssetData { Size = res.Size, Handler = res.Handler, Reason = reason };
                                record.Sha1 = Sha1.Zero;
                            }
                            else
                            {
                                record.Sha1 = res.Sha1;
                            }
                        }
                        if (IsNewRes(res) && App.AssetManager.GetResEntry(name) == null)
                            mod.File.AddedResAssets.Add(new ProjectFile.AddedRes { Name = name, ResRid = entry.ResRid, ResType = entry.ResType, ResMeta = entry.ResMeta });
                        mod.File.Res.Add(record);
                        mod.Bundles[record] = Bundles(res);
                        break;
                    }

                    case ChunkResource chunk:
                    {
                        if (chunk.HasHandler)
                        {
                            mod.LeftOut.Add("legacy file edits: they can't be imported from a mod yet");
                            continue;
                        }

                        ChunkAssetEntry entry = new ChunkAssetEntry();
                        chunk.FillAssetEntry(entry);
                        ProjectFile.ChunkRecord record = new ProjectFile.ChunkRecord
                        {
                            Id = entry.Id,
                            IsModified = chunk.IsModified,
                            FirstMip = entry.FirstMip,
                            H32 = entry.H32,
                            UserData = chunk.UserData ?? ""
                        };
                        foreach (int superBundleId in entry.AddedSuperBundles)
                        {
                            string superBundle = App.AssetManager.GetSuperBundle(superBundleId)?.Name;
                            if (superBundle != null)
                                record.SuperBundles.Add(superBundle);
                        }
                        if (record.IsModified)
                        {
                            record.Sha1 = chunk.Sha1;
                            record.LogicalOffset = entry.LogicalOffset;
                            record.LogicalSize = entry.LogicalSize;
                            record.RangeStart = entry.RangeStart;
                            record.RangeEnd = entry.RangeEnd;
                            record.AddToChunkBundle = chunk.IsTocChunk;
                            record.Data = mod.Keep(Loader(chunk));
                        }
                        if (chunk.IsAdded && App.AssetManager.GetChunkEntry(entry.Id) == null)
                            mod.File.AddedChunks.Add(new ProjectFile.AddedChunk { Id = entry.Id, H32 = entry.H32 });
                        mod.File.Chunks.Add(record);
                        mod.Bundles[record] = Bundles(chunk);
                        break;
                    }

                    case FsFileResource fs:
                        mod.LeftOut.Add(string.Format("{0}: game files outside the bundles can't be imported", fs.Name));
                        break;
                }
            }
            ReuseGameTextureChunks(mod, null);
        }

        private static Guid ReadEbxGuid(byte[] data)
        {
            // [Fork] RIFF games read the shared type list through it, unless an ebx was already read this session
            using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystemManager))
                return reader.FileGuid;
        }

        // [Fork] an ebx this Editor can't read completely comes back as the mod's own bytes
        private static object ReadModEbx(byte[] data)
        {
            byte[] ebx = Decompress(data);
            using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(ebx), App.FileSystemManager))
            {
                string reason;
                try
                {
                    EbxAsset asset = reader.ReadAsset<EbxAsset>();
                    if (asset.IsValid && !asset.HasReadErrors)
                        return asset;
                    reason = asset.HasReadErrors ? "it can't be read completely (" + asset.ReadErrors[0].TrimEnd('.') + ")" : "it is damaged or in a format this Editor doesn't know";
                }
                catch (EbxMissingTypeException e)
                {
                    reason = e.Message;
                }
                catch (Exception e) when (!(e is OutOfMemoryException))
                {
                    reason = "it can't be read (" + e.Message.TrimEnd('.') + ")";
                }
                return new KeptAssetData { Data = data, Size = ebx.Length, Reason = reason.Replace("\r", "").Replace("\n", " "), Dependencies = reader.Dependencies };
            }
        }

        // .daimod files are DAI only: <resource> entries in the XML, data blocks after it
        private static void ReadDaimod(Stream stream, ModContents mod)
        {
            mod.Kind = ".daimod";
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
                throw new InvalidDataException(string.Format("it is a Dragon Age Inquisition mod, and {0} is loaded", ProfilesLibrary.DisplayName));

            NativeReader reader = new NativeReader(stream);

            // ReadNullTerminatedString never stops in a file that ends inside the text
            string ReadText()
            {
                StringBuilder text = new StringBuilder();
                while (reader.Position < stream.Length)
                {
                    char c = (char)reader.ReadByte();
                    if (c == 0)
                        return text.ToString();
                    text.Append(c);
                }
                throw new InvalidDataException("it is not a .daimod file, or it is damaged");
            }

            string xml, code;
            List<(long Offset, int Length)> blocks = new List<(long, int)>();
            try
            {
                if (stream.Length < 12 || reader.ReadSizedString(8) != "DAIMODV2")
                    throw new InvalidDataException("it is not a .daimod file, or it is damaged");
                reader.ReadInt();
                ReadText();
                xml = ReadText();
                code = ReadText();

                int count = reader.ReadInt();
                for (int i = 0; i < count; i++)
                {
                    int length = reader.ReadInt();
                    if (length < 0 || reader.Position + length > stream.Length)
                        throw new InvalidDataException("it is not a .daimod file, or it is damaged");
                    blocks.Add((reader.Position, length));
                    reader.Position += length;
                }
            }
            catch (EndOfStreamException e)
            {
                throw new InvalidDataException("it is not a .daimod file, or it is damaged", e);
            }

            if (code != "")
                throw new InvalidDataException("it has a configuration script (settings picked when it is installed). Mods with scripts can't be imported yet. Install it with the Mod Manager instead");

            XmlDocument doc = new XmlDocument();
            try
            {
                doc.LoadXml(xml);
            }
            catch (XmlException e)
            {
                throw new InvalidDataException("its file list could not be read: " + e.Message, e);
            }

            XmlElement root = doc["daimod"];
            XmlElement details = root?["details"];
            mod.Title = details?["name"]?.InnerText ?? "";
            mod.Author = details?["author"]?.InnerText ?? "";
            mod.ModVersion = details?["version"]?.InnerText ?? "";
            mod.Description = details?["description"]?.InnerText ?? "";
            mod.Version = 2;
            if (mod.Title == "Official Patch" && mod.Author == "Bioware")
                throw new InvalidDataException("it is DAI Mod Manager's copy of the official game patch, not a mod");

            XmlElement resourcesElem = root?["resources"];
            if (resourcesElem == null)
                throw new InvalidDataException("it has no file list");

            // entry ids in <bundles> count the <resource> elements
            Dictionary<int, List<string>> bundleMap = new Dictionary<int, List<string>>();
            foreach (XmlElement bundle in root["bundles"]?.ChildNodes.OfType<XmlElement>() ?? Enumerable.Empty<XmlElement>())
            {
                string bundleName = bundle.GetAttribute("name");
                foreach (XmlElement entry in bundle["entries"]?.ChildNodes.OfType<XmlElement>() ?? Enumerable.Empty<XmlElement>())
                {
                    if (!int.TryParse(entry.GetAttribute("id"), out int id))
                        continue;
                    if (!bundleMap.TryGetValue(id, out List<string> list))
                        bundleMap.Add(id, list = new List<string>());
                    list.Add(bundleName);
                }
            }

            Func<byte[]> Block(int index) => () =>
            {
                reader.Position = blocks[index].Offset;
                return reader.ReadBytes(blocks[index].Length);
            };

            HashSet<Guid> removedChunks = new HashSet<Guid>();
            int numRemoved = 0, numDelta = 0;
            int elementIndex = -1;
            foreach (XmlElement elem in resourcesElem.ChildNodes.OfType<XmlElement>())
            {
                elementIndex++;
                string type = elem.GetAttribute("type");
                string action = elem.GetAttribute("action");
                string name = elem.GetAttribute("name");
                if (!bundleMap.TryGetValue(elementIndex, out List<string> bundles))
                    bundles = new List<string>();

                Guid chunkId = Guid.Empty;
                if (type != "ebx" && type != "res")
                {
                    byte[] id = HexToBytes(name);
                    if (id == null || id.Length != 16)
                    {
                        mod.LeftOut.Add("a chunk with a damaged id: " + name);
                        continue;
                    }
                    chunkId = new Guid(id);
                }

                if (action == "remove")
                {
                    // a texture swap removes the game's chunk; the rest can't be held in a project
                    if (chunkId != Guid.Empty)
                        removedChunks.Add(chunkId);
                    else
                        numRemoved++;
                    continue;
                }
                if (elem.GetAttribute("patch") == "2")
                {
                    numDelta++;
                    continue;
                }
                if (!int.TryParse(elem.GetAttribute("resourceId"), out int block) || block < 0 || block >= blocks.Count)
                {
                    mod.LeftOut.Add(string.Format("{0}: its data is not in the file", name));
                    continue;
                }

                Func<byte[]> load = Block(block);
                long.TryParse(elem.GetAttribute("originalSize"), out long originalSize);

                if (type == "ebx")
                {
                    EbxAssetEntry existing = App.AssetManager.GetEbxEntry(name);
                    name = existing?.Name ?? name;
                    ProjectFile.EbxRecord record = new ProjectFile.EbxRecord { Name = name, IsModified = true, Linked = new List<ProjectFile.LinkedAsset>() };
                    record.Data = mod.Keep(load);
                    if (existing == null)
                        mod.File.AddedEbxAssets.Add(new ProjectFile.AddedEbx { Name = name, Guid = ReadEbxGuid(Decompress(mod.Load(record.Data))) });
                    mod.File.Ebx.Add(record);
                    mod.Bundles[record] = bundles;
                }
                else if (type == "res")
                {
                    ResAssetEntry existing = App.AssetManager.GetResEntry(name);
                    name = existing?.Name ?? name;
                    byte[] meta = HexToBytes(elem.GetAttribute("meta")) ?? new byte[0];
                    ProjectFile.ResRecord record = new ProjectFile.ResRecord { Name = name, IsModified = true, ResMeta = meta, Linked = new List<ProjectFile.LinkedAsset>() };
                    byte[] data = load();
                    record.Sha1 = Utils.GenerateSha1(data);
                    record.OriginalSize = originalSize > 0 ? originalSize : Decompress(data).Length;
                    record.Data = mod.Keep(load);
                    if (existing == null)
                    {
                        if (!uint.TryParse(elem.GetAttribute("resType"), out uint resType) || !long.TryParse(elem.GetAttribute("resRid"), out long resRid))
                        {
                            mod.LeftOut.Add(string.Format("{0}: its res details are damaged", name));
                            continue;
                        }
                        mod.File.AddedResAssets.Add(new ProjectFile.AddedRes { Name = name, ResRid = (ulong)resRid, ResType = resType, ResMeta = meta });
                    }
                    mod.File.Res.Add(record);
                    mod.Bundles[record] = bundles;
                }
                else
                {
                    uint.TryParse(elem.GetAttribute("logicalOffset"), out uint logicalOffset);
                    uint.TryParse(elem.GetAttribute("logicalSize"), out uint logicalSize);
                    uint.TryParse(elem.GetAttribute("rangeStart"), out uint rangeStart);
                    uint.TryParse(elem.GetAttribute("rangeEnd"), out uint rangeEnd);
                    int.TryParse(elem.GetAttribute("chunkH32"), out int h32);

                    ProjectFile.ChunkRecord record = new ProjectFile.ChunkRecord
                    {
                        Id = chunkId,
                        IsModified = true,
                        Sha1 = Utils.GenerateSha1(load()),
                        LogicalOffset = logicalOffset,
                        LogicalSize = logicalSize,
                        RangeStart = rangeStart,
                        RangeEnd = rangeEnd,
                        FirstMip = ParseFirstMip(elem.GetAttribute("meta")),
                        H32 = h32,
                        AddToChunkBundle = true,
                        Data = mod.Keep(load)
                    };
                    if (App.AssetManager.GetChunkEntry(chunkId) == null)
                        mod.File.AddedChunks.Add(new ProjectFile.AddedChunk { Id = chunkId, H32 = h32 });
                    mod.File.Chunks.Add(record);
                    mod.Bundles[record] = bundles;
                }
            }

            ReuseGameTextureChunks(mod, removedChunks);
            ReuseGameMeshChunks(mod, removedChunks);

            NoteRemovals(mod, numRemoved, removedChunks);
            if (numDelta > 0)
                mod.LeftOut.Add(string.Format("{0} file{1} stored as changes to the game's own copy (a patch delta), which can't be read", numDelta, numDelta == 1 ? "" : "s"));
        }

        private static void NoteRemovals(ModContents mod, int numRemoved, HashSet<Guid> removedChunks)
        {
            if (numRemoved > 0)
                mod.LeftOut.Add(string.Format("{0} asset{1} the mod removes from bundles: a project can't remove assets", numRemoved, numRemoved == 1 ? "" : "s"));
            if (removedChunks.Count > 0)
                mod.LeftOut.Add(string.Format("{0} game chunk{1} the mod removes (usually old mesh data): they stay in the game. If a model looks wrong in game, install the mod with the Mod Manager instead", removedChunks.Count, removedChunks.Count == 1 ? "" : "s"));
        }

        private static byte[] HexToBytes(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length % 2 != 0)
                return null;
            byte[] bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                if (!byte.TryParse(hex.Substring(i * 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out bytes[i]))
                    return null;
            }
            return bytes;
        }

        // chunk meta is a DbObject fragment holding firstMip, as the Mod Manager reads it
        private static int ParseFirstMip(string metaHex)
        {
            byte[] meta = HexToBytes(metaHex);
            if (meta == null || meta.Length < 2)
                return -1;

            byte[] key = Encoding.ASCII.GetBytes("firstMip\0");
            int pos = -1;
            for (int i = 0; i + key.Length + 4 <= meta.Length && pos < 0; i++)
            {
                if (key.Select((b, k) => meta[i + k] == b).All(m => m))
                    pos = i + key.Length;
            }
            if (pos < 0)
            {
                if (meta.Length < 14)
                    return -1;
                pos = 10;
            }

            int le = meta[pos] | (meta[pos + 1] << 8) | (meta[pos + 2] << 16) | (meta[pos + 3] << 24);
            if (le >= 0 && le < 16)
                return le;
            int be = (meta[pos] << 24) | (meta[pos + 1] << 16) | (meta[pos + 2] << 8) | meta[pos + 3];
            return be >= 0 && be < 16 ? be : -1;
        }

        // [DAI fix] a replaced texture on a new chunk goes back on the game's chunk, as the Mod Manager does for converted .daimods.
        // removedChunks: for a .daimod, the game chunks it removes (only those are swapped back); null for a .fbmod
        private static void ReuseGameTextureChunks(ModContents mod, HashSet<Guid> removedChunks)
        {
            if (!DaiTextureChunks.IsDai)
                return;

            foreach (ProjectFile.ResRecord res in mod.File.Res.Where(r => r.IsModified && r.Sha1 != Sha1.Zero).ToList())
            {
                ResAssetEntry gameRes = App.AssetManager.GetResEntry(res.Name);
                if (gameRes == null || gameRes.ResType != (uint)ResourceType.DxTexture)
                    continue;

                byte[] header;
                try
                {
                    header = Decompress(mod.Load(res.Data));
                }
                catch (Exception)
                {
                    continue;
                }
                if (header == null || header.Length < 44)
                    continue;

                Guid modId = DaiTextureChunks.ReadChunkId(header);
                Guid gameId = DaiTextureChunks.GameChunkId(gameRes);
                ProjectFile.ChunkRecord chunk = mod.File.Chunks.FirstOrDefault(c => c.Id == modId && c.IsModified);
                if (modId == gameId || gameId == Guid.Empty || chunk == null || App.AssetManager.GetChunkEntry(gameId) == null || App.AssetManager.GetChunkEntry(modId) != null
                    || mod.File.Chunks.Any(c => c.Id == gameId) || (removedChunks != null && !removedChunks.Contains(gameId)))
                    continue;

                DaiTextureChunks.WriteChunkId(header, gameId);
                byte[] data = Utils.CompressFile(header);
                mod.Replace(res.Data, data);
                res.Sha1 = Utils.GenerateSha1(data);

                chunk.Id = gameId;
                mod.File.AddedChunks.RemoveAll(a => a.Id == modId);
                removedChunks?.Remove(gameId);
            }
        }

        // [DAI fix] a .daimod's new mesh chunks never reach the DLC bundles holding the mesh (Black Emporium freeze); each LOD goes back on the game's chunk, as the Editor's own mesh import writes it
        private static void ReuseGameMeshChunks(ModContents mod, HashSet<Guid> removedChunks)
        {
            if (!DaiTextureChunks.IsDai)
                return;

            List<Tuple<ProjectFile.ResRecord, ResAssetEntry, byte[], Guid[], long[]>> meshes = new List<Tuple<ProjectFile.ResRecord, ResAssetEntry, byte[], Guid[], long[]>>();
            Dictionary<Guid, int> uses = new Dictionary<Guid, int>();
            foreach (ProjectFile.ResRecord res in mod.File.Res.Where(r => r.IsModified && r.Sha1 != Sha1.Zero))
            {
                ResAssetEntry gameRes = App.AssetManager.GetResEntry(res.Name);
                if (gameRes == null || gameRes.ResType != (uint)ResourceType.MeshSet)
                    continue;

                try
                {
                    byte[] mesh = Decompress(mod.Load(res.Data));
                    Guid[] ids = ReadMeshChunkIds(mesh, out long[] lods);
                    foreach (Guid id in ids.Where(i => i != Guid.Empty).Distinct())
                        uses[id] = uses.TryGetValue(id, out int count) ? count + 1 : 1;
                    meshes.Add(Tuple.Create(res, gameRes, mesh, ids, lods));
                }
                catch (Exception)
                {
                }
            }

            HashSet<Guid> taken = new HashSet<Guid>();
            foreach (Tuple<ProjectFile.ResRecord, ResAssetEntry, byte[], Guid[], long[]> item in meshes)
            {
                ProjectFile.ResRecord res = item.Item1;
                ResAssetEntry gameRes = item.Item2;
                byte[] mesh = item.Item3;
                Guid[] modIds = item.Item4;
                long[] modLods = item.Item5;

                Guid[] gameIds;
                try
                {
                    using (Stream stream = App.AssetManager.GetOriginalAsset(gameRes))
                    {
                        if (stream == null)
                            continue;
                        using (NativeReader reader = new NativeReader(stream))
                            gameIds = ReadMeshChunkIds(reader.ReadToEnd(), out _);
                    }
                }
                catch (Exception)
                {
                    continue;
                }

                // every LOD on a new chunk has to move, or the mesh stays as the mod has it
                List<int> moves = new List<int>();
                HashSet<Guid> seen = new HashSet<Guid>();
                bool canMove = true;
                for (int i = 0; i < modIds.Length && canMove; i++)
                {
                    Guid modId = modIds[i], gameId = gameIds[i];
                    if (modId == gameId)
                    {
                        canMove = modId == Guid.Empty || seen.Add(modId);
                        continue;
                    }
                    if (modId == Guid.Empty || gameId == Guid.Empty || !seen.Add(modId) || !seen.Add(gameId) || uses[modId] != 1 || taken.Contains(gameId)
                        || mod.File.Chunks.Count(c => c.Id == modId && c.IsModified) != 1 || App.AssetManager.GetChunkEntry(gameId) == null
                        || App.AssetManager.GetChunkEntry(modId) != null || mod.File.Chunks.Any(c => c.Id == gameId))
                        canMove = false;
                    else
                        moves.Add(i);
                }
                if (!canMove || moves.Count == 0)
                    continue;

                foreach (int i in moves)
                {
                    Guid modId = modIds[i], gameId = gameIds[i];
                    Array.Copy(gameId.ToByteArray(), 0, mesh, modLods[i] + 88, 16);

                    ProjectFile.ChunkRecord chunk = mod.File.Chunks.First(c => c.Id == modId && c.IsModified);
                    chunk.Id = gameId;
                    mod.File.AddedChunks.RemoveAll(a => a.Id == modId);
                    removedChunks.Remove(gameId);
                    taken.Add(gameId);

                    // the chunk follows the game's layout; only bundles the mod adds the mesh itself to keep it
                    if (mod.Bundles.TryGetValue(chunk, out List<string> bundles))
                        mod.Bundles[chunk] = bundles.Where(b => !gameRes.Bundles.Contains(App.AssetManager.GetBundleId(b))).ToList();
                }

                byte[] data = Utils.CompressFile(mesh);
                mod.Replace(res.Data, data);
                res.Sha1 = Utils.GenerateSha1(data);
            }
        }

        // [DAI fix] most hair mods only replace LOD0, so the game's hair shows below Mesh Quality Ultra; the import list offers to copy LOD0 into the other LODs
        private static void FindLod0OnlyHair(ModContents mod)
        {
            if (!DaiTextureChunks.IsDai)
                return;

            List<ProjectFile.ResRecord> hair = mod.File.Res.Where(r => r.IsModified && r.Sha1 != Sha1.Zero && r.ResMeta != null && DaiHairLods.IsHairMesh(r.Name)).ToList();
            if (hair.Count == 0)
                return;

            // a chunk another mesh of the mod also uses can't take this mesh's LOD0
            Dictionary<Guid, int> uses = new Dictionary<Guid, int>();
            Dictionary<ProjectFile.ResRecord, byte[]> meshes = new Dictionary<ProjectFile.ResRecord, byte[]>();
            foreach (ProjectFile.ResRecord res in mod.File.Res.Where(r => r.IsModified && r.Sha1 != Sha1.Zero))
            {
                ResAssetEntry gameRes = App.AssetManager.GetResEntry(res.Name);
                if (gameRes == null || gameRes.ResType != (uint)ResourceType.MeshSet)
                    continue;
                try
                {
                    byte[] mesh = Decompress(mod.Load(res.Data));
                    foreach (Guid id in ReadMeshChunkIds(mesh, out _).Where(i => i != Guid.Empty).Distinct())
                        uses[id] = uses.TryGetValue(id, out int count) ? count + 1 : 1;
                    meshes[res] = mesh;
                }
                catch (Exception)
                {
                }
            }

            foreach (ProjectFile.ResRecord res in hair)
            {
                ResAssetEntry gameRes = App.AssetManager.GetResEntry(res.Name);
                if (!meshes.TryGetValue(res, out byte[] mesh) || gameRes.ResMeta == null)
                    continue;

                try
                {
                    byte[] game;
                    using (Stream stream = App.AssetManager.GetOriginalAsset(gameRes))
                    {
                        if (stream == null)
                            continue;
                        using (NativeReader reader = new NativeReader(stream))
                            game = reader.ReadToEnd();
                    }
                    if (!DaiHairLods.OnlyLod0Changed(mesh, res.ResMeta, game, gameRes.ResMeta))
                        continue;

                    DaiHairLods.Fix fix = DaiHairLods.CopyLod0(mesh, res.ResMeta);
                    if (fix == null)
                        continue;

                    // only whole chunks the mod ships, used by this mesh alone, as the Mod Manager does
                    List<Guid> chunks = new List<Guid> { fix.Lod0Chunk };
                    chunks.AddRange(fix.LodChunks);
                    if (chunks.Distinct().Count() == chunks.Count && chunks.All(id => uses.TryGetValue(id, out int count) && count == 1
                        && mod.File.Chunks.Count(c => c.Id == id) == 1 && mod.File.Chunks.Any(c => c.Id == id && c.IsModified && c.LogicalOffset == 0 && c.RangeStart == 0)))
                        mod.Lod0OnlyHair[res.Name] = chunks;
                }
                catch (Exception)
                {
                }
            }
        }

        // the hair res and all its LOD chunks are in this row, so they import together
        private bool HairInItem(Item item, ProjectFile.ResRecord res)
        {
            return lod0OnlyHair.TryGetValue(res.Name, out List<Guid> chunks) && item.Records.Contains(res)
                && chunks.All(id => item.Records.OfType<ProjectFile.ChunkRecord>().Any(c => c.Id == id && c.IsModified));
        }

        // [DAI fix] copies LOD0 of the hair rows ticked for it into every LOD, after the edits are merged
        private void FixHairLods(List<Item> items, List<Snapshot> undo, Result result)
        {
            int count = 0;
            foreach (ProjectFile.ResRecord record in items.Where(i => i.FixHair && i.CanFixHair)
                .SelectMany(i => i.Records.OfType<ProjectFile.ResRecord>().Where(r => HairInItem(i, r))).Distinct().ToList())
            {
                ResAssetEntry res = App.AssetManager.GetResEntry(record.Name);
                ModifiedAssetEntry resEdit = res?.ModifiedEntry;
                DaiHairLods.Fix fix = null;
                try
                {
                    if (resEdit?.Data != null && resEdit.ResMeta != null)
                        fix = DaiHairLods.CopyLod0(Decompress(resEdit.Data), resEdit.ResMeta);
                }
                catch (Exception)
                {
                }

                ModifiedAssetEntry lod0 = fix == null ? null : App.AssetManager.GetChunkEntry(fix.Lod0Chunk)?.ModifiedEntry;
                if (lod0?.Data == null || !fix.LodChunks.Prepend(fix.Lod0Chunk).SequenceEqual(lod0OnlyHair[record.Name]) || fix.LodChunks.Any(id => App.AssetManager.GetChunkEntry(id) == null))
                {
                    result.Warnings.Add(string.Format("{0}: LOD0 could not be copied into the other LODs, so it still only shows on Mesh Quality Ultra", record.Name));
                    continue;
                }

                foreach (Guid id in fix.LodChunks)
                {
                    ChunkAssetEntry chunk = App.AssetManager.GetChunkEntry(id);
                    Remember(chunk, undo);
                    ModifiedAssetEntry old = chunk.ModifiedEntry;
                    chunk.ModifiedEntry = new ModifiedAssetEntry
                    {
                        Sha1 = lod0.Sha1,
                        Data = lod0.Data,
                        OriginalSize = lod0.OriginalSize,
                        LogicalOffset = lod0.LogicalOffset,
                        LogicalSize = lod0.LogicalSize,
                        RangeStart = lod0.RangeStart,
                        RangeEnd = lod0.RangeEnd,
                        FirstMip = old?.FirstMip ?? chunk.FirstMip,
                        H32 = old?.H32 ?? chunk.H32,
                        AddToChunkBundle = old?.AddToChunkBundle ?? true,
                        UserData = old?.UserData ?? ""
                    };
                    res.LinkAsset(chunk);
                    chunk.OnModified();
                }

                byte[] data = Utils.CompressFile(fix.Res, resType: (ResourceType)res.ResType);
                res.ModifiedEntry = new ModifiedAssetEntry
                {
                    Sha1 = Utils.GenerateSha1(data),
                    Data = data,
                    OriginalSize = fix.Res.Length,
                    ResMeta = fix.Meta,
                    UserData = resEdit.UserData
                };
                res.OnModified();
                count++;
            }

            if (count > 0)
                App.Logger.Log("Copied LOD0 into every LOD of {0} hair mesh{1}, so {2} on every Mesh Quality setting.", count, count == 1 ? "" : "es", count == 1 ? "it shows" : "they show");
        }

        // DAI mesh: six LOD offsets at 32, each LOD's chunk id at 88. Empty where there is no LOD
        private static Guid[] ReadMeshChunkIds(byte[] mesh, out long[] lods)
        {
            Guid[] ids = new Guid[6];
            lods = new long[6];
            if (mesh == null || mesh.Length < 80)
                return ids;

            for (int i = 0; i < 6; i++)
            {
                long lod = BitConverter.ToInt64(mesh, 32 + i * 8);
                if (lod <= 0 || lod > mesh.Length - 104)
                    continue;

                byte[] id = new byte[16];
                Array.Copy(mesh, lod + 88, id, 0, 16);
                ids[i] = new Guid(id);
                lods[i] = lod;
            }
            return ids;
        }

        // links rows together (res to its ebx, chunks to their owner by name hash), and keeps only bundles the game doesn't have the asset in
        private static void FinishMod(ModContents mod)
        {
            FindLod0OnlyHair(mod);

            Dictionary<string, ProjectFile.EbxRecord> ebxByName = mod.File.Ebx.ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
            foreach (ProjectFile.ResRecord res in mod.File.Res)
            {
                // res names are the ebx name, or the ebx name and a suffix such as _mesh
                string owner = res.Name;
                while (owner != null && !ebxByName.ContainsKey(owner) && App.AssetManager.GetEbxEntry(owner) == null)
                {
                    int cut = owner.LastIndexOf('_');
                    owner = cut > 0 ? owner.Substring(0, cut) : null;
                }
                if (owner == null)
                    continue;
                if (!ebxByName.TryGetValue(owner, out ProjectFile.EbxRecord ebx))
                {
                    // the mod doesn't edit the ebx: link through the game's so the edit shows under it
                    ebx = new ProjectFile.EbxRecord { Name = App.AssetManager.GetEbxEntry(owner).Name, UserData = "", Linked = new List<ProjectFile.LinkedAsset>(), Bundles = new List<string>() };
                    mod.File.Ebx.Add(ebx);
                    ebxByName[owner] = ebx;
                }
                ebx.Linked.Add(new ProjectFile.LinkedAsset { Type = "res", Name = res.Name });
            }

            Dictionary<int, List<ProjectFile.LinkedAsset>> owners = new Dictionary<int, List<ProjectFile.LinkedAsset>>();
            foreach (ProjectFile.EbxRecord ebx in mod.File.Ebx)
                owners[Fnv1.HashString(ebx.Name.ToLower())] = ebx.Linked;
            foreach (ProjectFile.ResRecord res in mod.File.Res)
                owners[Fnv1.HashString(res.Name.ToLower())] = res.Linked;

            foreach (ProjectFile.ChunkRecord chunk in mod.File.Chunks)
            {
                if (chunk.H32 != 0 && owners.TryGetValue(chunk.H32, out List<ProjectFile.LinkedAsset> links))
                    links.Add(new ProjectFile.LinkedAsset { Type = "chunk", Id = chunk.Id });
            }

            foreach (KeyValuePair<object, List<string>> pair in mod.Bundles)
            {
                AssetEntry entry = null;
                List<string> target = null;
                switch (pair.Key)
                {
                    case ProjectFile.EbxRecord ebx: entry = App.AssetManager.GetEbxEntry(ebx.Name); target = ebx.Bundles; break;
                    case ProjectFile.ResRecord res: entry = App.AssetManager.GetResEntry(res.Name); target = res.Bundles; break;
                    case ProjectFile.ChunkRecord chunk: entry = App.AssetManager.GetChunkEntry(chunk.Id); target = chunk.Bundles; break;
                }

                foreach (string name in pair.Value.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    int bundleId = App.AssetManager.GetBundleId(name);
                    bool isNewBundle = mod.File.AddedBundles.Any(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (bundleId == -1 && !isNewBundle)
                    {
                        mod.LeftOut.Add(string.Format("{0}: the bundle {1} is not in the game", RecordName(pair.Key), name));
                        continue;
                    }
                    if (entry == null || bundleId == -1 || !entry.Bundles.Contains(bundleId))
                        target.Add(name);
                }
            }
        }
    }
}
