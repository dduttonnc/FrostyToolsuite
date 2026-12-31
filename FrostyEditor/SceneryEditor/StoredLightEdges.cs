using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Media3D;

namespace FrostyEditor.Scenery
{
    // where an added thing meets another one, the light has to be the same on both sides or there is a line to see. So the dots of all added
    // things are changed a little together until their edges fit, less and less toward the middle
    public sealed partial class StoredLight
    {
        private const double EdgeStep = 0.5, LeastEdge = 0.05;
        private const double In = 0.02, Out = 0.06;

        // how far in front of or behind an edge the next thing can be, and how much of the way across has to be open
        private const double EdgeDeep = 0.15;
        private const double Open = 0.4, OpenHigh = 0.1;
        private const double Same = 0.01;

        // how much a meter of edge counts against staying even, and against staying as it was
        private const double EdgeShare = 80;
        private const double StayShare = 0.1;

        // edges that can't fit, like right where a wall goes through a floor, count less every round so that they don't spoil the others
        private const int Rounds = 8;
        private static readonly double[] FitsAt = { 0.05, 0.01, 0.01, 0.05, 0.05, 0.05 };

        private const int Values = 6;

        private class Part
        {
            public MapItem Item;
            public Layout Layout;
            public Shine[][] Lights;
            public Vector3D[] Ways;
            public int First;
        }

        // a thing that can be hit, with or without spots for stored light
        private class Solid
        {
            public MapItem Item;
            public Model Model;
            public Matrix3D Back;
            public LightPatch Patch;
            public Part Part;
        }

        private struct Hit
        {
            public Solid Solid;
            public int Triangle;
            public double Far, B, C;
        }

        // The light of some dots times their shares should be the same as that of the game or of some others, which have shares below zero.
        // Without either their changes should be alike
        private class Tie
        {
            public int[] Dots;
            public double[] Shares;
            public double[] Game;
            public bool IsEdge;
            public double Weight;
        }

        private void FitEdges(List<Part> parts, IReadOnlyList<MapItem> added, Dictionary<MapItem, MapItem> twins, CancellationToken cancelToken)
        {
            int count = 0;
            foreach (Part part in parts)
            {
                part.First = count;
                count += part.Lights.Length;
            }
            if (count == 0)
                return;
            Dictionary<MapItem, Part> partOf = parts.ToDictionary(p => p.Item);
            foreach (KeyValuePair<MapItem, MapItem> twin in twins.Where(t => partOf.ContainsKey(t.Value) && !partOf.ContainsKey(t.Key)).ToList())
                partOf[twin.Key] = partOf[twin.Value];
            List<Rect3D> around = parts.Select(p => Grown(p.Item.Bounds, Open)).ToList();
            List<Solid> solids = things.Concat(added).Where(i => !i.IsPlant && !i.IsFlame && !i.IsWeb && !i.IsHelper && i.Place.HasInverse && around.Any(i.Bounds.IntersectsWith)).Select(i => SolidOf(i, partOf)).ToList();

            List<Tie>[] found = new List<Tie>[parts.Count];
            Parallel.For(0, parts.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1), CancellationToken = cancelToken }, i => found[i] = TiesOf(parts[i], solids, cancelToken));
            List<Tie> ties = found.SelectMany(t => t).ToList();
            if (ties.Count == 0)
                return;
            foreach (Part part in parts)
                AddEven(part, ties);

            double[][] all = Enumerable.Range(0, Values * pictures.Length).Select(v => parts.SelectMany(p => p.Lights.Select(l => ValuesOf(l[v / Values])[v % Values])).ToArray()).ToArray();
            Parallel.For(0, all.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1), CancellationToken = cancelToken }, v => all[v] = Fitted(ties, v, all[v], cancelToken));
            foreach (Part part in parts)
            {
                for (int i = 0; i < part.Lights.Length; i++)
                {
                    for (int t = 0; t < pictures.Length; t++)
                    {
                        double At(int value) => all[t * Values + value][part.First + i];
                        part.Lights[i][t] = new Shine { Bright = Math.Max(0, Math.Exp(At(0)) - Dark), Red = At(1), Blue = At(2), From = new Vector3D(At(3), At(4), At(5)) };
                    }
                }
            }
        }

        private Solid SolidOf(MapItem item, Dictionary<MapItem, Part> partOf)
        {
            Matrix3D back = item.Place;
            back.Invert();
            Model model = ModelOf(item.Mesh);
            partOf.TryGetValue(item, out Part part);
            return new Solid { Item = item, Model = model, Back = back, Part = part, Patch = model != null && part == null ? PatchOf(model, item) : null };
        }

        private static double[] ValuesOf(Shine light) => new[] { Math.Log(light.Bright + Dark), light.Red, light.Blue, light.From.X, light.From.Y, light.From.Z };

        private List<Tie> TiesOf(Part part, List<Solid> solids, CancellationToken cancelToken)
        {
            List<Tie> ties = new List<Tie>();
            Model model = models[part.Item.Mesh];
            Matrix3D place = part.Item.Place;
            int moment = part.Item.Times == null ? -1 : Array.LastIndexOf(part.Item.Times, true);
            Rect3D around = Grown(part.Item.Bounds, Open);
            List<Solid> near = solids.Where(s => s.Item.Bounds.IntersectsWith(around) && (s.Item.Times == null || (moment < 0 ? s.Item.Times.Last() : s.Item.Times[moment])) && (s.Item.Upgrade == null || s.Item.Upgrade == part.Item.Upgrade)).ToList();
            List<Solid> self = near.Where(s => s.Part == part).ToList(), others = near.Where(s => s.Part != part).ToList();
            foreach ((int triangle, int side) in EdgesOf(model))
            {
                cancelToken.ThrowIfCancellationRequested();
                Vector3D way = WayOf(model, triangle, place);
                Point3D a = CornerOf(model, triangle, side, place), b = CornerOf(model, triangle, (side + 1) % 3, place), c = CornerOf(model, triangle, (side + 2) % 3, place);
                double size = (b - a).Length;
                if (!(size > LeastEdge) || way.LengthSquared < 0.5)
                    continue;
                double foot = Vector3D.DotProduct(c - a, b - a) / (size * size);
                Vector3D inward = c - (a + (b - a) * foot);
                double high = inward.Length;
                if (!(high > 1e-4))
                    continue;
                inward /= high;
                double inside = Math.Min(In, high / 3) / high;
                int steps = (int)Math.Ceiling(size / EdgeStep);
                for (int i = 0; i < steps; i++)
                {
                    double along = (i + 0.5) / steps;
                    Point3D edge = a + (b - a) * along, own = edge + inward * (inside * high), next = edge - inward * Out;
                    if (!FirstHit(others, next + way * EdgeDeep, -way, EdgeDeep * 2, out Hit hit) || hit.Solid.Model == null || hit.Solid.Part == null && hit.Solid.Patch == null)
                        continue;
                    if (Vector3D.DotProduct(WayOf(hit.Solid.Model, hit.Triangle, hit.Solid.Item.Place), way) < 0.9)
                        continue;
                    if (FirstHit(self, next + way * EdgeDeep, -way, hit.Far, out Hit _) || FirstHit(others, own + way * EdgeDeep, -way, EdgeDeep - Same, out Hit _) || FirstHit(self, own + way * EdgeDeep, -way, EdgeDeep - Same, out Hit _))
                        continue;
                    Point3D from = edge + inward * Open + way * OpenHigh, to = edge - inward * Open + way * OpenHigh;
                    if (near.Any(s => s.Item.IsBetween(from, to)))
                        continue;

                    double[] parts = new double[3];
                    parts[(side + 2) % 3] = inside;
                    parts[(side + 1) % 3] = along - foot * inside;
                    parts[side] = 1 - parts[(side + 1) % 3] - inside;
                    Tie tie = TieBetween(part, SpotOf(model, triangle, parts), hit);
                    if (tie == null)
                        continue;
                    tie.Weight = EdgeShare * size / steps * ShareOf(hit.Solid.Item);
                    ties.Add(tie);
                }
            }
            return ties;
        }

        // null where the other side is black, that is inside of something
        private Tie TieBetween(Part part, Point spot, Hit hit)
        {
            List<KeyValuePair<int, double>> DotsOf(Part of, Point at, double share) => Between(at.X * of.Layout.Width, at.Y * of.Layout.Height, of.Layout.Width, of.Layout.Height).Select(d => new KeyValuePair<int, double>(of.First + d.Key, d.Value * share)).ToList();
            List<KeyValuePair<int, double>> dots = DotsOf(part, spot, 1);
            Point other = SpotOf(hit.Solid.Model, hit.Triangle, new[] { 1 - hit.B - hit.C, hit.B, hit.C });
            double[] game = null;
            if (hit.Solid.Part != null)
                dots.AddRange(DotsOf(hit.Solid.Part, other, -1));
            else
            {
                LightPatch patch = hit.Solid.Patch;
                List<KeyValuePair<int, double>> theirs = Between(patch.X + other.X * patch.Width, patch.Y + other.Y * patch.Height, files.Width, files.Height).ToList();
                if (theirs.Any(d => BitConverter.ToUInt16(pictures[0][0].Data, d.Key * 2) == 0))
                    return null;
                game = pictures.SelectMany(time =>
                {
                    Shine mean = new Shine();
                    foreach (KeyValuePair<int, double> dot in theirs)
                    {
                        Shine light = ReadDot(time, dot.Key, p => p.Data);
                        mean.Bright += light.Bright * dot.Value;
                        mean.Red += light.Red * dot.Value;
                        mean.Blue += light.Blue * dot.Value;
                        mean.From += light.From * dot.Value;
                    }
                    return ValuesOf(mean);
                }).ToArray();
            }
            return new Tie { Dots = dots.Select(d => d.Key).ToArray(), Shares = dots.Select(d => d.Value).ToArray(), Game = game, IsEdge = true };
        }

        // the four dots around a spot and how much each counts, as the game blends them
        private static IEnumerable<KeyValuePair<int, double>> Between(double x, double y, int width, int height)
        {
            x -= 0.5;
            y -= 0.5;
            int left = (int)Math.Floor(x), top = (int)Math.Floor(y);
            for (int i = 0; i < 4; i++)
            {
                double share = (i % 2 == 0 ? 1 - (x - left) : x - left) * (i / 2 == 0 ? 1 - (y - top) : y - top);
                if (share > 0.001)
                    yield return new KeyValuePair<int, double>(Math.Max(0, Math.Min(height - 1, top + i / 2)) * width + Math.Max(0, Math.Min(width - 1, left + i % 2)), share);
            }
        }

        // dots beside each other on the same face should change alike
        private static void AddEven(Part part, List<Tie> ties)
        {
            const double LeastFar = 0.25, MostFar = 4, Alike = 0.7;
            Layout layout = part.Layout;
            for (int i = 0; i < layout.Triangle.Length; i++)
            {
                foreach (int other in new[] { i % layout.Width + 1 < layout.Width ? i + 1 : -1, i + layout.Width < layout.Triangle.Length ? i + layout.Width : -1 })
                {
                    if (other < 0 || layout.Triangle[i] < 0 || layout.Triangle[other] < 0 || Vector3D.DotProduct(part.Ways[i], part.Ways[other]) < Alike)
                        continue;
                    double far = (part.Item.Place.Transform(layout.Places[i]) - part.Item.Place.Transform(layout.Places[other])).Length;
                    if (far > MostFar)
                        continue;
                    ties.Add(new Tie { Dots = new[] { part.First + i, part.First + other }, Shares = new double[] { 1, -1 }, Weight = 1 / Math.Max(LeastFar, far) });
                }
            }
        }

        // the values of all dots that leave the least of all differences
        private static double[] Fitted(List<Tie> ties, int value, double[] values, CancellationToken cancelToken)
        {
            bool isBright = value % Values == 0;
            double[] change = new double[values.Length], weights = ties.Select(t => t.Weight).ToArray(), wanted = new double[ties.Count];
            double[][] shares = ties.Select(t => t.Shares).ToArray();
            for (int round = 0; round < Rounds; round++)
            {
                for (int n = 0; n < ties.Count; n++)
                {
                    Tie tie = ties[n];
                    if (!tie.IsEdge)
                        continue;
                    double off;
                    if (isBright)
                    {
                        // the game blends the brightness itself and not its logarithm
                        double[] parts = tie.Dots.Select((d, i) => tie.Shares[i] * Math.Exp(values[d] + change[d])).ToArray();
                        double own = parts.Where(p => p > 0).Sum(), other = -parts.Where(p => p < 0).Sum();
                        shares[n] = parts.Select(p => p / (p > 0 ? own : other)).ToArray();
                        off = Math.Log(own) - (tie.Game?[value] ?? Math.Log(other));
                    }
                    else
                        off = tie.Dots.Select((d, i) => tie.Shares[i] * (values[d] + change[d])).Sum() - (tie.Game?[value] ?? 0);
                    wanted[n] = Sum(tie.Dots, shares[n], change) - off;
                    if (round != 0)
                        weights[n] = tie.Weight / Math.Max(1, Math.Abs(off) / FitsAt[value % Values]);
                }
                Solve(ties, shares, weights, wanted, change, cancelToken);
            }
            return values.Zip(change, (v, c) => v + c).ToArray();
        }

        private static double Sum(int[] dots, double[] shares, double[] of)
        {
            double sum = 0;
            for (int i = 0; i < dots.Length; i++)
                sum += shares[i] * of[dots[i]];
            return sum;
        }

        // by conjugate gradients, each dot scaled by the weight of its ties
        private static void Solve(List<Tie> ties, double[][] shares, double[] weights, double[] wanted, double[] change, CancellationToken cancelToken)
        {
            const int MostSteps = 1000;
            const double Enough = 1e-7;
            int count = change.Length;
            int[][] dots = ties.Select(t => t.Dots).ToArray();
            double[] left = change.Select(c => -c * StayShare).ToArray(), all = Enumerable.Repeat(StayShare, count).ToArray();
            for (int n = 0; n < dots.Length; n++)
            {
                double off = (wanted[n] - Sum(dots[n], shares[n], change)) * weights[n];
                for (int i = 0; i < dots[n].Length; i++)
                {
                    left[dots[n][i]] += shares[n][i] * off;
                    all[dots[n][i]] += shares[n][i] * shares[n][i] * weights[n];
                }
            }
            double[] even = new double[count], way = new double[count], turned = new double[count];
            double rest = 0;
            for (int i = 0; i < count; i++)
            {
                way[i] = left[i] / all[i];
                rest += left[i] * way[i];
            }
            double enough = rest * Enough;
            for (int step = 0; step < MostSteps && rest > enough; step++)
            {
                cancelToken.ThrowIfCancellationRequested();
                for (int i = 0; i < count; i++)
                    turned[i] = way[i] * StayShare;
                for (int n = 0; n < dots.Length; n++)
                {
                    double off = Sum(dots[n], shares[n], way) * weights[n];
                    for (int i = 0; i < dots[n].Length; i++)
                        turned[dots[n][i]] += shares[n][i] * off;
                }
                double by = 0;
                for (int i = 0; i < count; i++)
                    by += way[i] * turned[i];
                by = rest / by;
                double next = 0;
                for (int i = 0; i < count; i++)
                {
                    change[i] += way[i] * by;
                    left[i] -= turned[i] * by;
                    even[i] = left[i] / all[i];
                    next += left[i] * even[i];
                }
                for (int i = 0; i < count; i++)
                    way[i] = even[i] + way[i] * (next / rest);
                rest = next;
            }
        }

        // the sides of its triangles where a face of it ends
        private static List<(int, int)> EdgesOf(Model model)
        {
            const double Alike = 0.7;
            if (model.Edges != null)
                return model.Edges;
            (int, int, int) KeyOf(int triangle, int corner)
            {
                int at = triangle * 15 + corner % 3 * 5;
                return ((int)Math.Round(model.Corners[at] * 1000), (int)Math.Round(model.Corners[at + 1] * 1000), (int)Math.Round(model.Corners[at + 2] * 1000));
            }
            int count = model.Corners.Length / 15;
            Vector3D[] ways = Enumerable.Range(0, count).Select(i => WayOf(model, i, Matrix3D.Identity)).ToArray();
            Dictionary<((int, int, int), (int, int, int)), List<int>> sides = new Dictionary<((int, int, int), (int, int, int)), List<int>>();
            for (int i = 0; i < count * 3; i++)
            {
                var side = (KeyOf(i / 3, i % 3), KeyOf(i / 3, i % 3 + 1));
                if (side.Item1.CompareTo(side.Item2) > 0)
                    side = (side.Item2, side.Item1);
                if (!sides.TryGetValue(side, out List<int> with))
                    sides[side] = with = new List<int>();
                with.Add(i);
            }
            return model.Edges = sides.Values.SelectMany(s => s.Where(i => !s.Any(o => o / 3 != i / 3 && Vector3D.DotProduct(ways[o / 3], ways[i / 3]) > Alike))).OrderBy(i => i).Select(i => (i / 3, i % 3)).ToList();
        }

        private static Point3D CornerOf(Model model, int triangle, int corner, Matrix3D place)
        {
            int at = triangle * 15 + corner * 5;
            return place.Transform(new Point3D(model.Corners[at], model.Corners[at + 1], model.Corners[at + 2]));
        }

        private static Point SpotOf(Model model, int triangle, double[] parts)
        {
            double At(int axis) => Enumerable.Range(0, 3).Sum(n => model.Corners[triangle * 15 + n * 5 + axis] * parts[n]);
            return new Point(At(3), At(4));
        }

        private static bool FirstHit(List<Solid> solids, Point3D from, Vector3D way, double far, out Hit hit)
        {
            hit = new Hit { Far = far };
            Rect3D along = new Rect3D(from, new Size3D());
            along.Union(from + way * far);
            foreach (Solid solid in solids)
            {
                if (!solid.Item.Bounds.IntersectsWith(along))
                    continue;
                Point3D start = solid.Back.Transform(from);
                Vector3D to = solid.Back.Transform(way);
                // spots come with the corners where there is stored light
                float[] c = solid.Model?.Corners ?? solid.Item.Shape.Corners;
                int step = solid.Model != null ? 5 : 3;
                for (int i = 0; i < c.Length; i += step * 3)
                {
                    int b = i + step, d = b + step;
                    double abX = c[b] - c[i], abY = c[b + 1] - c[i + 1], abZ = c[b + 2] - c[i + 2], acX = c[d] - c[i], acY = c[d + 1] - c[i + 1], acZ = c[d + 2] - c[i + 2];
                    double x = to.Y * acZ - to.Z * acY, y = to.Z * acX - to.X * acZ, z = to.X * acY - to.Y * acX, size = abX * x + abY * y + abZ * z;
                    if (size == 0)
                        continue;
                    double toX = start.X - c[i], toY = start.Y - c[i + 1], toZ = start.Z - c[i + 2], u = (toX * x + toY * y + toZ * z) / size;
                    if (u < 0 || u > 1)
                        continue;
                    double qx = toY * abZ - toZ * abY, qy = toZ * abX - toX * abZ, qz = toX * abY - toY * abX, v = (to.X * qx + to.Y * qy + to.Z * qz) / size, at = (acX * qx + acY * qy + acZ * qz) / size;
                    if (v >= 0 && u + v <= 1 && at > 0 && at < hit.Far)
                        hit = new Hit { Solid = solid, Triangle = i / (step * 3), Far = at, B = u, C = v };
                }
            }
            return hit.Solid != null;
        }
    }
}
