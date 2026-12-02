using System;
using System.Collections.Generic;
using System.Linq;

namespace Frosty.ModSupport
{
    // [DAI fix] the Editor's mesh import can put a whole outfit into one section; with too many bones in it the game stretches the shadow or shoots parts out into spikes
    internal static class DaiShadowRepair
    {
        // most bones seen working in one section in game
        public const int MaxBones = 63;

        private const int LodHeaderSize = 0x70;
        private const int SectionSize = 0xC0;
        private const int CategoryCount = 4;

        public class Result
        {
            public byte[] Res;
            public byte[] Meta;
            public Dictionary<Guid, byte[]> Chunks = new Dictionary<Guid, byte[]>();
            public int Sections;
            public int Folded;
            public int BonesBefore;
            public int BonesAfter;
            public int ShadowBonesBefore;
            public int ShadowBonesAfter;
        }

        private class Section
        {
            public long Offset;
            public uint Primitives, StartIndex, VertexOffset, VertexCount;
            public int Stride, PrimitiveType, BonesPerVertex, BoneCount;
            public long BoneListOffset, NameOffset;
            public int MaterialId, Categories;
            public bool Unnamed;
        }

        private class Layout
        {
            public int Indices = -1, Weights = -1, Indices2 = -1, Weights2 = -1;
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
        // unrepairedBones: most bones in a section that is over the limit and was left as it is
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
                if (sectionCount == 0 || sectionCount > 255 || sectionsOffset <= 0 || sectionsOffset + sectionCount * SectionSize > dataEnd)
                    return null;

                List<Section> sections = new List<Section>();
                for (int i = 0; i < sectionCount; i++)
                {
                    Section section = ReadSection(res, sectionsOffset + i * SectionSize, dataEnd);
                    if (section == null)
                        return null;
                    sections.Add(section);
                }

                // the categories each section is drawn in; a split part must be drawn in the same ones
                for (int category = 0; category < CategoryCount; category++)
                {
                    int count = BitConverter.ToInt32(res, (int)lod + 20 + category * 12);
                    long offset = BitConverter.ToInt64(res, (int)lod + 24 + category * 12);
                    if (count <= 0)
                        continue;
                    if (offset <= 0 || offset + count > dataEnd)
                        return null;
                    for (int i = 0; i < count; i++)
                    {
                        int index = res[offset + i];
                        if (index >= sectionCount)
                            return null;
                        sections[index].Categories |= 1 << category;
                    }
                }

                int indexFormat = BitConverter.ToInt32(res, (int)lod + 72);
                uint indexBufferSize = BitConverter.ToUInt32(res, (int)lod + 76);
                uint vertexBufferSize = BitConverter.ToUInt32(res, (int)lod + 80);
                byte[] guidBytes = new byte[16];
                Array.Copy(res, lod + 88, guidBytes, 0, 16);
                Guid chunkId = new Guid(guidBytes);

                byte[] chunk = null;
                bool changed = false;

                foreach (Section section in sections.ToList())
                {
                    if (section.Primitives == 0 || section.VertexCount == 0 || section.BoneCount <= MaxBones || section.Categories == 0)
                        continue;

                    bool shadow = section.Unnamed;
                    if (shadow)
                        result.ShadowBonesBefore = Math.Max(result.ShadowBonesBefore, section.BoneCount);
                    else
                        result.BonesBefore = Math.Max(result.BonesBefore, section.BoneCount);

                    // vertices another section also draws can't be changed for this one alone
                    long start = section.VertexOffset, end = start + (long)section.VertexCount * section.Stride;
                    bool shared = sections.Exists(s => s != section && s.VertexCount != 0 && s.Primitives != 0 && s.Primitives != uint.MaxValue
                        && s.VertexOffset < end && s.VertexOffset + (long)s.VertexCount * s.Stride > start);

                    if (shared || chunkId == Guid.Empty || (indexFormat != 0 && indexFormat != 1) || !ReadLayout(res, section, out Layout layout))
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

                    // the game's own spare: an empty section with the same name, material and vertex layout, drawn in the same places
                    List<Section> spare = sections.FindAll(s => s != section && s.Primitives == 0 && s.VertexCount == 0
                        && s.Unnamed == section.Unnamed && s.Categories == section.Categories && s.MaterialId == section.MaterialId
                        && s.Stride == section.Stride && s.PrimitiveType == section.PrimitiveType && s.BonesPerVertex == section.BonesPerVertex
                        && SameBytes(res, s.Offset + 48, section.Offset + 48, 76) && SameName(res, s, section));

                    List<Bin> bins = spare.Count == 0 ? null : Split(res, section, layout, chunk, vertexBufferSize, indexBufferSize, indexFormat == 0 ? 2 : 4, spare.Count + 1);
                    List<Patch> parts = new List<Patch>();
                    Patch[] pair = null;
                    if (bins != null)
                    {
                        // the biggest part stays in the section it was in
                        Bin biggest = bins[0];
                        foreach (Bin bin in bins)
                        {
                            if (bin.EndTriangle - bin.FirstTriangle > biggest.EndTriangle - biggest.FirstTriangle)
                                biggest = bin;
                        }
                        bins.Remove(biggest);
                        bins.Insert(0, biggest);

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

                            parts.Add(new Patch
                            {
                                SectionOffset = target.Offset,
                                Primitives = (uint)(bin.EndTriangle - bin.FirstTriangle),
                                StartIndex = section.StartIndex + (uint)bin.FirstTriangle * 3,
                                VertexOffset = section.VertexOffset + bin.FirstVertex * (uint)section.Stride,
                                VertexCount = bin.EndVertex - bin.FirstVertex,
                                Bones = bones.ToArray()
                            });

                            // a slot used here can't be offered to the next section
                            target.Primitives = uint.MaxValue;
                        }
                        result.Sections++;
                    }
                    else if (spare.Count != 0 && (pair = SplitSameVertices(res, section, spare[0], layout, chunk, vertexBufferSize, indexBufferSize, indexFormat == 0 ? 2 : 4)) != null)
                    {
                        parts.AddRange(pair);
                        spare[0].Primitives = uint.MaxValue;
                        section.Primitives = uint.MaxValue;
                        result.Sections++;
                    }
                    else
                    {
                        ushort[] bones = new ushort[section.BoneCount];
                        for (int b = 0; b < bones.Length; b++)
                            bones[b] = BitConverter.ToUInt16(res, (int)section.BoneListOffset + b * 2);

                        parts.Add(new Patch
                        {
                            SectionOffset = section.Offset,
                            Primitives = section.Primitives,
                            StartIndex = section.StartIndex,
                            VertexOffset = section.VertexOffset,
                            VertexCount = section.VertexCount,
                            Bones = bones
                        });
                    }

                    // no spare section, or a part still over the limit: the least used bones go to bones the vertices already have
                    bool repaired = bins != null || pair != null;
                    foreach (Patch part in parts)
                    {
                        if (part.Bones.Length > MaxBones)
                        {
                            ushort[] kept = Fold(chunk, part, section.Stride, layout);
                            if (kept == null)
                                unrepairedBones = Math.Max(unrepairedBones, part.Bones.Length);
                            else
                            {
                                part.Bones = kept;
                                result.Folded++;
                                repaired = true;
                            }
                        }

                        if (shadow)
                            result.ShadowBonesAfter = Math.Max(result.ShadowBonesAfter, part.Bones.Length);
                        else
                            result.BonesAfter = Math.Max(result.BonesAfter, part.Bones.Length);
                    }

                    if (!repaired)
                        continue;
                    patches.AddRange(parts);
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
                BoneListOffset = BitConverter.ToInt64(res, (int)offset + 40),
                NameOffset = BitConverter.ToInt64(res, (int)offset + 8),
                MaterialId = BitConverter.ToInt32(res, (int)offset + 16)
            };

            long nameOffset = section.NameOffset;
            if (nameOffset < 0 || nameOffset >= dataEnd)
                return null;
            if (section.BoneCount > 0 && (section.BoneListOffset <= 0 || section.BoneListOffset + section.BoneCount * 2 > dataEnd))
                return null;

            section.Unnamed = nameOffset == 0 || res[nameOffset] == 0;
            return section;
        }

        // bone indices are four bytes, weights four normalized bytes, all in the first stream
        private static bool ReadLayout(byte[] res, Section section, out Layout layout)
        {
            layout = new Layout();
            for (int i = 0; i < 16; i++)
            {
                long element = section.Offset + 48 + i * 4;
                int usage = res[element], format = res[element + 1], offset = res[element + 2], stream = res[element + 3];
                if (usage < 2 || usage > 5)
                    continue;
                if (stream != 0 || offset + 4 > section.Stride)
                    return false;

                bool isIndex = usage == 2 || usage == 3;
                if (isIndex ? (format != 0x0A && format != 0x0C) : (format != 0x0B && format != 0x0D))
                    return false;

                if (usage == 2) layout.Indices = offset;
                else if (usage == 3) layout.Indices2 = offset;
                else if (usage == 4) layout.Weights = offset;
                else layout.Weights2 = offset;
            }
            return layout.Indices >= 0 && layout.Weights >= 0 && (layout.Indices2 < 0) == (layout.Weights2 < 0) && section.PrimitiveType == 3;
        }

        private static bool SameName(byte[] res, Section a, Section b)
        {
            if (a.Unnamed || b.Unnamed)
                return a.Unnamed == b.Unnamed;
            for (long i = 0; a.NameOffset + i < res.Length && b.NameOffset + i < res.Length; i++)
            {
                if (res[a.NameOffset + i] != res[b.NameOffset + i])
                    return false;
                if (res[a.NameOffset + i] == 0)
                    return true;
            }
            return false;
        }

        // Cuts the section where its triangles stop sharing vertices, then groups the pieces so that the largest bone list is as small as it can be.
        private static List<Bin> Split(byte[] res, Section section, Layout layout, byte[] chunk, uint vertexBufferSize, uint indexBufferSize, int indexSize, int maxBins)
        {
            int indices = layout.Indices, weights = layout.Weights, indices2 = layout.Indices2, weights2 = layout.Weights2;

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

        // No clean cut: the triangles that touch the dropped bones go to the spare section, which draws from the same vertices.
        // Bones both parts use get the same slot in both bone lists, so the shared vertices are right in either.
        private static Patch[] SplitSameVertices(byte[] res, Section section, Section spare, Layout layout, byte[] chunk, uint vertexBufferSize, uint indexBufferSize, int indexSize)
        {
            int count = section.BoneCount;
            long vertexStart = section.VertexOffset;
            long indexStart = (long)vertexBufferSize + (long)section.StartIndex * indexSize;
            long triangles = section.Primitives;
            if (vertexStart + (long)section.VertexCount * section.Stride > vertexBufferSize
                || indexStart + triangles * 3 * indexSize > (long)vertexBufferSize + indexBufferSize
                || triangles > int.MaxValue / 3)
                return null;

            int[] slots = layout.Indices2 >= 0 ? new[] { layout.Indices, layout.Indices + 1, layout.Indices + 2, layout.Indices + 3, layout.Indices2, layout.Indices2 + 1, layout.Indices2 + 2, layout.Indices2 + 3 }
                : new[] { layout.Indices, layout.Indices + 1, layout.Indices + 2, layout.Indices + 3 };
            int[] weightOf = layout.Indices2 >= 0 ? new[] { layout.Weights, layout.Weights + 1, layout.Weights + 2, layout.Weights + 3, layout.Weights2, layout.Weights2 + 1, layout.Weights2 + 2, layout.Weights2 + 3 }
                : new[] { layout.Weights, layout.Weights + 1, layout.Weights + 2, layout.Weights + 3 };

            ulong[][] vertexBones = new ulong[section.VertexCount][];
            for (uint v = 0; v < section.VertexCount; v++)
            {
                long vertex = vertexStart + (long)v * section.Stride;
                vertexBones[v] = new ulong[4];
                for (int k = 0; k < slots.Length; k++)
                {
                    if (chunk[vertex + weightOf[k]] != 0 && !Mark(vertexBones[v], chunk[vertex + slots[k]], count))
                        return null;
                }
            }

            uint[] index = new uint[triangles * 3];
            ulong[][] triangleBones = new ulong[triangles][];
            ulong[][] near = new ulong[count][];
            int[] touching = new int[count];
            for (int b = 0; b < count; b++)
                near[b] = new ulong[4];
            for (int t = 0; t < triangles; t++)
            {
                ulong[] bones = new ulong[4];
                for (int k = 0; k < 3; k++)
                {
                    uint i = ReadIndex(chunk, indexStart + (t * 3 + k) * indexSize, indexSize);
                    if (i >= section.VertexCount)
                        return null;
                    index[t * 3 + k] = i;
                    for (int w = 0; w < 4; w++)
                        bones[w] |= vertexBones[i][w];
                }
                triangleBones[t] = bones;
                for (int b = 0; b < count; b++)
                {
                    if (Has(bones, b))
                    {
                        touching[b]++;
                        for (int w = 0; w < 4; w++)
                            near[b][w] |= bones[w];
                    }
                }
            }

            // drop bones from the main part one at a time, each time the one that adds the fewest bones to the other part
            ulong[] dropped = new ulong[4], other = new ulong[4];
            for (int n = 0; n < count - MaxBones; n++)
            {
                int best = -1, bestCount = int.MaxValue;
                for (int b = 0; b < count; b++)
                {
                    if (Has(dropped, b) || touching[b] == 0)
                        continue;
                    ulong[] joined = new ulong[4];
                    for (int w = 0; w < 4; w++)
                        joined[w] = other[w] | near[b][w];
                    int c = Count(joined);
                    if (c < bestCount || (c == bestCount && touching[b] < touching[best]))
                    {
                        best = b;
                        bestCount = c;
                    }
                }
                if (best < 0 || bestCount > MaxBones)
                    return null;
                Mark(dropped, best, count);
                for (int w = 0; w < 4; w++)
                    other[w] |= near[best][w];
            }

            ulong[] mainBones = new ulong[4], spareBones = new ulong[4];
            bool[] toSpare = new bool[triangles];
            int spareTriangles = 0;
            for (int t = 0; t < triangles; t++)
            {
                bool hit = false;
                for (int w = 0; w < 4; w++)
                    hit |= (triangleBones[t][w] & dropped[w]) != 0;
                toSpare[t] = hit;
                ulong[] target = hit ? spareBones : mainBones;
                for (int w = 0; w < 4; w++)
                    target[w] |= triangleBones[t][w];
                if (hit)
                    spareTriangles++;
            }
            if (spareTriangles == 0 || spareTriangles == triangles || Count(mainBones) > MaxBones || Count(spareBones) > MaxBones)
                return null;

            // shared bones first, then each part's own bones from the same slot on
            byte[] map = new byte[256];
            List<ushort> mainList = new List<ushort>(), spareList = new List<ushort>();
            for (int b = 0; b < count; b++)
            {
                if (Has(mainBones, b) && Has(spareBones, b))
                {
                    map[b] = (byte)mainList.Count;
                    mainList.Add(BitConverter.ToUInt16(res, (int)section.BoneListOffset + b * 2));
                    spareList.Add(mainList[mainList.Count - 1]);
                }
            }
            for (int b = 0; b < count; b++)
            {
                ushort bone = BitConverter.ToUInt16(res, (int)section.BoneListOffset + b * 2);
                if (Has(mainBones, b) && !Has(spareBones, b))
                {
                    map[b] = (byte)mainList.Count;
                    mainList.Add(bone);
                }
                else if (Has(spareBones, b) && !Has(mainBones, b))
                {
                    map[b] = (byte)spareList.Count;
                    spareList.Add(bone);
                }
            }

            for (uint v = 0; v < section.VertexCount; v++)
            {
                long vertex = vertexStart + (long)v * section.Stride;
                for (int k = 0; k < slots.Length; k++)
                    chunk[vertex + slots[k]] = chunk[vertex + weightOf[k]] == 0 ? (byte)0 : map[chunk[vertex + slots[k]]];
            }

            long position = indexStart;
            foreach (bool spareFirst in new[] { false, true })
            {
                for (int t = 0; t < triangles; t++)
                {
                    if (toSpare[t] != spareFirst)
                        continue;
                    for (int k = 0; k < 3; k++, position += indexSize)
                        WriteIndex(chunk, position, indexSize, index[t * 3 + k]);
                }
            }

            uint mainTriangles = (uint)(triangles - spareTriangles);
            return new[]
            {
                new Patch { SectionOffset = section.Offset, Primitives = mainTriangles, StartIndex = section.StartIndex, VertexOffset = section.VertexOffset, VertexCount = section.VertexCount, Bones = mainList.ToArray() },
                new Patch { SectionOffset = spare.Offset, Primitives = (uint)spareTriangles, StartIndex = section.StartIndex + mainTriangles * 3, VertexOffset = section.VertexOffset, VertexCount = section.VertexCount, Bones = spareList.ToArray() }
            };
        }

        // null when a vertex points past the bone list. Keeps the most used bones; the weight of each dropped bone goes to the heaviest kept bone of the same vertex, or else to the kept bone it is most often paired with.
        private static ushort[] Fold(byte[] chunk, Patch part, int stride, Layout layout)
        {
            int count = part.Bones.Length;
            int[] slots = layout.Indices2 >= 0 ? new[] { layout.Indices, layout.Indices + 1, layout.Indices + 2, layout.Indices + 3, layout.Indices2, layout.Indices2 + 1, layout.Indices2 + 2, layout.Indices2 + 3 }
                : new[] { layout.Indices, layout.Indices + 1, layout.Indices + 2, layout.Indices + 3 };
            int[] weightOf = layout.Indices2 >= 0 ? new[] { layout.Weights, layout.Weights + 1, layout.Weights + 2, layout.Weights + 3, layout.Weights2, layout.Weights2 + 1, layout.Weights2 + 2, layout.Weights2 + 3 }
                : new[] { layout.Weights, layout.Weights + 1, layout.Weights + 2, layout.Weights + 3 };

            long[] total = new long[count];
            for (uint v = 0; v < part.VertexCount; v++)
            {
                long vertex = part.VertexOffset + (long)v * stride;
                for (int k = 0; k < slots.Length; k++)
                {
                    if (chunk[vertex + weightOf[k]] == 0)
                        continue;
                    if (chunk[vertex + slots[k]] >= count)
                        return null;
                    total[chunk[vertex + slots[k]]] += chunk[vertex + weightOf[k]];
                }
            }

            List<int> order = Enumerable.Range(0, count).OrderBy(b => total[b]).ThenByDescending(b => b).ToList();
            bool[] dropped = new bool[count];
            foreach (int bone in order.Take(count - MaxBones))
                dropped[bone] = true;

            long[,] paired = new long[count, count];
            for (uint v = 0; v < part.VertexCount; v++)
            {
                long vertex = part.VertexOffset + (long)v * stride;
                for (int a = 0; a < slots.Length; a++)
                {
                    int from = chunk[vertex + slots[a]];
                    if (chunk[vertex + weightOf[a]] == 0 || !dropped[from])
                        continue;
                    for (int b = 0; b < slots.Length; b++)
                    {
                        int to = chunk[vertex + slots[b]];
                        if (chunk[vertex + weightOf[b]] != 0 && !dropped[to])
                            paired[from, to] += chunk[vertex + weightOf[b]];
                    }
                }
            }

            int mostUsed = order[count - 1];
            int[] fallback = new int[count];
            for (int from = 0; from < count; from++)
            {
                fallback[from] = dropped[from] ? mostUsed : from;
                long best = 0;
                for (int to = 0; to < count; to++)
                {
                    if (dropped[from] && paired[from, to] > best)
                    {
                        best = paired[from, to];
                        fallback[from] = to;
                    }
                }
            }

            byte[] map = new byte[256];
            List<ushort> bones = new List<ushort>();
            for (int b = 0; b < count; b++)
            {
                if (!dropped[b])
                {
                    map[b] = (byte)bones.Count;
                    bones.Add(part.Bones[b]);
                }
            }
            for (int b = 0; b < count; b++)
            {
                if (dropped[b])
                    map[b] = map[fallback[b]];
            }

            for (uint v = 0; v < part.VertexCount; v++)
            {
                long vertex = part.VertexOffset + (long)v * stride;
                int heaviestKept = -1, heaviestDropped = -1, moved = 0;
                for (int k = 0; k < slots.Length; k++)
                {
                    int weight = chunk[vertex + weightOf[k]];
                    if (weight == 0)
                        continue;
                    if (dropped[chunk[vertex + slots[k]]])
                    {
                        moved += weight;
                        if (heaviestDropped < 0 || weight > chunk[vertex + weightOf[heaviestDropped]])
                            heaviestDropped = k;
                    }
                    else if (heaviestKept < 0 || weight > chunk[vertex + weightOf[heaviestKept]])
                        heaviestKept = k;
                }

                if (moved != 0)
                {
                    int target = heaviestKept;
                    if (target < 0)
                    {
                        target = heaviestDropped;
                        chunk[vertex + slots[target]] = (byte)fallback[chunk[vertex + slots[target]]];
                        chunk[vertex + weightOf[target]] = 0;
                    }
                    for (int k = 0; k < slots.Length; k++)
                    {
                        if (k != target && chunk[vertex + weightOf[k]] != 0 && dropped[chunk[vertex + slots[k]]])
                            chunk[vertex + weightOf[k]] = 0;
                    }
                    chunk[vertex + weightOf[target]] = (byte)(chunk[vertex + weightOf[target]] + moved);
                }

                for (int k = 0; k < slots.Length; k++)
                    chunk[vertex + slots[k]] = map[chunk[vertex + slots[k]]];
            }

            return bones.ToArray();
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
