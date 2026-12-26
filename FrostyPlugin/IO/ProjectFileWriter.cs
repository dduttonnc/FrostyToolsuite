using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;

namespace Frosty.Core.IO
{
    // Writes a binary .fbproject in one layout of the format table. Fields the layout cannot hold are left out.
    public sealed class ProjectFileWriter
    {
        public NativeWriter Writer { get; }
        public ProjectFormat Format { get; }

        private long countPosition = -1;
        private int count;
        private long keptPosition;

        public ProjectFileWriter(NativeWriter writer, ProjectFormat format)
        {
            Writer = writer;
            Format = format;
        }

        public void WriteHeader(string profile, long creationTicks, long modifiedTicks, uint gameVersion)
        {
            Writer.Write(ProjectFile.Magic);
            Writer.Write(Format.Version);
            Writer.WriteNullTerminatedString(profile);
            Writer.Write(creationTicks);
            Writer.Write(modifiedTicks);
            Writer.Write(gameVersion);
        }

        public void WriteModSettings(string title, string author, string category, string version, string description, string link, string dexResourceName,
            byte[] icon, byte[][] screenshots, byte[] dexResource)
        {
            Writer.WriteNullTerminatedString(title ?? "");
            Writer.WriteNullTerminatedString(author ?? "");
            Writer.WriteNullTerminatedString(category ?? "");
            Writer.WriteNullTerminatedString(version ?? "");
            Writer.WriteNullTerminatedString(description ?? "");
            if (Format.HasLink)
                Writer.WriteNullTerminatedString(link ?? "");
            if (Format.HasDex)
                Writer.WriteNullTerminatedString(dexResourceName ?? "");

            WriteImage(icon);
            for (int i = 0; i < 4; i++)
                WriteImage(screenshots[i]);
            if (Format.HasDex)
                WriteImage(dexResource);
        }

        // every list starts with its count, filled in by EndList
        public void BeginList()
        {
            countPosition = Writer.Position;
            count = 0;
            Writer.Write(0xDEADBEEF);
        }

        public void EndList()
        {
            Writer.Position = countPosition;
            Writer.Write(count);
            Writer.Position = Writer.Length;
            countPosition = -1;
        }

        public void WriteAddedSuperBundleCount(int value)
        {
            Writer.Write(value);
        }

        public void WriteAddedBundle(string name, string superBundle, int type)
        {
            Writer.WriteNullTerminatedString(name);
            Writer.WriteNullTerminatedString(superBundle);
            Writer.Write(type);
            count++;
        }

        public void WriteAddedEbx(string name, Guid guid)
        {
            Writer.WriteNullTerminatedString(name);
            Writer.Write(guid);
            count++;
        }

        public void WriteAddedRes(string name, ulong resRid, uint resType, byte[] resMeta)
        {
            Writer.WriteNullTerminatedString(name);
            Writer.Write(resRid);
            Writer.Write(resType);
            Writer.Write(resMeta);
            count++;
        }

        public void WriteAddedChunk(Guid id, int h32)
        {
            Writer.Write(id);
            Writer.Write(h32);
            count++;
        }

        public void WriteEbx(ProjectFile.EbxRecord record, byte[] data)
        {
            Writer.WriteNullTerminatedString(record.Name);
            WriteLinkedAssets(record.Linked);
            if (Format.HasBundleLists)
                WriteStrings(record.Bundles);

            Writer.Write(record.IsModified);
            if (record.IsModified)
            {
                Writer.Write(record.IsTransientModified);
                if (Format.HasUserData)
                    Writer.WriteNullTerminatedString(record.UserData);
                if (!Format.HasBundleLists)
                    WriteStrings(record.Bundles);
                else
                    Writer.Write(record.IsCustomHandler);

                Writer.Write(data.Length);
                Writer.Write(data);
            }
            count++;
        }

        public void WriteRes(ProjectFile.ResRecord record, byte[] data)
        {
            Writer.WriteNullTerminatedString(record.Name);
            WriteLinkedAssets(record.Linked);
            if (Format.HasBundleLists)
                WriteStrings(record.Bundles);

            Writer.Write(record.IsModified);
            if (record.IsModified)
            {
                Writer.Write(record.Sha1);
                Writer.Write(record.OriginalSize);
                if (record.ResMeta != null)
                {
                    Writer.Write(record.ResMeta.Length);
                    Writer.Write(record.ResMeta);
                }
                else
                {
                    Writer.Write(0);
                }

                if (Format.HasUserData)
                    Writer.WriteNullTerminatedString(record.UserData);
                if (!Format.HasBundleLists)
                    WriteStrings(record.Bundles);

                Writer.Write(data.Length);
                Writer.Write(data);
            }
            count++;
        }

        public void WriteChunk(ProjectFile.ChunkRecord record, byte[] data)
        {
            Writer.Write(record.Id);
            if (Format.HasBundleLists)
                WriteStrings(record.Bundles);
            if (Format.ChunkSuperBundles)
                WriteStrings(record.SuperBundles);

            if (Format.ChunkMipFirst)
            {
                Writer.Write(record.FirstMip);
                Writer.Write(record.H32);
            }

            if (Format.HasBundleLists)
                Writer.Write(record.IsModified);
            else if (!record.IsModified)
                throw new NotSupportedException(string.Format("project format {0} cannot hold a chunk that is only added to bundles", Format.Version));

            if (record.IsModified)
            {
                Writer.Write(record.Sha1);
                Writer.Write(record.LogicalOffset);
                Writer.Write(record.LogicalSize);
                Writer.Write(record.RangeStart);
                Writer.Write(record.RangeEnd);

                if (!Format.ChunkMipFirst)
                {
                    Writer.Write(record.FirstMip);
                    Writer.Write(record.H32);
                }

                Writer.Write(record.AddToChunkBundle);
                if (Format.HasUserData)
                    Writer.WriteNullTerminatedString(record.UserData);
                if (!Format.HasBundleLists)
                    WriteStrings(record.Bundles);

                Writer.Write(data.Length);
                Writer.Write(data);
            }
            count++;
        }

        // block after the custom actions for what this layout can't hold (other Editors stop before it); customActionCount entries must follow, false when nothing was written
        public bool WriteExtra(string link, List<ProjectFile.ChunkRecord> chunks, int customActionCount)
        {
            string extraLink = Format.HasLink ? "" : (link ?? "");
            List<ProjectFile.ChunkRecord> extraChunks = new List<ProjectFile.ChunkRecord>();
            if (!Format.ChunkSuperBundles)
            {
                foreach (ProjectFile.ChunkRecord chunk in chunks)
                {
                    if (chunk.SuperBundles.Count > 0)
                        extraChunks.Add(chunk);
                }
            }

            if (extraLink == "" && extraChunks.Count == 0 && customActionCount == 0)
                return false;

            Writer.Write(ProjectFile.ExtraMagic);
            Writer.Write(ProjectFile.ExtraVersion);
            Writer.WriteNullTerminatedString(extraLink);

            Writer.Write(extraChunks.Count);
            foreach (ProjectFile.ChunkRecord chunk in extraChunks)
            {
                Writer.Write(chunk.Id);
                WriteStrings(chunk.SuperBundles);
            }

            Writer.Write(customActionCount);
            return true;
        }

        // the block at the end of the file for locked assets: BeginKept, the two lists, EndKept
        public void BeginKept()
        {
            keptPosition = Writer.Position;
            Writer.Write(ProjectFile.KeptMagic);
            Writer.Write(ProjectFile.KeptVersion);
        }

        public void WriteKeptEbx(ProjectFile.EbxRecord record, bool isAdded, Guid guid)
        {
            Writer.WriteNullTerminatedString(record.Name);
            Writer.Write(isAdded);
            if (isAdded)
                Writer.Write(guid);
            WriteLinkedAssets(record.Linked);
            WriteStrings(record.Bundles);
            Writer.WriteNullTerminatedString(record.UserData ?? "");
            WriteKeptData(record.Kept);
            count++;
        }

        public void WriteKeptRes(ProjectFile.ResRecord record, ProjectFile.AddedRes added)
        {
            Writer.WriteNullTerminatedString(record.Name);
            Writer.Write(added != null);
            if (added != null)
            {
                Writer.Write(added.ResRid);
                Writer.Write(added.ResType);
                Writer.Write(added.ResMeta);
            }
            WriteLinkedAssets(record.Linked);
            WriteStrings(record.Bundles);
            Writer.WriteNullTerminatedString(record.UserData ?? "");
            Writer.Write(record.ResMeta?.Length ?? -1);
            if (record.ResMeta != null)
                Writer.Write(record.ResMeta);
            WriteKeptData(record.Kept);
            count++;
        }

        public void EndKept()
        {
            Writer.Write(keptPosition);
            Writer.Write(ProjectFile.KeptMagic);
        }

        private void WriteKeptData(KeptAssetData kept)
        {
            Writer.WriteNullTerminatedString(kept.Reason ?? "");
            Writer.Write(kept.Handler);
            Writer.Write(kept.Size);
            Writer.Write(kept.Dependencies.Count);
            foreach (Guid guid in kept.Dependencies)
                Writer.Write(guid);
            Writer.Write(kept.Data.Length);
            Writer.Write(kept.Data);
        }

        // for lists whose items are written by someone else (custom action handlers)
        public void CountItem()
        {
            count++;
        }

        private void WriteImage(byte[] data)
        {
            if (data != null && data.Length != 0)
            {
                Writer.Write(data.Length);
                Writer.Write(data);
            }
            else
            {
                Writer.Write(0);
            }
        }

        private void WriteStrings(List<string> strings)
        {
            Writer.Write(strings.Count);
            foreach (string value in strings)
                Writer.WriteNullTerminatedString(value);
        }

        private void WriteLinkedAssets(List<ProjectFile.LinkedAsset> linked)
        {
            Writer.Write(linked.Count);
            foreach (ProjectFile.LinkedAsset asset in linked)
            {
                Writer.WriteNullTerminatedString(asset.Type);
                if (asset.Type == "chunk")
                    Writer.Write(asset.Id);
                else
                    Writer.WriteNullTerminatedString(asset.Name);
            }
        }
    }
}
