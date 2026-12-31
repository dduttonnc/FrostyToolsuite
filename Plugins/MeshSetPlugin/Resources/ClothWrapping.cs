using System;
using System.Collections.Generic;
using System.Linq;
using FrostySdk;

namespace MeshSetPlugin.Resources
{
    // [DAV fix] the cloth wrapping res: one entry per mesh vertex, per LOD, in vertex buffer order
    public class ClothWrappingData
    {
        public class Lod
        {
            public byte[] Header;
            public int Count;
            public int EntrySize;
            public int WeightSize;
            public byte[] Weights;
            public byte[] Indices;

            public int IndexSize { get { return EntrySize - WeightSize; } }
        }

        public const int FileHeaderSize = 24;
        public const int LodHeaderSize = 52;

        public byte[] FileHeader;
        public List<Lod> Lods = new List<Lod>();
        public byte[] Trailer;

        // null when the layout isn't the one this code knows
        public static ClothWrappingData Read(byte[] data)
        {
            if (data == null || data.Length < FileHeaderSize)
            {
                return null;
            }
            if (data[0] != 'B' || data[1] != 'N' || data[2] != 'R' || data[3] != 'Y' || data[7] != 2
                || data[8] != 'L' || data[9] != 'T' || data[10] != 'L' || data[11] != 'E')
            {
                return null;
            }

            int lodCount = BitConverter.ToInt32(data, 20);
            if (BitConverter.ToInt32(data, 16) != 1 || lodCount < 1 || lodCount > 16)
            {
                return null;
            }

            ClothWrappingData result = new ClothWrappingData();
            result.FileHeader = new byte[FileHeaderSize];
            Buffer.BlockCopy(data, 0, result.FileHeader, 0, FileHeaderSize);

            long pos = FileHeaderSize;
            for (int i = 0; i < lodCount; i++)
            {
                if (pos + LodHeaderSize > data.Length)
                {
                    return null;
                }

                int p = (int)pos;
                Lod lod = new Lod();
                lod.Count = BitConverter.ToInt32(data, p + 4);
                lod.EntrySize = BitConverter.ToInt32(data, p + 12);
                lod.WeightSize = BitConverter.ToInt32(data, p + 24);
                if (BitConverter.ToInt32(data, p) != 1 || BitConverter.ToInt32(data, p + 8) != 1 || lod.Count < 0
                    || lod.WeightSize < 1 || lod.EntrySize <= lod.WeightSize || lod.EntrySize > 1024)
                {
                    return null;
                }

                long weightBytes = (long)lod.Count * lod.WeightSize;
                long indexBytes = (long)lod.Count * lod.IndexSize;
                if (pos + LodHeaderSize + weightBytes + indexBytes > data.Length)
                {
                    return null;
                }

                lod.Header = new byte[LodHeaderSize];
                Buffer.BlockCopy(data, p, lod.Header, 0, LodHeaderSize);
                lod.Weights = new byte[weightBytes];
                Buffer.BlockCopy(data, p + LodHeaderSize, lod.Weights, 0, (int)weightBytes);
                lod.Indices = new byte[indexBytes];
                Buffer.BlockCopy(data, p + LodHeaderSize + (int)weightBytes, lod.Indices, 0, (int)indexBytes);

                result.Lods.Add(lod);
                pos += LodHeaderSize + weightBytes + indexBytes;
            }

            result.Trailer = new byte[data.Length - pos];
            Buffer.BlockCopy(data, (int)pos, result.Trailer, 0, result.Trailer.Length);
            return result;
        }

        // [DAV fix] triangle slots of the simulation that rigid pieces (clasps, jewelry) ride on, or null for an unknown trailer layout
        public int[] RigidSlots()
        {
            byte[] t = Trailer;
            int lods = Lods.Count;
            if (t.Length < 8 || BitConverter.ToInt32(t, 0) != 1 || BitConverter.ToInt32(t, 4) != lods)
            {
                return null;
            }

            HashSet<int> slots = new HashSet<int>();
            int[] pieces = new int[lods];
            long pos = 8;
            for (int i = 0; i < lods; i++)
            {
                if (pos + 12 > t.Length || BitConverter.ToInt32(t, (int)pos) != 1)
                {
                    return null;
                }
                pieces[i] = BitConverter.ToInt32(t, (int)pos + 4);
                int count = BitConverter.ToInt32(t, (int)pos + 8);
                pos += 12;
                if (pieces[i] < 0 || count < 0 || pos + 8L * pieces[i] + 4L * count > t.Length)
                {
                    return null;
                }
                pos += 8L * pieces[i];
                for (int j = 0; j < count; j++, pos += 4)
                {
                    slots.Add(BitConverter.ToInt32(t, (int)pos));
                }
            }

            if (pos + 8 > t.Length || BitConverter.ToInt32(t, (int)pos) != 1 || BitConverter.ToInt32(t, (int)pos + 4) != lods)
            {
                return null;
            }
            pos += 8;
            for (int i = 0; i < lods; i++)
            {
                if (pos + 12 > t.Length || BitConverter.ToInt32(t, (int)pos) != 1 || BitConverter.ToInt32(t, (int)pos + 4) != pieces[i])
                {
                    return null;
                }
                pos += 12 + 64L * pieces[i];
            }
            return pos == t.Length ? slots.ToArray() : null;
        }

        public byte[] Write()
        {
            long size = FileHeader.Length + Trailer.Length;
            foreach (Lod lod in Lods)
            {
                size += LodHeaderSize + lod.Weights.Length + lod.Indices.Length;
            }

            byte[] data = new byte[size];
            int pos = 0;
            Buffer.BlockCopy(FileHeader, 0, data, pos, FileHeader.Length);
            pos += FileHeader.Length;
            foreach (Lod lod in Lods)
            {
                Buffer.BlockCopy(lod.Header, 0, data, pos, LodHeaderSize);
                Buffer.BlockCopy(BitConverter.GetBytes(lod.Count), 0, data, pos + 4, 4);
                pos += LodHeaderSize;
                Buffer.BlockCopy(lod.Weights, 0, data, pos, lod.Weights.Length);
                pos += lod.Weights.Length;
                Buffer.BlockCopy(lod.Indices, 0, data, pos, lod.Indices.Length);
                pos += lod.Indices.Length;
            }
            Buffer.BlockCopy(Trailer, 0, data, pos, Trailer.Length);
            return data;
        }
    }

    // the vertex values of one LOD that cloth needs, all sections in vertex buffer order
    public class ClothVertices
    {
        public class Block
        {
            public byte[] Data;
            public int Offset;
            public int Count;
            public GeometryDeclarationDesc Decl;

            // the FBX had no blend colours for these vertices, so their blend of 0 wasn't painted
            public bool NoBlend;
        }

        public int Count;
        public float[] Pos;
        public float[] Uv;
        public bool[] HasUv;
        public float[] Blend;
        public bool[] HasBlend;

        // the vertex came without blend colours, so its blend isn't a painted one
        public bool[] BlendEmpty;
        public int[] Region;
        public bool[] HasRegion;

        private List<Block> m_blocks;

        // where the section's first value of this kind starts, or -1
        private static int Find(Block block, VertexElementUsage usage, out VertexElementFormat format, out int stride)
        {
            format = VertexElementFormat.None;
            stride = 0;
            GeometryDeclarationDesc decl = block.Decl;
            for (int e = 0; e < decl.ElementCount && e < decl.Elements.Length; e++)
            {
                if (decl.Elements[e].Usage != usage)
                {
                    continue;
                }

                int streamIndex = decl.Elements[e].StreamIndex;
                if (streamIndex >= decl.Streams.Length || block.Offset < 0)
                {
                    return -1;
                }

                // each stream holds every vertex of the section, one stream after the other
                long start = block.Offset;
                for (int s = 0; s < streamIndex; s++)
                {
                    start += (long)decl.Streams[s].VertexStride * block.Count;
                }
                start += decl.Elements[e].Offset;

                format = decl.Elements[e].Format;
                stride = decl.Streams[streamIndex].VertexStride;
                return start > int.MaxValue ? -1 : (int)start;
            }
            return -1;
        }

        private static bool Fits(Block block, int at, int stride, int size)
        {
            return at >= 0 && at + (long)stride * (block.Count - 1) + size <= block.Data.Length;
        }

        // null when a section's positions can't be read
        public static ClothVertices Read(List<Block> blocks)
        {
            ClothVertices v = new ClothVertices();
            v.m_blocks = blocks;
            foreach (Block block in blocks)
            {
                v.Count += block.Count;
            }

            v.Pos = new float[v.Count * 3];
            v.Uv = new float[v.Count * 2];
            v.HasUv = new bool[v.Count];
            v.Blend = new float[v.Count];
            v.HasBlend = new bool[v.Count];
            v.BlendEmpty = new bool[v.Count];
            v.Region = new int[v.Count];
            v.HasRegion = new bool[v.Count];

            int first = 0;
            foreach (Block block in blocks)
            {
                if (block.Count == 0)
                {
                    continue;
                }

                VertexElementFormat format;
                int stride;
                int at = Find(block, VertexElementUsage.Pos, out format, out stride);
                bool half = format == VertexElementFormat.Half3 || format == VertexElementFormat.Half4;
                if (!(half || format == VertexElementFormat.Float3 || format == VertexElementFormat.Float4) || !Fits(block, at, stride, half ? 6 : 12))
                {
                    return null;
                }
                for (int i = 0; i < block.Count; i++)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        v.Pos[(first + i) * 3 + c] = half
                            ? HalfToFloat(BitConverter.ToUInt16(block.Data, at + i * stride + c * 2))
                            : BitConverter.ToSingle(block.Data, at + i * stride + c * 4);
                    }
                }

                at = Find(block, VertexElementUsage.TexCoord0, out format, out stride);
                half = format == VertexElementFormat.Half2;
                if ((half || format == VertexElementFormat.Float2) && Fits(block, at, stride, half ? 4 : 8))
                {
                    for (int i = 0; i < block.Count; i++)
                    {
                        for (int c = 0; c < 2; c++)
                        {
                            v.Uv[(first + i) * 2 + c] = half
                                ? HalfToFloat(BitConverter.ToUInt16(block.Data, at + i * stride + c * 2))
                                : BitConverter.ToSingle(block.Data, at + i * stride + c * 4);
                        }
                        v.HasUv[first + i] = true;
                    }
                }

                at = Find(block, VertexElementUsage.BlendWeights, out format, out stride);
                if (format == VertexElementFormat.Float && Fits(block, at, stride, 4))
                {
                    for (int i = 0; i < block.Count; i++)
                    {
                        v.Blend[first + i] = BitConverter.ToSingle(block.Data, at + i * stride);
                        v.HasBlend[first + i] = true;
                        v.BlendEmpty[first + i] = block.NoBlend;
                    }
                }

                at = Find(block, VertexElementUsage.RegionIds, out format, out stride);
                if (format == VertexElementFormat.Int && Fits(block, at, stride, 4))
                {
                    for (int i = 0; i < block.Count; i++)
                    {
                        v.Region[first + i] = BitConverter.ToInt32(block.Data, at + i * stride);
                        v.HasRegion[first + i] = true;
                    }
                }

                first += block.Count;
            }
            return v;
        }

        // puts Blend and Region back into the section bytes they were read from
        public void WriteBack()
        {
            int first = 0;
            foreach (Block block in m_blocks)
            {
                if (block.Count == 0)
                {
                    continue;
                }

                VertexElementFormat format;
                int stride;
                int at = Find(block, VertexElementUsage.BlendWeights, out format, out stride);
                if (format == VertexElementFormat.Float && Fits(block, at, stride, 4))
                {
                    for (int i = 0; i < block.Count; i++)
                    {
                        Buffer.BlockCopy(BitConverter.GetBytes(Blend[first + i]), 0, block.Data, at + i * stride, 4);
                    }
                }

                at = Find(block, VertexElementUsage.RegionIds, out format, out stride);
                if (format == VertexElementFormat.Int && Fits(block, at, stride, 4))
                {
                    for (int i = 0; i < block.Count; i++)
                    {
                        Buffer.BlockCopy(BitConverter.GetBytes(Region[first + i]), 0, block.Data, at + i * stride, 4);
                    }
                }

                first += block.Count;
            }
        }

        private static float HalfToFloat(ushort h)
        {
            int exponent = (h >> 10) & 0x1f;
            int mantissa = h & 0x3ff;
            float value;
            if (exponent == 0)
            {
                value = mantissa * (1.0f / 16777216.0f);
            }
            else if (exponent == 31)
            {
                value = mantissa == 0 ? float.PositiveInfinity : float.NaN;
            }
            else
            {
                value = (float)((1.0 + mantissa / 1024.0) * Math.Pow(2.0, exponent - 15));
            }
            return (h & 0x8000) != 0 ? -value : value;
        }
    }

    public static class ClothWrappingTransfer
    {
        // a vertex that kept its place on the texture is the same vertex
        private const float UvTolerance = 0.00001f;

        // below this share of kept vertices the mesh counts as a new one
        private const double MinKept = 0.25;

        // more old vertices than this on one UV point say nothing about which is which
        private const int MaxShared = 4096;

        // [DAV fix] old vertices found one after the other that make a piece or a run, and the changed ones in between that end it
        private const int MinPiece = 8;
        private const int MinRun = 32;
        private const int MaxGap = 8;

        // copies of one old vertex that are compared: the first one and the nearest others
        private const int MaxCopies = 16;

        // pairs of vertices on one UV before the order is given up on, a second or two of work
        private const long MaxSteps = 50000000;

        private class PointGrid
        {
            private readonly Dictionary<long, List<int>> m_cells = new Dictionary<long, List<int>>();
            private readonly float[] m_pos;
            private readonly float m_cell = 1;
            private readonly float[] m_origin = new float[3];
            private readonly int[] m_size = { 1, 1, 1 };
            private readonly float[] m_boxMin = new float[3];
            private readonly float[] m_boxMax = new float[3];

            public PointGrid(float[] pos, List<int> points)
            {
                m_pos = pos;
                if (points.Count == 0)
                {
                    return;
                }

                // the cells are sized for the middle of the points, so a few stray ones don't stretch them
                float[] high = new float[3];
                float[] axis = new float[points.Count];
                for (int c = 0; c < 3; c++)
                {
                    for (int k = 0; k < axis.Length; k++) axis[k] = pos[points[k] * 3 + c];
                    Array.Sort(axis);
                    int first = 0;
                    while (first < axis.Length - 1 && float.IsNaN(axis[first])) first++;
                    int span = axis.Length - 1 - first;
                    m_boxMin[c] = axis[first];
                    m_boxMax[c] = axis[axis.Length - 1];
                    m_origin[c] = axis[first + (int)(span * 0.02)];
                    high[c] = axis[first + (int)(span * 0.98)];
                }

                float extent = Math.Max(high[0] - m_origin[0], Math.Max(high[1] - m_origin[1], high[2] - m_origin[2]));
                float cell = extent / (float)Math.Max(1.0, Math.Pow(points.Count, 1.0 / 3.0));
                m_cell = cell > 1e-6f && !float.IsInfinity(cell) ? cell : 1e-6f;
                for (int c = 0; c < 3; c++)
                {
                    double cells = (high[c] - m_origin[c]) / m_cell;
                    m_size[c] = cells > 0 && !float.IsNaN(extent) && !float.IsInfinity(extent) ? (int)Math.Min(1000000.0, cells) + 1 : 1;
                }

                foreach (int p in points)
                {
                    long key = Key(Cell(pos[p * 3], 0), Cell(pos[p * 3 + 1], 1), Cell(pos[p * 3 + 2], 2));
                    List<int> list;
                    if (!m_cells.TryGetValue(key, out list))
                    {
                        list = new List<int>();
                        m_cells[key] = list;
                    }
                    list.Add(p);
                }
            }

            // points past the sized part go in its outermost cells
            private int Cell(float x, int axis)
            {
                float f = (x - m_origin[axis]) / m_cell;
                if (!(f > 0)) return 0;
                return f >= m_size[axis] ? m_size[axis] - 1 : (int)f;
            }

            private static long Key(int x, int y, int z)
            {
                return ((long)x << 42) | ((long)y << 21) | (long)(uint)z;
            }

            // the nearest point other than skip, or -1
            public int Nearest(float x, float y, float z, int skip)
            {
                int cx = Cell(x, 0), cy = Cell(y, 1), cz = Cell(z, 2);

                // how far outside the box of all points the place is: nothing can be nearer than that
                double ox = Math.Max(0, Math.Max(m_boxMin[0] - x, x - m_boxMax[0]));
                double oy = Math.Max(0, Math.Max(m_boxMin[1] - y, y - m_boxMax[1]));
                double oz = Math.Max(0, Math.Max(m_boxMin[2] - z, z - m_boxMax[2]));
                double outside = ox * ox + oy * oy + oz * oz;

                int best = -1;
                double bestDist = double.MaxValue;
                int maxRing = Math.Max(m_size[0], Math.Max(m_size[1], m_size[2]));
                for (int ring = 0; ring <= maxRing; ring++)
                {
                    // a cell this many rings out is at least ring - 1 cells away, sideways from the box
                    if (best >= 0)
                    {
                        double reach = (ring - 1) * (double)m_cell;
                        if (reach > 0 && outside + reach * reach + 2 * reach * Math.Min(ox, Math.Min(oy, oz)) > bestDist) break;
                    }

                    for (int ix = cx - ring; ix <= cx + ring; ix++)
                    {
                        if (ix < 0 || ix >= m_size[0]) continue;
                        for (int iy = cy - ring; iy <= cy + ring; iy++)
                        {
                            if (iy < 0 || iy >= m_size[1]) continue;

                            // only the cells on the ring: the whole column at its edge, top and bottom inside
                            bool edge = ix == cx - ring || ix == cx + ring || iy == cy - ring || iy == cy + ring;
                            for (int iz = cz - ring; iz <= cz + ring; iz += edge ? 1 : ring * 2)
                            {
                                if (iz < 0 || iz >= m_size[2]) continue;
                                List<int> list;
                                if (!m_cells.TryGetValue(Key(ix, iy, iz), out list)) continue;
                                foreach (int p in list)
                                {
                                    if (p == skip) continue;
                                    double d = Distance2(m_pos, p, x, y, z);
                                    if (d < bestDist)
                                    {
                                        bestDist = d;
                                        best = p;
                                    }
                                }
                            }
                        }
                    }
                }
                return best;
            }
        }

        private static double Distance2(float[] pos, int p, float x, float y, float z)
        {
            double dx = pos[p * 3] - x, dy = pos[p * 3 + 1] - y, dz = pos[p * 3 + 2] - z;
            return dx * dx + dy * dy + dz * dz;
        }

        private static double Distance2(float[] a, int i, float[] b, int j)
        {
            return Distance2(a, i, b[j * 3], b[j * 3 + 1], b[j * 3 + 2]);
        }

        private static long UvKey(int u, int v)
        {
            return ((long)u << 32) | (uint)v;
        }

        private static int UvCell(float x)
        {
            double f = Math.Floor(x / (UvTolerance * 2.0));
            if (!(f > -1e9)) return -1000000000;
            return f > 1e9 ? 1000000000 : (int)f;
        }

        private static bool UvClose(ClothVertices a, int i, ClothVertices b, int j)
        {
            return Math.Abs(a.Uv[i * 2] - b.Uv[j * 2]) <= UvTolerance && Math.Abs(a.Uv[i * 2 + 1] - b.Uv[j * 2 + 1]) <= UvTolerance;
        }

        private static double Extent(float[] pos, int count)
        {
            double extent = 0;
            for (int c = 0; c < 3; c++)
            {
                float min = float.MaxValue, max = float.MinValue;
                for (int i = 0; i < count; i++)
                {
                    min = Math.Min(min, pos[i * 3 + c]);
                    max = Math.Max(max, pos[i * 3 + c]);
                }
                extent = Math.Max(extent, max - min);
            }
            return extent;
        }

        // two neighbours on the new mesh that came from places far apart on the old one didn't both come from there
        private static bool Agree(ClothVertices source, ClothVertices target, int[] map, int i, int n, double slack)
        {
            double now = Math.Sqrt(Distance2(target.Pos, i, target.Pos, n));
            double was = Math.Sqrt(Distance2(source.Pos, map[i], source.Pos, map[n]));
            return was <= now * 4 + slack;
        }

        // for every new vertex the old vertices on its UV, null without one. New vertices on one UV point share one list
        private static List<int>[] OnUv(ClothVertices source, ClothVertices target)
        {
            Dictionary<long, List<int>> uvCells = new Dictionary<long, List<int>>();
            for (int j = 0; j < source.Count; j++)
            {
                if (!source.HasUv[j]) continue;
                long key = UvKey(UvCell(source.Uv[j * 2]), UvCell(source.Uv[j * 2 + 1]));
                List<int> list;
                if (!uvCells.TryGetValue(key, out list))
                {
                    list = new List<int>();
                    uvCells[key] = list;
                }
                list.Add(j);
            }

            List<int>[] onUv = new List<int>[target.Count];
            Dictionary<long, List<int>> sameUv = new Dictionary<long, List<int>>();
            for (int i = 0; i < target.Count; i++)
            {
                if (!target.HasUv[i]) continue;

                long bits = ((long)BitConverter.ToInt32(BitConverter.GetBytes(target.Uv[i * 2]), 0) << 32) | (uint)BitConverter.ToInt32(BitConverter.GetBytes(target.Uv[i * 2 + 1]), 0);
                List<int> found;
                if (!sameUv.TryGetValue(bits, out found))
                {
                    found = new List<int>();
                    int cu = UvCell(target.Uv[i * 2]), cv = UvCell(target.Uv[i * 2 + 1]);
                    for (int du = -1; du <= 1; du++)
                    {
                        for (int dv = -1; dv <= 1; dv++)
                        {
                            List<int> list;
                            if (!uvCells.TryGetValue(UvKey(cu + du, cv + dv), out list)) continue;
                            foreach (int j in list)
                            {
                                if (UvClose(target, i, source, j)) found.Add(j);
                            }
                        }
                    }
                    sameUv[bits] = found;
                }
                onUv[i] = found;
            }
            return onUv;
        }

        // for every new vertex, the old vertex whose cloth entry it takes
        public static int[] Match(ClothVertices source, ClothVertices target)
        {
            int kept;
            return Match(source, target, out kept);
        }

        // kept is how many were found again by their place on the texture
        public static int[] Match(ClothVertices source, ClothVertices target, out int kept)
        {
            bool[] same;
            return Match(source, target, false, out kept, out same);
        }

        // [DAV fix] same marks the new vertices that are a vertex of the old mesh. byOrder also follows an old mesh with a lot joined to it, by its vertex order
        public static int[] Match(ClothVertices source, ClothVertices target, bool byOrder, out int kept, out bool[] same)
        {
            kept = 0;
            same = new bool[target.Count];
            int[] map = new int[target.Count];
            for (int i = 0; i < map.Length; i++) map[i] = -1;
            if (source.Count == 0 || target.Count == 0)
            {
                return map;
            }

            // a UV only one old vertex has names that vertex, however far it moved; a shared UV leaves a choice
            List<int>[] choices = new List<int>[target.Count];
            List<int>[] onUv = OnUv(source, target);
            List<int> anchors = new List<int>();
            int shared = 0;
            for (int i = 0; i < target.Count; i++)
            {
                List<int> found = onUv[i];
                if (found == null) continue;

                if (found.Count == 1)
                {
                    map[i] = found[0];
                    anchors.Add(i);
                }
                else if (found.Count > 1)
                {
                    shared++;
                    if (found.Count <= MaxShared) choices[i] = found;
                }
            }

            double slack = 0.02 * Extent(source.Pos, source.Count);

            // a copied piece keeps its UVs: of several new vertices on one old vertex, only the ones at the nearest place are that vertex
            Dictionary<int, int> nearest = new Dictionary<int, int>();
            foreach (int i in anchors)
            {
                int other;
                if (!nearest.TryGetValue(map[i], out other) || Distance2(target.Pos, i, source.Pos, map[i]) < Distance2(target.Pos, other, source.Pos, map[i]))
                {
                    nearest[map[i]] = i;
                }
            }
            if (nearest.Count < anchors.Count)
            {
                List<int> stay = new List<int>();
                foreach (int i in anchors)
                {
                    int first = nearest[map[i]];
                    if (first == i || Distance2(target.Pos, i, target.Pos, first) <= slack * slack) stay.Add(i);
                    else map[i] = -1;
                }
                anchors = stay;
            }

            // a UV can also match by chance, on geometry that was never part of this mesh
            List<int> dropped = new List<int>();
            for (int round = 0; round < 8 && anchors.Count > 1; round++)
            {
                PointGrid grid = new PointGrid(target.Pos, anchors);
                List<int> stay = new List<int>();
                foreach (int i in anchors)
                {
                    int n = grid.Nearest(target.Pos[i * 3], target.Pos[i * 3 + 1], target.Pos[i * 3 + 2], i);
                    if (n >= 0 && !Agree(source, target, map, i, n, slack)) dropped.Add(i);
                    else stay.Add(i);
                }
                if (stay.Count == anchors.Count) break;
                anchors = stay;
            }
            if (dropped.Count > 0)
            {
                // one dropped only because its neighbour was the wrong one comes back
                PointGrid grid = anchors.Count > 0 ? new PointGrid(target.Pos, anchors) : null;
                List<int> back = new List<int>();
                foreach (int i in dropped)
                {
                    int n = grid == null ? -1 : grid.Nearest(target.Pos[i * 3], target.Pos[i * 3 + 1], target.Pos[i * 3 + 2], -1);
                    if (n >= 0 && Agree(source, target, map, i, n, slack)) back.Add(i);
                    else map[i] = -1;
                }
                anchors.AddRange(back);
            }

            // with too little of the old mesh left this is a new mesh: positions are compared as they are, and a UV only counts next to its old place
            bool follow = anchors.Count >= 8 && anchors.Count >= (target.Count - shared) * MinKept;
            int[] order = byOrder ? Order(source, target) : null;
            if (order != null && (!follow || Whole(source, order)))
            {
                follow = true;
                Fill(source, target, order, map, anchors, slack);
                map = order;
                anchors.Clear();
                for (int i = 0; i < map.Length; i++)
                {
                    if (map[i] >= 0) anchors.Add(i);
                }
            }
            if (!follow)
            {
                foreach (int i in anchors)
                {
                    choices[i] = new List<int>();
                    choices[i].Add(map[i]);
                    map[i] = -1;
                }
                anchors.Clear();
            }
            kept = anchors.Count;
            foreach (int i in anchors) same[i] = true;
            PointGrid anchorGrid = follow ? new PointGrid(target.Pos, anchors) : null;
            PointGrid sourceGrid = null;
            for (int i = 0; i < target.Count; i++)
            {
                if (map[i] >= 0) continue;

                // where this vertex would be on the old mesh, going by how its nearest kept neighbour moved
                float x = target.Pos[i * 3], y = target.Pos[i * 3 + 1], z = target.Pos[i * 3 + 2];
                double reach = slack;
                int n = follow ? anchorGrid.Nearest(x, y, z, -1) : -1;
                if (n >= 0)
                {
                    reach += Math.Sqrt(Distance2(target.Pos, n, x, y, z)) * 3;
                    x += source.Pos[map[n] * 3] - target.Pos[n * 3];
                    y += source.Pos[map[n] * 3 + 1] - target.Pos[n * 3 + 1];
                    z += source.Pos[map[n] * 3 + 2] - target.Pos[n * 3 + 2];
                }

                if (choices[i] != null)
                {
                    // the vertex itself wins a tie, so an unchanged mesh maps one to one
                    int best = -1;
                    double bestDist = double.MaxValue;
                    foreach (int j in choices[i])
                    {
                        double d = Distance2(source.Pos, j, x, y, z);
                        if (d < bestDist || (d == bestDist && j == i))
                        {
                            bestDist = d;
                            best = j;
                        }
                    }
                    if (Math.Sqrt(bestDist) <= reach)
                    {
                        // [DAV fix] it only counts as followed when no vertex at another place was nearly as near
                        double second = double.MaxValue;
                        foreach (int j in choices[i])
                        {
                            if (Distance2(source.Pos, j, source.Pos, best) > 1e-8)
                            {
                                second = Math.Min(second, Distance2(source.Pos, j, x, y, z));
                            }
                        }
                        map[i] = best;
                        same[i] = follow && map != order && bestDist * 4 <= second;
                        kept++;
                        continue;
                    }
                }

                // a new vertex takes the entry of the old vertex nearest to that place
                if (sourceGrid == null)
                {
                    List<int> all = new List<int>(source.Count);
                    for (int j = 0; j < source.Count; j++) all.Add(j);
                    sourceGrid = new PointGrid(source.Pos, all);
                }
                map[i] = sourceGrid.Nearest(x, y, z, -1);

                // the vertex itself wins a tie here too
                if (map[i] >= 0 && map[i] != i && i < source.Count && target.HasUv[i] && source.HasUv[i] && UvClose(target, i, source, i)
                    && Distance2(source.Pos, i, x, y, z) <= Distance2(source.Pos, map[i], x, y, z))
                {
                    map[i] = i;
                }

                // only a position that isn't a number gets here
                if (map[i] < 0) map[i] = Math.Min(i, source.Count - 1);
            }
            return map;
        }

        // a stretch of new vertices with old UVs in the old order, small gaps included
        private class Stretch
        {
            public int Offset, Start, End, Found;
        }

        // the old vertices two copies share, how far each copy is from them and how many of its vertices didn't move at all
        private class Overlap
        {
            public int Found, FirstStill, SecondStill;
            public double First, Second;

            // the copy with a good part that didn't move is the old piece, else the nearer one
            public bool IsSecond
            {
                get
                {
                    if (Found >= MinRun && FirstStill == 0 && SecondStill * 10 >= Found) return true;
                    if (Found >= MinRun && SecondStill == 0 && FirstStill * 10 >= Found) return false;
                    return First > Second;
                }
            }
        }

        // [DAV fix] joining and cutting leaves the vertices in order, so long stretches of the old UVs name the old vertices (-1 for none). Null when less than half of them are there
        private static int[] Order(ClothVertices source, ClothVertices target)
        {
            List<int>[] choices = OnUv(source, target);
            int[] pairs = new int[source.Count + target.Count];
            long steps = 0;
            for (int i = 0; i < target.Count; i++)
            {
                if (choices[i] == null) continue;
                steps += choices[i].Count;
                if (steps > MaxSteps) return null;
                foreach (int j in choices[i]) pairs[i - j + source.Count]++;
            }

            // most offsets only have a few pairs by chance
            List<Stretch>[] stretches = new List<Stretch>[pairs.Length];
            for (int i = 0; i < target.Count; i++)
            {
                if (choices[i] == null) continue;
                foreach (int j in choices[i])
                {
                    int offset = i - j + source.Count;
                    if (pairs[offset] < MinPiece) continue;
                    List<Stretch> list = stretches[offset] ?? (stretches[offset] = new List<Stretch>());
                    Stretch last = list.Count > 0 ? list[list.Count - 1] : null;
                    if (last == null || i - last.End > MaxGap)
                    {
                        last = new Stretch { Offset = i - j, Start = i };
                        list.Add(last);
                    }
                    last.End = i;
                    last.Found++;
                }
            }

            // pieces that look alike fit each other's place too: a vertex counts when every other stretch it fits lies within its longest one
            Stretch[] own = new Stretch[target.Count];
            int[] passed = new int[pairs.Length];
            List<Stretch> fits = new List<Stretch>();
            for (int i = 0; i < target.Count; i++)
            {
                if (choices[i] == null) continue;
                fits.Clear();
                foreach (int j in choices[i])
                {
                    int offset = i - j + source.Count;
                    List<Stretch> list = stretches[offset];
                    if (list == null) continue;
                    while (list[passed[offset]].End < i) passed[offset]++;
                    fits.Add(list[passed[offset]]);
                }
                Stretch most = null;
                foreach (Stretch fit in fits)
                {
                    if (most == null || fit.Found > most.Found) most = fit;
                }
                if (most == null || most.Found < MinRun) continue;
                if (fits.All(f => f == most || (f.Start >= most.Start && f.End <= most.End && f.End - f.Start < most.End - most.Start))
                    && (Dense(source, target, i, most, 1) || Dense(source, target, i, most, -1)))
                {
                    own[i] = most;
                }
            }

            // of several copies the first one is the old piece, or the one that as a whole still sits on the old place or nearer to it
            List<int>[] copies = new List<int>[source.Count];
            for (int i = 0; i < target.Count; i++)
            {
                if (own[i] == null) continue;
                int j = i - own[i].Offset;
                (copies[j] ?? (copies[j] = new List<int>(1))).Add(i);
            }
            Dictionary<Tuple<Stretch, Stretch>, Overlap> overlaps = new Dictionary<Tuple<Stretch, Stretch>, Overlap>();
            for (int j = 0; j < copies.Length; j++)
            {
                if (copies[j] == null || copies[j].Count < 2) continue;
                if (copies[j].Count > MaxCopies)
                {
                    copies[j] = copies[j].Take(1).Concat(copies[j].Skip(1).OrderBy(i => Distance2(target.Pos, i, source.Pos, j)).Take(MaxCopies - 1).OrderBy(i => i)).ToList();
                }
                double[] far = copies[j].Select(i => Math.Sqrt(Distance2(target.Pos, i, source.Pos, j))).ToArray();
                for (int b = 1; b < far.Length; b++)
                {
                    for (int a = 0; a < b; a++)
                    {
                        Tuple<Stretch, Stretch> pair = Tuple.Create(own[copies[j][a]], own[copies[j][b]]);
                        Overlap both;
                        if (!overlaps.TryGetValue(pair, out both)) overlaps[pair] = both = new Overlap();
                        if (double.IsNaN(far[a] + far[b])) continue;
                        both.Found++;
                        both.First += far[a];
                        both.Second += far[b];
                        if (far[a] < 1e-3) both.FirstStill++;
                        if (far[b] < 1e-3) both.SecondStill++;
                    }
                }
            }
            int[] back = new int[source.Count];
            for (int j = 0; j < back.Length; j++)
            {
                back[j] = copies[j] == null ? -1 : copies[j][0];
                if (copies[j] == null || copies[j].Count < 2) continue;
                int[] wins = new int[copies[j].Count];
                for (int b = 1; b < wins.Length; b++)
                {
                    for (int a = 0; a < b; a++)
                    {
                        wins[overlaps[Tuple.Create(own[copies[j][a]], own[copies[j][b]])].IsSecond ? b : a]++;
                    }
                }
                int best = Array.IndexOf(wins, wins.Max());
                back[j] = copies[j][best];

                // a later one that is only a little nearer and moved as well: there is no telling which is which
                for (int a = 0; a < best; a++)
                {
                    Overlap both = overlaps[Tuple.Create(own[copies[j][a]], own[copies[j][best]])];
                    if (both.Found >= MinRun && both.SecondStill == 0 && both.Second * 1.5 > both.First) return null;
                }
            }

            int[] map = new int[target.Count];
            for (int i = 0; i < map.Length; i++) map[i] = -1;
            for (int j = 0; j < back.Length; j++)
            {
                if (back[j] >= 0) map[back[j]] = j;
            }

            // pieces that look alike can still slide along by one: then the last vertex in the list that didn't move at all says so,
            // or several in a row are much nearer to the next piece's place
            bool[] slid = new bool[target.Count];
            int[] still = new int[target.Count];
            for (int i = 0; i < still.Length; i++)
            {
                still[i] = -1;
                if (map[i] < 0) continue;
                foreach (int j in choices[i])
                {
                    if (still[i] != map[i] && Distance2(target.Pos, i, source.Pos, j) < 1e-6) still[i] = j;
                }
            }
            foreach (int step in new[] { 1, -1 })
            {
                int last = -1;
                for (int i = step > 0 ? 0 : map.Length - 1; i >= 0 && i < map.Length; i += step)
                {
                    if (still[i] >= 0) last = i;
                    if (last < 0 || map[i] < 0 || still[i] == map[i]) continue;
                    int j = i - last + still[last];
                    if (j != map[i] && choices[i].Contains(j)) slid[i] = true;
                }
            }
            Dictionary<Tuple<int, int>, Stretch> nearer = new Dictionary<Tuple<int, int>, Stretch>();
            for (int i = 0; i < map.Length; i++)
            {
                if (map[i] < 0) continue;
                double moved = Distance2(target.Pos, i, source.Pos, map[i]);
                foreach (int j in choices[i])
                {
                    if (Distance2(target.Pos, i, source.Pos, j) * 4 >= moved) continue;
                    Tuple<int, int> offsets = Tuple.Create(i - map[i], i - j);
                    Stretch run;
                    if (!nearer.TryGetValue(offsets, out run) || i - run.End > 2)
                    {
                        run = new Stretch { Start = i };
                        nearer[offsets] = run;
                    }
                    run.End = i;
                    run.Found++;
                    if (run.Found == MinPiece)
                    {
                        for (int k = run.Start; k < i; k++) slid[k] = true;
                    }
                    if (run.Found >= MinPiece) slid[i] = true;
                }
            }

            // or, on a mesh that moved as a whole, the nearest vertex with a UV of its own
            List<int> sure = Enumerable.Range(0, map.Length).Where(i => map[i] >= 0 && choices[i].All(j => Distance2(source.Pos, j, source.Pos, map[i]) < 1e-8)).ToList();
            if (sure.Count >= 8)
            {
                PointGrid sureGrid = new PointGrid(target.Pos, sure);
                for (int i = 0; i < map.Length; i++)
                {
                    if (map[i] < 0 || choices[i].Count == 1) continue;
                    float x = target.Pos[i * 3], y = target.Pos[i * 3 + 1], z = target.Pos[i * 3 + 2];
                    int n = sureGrid.Nearest(x, y, z, -1);
                    if (n < 0) continue;
                    x += source.Pos[map[n] * 3] - target.Pos[n * 3];
                    y += source.Pos[map[n] * 3 + 1] - target.Pos[n * 3 + 1];
                    z += source.Pos[map[n] * 3 + 2] - target.Pos[n * 3 + 2];
                    double off = Distance2(source.Pos, map[i], x, y, z);
                    if (off > 1e-6 && off * 4 > Distance2(target.Pos, n, target.Pos, i) && choices[i].Any(j => Distance2(source.Pos, j, x, y, z) * 4 < off)) slid[i] = true;
                }
            }
            for (int i = 0; i < map.Length; i++)
            {
                if (map[i] < 0 || !slid[i]) continue;
                back[map[i]] = -1;
                map[i] = -1;
            }

            // the ones out of step with their neighbour don't count, nor do sections without UVs
            List<int> olds = new List<int>();
            for (int j = 0; j < back.Length; j++)
            {
                if (back[j] >= 0) olds.Add(j);
            }
            int all = source.HasUv.Count(h => h);
            if (olds.Count < 8 || olds.Count * 2 < all) return null;
            PointGrid grid = new PointGrid(source.Pos, olds);
            double slack = 0.02 * Extent(source.Pos, source.Count);
            int kept = 0;
            foreach (int j in olds)
            {
                int n = grid.Nearest(source.Pos[j * 3], source.Pos[j * 3 + 1], source.Pos[j * 3 + 2], j);
                if (n >= 0 && InStep(source, target, j, back[j], n, back[n], slack)) kept++;
                else map[back[j]] = -1;
            }
            if (kept * 2 < all) return null;

            // and on the new mesh: a few vertices at the end of a piece can be taken for the end of another one
            List<int> news = Enumerable.Range(0, map.Length).Where(i => map[i] >= 0).ToList();
            PointGrid newGrid = new PointGrid(target.Pos, news);
            List<int> strays = new List<int>();
            foreach (int i in news)
            {
                int n = newGrid.Nearest(target.Pos[i * 3], target.Pos[i * 3 + 1], target.Pos[i * 3 + 2], i);
                if (n >= 0 && !InStep(target, source, i, map[i], n, map[n], slack)) strays.Add(i);
            }
            foreach (int i in strays) map[i] = -1;
            if ((kept - strays.Count) * 2 < all) return null;

            // the import splits a vertex at a seam and puts the extra ones last, at the same place
            Dictionary<Tuple<float, float, float>, int> places = new Dictionary<Tuple<float, float, float>, int>();
            for (int i = 0; i < map.Length; i++)
            {
                if (map[i] >= 0) places[Tuple.Create(target.Pos[i * 3], target.Pos[i * 3 + 1], target.Pos[i * 3 + 2])] = map[i];
            }
            for (int i = 0; i < map.Length; i++)
            {
                int j;
                if (map[i] < 0 && places.TryGetValue(Tuple.Create(target.Pos[i * 3], target.Pos[i * 3 + 1], target.Pos[i * 3 + 2]), out j)) map[i] = j;
            }
            return map;
        }

        // the ends of a stretch can run on into the next piece by a few UVs that match by chance
        private static bool Dense(ClothVertices source, ClothVertices target, int i, Stretch stretch, int step)
        {
            int found = 0;
            for (int k = 1; k < MinPiece; k++)
            {
                int at = i + k * step;
                if (at >= stretch.Start && at <= stretch.End && target.HasUv[at] && source.HasUv[at - stretch.Offset] && UvClose(target, at, source, at - stretch.Offset)) found++;
            }
            return found >= MinPiece - 2;
        }

        // with nearly all of the old mesh there, the order tells more than the UVs do
        private static bool Whole(ClothVertices source, int[] map)
        {
            return map.Where(j => j >= 0).Distinct().Count() >= source.HasUv.Count(h => h) * 0.9;
        }

        // small pieces don't make a stretch, but a UV of their own names them as well
        private static void Fill(ClothVertices source, ClothVertices target, int[] order, int[] map, List<int> anchors, double slack)
        {
            HashSet<int> taken = new HashSet<int>(order);
            List<int> known = Enumerable.Range(0, order.Length).Where(i => order[i] >= 0).ToList();
            PointGrid grid = new PointGrid(target.Pos, known);
            foreach (int i in anchors)
            {
                if (order[i] >= 0 || taken.Contains(map[i])) continue;
                int n = grid.Nearest(target.Pos[i * 3], target.Pos[i * 3 + 1], target.Pos[i * 3 + 2], i);
                if (n >= 0 && InStep(source, target, map[i], i, order[n], n, slack)) order[i] = map[i];
            }
        }

        // j and n are neighbours on the old mesh, i and m the same two on the new one
        private static bool InStep(ClothVertices source, ClothVertices target, int j, int i, int n, int m, double slack)
        {
            double sum = 0;
            for (int axis = 0; axis < 3; axis++)
            {
                double apart = (target.Pos[i * 3 + axis] - source.Pos[j * 3 + axis]) - (target.Pos[m * 3 + axis] - source.Pos[n * 3 + axis]);
                sum += apart * apart;
            }
            return Math.Sqrt(sum) <= slack + 3 * Math.Sqrt(Distance2(source.Pos, j, source.Pos, n));
        }

        // [DAV fix] null unless target is source vertex for vertex in the same order. Else marks the vertices that moved the way their neighbour did
        public static bool[] SameOrder(ClothVertices source, ClothVertices target)
        {
            if (source.Count != target.Count || source.Count < 2)
            {
                return null;
            }
            List<int> all = new List<int>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                if (source.HasUv[i] != target.HasUv[i] || (source.HasUv[i] && !UvClose(target, i, source, i)))
                {
                    return null;
                }
                all.Add(i);
            }

            // UVs can be stacked, and a vertex that swapped places with another moves nothing like its neighbour
            PointGrid grid = new PointGrid(source.Pos, all);
            double slack = 0.02 * Extent(source.Pos, source.Count);
            bool[] same = new bool[source.Count];
            for (int i = 0; i < source.Count; i++)
            {
                int n = grid.Nearest(source.Pos[i * 3], source.Pos[i * 3 + 1], source.Pos[i * 3 + 2], i);
                if (n < 0)
                {
                    same[i] = true;
                    continue;
                }
                same[i] = InStep(source, target, i, i, n, n, slack);
            }

            // most vertices out of step means another order after all
            return same.Count(v => v) * 2 >= same.Length ? same : null;
        }

        // the new LOD's entries, and target's Blend and Region made to agree with them
        public static ClothWrappingData.Lod Rebuild(ClothWrappingData.Lod sourceLod, ClothVertices source, ClothVertices target, int[] map)
        {
            ClothWrappingData.Lod lod = new ClothWrappingData.Lod();
            lod.Header = (byte[])sourceLod.Header.Clone();
            lod.Count = target.Count;
            lod.EntrySize = sourceLod.EntrySize;
            lod.WeightSize = sourceLod.WeightSize;
            lod.Weights = new byte[target.Count * lod.WeightSize];
            lod.Indices = new byte[target.Count * lod.IndexSize];

            // the blend is the last weight: a byte in the 12 byte entries
            bool blendByte = lod.WeightSize == 4;

            for (int i = 0; i < target.Count; i++)
            {
                int j = map[i];
                Buffer.BlockCopy(sourceLod.Weights, j * lod.WeightSize, lod.Weights, i * lod.WeightSize, lod.WeightSize);
                Buffer.BlockCopy(sourceLod.Indices, j * lod.IndexSize, lod.Indices, i * lod.IndexSize, lod.IndexSize);

                // the FBX can't carry a region above 255
                if (target.HasRegion[i] && source.HasRegion[j])
                {
                    target.Region[i] = source.Region[j];
                }

                if (!target.HasBlend[i] || !source.HasBlend[j])
                {
                    continue;
                }

                // the FBX rounds the blend to 1/255, so a value that close wasn't repainted
                double was = Math.Floor(source.Blend[j] * 255.0);
                double now = Math.Round(target.Blend[i] * 255.0);
                if (!(now >= 0)) now = 0;
                if (now > 255) now = 255;
                if (target.BlendEmpty[i] || !blendByte || Math.Abs(now - was) <= 1)
                {
                    target.Blend[i] = source.Blend[j];
                }
                else
                {
                    lod.Weights[i * lod.WeightSize + lod.WeightSize - 1] = (byte)now;
                }
            }
            return lod;
        }
    }
}
