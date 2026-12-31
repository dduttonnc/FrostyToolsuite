using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Media3D;

namespace FrostyEditor.Scenery
{
    // works out the light an added thing needs when it has no stored light. Every side of it takes what the game stores for things beside it,
    // or the light points that it sees
    public class LightFinder
    {
        private const double Reach = 25;
        private const double OffFace = 0.12;
        private const double Deep = 0.5;
        private const int MostTried = 40;
        private const int MostTaken = 4;

        // how many times off the light of the game's zones has to be before the light from here is the better guess. Found with the spots by walls
        // whose light is known: up to there the zones are closer, further away the points that the wall sees
        private const double TooFarOff = 2;

        private const double Noticeable = 1.2;
        private const double Touching = 0.1;
        private const double LeastSeen = 0.2;

        // higher than nearly all zones of the game
        private const int LeastPriority = 2;

        // so that a bit more or less in a dark corner counts little
        private const double Dark = 0.001;

        private static readonly double[][] FaceSpots = { new[] { 0, 0.0 }, new[] { 0.5, 0.5 }, new[] { -0.5, 0.5 }, new[] { 0.5, -0.5 }, new[] { -0.5, -0.5 } };

        private class Face
        {
            public Vector3D Way;
            public double Size;

            // for each time and color
            public double[][] Wanted;
            public SoftLight Around;
        }

        private readonly LightFiles files;

        // only for those that have stored light in the game. The others would look unlike the game's own ones beside them
        private readonly StoredLight stored;
        private readonly List<MapItem> walls;
        private readonly Dictionary<int, SoftLight> lights = new Dictionary<int, SoftLight>();

        // things is all of the level. Without stored light only the light points count
        public LightFinder(LightFiles inFiles, IEnumerable<MapItem> things, StoredLight inStored = null)
        {
            files = inFiles;
            stored = inStored;
            // added ones don't count, the light points don't know them either
            walls = things.Where(i => !i.IsNew && !i.IsPlant && !i.IsFlame && !i.IsWeb && !i.IsHelper && (i.IsWide || i.IsWall || i.IsFlat) && (i.Times == null || i.Times.Last())).ToList();
            foreach (int point in files.Spots.Select(s => s.Value).Distinct())
                lights[point] = files.LightOf(point);
        }

        // only for those that need one. Things in the same place share it
        public List<AddedZone> For(IReadOnlyList<MapItem> things, CancellationToken cancelToken)
        {
            List<IGrouping<(long, long, long), MapItem>> places = things.GroupBy(i => KeyOf(MiddleOf(i))).ToList();
            List<Point3D> middles = places.Select(p => MiddleOf(p.First())).ToList();
            List<MapItem> items = places.Select(p => p.First()).ToList();
            SoftLight[] lights = new SoftLight[items.Count];
            double[] off = new double[items.Count];
            Parallel.For(0, items.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1), CancellationToken = cancelToken }, i => lights[i] = LightFor(items[i], out off[i]));

            // one next to a thing with its own light gets its own too, or there would be a step between them
            HashSet<int> own = new HashSet<int>(Enumerable.Range(0, items.Count).Where(i => lights[i] != null && off[i] > TooFarOff));
            Queue<int> open = new Queue<int>(own);
            while (open.Count != 0)
            {
                Rect3D around = Grown(items[open.Dequeue()].Bounds, Touching);
                for (int i = 0; i < items.Count; i++)
                {
                    if (lights[i] != null && off[i] > Noticeable && items[i].Bounds.IntersectsWith(around) && own.Add(i))
                        open.Enqueue(i);
                }
            }
            return own.OrderBy(i => i).Select(i => new AddedZone { Middle = middles[i], Light = lights[i], Off = off[i], Sides = SidesFor(items[i], middles[i], middles), Priority = PriorityAt(middles[i]) }).ToList();
        }

        private int PriorityAt(Point3D spot) => files.Zones.Where(z => z.ShareAt(spot) > 0).Select(z => z.Priority + 1).Concat(new[] { LeastPriority }).Max();

        private static (long, long, long) KeyOf(Point3D p) => ((long)Math.Round(p.X * 20), (long)Math.Round(p.Y * 20), (long)Math.Round(p.Z * 20));

        // the game takes the light at the middle of the box around the model
        public static Point3D MiddleOf(MapItem item) => new Point3D(item.Bounds.X + item.Bounds.SizeX / 2, item.Bounds.Y + item.Bounds.SizeY / 2, item.Bounds.Z + item.Bounds.SizeZ / 2);

        // the light for a thing and how many times off the one is that it has from the game's zones, null when there is nothing better than that
        public SoftLight LightFor(MapItem item, out double off)
        {
            off = double.MaxValue;
            Point3D middle = MiddleOf(item);
            SoftLight now = LightAt(middle, out double share);
            List<Face> faces = FacesOf(item, middle, out double open);
            // a thin edge alone says little about the rest
            if (faces.Count == 0 || share > 0.99 && faces.Sum(f => f.Size) < open * LeastSeen)
                return share > 0.99 ? null : Mean(Seen(middle, null, Reach * 3, files.Spots, new List<MapItem>()));
            if (share > 0.99)
            {
                // the light in a room is meant for small things, a wall or a pillar can stand half in another room
                if (Math.Max(item.Bounds.SizeX, Math.Max(item.Bounds.SizeY, item.Bounds.SizeZ)) < 1)
                    return null;
                off = Off(faces, now);
            }
            SoftLight around = new SoftLight(files.Times);
            double all = faces.Where(f => f.Around != null).Sum(f => f.Size);
            foreach (Face face in faces.Where(f => f.Around != null))
                around.Add(face.Around, face.Size / all);
            return SoftLight.Through(faces.Select(f => f.Way).ToList(), faces.Select(f => f.Size).ToList(), faces.Select(f => f.Wanted).ToList(), around);
        }

        // how many times too bright or dark it would be, by day or by night, whichever is worse
        private double Off(List<Face> faces, SoftLight light)
        {
            double all = faces.Sum(f => f.Size);
            return Enumerable.Range(0, files.Times).Max(t => Math.Exp(faces.Sum(f =>
            {
                double wanted = SoftLight.Brightness(f.Wanted[t][0], f.Wanted[t][1], f.Wanted[t][2]);
                return f.Size * Math.Abs(Math.Log((light.BrightnessOn(f.Way, t) + Dark) / (wanted + Dark)));
            }) / all));
        }

        // what the zones of the game give there, and how much of it is theirs
        public SoftLight LightAt(Point3D spot, out double share)
        {
            SoftLight light = new SoftLight(files.Times);
            double left = 1;
            foreach (var zone in files.Zones.Select(z => new { Zone = z, Share = z.ShareAt(spot) }).Where(z => z.Share > 0).OrderByDescending(z => z.Zone.Priority))
            {
                foreach (KeyValuePair<int, double> point in zone.Zone.Around(spot))
                    light.Add(lights[point.Key], left * zone.Share * point.Value);
                left *= 1 - zone.Share;
            }
            share = 1 - left;
            return light;
        }

        // the sides of its box that see any light, and how big all those are that aren't inside a wall or floor of the game
        private List<Face> FacesOf(MapItem item, Point3D middle, out double open)
        {
            open = 0;
            List<Face> faces = new List<Face>();
            Vector3D[] half = HalvesOf(item);
            if (half.Any(h => !(h.Length > 0)))
                return faces;
            Rect3D around = Grown(item.Bounds, OffFace * 2), reached = Grown(item.Bounds, Reach + 1);
            List<MapItem> near = walls.Where(w => w != item && w.Bounds.IntersectsWith(reached)).ToList(), beside = near.Where(w => w.Bounds.IntersectsWith(around)).ToList();
            List<KeyValuePair<Point3D, int>> spots = files.Spots.Where(s => reached.Contains(s.Key)).ToList();
            for (int axis = 0; axis < 3; axis++)
            {
                Vector3D along = half[(axis + 1) % 3], across = half[(axis + 2) % 3];
                foreach (int side in new[] { 1, -1 })
                {
                    Vector3D way = half[axis] * (side / half[axis].Length);
                    Vector3D back = way * (OffFace + Math.Min(half[axis].Length, Deep));
                    List<Point3D> before = FaceSpots.Select(by => middle + half[axis] * side + way * OffFace + along * by[0] + across * by[1]).Where(p => !beside.Any(w => w.IsBetween(p - back, p, true))).ToList();
                    if (before.Count < 2)
                        continue;
                    open += along.Length * across.Length * 4;
                    var found = before.Select(p => Seen(p, way, Reach, spots, near)).Where(s => s.Count != 0).ToList();
                    List<double[][]> kept = stored?.CanHave(item) == true ? before.Select(p => stored.On(p, way)).Where(l => l != null).ToList() : new List<double[][]>();
                    if (found.Count < 2 && kept.Count < 2)
                        continue;
                    // one bright point among dark ones would count too much in a plain mean
                    double Wanted(int time, int color) => Math.Exp(kept.Count >= 2 ? kept.Average(l => Math.Log(l[time][color] + Dark)) : found.Average(s => s.Sum(p => p.Value * Math.Log(p.Key.On(way, time, color) + Dark)))) - Dark;
                    faces.Add(new Face
                    {
                        Way = way, Size = along.Length * across.Length * 4, Around = Mean(found.SelectMany(s => s).ToList()),
                        Wanted = Enumerable.Range(0, files.Times).Select(t => Enumerable.Range(0, 3).Select(c => Wanted(t, c)).ToArray()).ToArray()
                    });
                }
            }
            return faces;
        }

        private static Rect3D Grown(Rect3D box, double by) => new Rect3D(box.X - by, box.Y - by, box.Z - by, box.SizeX + by * 2, box.SizeY + by * 2, box.SizeZ + by * 2);

        private static Vector3D[] HalvesOf(MapItem item)
        {
            Matrix3D m = item.Place;
            Rect3D box = item.Box;
            return new[] { new Vector3D(m.M11, m.M12, m.M13) * (box.SizeX / 2), new Vector3D(m.M21, m.M22, m.M23) * (box.SizeY / 2), new Vector3D(m.M31, m.M32, m.M33) * (box.SizeZ / 2) };
        }

        // the nearest light points and how much each counts, those behind a wall don't
        private List<KeyValuePair<SoftLight, double>> Seen(Point3D from, Vector3D? way, double reach, IEnumerable<KeyValuePair<Point3D, int>> spots, List<MapItem> inTheWay)
        {
            List<KeyValuePair<SoftLight, double>> seen = new List<KeyValuePair<SoftLight, double>>();
            HashSet<int> taken = new HashSet<int>();
            var near = spots.Select(s => new { s.Key, Point = s.Value, By = s.Key - from }).Where(s => s.By.LengthSquared < reach * reach && !(way != null && Vector3D.DotProduct(s.By, way.Value) <= 0.05)).OrderBy(s => s.By.LengthSquared).Take(MostTried).ToList();
            if (near.Count == 0)
                return seen;
            double far = near[near.Count - 1].By.Length;
            Rect3D around = new Rect3D(from.X - far, from.Y - far, from.Z - far, far * 2, far * 2, far * 2);
            List<MapItem> between = inTheWay.Where(w => w.Bounds.IntersectsWith(around)).ToList();
            foreach (var spot in near)
            {
                if (taken.Contains(spot.Point) || between.Any(w => w.IsBetween(from, spot.Key)))
                    continue;
                taken.Add(spot.Point);
                seen.Add(new KeyValuePair<SoftLight, double>(lights[spot.Point], 1 / (Math.Pow(spot.By.Length, 3) + 0.25)));
                if (seen.Count == MostTaken)
                    break;
            }
            double all = seen.Sum(s => s.Value);
            return seen.Select(s => new KeyValuePair<SoftLight, double>(s.Key, s.Value / all)).ToList();
        }

        private SoftLight Mean(List<KeyValuePair<SoftLight, double>> seen)
        {
            if (seen.Count == 0)
                return null;
            SoftLight mean = new SoftLight(files.Times);
            double all = seen.Sum(s => s.Value);
            seen.ForEach(s => mean.Add(s.Key, s.Value / all));
            return mean;
        }

        // small enough that nobody walks into it and no other thing has its middle there
        private static Vector3D[] SidesFor(MapItem item, Point3D middle, List<Point3D> others)
        {
            const double Least = 0.1, Most = 0.5, Blend = 0.25;
            Vector3D[] ways = HalvesOf(item);
            double[] half = ways.Select(w => Math.Max(Least, Math.Min(Most, w.Length * 0.8))).ToArray();
            for (int i = 0; i < 3; i++)
                ways[i] /= ways[i].Length;
            double turn = Vector3D.DotProduct(Vector3D.CrossProduct(ways[0], ways[1]), ways[2]);
            // a model without any thickness, or one that is mirrored
            if (!(Math.Abs(turn) > 0.01))
            {
                ways = new[] { new Vector3D(1, 0, 0), new Vector3D(0, 1, 0), new Vector3D(0, 0, 1) };
                half = new[] { Least, Least, Least };
            }
            else if (turn < 0)
                ways[0] = -ways[0];
            foreach (Point3D other in others)
            {
                Vector3D by = other - middle;
                if (by.LengthSquared < 1e-6 || by.LengthSquared > 4)
                    continue;
                double[] away = ways.Select(w => Math.Abs(Vector3D.DotProduct(by, w))).ToArray();
                if (Enumerable.Range(0, 3).Any(i => away[i] >= half[i] + Blend))
                    continue;
                int widest = Enumerable.Range(0, 3).OrderByDescending(i => away[i]).First();
                half[widest] = Math.Max(0.02, Math.Min(half[widest], away[widest] - Blend));
            }
            return ways.Select((w, i) => w * (half[i] * 2)).ToArray();
        }
    }
}
