using System;
using System.Collections.Generic;
using System.Linq;

namespace StrandHairPlugin
{
    // The game draws every strand in its list, and one with its points close together flashes or sparkles.
    // So a removed strand lies on one that stays, and moves with it.
    public partial class StrandHair
    {
        // room between the points of what sticks out where a whole braid or tail is gone
        private const double TuftStep = 0.002;
        private const double HiddenRadius = 0.002;

        // skin moves with the face, so a removed strand goes onto one close by, but not all onto the nearest
        private const double TwinDistance = 0.02;

        // guide points past the first four are only held to the head where both ends of the hair are
        private const int LooseMask = 15;

        // a line that a removed strand can lie on
        private class Cover
        {
            private readonly Vec[] m_points;
            private readonly double[] m_along;

            // -1 when the line isn't one of a strand
            public int Strand { get; }

            // the place on the head that the line starts from, and the braid or ponytail it runs through
            public StrandRoot Root = StrandRoot.None;
            public int Rod = -1;

            // how much of the line is used
            public double Part { get; }
            public double Length { get; }

            // no longer than the removed strand, and a line that is too short goes straight on
            public Cover(Vec[] points, int strand, double shortest = 0, double longest = double.MaxValue)
            {
                m_points = points;
                m_along = GetPositions(points);
                Strand = strand;
                double length = Math.Max(1e-4, GetLength(points));
                Length = Math.Min(longest, Math.Max(shortest, length));
                Part = Length / length;
            }

            // 0 is the root and 1 the tip, further out it goes straight on
            public Vec GetPoint(double along)
            {
                along *= Part;
                int k = 1;
                while (k < m_along.Length - 1 && m_along[k] < along)
                    k++;
                double part = m_along[k] - m_along[k - 1];
                double t = part <= 0 ? 0 : (along - m_along[k - 1]) / part;
                return m_points[k - 1] * (1 - t) + m_points[k] * t;
            }

            // the point of the line closest to that place
            public int GetIndex(double along) => Enumerable.Range(0, m_along.Length).OrderBy(i => Math.Abs(m_along[i] - along * Part)).First();
        }

        // a strand group with nothing left in it
        private class LostGroup
        {
            public double[] Along;

            // one for all, or one for each guide
            public Cover[] Covers;

            public Cover GetCover(int guide) => Covers[Math.Min(guide, Covers.Length - 1)];
        }

        private static double GetLength(Vec[] points) => points.Skip(1).Select((p, i) => (p - points[i]).Length).Sum();

        internal static double[] GetPositions(Vec[] points)
        {
            double[] along = new double[points.Length];
            for (int i = 1; i < along.Length; i++)
                along[i] = along[i - 1] + (points[i] - points[i - 1]).Length;
            double length = along[along.Length - 1];
            for (int i = 0; i < along.Length; i++)
                along[i] = length > 0 ? along[i] / length : (double)i / Math.Max(1, along.Length - 1);
            return along;
        }

        private Vec[] GetStrand(Vec[] points, int strand)
        {
            Vec[] result = new Vec[Counts[strand]];
            Array.Copy(points, Starts[strand], result, 0, result.Length);
            return result;
        }

        private int GetNearest(IEnumerable<int> strands, Vec[] points, Vec root)
        {
            int nearest = -1;
            double distance = double.MaxValue;
            foreach (int strand in strands)
            {
                double d = (points[Starts[strand]] - root).Length;
                if (d >= distance)
                    continue;
                distance = d;
                nearest = strand;
            }
            return nearest;
        }

        // the strands with room for as many points, or the longest one there is
        private int[] GetLongEnough(IEnumerable<int> strands, Vec[] points, double length)
        {
            int[] all = strands.ToArray();
            double[] lengths = all.Select(i => GetLength(GetStrand(points, i))).ToArray();
            int[] result = all.Where((s, i) => lengths[i] >= length).ToArray();
            return result.Length > 0 || all.Length == 0 ? result : new[] { all[Array.IndexOf(lengths, lengths.Max())] };
        }

        // one of the strands that start near each root, a different one every time
        private int[] GetNear(int[] strands, int[] possible, Vec[] points)
        {
            const double size = TwinDistance / 4;
            Dictionary<(int, int, int), (int[] Strands, int Next)> cells = new Dictionary<(int, int, int), (int[], int)>();
            int[] result = new int[strands.Length];
            for (int i = 0; i < strands.Length; i++)
            {
                Vec root = Points[Starts[strands[i]]];
                (int x, int y, int z) = ((int)Math.Floor(root.X / size), (int)Math.Floor(root.Y / size), (int)Math.Floor(root.Z / size));
                if (!cells.TryGetValue((x, y, z), out (int[] Strands, int Next) near))
                {
                    Vec middle = new Vec((x + 0.5) * size, (y + 0.5) * size, (z + 0.5) * size);
                    double[] distances = possible.Select(s => (points[Starts[s]] - middle).Length).ToArray();
                    double limit = distances.Min() + TwinDistance;
                    near = (possible.Where((s, k) => distances[k] <= limit).ToArray(), 0);
                }
                result[i] = near.Strands[near.Next % near.Strands.Length];
                cells[(x, y, z)] = (near.Strands, near.Next + 1);
            }
            return result;
        }

        // for each removed strand one of the same kind that stays, -1 when there is none
        private int[] GetTwins(Vec[] points, bool[] removed)
        {
            int[] twins = Enumerable.Repeat(-1, StrandCount).ToArray();
            ILookup<(int, int, bool), int> left = Enumerable.Range(0, StrandCount).Where(i => !removed[i]).ToLookup(i => (Counts[i], Groups[i], IsMoving[i]));
            foreach (var gone in Enumerable.Range(0, StrandCount).Where(i => removed[i]).GroupBy(i => (Counts[i], Groups[i], IsMoving[i])))
            {
                int[] all = gone.ToArray();
                int[] possible = left[gone.Key].ToArray();
                if (possible.Length == 0)
                    continue;
                // simulated ones share the guides of their twin, so those can be anywhere
                int[] found = gone.Key.Item3 ? null : GetNear(all, possible, points);
                for (int i = 0; i < all.Length; i++)
                    twins[all[i]] = found == null ? possible[(int)((long)i * possible.Length / all.Length)] : found[i];
            }
            return twins;
        }

        // removed strands that are fixed to the head, or have a twin. Returns the strand that each of them lies on
        private int[] PlaceRemoved(Vec[] points, bool[] removed, int[] twins)
        {
            int[] result = (int[])twins.Clone();
            for (int i = 0; i < StrandCount; i++)
            {
                if (removed[i] && twins[i] >= 0)
                    Array.Copy(points, Starts[twins[i]], points, Starts[i], Counts[i]);
            }

            int[] left = Enumerable.Range(0, StrandCount).Where(i => !removed[i] && !IsMoving[i]).ToArray();
            foreach (var gone in Enumerable.Range(0, StrandCount).Where(i => removed[i] && twins[i] < 0 && !IsMoving[i] && left.Length > 0).GroupBy(i => Counts[i]))
            {
                int[] all = gone.ToArray();
                double shortest = TuftStep * (gone.Key - 1);
                int[] found = GetNear(all, GetLongEnough(left, points, shortest), points);
                for (int i = 0; i < all.Length; i++)
                {
                    result[all[i]] = found[i];
                    double size = GetLength(GetStrand(Points, all[i]));
                    Cover cover = new Cover(GetStrand(points, found[i]), found[i], Math.Min(size, shortest / 2), size);
                    double[] along = GetPositions(GetStrand(Points, all[i]));
                    for (int k = 0; k < along.Length; k++)
                        points[Starts[all[i]] + k] = cover.GetPoint(along[k]);
                }
            }
            return result;
        }

        private StrandRoot GetRoot(int strand) => new StrandRoot { IsFixed = true, Index = m_fixedIndex[strand] };

        private int GetGuideIndex(int point)
        {
            int index = Array.BinarySearch(m_guideStarts, point);
            return index >= 0 ? index : ~index - 1;
        }

        private StrandRoot GetGuideRoot(int point) => new StrandRoot { Index = GetGuideIndex(point) };

        // the point of a braid or ponytail that the guides of a type end on, -1 for most
        private int GetTie(int type)
        {
            if (type >= m_parents.Length || m_parents[type].Point < 1 || m_typeSize[type] < 2)
                return -1;
            int point = m_parents[type].Point;
            return (m_guides[point] - m_guides[m_typeFirst[type] + m_typeSize[type] - 1]).Length < SamePoint ? point : -1;
        }

        // the place on the head that holds the other end of a guide, none for most
        private StrandRoot GetEndRoot(int type, int guide)
        {
            int mask = HairInts(19, m_hairTables[19].Count)[type];
            bool isHeld = mask != -1 && GetTie(type) < 0 && type < m_hairTables[20].Count && (mask >> m_typeSize[type] - 1 & 1) != 0;
            return isHeld ? new StrandRoot { Index = HairInts(20, m_hairTables[20].Count)[type] + guide } : StrandRoot.None;
        }

        private int PatternAt(int group, int index, int column) => m_pattern[(group * PatternSize + index) * 4 + column];

        // guides that no strand needs anymore go onto strands that stay, and the removed strands with them
        private Dictionary<int, LostGroup> MoveLostGuides(Vec[] points, bool[] removed, Vec[] guides, bool[] guideMoved, StrandHairChange change)
        {
            Dictionary<int, LostGroup> lost = new Dictionary<int, LostGroup>();
            Dictionary<int, int> firstRuns = new Dictionary<int, int>();
            HashSet<int> stay = new HashSet<int>();
            for (int r = 0; r < m_movingRuns.Length; r++)
            {
                int group = m_movingRuns[r].Group;
                if (!firstRuns.ContainsKey(group))
                    firstRuns.Add(group, r);
                if (!removed[StrandAt(m_movingRuns[r].Point)])
                    stay.Add(group);
            }
            if (stay.Count == firstRuns.Count)
                return lost;

            int[] GetTypes(int group) => Enumerable.Range(0, m_movingRuns[firstRuns[group]].Count).Select(i => PatternAt(group, i, 3)).Distinct().ToArray();
            HashSet<int> used = new HashSet<int>(stay.SelectMany(GetTypes));
            for (int count = 0; count != used.Count;)
            {
                count = used.Count;
                foreach (int type in used.ToArray())
                {
                    if (type < m_parents.Length && m_parents[type].Point >= 1)
                        used.Add(GetTypeOf(m_parents[type].Point));
                }
            }

            int[] left = Enumerable.Range(0, StrandCount).Where(i => !removed[i] && IsMoving[i]).ToArray();
            int[] leftFixed = Enumerable.Range(0, StrandCount).Where(i => !removed[i] && !IsMoving[i]).ToArray();
            int[] pins = HairInts(19, m_hairTables[19].Count);
            bool IsPinned(int group) => GetTypes(group).Any(t => t < pins.Length && (pins[t] & ~LooseMask) != 0);
            if (leftFixed.Length == 0)
                leftFixed = left.Where(i => IsPinned(Groups[i])).ToArray();

            // what the removed hair can start from: fixed strands, and guides that aren't on another one
            List<(Vec Place, StrandRoot Root)> roots = leftFixed.Where(i => !IsMoving[i]).Select(i => (points[Starts[i]], GetRoot(i))).ToList();
            roots.AddRange(m_guideStarts.Where(g => used.Contains(GetTypeOf(g)) && GetParent(g) < 0).Select(g => (guides[g], GetGuideRoot(g))));
            (Vec Place, StrandRoot Root) GetNearestRoot(Vec place)
            {
                (Vec Place, StrandRoot Root) nearest = (place, StrandRoot.None);
                double distance = double.MaxValue;
                foreach ((Vec Place, StrandRoot Root) root in roots)
                {
                    double d = (root.Place - place).Length;
                    if (d >= distance)
                        continue;
                    distance = d;
                    nearest = root;
                }
                return nearest;
            }

            Vec[] GetGuide(int type) => guides.Skip(m_typeFirst[type]).Take(m_typeSize[type]).ToArray();
            bool IsAlike(int type, int other) => Swings == null || Math.Max(type, other) >= Swings.Length || Swings[type] == Swings[other];
            // the middle of a braid or ponytail that stays hides another best, one with as many points and the same settings swings the same way
            Cover GetRodCover(int type, Vec root, double shortest, double longest)
            {
                bool IsSame(int t) => m_typeSize[t] == m_typeSize[type] && m_typeStart[t] - m_typeFirst[t] == m_typeStart[type] - m_typeFirst[type];
                int[] rods = used.Where(t => m_typeIsRod[t] && m_typeSize[t] > 1 && GetParent(m_typeFirst[t]) < 0).OrderBy(t => GetLength(GetGuide(t)) < shortest)
                    .ThenBy(t => !IsSame(t)).ThenBy(t => t < pins.Length && (pins[t] & ~LooseMask) != 0).ThenBy(t => !IsAlike(type, t)).ThenBy(t => (guides[m_typeFirst[t]] - root).Length).ThenBy(t => t).ToArray();
                if (rods.Length == 0)
                    return null;
                if (IsSame(rods[0]))
                    change.SameRods[type] = rods[0];
                return new Cover(GetGuide(rods[0]), -1, shortest / 2, IsSame(rods[0]) ? double.MaxValue : longest) { Root = GetGuideRoot(m_typeFirst[rods[0]]), Rod = m_typeFirst[rods[0]] };
            }

            // where on the covering strand the points of a type of guide are
            Dictionary<int, double[]> places = new Dictionary<int, double[]>();
            Dictionary<int, Cover> typeCovers = new Dictionary<int, Cover>();
            // the point that a group ends on when the braid there isn't its own, so that braid goes first
            int GetTieOf(int[] types) => types.Select(GetTie).Where(p => p >= 0 && !types.Contains(GetTypeOf(p))).DefaultIfEmpty(-1).First();
            foreach (int group in firstRuns.Keys.Where(g => !stay.Contains(g)).OrderBy(g => GetTieOf(GetTypes(g)) >= 0).ThenByDescending(g => GetTypes(g).Length).ThenBy(g => g).ToArray())
            {
                Run run = m_movingRuns[firstRuns[group]];
                int[] types = GetTypes(group);
                int[] goes = types.Where(t => !used.Contains(t) && !places.ContainsKey(t)).OrderBy(t => GetTie(t) >= 0).ToArray();
                int strand = StrandAt(run.Point);
                Vec root = Points[run.Point];
                bool isShared = types.Any(t => m_typeIsRod[t] || t < m_parents.Length && m_parents[t].Point >= 1 && m_parents[t].Stride == 0);
                int number = isShared ? 1 : types.Min(GetGuideCount);
                int parent = GetParent(m_typeFirst[types[0]]);
                Dictionary<(int, int), double> known = new Dictionary<(int, int), double>();
                LostGroup result = new LostGroup();

                double size = GetLength(GetStrand(Points, strand));
                double shortest = Math.Min(size, TuftStep * (run.Count - 1));
                Cover Make(int s, double longest = double.MaxValue)
                {
                    Vec[] line = GetStrand(points, s);
                    (Vec place, StrandRoot start) = IsMoving[s] ? GetNearestRoot(line[0]) : (line[0], GetRoot(s));
                    Vec step = place - line[0];
                    double[] along = GetPositions(line);
                    for (int i = 0; i < line.Length; i++)
                        line[i] += step * (1 - along[i]);
                    return new Cover(line, s, shortest / 2, longest) { Root = start };
                }
                int[] GetPossible(IEnumerable<int> first)
                {
                    int[] found = GetLongEnough(first, points, shortest);
                    return found.Length > 1 || found.Length == 1 && GetLength(GetStrand(points, found[0])) >= shortest ? found
                        : GetLongEnough(left.Concat(leftFixed), points, shortest);
                }
                int placed = types.Where(typeCovers.ContainsKey).DefaultIfEmpty(-1).First();
                int kept = types.Where(used.Contains).DefaultIfEmpty(-1).First();
                int tie = GetTieOf(types);
                if (tie >= 0)
                {
                    // the game keeps its end there, so it lies on the braid up to that point
                    int rod = GetTypeOf(tie);
                    int first = m_typeFirst[rod];
                    bool isGone = places.TryGetValue(rod, out double[] along);
                    if (!isGone)
                        along = GetPositions(GetGuide(rod));
                    result.Covers = new[] { isGone ? typeCovers[rod] : new Cover(GetGuide(rod), -1) { Root = GetGuideRoot(first), Rod = first } };
                    foreach (int type in types.Where(t => GetTie(t) >= 0))
                    {
                        known[(type, m_typeSize[type] - 2)] = along[tie - first - 1];
                        known[(type, m_typeSize[type] - 1)] = along[tie - first];
                    }
                }
                else if (parent >= 0)
                {
                    // hangs on hair of another group
                    Vec end = guides[parent] - guides[parent - 1];
                    end = guides[parent] + end * (TuftStep * run.Count / Math.Max(1e-6, end.Length));
                    StrandRoot start = typeCovers.TryGetValue(GetTypeOf(parent), out Cover gone) ? gone.Root : GetGuideRoot(parent);
                    result.Covers = new[] { new Cover(new[] { guides[parent - 1], guides[parent], end }, -1) { Root = start } };
                    kept = -1;
                }
                else if (placed >= 0)
                    result.Covers = new[] { typeCovers[placed] };
                else if (kept >= 0)
                {
                    int other = stay.Where(g => GetTypes(g).Contains(kept)).DefaultIfEmpty(-1).First();
                    int[] possible = GetLongEnough(left.Where(i => Groups[i] == other), points, shortest);
                    if (other < 0)
                    {
                        // only other hair hangs on it, so along the guide itself
                        Vec[] line = GetGuide(kept);
                        double[] along = GetPositions(line);
                        for (int i = 0; i < line.Length; i++)
                            known[(kept, i - m_typeStart[kept] + m_typeFirst[kept])] = along[i];
                        result.Covers = new[] { new Cover(line, -1) { Root = GetGuideRoot(m_typeFirst[kept]), Rod = m_typeFirst[kept] } };
                    }
                    else
                        result.Covers = Enumerable.Range(0, number).Select(k => Make(GetNearest(possible, points, isShared ? root : m_guides[m_typeFirst[types[0]] + k * m_typeSize[types[0]]]))).ToArray();
                    if (other >= 0)
                    {
                        double[] places2 = GetPositions(GetStrand(points, result.Covers[0].Strand));
                        for (int i = 0; i < places2.Length; i++)
                        {
                            (int, int) key = (PatternAt(other, i, 3), PatternAt(other, i, 0));
                            if (PatternAt(other, i, 1) == 0 && used.Contains(key.Item1) && !known.ContainsKey(key))
                                known.Add(key, places2[i] / result.Covers[0].Part);
                        }
                    }
                }
                else if (types.Any(t => m_typeIsRod[t]) && !IsPinned(group) && GetRodCover(types.First(t => m_typeIsRod[t]), root, shortest, size) is Cover rodCover)
                {
                    result.Covers = new[] { rodCover };
                    foreach (int type in types.Where(change.SameRods.ContainsKey))
                        places.Add(type, GetPositions(GetGuide(change.SameRods[type])).Select(p => p / rodCover.Part).ToArray());
                }
                else
                {
                    int[] possible = GetPossible(IsPinned(group) ? leftFixed : left);
                    result.Covers = isShared ? new[] { Make(GetNearest(possible, points, root), size) }
                        : Enumerable.Range(0, number).Select(k => Make(possible[(int)((long)k * possible.Length / number)], size)).ToArray();
                }

                foreach (int type in types.Where(places.ContainsKey))
                {
                    for (int i = 0; i < places[type].Length; i++)
                        known[(type, i - m_typeStart[type] + m_typeFirst[type])] = places[type][i];
                }

                result.Along = Stretch(group, GetPositions(GetStrand(Points, strand)), known, TuftStep / result.Covers[0].Length);
                foreach (int type in goes)
                {
                    if (!places.ContainsKey(type))
                        places.Add(type, PlaceGuidePoints(group, type, result));
                    if (isShared || parent >= 0)
                        typeCovers.Add(type, result.Covers[0]);
                    MoveType(type, result, places[type], guides, guideMoved, p => GetNearestRoot(p).Root, change);
                    if (!m_typeIsRod[type])
                        change.Covers[type] = result.Covers.Where(c => c.Strand >= 0 && IsMoving[c.Strand]).SelectMany(c => GetTypes(Groups[c.Strand])).Distinct().ToArray();
                }
                lost.Add(group, result);
            }

            for (int r = 0; r < m_movingRuns.Length; r++)
            {
                if (lost.ContainsKey(m_movingRuns[r].Group))
                    FollowFirstGuide(r, change.SetData);
            }
            return lost;
        }

        private int GetGuideCount(int type)
        {
            int end = type + 1 < m_typeFirst.Length ? m_typeFirst[type + 1] : m_guides.Length;
            return (end - m_typeFirst[type]) / Math.Max(1, m_typeSize[type]);
        }

        // positions along the strand, changed so that the known guide points are at theirs
        private double[] Stretch(int group, double[] along, Dictionary<(int, int), double> known, double step)
        {
            double[] result = new double[along.Length];
            int last = -1;
            for (int i = 0; i < along.Length; i++)
            {
                if (PatternAt(group, i, 1) != 0 || !known.TryGetValue((PatternAt(group, i, 3), PatternAt(group, i, 0)), out double place))
                    continue;
                if (last >= 0 ? place <= result[last] : place < i * step / 4)
                    continue;
                double from = last < 0 ? 0 : result[last];
                int first = Math.Max(last, 0);
                for (int k = first; k < i; k++)
                    result[k] = from + (place - from) * (along[k] - along[first]) / Math.Max(1e-9, along[i] - along[first]);
                result[i] = place;
                last = i;
            }
            if (last < 0)
                return along;

            bool fits = 1 - result[last] >= step * (along.Length - 1 - last);
            for (int k = last + 1; k < along.Length; k++)
            {
                result[k] = fits ? result[last] + (1 - result[last]) * (along[k] - along[last]) / Math.Max(1e-9, 1 - along[last])
                    : result[last] + step * (k - last);
            }
            return result;
        }

        // the same for the points of a guide, also those that no strand of the group follows
        private double[] PlaceGuidePoints(int group, int type, LostGroup lost)
        {
            double[] places = Enumerable.Repeat(double.NaN, m_typeSize[type]).ToArray();
            int skip = m_typeStart[type] - m_typeFirst[type];
            for (int i = 0; i < lost.Along.Length; i++)
            {
                int point = PatternAt(group, i, 0) + skip;
                if (PatternAt(group, i, 3) == type && PatternAt(group, i, 1) == 0 && point < places.Length && double.IsNaN(places[point]))
                    places[point] = lost.Along[i];
            }

            int first = Array.FindIndex(places, p => !double.IsNaN(p));
            int last = Array.FindLastIndex(places, p => !double.IsNaN(p));
            double[] lengths = new double[places.Length];
            for (int i = 1; i < lengths.Length; i++)
                lengths[i] = lengths[i - 1] + Math.Max(1e-6, (m_guides[m_typeFirst[type] + i] - m_guides[m_typeFirst[type] + i - 1]).Length);
            double scale = last > first ? (places[last] - places[first]) / (lengths[last] - lengths[first]) : 1 / lost.Covers[0].Length;
            for (int i = 0; i < places.Length; i++)
            {
                if (!double.IsNaN(places[i]))
                    continue;
                int before = i < first ? first : i - 1;
                places[i] = places[before] + (lengths[i] - lengths[before]) * scale;
                int after = i;
                while (after < places.Length && double.IsNaN(places[after]) || after == i)
                    after++;
                if (i > first && after < places.Length)
                    places[i] = places[before] + (places[after] - places[before]) * (lengths[i] - lengths[before]) / (lengths[after] - lengths[before]);
            }
            return places;
        }

        private void MoveType(int type, LostGroup lost, double[] places, Vec[] guides, bool[] guideMoved, Func<Vec, StrandRoot> getNearestRoot, StrandHairChange change)
        {
            // only the part that no hair follows is stretched for that
            int last = m_typeStart[type] - m_typeFirst[type];
            if (last <= 0 || last >= places.Length || places[last] <= last * TuftStep / lost.Covers[0].Length)
                last = places.Length - 1;
            int tie = GetTie(type);
            for (int k = 0; k < GetGuideCount(type); k++)
            {
                int start = m_typeFirst[type] + k * m_typeSize[type];
                int parent = GetParent(start);
                Cover cover = lost.GetCover(k);
                // the game puts its first point where the line starts, also when the hair around it starts higher up
                double end = places[last];
                double[] along = parent >= 0 || end <= places[0] ? places : places.Select((p, i) => i < last ? (p - places[0]) * end / (end - places[0]) : p).ToArray();
                for (int i = 0; i < places.Length; i++)
                {
                    Vec place = i < 2 && parent >= 0 ? guides[parent - 1 + i]
                        : tie >= 0 && i >= places.Length - 2 ? guides[tie + 1 + i - places.Length] : cover.GetPoint(along[i]);
                    guides[start + i] = new Vec((float)place.X, (float)place.Y, (float)place.Z);
                    guideMoved[start + i] = true;
                    change.LostGuidePoints.Add(start + i);
                    // a thick braid would be pushed off the head, or out of the one it's in
                    if (start + i < m_rodPoints && start + i < m_hairTables[21].Count)
                        PutFloat(change.HairData, 21, start + i, cover.Rod < 0 ? Math.Min(HiddenRadius, GetRadius(start + i)) : GetRadius(cover.Rod + cover.GetIndex(along[i])));
                }
                if (cover.Root.Index >= 0)
                    change.Roots.Add((GetGuideRoot(start), cover.Root));
                StrandRoot tip = GetEndRoot(type, k);
                StrandRoot tipFrom = tip.Index < 0 ? tip : getNearestRoot(guides[start + places.Length - 1]);
                if (tipFrom.Index >= 0)
                    change.Roots.Add((tip, tipFrom));
            }
        }

        private double GetRadius(int guidePoint) => BitConverter.ToSingle(m_hair, m_hairTables[21].Offset + guidePoint * 4);

        private void FollowFirstGuide(int run, byte[] set)
        {
            for (int level = 0; level < Levels; level++)
            {
                if (!HasLevel(level))
                    continue;
                int offset = m_setTables[level].Offset + run * 8;
                Buffer.BlockCopy(m_set, offset, set, offset + 2, 2);
                Buffer.BlockCopy(m_set, offset, set, offset + 4, 2);
                set[offset + 6] = 255;
                set[offset + 7] = 0;
            }
        }

        private Vec[] GetLostPoints(LostGroup lost, int level, int run)
        {
            Cover cover = lost.GetCover(BitConverter.ToUInt16(m_set, m_setTables[level].Offset + run * 8));
            return lost.Along.Select(cover.GetPoint).ToArray();
        }

        private void CopyMoving(int from, int to, byte[] set)
        {
            for (int level = 0; level < Levels; level++)
            {
                if (!HasLevel(level))
                    continue;
                Buffer.BlockCopy(set, m_setTables[level].Offset + from * 8, set, m_setTables[level].Offset + to * 8, 8);
                for (int i = 0; i < m_movingRuns[to].Count; i++)
                {
                    foreach (int table in new[] { 3 + level, 6 + level, 9 + level })
                        CopyValue(set, table, OffsetSlot(m_movingRuns[from].Source + i), OffsetSlot(m_movingRuns[to].Source + i), 2);
                }
            }
        }

        // length, positions along the strand, and the root on the texture, which also tells an export that it's gone
        private void CopyDetails(bool[] removed, int[] twins, byte[] set)
        {
            bool shared = m_setTables[17].Count != PointCount;
            for (int i = 0; i < StrandCount; i++)
            {
                if (!removed[i])
                    continue;
                int twin = twins[i];
                if (twin >= 0)
                {
                    CopyValue(set, 19, twin, i, 2);
                    if (shared)
                        CopyValue(set, 21, twin, i, 4);
                    for (int k = 0; k < Counts[i] && !shared; k++)
                        CopyValue(set, 17, Starts[twin] + k, Starts[i] + k, 2);
                    CopyValue(set, 22, twin, i, 4);
                }
                if (BitConverter.ToInt32(set, m_setTables[22].Offset + i * 4) == SetInt(22, i))
                    set[m_setTables[22].Offset + i * 4] ^= 1;
            }
        }

        private void CopyValue(byte[] set, int table, int from, int to, int size)
        {
            Buffer.BlockCopy(set, m_setTables[table].Offset + from * size, set, m_setTables[table].Offset + to * size, size);
        }
    }
}
