using Frosty.Core;
using System;
using System.IO;
using System.Linq;

namespace StrandHairPlugin
{
    // one hair out of its two resources: strands fixed to the head, and strands that follow simulated guides
    public partial class StrandHair
    {
        private const int HairTables = 36;
        private const int SetTables = 25;
        private const int Levels = 3;
        private const int PatternSize = 256;

        internal struct Table
        {
            public int Count;
            public int Offset;
        }

        // the points of one strand
        private struct Run
        {
            public int Group;
            public int Point;
            public int Count;
            public int Source;
        }

        private readonly byte[] m_hair;
        private readonly byte[] m_set;
        private readonly Table[] m_hairTables;
        private readonly Table[] m_setTables;
        private readonly Vec m_origin;
        private readonly int m_rodPoints;

        private Run[] m_fixedRuns;
        private Run[] m_movingRuns;
        private Vec[] m_guides;
        private int[] m_guideStarts = new int[0];
        private Rotation[] m_frames;
        private int[] m_typeFirst;
        private int[] m_typeSize;
        private int[] m_typeStart;
        private int[] m_typeStride;
        private bool[] m_typeIsRod;
        private (int Point, int Stride)[] m_parents;
        private int[] m_pattern;

        public int StrandCount { get; private set; }
        public int PointCount { get; private set; }
        public int FixedCount { get; private set; }
        public int GuideCount => m_guideStarts.Length;

        // points of all strands in a row; strand i has Counts[i] of them from Starts[i]
        public Vec[] Points { get; private set; }
        public int[] Starts { get; private set; }
        public int[] Counts { get; private set; }
        public int[] Groups { get; private set; }
        public bool[] IsMoving { get; private set; }

        // where each fixed strand is among the fixed ones
        private int[] m_fixedIndex;

        // an earlier import took it out: it lies on another strand, root on the texture and all
        public bool[] IsRemoved { get; private set; }

        // per strand group the settings that a braid swings by, to compare them
        public string[] Swings { get; set; }

        public byte[] HairData => m_hair;
        public byte[] SetData => m_set;

        public StrandHair(byte[] hair, byte[] set, Vec firstRenderPoint, int rodSimPointCount, byte[] gameSet = null)
        {
            m_hair = hair;
            m_set = set;
            m_origin = firstRenderPoint;
            m_rodPoints = rodSimPointCount;
            m_hairTables = ReadTables(hair, HairTables);
            m_setTables = ReadTables(set, SetTables);
            Read();

            IsRemoved = new bool[StrandCount];
            for (int i = 0; i < StrandCount && gameSet?.Length == set.Length; i++)
                IsRemoved[i] = SetInt(22, i) != BitConverter.ToInt32(gameSet, m_setTables[22].Offset + i * 4);
        }

        internal static Table[] ReadTables(byte[] data, int count)
        {
            Table[] tables = new Table[count];
            for (int i = 0; i < count; i++)
            {
                tables[i].Count = (int)Math.Min(BitConverter.ToUInt32(data, i * 12), int.MaxValue);
                tables[i].Offset = (int)Math.Min(BitConverter.ToUInt64(data, i * 12 + 4), int.MaxValue);
                if (tables[i].Count > data.Length || tables[i].Offset > data.Length)
                    throw new InvalidDataException("this hair has a layout that isn't known");
            }
            return tables;
        }

        private int SetInt(int table, int index) => BitConverter.ToInt32(m_set, m_setTables[table].Offset + index * 4);
        private double SetHalf(int table, int index) => HalfUtils.Unpack(BitConverter.ToUInt16(m_set, m_setTables[table].Offset + index * 2));

        private int[] HairInts(int table, int count)
        {
            int[] values = new int[count];
            Buffer.BlockCopy(m_hair, m_hairTables[table].Offset, values, 0, count * 4);
            return values;
        }

        private float[] HairFloats(int table, int count)
        {
            float[] values = new float[count];
            Buffer.BlockCopy(m_hair, m_hairTables[table].Offset, values, 0, count * 4);
            return values;
        }

        private Run[] ReadRuns(int table)
        {
            Run[] runs = new Run[m_setTables[table].Count];
            for (int i = 0; i < runs.Length; i++)
            {
                uint first = (uint)SetInt(table, i * 2);
                uint second = (uint)SetInt(table, i * 2 + 1);
                runs[i] = new Run { Group = (int)(first & 0xFF), Point = (int)(first >> 8), Count = (int)(second & 0xFF), Source = (int)(second >> 8) };
            }
            return runs;
        }

        private void Read()
        {
            StrandCount = m_setTables[20].Count;
            Counts = new int[StrandCount];
            Starts = new int[StrandCount];
            for (int i = 0; i < StrandCount; i++)
            {
                Counts[i] = m_set[m_setTables[24].Offset + i];
                Starts[i] = PointCount;
                PointCount += Counts[i];
            }

            m_fixedRuns = ReadRuns(15);
            m_movingRuns = ReadRuns(16);
            if (m_fixedRuns.Sum(r => r.Count) + m_movingRuns.Sum(r => r.Count) != PointCount)
                throw new InvalidDataException("its strands and points don't add up");

            Points = new Vec[PointCount];
            Groups = new int[StrandCount];
            IsMoving = new bool[StrandCount];
            MarkStrands(m_fixedRuns, false);
            MarkStrands(m_movingRuns, true);
            m_fixedIndex = new int[StrandCount];
            for (int i = 0; i < StrandCount; i++)
                m_fixedIndex[i] = IsMoving[i] ? -1 : FixedCount++;

            foreach (Run run in m_fixedRuns)
            {
                for (int i = 0; i < run.Count; i++)
                    Points[run.Point + i] = m_origin + new Vec(SetHalf(12, run.Source + i), SetHalf(13, run.Source + i), SetHalf(14, run.Source + i));
            }

            if (m_movingRuns.Length > 0)
            {
                float[] guides = HairFloats(11, m_hairTables[11].Count * 3);
                m_guides = new Vec[m_hairTables[11].Count];
                for (int i = 0; i < m_guides.Length; i++)
                    m_guides[i] = new Vec(guides[i * 3], guides[i * 3 + 1], guides[i * 3 + 2]);

                m_guideStarts = new[] { 0 }.Concat(HairInts(33, m_hairTables[33].Count - 1)).ToArray();
                m_typeFirst = HairInts(13, m_hairTables[13].Count);
                m_typeSize = HairInts(14, m_hairTables[14].Count);
                m_typeStart = (int[])m_typeFirst.Clone();
                m_typeStride = (int[])m_typeSize.Clone();
                int[] parents = HairInts(24, m_hairTables[24].Count);
                m_parents = Enumerable.Range(0, parents.Length / 2).Select(i => (parents[i * 2], parents[i * 2 + 1])).ToArray();
                // braids and ponytails: all strands of the type follow one guide and turn with it
                int[] rods = HairInts(25, m_hairTables[25].Count);
                m_typeIsRod = rods.Select(r => r != 0).ToArray();
                for (int i = 0; i < rods.Length; i++)
                {
                    if (rods[i] == 0)
                        continue;
                    m_typeStride[i] = 0;
                    // loose hair joins a ponytail this many points down its guide
                    m_typeStart[i] += rods[i] & 0xFFFF;
                }
                m_pattern = HairInts(30, m_hairTables[30].Count);
                m_frames = ReadFrames(m_hair);
                ReadMoving(0, Points);
            }
        }

        private Rotation[] ReadFrames(byte[] hair)
        {
            Rotation[] frames = new Rotation[m_rodPoints];
            for (int i = 0; i < frames.Length; i++)
                frames[i] = ReadFrame(hair, i);
            return frames;
        }

        private Rotation ReadFrame(byte[] hair, int point)
        {
            int offset = m_hairTables[22].Offset + point * 16;
            return Normalize(new Rotation
            {
                X = BitConverter.ToSingle(hair, offset),
                Y = BitConverter.ToSingle(hair, offset + 4),
                Z = BitConverter.ToSingle(hair, offset + 8),
                W = BitConverter.ToSingle(hair, offset + 12)
            });
        }

        private int StrandAt(int point)
        {
            int index = Array.BinarySearch(Starts, point);
            return index >= 0 ? index : ~index - 1;
        }

        private void MarkStrands(Run[] runs, bool moving)
        {
            foreach (Run run in runs)
            {
                for (int strand = StrandAt(run.Point); strand < StrandCount && Starts[strand] < run.Point + run.Count; strand++)
                {
                    Groups[strand] = run.Group;
                    IsMoving[strand] = moving;
                }
            }
        }

        // what a point of a moving strand follows: a point on each of three guides, and their weights
        private struct Follow
        {
            public int A, B, C;
            public double WeightA, WeightB, WeightC;
            public bool IsCurl;
            public bool IsRod;

            public Vec Blend(Vec[] guides) => guides[A] * WeightA + guides[B] * WeightB + guides[C] * WeightC;

            // offsets from a rod are stored in the frame of its point
            public Vec ToHair(Vec offset, Rotation[] frames) => IsRod ? frames[A].Apply(offset) : offset;
            public Vec ToStored(Vec offset, Rotation[] frames) => IsRod ? frames[A].Inverse.Apply(offset) : offset;
        }

        private Follow GetFollow(byte[] set, int level, int runIndex, int index)
        {
            int pattern = (m_movingRuns[runIndex].Group * PatternSize + index) * 4;
            int point = m_pattern[pattern];
            int type = m_pattern[pattern + 3];
            int offset = m_setTables[level].Offset + runIndex * 8;
            double a = set[offset + 6] / 255.0;
            double b = set[offset + 7] / 255.0;
            return new Follow
            {
                A = m_typeStart[type] + BitConverter.ToUInt16(set, offset) * m_typeStride[type] + point,
                B = m_typeStart[type] + BitConverter.ToUInt16(set, offset + 2) * m_typeStride[type] + point,
                C = m_typeStart[type] + BitConverter.ToUInt16(set, offset + 4) * m_typeStride[type] + point,
                WeightA = a,
                WeightB = b,
                WeightC = 1 - a - b,
                IsCurl = m_pattern[pattern + 1] != 0,
                IsRod = m_typeIsRod[type]
            };
        }

        // the first and last of every 64 slots stay empty
        private static int OffsetSlot(int index) => index / 62 * 64 + index % 62 + 1;

        private bool HasLevel(int level) => m_hairTables[6 + level].Count > 0;

        private void ReadMoving(int level, Vec[] points)
        {
            for (int r = 0; r < m_movingRuns.Length; r++)
            {
                Run run = m_movingRuns[r];
                bool[] curl = new bool[run.Count];
                for (int i = 0; i < run.Count; i++)
                {
                    int slot = OffsetSlot(run.Source + i);
                    Vec offset = new Vec(SetHalf(3 + level, slot), SetHalf(6 + level, slot), SetHalf(9 + level, slot));
                    Follow follow = GetFollow(m_set, level, r, i);
                    curl[i] = follow.IsCurl;
                    points[run.Point + i] = follow.IsCurl ? offset : follow.Blend(m_guides) + follow.ToHair(offset, m_frames);
                }

                for (int i = 0; i < run.Count; i++)
                {
                    if (!curl[i])
                        continue;

                    GetNeighbours(curl, i, out int before, out int after);
                    Vec from = points[run.Point + before];
                    Vec along = points[run.Point + after] - from;
                    Vec stored = points[run.Point + i];
                    Vec local = new Vec(stored.X * Math.Sin(stored.Z), stored.X * Math.Cos(stored.Z), stored.Y * along.Length);
                    points[run.Point + i] = from + Rotation.FromZ(along).Apply(local);
                }
            }
        }

        // a curl point sits around the line between the nearest points that aren't curls
        private static void GetNeighbours(bool[] curl, int index, out int before, out int after)
        {
            before = index;
            while (before >= 0 && curl[before])
                before--;
            after = index;
            while (after < curl.Length && curl[after])
                after++;
            if (before < 0 || after == curl.Length)
                throw new InvalidDataException("a curl has no start or end");
        }
    }
}
