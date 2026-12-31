using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace StrandHairPlugin
{
    // puts the curves of a USD file onto the strands of a hair
    public class StrandHairImport
    {
        // half a centimeter: further off, a curve without a number belongs to no strand
        private const double RootDistance = 0.005;

        // meters from the character's feet
        private const double MaxDistance = 100;

        private class Curve
        {
            public int Number;
            public int Hair;
            public Vec[] Points;
        }

        private class CurveObject
        {
            public string Name;
            public List<Curve> Curves;
            public HashSet<int> Numbers;
        }

        public Vec[] Points { get; private set; }
        public bool[] Removed { get; private set; }
        public int RemovedCount { get; private set; }
        public int NewCount { get; private set; }
        public int ResampledCount { get; private set; }
        public int MovedRootCount { get; private set; }
        public List<string> Notes { get; } = new List<string>();

        // hair is the game's own, getCurrent gives it as it is in the project
        public static StrandHairImport Read(string path, StrandHair hair, string name, Func<StrandHair> getCurrent) => new StrandHairImport(UsdFile.Read(path), hair, StrandHairFile.GetHairNumber(name), getCurrent);

        private StrandHairImport(UsdFile file, StrandHair hair, int hairNumber, Func<StrandHair> getCurrent)
        {
            if (file.Root.All().Any(p => p.Type == "NurbsCurves" && IsActive(p)))
                throw new InvalidDataException("it has NURBS curves. Change them to Catmull Rom or poly curves first");
            List<CurveObject> objects = file.Root.All().Where(p => p.Type == "BasisCurves" && IsActive(p)).Select(p => GetObject(file, p)).Where(o => o.Curves.Count > 0).ToList();
            if (objects.Count == 0)
                throw new InvalidDataException("there are no curves in it. In Blender, export the curves themselves, not a mesh made from them");

            bool hasNumbers = objects.Any(o => o.Numbers.Count > 0);
            bool isOther = objects.Any(o => o.Curves.Any(c => c.Hair != 0));
            if (objects.Any(o => o.Curves.Any(c => c.Hair == hairNumber)))
            {
                isOther = false;
                LeaveOutHairs(objects, hairNumber);
            }
            if (!isOther)
                LeaveOutCopies(objects, hair);

            List<Curve> curves = objects.SelectMany(o => o.Curves).ToList();
            Curve[] found = new Curve[hair.StrandCount];
            if (hasNumbers)
                MatchNumbers(curves, hair, found);
            else
                MatchRoots(curves, hair, found);

            NewCount = curves.Count - found.Count(c => c != null);
            if (found.All(c => c == null))
                throw new InvalidDataException("none of its curves belong to this hair");

            CheckHair(hair, found, isOther ? RootDistance : 0.05);
            Place(hair, getCurrent, found);
        }

        private static bool IsActive(UsdPrim prim)
        {
            for (; prim != null; prim = prim.Parent)
            {
                if (!prim.IsActive)
                    return false;
            }
            return true;
        }

        private static CurveObject GetObject(UsdFile file, UsdPrim prim)
        {
            // Blender puts the curves alone under the object they belong to
            string name = prim.Parent.Type == "Xform" && prim.Parent.Children.Count == 1 ? prim.Parent.Name : prim.Name;
            CurveObject item = new CurveObject { Name = name, Curves = GetCurves(file, prim).ToList() };
            item.Numbers = GetNumbers(item);
            return item;
        }

        private static HashSet<int> GetNumbers(CurveObject item) => new HashSet<int>(item.Curves.Select(c => c.Number).Where(n => n > 0));

        // Blender exports what is only hidden in its viewport too, so there can be other hairs in the file
        private void LeaveOutHairs(List<CurveObject> objects, int hairNumber)
        {
            foreach (CurveObject item in objects)
            {
                if (item.Curves.RemoveAll(c => c.Number > 0 && c.Hair != 0 && c.Hair != hairNumber) == 0)
                    continue;
                item.Numbers = GetNumbers(item);
                Notes.Add("\"" + item.Name + "\" has strands of another hair. They were left out.");
            }
            objects.RemoveAll(o => o.Curves.Count == 0);
        }

        // a copy of the hair next to the changed one would bring deleted strands back
        private void LeaveOutCopies(List<CurveObject> objects, StrandHair hair)
        {
            foreach (CurveObject copy in objects.Where(o => !IsInPlace(o, hair)).ToArray())
            {
                CurveObject original = objects.FirstOrDefault(o => GetShared(o, copy) * 2 > copy.Numbers.Count && IsInPlace(o, hair));
                if (original == null)
                    continue;
                objects.Remove(copy);
                Notes.Add("\"" + copy.Name + "\" was left out. It has the same strands as \"" + original.Name + "\", but in another place.");
            }

            for (int i = 0; i < objects.Count; i++)
            {
                CurveObject twin = objects.Skip(i + 1).FirstOrDefault(o => GetShared(objects[i], o) * 2 > Math.Min(o.Numbers.Count, objects[i].Numbers.Count));
                if (twin != null)
                    throw new InvalidDataException("\"" + objects[i].Name + "\" and \"" + twin.Name + "\" have the same strands. In Blender, delete the one you don't need, or leave it out with Selection Only");
            }
        }

        private static int GetShared(CurveObject a, CurveObject b) => a.Numbers.Count(b.Numbers.Contains);

        private static bool IsInPlace(CurveObject item, StrandHair hair)
        {
            double[] distances = item.Curves.Where(c => c.Number > 0 && c.Number <= hair.StrandCount).GroupBy(c => c.Number)
                .Select(g => g.Min(c => (c.Points[0] - hair.Points[hair.Starts[g.Key - 1]]).Length)).OrderBy(d => d).ToArray();
            return distances.Length > 0 && distances[distances.Length / 2] <= RootDistance;
        }

        private static IEnumerable<Curve> GetCurves(UsdFile file, UsdPrim prim)
        {
            double[] counts = prim.GetNumbers("curveVertexCounts");
            double[] points = prim.GetNumbers("points");
            if (counts == null || points == null)
                yield break;
            if (counts.Any(c => c < 1) || counts.Sum() * 3 > points.Length)
                throw new InvalidDataException("the curves of \"" + prim.Name + "\" have the wrong number of points");

            Func<Vec, Vec> transform = file.GetTransform(prim);
            int total = points.Length / 3;
            Func<int, int, int> getNumber = GetReader(prim, StrandHairFile.NumberAttribute, counts.Length, total);
            Func<int, int, int> getHair = GetReader(prim, StrandHairFile.HairAttribute, counts.Length, total);

            string basis = prim.GetText("type") == "linear" ? "linear" : prim.GetText("basis") ?? "bezier";
            if (prim.GetText("wrap") == "periodic" || basis != "linear" && basis != "bezier" && basis != "catmullRom")
                throw new InvalidDataException("\"" + prim.Name + "\" has closed or B-spline curves. Change them to open Catmull Rom or poly curves first");
            int next = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                Vec[] curve = new Vec[(int)counts[i]];
                int number = getNumber(i, next);
                int hair = getHair(i, next);
                for (int k = 0; k < curve.Length; k++, next++)
                {
                    curve[k] = transform(new Vec(points[next * 3], points[next * 3 + 1], points[next * 3 + 2]));
                    if (!curve[k].IsFinite || curve[k].Length > MaxDistance)
                        throw new InvalidDataException("a point in \"" + prim.Name + "\" is nowhere near the hair");
                }
                if (basis == "bezier" && curve.Length > 3)
                    curve = FlattenBezier(curve);
                yield return new Curve { Points = curve, Number = number, Hair = hair };
            }
        }

        // from the index of a curve and its first point, since either can have the number. 0 without one
        private static Func<int, int, int> GetReader(UsdPrim prim, string name, int curves, int points)
        {
            double[] numbers = prim.GetNumbers(name);
            if (numbers == null)
                return (curve, point) => 0;
            if (prim.Attributes.TryGetValue(name + ":indices", out UsdValue indices))
            {
                if (indices.Numbers.Any(i => i < 0 || i >= numbers.Length))
                    throw new InvalidDataException("the strand numbers of \"" + prim.Name + "\" are damaged");
                numbers = indices.Numbers.Select(i => numbers[(int)i]).ToArray();
            }
            if (numbers.Length == 1 && name == StrandHairFile.HairAttribute)
                return (curve, point) => (int)numbers[0];
            if (numbers.Length == curves)
                return (curve, point) => (int)numbers[curve];
            if (numbers.Length == points)
                return (curve, point) => (int)numbers[point];
            throw new InvalidDataException("\"" + prim.Name + "\" has " + curves + " curves but " + numbers.Length + " strand numbers");
        }

        private static Vec[] FlattenBezier(Vec[] points)
        {
            const int steps = 8;
            List<Vec> result = new List<Vec> { points[0] };
            for (int i = 0; i + 3 < points.Length; i += 3)
            {
                for (int s = 1; s <= steps; s++)
                {
                    double t = (double)s / steps;
                    double u = 1 - t;
                    result.Add(points[i] * (u * u * u) + points[i + 1] * (3 * u * u * t) + points[i + 2] * (3 * u * t * t) + points[i + 3] * (t * t * t));
                }
            }
            return result.ToArray();
        }

        private static void MatchNumbers(List<Curve> curves, StrandHair hair, Curve[] found)
        {
            foreach (Curve curve in curves)
            {
                int strand = curve.Number - 1;
                if (strand < 0 || strand >= found.Length || curve.Points.Length < 2)
                    continue;
                // a copied strand keeps its number, the one at the old place is the original
                Vec root = hair.Points[hair.Starts[strand]];
                if (found[strand] == null || (curve.Points[0] - root).Length < (found[strand].Points[0] - root).Length)
                    found[strand] = curve;
            }
        }

        // a file without strand numbers: by order when nothing is missing, or else by the nearest root
        private void MatchRoots(List<Curve> curves, StrandHair hair, Curve[] found)
        {
            Notes.Add("The file has no strand numbers, so its curves went to the strands with the nearest roots.");
            int[] order = Enumerable.Range(0, hair.StrandCount).OrderBy(i => hair.IsMoving[i]).ToArray();
            if (curves.Count == order.Length && !Enumerable.Range(0, order.Length).Any(i => (curves[i].Points[0] - hair.Points[hair.Starts[order[i]]]).Length > RootDistance))
            {
                for (int i = 0; i < order.Length; i++)
                    found[order[i]] = curves[i];
                return;
            }

            Dictionary<(int, int, int), List<int>> cells = new Dictionary<(int, int, int), List<int>>();
            (int, int, int) GetKey(Vec p) => ((int)Math.Floor(p.X / RootDistance), (int)Math.Floor(p.Y / RootDistance), (int)Math.Floor(p.Z / RootDistance));
            for (int i = 0; i < hair.StrandCount; i++)
            {
                (int, int, int) key = GetKey(hair.Points[hair.Starts[i]]);
                if (!cells.TryGetValue(key, out List<int> strands))
                    cells.Add(key, strands = new List<int>());
                strands.Add(i);
            }

            // the nearest pair first. Only a few strands per curve, or dense hair takes gigabytes, so it can need another round
            List<Curve> left = curves.Where(c => c.Points.Length > 1).ToList();
            int before = -1;
            while (left.Count > 0 && left.Count != before)
            {
                before = left.Count;
                HashSet<Curve> used = new HashSet<Curve>();
                foreach ((double _, int strand, Curve curve) in left.SelectMany(GetNearest).OrderBy(p => p.distance).ToArray())
                {
                    if (found[strand] == null && used.Add(curve))
                        found[strand] = curve;
                }
                left.RemoveAll(used.Contains);
            }

            IEnumerable<(double distance, int strand, Curve curve)> GetNearest(Curve curve)
            {
                (int x, int y, int z) = GetKey(curve.Points[0]);
                return Enumerable.Range(0, 27)
                    .SelectMany(n => cells.TryGetValue((x + n % 3 - 1, y + n / 3 % 3 - 1, z + n / 9 - 1), out List<int> strands) ? strands : new List<int>())
                    .Where(i => found[i] == null)
                    .Select(i => ((hair.Points[hair.Starts[i]] - curve.Points[0]).Length, i, curve))
                    .Where(p => p.Item1 < RootDistance)
                    .OrderBy(p => p.Item1)
                    .Take(8);
            }
        }

        private static void CheckHair(StrandHair hair, Curve[] found, double maxDistance)
        {
            double[] distances = Enumerable.Range(0, found.Length).Where(i => found[i] != null)
                .Select(i => (found[i].Points[0] - hair.Points[hair.Starts[i]]).Length).OrderBy(d => d).ToArray();
            if (distances[distances.Length / 2] > maxDistance)
                throw new InvalidDataException("its strands don't start where the strands of this hair do. It was made from another hair, or the whole hair was moved, turned or scaled");
        }

        private void Place(StrandHair hair, Func<StrandHair> getCurrent, Curve[] found)
        {
            Points = (Vec[])hair.Points.Clone();
            Removed = new bool[hair.StrandCount];
            foreach (bool moving in new[] { false, true })
            {
                int[] strands = Enumerable.Range(0, hair.StrandCount).Where(i => hair.IsMoving[i] == moving && !hair.IsRemoved[i]).ToArray();
                if (strands.Length > 0 && strands.All(i => found[i] == null))
                {
                    Notes.Add("The file has no " + (moving ? StrandHairFile.MovingName : StrandHairFile.FixedName) + " strands of this hair, so those stay as they are.");
                    StrandHair current = getCurrent();
                    foreach (int strand in strands)
                    {
                        Array.Copy(current.Points, hair.Starts[strand], Points, hair.Starts[strand], hair.Counts[strand]);
                        Removed[strand] = current.IsRemoved[strand];
                    }
                    continue;
                }

                foreach (int strand in strands)
                {
                    if (found[strand] == null)
                    {
                        Removed[strand] = true;
                        RemovedCount++;
                        continue;
                    }

                    int start = hair.Starts[strand];
                    Vec[] curve = found[strand].Points;
                    if (curve.Length != hair.Counts[strand])
                    {
                        curve = Resample(curve, hair, strand);
                        ResampledCount++;
                    }
                    if ((curve[0] - hair.Points[start]).Length > RootDistance)
                        MovedRootCount++;
                    Array.Copy(curve, 0, Points, start, curve.Length);
                }
            }
        }

        // as many points as the game's strand, spread the way they were
        private static Vec[] Resample(Vec[] curve, StrandHair hair, int strand)
        {
            double[] wanted = StrandHair.GetPositions(Enumerable.Range(hair.Starts[strand], hair.Counts[strand]).Select(i => hair.Points[i]).ToArray());
            double[] have = StrandHair.GetPositions(curve);
            Vec[] result = new Vec[wanted.Length];
            int k = 1;
            for (int i = 0; i < result.Length; i++)
            {
                while (k < have.Length - 1 && have[k] < wanted[i])
                    k++;
                double part = have[k] - have[k - 1];
                double t = part <= 0 ? 0 : Math.Max(0, Math.Min(1, (wanted[i] - have[k - 1]) / part));
                result[i] = curve[k - 1] * (1 - t) + curve[k] * t;
            }
            return result;
        }
    }
}
