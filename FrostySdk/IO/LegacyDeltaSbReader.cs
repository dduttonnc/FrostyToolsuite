using System;
using System.Collections.Generic;
using System.IO;

namespace FrostySdk.IO
{
    // [DAI fix] a patched bundle for the cache build and for applying mods. Same entries as LegacyBinarySbReader gives,
    // but only the entries that differ from the base bundle get their data unpacked, the rest is never used
    public static class LegacyDeltaSbReader
    {
        private class Wanted
        {
            public long Start;
            public long End;
            public byte[] Data;
        }

        // the patched data goes past in order, only the parts inside wanted entries are kept
        private class Sink
        {
            private readonly List<Wanted> wanted;
            private int next;
            private long position;

            public Sink(List<Wanted> inWanted)
            {
                wanted = inWanted;
            }

            public bool Done => next >= wanted.Count;

            public bool Wants(int count) => !Done && wanted[next].Start < position + count;

            public void Skip(int count)
            {
                position += count;
                Advance();
            }

            public void Write(byte[] buffer, int count)
            {
                long end = position + count;
                for (int i = next; i < wanted.Count && wanted[i].Start < end; i++)
                {
                    Wanted w = wanted[i];
                    long from = Math.Max(position, w.Start);
                    long to = Math.Min(end, w.End);
                    Buffer.BlockCopy(buffer, (int)(from - position), w.Data, (int)(from - w.Start), (int)(to - from));
                }
                position = end;
                Advance();
            }

            private void Advance()
            {
                while (next < wanted.Count && wanted[next].End <= position)
                    next++;
            }
        }

        // null when the bundle isn't laid out as expected, the caller then unpacks all of it with LegacyBinarySbReader
        // matchByName is for applying mods: an entry is left out only when the base bundle has the same data under the same name
        public static DbObject Read(Stream baseStream, Stream deltaStream, DbObject baseSb, bool matchByName = false)
        {
            CasReader baseReader = (baseStream != null) ? new CasReader(baseStream) : null;
            CasReader delta = new CasReader(deltaStream);

            // the entry lists, patched the way LegacyBinarySbReader.PatchStream does it
            MemoryStream header = new MemoryStream();
            delta.Position += 8;
            uint dataOffset = delta.ReadUInt(Endian.Big);
            delta.ReadUInt(Endian.Big);

            header.Write(delta.ReadBytes(4), 0, 4);
            baseReader?.ReadUInt(Endian.Big);

            while (delta.Position <= dataOffset + 0x0F)
            {
                uint tmpVal = delta.ReadUInt(Endian.Big);
                uint blockType = (tmpVal & 0xFF000000) >> 24;
                int blockData = (int)(tmpVal & 0x00FFFFFF);

                switch (blockType)
                {
                    case 0x00: header.Write(baseReader.ReadBytes(blockData), 0, blockData); break;
                    case 0x40: baseReader.Position += blockData; break;
                    case 0x80: header.Write(delta.ReadBytes(blockData), 0, blockData); break;
                }
            }

            // the data has to start right after the entry lists
            long dataStart = header.Length;
            byte[] sizeBytes = header.GetBuffer();
            if (dataStart != 4 + (long)(uint)(sizeBytes[0] << 24 | sizeBytes[1] << 16 | sizeBytes[2] << 8 | sizeBytes[3]))
                return null;

            DbObject bundle;
            header.Position = 0;
            using (BinarySbReader reader = new BinarySbReader(header, null))
                bundle = reader.ReadDbObject();

            List<Wanted> wanted = new List<Wanted>();
            long position = dataStart;
            foreach (string listName in new[] { "ebx", "res", "chunks" })
            {
                HashSet<Sha1> inBase = null;
                Dictionary<object, Sha1> baseByKey = null;
                HashSet<object> mixedKeys = null;
                if (baseSb != null && matchByName)
                {
                    baseByKey = new Dictionary<object, Sha1>();
                    mixedKeys = new HashSet<object>();
                    foreach (DbObject baseEntry in baseSb.GetValue<DbObject>(listName))
                    {
                        object key = EntryKey(baseEntry, listName);
                        Sha1 baseSha1 = baseEntry.GetValue<Sha1>("sha1");
                        if (!baseByKey.TryGetValue(key, out Sha1 known))
                            baseByKey.Add(key, baseSha1);
                        else if (known != baseSha1)
                            mixedKeys.Add(key);
                    }
                }
                else if (baseSb != null)
                {
                    inBase = new HashSet<Sha1>();
                    foreach (DbObject baseEntry in baseSb.GetValue<DbObject>(listName))
                        inBase.Add(baseEntry.GetValue<Sha1>("sha1"));
                }

                foreach (DbObject entry in bundle.GetValue<DbObject>(listName))
                {
                    long originalSize = entry.GetValue<long>("originalSize");
                    entry.AddValue("offset", position);

                    bool sameAsBase;
                    if (baseByKey != null)
                    {
                        object key = EntryKey(entry, listName);
                        sameAsBase = baseByKey.TryGetValue(key, out Sha1 baseSha1) && baseSha1 == entry.GetValue<Sha1>("sha1") && !mixedKeys.Contains(key);
                    }
                    else
                    {
                        sameAsBase = inBase != null && inBase.Contains(entry.GetValue<Sha1>("sha1"));
                    }

                    if (!sameAsBase)
                    {
                        byte[] data = new byte[(int)originalSize];
                        entry.AddValue("data", data);
                        if (data.Length > 0)
                            wanted.Add(new Wanted { Start = position - dataStart, End = position - dataStart + data.Length, Data = data });
                    }

                    entry.AddValue("size", originalSize);
                    entry.AddValue("sb", true);
                    position += (int)originalSize;
                }
            }

            if (wanted.Count > 0)
                Unpack(baseReader, delta, new Sink(wanted));

            return bundle;
        }

        private static object EntryKey(DbObject entry, string listName)
        {
            if (listName == "chunks")
                return entry.GetValue<Guid>("id");
            return entry.GetValue<int>("nameHash");
        }

        // CasReader.Read's way through the base and patch blocks, stopping once every wanted entry is filled
        private static void Unpack(CasReader baseReader, CasReader delta, Sink sink)
        {
            while (delta.Position < delta.Length && !sink.Done)
            {
                uint tmpVal = delta.ReadUInt(Endian.Big);
                int blockType = (int)(tmpVal & 0xF0000000) >> 28;

                if (blockType == 0x00) // base blocks
                {
                    int blockCount = (int)(tmpVal & 0x0FFFFFFF);
                    while (blockCount-- > 0 && !sink.Done)
                    {
                        if (!CopyBlock(baseReader, sink))
                            throw new InvalidDataException("block");
                    }
                }
                else if (blockType == 0x01) // base block merged with patch blocks
                {
                    int blockCount = (int)(tmpVal & 0x0FFFFFFF);
                    using (MemoryStream baseMs = new MemoryStream(baseReader.ReadBlock()))
                    {
                        byte[] tmpBuffer = null;

                        while (blockCount-- > 0)
                        {
                            int offset = delta.ReadUShort(Endian.Big);
                            int skipCount = delta.ReadUShort(Endian.Big);

                            int numBytes = (int)(offset - baseMs.Position);
                            tmpBuffer = new byte[numBytes];

                            baseMs.Read(tmpBuffer, 0, numBytes);
                            sink.Write(tmpBuffer, numBytes);

                            tmpBuffer = delta.ReadBlock();
                            if (tmpBuffer != null)
                                sink.Write(tmpBuffer, tmpBuffer.Length);

                            baseMs.Position += skipCount;
                        }

                        tmpBuffer = new byte[(int)(baseMs.Length - baseMs.Position)];

                        baseMs.Read(tmpBuffer, 0, tmpBuffer.Length);
                        sink.Write(tmpBuffer, tmpBuffer.Length);
                    }
                }
                else if (blockType == 0x02) // base block merged with patch bytes
                {
                    using (MemoryStream baseMs = new MemoryStream(baseReader.ReadBlock()))
                    {
                        int deltaBlockSize = (int)(tmpVal & 0x0FFFFFFF);
                        int newBlockSize = delta.ReadUShort(Endian.Big) + 1;

                        byte[] tmpBuffer = new byte[newBlockSize];
                        long startPos = delta.Position;

                        int bufferOffset = 0;
                        while (delta.Position - startPos < deltaBlockSize)
                        {
                            ushort offset = delta.ReadUShort(Endian.Big);
                            int skipCount = delta.ReadByte();
                            int addCount = delta.ReadByte();

                            bufferOffset += baseMs.Read(tmpBuffer, bufferOffset, (int)(offset - baseMs.Position));
                            baseMs.Position += skipCount;
                            bufferOffset += delta.Read(tmpBuffer, bufferOffset, addCount);
                        }

                        baseMs.Read(tmpBuffer, bufferOffset, newBlockSize - bufferOffset);
                        sink.Write(tmpBuffer, tmpBuffer.Length);
                    }
                }
                else if (blockType == 0x03) // patch blocks
                {
                    int blockCount = (int)(tmpVal & 0x0FFFFFFF);
                    while (blockCount-- > 0 && !sink.Done)
                    {
                        if (!CopyBlock(delta, sink))
                            throw new InvalidDataException("block");
                    }
                }
                else if (blockType == 0x04) // base blocks the patch drops
                {
                    int blockCount = (int)(tmpVal & 0x0FFFFFFF);
                    while (blockCount-- > 0)
                        SkipBlock(baseReader);
                }
            }

            // the rest of the base bundle follows as it is
            while (baseReader != null && baseReader.Position < baseReader.Length && !sink.Done)
            {
                if (!CopyBlock(baseReader, sink))
                    break;
            }
        }

        private static bool CopyBlock(CasReader reader, Sink sink)
        {
            long start = reader.Position;
            int size = SkipBlock(reader);
            if (size < 0)
                return false;

            if (!sink.Wants(size))
            {
                sink.Skip(size);
                return true;
            }

            reader.Position = start;
            byte[] block = reader.ReadBlock();
            sink.Write(block, block.Length);
            return true;
        }

        // steps over one block the way CasReader.ReadBlock reads it and returns the size it unpacks to, -1 for a block it can't read
        private static int SkipBlock(CasReader reader)
        {
            int decompressedSize = reader.ReadInt(Endian.Big);
            ushort compressionType = reader.ReadUShort();
            int bufferSize = reader.ReadUShort(Endian.Big);

            int flags = ((compressionType & 0xFF00) >> 8);
            if ((flags & 0x0F) != 0)
                bufferSize = ((flags & 0x0F) << 0x10) + bufferSize;
            if ((decompressedSize & 0xFF000000) != 0)
                decompressedSize &= 0x00FFFFFF;

            switch (compressionType & 0x7F)
            {
                case 0x00:
                    reader.Position += bufferSize;
                    return bufferSize;
                case 0x02:
                case 0x09:
                case 0x0f:
                case 0x11:
                case 0x15:
                case 0x19:
                    reader.Position += bufferSize;
                    return decompressedSize;
                default:
                    return -1;
            }
        }
    }
}
