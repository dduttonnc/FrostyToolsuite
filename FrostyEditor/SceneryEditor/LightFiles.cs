using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Media.Media3D;
using Frosty.Core;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // the soft light at a spot, by day and by night. Each color has a part that depends on where a face looks
    public class SoftLight
    {
        public const int Values = 16;
        private const int Colors = 3;

        public double[][] Times { get; }

        public SoftLight(int times) => Times = Enumerable.Range(0, times).Select(t => new double[Values]).ToArray();

        public void Add(SoftLight other, double share)
        {
            for (int t = 0; t < Times.Length; t++)
            {
                for (int i = 0; i < Values; i++)
                    Times[t][i] += other.Times[t][i] * share;
            }
        }

        public double On(Vector3D face, int time, int color)
        {
            double[] v = Times[time];
            int row = color * 4;
            return Math.Max(0, v[row] * face.X + v[row + 1] * face.Y + v[row + 2] * face.Z + v[row + 3]);
        }

        // about as bright as an eye sees it
        public static double Brightness(double red, double green, double blue) => red * 0.3 + green * 0.6 + blue * 0.1;

        public double BrightnessOn(Vector3D face, int time) => Brightness(On(face, time, 0), On(face, time, 1), On(face, time, 2));

        // the light that fits best to what comes to some faces, each with its size and a value for every time and color
        public static SoftLight Through(IReadOnlyList<Vector3D> faces, IReadOnlyList<double> sizes, IReadOnlyList<double[][]> wanted, SoftLight around)
        {
            const double LeastTurn = 0.0225, LeastMiddle = 0.0004;
            SoftLight light = new SoftLight(around.Times.Length);
            double most = sizes.Max(), all = sizes.Sum();
            for (int t = 0; t < light.Times.Length; t++)
            {
                Array.Copy(around.Times[t], Colors * 4, light.Times[t], Colors * 4, 4);
                for (int color = 0; color < Colors; color++)
                {
                    double[,] sum = new double[4, 5];
                    double mean = faces.Select((f, i) => wanted[i][t][color] * sizes[i]).Sum() / all;
                    for (int i = 0; i < faces.Count; i++)
                    {
                        double[] row = { faces[i].X, faces[i].Y, faces[i].Z, 1, wanted[i][t][color] };
                        for (int a = 0; a < 4; a++)
                        {
                            for (int b = 0; b < 5; b++)
                                sum[a, b] += row[a] * row[b] * sizes[i] / most;
                        }
                    }
                    for (int a = 0; a < 3; a++)
                        sum[a, a] += LeastTurn;
                    sum[3, 3] += LeastMiddle;
                    sum[3, 4] += LeastMiddle * mean;
                    Array.Copy(Solve(sum), 0, light.Times[t], color * 4, 4);
                }
            }
            return light;
        }

        private static double[] Solve(double[,] m)
        {
            for (int c = 0; c < 4; c++)
            {
                int best = Enumerable.Range(c, 4 - c).OrderByDescending(r => Math.Abs(m[r, c])).First();
                for (int k = 0; k < 5; k++)
                    (m[c, k], m[best, k]) = (m[best, k], m[c, k]);
                for (int r = 0; r < 4; r++)
                {
                    double by = m[r, c] / m[c, c];
                    for (int k = c; r != c && k < 5; k++)
                        m[r, k] -= by * m[c, k];
                }
            }
            return Enumerable.Range(0, 4).Select(i => m[i, 4] / m[i, i]).ToArray();
        }
    }

    // a box with a grid of light points. What has no stored light of its own takes the light at its middle from there
    public class LightZone
    {
        public Point3D Middle { get; set; }

        // each as long as the box is
        public Vector3D[] Sides { get; set; }
        public double Blend { get; set; }

        // as it is in the ebx, the other file has one more
        public int Priority { get; set; }

        // how many points along each side, and which point is where
        public int[] Counts { get; set; }
        public int[] Points { get; set; }

        // how much its light counts at a spot
        public double ShareAt(Point3D spot)
        {
            Vector3D way = spot - Middle;
            double inside = Sides.Min(s => s.Length / 2 - Math.Abs(Vector3D.DotProduct(way, s)) / s.Length);
            return Blend > 0 ? Math.Max(0, Math.Min(1, 1 + inside / Blend)) : inside >= 0 ? 1 : 0;
        }

        // the points around a spot, and how much each counts
        public IEnumerable<KeyValuePair<int, double>> Around(Point3D spot)
        {
            Vector3D way = spot - Middle;
            int[] low = new int[3];
            double[] part = new double[3];
            for (int i = 0; i < 3; i++)
            {
                double at = Math.Max(0, Math.Min(Counts[i] - 1, (Vector3D.DotProduct(way, Sides[i]) / Sides[i].LengthSquared + 0.5) * Counts[i] - 0.5));
                low[i] = (int)at;
                part[i] = at - low[i];
            }
            for (int corner = 0; corner < 8; corner++)
            {
                double share = 1;
                int[] at = new int[3];
                for (int i = 0; i < 3; i++)
                {
                    bool isNext = (corner >> i & 1) != 0;
                    share *= isNext ? part[i] : 1 - part[i];
                    at[i] = Math.Min(Counts[i] - 1, low[i] + (isNext ? 1 : 0));
                }
                if (share > 0)
                    yield return new KeyValuePair<int, double>(Points[at[0] + Counts[0] * (at[1] + Counts[1] * at[2])], share);
            }
        }

        public Point3D SpotOf(int index)
        {
            int[] at = { index % Counts[0], index / Counts[0] % Counts[1], index / Counts[0] / Counts[1] };
            return Middle + Enumerable.Range(0, 3).Select(i => Sides[i] * ((at[i] + 0.5) / Counts[i] - 0.5)).Aggregate((a, b) => a + b);
        }
    }

    // a zone the project adds, with one point
    public class AddedZone
    {
        public Point3D Middle { get; set; }
        public Vector3D[] Sides { get; set; }
        public SoftLight Light { get; set; }

        // the zone with the highest one counts first
        public int Priority { get; set; }

        // how many times too bright or dark it would be there without the zone
        public double Off { get; set; }
    }

    // which dots of the pictures with the stored light belong to a thing. The game finds them by the model and its place
    public class LightPatch
    {
        public uint Id { get; set; }

        // in dots
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
    }

    // the files with the soft light of a level. Added zones use light points of the land far away. So the number of points stays as it is,
    // and the files still go together when another mod brings some of them: with a wrong number the game turns off all soft light
    public class LightFiles
    {
        private const int SheetWidth = 0, SheetHeight = 4, PatchCount = 8, GroundCount = 12, FirstPatch = 16, FirstGround = 24, PatchSize = 48, PatchSpotAt = 16, PatchIdAt = 32;
        private const int ZoneCount = 44, FirstZone = 48, PictureCount = 56, Pictures = 60, PictureSize = 112;
        private const int ZoneSize = 240, PlaceAt = 16, BackAt = 80, BoxAt = 144, BlendAt = 176, CountsAt = 180, PriorityAt = 192, PointCountAt = 196, FirstPointAt = 200, TableAt = 208, ListAt = 216;
        private const int PointsStart = 32, PointSize = 64, NumberOfPoints = 8;
        private const double AddedBlend = 0.25;
        private const double FarAway = 2500;

        // the second half of the id of every zone from here
        private static readonly byte[] Mark = { 0x9a, 0x5c, 0xe4, 0x1e, 0x57, 0x0f, 0x11, 0x67 };

        private readonly ResAssetEntry zoneFile;
        private readonly ResAssetEntry[] pointFiles;
        private readonly EbxAssetEntry boxFile;

        // without the added zones
        private readonly byte[] zones;
        private readonly int zonesLength;
        private readonly byte[][] points;
        private readonly byte[] zonesMeta;

        // land so far away that one light for all of it is enough
        private readonly List<int> land;

        public IReadOnlyList<LightZone> Zones { get; }

        // where the light points are, by number. Besides the zones the game has lists of spots, mostly close to walls
        public IReadOnlyList<KeyValuePair<Point3D, int>> Spots { get; }
        public int Times => pointFiles.Length;

        // the pictures with the stored light: their size in dots, the game's things in them, those a mod from here added, and what the ground needs
        public int Width => IntAt(zones, SheetWidth);
        public int Height => IntAt(zones, SheetHeight);
        public IReadOnlyDictionary<uint, LightPatch> Patches { get; }
        public IReadOnlyList<LightPatch> AddedPatches { get; }

        // the project already holds light from here, it does when a mod with some was imported
        public bool HasAdded { get; }
        public int MostAdded => land.Sum(z => PointCountOf(z) - 1);

        private static ResAssetEntry[] FilesOf(Level level) => level.Light.Points.Concat(new[] { level.Light.Zones }).Select(n => App.AssetManager.GetResEntry((level.Path + n).ToLower())).ToArray();

        // whether the project has any light files of its own
        public static bool AreChanged(Level level) => level.Light != null && (FilesOf(level).Any(f => f != null && f.IsDirectlyModified) || App.AssetManager.GetEbxEntry(level.Path + level.Light.Boxes)?.IsDirectlyModified == true);

        // null when the level has none
        public static LightFiles Of(Level level)
        {
            if (level.Light == null)
                return null;
            ResAssetEntry[] files = FilesOf(level);
            EbxAssetEntry boxes = App.AssetManager.GetEbxEntry(level.Path + level.Light.Boxes);
            if (boxes == null || files.Any(f => f == null))
                return null;
            if (boxes.IsLocked || files.Any(f => f.IsLocked))
                throw new PieceException("A mod that was imported into the project changes the light in a way that can't be read here.");
            return new LightFiles(files.Last(), files.Take(files.Length - 1).ToArray(), boxes);
        }

        private LightFiles(ResAssetEntry inZones, ResAssetEntry[] inPoints, EbxAssetEntry boxes)
        {
            zoneFile = inZones;
            pointFiles = inPoints;
            boxFile = boxes;

            byte[] own = Read(zoneFile, true);
            byte[][] ownPoints = pointFiles.Select(f => Read(f, true)).ToArray();
            zonesMeta = zoneFile.HasModifiedData ? zoneFile.ModifiedEntry.ResMeta ?? zoneFile.ResMeta : zoneFile.ResMeta;
            zones = zoneFile.HasModifiedData ? Read(zoneFile, false) : own;
            points = pointFiles.Select((f, i) => f.HasModifiedData ? Read(f, false) : ownPoints[i]).ToArray();
            zonesLength = IntAt(zonesMeta, 4);
            Check(zones, zonesLength, zonesMeta, points);

            Patches = PatchesOf(own).GroupBy(p => p.Id).ToDictionary(p => p.Key, p => p.First());
            AddedPatches = PatchesOf(zones).Where(p => !Patches.ContainsKey(p.Id)).ToList();
            if (AddedPatches.Count != 0)
            {
                zones = ChangePatches(zones, zonesLength, new List<LightPatch>(), out zonesLength);
                zonesMeta = MetaOf(zones, zonesLength);
            }

            // the points that the added zones took
            List<int> taken = Enumerable.Range(0, IntAt(zones, ZoneCount)).Select(ZoneAt).Where(at => IsAdded(zones, at + 8)).Select(at => IntAt(zones, at + FirstPointAt)).ToList();
            if (taken.Count != 0)
            {
                zones = Change(zones, zonesLength, IntAt(zones, ZoneCount) - 1 - taken.Count, taken.Count, new List<byte[]>(), out zonesLength);
                zonesMeta = MetaOf(zones, zonesLength);
            }

            // the game only uses a zone that is in both files
            HashSet<Guid> known = new HashSet<Guid>(App.AssetManager.GetEbx(boxFile).Objects.Select(RoomFile.IdOf));
            HasAdded = taken.Count != 0 || AddedPatches.Count != 0 || known.Any(id => IsAdded(id.ToByteArray(), 8));
            List<LightZone> placed = new List<LightZone>();
            land = new List<int>();
            for (int i = 0; i < IntAt(zones, ZoneCount); i++)
            {
                byte[] name = new byte[16];
                Buffer.BlockCopy(zones, ZoneAt(i), name, 0, name.Length);
                Guid id = new Guid(name);
                if (known.Contains(id) && id != Guid.Empty)
                    placed.Add(ReadZone(i));
                else if (id == Guid.Empty && IntAt(zones, ZoneAt(i) + ListAt) == 0)
                    land.Add(i);
            }
            Zones = placed;
            Spots = placed.SelectMany(z => z.Points.Select((p, i) => new KeyValuePair<Point3D, int>(z.SpotOf(i), p))).Concat(Enumerable.Range(0, IntAt(zones, ZoneCount)).SelectMany(ListOf)).ToList();
            Point3D middle = new Point3D(placed.Average(z => z.Middle.X), 0, placed.Average(z => z.Middle.Z));
            land = land.Select(i => new { Zone = i, Away = AwayFrom(i, middle) }).Where(z => z.Away > FarAway).OrderByDescending(z => z.Away).Select(z => z.Zone).ToList();
            if (taken.Count != 0)
            {
                GiveBack(taken, own, ownPoints);
                Check(zones, zonesLength, zonesMeta, points);
            }
        }

        private int ZoneAt(int zone) => IntAt(zones, FirstZone) + zone * ZoneSize;
        private int PointCountOf(int zone) => IntAt(zones, ZoneAt(zone) + PointCountAt);
        private int TableSizeOf(int zone) => TableSize(zones, ZoneAt(zone));

        private static int TableSize(byte[] data, int at) => IntAt(data, at + CountsAt) * IntAt(data, at + CountsAt + 4) * IntAt(data, at + CountsAt + 8);
        private static bool IsAdded(byte[] data, int at) => !Mark.Where((m, i) => data[at + i] != m).Any();

        private double AwayFrom(int zone, Point3D middle)
        {
            int at = ZoneAt(zone) + BoxAt;
            double x = (FloatAt(zones, at) + FloatAt(zones, at + 16)) / 2 - middle.X, z = (FloatAt(zones, at + 8) + FloatAt(zones, at + 24)) / 2 - middle.Z;
            return Math.Sqrt(x * x + z * z);
        }

        // one point too few or too many for the zones, and the game turns off all soft light
        private static void Check(byte[] zones, int length, byte[] meta, byte[][] points)
        {
            bool isRight = length > Pictures && IntAt(zones, FirstPatch) + IntAt(zones, PatchCount) * PatchSize <= length && zones.Length == length + IntAt(meta, 8) && IntAt(zones, FirstZone) % 16 == 0 && IntAt(zones, Pictures) + IntAt(zones, PictureCount) * PictureSize == length;
            int count = isRight ? Enumerable.Range(0, IntAt(zones, ZoneCount)).Sum(i => IntAt(zones, IntAt(zones, FirstZone) + i * ZoneSize + PointCountAt)) : -1;
            if (count < 0 || points.Any(p => p.Length < PointsStart + count * PointSize || IntAt(p, NumberOfPoints) != count))
                throw new PieceException("The files with the light of this level don't go together. Another mod most likely brought only some of them.");
        }

        private LightZone ReadZone(int zone)
        {
            int at = ZoneAt(zone), first = IntAt(zones, at + FirstPointAt), table = IntAt(zones, at + TableAt);
            Vector3D Row(int i) => new Vector3D(FloatAt(zones, at + PlaceAt + i * 16), FloatAt(zones, at + PlaceAt + i * 16 + 4), FloatAt(zones, at + PlaceAt + i * 16 + 8));
            return new LightZone
            {
                Sides = new[] { Row(0), Row(1), Row(2) }, Middle = new Point3D() + Row(3), Blend = FloatAt(zones, at + BlendAt), Priority = IntAt(zones, at + PriorityAt) - 1,
                Counts = new[] { 0, 4, 8 }.Select(o => IntAt(zones, at + CountsAt + o)).ToArray(), Points = Enumerable.Range(0, TableSizeOf(zone)).Select(i => first + IntAt(zones, table + i * 4)).ToArray()
            };
        }

        private IEnumerable<KeyValuePair<Point3D, int>> ListOf(int zone)
        {
            int at = ZoneAt(zone), list = IntAt(zones, at + ListAt), first = IntAt(zones, at + FirstPointAt);
            return Enumerable.Range(0, list != 0 ? PointCountOf(zone) : 0).Select(i => new KeyValuePair<Point3D, int>(new Point3D(FloatAt(zones, list + i * 16), FloatAt(zones, list + i * 16 + 4), FloatAt(zones, list + i * 16 + 8)), first + i));
        }

        public SoftLight LightOf(int point)
        {
            SoftLight light = new SoftLight(points.Length);
            for (int t = 0; t < points.Length; t++)
            {
                for (int i = 0; i < SoftLight.Values; i++)
                    light.Times[t][i] = FloatAt(points[t], PointsStart + point * PointSize + i * 4);
            }
            return light;
        }

        // land that lost points to added zones gets the game's own light again
        private void GiveBack(List<int> taken, byte[] own, byte[][] ownPoints)
        {
            int start = IntAt(own, FirstZone);
            foreach (int zone in land)
            {
                int at = ZoneAt(zone), from = start + zone * ZoneSize, first = IntAt(own, from + FirstPointAt), count = IntAt(own, from + PointCountAt);
                int left = PointCountOf(zone), gone = taken.Count(p => p >= first + left && p < first + count);
                if (gone == 0)
                    continue;
                if (left + gone != count || IntAt(zones, at + FirstPointAt) != first || TableSizeOf(zone) != TableSize(own, from))
                    throw new PieceException("Another mod changed the light of the land around, so it can't be used here.");
                Put(zones, at + PointCountAt, count);
                Buffer.BlockCopy(own, IntAt(own, from + TableAt), zones, IntAt(zones, at + TableAt), TableSizeOf(zone) * 4);
                for (int t = 0; t < points.Length; t++)
                    Buffer.BlockCopy(ownPoints[t], PointsStart + first * PointSize, points[t], PointsStart + first * PointSize, count * PointSize);
            }
        }

        private IEnumerable<LightPatch> PatchesOf(byte[] data)
        {
            for (int i = 0; i < IntAt(data, PatchCount); i++)
            {
                int at = IntAt(data, FirstPatch) + i * PatchSize;
                yield return new LightPatch
                {
                    Id = BitConverter.ToUInt32(data, at + PatchIdAt), Width = FloatAt(data, at) * Width, Height = FloatAt(data, at + 12) * Height, X = FloatAt(data, at + PatchSpotAt) * Width, Y = FloatAt(data, at + PatchSpotAt + 4) * Height
                };
            }
        }

        // the dots with the light of the ground, for each square of it
        public IEnumerable<LightPatch> Ground()
        {
            for (int i = 0; i < IntAt(zones, GroundCount); i++)
            {
                int at = IntAt(zones, FirstGround) + i * PatchSize, box = at + PatchIdAt;
                double wide = FloatAt(zones, at) * Width, high = FloatAt(zones, at + 12) * Height;
                yield return new LightPatch
                {
                    X = FloatAt(zones, box) * wide + FloatAt(zones, at + PatchSpotAt) * Width, Y = FloatAt(zones, box + 4) * high + FloatAt(zones, at + PatchSpotAt + 4) * Height,
                    Width = (FloatAt(zones, box + 8) - FloatAt(zones, box)) * wide, Height = (FloatAt(zones, box + 12) - FloatAt(zones, box + 4)) * high
                };
            }
        }

        // what the files hold with this light instead of the one added before, null for the game's own. The project stays as it is.
        // Changed pictures always come with a changed list of what is where in them, that is how the light from here is known later
        public Dictionary<AssetEntry, ModifiedAssetEntry> Prepare(IReadOnlyList<AddedZone> added, IReadOnlyList<LightPatch> patches, bool hasPictures)
        {
            if (added.Count > MostAdded)
                throw new PieceException("There is only room for " + MostAdded + " added lights in this level.");
            byte[][] newPoints = points.Select(p => (byte[])p.Clone()).ToArray();
            Queue<int> free = new Queue<int>();
            Dictionary<int, int> left = new Dictionary<int, int>();
            foreach (int zone in land)
            {
                if (free.Count == added.Count)
                    break;
                int first = IntAt(zones, ZoneAt(zone) + FirstPointAt), count = PointCountOf(zone);
                left[zone] = Math.Max(1, count - added.Count + free.Count);
                SoftLight mean = new SoftLight(points.Length);
                for (int i = 0; i < count; i++)
                    mean.Add(LightOf(first + i), 1.0 / count);
                WriteLight(newPoints, first, mean);
                for (int i = left[zone]; i < count; i++)
                    free.Enqueue(first + i);
            }

            RoomFile boxes = new RoomFile(boxFile, true);
            foreach (object old in boxes.Asset.Objects.Where(o => IsAdded(RoomFile.IdOf(o).ToByteArray(), 8)).ToList())
                boxes.Take(old);
            HashSet<uint> taken = new HashSet<uint>(boxes.Asset.Objects.Where(RoomFile.HasSaveId).Select(o => RoomFile.SaveIdOf(o) & Wiring.IdBits));
            List<byte[]> records = new List<byte[]>();
            foreach (AddedZone zone in added)
            {
                Guid id = NewId(zone.Middle, taken);
                int point = free.Dequeue();
                WriteLight(newPoints, point, zone.Light);
                records.Add(RecordOf(id, zone, point));
                boxes.Put(BoxOf(id, zone));
            }

            byte[] newZones = Change((byte[])zones.Clone(), zonesLength, IntAt(zones, ZoneCount) - 1, 0, records, out int length);
            foreach (int zone in left.Keys)
            {
                int at = ZoneAt(zone);
                Put(newZones, at + PointCountAt, left[zone]);
                Array.Clear(newZones, IntAt(newZones, at + TableAt), TableSizeOf(zone) * 4);
            }
            if (patches.Count == 0 && hasPictures)
            {
                // nothing in the level has this one
                LightPatch any = Patches.Values.First();
                patches = new[] { new LightPatch { Id = BitConverter.ToUInt32(Mark, 0), X = any.X, Y = any.Y, Width = any.Width, Height = any.Height } };
            }
            if (patches.Count != 0)
                newZones = ChangePatches(newZones, length, patches, out length);
            byte[] newMeta = MetaOf(newZones, length);
            Check(newZones, length, newMeta, newPoints);
            Dictionary<AssetEntry, ModifiedAssetEntry> files = new Dictionary<AssetEntry, ModifiedAssetEntry> { { zoneFile, With(zoneFile, newZones, newMeta) } };
            for (int t = 0; t < points.Length; t++)
                files[pointFiles[t]] = With(pointFiles[t], newPoints[t], pointFiles[t].HasModifiedData ? pointFiles[t].ModifiedEntry.ResMeta ?? pointFiles[t].ResMeta : pointFiles[t].ResMeta);
            files[boxFile] = boxes.ForMod();
            return files;
        }

        private static ModifiedAssetEntry With(ResAssetEntry file, byte[] data, byte[] meta)
        {
            if (meta.SequenceEqual(file.ResMeta) && data.SequenceEqual(Read(file, true)))
                return null;
            byte[] packed = Utils.CompressFile(data, resType: (ResourceType)file.ResType);
            return new ModifiedAssetEntry { Data = packed, OriginalSize = data.Length, Sha1 = Utils.GenerateSha1(packed), ResMeta = meta, UserData = file.ModifiedEntry?.UserData ?? "" };
        }

        private static Guid NewId(Point3D middle, HashSet<uint> taken)
        {
            for (int i = 0; ; i++)
            {
                byte[] hash;
                using (MD5 md5 = MD5.Create())
                    hash = md5.ComputeHash(new[] { middle.X, middle.Y, middle.Z, i }.SelectMany(v => BitConverter.GetBytes((float)v)).ToArray());
                if (taken.Add(BitConverter.ToUInt32(hash, 0) & Wiring.IdBits))
                    return new Guid(hash.Take(8).Concat(Mark).ToArray());
            }
        }

        private static byte[] RecordOf(Guid id, AddedZone zone, int point)
        {
            byte[] record = new byte[ZoneSize];
            id.ToByteArray().CopyTo(record, 0);
            Vector3D[] s = zone.Sides;
            Matrix3D place = new Matrix3D(s[0].X, s[0].Y, s[0].Z, 0, s[1].X, s[1].Y, s[1].Z, 0, s[2].X, s[2].Y, s[2].Z, 0, zone.Middle.X, zone.Middle.Y, zone.Middle.Z, 1), back = place;
            back.Invert();
            void PutMatrix(int at, Matrix3D m)
            {
                // the game has 0 in the last corner
                double[] values = { m.M11, m.M12, m.M13, 0, m.M21, m.M22, m.M23, 0, m.M31, m.M32, m.M33, 0, m.OffsetX, m.OffsetY, m.OffsetZ, 0 };
                for (int i = 0; i < values.Length; i++)
                    Put(record, at + i * 4, (float)values[i]);
            }
            PutMatrix(PlaceAt, place);
            PutMatrix(BackAt, back);
            for (int i = 0; i < 3; i++)
            {
                Put(record, BoxAt + i * 4, -0.5f);
                Put(record, BoxAt + 16 + i * 4, 0.5f);
                Put(record, CountsAt + i * 4, 1);
            }
            Put(record, BlendAt, (float)AddedBlend);
            Put(record, PriorityAt, zone.Priority + 1);
            Put(record, PointCountAt, 1);
            Put(record, FirstPointAt, point);
            return record;
        }

        private static object BoxOf(Guid id, AddedZone zone)
        {
            uint number = BitConverter.ToUInt32(id.ToByteArray(), 0);
            dynamic box = TypeLibrary.CreateObject("LightProbeVolumeData");
            box.SetInstanceGuid(new AssetClassGuid(id, -1));
            box.StableSaveId = number;
            box.Flags = number & Wiring.IdBits;
            dynamic place = TypeLibrary.CreateObject("LinearTransform");
            dynamic Row(Vector3D row)
            {
                dynamic vector = TypeLibrary.CreateObject("Vec3");
                vector.x = (float)row.X;
                vector.y = (float)row.Y;
                vector.z = (float)row.Z;
                return vector;
            }
            place.right = Row(zone.Sides[0]);
            place.up = Row(zone.Sides[1]);
            place.forward = Row(zone.Sides[2]);
            place.trans = Row(zone.Middle - new Point3D());
            box.Transform = place;
            box.BlendDistance = (float)AddedBlend;
            Type type = box.GetType();
            foreach (KeyValuePair<string, int> value in new Dictionary<string, int> { { "Priority", zone.Priority }, { "Xres", 1 }, { "Yres", 1 }, { "Zres", 1 } })
                type.GetProperty(value.Key).SetValue(box, Convert.ChangeType(value.Value, type.GetProperty(value.Key).PropertyType));
            return box;
        }

        // takes the added zones out and puts others there. They stand before the last one of the game, their lists of points behind all others
        private static byte[] Change(byte[] data, int length, int from, int taken, List<byte[]> added, out int newLength)
        {
            int count = IntAt(data, ZoneCount), start = IntAt(data, FirstZone), lastZone = start + (count - 1) * ZoneSize, pictures = IntAt(data, Pictures);
            int zoneStart = start + from * ZoneSize, zoneEnd = zoneStart + taken * ZoneSize, tables = taken != 0 ? IntAt(data, zoneStart + TableAt) : pictures;
            for (int i = 0; i < taken; i++)
            {
                if (!IsAdded(data, zoneStart + i * ZoneSize + 8) || IntAt(data, zoneStart + i * ZoneSize + TableAt) != tables + i * 4)
                    throw new PieceException("Another program changed the lights that were added here, so they are left alone.");
            }

            int byZones = (added.Count - taken) * ZoneSize, newTables = tables + byZones, newPictures = newTables + added.Count * 4 + 15 & ~15;
            newLength = newPictures + length - pictures;
            int Moved(int at)
            {
                if (at < zoneStart)
                    return at;
                if (at >= zoneEnd && at < tables)
                    return at + byZones;
                if (at >= pictures && at <= length)
                    return at - pictures + newPictures;
                throw new PieceException("The files with the light of this level aren't built like the game's, so they are left alone.");
            }

            List<int> links = new List<int>();
            for (int at = length; at + 4 <= data.Length; at += 4)
            {
                int link = IntAt(data, at);
                if (link < zoneStart || link >= zoneEnd)
                    links.Add(link);
            }
            byte[] changed = new byte[newLength + (links.Count + added.Count) * 4];
            Buffer.BlockCopy(data, 0, changed, 0, zoneStart);
            for (int i = 0; i < added.Count; i++)
                added[i].CopyTo(changed, zoneStart + i * ZoneSize);
            Buffer.BlockCopy(data, zoneEnd, changed, zoneEnd + byZones, tables - zoneEnd);
            Buffer.BlockCopy(data, pictures, changed, newPictures, length - pictures);
            foreach (int link in links)
                Put(changed, Moved(link), Moved(IntAt(data, link)));
            for (int i = 0; i < added.Count; i++)
                Put(changed, zoneStart + i * ZoneSize + TableAt, newTables + i * 4);
            Put(changed, ZoneCount, count - taken + added.Count);
            // the list of all links goes along with the zones
            IEnumerable<int> own = added.Select((a, i) => zoneStart + i * ZoneSize + TableAt);
            int end = newLength;
            foreach (int link in links.SelectMany(l => l == lastZone + TableAt ? own.Concat(new[] { Moved(l) }) : new[] { Moved(l) }))
            {
                Put(changed, end, link);
                end += 4;
            }
            return changed;
        }

        // keeps the patches of the game and puts these with them. The game looks for one by halves, so they are sorted
        private byte[] ChangePatches(byte[] data, int length, IReadOnlyList<LightPatch> added, out int newLength)
        {
            int count = IntAt(data, PatchCount), start = IntAt(data, FirstPatch), end = start + count * PatchSize;
            List<byte[]> patches = new List<byte[]>();
            for (int at = start; at < end; at += PatchSize)
            {
                byte[] record = new byte[PatchSize];
                Buffer.BlockCopy(data, at, record, 0, PatchSize);
                if (Patches.ContainsKey(BitConverter.ToUInt32(record, PatchIdAt)))
                    patches.Add(record);
            }
            foreach (LightPatch patch in added)
            {
                byte[] record = new byte[PatchSize];
                Put(record, 0, (float)(patch.Width / Width));
                Put(record, 12, (float)(patch.Height / Height));
                Put(record, PatchSpotAt, (float)(patch.X / Width));
                Put(record, PatchSpotAt + 4, (float)(patch.Y / Height));
                BitConverter.GetBytes(patch.Id).CopyTo(record, PatchIdAt);
                patches.Add(record);
            }
            patches = patches.OrderBy(p => BitConverter.ToUInt32(p, PatchIdAt)).ToList();

            int by = (patches.Count - count) * PatchSize;
            int Moved(int at)
            {
                if (at > start && at < end || at > length)
                    throw new PieceException("The files with the light of this level aren't built like the game's, so they are left alone.");
                return at >= end ? at + by : at;
            }
            newLength = length + by;
            byte[] changed = new byte[data.Length + by];
            Buffer.BlockCopy(data, 0, changed, 0, start);
            for (int i = 0; i < patches.Count; i++)
                patches[i].CopyTo(changed, start + i * PatchSize);
            Buffer.BlockCopy(data, end, changed, end + by, length - end);
            for (int at = length; at + 4 <= data.Length; at += 4)
            {
                int link = IntAt(data, at);
                Put(changed, Moved(link), Moved(IntAt(data, link)));
                Put(changed, at + by, Moved(link));
            }
            Put(changed, PatchCount, patches.Count);
            return changed;
        }

        private static byte[] MetaOf(byte[] data, int length) => new[] { 1, length, data.Length - length, 0 }.SelectMany(BitConverter.GetBytes).ToArray();

        private static void WriteLight(byte[][] files, int point, SoftLight light)
        {
            for (int t = 0; t < files.Length; t++)
            {
                for (int i = 0; i < SoftLight.Values; i++)
                    Put(files[t], PointsStart + point * PointSize + i * 4, (float)light.Times[t][i]);
            }
        }

        private static byte[] Read(ResAssetEntry file, bool own)
        {
            using (Stream stream = own ? App.AssetManager.GetOriginalAsset(file) : App.AssetManager.GetRes(file))
            {
                if (stream == null)
                    throw new PieceException(file.Filename + " can't be read, so the light is left alone.");
                using (NativeReader reader = new NativeReader(stream))
                    return reader.ReadToEnd();
            }
        }

        private static int IntAt(byte[] data, int at) => BitConverter.ToInt32(data, at);
        private static float FloatAt(byte[] data, int at) => BitConverter.ToSingle(data, at);
        private static void Put(byte[] data, int at, int value) => BitConverter.GetBytes(value).CopyTo(data, at);
        private static void Put(byte[] data, int at, float value) => BitConverter.GetBytes(value).CopyTo(data, at);
    }
}
