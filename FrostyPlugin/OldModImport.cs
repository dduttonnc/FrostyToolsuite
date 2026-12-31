using Frosty.Core.IO;
using Frosty.Hash;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Frosty.Core
{
    // [Editor fix] the old mod format (FBMOD to FBMODV3): a DbObject .fbmod with its data in <name>_01.archive
    public sealed partial class ProjectImport
    {
        private const string ConvertedPrefix = "(Converted from .daimod)";

        // false when the file isn't an old-format mod
        private static bool ReadOldFbmod(string path, Stream stream, ModContents mod)
        {
            DbObject root;
            string magic;
            try
            {
                // an unnamed DbObject
                stream.Position = 0;
                if (stream.ReadByte() != 0x82)
                    return false;

                // DbReader never ends on a damaged file unless it runs into zeros
                MemoryStream padded = new MemoryStream();
                stream.Position = 0;
                stream.CopyTo(padded);
                padded.Write(new byte[32], 0, 32);

                DbReader reader = new DbReader(padded, null) { Position = 1 };
                long end = reader.Read7BitEncodedLong() + reader.Position;
                if (end > stream.Length)
                    return false;
                reader.Position = 0;
                root = reader.ReadDbObject();
                if (reader.Position != end)
                    return false;
                magic = root.GetValue<string>("magic", "");
            }
            catch (Exception)
            {
                return false;
            }
            if (!magic.StartsWith("FBMOD", StringComparison.Ordinal))
                return false;

            string profile = root.GetValue<string>("gameProfile", "");
            if (!string.Equals(profile, ProfilesLibrary.ProfileName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(string.Format("it is a {0} mod, and {1} is loaded", ProfilesLibrary.FindDisplayName(profile), ProfilesLibrary.DisplayName));

            uint.TryParse(magic.Substring(5).TrimStart('V'), out mod.Version);
            mod.Title = root.GetValue<string>("title", "");
            mod.Author = root.GetValue<string>("author", "");
            mod.Category = root.GetValue<string>("category", "");
            mod.ModVersion = root.GetValue<string>("version", "");
            mod.Description = root.GetValue<string>("description", "");
            if (mod.Description.StartsWith(ConvertedPrefix, StringComparison.Ordinal))
            {
                if (mod.Title == "Official Patch" && mod.Author == "Bioware")
                    throw new InvalidDataException("it is DAI Mod Manager's copy of the official game patch, not a mod");

                // the Mod Manager's own lines end at the first blank one
                int end = mod.Description.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                mod.Description = end < 0 ? "" : mod.Description.Substring(end).Trim();
            }

            DbObject resourceList = root.GetValue<DbObject>("resources");
            DbObject actions = root.GetValue<DbObject>("actions");
            if (resourceList == null || actions == null)
                throw new InvalidDataException("it is damaged: part of its file list is missing");
            List<DbObject> resources = new List<DbObject>();
            foreach (DbObject resource in resourceList)
                resources.Add(resource);

            string ArchivePath(DbObject resource) => Path.Combine(Path.GetDirectoryName(path), string.Format("{0}_{1:D2}.archive", Path.GetFileNameWithoutExtension(path), resource.GetValue<int>("archiveIndex")));
            foreach (IGrouping<string, DbObject> archive in resources.Where(r => r.HasValue("archiveIndex")).GroupBy(ArchivePath))
            {
                FileInfo file = new FileInfo(archive.Key);
                if (!file.Exists)
                    throw new InvalidDataException(string.Format("its data file {0} is missing. It has to be in the same folder as the .fbmod", file.Name));
                if (archive.Any(r => r.GetValue<long>("archiveOffset") < 0 || r.GetValue<long>("compressedSize") < 0 || r.GetValue<long>("archiveOffset") + r.GetValue<long>("compressedSize") > file.Length))
                    throw new InvalidDataException(string.Format("its data file {0} is damaged or belongs to another version of the mod", file.Name));
            }

            Func<byte[]> Loader(DbObject resource)
            {
                string archive = ArchivePath(resource);
                long offset = resource.GetValue<long>("archiveOffset");
                long size = resource.GetValue<long>("compressedSize");
                return () =>
                {
                    using (NativeReader reader = new NativeReader(new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read)))
                    {
                        reader.Position = offset;
                        return reader.ReadBytes((int)size);
                    }
                };
            }

            // old mods write bundle names in lower case
            Dictionary<string, string> bundleNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (BundleEntry bundle in App.AssetManager.EnumerateBundles())
                bundleNames[bundle.Name] = bundle.Name;
            HashSet<string> newBundles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DbObject resource in resources.Where(r => r.GetValue<string>("type") == "bundle"))
            {
                string name = resource.GetValue<string>("name", "");
                newBundles.Add(name);
                if (!bundleNames.ContainsKey(name))
                    bundleNames[name] = name;
            }

            // actions say what happens to each resource in each bundle. "chunks" stands for the game's chunk list
            List<string>[] bundles = resources.Select(r => new List<string>()).ToArray();
            bool[] added = new bool[resources.Count], used = new bool[resources.Count], removed = new bool[resources.Count], replaced = new bool[resources.Count];
            foreach (DbObject action in actions)
            {
                int id = action.GetValue<int>("resourceId", -1);
                if (id < 0 || id >= resources.Count)
                    continue;

                string type = action.GetValue<string>("type");
                if (type == "remove")
                {
                    removed[id] = true;
                    continue;
                }
                used[id] = true;

                string name = action.GetValue<string>("bundle", "");
                if (string.Equals(name, "chunks", StringComparison.OrdinalIgnoreCase))
                    continue;

                // a modify does nothing in a game bundle that doesn't have the asset
                if (type == "add" || newBundles.Contains(name))
                    bundles[id].Add(bundleNames.TryGetValue(name, out string gameName) ? gameName : name);
                added[id] |= type == "add";
            }

            // the last copy of an asset wins, as when the mod is applied
            Dictionary<string, int> last = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < resources.Count; i++)
            {
                if (resources[i].GetValue<bool>("isRemoval", false))
                    continue;
                string key = resources[i].GetValue<string>("type") + ":" + resources[i].GetValue<string>("name");
                if (last.TryGetValue(key, out int earlier))
                {
                    bundles[i].AddRange(bundles[earlier]);
                    added[i] |= added[earlier];
                    used[i] |= used[earlier];
                    removed[i] |= removed[earlier];
                    replaced[earlier] = true;
                }
                last[key] = i;
            }

            HashSet<Guid> removedChunks = new HashSet<Guid>();
            List<ProjectFile.ResRecord> textures = new List<ProjectFile.ResRecord>();
            int numRemoved = 0;
            for (int i = 0; i < resources.Count; i++)
            {
                DbObject resource = resources[i];
                string type = resource.GetValue<string>("type");
                string name = resource.GetValue<string>("name", "");
                if (type == "embedded" || replaced[i])
                    continue;

                if (removed[i])
                {
                    if (type == "chunk" && Guid.TryParse(name, out Guid removedId))
                        removedChunks.Add(removedId);
                    else
                        numRemoved++;
                }
                if (resource.GetValue<bool>("isRemoval", false) || (removed[i] && !used[i]))
                    continue;

                if (type == "bundle")
                {
                    int superBundle = App.AssetManager.GetSuperBundleId(resource.GetValue<string>("sb", ""));
                    if (superBundle == -1)
                        mod.LeftOut.Add(string.Format("the new bundle {0}: its superbundle is not in the game", name));
                    else
                        mod.File.AddedBundles.Add(new ProjectFile.AddedBundle { Name = name, SuperBundle = App.AssetManager.GetSuperBundle(superBundle).Name, Type = (int)BundleType.SubLevel });
                    continue;
                }
                if (type != "ebx" && type != "res" && type != "chunk")
                {
                    mod.LeftOut.Add(string.Format("{0}: '{1}' edits can't be imported", name, type));
                    continue;
                }
                if (!resource.HasValue("archiveIndex"))
                {
                    mod.LeftOut.Add(string.Format("{0}: its data is in a game file, not in the mod", name));
                    continue;
                }

                Func<byte[]> load = Loader(resource);
                if (type == "ebx")
                {
                    EbxAssetEntry existing = App.AssetManager.GetEbxEntry(name);
                    ProjectFile.EbxRecord record = new ProjectFile.EbxRecord { Name = existing?.Name ?? name, IsModified = true, UserData = "", Linked = new List<ProjectFile.LinkedAsset>() };
                    record.Data = mod.Keep(load);
                    if (existing == null && added[i])
                        mod.File.AddedEbxAssets.Add(new ProjectFile.AddedEbx { Name = name, Guid = ReadEbxGuid(Decompress(mod.Load(record.Data))) });
                    mod.File.Ebx.Add(record);
                    mod.Bundles[record] = bundles[i];
                }
                else if (type == "res")
                {
                    ResAssetEntry existing = App.AssetManager.GetResEntry(name);
                    uint resType = (uint)resource.GetValue<int>("resType");
                    byte[] meta = resource.GetValue<byte[]>("resMeta");
                    ProjectFile.ResRecord record = new ProjectFile.ResRecord
                    {
                        Name = existing?.Name ?? name,
                        IsModified = true,
                        Sha1 = Utils.GenerateSha1(load()),
                        OriginalSize = resource.GetValue<long>("uncompressedSize"),
                        ResMeta = meta,
                        UserData = "",
                        Linked = new List<ProjectFile.LinkedAsset>(),
                        Data = mod.Keep(load)
                    };
                    if (existing == null && added[i])
                        mod.File.AddedResAssets.Add(new ProjectFile.AddedRes { Name = name, ResRid = (ulong)resource.GetValue<long>("resRid"), ResType = resType, ResMeta = meta ?? new byte[0] });
                    if (resType == (uint)ResourceType.Texture)
                        textures.Add(record);
                    mod.File.Res.Add(record);
                    mod.Bundles[record] = bundles[i];
                }
                else
                {
                    if (!Guid.TryParse(name, out Guid chunkId))
                    {
                        mod.LeftOut.Add("a chunk with a damaged id: " + name);
                        continue;
                    }

                    ProjectFile.ChunkRecord record = new ProjectFile.ChunkRecord
                    {
                        Id = chunkId,
                        IsModified = true,
                        Sha1 = Utils.GenerateSha1(load()),
                        LogicalOffset = resource.GetValue<uint>("logicalOffset"),
                        LogicalSize = resource.GetValue<uint>("logicalSize"),
                        RangeStart = resource.GetValue<uint>("rangeStart"),
                        RangeEnd = resource.GetValue<uint>("rangeEnd"),
                        FirstMip = resource.GetValue<int>("firstMip", -1),
                        H32 = resource.GetValue<int>("h32", 0),
                        UserData = "",
                        AddToChunkBundle = true,
                        Data = mod.Keep(load)
                    };

                    // [DAI fix] split textures go back to whole, as the game has them
                    if (DaiTextureChunks.IsDai && record.LogicalOffset != 0 && record.RangeStart != 0)
                    {
                        record.LogicalSize += record.LogicalOffset;
                        record.LogicalOffset = 0;
                        record.RangeStart = 0;
                        record.RangeEnd = (uint)resource.GetValue<long>("compressedSize");
                        record.FirstMip = 0;
                    }
                    if (record.FirstMip == -1 && (mod.Version < 2 || record.RangeEnd != 0))
                        record.FirstMip = 0;

                    if (App.AssetManager.GetChunkEntry(chunkId) == null)
                        mod.File.AddedChunks.Add(new ProjectFile.AddedChunk { Id = chunkId });
                    mod.File.Chunks.Add(record);
                    mod.Bundles[record] = bundles[i];
                }
            }

            FindChunkOwners(mod);
            foreach (ProjectFile.AddedChunk chunk in mod.File.AddedChunks)
                chunk.H32 = mod.File.Chunks.First(c => c.Id == chunk.Id).H32;

            if (ProfilesLibrary.IsLoaded(ProfileVersion.MassEffectAndromeda))
                SplitOldTextures(mod, textures);

            // Frosty before 1.7 dropped the removals when it converted a .daimod
            removedChunks.ExceptWith(mod.File.Chunks.Select(c => c.Id));
            ReuseGameTextureChunks(mod, removedChunks.Count > 0 ? removedChunks : null);
            ReuseGameMeshChunks(mod, removedChunks);
            NoteRemovals(mod, numRemoved, removedChunks);
            return true;
        }

        // most old mods don't store the hash of the asset a chunk belongs to, so look for the chunk's id in the mod's res and ebx
        private static void FindChunkOwners(ModContents mod)
        {
            List<ProjectFile.ChunkRecord> open = mod.File.Chunks.Where(c => c.H32 == 0).ToList();

            void Search(string name, Func<byte[]> load)
            {
                if (open.Count == 0)
                    return;
                byte[] data;
                try
                {
                    data = load();
                }
                catch (Exception)
                {
                    return;
                }
                foreach (ProjectFile.ChunkRecord chunk in open.Where(c => Contains(data, c.Id.ToByteArray())).ToList())
                {
                    chunk.H32 = Fnv1.HashString(name.ToLower());
                    open.Remove(chunk);
                }
            }

            foreach (ProjectFile.ResRecord res in mod.File.Res)
                Search(res.Name, () => Decompress(mod.Load(res.Data)));
            foreach (ProjectFile.EbxRecord ebx in mod.File.Ebx)
                Search(ebx.Name, () => Decompress(mod.Load(ebx.Data)));
        }

        private static bool Contains(byte[] data, byte[] id)
        {
            for (int i = Array.IndexOf(data, id[0]); i >= 0 && i <= data.Length - id.Length; i = Array.IndexOf(data, id[0], i + 1))
            {
                int length = 1;
                while (length < id.Length && data[i + length] == id[length])
                    length++;
                if (length == id.Length)
                    return true;
            }
            return false;
        }

        // [MEA fix] old mods store whole texture chunks; the game needs them split at the first streamed mip. Same split as the Mod Manager's
        private static void SplitOldTextures(ModContents mod, List<ProjectFile.ResRecord> textures)
        {
            foreach (ProjectFile.ResRecord texture in textures)
            {
                // header version 12 and up: mip count at 30, first mip at 31, chunk id at 32, mip sizes at 48
                byte[] header;
                try
                {
                    header = Decompress(mod.Load(texture.Data));
                }
                catch (Exception)
                {
                    continue;
                }
                if (texture.ResMeta == null || texture.ResMeta.Length < 4 || BitConverter.ToUInt32(texture.ResMeta, 0) < 12 || header == null || header.Length < 108)
                    continue;

                byte[] id = new byte[16];
                Array.Copy(header, 32, id, 0, 16);
                Guid chunkId = new Guid(id);
                ProjectFile.ChunkRecord chunk = mod.File.Chunks.FirstOrDefault(c => c.Id == chunkId);
                int mipCount = header[30], firstMip = header[31];
                if (chunk == null || mipCount > 15 || firstMip == 0 || firstMip >= mipCount)
                    continue;

                // the bundle's first mip has to match the header's, or the game can load forever
                if (chunk.RangeEnd > chunk.RangeStart)
                    chunk.FirstMip = firstMip;
                if (chunk.LogicalOffset != 0 || chunk.RangeStart != 0)
                    continue;

                long[] mipSizes = Enumerable.Range(0, mipCount).Select(i => (long)BitConverter.ToUInt32(header, 48 + i * 4)).ToArray();
                long total = mipSizes.Sum();
                if (total <= 0x10000 || total != chunk.LogicalSize)
                    continue;

                // the bundled part keeps at least 0x10000 bytes
                long first = 0;
                for (int i = 0; i < firstMip && total - first > 0x10000; i++)
                    first += mipSizes[i];

                byte[] data = mod.Load(chunk.Data);
                int split = FindBlock(data, first, total);
                if (split < 0)
                    continue;

                chunk.LogicalOffset = (uint)first;
                chunk.LogicalSize = (uint)(total - first);
                chunk.RangeStart = (uint)split;
                chunk.RangeEnd = (uint)data.Length;
                chunk.FirstMip = firstMip;
            }
        }

        // where the compressed block that starts at an uncompressed offset is, -1 if none does
        private static int FindBlock(byte[] data, long offset, long total)
        {
            int position = 0, found = -1;
            long unpacked = 0;
            while (position + 8 <= data.Length)
            {
                if (unpacked == offset)
                    found = position;

                int size = (data[position + 1] << 16) | (data[position + 2] << 8) | data[position + 3];
                int packed = ((data[position + 5] & 0x0F) << 16) | (data[position + 6] << 8) | data[position + 7];
                if ((data[position + 4] & 0x7F) == 0)
                    packed = size;

                position += 8 + packed;
                unpacked += size;
            }
            return position == data.Length && unpacked == total ? found : -1;
        }
    }
}
