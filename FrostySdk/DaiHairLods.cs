using System;
using System.Collections.Generic;
using System.Linq;

namespace FrostySdk
{
    // [DAI fix] most hair mods only replace LOD0, so the game's own hair shows below Mesh Quality Ultra
    public static class DaiHairLods
    {
        private const int LodSize = 0xB0;
        private const int SectionSize = 0xC0;
        private const int CategoryCount = 4;

        public class Fix
        {
            public byte[] Res;
            public byte[] Meta;
            public Guid Lod0Chunk;
            // chunks of the other LODs, to be given LOD0's chunk data
            public List<Guid> LodChunks = new List<Guid>();
        }

        private class Lod
        {
            public long Offset;
            public uint Type;
            public int SectionCount;
            public long Sections;
            public Guid Chunk;
            public string Shape;
        }

        public static bool IsHairMesh(string name)
        {
            return name != null && name.IndexOf("hair", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // true when the mod changes LOD0 and every other LOD is still the game's
        public static bool OnlyLod0Changed(byte[] modRes, byte[] modMeta, byte[] gameRes, byte[] gameMeta)
        {
            List<Lod> mod = ReadLods(modRes, modMeta, out _);
            List<Lod> game = ReadLods(gameRes, gameMeta, out _);
            if (mod == null || game == null || mod.Count < 2 || mod.Count != game.Count)
                return false;

            if (mod[0].Shape == game[0].Shape)
                return false;
            for (int i = 1; i < mod.Count; i++)
            {
                if (mod[i].Shape != game[i].Shape)
                    return false;
            }
            return true;
        }

        // gives every LOD the sections, bones and buffer sizes of LOD0; each LOD keeps its own chunk id, names and flags
        public static Fix CopyLod0(byte[] res, byte[] meta)
        {
            List<Lod> lods = ReadLods(res, meta, out long dataEnd);
            if (lods == null || lods.Count < 2)
                return null;

            Lod first = lods[0];
            if (BitConverter.ToInt32(res, (int)first.Offset + 84) != 0)
                return null;

            List<uint> relocs = new List<uint>();
            HashSet<uint> relocSet = new HashSet<uint>();
            for (long p = dataEnd; p < res.Length; p += 4)
            {
                uint slot = BitConverter.ToUInt32(res, (int)p);
                if (relocSet.Add(slot))
                    relocs.Add(slot);
            }

            byte[] output = (byte[])res.Clone();
            List<byte> extra = new List<byte>();

            long Append(byte[] data, long from, long count)
            {
                long position = dataEnd + extra.Count;
                for (long i = 0; i < count; i++)
                    extra.Add(data[from + i]);
                while ((dataEnd + extra.Count) % 16 != 0)
                    extra.Add(0);
                return position;
            }

            void SetPointer(long slot, long value)
            {
                Array.Copy(BitConverter.GetBytes(value), 0, output, slot, 8);
                if (value != 0 && relocSet.Add((uint)slot))
                    relocs.Add((uint)slot);
                else if (value == 0 && relocSet.Remove((uint)slot))
                    relocs.Remove((uint)slot);
            }

            // pointers inside appended data are fixed up once it is joined to the output
            List<KeyValuePair<long, long>> extraPointers = new List<KeyValuePair<long, long>>();

            Fix fix = new Fix { Lod0Chunk = first.Chunk };
            int sectionTotal = first.SectionCount;

            for (int l = 1; l < lods.Count; l++)
            {
                Lod lod = lods[l];
                int o = (int)lod.Offset;

                // section bone lists, then the sections pointing at them
                long[] boneLists = new long[first.SectionCount];
                for (int s = 0; s < first.SectionCount; s++)
                {
                    long section = first.Sections + s * SectionSize;
                    int boneCount = res[section + 39];
                    long boneList = BitConverter.ToInt64(res, (int)section + 40);
                    boneLists[s] = (boneCount > 0 && boneList > 0) ? Append(res, boneList, boneCount * 2) : 0;
                }

                long sections = Append(res, first.Sections, first.SectionCount * SectionSize);
                foreach (uint reloc in relocs.ToList())
                {
                    if (reloc < first.Sections || reloc >= first.Sections + first.SectionCount * SectionSize)
                        continue;
                    long copy = sections + (reloc - first.Sections);
                    long target = BitConverter.ToInt64(res, (int)reloc);
                    int s = (int)((reloc - first.Sections) / SectionSize);
                    if ((reloc - first.Sections) % SectionSize == 40 && boneLists[s] != 0)
                        target = boneLists[s];
                    extraPointers.Add(new KeyValuePair<long, long>(copy, target));
                }

                Array.Copy(res, first.Offset + 8, output, o + 8, 4);
                SetPointer(o + 12, sections);

                for (int c = 0; c < CategoryCount; c++)
                {
                    int count = BitConverter.ToInt32(res, (int)first.Offset + 20 + c * 12);
                    Array.Copy(BitConverter.GetBytes(count), 0, output, o + 20 + c * 12, 4);
                    if (count > 0)
                        SetPointer(o + 24 + c * 12, Append(res, BitConverter.ToInt64(res, (int)first.Offset + 24 + c * 12), count));
                }

                // index format, index and vertex buffer sizes, adjacency size
                Array.Copy(res, first.Offset + 72, output, o + 72, 16);

                uint bones = BitConverter.ToUInt32(res, (int)first.Offset + 152);
                Array.Copy(BitConverter.GetBytes(bones), 0, output, o + 152, 4);
                for (int slot = 156; slot <= 164; slot += 8)
                {
                    long array = BitConverter.ToInt64(res, (int)first.Offset + slot);
                    SetPointer(o + slot, (bones > 0 && array > 0) ? Append(res, array, bones * 4) : 0);
                }

                sectionTotal += first.SectionCount;
                if (lod.Chunk != first.Chunk && !fix.LodChunks.Contains(lod.Chunk))
                    fix.LodChunks.Add(lod.Chunk);
            }

            Array.Copy(BitConverter.GetBytes((ushort)sectionTotal), 0, output, 110, 2);

            byte[] joined = new byte[dataEnd + extra.Count + relocs.Count * 4];
            Array.Copy(output, joined, dataEnd);
            extra.CopyTo(joined, (int)dataEnd);
            foreach (KeyValuePair<long, long> pointer in extraPointers)
            {
                Array.Copy(BitConverter.GetBytes(pointer.Value), 0, joined, pointer.Key, 8);
                relocs.Add((uint)pointer.Key);
            }
            Array.Resize(ref joined, (int)(dataEnd + extra.Count + relocs.Count * 4));
            for (int i = 0; i < relocs.Count; i++)
                Array.Copy(BitConverter.GetBytes(relocs[i]), 0, joined, dataEnd + extra.Count + i * 4, 4);

            fix.Res = joined;
            fix.Meta = (byte[])meta.Clone();
            Array.Copy(BitConverter.GetBytes((uint)(dataEnd + extra.Count)), 0, fix.Meta, 0, 4);
            Array.Copy(BitConverter.GetBytes((uint)(relocs.Count * 4)), 0, fix.Meta, 8, 4);
            return fix;
        }

        // null unless this is a DAI skinned MeshSet with no inline data that reads cleanly
        private static List<Lod> ReadLods(byte[] res, byte[] meta, out long dataEnd)
        {
            dataEnd = 0;
            if (res == null || meta == null || meta.Length < 12 || res.Length < 112)
                return null;

            dataEnd = BitConverter.ToUInt32(meta, 0);
            long inlineSize = BitConverter.ToUInt32(meta, 4);
            long relocSize = BitConverter.ToUInt32(meta, 8);
            if (inlineSize != 0 || dataEnd < 112 || dataEnd + relocSize != res.Length || relocSize % 4 != 0)
                return null;

            int lodCount = BitConverter.ToUInt16(res, 108);
            if (lodCount < 1 || lodCount > 6)
                return null;

            List<Lod> lods = new List<Lod>();
            for (int i = 0; i < lodCount; i++)
            {
                long offset = BitConverter.ToInt64(res, 32 + i * 8);
                if (offset < 112 || offset + LodSize > dataEnd)
                    return null;

                Lod lod = new Lod
                {
                    Offset = offset,
                    Type = BitConverter.ToUInt32(res, (int)offset),
                    SectionCount = (int)BitConverter.ToUInt32(res, (int)offset + 8),
                    Sections = BitConverter.ToInt64(res, (int)offset + 12)
                };
                if (lod.Type != 1 || lod.SectionCount < 1 || lod.SectionCount > 255 || lod.Sections < 112 || lod.Sections + lod.SectionCount * SectionSize > dataEnd)
                    return null;

                byte[] guid = new byte[16];
                Array.Copy(res, offset + 88, guid, 0, 16);
                lod.Chunk = new Guid(guid);
                if (lod.Chunk == Guid.Empty)
                    return null;

                for (int c = 0; c < CategoryCount; c++)
                {
                    int count = BitConverter.ToInt32(res, (int)offset + 20 + c * 12);
                    long array = BitConverter.ToInt64(res, (int)offset + 24 + c * 12);
                    if (count < 0 || (count > 0 && (array < 112 || array + count > dataEnd)))
                        return null;
                }

                uint bones = BitConverter.ToUInt32(res, (int)offset + 152);
                for (int slot = 156; slot <= 164; slot += 8)
                {
                    long array = BitConverter.ToInt64(res, (int)offset + slot);
                    if (bones > 1024 || (bones > 0 && array != 0 && (array < 112 || array + bones * 4 > dataEnd)))
                        return null;
                }

                // what is drawn: buffer sizes and each section's triangles, vertices, material and stride
                List<string> shape = new List<string>
                {
                    BitConverter.ToUInt32(res, (int)offset + 76) + "/" + BitConverter.ToUInt32(res, (int)offset + 80)
                };
                for (int s = 0; s < lod.SectionCount; s++)
                {
                    long section = lod.Sections + s * SectionSize;
                    int boneCount = res[section + 39];
                    long boneList = BitConverter.ToInt64(res, (int)section + 40);
                    if (boneCount > 0 && (boneList < 112 || boneList + boneCount * 2 > dataEnd))
                        return null;
                    shape.Add(BitConverter.ToUInt32(res, (int)section + 20) + "," + BitConverter.ToUInt32(res, (int)section + 32)
                        + "," + BitConverter.ToInt32(res, (int)section + 16) + "," + res[section + 36]);
                }
                lod.Shape = string.Join(";", shape);
                lods.Add(lod);
            }
            return lods;
        }
    }
}
