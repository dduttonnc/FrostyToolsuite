using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Frosty.Core;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // unpacks a file of the game straight into one array. The usual way leaves several times its size to clean up, and the window stands still meanwhile
    internal sealed class PackedFile
    {
        private struct Block
        {
            public long At;
            public int Size;
            public bool IsPacked;
        }

        private readonly AssetEntry entry;
        private readonly Stream raw;
        private readonly List<Block> blocks = new List<Block>();

        // read in the usual way
        private byte[] whole;

        public long Length { get; private set; }

        public PackedFile(AssetEntry entry)
        {
            this.entry = entry;
            raw = entry.ModifiedEntry == null ? App.AssetManager.GetRawStream(entry) : null;
            if (raw == null || !FindBlocks())
                ReadUsual();
        }

        public static byte[] ReadAll(AssetEntry entry) => new PackedFile(entry).Read(0, out _);

        private void ReadUsual()
        {
            using (NativeReader reader = new NativeReader(App.AssetManager.GetAsset(entry) ?? throw new InvalidDataException("the data is missing")))
                whole = reader.ReadToEnd();
            Length = whole.Length;
        }

        // false when it is packed in another way
        private bool FindBlocks()
        {
            byte[] head = new byte[8];
            for (long at = 0; at < raw.Length;)
            {
                raw.Position = at;
                if (raw.Read(head, 0, head.Length) < head.Length)
                    return false;
                int size = head[0] << 24 | head[1] << 16 | head[2] << 8 | head[3], kind = head[4] & 0x7F, packed = (head[5] & 15) << 16 | head[6] << 8 | head[7];
                at += head.Length;
                if (size <= 0 || size > 1 << 24 || kind != 0 && kind != 2 || kind == 0 && packed != size || at + packed > raw.Length)
                    return false;
                blocks.Add(new Block { At = at, Size = size, IsPacked = kind == 2 });
                Length += size;
                at += packed;
            }
            return Length > 0 && Length < int.MaxValue;
        }

        // what comes before a place isn't needed. The result can still start a bit earlier than that
        public byte[] Read(long from, out int start)
        {
            start = 0;
            if (whole != null)
                return whole;
            int first = 0;
            while (first < blocks.Count - 1 && start + blocks[first].Size <= from)
                start += blocks[first++].Size;
            byte[] data = new byte[Length - start];
            try
            {
                int at = 0;
                for (int i = first; i < blocks.Count; i++)
                {
                    Block block = blocks[i];
                    // the first two bytes only say how it was packed
                    raw.Position = block.At + (block.IsPacked ? 2 : 0);
                    if (block.IsPacked)
                    {
                        using (DeflateStream unpacked = new DeflateStream(raw, CompressionMode.Decompress, true))
                            Fill(unpacked, data, at, block.Size);
                    }
                    else
                        Fill(raw, data, at, block.Size);
                    at += block.Size;
                }
                return data;
            }
            catch (InvalidDataException)
            {
                ReadUsual();
                start = 0;
                return whole;
            }
        }

        private static void Fill(Stream stream, byte[] data, int at, int count)
        {
            while (count > 0)
            {
                int got = stream.Read(data, at, count);
                if (got <= 0)
                    throw new InvalidDataException("the file ends too early");
                at += got;
                count -= got;
            }
        }
    }
}
