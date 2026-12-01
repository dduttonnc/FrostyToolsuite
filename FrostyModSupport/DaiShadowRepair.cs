using System;
using System.Collections.Generic;

namespace Frosty.ModSupport
{
    // [DAI fix] the Editor's mesh import puts the whole outfit into one shadow section; with too many bones in it the game stretches the shadow
    internal static class DaiShadowRepair
    {
        // most bones seen working in one section in game
        public const int MaxBones = 63;

        private const int LodHeaderSize = 0x70;
        private const int SectionSize = 0xC0;
        private const int ShadowCategory = 3;

        public class Result
        {
            public byte[] Res;
            public byte[] Meta;
            public Dictionary<Guid, byte[]> Chunks = new Dictionary<Guid, byte[]>();
            public int Sections;
            public int BonesBefore;
            public int BonesAfter;
        }

        private class Section
        {
            public long Offset;
            public uint Primitives, StartIndex, VertexOffset, VertexCount;
            public int Stride, PrimitiveType, BonesPerVertex, BoneCount;
            public long BoneListOffset;
            public bool Unnamed;
        }

        private class Patch
        {
            public long SectionOffset;
            public uint Primitives, StartIndex, VertexOffset, VertexCount;
            public ushort[] Bones;
        }

        private class Bin
        {
            public int FirstTriangle, EndTriangle;
            public uint FirstVertex, EndVertex;
            public ulong[] Bones;
        }

        // null when the mesh needs no repair or can't be repaired safely; getChunk gives a chunk's whole uncompressed data or null
        // unrepairedBones: most bones in a shadow section that is over the limit and was left as it is
        public static Result Repair(byte[] res, byte[] meta, Func<Guid, byte[]> getChunk, out int unrepairedBones)
        {
            unrepairedBones = 0;
            if (res == null || meta == null || meta.Length < 12)
                return null;

            long dataEnd = BitConverter.ToUInt32(meta, 0);
            long inlineSize = BitConverter.ToUInt32(meta, 4);
            long relocSize = BitConverter.ToUInt32(meta, 8);
            if (inlineSize != 0 || dataEnd < 0x60 || dataEnd + relocSize != res.Length || relocSize % 4 != 0)
                return null;

            Result result = new Result();
            List<Patch> patches = new List<Patch>();

            for (int lodIndex = 0; lodIndex < 6; lodIndex++)
            {
                long lod = BitConverter.ToInt64(res, 32 + lodIndex * 8);
                if (lod == 0)
                    continue;
                if (lod < 0 || lod + LodHeaderSize > dataEnd)
                    return null;
                if (BitConverter.ToUInt32(res, (int)lod) != 1)
                    continue;

                uint sectionCount = BitConverter.ToUInt32(res, (int)lod + 8);
                long sectionsOffset = BitConverter.ToInt64(res, (int)lod + 12);
                int shadowCount = BitConverter.ToInt32(res, (int)lod + 20 + ShadowCategory * 12);
                long shadowOffset = BitConverter.ToInt64(res, (int)lod + 24 + ShadowCategory * 12);
                if (sectionCount == 0 || sectionCount > 255 || sectionsOffset <= 0 || sectionsOffset + sectionCount * SectionSize > dataEnd)
                    return null;
                if (shadowCount <= 0 || shadowOffset <= 0 || shadowOffset + shadowCount > dataEnd)
                    continue;

                List<Section> shadows = new List<Section>();
                for (int i = 0; i < shadowCount; i++)
                {
                    int index = res[shadowOffset + i];
                    if (index >= sectionCount)
                        return null;

                    Section section = ReadSection(res, sectionsOffset + index * SectionSize, dataEnd);
                    if (section == null)
                        return null;
                    if (section.Unnamed)
                        shadows.Add(section);
                }

                int indexFormat = BitConverter.ToInt32(res, (int)lod + 72);
                uint indexBufferSize = BitConverter.ToUInt32(res, (int)lod + 76);
                uint vertexBufferSize = BitConverter.ToUInt32(res, (int)lod + 80);
                byte[] guidBytes = new byte[16];
                Array.Copy(res, lod + 88, guidBytes, 0, 16);
                Guid chunkId = new Guid(guidBytes);

                byte[] chunk = null;
                bool changed = false;

                foreach (Section section in shadows)
                {
                    if (section.Primitives == 0 || section.VertexCount == 0 || section.BoneCount <= MaxBones)
                        continue;

                    List<Section> spare = shadows.FindAll(s => s != section && s.Primitives == 0 && s.VertexCount == 0
                        && s.Stride == section.Stride && s.PrimitiveType == section.PrimitiveType && s.BonesPerVertex == section.BonesPerVertex
                        && SameBytes(res, s.Offset + 48, section.Offset + 48, 76));
                    if (spare.Count == 0 || chunkId == Guid.Empty || (indexFormat != 0 && indexFormat != 1))
                    {
                        unrepairedBones = Math.Max(unrepairedBones, section.BoneCount);
                        continue;
                    }

                    if (chunk == null)
                    {
                        // two LODs on one chunk can't both be rewritten, so the mesh is left alone
                        if (result.Chunks.ContainsKey(chunkId))
                        {
                            unrepairedBones = Math.Max(unrepairedBones, section.BoneCount);
                            return null;
                        }

                        byte[] original = getChunk(chunkId);
                        if (original == null || original.Length < (long)vertexBufferSize + indexBufferSize)
                        {
                            unrepairedBones = Math.Max(unrepairedBones, section.BoneCount);
                            break;
                        }
                        chunk = (byte[])original.Clone();
                    }

                    List<Bin> bins = Split(res, section, chunk, vertexBufferSize, indexBufferSize, indexFormat == 0 ? 2 : 4, spare.Count + 1);
                    if (bins == null)
                    {
                        unrepairedBones = Math.Max(unrepairedBones, section.BoneCount);
                        continue;
                    }

                    // the biggest part stays in the section it was in
                    Bin biggest = bins[0];
                    foreach (Bin bin in bins)
                    {
                        if (bin.EndTriangle - bin.FirstTriangle > biggest.EndTriangle - biggest.FirstTriangle)
                            biggest = bin;
                    }
                    bins.Remove(biggest);
                    bins.Insert(0, biggest);

                    result.BonesBefore = Math.Max(result.BonesBefore, section.BoneCount);
                    for (int i = 0; i < bins.Count; i++)
                    {
                        Section target = (i == 0) ? section : spare[i - 1];
                        Bin bin = bins[i];
                        List<ushort> bones = new List<ushort>();
                        for (int b = 0; b < section.BoneCount; b++)
                        {
                            if (Has(bin.Bones, b))
                                bones.Add(BitConverter.ToUInt16(res, (int)section.BoneListOffset + b * 2));
                        }

                        patches.Add(new Patch
                        {
                            SectionOffset = target.Offset,
                            Primitives = (uint)(bin.EndTriangle - bin.FirstTriangle),
                            StartIndex = section.StartIndex + (uint)bin.FirstTriangle * 3,
                            VertexOffset = section.VertexOffset + bin.FirstVertex * (uint)section.Stride,
                            VertexCount = bin.EndVertex - bin.FirstVertex,
                            Bones = bones.ToArray()
                        });
                        result.BonesAfter = Math.Max(result.BonesAfter, bones.Count);

                        // a slot used here can't be offered to the next section
                        target.Primitives = uint.MaxValue;
                    }

                    result.Sections++;
                    changed = true;
                }

                if (changed)
                    result.Chunks[chunkId] = chunk;
            }

            if (patches.Count == 0)
                return null;

            WriteRes(res, meta, dataEnd, patches, result);
            return result;
        }

        private static Section ReadSection(byte[] res, long offset, long dataEnd)
        {
            Section section = new Section
            {
                Offset = offset,
                Primitives = BitConverter.ToUInt32(res, (int)offset + 20),
                StartIndex = BitConverter.ToUInt32(res, (int)offset + 24),
                VertexOffset = BitConverter.ToUInt32(res, (int)offset + 28),
                VertexCount = BitConverter.ToUInt32(res, (int)offset + 32),
                Stride = res[offset + 36],
                PrimitiveType = res[offset + 37],
                BonesPerVertex = res[offset + 38],
                BoneCount = res[offset + 39],
                BoneListOffset = BitConverter.ToInt64(res, (int)offset + 40)
            };

            long nameOffset = BitConverter.ToInt64(res, (int)offset + 8);
            if (nameOffset < 0 || nameOffset >= dataEnd)
                return null;
            if (section.BoneCount > 0 && (section.BoneListOffset <= 0 || section.BoneListOffset + section.BoneCount * 2 > dataEnd))
                return null;

            section.Unnamed = nameOffset == 0 || res[nameOffset] == 0;
            return section;
        }

        // Cuts the section where its triangles stop sharing vertices, then groups the pieces so that the largest bone list is as small as it can be.
        private static List<Bin> Split(byte[] res, Section section, byte[] chunk, uint vertexBufferSize, uint indexBufferSize, int indexSize, int maxBins)
        {
            int indices = -1, weights = -1, indices2 = -1, weights2 = -1;
            for (int i = 0; i < 16; i++)
            {
                long element = section.Offset + 48 + i * 4;
                int usage = res[element], format = res[element + 1], offset = res[element + 2], stream = res[element + 3];
                if (usage < 2 || usage > 5)
                    continue;
                if (stream != 0 || offset + 4 > section.Stride)
                    return null;

                // bone indices are four bytes, weights four normalized bytes
                bool isIndex = usage == 2 || usage == 3;
                if (isIndex ? (format != 0x0A && format != 0x0C) : (format != 0x0B && format != 0x0D))
                    return null;

                if (usage == 2) indices = offset;
                else if (usage == 3) indices2 = offset;
                else if (usage == 4) weights = offset;
                else weights2 = offset;
            }
            if (indices < 0 || weights < 0 || (indices2 < 0) != (weights2 < 0) || section.PrimitiveType != 3)
                return null;

            long vertexStart = section.VertexOffset;
            long indexStart = (long)vertexBufferSize + (long)section.StartIndex * indexSize;
            long triangles = section.Primitives;
            if (vertexStart + (long)section.VertexCount * section.Stride > vertexBufferSize
                || indexStart + triangles * 3 * indexSize > (long)vertexBufferSize + indexBufferSize
                || triangles > int.MaxValue / 3)
                return null;

            // the highest vertex used up to each triangle
            uint[] highest = new uint[triangles];
            uint running = 0;
            for (int t = 0; t < triangles; t++)
            {
                for (int k = 0; k < 3; k++)
                {
                    uint index = ReadIndex(chunk, indexStart + (t * 3 + k) * indexSize, indexSize);
                    if (index >= section.VertexCount)
                        return null;
                    running = Math.Max(running, index);
                }
                highest[t] = running;
            }

            // a cut is allowed before a triangle when everything from there on only uses higher vertices
            List<Bin> pieces = new List<Bin>();
            uint lowest = uint.MaxValue;
            int end = (int)triangles;
            uint endVertex = section.VertexCount;
            for (int t = (int)triangles - 1; t >= 0; t--)
            {
                for (int k = 0; k < 3; k++)
                    lowest = Math.Min(lowest, ReadIndex(chunk, indexStart + (t * 3 + k) * indexSize, indexSize));

                if (t == 0 || lowest > highest[t - 1])
                {
                    uint firstVertex = (t == 0) ? 0 : lowest;
                    pieces.Add(new Bin { FirstTriangle = t, EndTriangle = end, FirstVertex = firstVertex, EndVertex = endVertex, Bones = new ulong[4] });
                    end = t;
                    endVertex = firstVertex;
                }
            }
            pieces.Reverse();
            if (pieces.Count < 2)
                return null;

            int largestPiece = 0;
            foreach (Bin piece in pieces)
            {
                for (uint v = piece.FirstVertex; v < piece.EndVertex; v++)
                {
                    long vertex = vertexStart + (long)v * section.Stride;
                    for (int k = 0; k < 4; k++)
                    {
                        if (chunk[vertex + weights + k] != 0 && !Mark(piece.Bones, chunk[vertex + indices + k], section.BoneCount))
                            return null;
                        if (indices2 >= 0 && chunk[vertex + weights2 + k] != 0 && !Mark(piece.Bones, chunk[vertex + indices2 + k], section.BoneCount))
                            return null;
                    }
                }
                largestPiece = Math.Max(largestPiece, Count(piece.Bones));
            }

            List<Bin> bins = null;
            for (int limit = largestPiece; limit < section.BoneCount; limit++)
            {
                bins = Group(pieces, limit);
                if (bins.Count <= maxBins)
                    break;
                bins = null;
            }
            if (bins == null || bins.Count < 2)
                return null;

            foreach (Bin bin in bins)
            {
                byte[] map = new byte[256];
                int next = 0;
                for (int b = 0; b < section.BoneCount; b++)
                {
                    if (Has(bin.Bones, b))
                        map[b] = (byte)next++;
                }

                // unused slots point at a bone the new list has
                for (uint v = bin.FirstVertex; v < bin.EndVertex; v++)
                {
                    long vertex = vertexStart + (long)v * section.Stride;
                    for (int k = 0; k < 4; k++)
                    {
                        chunk[vertex + indices + k] = map[chunk[vertex + indices + k]];
                        if (indices2 >= 0)
                            chunk[vertex + indices2 + k] = map[chunk[vertex + indices2 + k]];
                    }
                }

                // indices count from the section's own first vertex
                if (bin.FirstVertex != 0)
                {
                    for (long i = bin.FirstTriangle * 3L; i < bin.EndTriangle * 3L; i++)
                    {
                        long position = indexStart + i * indexSize;
                        WriteIndex(chunk, position, indexSize, ReadIndex(chunk, position, indexSize) - bin.FirstVertex);
                    }
                }
            }

            return bins;
        }

        private static List<Bin> Group(List<Bin> pieces, int limit)
        {
            List<Bin> bins = new List<Bin>();
            Bin current = null;
            foreach (Bin piece in pieces)
            {
                if (current != null)
                {
                    ulong[] joined = new ulong[4];
                    for (int i = 0; i < 4; i++)
                        joined[i] = current.Bones[i] | piece.Bones[i];

                    if (Count(joined) <= limit)
                    {
                        current.EndTriangle = piece.EndTriangle;
                        current.EndVertex = piece.EndVertex;
                        current.Bones = joined;
                        continue;
                    }
                }

                current = new Bin { FirstTriangle = piece.FirstTriangle, EndTriangle = piece.EndTriangle, FirstVertex = piece.FirstVertex, EndVertex = piece.EndVertex, Bones = (ulong[])piece.Bones.Clone() };
                bins.Add(current);
            }
            return bins;
        }

        // New bone lists go between the mesh data and its pointer table; the old lists stay where they are, unused.
        private static void WriteRes(byte[] res, byte[] meta, long dataEnd, List<Patch> patches, Result result)
        {
            List<byte> lists = new List<byte>();
            long[] listOffsets = new long[patches.Count];
            for (int i = 0; i < patches.Count; i++)
            {
                listOffsets[i] = dataEnd + lists.Count;
                foreach (ushort bone in patches[i].Bones)
                    lists.AddRange(BitConverter.GetBytes(bone));
                while (lists.Count % 16 != 0)
                    lists.Add(0);
            }

            List<uint> pointers = new List<uint>();
            for (long i = dataEnd; i < res.Length; i += 4)
                pointers.Add(BitConverter.ToUInt32(res, (int)i));
            foreach (Patch patch in patches)
            {
                uint pointer = (uint)(patch.SectionOffset + 40);
                if (!pointers.Contains(pointer))
                    pointers.Add(pointer);
            }

            byte[] output = new byte[dataEnd + lists.Count + pointers.Count * 4];
            Array.Copy(res, output, dataEnd);
            lists.CopyTo(output, (int)dataEnd);
            for (int i = 0; i < pointers.Count; i++)
                Array.Copy(BitConverter.GetBytes(pointers[i]), 0, output, dataEnd + lists.Count + i * 4, 4);

            for (int i = 0; i < patches.Count; i++)
            {
                Patch patch = patches[i];
                int section = (int)patch.SectionOffset;
                Array.Copy(BitConverter.GetBytes(patch.Primitives), 0, output, section + 20, 4);
                Array.Copy(BitConverter.GetBytes(patch.StartIndex), 0, output, section + 24, 4);
                Array.Copy(BitConverter.GetBytes(patch.VertexOffset), 0, output, section + 28, 4);
                Array.Copy(BitConverter.GetBytes(patch.VertexCount), 0, output, section + 32, 4);
                output[section + 39] = (byte)patch.Bones.Length;
                Array.Copy(BitConverter.GetBytes(listOffsets[i]), 0, output, section + 40, 8);
            }

            byte[] newMeta = (byte[])meta.Clone();
            Array.Copy(BitConverter.GetBytes((uint)(dataEnd + lists.Count)), 0, newMeta, 0, 4);
            Array.Copy(BitConverter.GetBytes((uint)(pointers.Count * 4)), 0, newMeta, 8, 4);

            result.Res = output;
            result.Meta = newMeta;
        }

        private static uint ReadIndex(byte[] data, long position, int size)
        {
            return size == 2 ? BitConverter.ToUInt16(data, (int)position) : BitConverter.ToUInt32(data, (int)position);
        }

        private static void WriteIndex(byte[] data, long position, int size, uint value)
        {
            data[position] = (byte)value;
            data[position + 1] = (byte)(value >> 8);
            if (size == 4)
            {
                data[position + 2] = (byte)(value >> 16);
                data[position + 3] = (byte)(value >> 24);
            }
        }

        private static bool SameBytes(byte[] data, long a, long b, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (data[a + i] != data[b + i])
                    return false;
            }
            return true;
        }

        private static bool Mark(ulong[] set, int bone, int boneCount)
        {
            if (bone >= boneCount)
                return false;
            set[bone >> 6] |= 1UL << (bone & 63);
            return true;
        }

        private static bool Has(ulong[] set, int bone) => (set[bone >> 6] & (1UL << (bone & 63))) != 0;

        private static int Count(ulong[] set)
        {
            int count = 0;
            foreach (ulong part in set)
            {
                for (ulong bits = part; bits != 0; bits &= bits - 1)
                    count++;
            }
            return count;
        }
    }
}
