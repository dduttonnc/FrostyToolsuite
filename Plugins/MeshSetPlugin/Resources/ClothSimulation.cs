using System;
using System.Collections.Generic;

namespace MeshSetPlugin.Resources
{
    // [DAV fix] the cloth simulation res (ClothAsset): only the numbers that depend on the cloth's shape are read and rewritten
    public class ClothSimulationData
    {
        private class Lengths
        {
            public int[] A;
            public int[] B;
            public int Offset;
        }

        private const int PositionsOffset = 0xDF;

        // metres a point has to move before it counts as moved
        private const double MinMove = 0.0001;

        // vertices this close count as one place
        private const double SamePlace = 0.001;

        // mesh vertices that decide where a point goes
        private const int Nearest = 6;

        // [DAV fix] how far a link may stretch or shrink before the reshape counts as gone wrong
        private const double MaxStretch = 3;

        // share of its area a triangle has to keep, below that the game's matrices for it get out of hand
        private const double MinArea = 0.01;

        // [DAV fix] share of the triangles and of the links that may go wrong before the shape counts as a different one
        private const double MaxFaults = 0.1;

        // metres, and share of the farthest move, a point may end up away from where the mesh went
        private const double MaxOff = 0.05;
        private const double MaxOffShare = 1.0 / 3;

        // rounds of evening out, each one reaches one point further
        private const int MaxRounds = 50;

        public byte[] Data;
        public int Count;
        public int Slots;

        // the first points are the ones pinned to the body
        public int Pinned;

        // false for the few files without pinned points, whose layout isn't understood
        public bool CanReshape;

        private int m_normalsOffset;
        private int m_trianglesOffset;
        private int m_matricesOffset;
        private int m_pathOffset = -1;
        private int[] m_triangles;
        private readonly List<Lengths> m_lengths = new List<Lengths>();

        // null when the layout isn't the one this code knows
        public static ClothSimulationData Read(byte[] data)
        {
            try
            {
                ClothSimulationData sim = new ClothSimulationData { Data = data };
                return sim.Parse() ? sim : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private uint U32(int offset)
        {
            return BitConverter.ToUInt32(Data, offset);
        }

        private float F32(int offset)
        {
            return BitConverter.ToSingle(Data, offset);
        }

        private static int Pad8(int value)
        {
            return (value + 7) / 8 * 8;
        }

        private bool Parse()
        {
            if (Data == null || Data.Length < PositionsOffset + 16 || Data[0] != 'B' || Data[1] != 'N' || Data[2] != 'R' || Data[3] != 'Y')
            {
                return false;
            }

            Pinned = (int)U32(0xCB);
            Count = (int)U32(0xD3);
            if (U32(0xCF) != 1 || Count <= 0 || Count >= 0xFFFF || Pinned < 0 || Pinned > Count)
            {
                return false;
            }

            int o = PositionsOffset + 16 * Count;
            if (o + 16 > Data.Length || U32(o + 4) != Count)
            {
                return false;
            }
            m_normalsOffset = o + 16;
            o = m_normalsOffset + 16 * Count;

            // three blocks of links between points, each with the length the link has at rest
            for (int k = 0; k < 3; k++)
            {
                if (!ReadLengths(ref o))
                {
                    return false;
                }
            }

            for (int k = 0; k < 2; k++)
            {
                if (o + 8 > Data.Length || U32(o) != 1 || U32(o + 4) != Count)
                {
                    return false;
                }
                o += 8 + 4 * Pad8(Count);
            }

            // the tethers hold each point within a distance of a pinned one
            if (o + 8 > Data.Length || U32(o) != 1 || U32(o + 4) > 64)
            {
                return false;
            }
            int sets = (int)U32(o + 4);
            o += 8;
            for (int k = 0; k < sets; k++)
            {
                if (!ReadLengths(ref o))
                {
                    return false;
                }
            }

            // the file ends with one matrix per triangle slot
            int header = -1;
            for (int slots = 8; Data.Length - 64 * slots - 12 >= o; slots += 8)
            {
                int at = Data.Length - 64 * slots - 12;
                if (U32(at) != 1 || U32(at + 4) != slots || U32(at + 8) != 1)
                {
                    continue;
                }
                bool rows = true;
                for (int r = 0; r < 4 * slots && rows; r++)
                {
                    rows = U32(at + 12 + 16 * r) == 1;
                }
                if (rows)
                {
                    Slots = slots;
                    header = at;
                    break;
                }
            }
            if (header < 0)
            {
                return false;
            }
            m_matricesOffset = header + 12;

            if (!FindTriangles(o, header))
            {
                return false;
            }
            FindPath();
            CanReshape = Pinned > 0 && (m_pathOffset >= 0 || Pinned == Count);
            return true;
        }

        private bool ReadLengths(ref int o)
        {
            if (o + 12 > Data.Length || U32(o) != 1 || U32(o + 4) > 100000)
            {
                return false;
            }
            int count = (int)U32(o + 4);
            o += 12;
            if (o + 8 * count > Data.Length)
            {
                return false;
            }

            Lengths lengths = new Lengths { A = new int[count], B = new int[count], Offset = o + 4 * count };
            for (int i = 0; i < count; i++)
            {
                lengths.A[i] = BitConverter.ToUInt16(Data, o + 2 * i);
                lengths.B[i] = BitConverter.ToUInt16(Data, o + 2 * count + 2 * i);
                if (lengths.A[i] >= Count || lengths.B[i] >= Count)
                {
                    return false;
                }
            }
            m_lengths.Add(lengths);
            o += 8 * count;
            return true;
        }

        // the triangle list has no header that names it: it is the run of triangles the matrices at the end of the file fit
        private bool FindTriangles(int from, int to)
        {
            int length = to - from;
            if (length < 8 * Slots)
            {
                return false;
            }

            // how many slots in a row could start at each place
            int[] run = new int[length + 8];
            for (int i = length - 8; i >= 0; i--)
            {
                int at = from + i;
                int a = BitConverter.ToUInt16(Data, at), b = BitConverter.ToUInt16(Data, at + 2), c = BitConverter.ToUInt16(Data, at + 4), flags = BitConverter.ToUInt16(Data, at + 6);
                bool real = a < Count && b < Count && c < Count && a != b && b != c && a != c && flags < 64;
                bool unused = a == Count && b == Count && c == Count && flags == 0;
                run[i] = real || unused ? run[i + 8] + 1 : 0;
            }

            float[] pos = Positions();
            double best = double.MaxValue;
            int bestAt = -1;
            for (int i = 0; i + 8 * Slots <= length; i++)
            {
                if (run[i] < Slots)
                {
                    continue;
                }

                double worst = -1;
                for (int k = 0; k < Slots && worst < best; k++)
                {
                    int at = from + i + 8 * k;
                    if (BitConverter.ToUInt16(Data, at) >= Count || MatrixIsZero(k))
                    {
                        continue;
                    }
                    for (int corner = 0; corner < 3; corner++)
                    {
                        int point = BitConverter.ToUInt16(Data, at + 2 * corner);
                        for (int axis = 0; axis < 3; axis++)
                        {
                            // a triangle's matrix puts its corners at these places around its centre
                            double want = axis == 1 ? 0 : (axis == 0 && corner == 1) || (axis == 2 && corner == 2) ? 2.0 / 3 : -1.0 / 3;
                            double got = F32(m_matricesOffset + 64 * k + 48 + 4 + 4 * axis);
                            for (int row = 0; row < 3; row++)
                            {
                                got += (double)pos[point * 3 + row] * F32(m_matricesOffset + 64 * k + 16 * row + 4 + 4 * axis);
                            }
                            worst = Math.Max(worst, Math.Abs(got - want));
                        }
                    }
                }
                if (worst >= 0 && worst < best)
                {
                    best = worst;
                    bestAt = from + i;
                }
            }
            if (bestAt < 0 || best >= 0.02)
            {
                return false;
            }

            m_trianglesOffset = bestAt;
            m_triangles = new int[4 * Slots];
            for (int i = 0; i < m_triangles.Length; i++)
            {
                m_triangles[i] = BitConverter.ToUInt16(Data, bestAt + 2 * i);
            }
            return true;
        }

        private bool MatrixIsZero(int slot)
        {
            for (int row = 0; row < 4; row++)
            {
                for (int axis = 0; axis < 3; axis++)
                {
                    if (F32(m_matricesOffset + 64 * slot + 16 * row + 4 + 4 * axis) != 0)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        // one float per point: how long the way along the first block's links to a pinned point is
        private void FindPath()
        {
            if (Pinned == 0)
            {
                return;
            }

            float[] path = Path(Positions());
            double longest = 1;
            bool any = false;
            for (int i = Pinned; i < Count; i++)
            {
                if (!float.IsInfinity(path[i]))
                {
                    any = true;
                    longest = Math.Max(longest, path[i]);
                }
            }
            if (!any)
            {
                return;
            }

            int size = 8 + 4 * Pad8(Count);
            for (int at = m_trianglesOffset + 8 * Slots; at + size <= m_matricesOffset - 12; at++)
            {
                if (U32(at) != 1 || U32(at + 4) != Pad8(Count))
                {
                    continue;
                }

                bool fits = true;
                bool values = false;
                for (int i = 0; i < Count && fits; i++)
                {
                    float value = F32(at + 8 + 4 * i);
                    if (i < Pinned)
                    {
                        fits = value == 0;
                    }
                    else if (!float.IsInfinity(path[i]))
                    {
                        values |= value != 0;
                        fits = Math.Abs(value - path[i]) <= 0.0001 * longest;
                    }
                }
                if (fits && values)
                {
                    m_pathOffset = at + 8;
                    return;
                }
            }
        }

        public float[] Positions()
        {
            float[] pos = new float[Count * 3];
            for (int i = 0; i < Count; i++)
            {
                for (int axis = 0; axis < 3; axis++)
                {
                    pos[i * 3 + axis] = F32(PositionsOffset + 16 * i + 4 * axis);
                }
            }
            return pos;
        }

        // true when the slot holds a triangle of the cloth
        public bool IsTriangle(int slot)
        {
            return slot >= 0 && slot < Slots && m_triangles[slot * 4] < Count;
        }

        // true when a corner of one of these triangle slots is somewhere else in pos
        public bool Moved(float[] pos, int[] slots)
        {
            float[] game = Positions();
            foreach (int slot in slots)
            {
                if (!IsTriangle(slot))
                {
                    continue;
                }
                for (int corner = 0; corner < 3; corner++)
                {
                    int point = m_triangles[slot * 4 + corner];
                    for (int axis = 0; axis < 3; axis++)
                    {
                        if (pos[point * 3 + axis] != game[point * 3 + axis])
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static float Length(float[] pos, int a, int b)
        {
            float x = pos[a * 3] - pos[b * 3], y = pos[a * 3 + 1] - pos[b * 3 + 1], z = pos[a * 3 + 2] - pos[b * 3 + 2];
            return (float)Math.Sqrt(x * x + y * y + z * z);
        }

        // summed in single precision like the game does, so an unmoved point gets the game's own value
        private float[] Path(float[] pos)
        {
            Lengths links = m_lengths[0];
            List<int>[] next = new List<int>[Count];
            List<float>[] far = new List<float>[Count];
            for (int i = 0; i < Count; i++)
            {
                next[i] = new List<int>();
                far[i] = new List<float>();
            }
            for (int i = 0; i < links.A.Length; i++)
            {
                int a = links.A[i], b = links.B[i];
                if (a == b)
                {
                    continue;
                }
                float length = Length(pos, a, b);
                next[a].Add(b);
                far[a].Add(length);
                next[b].Add(a);
                far[b].Add(length);
            }

            // the game goes outward from the pinned points one link at a time, and a point only looks back at the points one step nearer
            float[] path = new float[Count];
            int[] step = new int[Count];
            List<int> current = new List<int>();
            for (int i = 0; i < Count; i++)
            {
                path[i] = i < Pinned ? 0 : float.PositiveInfinity;
                step[i] = i < Pinned ? 0 : -1;
                if (i < Pinned)
                {
                    current.Add(i);
                }
            }
            for (int steps = 1; current.Count > 0; steps++)
            {
                List<int> reached = new List<int>();
                foreach (int at in current)
                {
                    for (int i = 0; i < next[at].Count; i++)
                    {
                        int to = next[at][i];
                        if (step[to] == -1)
                        {
                            step[to] = steps;
                            reached.Add(to);
                        }
                        float length = path[at] + far[at][i];
                        if (step[to] == steps && length < path[to])
                        {
                            path[to] = length;
                        }
                    }
                }
                current = reached;
            }
            return path;
        }

        // the same file apart from the numbers a reshape changes
        public bool SameStructure(byte[] other)
        {
            if (other == null || other.Length != Data.Length)
            {
                return false;
            }

            bool[] shape = new bool[Data.Length];
            Mark(shape, PositionsOffset, 16 * Count);
            Mark(shape, m_normalsOffset, 16 * Count);
            foreach (Lengths lengths in m_lengths)
            {
                Mark(shape, lengths.Offset, 4 * lengths.A.Length);
            }
            if (m_pathOffset >= 0)
            {
                Mark(shape, m_pathOffset, 4 * Count);
            }
            Mark(shape, m_matricesOffset, 64 * Slots);

            for (int i = 0; i < other.Length; i++)
            {
                if (!shape[i] && other[i] != Data[i])
                {
                    return false;
                }
            }
            return true;
        }

        private static void Mark(bool[] shape, int offset, int length)
        {
            for (int i = 0; i < length; i++)
            {
                shape[offset + i] = true;
            }
        }

        // a blend of 0 is a vertex that follows the bones only. The larger entries' own blend isn't confirmed, so the mesh's is asked there
        private bool Rides(ClothWrappingData.Lod lod, ClothVertices vertices, int i)
        {
            int blend = lod.WeightSize == 4 ? lod.Weights[i * 4 + 3] : vertices.HasBlend[i] ? (int)(vertices.Blend[i] * 255) : 1;
            for (int k = 0; k < lod.IndexSize / 2 && blend != 0; k++)
            {
                if (IsTriangle(BitConverter.ToUInt16(lod.Indices, i * lod.IndexSize + 2 * k)))
                {
                    return true;
                }
            }
            return false;
        }

        // how many vertices of a mesh ride on the cloth
        public int Riding(ClothWrappingData.Lod lod, ClothVertices vertices)
        {
            int count = 0;
            for (int i = 0; i < vertices.Count; i++)
            {
                if (Rides(lod, vertices, i))
                {
                    count++;
                }
            }
            return count;
        }

        // the vertices that say how far the cloth moved: the ones the game's mesh had and that still ride on the cloth. Returns how many vertices are cloth
        public int Samples(ClothWrappingData.Lod lod, ClothVertices source, ClothVertices target, int[] map, bool[] same, out float[] from, out float[] move)
        {
            List<float> was = new List<float>();
            List<float> went = new List<float>();
            int cloth = 0;
            for (int i = 0; i < target.Count; i++)
            {
                if (!Rides(lod, target, i))
                {
                    continue;
                }

                cloth++;
                bool numbers = same[i];
                for (int axis = 0; axis < 3 && numbers; axis++)
                {
                    float to = target.Pos[i * 3 + axis];
                    numbers = !float.IsNaN(to) && !float.IsInfinity(to);
                }
                if (!numbers)
                {
                    continue;
                }
                for (int axis = 0; axis < 3; axis++)
                {
                    was.Add(source.Pos[map[i] * 3 + axis]);
                    went.Add(target.Pos[i * 3 + axis] - source.Pos[map[i] * 3 + axis]);
                }
            }
            from = was.ToArray();
            move = went.ToArray();
            return cloth;
        }

        // [DAV fix] for vertices found again by their UVs: ones that came from one place of the game's mesh and went to different places can't all be right, so none of them count
        public static void DropClashes(ClothVertices source, ClothVertices target, int[] map, bool[] same)
        {
            Dictionary<long, int> first = new Dictionary<long, int>();
            HashSet<long> bad = new HashSet<long>();
            long[] keys = new long[target.Count];
            for (int i = 0; i < target.Count; i++)
            {
                if (!same[i] || map[i] < 0) continue;
                long key = Place(source.Pos, map[i]);
                keys[i] = key;
                int other;
                if (!first.TryGetValue(key, out other))
                {
                    first[key] = i;
                    continue;
                }
                double x = target.Pos[i * 3] - target.Pos[other * 3], y = target.Pos[i * 3 + 1] - target.Pos[other * 3 + 1], z = target.Pos[i * 3 + 2] - target.Pos[other * 3 + 2];
                if (x * x + y * y + z * z > SamePlace * SamePlace) bad.Add(key);
            }
            for (int i = 0; i < target.Count; i++)
            {
                if (same[i] && map[i] >= 0 && bad.Contains(keys[i])) same[i] = false;
            }
        }

        // a game position to a tenth of a millimetre, within 100 m of the middle
        private static long Place(float[] pos, int i)
        {
            long key = 0;
            for (int axis = 0; axis < 3; axis++)
            {
                double v = pos[i * 3 + axis] * 10000.0;
                long cell = double.IsNaN(v) ? 0 : (long)Math.Round(Math.Max(-1e6, Math.Min(1e6, v)));
                key = (key << 21) | (cell & 0x1FFFFF);
            }
            return key;
        }

        // a point takes the move of the mesh vertices nearest to it and a pinned point stays. pinnedMove is how far the mesh went at the pinned points
        public float[] Follow(float[] from, float[] move, int vertices, out int moved, out double farthest, out double pinnedMove)
        {
            float[] pos = Positions();
            moved = 0;
            farthest = 0;
            pinnedMove = 0;
            if (vertices == 0)
            {
                return pos;
            }

            int[] near = new int[Nearest];
            double[] nearDist = new double[Nearest];
            for (int i = 0; i < Count; i++)
            {
                double px = pos[i * 3], py = pos[i * 3 + 1], pz = pos[i * 3 + 2];
                int found = 0;
                for (int v = 0; v < vertices; v++)
                {
                    double x = from[v * 3] - px, y = from[v * 3 + 1] - py, z = from[v * 3 + 2] - pz;
                    double dist = x * x + y * y + z * z;
                    if (found == Nearest && dist >= nearDist[Nearest - 1])
                    {
                        continue;
                    }

                    int at = found < Nearest ? found++ : Nearest - 1;
                    while (at > 0 && nearDist[at - 1] > dist)
                    {
                        near[at] = near[at - 1];
                        nearDist[at] = nearDist[at - 1];
                        at--;
                    }
                    near[at] = v;
                    nearDist[at] = dist;
                }

                // nearer vertices count for more
                double mx = 0, my = 0, mz = 0, total = 0;
                for (int k = 0; k < found; k++)
                {
                    double weight = 1 / Math.Max(nearDist[k], 1e-8);
                    mx += weight * move[near[k] * 3];
                    my += weight * move[near[k] * 3 + 1];
                    mz += weight * move[near[k] * 3 + 2];
                    total += weight;
                }
                mx /= total;
                my /= total;
                mz /= total;

                double length = Math.Sqrt(mx * mx + my * my + mz * mz);
                if (i < Pinned)
                {
                    pinnedMove = Math.Max(pinnedMove, length);
                }
                else if (length >= MinMove)
                {
                    pos[i * 3] = (float)(px + mx);
                    pos[i * 3 + 1] = (float)(py + my);
                    pos[i * 3 + 2] = (float)(pz + mz);
                    moved++;
                    farthest = Math.Max(farthest, length);
                }
            }
            return pos;
        }

        // [DAV fix] evens out the few spots where triangles turn over or links stretch too far. Gives pos back as it came when nothing is wrong or it can't be put right
        public float[] Ease(float[] pos, int[] rigid, out int eased, out double off)
        {
            eased = 0;
            off = 0;
            float[] old = Positions();
            bool[] wrong = new bool[Count];
            int triangles, links;
            if (!Faults(old, pos, wrong, out triangles, out links))
            {
                return pos;
            }
            int allTriangles = 0, allLinks = 0;
            for (int k = 0; k < Slots; k++)
            {
                allTriangles += IsTriangle(k) ? 1 : 0;
            }
            foreach (Lengths lengths in m_lengths)
            {
                allLinks += lengths.A.Length;
            }
            if (triangles > allTriangles * MaxFaults || links > allLinks * MaxFaults)
            {
                return pos;
            }

            HashSet<int>[] next = Neighbours();
            bool[] stays = new bool[Count];
            for (int i = 0; i < Pinned; i++)
            {
                stays[i] = true;
            }
            foreach (int slot in rigid)
            {
                for (int corner = 0; corner < 3 && IsTriangle(slot); corner++)
                {
                    stays[m_triangles[slot * 4 + corner]] = true;
                }
            }

            double[] move = new double[Count * 3];
            for (int i = 0; i < move.Length; i++)
            {
                move[i] = (double)pos[i] - old[i];
            }
            for (int round = 0; round < MaxRounds; round++)
            {
                double[] now = (double[])move.Clone();
                float[] result = (float[])pos.Clone();
                for (int i = 0; i < Count; i++)
                {
                    bool near = wrong[i];
                    foreach (int n in next[i])
                    {
                        near |= wrong[n];
                    }
                    if (near && !stays[i] && next[i].Count > 0)
                    {
                        for (int axis = 0; axis < 3; axis++)
                        {
                            double sum = 0;
                            foreach (int n in next[i])
                            {
                                sum += move[n * 3 + axis];
                            }
                            now[i * 3 + axis] = (move[i * 3 + axis] + sum / next[i].Count) / 2;
                        }
                    }
                    for (int axis = 0; axis < 3; axis++)
                    {
                        if (now[i * 3 + axis] != (double)pos[i * 3 + axis] - old[i * 3 + axis])
                        {
                            result[i * 3 + axis] = (float)(old[i * 3 + axis] + now[i * 3 + axis]);
                        }
                    }
                }
                move = now;

                wrong = new bool[Count];
                if (!Faults(old, result, wrong, out triangles, out links))
                {
                    for (int i = 0; i < Count; i++)
                    {
                        double x = (double)result[i * 3] - pos[i * 3], y = (double)result[i * 3 + 1] - pos[i * 3 + 1], z = (double)result[i * 3 + 2] - pos[i * 3 + 2];
                        double length = Math.Sqrt(x * x + y * y + z * z);
                        if (length >= MinMove)
                        {
                            eased++;
                            off = Math.Max(off, length);
                        }
                    }
                    double farthest;
                    MovedPoints(pos, out farthest);
                    if (off > Math.Max(MaxOff, farthest * MaxOffShare))
                    {
                        eased = 0;
                        off = 0;
                        return pos;
                    }
                    return result;
                }
            }
            return pos;
        }

        private HashSet<int>[] Neighbours()
        {
            HashSet<int>[] next = new HashSet<int>[Count];
            for (int i = 0; i < Count; i++)
            {
                next[i] = new HashSet<int>();
            }
            Action<int, int> join = (a, b) =>
            {
                if (a != b)
                {
                    next[a].Add(b);
                    next[b].Add(a);
                }
            };
            for (int i = 0; i < m_lengths[0].A.Length; i++)
            {
                join(m_lengths[0].A[i], m_lengths[0].B[i]);
            }
            for (int k = 0; k < Slots; k++)
            {
                if (IsTriangle(k))
                {
                    join(m_triangles[k * 4], m_triangles[k * 4 + 1]);
                    join(m_triangles[k * 4 + 1], m_triangles[k * 4 + 2]);
                    join(m_triangles[k * 4 + 2], m_triangles[k * 4]);
                }
            }
            return next;
        }

        // marks the points of the triangles and links a reshape would be refused for
        private bool Faults(float[] old, float[] pos, bool[] wrong, out int triangles, out int links)
        {
            triangles = 0;
            links = 0;
            for (int k = 0; k < Slots; k++)
            {
                if (!IsTriangle(k))
                {
                    continue;
                }
                int a = m_triangles[k * 4], b = m_triangles[k * 4 + 1], c = m_triangles[k * 4 + 2];
                double[] was = Cross(old, a, b, c), now = Cross(pos, a, b, c);
                if (Flipped(was, now) || Collapsed(was, now))
                {
                    triangles++;
                    wrong[a] = wrong[b] = wrong[c] = true;
                }
            }
            foreach (Lengths lengths in m_lengths)
            {
                for (int i = 0; i < lengths.A.Length; i++)
                {
                    if (Overstretched(old, pos, lengths.A[i], lengths.B[i]))
                    {
                        links++;
                        wrong[lengths.A[i]] = wrong[lengths.B[i]] = true;
                    }
                }
            }
            return triangles + links > 0;
        }

        private static bool Flipped(double[] was, double[] now)
        {
            return Norm(was) > 1e-10 && was[0] * now[0] + was[1] * now[1] + was[2] * now[2] < 0;
        }

        private static bool Collapsed(double[] was, double[] now)
        {
            double area = Norm(was);
            return area > 1e-10 && !(Norm(now) >= MinArea * area);
        }

        private static bool Overstretched(float[] old, float[] pos, int a, int b)
        {
            double was = Distance(old, a, b), now = Distance(pos, a, b);
            return was > 1e-4 && !(now <= was * MaxStretch && now * MaxStretch >= was);
        }

        // how many points pos has elsewhere than the game, and how far the farthest went
        public int MovedPoints(float[] pos, out double farthest)
        {
            float[] old = Positions();
            int count = 0;
            farthest = 0;
            for (int i = 0; i < Count; i++)
            {
                double x = (double)pos[i * 3] - old[i * 3], y = (double)pos[i * 3 + 1] - old[i * 3 + 1], z = (double)pos[i * 3 + 2] - old[i * 3 + 2];
                double length = Math.Sqrt(x * x + y * y + z * z);
                if (length > 0)
                {
                    count++;
                    farthest = Math.Max(farthest, length);
                }
            }
            return count;
        }

        // [DAV fix] links that would get more than MaxStretch times longer or shorter
        public int Overstretched(float[] pos)
        {
            float[] old = Positions();
            int count = 0;
            foreach (Lengths lengths in m_lengths)
            {
                for (int i = 0; i < lengths.A.Length; i++)
                {
                    if (Overstretched(old, pos, lengths.A[i], lengths.B[i]))
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        private static double Distance(float[] pos, int a, int b)
        {
            double x = pos[a * 3] - pos[b * 3], y = pos[a * 3 + 1] - pos[b * 3 + 1], z = pos[a * 3 + 2] - pos[b * 3 + 2];
            return Math.Sqrt(x * x + y * y + z * z);
        }

        // the file with its points at pos, rewritten only where a point moved. flipped and collapsed count the triangles the move turned over or squashed flat
        public byte[] Reshape(float[] pos, out int flipped, out int collapsed)
        {
            float[] old = Positions();
            bool[] moved = new bool[Count];
            for (int i = 0; i < Count * 3; i++)
            {
                moved[i / 3] |= pos[i] != old[i];
            }

            byte[] data = (byte[])Data.Clone();
            for (int i = 0; i < Count; i++)
            {
                if (moved[i])
                {
                    for (int axis = 0; axis < 3; axis++)
                    {
                        Put(data, PositionsOffset + 16 * i + 4 * axis, pos[i * 3 + axis]);
                    }
                }
            }

            // a point's normal turns the way the surface around it turned: the file's normals aren't always the triangles' own
            flipped = 0;
            collapsed = 0;
            double[] before = new double[Count * 3];
            double[] after = new double[Count * 3];
            for (int k = 0; k < Slots; k++)
            {
                if (!IsTriangle(k))
                {
                    continue;
                }
                int a = m_triangles[k * 4], b = m_triangles[k * 4 + 1], c = m_triangles[k * 4 + 2];
                double[] was = Cross(old, a, b, c);
                double[] now = Cross(pos, a, b, c);
                for (int axis = 0; axis < 3; axis++)
                {
                    before[a * 3 + axis] += was[axis];
                    before[b * 3 + axis] += was[axis];
                    before[c * 3 + axis] += was[axis];
                    after[a * 3 + axis] += now[axis];
                    after[b * 3 + axis] += now[axis];
                    after[c * 3 + axis] += now[axis];
                }
                if (Flipped(was, now))
                {
                    flipped++;
                }
                else if (Collapsed(was, now))
                {
                    collapsed++;
                }
                if (moved[a] || moved[b] || moved[c])
                {
                    PutMatrix(data, k, pos, a, b, c, now);
                }
            }
            for (int i = 0; i < Count; i++)
            {
                Turn(data, i, before, after);
            }

            foreach (Lengths lengths in m_lengths)
            {
                for (int i = 0; i < lengths.A.Length; i++)
                {
                    if (moved[lengths.A[i]] || moved[lengths.B[i]])
                    {
                        Put(data, lengths.Offset + 4 * i, Length(pos, lengths.A[i], lengths.B[i]));
                    }
                }
            }

            if (m_pathOffset >= 0)
            {
                float[] was = Path(old);
                float[] now = Path(pos);
                for (int i = Pinned; i < Count; i++)
                {
                    // a point the game left at 0 stays 0
                    if (now[i] != was[i] && !float.IsInfinity(now[i]) && F32(m_pathOffset + 4 * i) != 0)
                    {
                        Put(data, m_pathOffset + 4 * i, now[i]);
                    }
                }
            }
            return data;
        }

        private static void Put(byte[] data, int offset, float value)
        {
            Buffer.BlockCopy(BitConverter.GetBytes(value), 0, data, offset, 4);
        }

        private static double[] Cross(float[] pos, int a, int b, int c)
        {
            double ux = (double)pos[b * 3] - pos[a * 3], uy = (double)pos[b * 3 + 1] - pos[a * 3 + 1], uz = (double)pos[b * 3 + 2] - pos[a * 3 + 2];
            double vx = (double)pos[c * 3] - pos[a * 3], vy = (double)pos[c * 3 + 1] - pos[a * 3 + 1], vz = (double)pos[c * 3 + 2] - pos[a * 3 + 2];
            return new[] { uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx };
        }

        private static double Norm(double[] v)
        {
            return Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        }

        private void Turn(byte[] data, int point, double[] before, double[] after)
        {
            double[] a = { before[point * 3], before[point * 3 + 1], before[point * 3 + 2] };
            double[] b = { after[point * 3], after[point * 3 + 1], after[point * 3 + 2] };
            double la = Norm(a), lb = Norm(b);
            if (la < 1e-12 || lb < 1e-12)
            {
                return;
            }
            for (int axis = 0; axis < 3; axis++)
            {
                a[axis] /= la;
                b[axis] /= lb;
            }

            // the turn that takes the old surface normal to the new one
            double[] v = { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
            double sin = Norm(v), cos = a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
            if (sin < 1e-9)
            {
                return;
            }

            int at = m_normalsOffset + 16 * point;
            double[] n = { F32(at), F32(at + 4), F32(at + 8) };
            double[] vn = { v[1] * n[2] - v[2] * n[1], v[2] * n[0] - v[0] * n[2], v[0] * n[1] - v[1] * n[0] };
            double[] vvn = { v[1] * vn[2] - v[2] * vn[1], v[2] * vn[0] - v[0] * vn[2], v[0] * vn[1] - v[1] * vn[0] };
            double scale = (1 - cos) / (sin * sin);
            double[] turned = { n[0] + vn[0] + vvn[0] * scale, n[1] + vn[1] + vvn[1] * scale, n[2] + vn[2] + vvn[2] * scale };
            double length = Norm(turned);
            if (length < 1e-12)
            {
                return;
            }
            for (int axis = 0; axis < 3; axis++)
            {
                Put(data, at + 4 * axis, (float)(turned[axis] / length));
            }
        }

        // the matrix takes a place in the model to the triangle's own axes: first edge, normal as long as that edge, second edge, from the centre
        private void PutMatrix(byte[] data, int slot, float[] pos, int a, int b, int c, double[] cross)
        {
            double[,] m = new double[4, 3];
            double[] e1 = { (double)pos[b * 3] - pos[a * 3], (double)pos[b * 3 + 1] - pos[a * 3 + 1], (double)pos[b * 3 + 2] - pos[a * 3 + 2] };
            double[] e2 = { (double)pos[c * 3] - pos[a * 3], (double)pos[c * 3 + 1] - pos[a * 3 + 1], (double)pos[c * 3 + 2] - pos[a * 3 + 2] };
            double area = Norm(cross), edge = Norm(e1);

            // a triangle without a surface has a matrix of zeros in the game's files
            if (area >= 1e-12 && edge >= 1e-12)
            {
                double[] nrm = { cross[0] / area * edge, cross[1] / area * edge, cross[2] / area * edge };
                double det = e1[0] * (nrm[1] * e2[2] - nrm[2] * e2[1]) - e1[1] * (nrm[0] * e2[2] - nrm[2] * e2[0]) + e1[2] * (nrm[0] * e2[1] - nrm[1] * e2[0]);
                if (Math.Abs(det) >= 1e-30)
                {
                    // the inverse of the rows e1, nrm, e2
                    m[0, 0] = (nrm[1] * e2[2] - nrm[2] * e2[1]) / det;
                    m[0, 1] = (e1[2] * e2[1] - e1[1] * e2[2]) / det;
                    m[0, 2] = (e1[1] * nrm[2] - e1[2] * nrm[1]) / det;
                    m[1, 0] = (nrm[2] * e2[0] - nrm[0] * e2[2]) / det;
                    m[1, 1] = (e1[0] * e2[2] - e1[2] * e2[0]) / det;
                    m[1, 2] = (e1[2] * nrm[0] - e1[0] * nrm[2]) / det;
                    m[2, 0] = (nrm[0] * e2[1] - nrm[1] * e2[0]) / det;
                    m[2, 1] = (e1[1] * e2[0] - e1[0] * e2[1]) / det;
                    m[2, 2] = (e1[0] * nrm[1] - e1[1] * nrm[0]) / det;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        for (int row = 0; row < 3; row++)
                        {
                            double centre = ((double)pos[a * 3 + row] + pos[b * 3 + row] + pos[c * 3 + row]) / 3;
                            m[3, axis] -= centre * m[row, axis];
                        }
                    }
                }
            }

            for (int row = 0; row < 4; row++)
            {
                for (int axis = 0; axis < 3; axis++)
                {
                    Put(data, m_matricesOffset + 64 * slot + 16 * row + 4 + 4 * axis, (float)m[row, axis]);
                }
            }
        }
    }
}
