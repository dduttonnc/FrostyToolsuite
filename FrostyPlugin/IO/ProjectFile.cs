using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.IO;

namespace Frosty.Core.IO
{
    // index of a binary .fbproject with the asset data left in the file; needs no loaded game and fails before the Editor changes anything
    public sealed class ProjectFile
    {
        public const ulong Magic = 0x00005954534F5246;

        // optional block after the custom actions, for what the project's layout cannot hold
        public const ulong ExtraMagic = 0x02005954534F5246;
        public const uint ExtraVersion = 1;

        // optional block at the very end, for mod edits this Editor can't read. Found by the footer (its offset and this magic), other Editors never see it
        public const ulong KeptMagic = 0x03005954534F5246;
        public const uint KeptVersion = 1;

        public struct Span
        {
            public long Offset;
            public int Length;
        }

        public sealed class LinkedAsset
        {
            public string Type;
            public string Name;
            public Guid Id;
        }

        public sealed class AddedBundle
        {
            public string Name;
            public string SuperBundle;
            public int Type;
        }

        public sealed class AddedEbx
        {
            public string Name;
            public Guid Guid;
        }

        public sealed class AddedRes
        {
            public string Name;
            public ulong ResRid;
            public uint ResType;
            public byte[] ResMeta;
        }

        public sealed class AddedChunk
        {
            public Guid Id;
            public int H32;
        }

        public sealed class EbxRecord
        {
            public string Name;
            public List<LinkedAsset> Linked;
            public List<string> Bundles = new List<string>();
            public bool IsModified;
            public bool IsTransientModified;
            public string UserData = "";
            public bool IsCustomHandler;
            public KeptAssetData Kept;
            public Span Data;
        }

        public sealed class ResRecord
        {
            public string Name;
            public List<LinkedAsset> Linked;
            public List<string> Bundles = new List<string>();
            public bool IsModified;
            public Sha1 Sha1 = Sha1.Zero;
            public long OriginalSize;
            public byte[] ResMeta;
            public string UserData = "";
            public KeptAssetData Kept;
            public Span Data;
        }

        public sealed class ChunkRecord
        {
            public Guid Id;
            public List<string> Bundles = new List<string>();
            public List<string> SuperBundles = new List<string>();
            public int FirstMip = -1;
            public int H32;
            public bool IsModified = true;
            public Sha1 Sha1 = Sha1.Zero;
            public uint LogicalOffset;
            public uint LogicalSize;
            public uint RangeStart;
            public uint RangeEnd;
            public bool AddToChunkBundle;
            public string UserData = "";
            public Span Data;
        }

        public ProjectFormat Format { get; private set; }
        public uint Version => Format.Version;

        public string Profile;
        public long CreationTicks;
        public long ModifiedTicks;
        public uint GameVersion;

        public string Title;
        public string Author;
        public string Category;
        public string ModVersion;
        public string Description;
        public string Link = "";
        public string DexResourceName = "";
        public Span Icon;
        public Span[] Screenshots = new Span[4];
        public Span DexResource;

        public int AddedSuperBundleCount;
        public List<AddedBundle> AddedBundles = new List<AddedBundle>();
        public List<AddedEbx> AddedEbxAssets = new List<AddedEbx>();
        public List<AddedRes> AddedResAssets = new List<AddedRes>();
        public List<AddedChunk> AddedChunks = new List<AddedChunk>();

        public List<EbxRecord> Ebx = new List<EbxRecord>();
        public List<ResRecord> Res = new List<ResRecord>();
        public List<ChunkRecord> Chunks = new List<ChunkRecord>();

        // where the custom action list starts (its count), -1 when the file ends before it
        public long CustomActionOffset = -1;

        // locked assets saved by a newer Editor, left out
        public bool HasNewerKept { get; private set; }

        // what a layout could not hold: the mod page link and the superbundles chunks were added to
        public sealed class Extra
        {
            public string Link = "";
            public List<ChunkRecord> Chunks = new List<ChunkRecord>();
        }

        // reads the block after the custom actions, leaving the reader at its own custom actions. Null when there is none
        public static Extra ReadExtra(NativeReader reader, out bool isNewer)
        {
            isNewer = false;
            if (reader.Length - reader.Position < 12 || reader.ReadULong() != ExtraMagic)
                return null;

            if (reader.ReadUInt() > ExtraVersion)
            {
                isNewer = true;
                return null;
            }

            Extra extra = new Extra { Link = reader.ReadNullTerminatedString() };
            int numChunks = reader.ReadInt();
            for (int i = 0; i < numChunks; i++)
            {
                ChunkRecord chunk = new ChunkRecord { Id = reader.ReadGuid() };
                int numSuperBundles = reader.ReadInt();
                for (int j = 0; j < numSuperBundles; j++)
                    chunk.SuperBundles.Add(reader.ReadNullTerminatedString());
                extra.Chunks.Add(chunk);
            }
            return extra;
        }

        private ProjectFile()
        {
        }

        // [Editor fix] an index filled in by hand, for projects from early Editors that have no binary layout
        internal static ProjectFile CreateEmpty(string profile)
        {
            return new ProjectFile { Format = ProjectFormat.Frosty106Layout, Profile = profile };
        }

        public static bool IsBinaryProject(Stream stream)
        {
            long start = stream.Position;
            byte[] head = new byte[8];
            bool isBinary = stream.Read(head, 0, 8) == 8 && BitConverter.ToUInt64(head, 0) == Magic;
            stream.Position = start;
            return isBinary;
        }

        // The game profile a binary project was saved for, or null when the file does not say.
        public static string PeekProfile(string path)
        {
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] head = new byte[12 + 128];
                    int count = stream.Read(head, 0, head.Length);
                    if (count < 13 || BitConverter.ToUInt64(head, 0) != Magic)
                        return null;

                    int end = Array.IndexOf(head, (byte)0, 12, count - 12);
                    return end > 12 ? System.Text.Encoding.ASCII.GetString(head, 12, end - 12) : null;
                }
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        // Throws InvalidDataException with a readable reason when the file cannot be read.
        public static ProjectFile Read(Stream stream)
        {
            Reader reader = new Reader(stream);
            if (reader.Length < 12 || reader.ReadULong() != Magic)
                throw new InvalidDataException("it is not a Frosty project");

            uint version = reader.ReadUInt();
            if (version < ProjectFormat.Oldest || version > 99)
                throw new InvalidDataException("the file is damaged, or it is not a Frosty project");
            if (version > ProjectFormat.Newest)
                throw new InvalidDataException(string.Format("it was saved by a newer Editor (project format {0}, this Editor reads up to {1})", version, ProjectFormat.Newest));

            long start = reader.Position;
            string error = null;
            long errorOffset = -1;

            // first pass also checks the values make sense, to tell layouts that share a version apart
            foreach (bool strict in new[] { true, false })
            {
                foreach (ProjectFormat format in ProjectFormat.For(version))
                {
                    reader.Position = start;
                    reader.Strict = strict;
                    reader.Section = "the header";

                    ProjectFile file = new ProjectFile { Format = format };
                    try
                    {
                        file.ReadBody(reader);
                        file.ReadKept(reader);
                        return file;
                    }
                    catch (Exception e) when (e is InvalidDataException || e is EndOfStreamException)
                    {
                        // keep the reason from the layout that got furthest
                        if (reader.Position > errorOffset)
                        {
                            errorOffset = reader.Position;
                            error = string.Format("{0} in {1}", e.Message, reader.Section);
                        }
                    }
                }
            }

            throw new InvalidDataException(string.Format("{0} (project format {1}). The file is damaged or was saved by an Editor this one does not know", error, version));
        }

        public byte[] ReadData(Stream stream, Span span)
        {
            if (span.Length <= 0)
                return span.Offset > 0 ? new byte[0] : null;

            byte[] data = new byte[span.Length];
            stream.Position = span.Offset;

            int total = 0;
            while (total < data.Length)
            {
                int count = stream.Read(data, total, data.Length - total);
                if (count == 0)
                    throw new EndOfStreamException("the file ends too early");
                total += count;
            }
            return data;
        }

        private void ReadBody(Reader reader)
        {
            ProjectFormat format = Format;

            Profile = reader.ReadNullTerminatedString();
            CreationTicks = reader.ReadLong();
            ModifiedTicks = reader.ReadLong();
            GameVersion = reader.ReadUInt();

            Title = reader.ReadNullTerminatedString();
            Author = reader.ReadNullTerminatedString();
            Category = reader.ReadNullTerminatedString();
            ModVersion = reader.ReadNullTerminatedString();
            Description = reader.ReadNullTerminatedString();
            if (format.HasLink)
                Link = reader.ReadNullTerminatedString();
            if (format.HasDex)
                DexResourceName = reader.ReadNullTerminatedString();

            Icon = reader.ReadImage();
            for (int i = 0; i < 4; i++)
                Screenshots[i] = reader.ReadImage();
            if (format.HasDex)
                DexResource = reader.ReadImage();

            // added data
            reader.Section = "the added assets";
            AddedSuperBundleCount = reader.ReadInt();

            int count = reader.ReadCount();
            for (int i = 0; i < count; i++)
            {
                AddedBundles.Add(new AddedBundle
                {
                    Name = reader.ReadNullTerminatedString(),
                    SuperBundle = reader.ReadNullTerminatedString(),
                    Type = reader.ReadInt()
                });
            }

            count = reader.ReadCount();
            for (int i = 0; i < count; i++)
            {
                AddedEbxAssets.Add(new AddedEbx
                {
                    Name = reader.ReadNullTerminatedString(),
                    Guid = reader.ReadGuid()
                });
            }

            count = reader.ReadCount();
            for (int i = 0; i < count; i++)
            {
                AddedResAssets.Add(new AddedRes
                {
                    Name = reader.ReadNullTerminatedString(),
                    ResRid = reader.ReadULong(),
                    ResType = reader.ReadUInt(),
                    ResMeta = reader.ReadBlock(0x10)
                });
            }

            count = reader.ReadCount();
            for (int i = 0; i < count; i++)
            {
                AddedChunks.Add(new AddedChunk
                {
                    Id = reader.ReadGuid(),
                    H32 = reader.ReadInt()
                });
            }

            // modified data
            count = reader.ReadCount();
            for (int i = 0; i < count; i++)
            {
                reader.Section = string.Format("edited ebx {0} of {1}", i + 1, count);

                EbxRecord record = new EbxRecord { Name = reader.ReadNullTerminatedString() };
                record.Linked = ReadLinkedAssets(reader);
                if (format.HasBundleLists)
                    record.Bundles = reader.ReadStrings();

                record.IsModified = reader.ReadFlag();
                if (record.IsModified)
                {
                    record.IsTransientModified = reader.ReadFlag();
                    if (format.HasUserData)
                        record.UserData = reader.ReadNullTerminatedString();
                    if (!format.HasBundleLists)
                        record.Bundles = reader.ReadStrings();
                    else
                        record.IsCustomHandler = reader.ReadFlag();

                    record.Data = reader.ReadSpan();
                    if (reader.Strict && !record.IsCustomHandler && !reader.IsEbx(record.Data))
                        throw new InvalidDataException("unexpected data");
                }
                Ebx.Add(record);
            }

            count = reader.ReadCount();
            for (int i = 0; i < count; i++)
            {
                reader.Section = string.Format("edited res {0} of {1}", i + 1, count);

                ResRecord record = new ResRecord { Name = reader.ReadNullTerminatedString() };
                record.Linked = ReadLinkedAssets(reader);
                if (format.HasBundleLists)
                    record.Bundles = reader.ReadStrings();

                record.IsModified = reader.ReadFlag();
                if (record.IsModified)
                {
                    record.Sha1 = reader.ReadSha1();
                    record.OriginalSize = reader.ReadLong();

                    int length = reader.ReadInt();
                    if (length > 0)
                    {
                        record.ResMeta = reader.ReadBlock(length);
                    }

                    if (format.HasUserData)
                        record.UserData = reader.ReadNullTerminatedString();
                    if (!format.HasBundleLists)
                        record.Bundles = reader.ReadStrings();

                    record.Data = reader.ReadSpan();
                }
                Res.Add(record);
            }

            count = reader.ReadCount();
            for (int i = 0; i < count; i++)
            {
                reader.Section = string.Format("edited chunk {0} of {1}", i + 1, count);

                ChunkRecord record = new ChunkRecord { Id = reader.ReadGuid() };
                if (format.HasBundleLists)
                    record.Bundles = reader.ReadStrings();
                if (format.ChunkSuperBundles)
                    record.SuperBundles = reader.ReadStrings();

                if (format.ChunkMipFirst)
                {
                    record.FirstMip = reader.ReadMip();
                    record.H32 = reader.ReadInt();
                }

                if (format.HasBundleLists)
                    record.IsModified = reader.ReadFlag();

                if (record.IsModified)
                {
                    record.Sha1 = reader.ReadSha1();
                    record.LogicalOffset = reader.ReadUInt();
                    record.LogicalSize = reader.ReadUInt();
                    record.RangeStart = reader.ReadUInt();
                    record.RangeEnd = reader.ReadUInt();

                    if (!format.ChunkMipFirst)
                    {
                        record.FirstMip = reader.ReadMip();
                        record.H32 = reader.ReadInt();
                    }

                    record.AddToChunkBundle = reader.ReadFlag();
                    if (format.HasUserData)
                        record.UserData = reader.ReadNullTerminatedString();
                    if (!format.HasBundleLists)
                        record.Bundles = reader.ReadStrings();

                    record.Data = reader.ReadSpan();
                }
                Chunks.Add(record);
            }

            reader.Section = "the custom data list";
            if (reader.Position == reader.Length && !reader.Strict)
                return;

            CustomActionOffset = reader.Position;
            if (reader.Strict)
                reader.CheckCustomActions();
        }

        // adds the locked assets to the lists above, with Kept set
        private void ReadKept(Reader reader)
        {
            if (CustomActionOffset < 0 || reader.Length - CustomActionOffset < 32)
                return;

            reader.Position = reader.Length - 16;
            long offset = reader.ReadLong();
            if (reader.ReadULong() != KeptMagic)
                return;

            reader.Section = "the locked assets";
            if (offset < CustomActionOffset || offset > reader.Length - 28)
                throw new InvalidDataException("unexpected position");

            reader.Position = offset;
            if (reader.ReadULong() != KeptMagic)
                throw new InvalidDataException("unexpected data");
            if (reader.ReadUInt() > KeptVersion)
            {
                HasNewerKept = true;
                return;
            }

            int count = reader.ReadCount();
            for (int i = 0; i < count; i++)
            {
                EbxRecord record = new EbxRecord { Name = reader.ReadNullTerminatedString(), IsModified = true };
                if (reader.ReadFlag())
                    AddedEbxAssets.Add(new AddedEbx { Name = record.Name, Guid = reader.ReadGuid() });
                record.Linked = ReadLinkedAssets(reader);
                record.Bundles = reader.ReadStrings();
                record.UserData = reader.ReadNullTerminatedString();
                record.Kept = ReadKeptData(reader, out record.Data);
                Ebx.Add(record);
            }

            count = reader.ReadCount();
            for (int i = 0; i < count; i++)
            {
                ResRecord record = new ResRecord { Name = reader.ReadNullTerminatedString(), IsModified = true };
                if (reader.ReadFlag())
                {
                    AddedResAssets.Add(new AddedRes
                    {
                        Name = record.Name,
                        ResRid = reader.ReadULong(),
                        ResType = reader.ReadUInt(),
                        ResMeta = reader.ReadBlock(0x10)
                    });
                }
                record.Linked = ReadLinkedAssets(reader);
                record.Bundles = reader.ReadStrings();
                record.UserData = reader.ReadNullTerminatedString();
                int length = reader.ReadInt();
                if (length >= 0)
                    record.ResMeta = reader.ReadBlock(length);
                record.Kept = ReadKeptData(reader, out record.Data);
                Res.Add(record);
            }
        }

        private static KeptAssetData ReadKeptData(Reader reader, out Span data)
        {
            KeptAssetData kept = new KeptAssetData
            {
                Reason = reader.ReadNullTerminatedString(),
                Handler = reader.ReadInt(),
                Size = reader.ReadLong()
            };
            int count = reader.ReadCount();
            for (int i = 0; i < count; i++)
                kept.Dependencies.Add(reader.ReadGuid());
            data = reader.ReadSpan();
            return kept;
        }

        private static List<LinkedAsset> ReadLinkedAssets(Reader reader)
        {
            int count = reader.ReadCount();
            List<LinkedAsset> linked = new List<LinkedAsset>();
            for (int i = 0; i < count; i++)
            {
                LinkedAsset asset = new LinkedAsset { Type = reader.ReadNullTerminatedString() };
                if (asset.Type == "chunk")
                    asset.Id = reader.ReadGuid();
                else
                    asset.Name = reader.ReadNullTerminatedString();
                linked.Add(asset);
            }
            return linked;
        }

        // NativeReader hands back stale bytes past the end of the file; this one stops there
        private sealed class Reader : NativeReader
        {
            public bool Strict;
            public string Section;

            public Reader(Stream inStream)
                : base(inStream)
            {
            }

            protected override void FillBuffer(int numBytes)
            {
                Need(numBytes);
                base.FillBuffer(numBytes);
            }

            public void Need(long numBytes)
            {
                if (numBytes < 0 || stream.Position + numBytes > streamLength)
                    throw new EndOfStreamException("the file ends too early");
            }

            // every item takes at least one byte
            public int ReadCount()
            {
                int count = ReadInt();
                if (count < 0 || stream.Position + count > streamLength)
                    throw new InvalidDataException("unexpected item count");
                return count;
            }

            public byte[] ReadBlock(int length)
            {
                Need(length);
                return ReadBytes(length);
            }

            public bool ReadFlag()
            {
                byte value = ReadByte();
                if (Strict && value > 1)
                    throw new InvalidDataException("unexpected value");
                return value == 1;
            }

            public int ReadMip()
            {
                int mip = ReadInt();
                if (Strict && (mip < -1 || mip > 32))
                    throw new InvalidDataException("unexpected value");
                return mip;
            }

            public List<string> ReadStrings()
            {
                int count = ReadCount();
                List<string> strings = new List<string>();
                for (int i = 0; i < count; i++)
                    strings.Add(ReadNullTerminatedString());
                return strings;
            }

            public Span ReadSpan()
            {
                int length = ReadInt();
                Need(length);

                Span span = new Span { Offset = stream.Position, Length = length };
                stream.Position += length;
                return span;
            }

            // icon, screenshot: zero or less means none
            public Span ReadImage()
            {
                int length = ReadInt();
                if (length <= 0)
                {
                    if (Strict && length < 0)
                        throw new InvalidDataException("unexpected size");
                    return new Span();
                }

                Need(length);
                Span span = new Span { Offset = stream.Position, Length = length };
                stream.Position += length;
                return span;
            }

            public bool IsEbx(Span span)
            {
                if (span.Length < 4)
                    return false;

                long position = stream.Position;
                stream.Position = span.Offset;
                uint magic = ReadUInt();
                stream.Position = position;

                return magic == 0x0FB2D1CE || magic == 0x0FB4D1CE || magic == 0x46464952;
            }

            // a small count, then the name of the first handler
            public void CheckCustomActions()
            {
                long position = stream.Position;

                int count = ReadInt();
                if (count < 0 || count > 64)
                    throw new InvalidDataException("unexpected item count");

                if (count > 0)
                {
                    int length = 0;
                    byte c;
                    while ((c = ReadByte()) != 0)
                    {
                        if (!char.IsLetterOrDigit((char)c) || ++length > 64)
                            throw new InvalidDataException("unexpected name");
                    }
                    if (length == 0)
                        throw new InvalidDataException("unexpected name");
                }
                else if (stream.Position != streamLength)
                {
                    throw new InvalidDataException("unexpected data after the end");
                }

                stream.Position = position;
            }
        }
    }
}
