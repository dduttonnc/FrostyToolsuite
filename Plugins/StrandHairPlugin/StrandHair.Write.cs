using Frosty.Core;
using System;
using System.Collections.Generic;
using System.Linq;

namespace StrandHairPlugin
{
    public class StrandHairChange
    {
        public byte[] HairData { get; internal set; }
        public byte[] SetData { get; internal set; }
        public bool HasFixedStrands { get; internal set; }
        public Vec GridCenter { get; internal set; }
        public Vec GridSize { get; internal set; }

        // how much longer the longest guide piece of a strand group got
        public Dictionary<int, double> SegmentScales { get; } = new Dictionary<int, double>();

        // the longest guide of each group of loose hair, in meters
        public Dictionary<int, double> LooseLengths { get; internal set; }

        // deleted groups of loose hair, and the groups they lie on
        public Dictionary<int, int[]> Covers { get; } = new Dictionary<int, int[]>();

        // the groups that follow a braid or ponytail that stays
        public HashSet<int> Rods { get; } = new HashSet<int>();

        // removed ones, and the one with as many points that each of them lies in
        public Dictionary<int, int> SameRods { get; } = new Dictionary<int, int>();
        public Vec MovingMin { get; internal set; }
        public Vec MovingMax { get; internal set; }
        public bool HasMovingStrands { get; internal set; }

        // guide points that only removed strands followed
        public HashSet<int> LostGuidePoints { get; } = new HashSet<int>();

        // which place on the head takes over which, and the strand that each strand gets its shading from, -1 for its own
        public List<(StrandRoot To, StrandRoot From)> Roots { get; } = new List<(StrandRoot, StrandRoot)>();
        public int[] ShadeFrom { get; internal set; }
    }

    public partial class StrandHair
    {
        private const int GridCells = 16;
        private const double SamePoint = 1e-5;

        // the data of the same hair with its points moved and the marked strands gone
        public StrandHairChange Rebuild(Vec[] points, bool[] removed)
        {
            points = (Vec[])points.Clone();
            byte[] hair = (byte[])m_hair.Clone();
            byte[] set = (byte[])m_set.Clone();
            StrandHairChange change = new StrandHairChange { HairData = hair, SetData = set, LooseLengths = GetLooseLengths() };

            int[] twins = GetTwins(points, removed);
            change.ShadeFrom = PlaceRemoved(points, removed, twins);
            for (int i = 0; i < StrandCount; i++)
            {
                if (!IsMoving[i] && change.ShadeFrom[i] >= 0)
                    change.Roots.Add((GetRoot(i), GetRoot(change.ShadeFrom[i])));
            }
            bool[] moved = (bool[])removed.Clone();
            for (int i = 0; i < StrandCount; i++)
            {
                for (int p = Starts[i]; p < Starts[i] + Counts[i] && !moved[i]; p++)
                    moved[i] = (points[p] - Points[p]).Length > SamePoint;
            }

            WriteFixed(points, moved, removed, change);
            if (m_movingRuns.Length > 0)
                WriteMoving(points, moved, removed, twins, change);

            StrandHair result = new StrandHair(hair, set, m_origin, m_rodPoints);
            WriteLengths(result.Points, moved, set);
            CopyDetails(removed, twins, set);
            return change;
        }

        private void WriteFixed(Vec[] points, bool[] moved, bool[] removed, StrandHairChange change)
        {
            if (m_fixedRuns.Length == 0)
                return;

            byte[] set = change.SetData;
            Vec min = new Vec(double.MaxValue, double.MaxValue, double.MaxValue);
            Vec max = min * -1;
            Vec[] written = new Vec[PointCount];
            bool any = false;
            foreach (Run run in m_fixedRuns)
            {
                for (int i = 0; i < run.Count; i++)
                {
                    int p = run.Point + i;
                    written[p] = Points[p];
                    if (moved[StrandAt(p)])
                    {
                        any = true;
                        Vec offset = points[p] - m_origin;
                        written[p] = m_origin + new Vec(
                            PutHalf(set, 12, run.Source + i, offset.X),
                            PutHalf(set, 13, run.Source + i, offset.Y),
                            PutHalf(set, 14, run.Source + i, offset.Z));
                    }
                    min = Vec.Min(min, written[p]);
                    max = Vec.Max(max, written[p]);
                }
            }
            if (!any)
                return;

            change.HasFixedStrands = true;
            change.GridCenter = (min + max) * 0.5;
            change.GridSize = max - min;
            WriteGrid(written, removed, change);
        }

        // how much hair lies in each part of the box around the fixed strands, which shades them
        private void WriteGrid(Vec[] points, bool[] removed, StrandHairChange change)
        {
            const int cells = GridCells * GridCells * GridCells;
            int[] counts = new int[cells];
            double[] lengths = new double[cells];
            Vec[] directions = new Vec[cells];
            foreach (Run run in m_fixedRuns)
            {
                if (removed[StrandAt(run.Point)])
                    continue;
                for (int i = 0; i < run.Count; i++)
                {
                    int p = run.Point + i;
                    Vec local = points[p] - change.GridCenter;
                    int cell = GetCell(local.X, change.GridSize.X) + GridCells * GetCell(local.Y, change.GridSize.Y) + GridCells * GridCells * GetCell(local.Z, change.GridSize.Z);
                    counts[cell]++;
                    if (Starts[StrandAt(p)] != p)
                    {
                        Vec segment = points[p] - points[p - 1];
                        lengths[cell] += segment.Length;
                        directions[cell] += segment;
                    }
                }
            }

            for (int i = 0; i < cells; i++)
            {
                PutBytes(change.HairData, m_hairTables[15], i, BitConverter.GetBytes(counts[i]));
                PutFloat(change.HairData, 16, i, lengths[i]);
                PutVec(change.HairData, 17, i, directions[i]);
            }
        }

        private static int GetCell(double value, double size)
        {
            return size <= 0 ? 0 : Math.Max(0, Math.Min(GridCells - 1, (int)Math.Floor((value / size + 0.5) * GridCells)));
        }

        private void WriteMoving(Vec[] points, bool[] moved, bool[] removed, int[] twins, StrandHairChange change)
        {
            Vec[] guides = MoveGuides(points, removed, out bool[] guideMoved);
            Dictionary<int, LostGroup> lost = MoveLostGuides(points, removed, guides, guideMoved, change);
            if (guideMoved.Contains(true))
                WriteGuides(guides, change);

            Rotation[] frames = ReadFrames(change.HairData);

            Vec min = new Vec(double.MaxValue, double.MaxValue, double.MaxValue);
            Vec max = min * -1;
            Dictionary<int, int> runs = new Dictionary<int, int>();
            for (int r = 0; r < m_movingRuns.Length; r++)
            {
                Run run = m_movingRuns[r];
                int strand = StrandAt(run.Point);
                runs.Add(strand, r);
                if (twins[strand] >= 0)
                    continue;
                bool isLost = lost.TryGetValue(run.Group, out LostGroup group);
                if (isLost)
                    change.ShadeFrom[strand] = group.GetCover(BitConverter.ToUInt16(m_set, m_setTables[0].Offset + r * 8)).Strand;
                for (int level = 0; level < Levels; level++)
                {
                    if (!HasLevel(level))
                        continue;
                    Vec[] target = isLost ? GetLostPoints(group, level, r) : GetStrand(points, strand);
                    WriteOffsets(target, guides, frames, guideMoved, moved[strand], level, r, change.SetData);
                    if (level > 0)
                        continue;
                    foreach (Vec point in target)
                    {
                        min = Vec.Min(min, point);
                        max = Vec.Max(max, point);
                    }
                }
            }
            foreach (KeyValuePair<int, int> run in runs)
            {
                if (twins[run.Key] >= 0)
                    CopyMoving(runs[twins[run.Key]], run.Value, change.SetData);
            }
            change.HasMovingStrands = moved.Where((m, i) => m && IsMoving[i]).Any();
            change.MovingMin = min;
            change.MovingMax = max;
        }

        // every guide goes where the strands that follow it went on average
        private Vec[] MoveGuides(Vec[] points, bool[] removed, out bool[] guideMoved)
        {
            Vec[] sums = new Vec[m_guides.Length];
            double[] weights = new double[m_guides.Length];
            for (int r = 0; r < m_movingRuns.Length; r++)
            {
                Run run = m_movingRuns[r];
                for (int i = 0; i < run.Count; i++)
                {
                    int p = run.Point + i;
                    Follow follow = GetFollow(m_set, 0, r, i);
                    if (follow.IsCurl || removed[StrandAt(p)])
                        continue;

                    Vec step = points[p] - Points[p];
                    AddStep(sums, weights, follow.A, follow.WeightA, step);
                    AddStep(sums, weights, follow.B, follow.WeightB, step);
                    AddStep(sums, weights, follow.C, follow.WeightC, step);
                }
            }

            // where loose hair joins a braid or ponytail, both guides have the same points
            Dictionary<Vec, int> joined = new Dictionary<Vec, int>();
            for (int i = 0; i < m_guides.Length; i++)
            {
                if (weights[i] > 1e-6 && !joined.ContainsKey(m_guides[i]))
                    joined.Add(m_guides[i], i);
            }

            bool FindStep(int guide, out Vec step)
            {
                if (joined.TryGetValue(m_guides[guide], out int other))
                    guide = other;
                step = weights[guide] > 1e-6 ? sums[guide] * (1 / weights[guide]) : new Vec();
                return weights[guide] > 1e-6;
            }

            // a guide without strands of its own there goes along with the braid that hangs on it
            HashSet<int> pulled = new HashSet<int>();
            foreach ((int start, int end) in GetGuideRanges().Reverse())
            {
                int parent = GetParent(start);
                if (parent < 1 || FindStep(parent, out _) && FindStep(parent - 1, out _))
                    continue;
                int first = Enumerable.Range(start, end - start).FirstOrDefault(i => FindStep(i, out _));
                if (first < start || !FindStep(first, out Vec step))
                    continue;
                foreach (int point in new[] { parent - 1, parent }.Where(p => !FindStep(p, out _)).ToArray())
                {
                    AddStep(sums, weights, point, 1, step);
                    joined[m_guides[point]] = point;
                    pulled.Add(point);
                }
            }

            Vec[] guides = (Vec[])m_guides.Clone();
            guideMoved = new bool[guides.Length];
            foreach ((int start, int end) in GetGuideRanges())
            {
                // the points before the first one that has strands go with it, but a pulled guide stays at the root
                Vec last = new Vec();
                int first = start;
                while (first < end && !FindStep(first, out last))
                    first++;
                Vec all = last;
                double[] along = first > start && pulled.Contains(first) ? GetPositions(m_guides.Skip(start).Take(first - start + 1).ToArray()) : null;
                for (int i = start; i < end; i++)
                {
                    if (FindStep(i, out Vec step))
                        last = step;
                    else if (along != null && i < first)
                        last = all * along[i - start];
                    if (last.Length > SamePoint)
                    {
                        Vec moved = m_guides[i] + last;
                        guides[i] = new Vec((float)moved.X, (float)moved.Y, (float)moved.Z);
                        guideMoved[i] = true;
                    }
                }
            }
            return guides;
        }

        private static void AddStep(Vec[] sums, double[] weights, int guide, double weight, Vec step)
        {
            sums[guide] += step * weight;
            weights[guide] += weight;
        }

        private IEnumerable<(int start, int end)> GetGuideRanges()
        {
            int start = 0;
            foreach (int end in HairInts(33, m_hairTables[33].Count))
            {
                yield return (start, end);
                start = end;
            }
        }

        private void WriteGuides(Vec[] guides, StrandHairChange change)
        {
            byte[] hair = change.HairData;
            foreach ((int start, int end) in GetGuideRanges())
            {
                int parent = GetParent(start);
                Rotation frame = parent < 0 ? new Rotation { W = 1 } : ReadFrame(hair, parent);
                for (int i = start; i < end; i++)
                {
                    PutVec(hair, 11, i, guides[i]);
                    Vec segment = i == start ? new Vec() : guides[i] - guides[i - 1];
                    double length = segment.Length;
                    PutFloat(hair, 12, i, length);

                    Vec local = new Vec(1, 0, 0);
                    Rotation turn = new Rotation { W = 1 };
                    if (i == start + 1)
                        frame = Normalize(frame * Rotation.FromZ(frame.Inverse.Apply(segment)));
                    else if (i > start)
                    {
                        local = frame.Inverse.Apply(segment);
                        turn = Rotation.FromZ(local);
                        frame = Normalize(frame * turn);
                    }

                    if (i >= m_rodPoints)
                        PutVec(hair, 10, i - m_rodPoints, local);
                    else
                    {
                        // the first point has the frame of the piece that follows it, or of its place on the guide it hangs on
                        if (i == start)
                            frame = parent < 0 ? Rotation.FromZ(guides[Math.Min(i + 1, end - 1)] - guides[i]) : ReadFrame(hair, parent - 1);
                        else if (i == start + 1 && parent >= 0)
                        {
                            turn = Rotation.FromZ(ReadFrame(hair, parent - 1).Inverse.Apply(segment));
                            frame = ReadFrame(hair, parent);
                        }
                        PutRotation(hair, 22, i, frame, 1);
                        PutRotation(hair, 23, i, turn, length);
                    }
                }
            }

            double[] before = GetLongestPieces(m_guides);
            double[] after = GetLongestPieces(guides);
            for (int i = 0; i < before.Length; i++)
            {
                if (before[i] > 1e-6)
                    change.SegmentScales[i] = after[i] / before[i];
                if (m_typeIsRod[i] && !change.LostGuidePoints.Contains(m_typeFirst[i]))
                    change.Rods.Add(i);
            }
            change.LooseLengths = GetLooseLengths(guides);
        }

        public bool IsRod(int type) => m_typeIsRod != null && type < m_typeIsRod.Length && m_typeIsRod[type];

        public Dictionary<int, double> GetLooseLengths() => GetLooseLengths(m_guides ?? new Vec[0]);

        private Dictionary<int, double> GetLooseLengths(Vec[] guides)
        {
            Dictionary<int, double> longest = new Dictionary<int, double>();
            if (guides.Length == 0)
                return longest;
            foreach ((int start, int end) in GetGuideRanges())
            {
                int type = GetTypeOf(start);
                if (m_typeIsRod[type])
                    continue;
                double length = 0;
                for (int i = start + 1; i < end; i++)
                    length += (guides[i] - guides[i - 1]).Length;
                longest[type] = Math.Max(length, longest.TryGetValue(type, out double other) ? other : 0);
            }
            return longest;
        }

        private int GetTypeOf(int guideStart)
        {
            int type = m_typeFirst.Length - 1;
            while (type > 0 && m_typeFirst[type] > guideStart)
                type--;
            return type;
        }

        // the point of another guide that this one hangs on, -1 when it starts on the head
        private int GetParent(int guideStart)
        {
            int type = GetTypeOf(guideStart);
            if (type >= m_parents.Length || m_parents[type].Point < 1)
                return -1;
            // the first two points of the guide are the last two before that place, others only end there
            int parent = m_parents[type].Point + (guideStart - m_typeFirst[type]) / m_typeSize[type] * m_parents[type].Stride;
            return parent < m_rodPoints && (m_guides[parent] - m_guides[guideStart + 1]).Length < SamePoint ? parent : -1;
        }

        private static Rotation Normalize(Rotation r)
        {
            double norm = 1 / Math.Sqrt(r.X * r.X + r.Y * r.Y + r.Z * r.Z + r.W * r.W);
            return new Rotation { X = r.X * norm, Y = r.Y * norm, Z = r.Z * norm, W = r.W * norm };
        }

        // per strand group, without the piece shared with the guide it hangs on
        private double[] GetLongestPieces(Vec[] guides)
        {
            double[] longest = new double[m_typeFirst.Length];
            foreach ((int start, int end) in GetGuideRanges())
            {
                int type = GetTypeOf(start);
                for (int i = GetParent(start) < 0 ? start + 1 : start + 2; i < end; i++)
                    longest[type] = Math.Max(longest[type], (guides[i] - guides[i - 1]).Length);
            }
            return longest;
        }

        private void WriteOffsets(Vec[] target, Vec[] guides, Rotation[] frames, bool[] guideMoved, bool runMoved, int level, int runIndex, byte[] set)
        {
            Run run = m_movingRuns[runIndex];
            Follow[] follows = new Follow[run.Count];
            bool changed = runMoved;
            for (int i = 0; i < run.Count; i++)
            {
                follows[i] = GetFollow(set, level, runIndex, i);
                changed |= !follows[i].IsCurl && (guideMoved[follows[i].A] || guideMoved[follows[i].B] || guideMoved[follows[i].C]);
                changed |= follows[i].IsRod && !frames[follows[i].A].IsNear(m_frames[follows[i].A]);
            }
            if (!changed)
                return;

            Vec[] drawn = new Vec[run.Count];
            for (int i = 0; i < run.Count; i++)
            {
                if (follows[i].IsCurl)
                    continue;

                Vec basis = follows[i].Blend(guides);
                Vec offset = follows[i].ToStored(target[i] - basis, frames);
                drawn[i] = basis + follows[i].ToHair(PutOffset(set, level, run.Source + i, offset), frames);
            }

            bool[] curl = follows.Select(f => f.IsCurl).ToArray();
            for (int i = 0; i < run.Count; i++)
            {
                if (!curl[i])
                    continue;

                GetNeighbours(curl, i, out int before, out int after);
                Vec along = drawn[after] - drawn[before];
                Vec local = Rotation.FromZ(along).Inverse.Apply(target[i] - drawn[before]);
                PutOffset(set, level, run.Source + i, new Vec(
                    Math.Sqrt(local.X * local.X + local.Y * local.Y),
                    local.Z / Math.Max(along.Length, 1e-9),
                    Math.Atan2(local.X, local.Y)));
            }
        }

        private void WriteLengths(Vec[] points, bool[] moved, byte[] set)
        {
            // many hairs have one list for all strands with the same positions along them, so those keep it
            bool shared = m_setTables[17].Count != PointCount;
            for (int i = 0; i < StrandCount; i++)
            {
                if (!moved[i])
                    continue;

                double[] along = new double[Counts[i]];
                for (int k = 1; k < along.Length; k++)
                    along[k] = along[k - 1] + (points[Starts[i] + k] - points[Starts[i] + k - 1]).Length;
                double length = along[along.Length - 1];
                PutHalf(set, 19, i, length);
                for (int k = 0; k < along.Length && !shared; k++)
                    PutHalf(set, 17, Starts[i] + k, along[k] / Math.Max(length, 1e-9));
            }
        }

        private static void PutBytes(byte[] data, Table table, int index, byte[] value)
        {
            Buffer.BlockCopy(value, 0, data, table.Offset + index * value.Length, value.Length);
        }

        private void PutFloat(byte[] data, int table, int index, double value) => PutBytes(data, m_hairTables[table], index, BitConverter.GetBytes((float)value));

        private void PutVec(byte[] data, int table, int index, Vec value)
        {
            PutFloat(data, table, index * 3, value.X);
            PutFloat(data, table, index * 3 + 1, value.Y);
            PutFloat(data, table, index * 3 + 2, value.Z);
        }

        private void PutRotation(byte[] data, int table, int index, Rotation value, double scale)
        {
            PutFloat(data, table, index * 4, value.X * scale);
            PutFloat(data, table, index * 4 + 1, value.Y * scale);
            PutFloat(data, table, index * 4 + 2, value.Z * scale);
            PutFloat(data, table, index * 4 + 3, value.W * scale);
        }

        private Vec PutOffset(byte[] set, int level, int index, Vec value)
        {
            int slot = OffsetSlot(index);
            return new Vec(PutHalf(set, 3 + level, slot, value.X), PutHalf(set, 6 + level, slot, value.Y), PutHalf(set, 9 + level, slot, value.Z));
        }

        private double PutHalf(byte[] set, int table, int index, double value)
        {
            ushort half = ToHalf(value);
            PutBytes(set, m_setTables[table], index, BitConverter.GetBytes(half));
            return HalfUtils.Unpack(half);
        }

        // HalfUtils.Pack cuts the rest off, this takes the nearest
        private static ushort ToHalf(double value)
        {
            ushort half = HalfUtils.Pack((float)value);
            ushort next = (ushort)(half + 1);
            return Math.Abs(HalfUtils.Unpack(next) - value) < Math.Abs(HalfUtils.Unpack(half) - value) ? next : half;
        }
    }
}
