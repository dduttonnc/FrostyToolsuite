using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Media3D;
using Frosty.Core;
using Frosty.Hash;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using FrostySdk.Resources;
using MeshSetPlugin.Resources;

namespace FrostyEditor.Scenery
{
    // The game's fixed things have soft light stored in pictures, a few dots for every wall. An added thing gets dots of its own there,
    // worked out from the ones of the game's things around it
    public sealed partial class StoredLight
    {
        private const double Reach = 8;
        private const double Cell = 4;

        // how much further away something in front of or behind a face counts than something in line with it
        private const double OffPlane = 6;
        private const double LeastAlike = 0.5;
        private const double Near = 0.15;

        // so that a bit more or less in a dark corner counts little
        private const double Dark = 12;

        // what the light points have for one step of brightness here. Found with walls that have both beside them
        private const double Step = 0.000255;

        // props are lit less evenly than walls and floors
        private const double SmallShare = 0.1;
        private const double MostOutside = 1.5;
        private const int LeastDots = 2, MostDots = 64;
        private const double DotsPerMeter = 1.5;

        // brightness, color and where most of it comes from
        private static readonly string[] Kinds = { "_win32_irradiancelumatexture", "_win32__irradiancechromatexture", "_win32_directiontexture" };
        private static readonly int[] DotSizes = { 2, 4, 4 };

        private class Picture
        {
            public ResAssetEntry File;
            public ChunkAssetEntry Chunk;
            public byte[] Data;
            public byte[] Own;
            public bool IsChanged;
        }

        private class Model
        {
            // a part of the id of its dots
            public byte[] Id;

            // place and spot for each corner of its triangles, five numbers each
            public float[] Corners;

            // triangles and which of their sides, found when needed
            public List<(int, int)> Edges;
        }

        // where the dots of a model are on it. Triangle is -1 where it has nothing
        private class Layout
        {
            public int Width, Height;
            public int[] Triangle;
            public bool[] IsInside;
            public Point3D[] Places;
        }

        // the light at a dot or between some
        private struct Shine
        {
            public double Bright, Red, Blue;
            public Vector3D From;

            // how much of it a face looking the same way as the dot gets from there
            public double OnFace;
        }

        // the game's dots around the added things, by the cell of a grid they are in
        private class Known
        {
            public readonly List<Point3D> Places = new List<Point3D>();
            public readonly List<Vector3D> Ways = new List<Vector3D>();
            public readonly List<double> Shares = new List<double>();
            public readonly List<Shine[]> Lights = new List<Shine[]>();
            public readonly Dictionary<(int, int, int), List<int>> Cells = new Dictionary<(int, int, int), List<int>>();
        }

        private readonly LightFiles files;
        private readonly List<MapItem> things;
        private readonly Picture[][] pictures;
        private readonly Dictionary<ResAssetEntry, Model> models = new Dictionary<ResAssetEntry, Model>();
        private readonly Dictionary<(ResAssetEntry, int, int), Layout> layouts = new Dictionary<(ResAssetEntry, int, int), Layout>();
        private Known known = new Known();

        private static IEnumerable<Picture[]> PicturesOf(Level level) => level.Light.Points.Select(p => Kinds.Select(k => Find((level.Path + p + k).ToLower())).ToArray());

        // null when the level has no such pictures, or others than the game's. Things is all of the level
        public static StoredLight Of(Level level, LightFiles files, IEnumerable<MapItem> things)
        {
            Picture[][] pictures = PicturesOf(level).ToArray();
            for (int kind = 0; kind < Kinds.Length; kind++)
            {
                foreach (Picture picture in pictures.Select(t => t[kind]))
                {
                    if (picture == null)
                        return null;
                    picture.Own = Read(picture.Chunk, true);
                    picture.Data = picture.Chunk.HasModifiedData ? Read(picture.Chunk, false) : (byte[])picture.Own.Clone();
                    if (picture.Own.Length != files.Width * files.Height * DotSizes[kind] || picture.Data.Length != picture.Own.Length)
                        return null;
                }
            }
            return new StoredLight(files, things, pictures);
        }

        private static Picture Find(string name)
        {
            ResAssetEntry file = App.AssetManager.GetResEntry(name);
            Guid id = file != null ? DaiTextureChunks.GameChunkId(file) : Guid.Empty;
            ChunkAssetEntry chunk = App.AssetManager.GetChunkEntry(id);
            if (chunk == null || file.HasModifiedData && App.AssetManager.GetResAs<Texture>(file)?.ChunkId != id)
                return null;
            return new Picture { File = file, Chunk = chunk };
        }

        private StoredLight(LightFiles inFiles, IEnumerable<MapItem> inThings, Picture[][] inPictures)
        {
            files = inFiles;
            pictures = inPictures;
            things = inThings.Where(i => !i.IsNew && !i.IsGround && i.Mesh != null).ToList();
            for (int kind = 0; kind < Kinds.Length; kind++)
            {
                foreach (Picture picture in pictures.Select(t => t[kind]).Where(p => files.HasAdded && p.Chunk.HasModifiedData))
                {
                    // the project holds light from here, it only goes where the game has none
                    picture.IsChanged = true;
                    for (int dot = 0; dot < files.Width * files.Height; dot++)
                    {
                        if (IsBlack(dot))
                            Buffer.BlockCopy(picture.Own, dot * DotSizes[kind], picture.Data, dot * DotSizes[kind], DotSizes[kind]);
                    }
                }
            }
        }

        private static byte[] Read(ChunkAssetEntry chunk, bool own)
        {
            if (!own || !chunk.HasModifiedData)
                return PackedFile.ReadAll(chunk);
            using (Stream stream = App.AssetManager.GetOriginalAsset(chunk))
            using (NativeReader reader = new NativeReader(stream ?? throw new PieceException("The pictures with the light of this level can't be read.")))
                return reader.ReadToEnd();
        }

        private void ForDots(LightPatch patch, int around, Action<int> go)
        {
            const double Bit = 0.01;
            int left = Math.Max(0, (int)Math.Floor(patch.X + Bit) - around), right = Math.Min(files.Width, (int)Math.Ceiling(patch.X + patch.Width - Bit) + around);
            int top = Math.Max(0, (int)Math.Floor(patch.Y + Bit) - around), bottom = Math.Min(files.Height, (int)Math.Ceiling(patch.Y + patch.Height - Bit) + around);
            for (int y = top; y < bottom; y++)
            {
                for (int x = left; x < right; x++)
                    go(y * files.Width + x);
            }
        }

        // the dots for these things. An empty list shares the ones of another thing on the same spot. One that isn't in here has no stored light,
        // since the game stores none for its model or there is nothing to work it out from
        public Dictionary<MapItem, List<LightPatch>> For(IReadOnlyList<MapItem> added, CancellationToken cancelToken)
        {
            Dictionary<MapItem, List<LightPatch>> found = new Dictionary<MapItem, List<LightPatch>>();
            FindKnown(added, cancelToken);
            Dictionary<ResAssetEntry, (int, int)> sizes = UsualSizes(added);

            Dictionary<uint, MapItem> taken = new Dictionary<uint, MapItem>();
            Dictionary<MapItem, MapItem> twins = new Dictionary<MapItem, MapItem>();
            List<(MapItem Item, List<uint> Ids, Layout Layout, LightPatch Own)> open = new List<(MapItem, List<uint>, Layout, LightPatch)>();
            foreach (MapItem item in added)
            {
                cancelToken.ThrowIfCancellationRequested();
                Model model = ModelOf(item.Mesh);
                if (model == null)
                    continue;
                List<uint> ids = IdsOf(model.Id, item.Place);
                // on the very spot of one of the game's things it gets the dots of that one
                LightPatch own = PatchOf(model, item);
                if (own != null)
                    found[item] = files.Patches.ContainsKey(ids[0]) ? new List<LightPatch>() : ids.Where(id => !files.Patches.ContainsKey(id) && !taken.ContainsKey(id)).Select(id => new LightPatch { Id = id, X = own.X, Y = own.Y, Width = own.Width, Height = own.Height }).ToList();
                if (own == null && taken.TryGetValue(ids[0], out MapItem other))
                    twins[item] = other;
                ids = ids.Where(id => !taken.ContainsKey(id)).ToList();
                ids.ForEach(id => taken.Add(id, item));
                if (ids.Count == 0 || own != null && !IsOnDots(own))
                    continue;
                (int width, int height) = own != null ? SizeOf(own) : sizes.TryGetValue(item.Mesh, out (int, int) size) ? size : SizeFor(model, item.Place);
                open.Add((item, ids, LayoutOf(item.Mesh, width, height), own));
            }

            Shine[][][] lights = new Shine[open.Count][][];
            Vector3D[][] ways = new Vector3D[open.Count][];
            Parallel.For(0, open.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1), CancellationToken = cancelToken }, i => lights[i] = LightsOf(open[i].Item, open[i].Layout, out ways[i]));

            // where rubble of the game lies on it they are black, and it is most likely gone when something new stands there
            List<int> onOwn = Enumerable.Range(0, open.Count).Where(i => open[i].Own != null && lights[i] != null).ToList();
            bool[] shared = onOwn.Count != 0 ? SharedDots() : null;
            foreach (int i in onOwn)
                Write(lights[i], ways[i], open[i].Layout, (int)Math.Round(open[i].Own.X), (int)Math.Round(open[i].Own.Y), shared);

            List<int> lit = Enumerable.Range(0, open.Count).Where(i => open[i].Own == null && lights[i] != null).OrderByDescending(i => open[i].Layout.Height).ThenByDescending(i => open[i].Layout.Width).ToList();
            Point?[] spots = Pack(lit.Select(i => open[i].Layout).ToList());
            lit.ForEach(i => TurnToFace(lights[i], ways[i]));
            try
            {
                FitEdges(lit.Where((i, n) => spots[n] != null).Select(i => new Part { Item = open[i].Item, Layout = open[i].Layout, Lights = lights[i], Ways = ways[i] }).ToList(), added, twins, cancelToken);
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                App.Logger.LogWarning("Scenery Editor: the light of added things couldn't be blended into what is beside them: {0}", e.GetBaseException().Message);
            }
            for (int n = 0; n < lit.Count; n++)
            {
                (MapItem item, List<uint> ids, Layout layout, LightPatch _) = open[lit[n]];
                if (spots[n] == null)
                    continue;
                Write(lights[lit[n]], ways[lit[n]], layout, (int)spots[n].Value.X, (int)spots[n].Value.Y, null);
                found[item] = ids.Select(id => new LightPatch { Id = id, X = spots[n].Value.X, Y = spots[n].Value.Y, Width = layout.Width, Height = layout.Height }).ToList();
            }
            foreach (KeyValuePair<MapItem, MapItem> twin in twins.Where(t => found.ContainsKey(t.Value) && !found.ContainsKey(t.Key)))
                found[twin.Key] = new List<LightPatch>();
            return found;
        }

        // the changed pictures for a mod, null for the game's own
        public Dictionary<AssetEntry, ModifiedAssetEntry> Prepare()
        {
            Dictionary<AssetEntry, ModifiedAssetEntry> changed = new Dictionary<AssetEntry, ModifiedAssetEntry>();
            foreach (Picture picture in pictures.SelectMany(t => t).Where(p => p.IsChanged))
            {
                if (picture.Data.SequenceEqual(picture.Own))
                {
                    changed[picture.Chunk] = null;
                    continue;
                }
                byte[] packed = Utils.CompressFile(picture.Data);
                ModifiedAssetEntry entry = new ModifiedAssetEntry { Data = packed, Sha1 = Utils.GenerateSha1(packed), H32 = Fnv1.HashString(picture.File.Name.ToLower()), UserData = picture.Chunk.ModifiedEntry?.UserData ?? "" };
                DaiTextureChunks.KeepWhole(entry, picture.Data.Length);
                changed[picture.Chunk] = entry;
            }
            return changed;
        }

        // whether the game only takes stored light for a model, unless a thing says otherwise
        public static bool IsWanted(ResAssetEntry mesh)
        {
            EbxAssetEntry entry = mesh != null ? App.AssetManager.GetEbxEntry(mesh.Name) : null;
            EbxAsset asset = entry != null ? App.AssetManager.GetEbx(entry) : null;
            return asset != null && asset.IsValid && IsWanted(asset.RootObject);
        }

        private static bool IsWanted(object mesh) => mesh?.GetType().GetProperty("EnlightenType")?.GetValue(mesh)?.ToString() == "EnlightenType_Static";

        // whether there can be some for it here
        public bool CanHave(MapItem item) => ModelOf(item.Mesh) != null;

        // what a face at a spot gets for each time and color, in the measure of the light points. Null when there is nothing around
        public double[][] On(Point3D spot, Vector3D way)
        {
            Shine[] shine = At(spot, way, Around(new Rect3D(spot, new Size3D())));
            return shine?.Select(s => new[] { s.Red, 1 - s.Red - s.Blue, s.Blue }.Select(c => Math.Max(0, c) * s.Bright * Step).ToArray()).ToArray();
        }

        private void FindKnown(IReadOnlyList<MapItem> added, CancellationToken cancelToken)
        {
            known = new Known();
            List<Rect3D> around = added.Select(i => Grown(i.Bounds, Reach)).ToList();
            foreach (MapItem thing in things)
            {
                cancelToken.ThrowIfCancellationRequested();
                if (!around.Any(thing.Bounds.IntersectsWith) || !(ModelOf(thing.Mesh) is Model model))
                    continue;
                LightPatch patch = PatchOf(model, thing);
                if (patch == null || !IsOnDots(patch))
                    continue;
                (int width, int height) = SizeOf(patch);
                Layout layout = LayoutOf(thing.Mesh, width, height);
                double share = ShareOf(thing);
                int left = (int)Math.Round(patch.X), top = (int)Math.Round(patch.Y);
                for (int dot = 0; dot < layout.Triangle.Length; dot++)
                {
                    int at = (top + dot / layout.Width) * files.Width + left + dot % layout.Width;
                    if (!layout.IsInside[dot] || IsBlack(at))
                        continue;
                    Point3D place = thing.Place.Transform(layout.Places[dot]);
                    (int, int, int) cell = CellOf(place);
                    if (!known.Cells.TryGetValue(cell, out List<int> inCell))
                        known.Cells[cell] = inCell = new List<int>();
                    inCell.Add(known.Places.Count);
                    known.Places.Add(place);
                    known.Ways.Add(WayOf(model, layout.Triangle[dot], thing.Place));
                    known.Shares.Add(share);
                    known.Lights.Add(pictures.Select(t => ReadDot(t, at, p => p.Own)).ToArray());
                }
            }
        }

        private static double ShareOf(MapItem thing) => thing.IsWide || thing.IsWall || thing.IsFlat ? 1 : SmallShare;

        // a few aren't on whole dots
        private bool IsOnDots(LightPatch patch) => Math.Abs(patch.X - Math.Round(patch.X)) < 0.1 && Math.Abs(patch.Y - Math.Round(patch.Y)) < 0.1 && patch.X > -0.5 && patch.Y > -0.5 && patch.X + patch.Width < files.Width + 0.5 && patch.Y + patch.Height < files.Height + 0.5;

        private static (int, int) SizeOf(LightPatch patch) => ((int)Math.Round(patch.Width), (int)Math.Round(patch.Height));

        // inside of a wall or under something, there it is black at any time
        private bool IsBlack(int dot) => BitConverter.ToUInt16(pictures[0][0].Own, dot * 2) == 0;

        private static (int, int, int) CellOf(Point3D p) => ((int)Math.Floor(p.X / Cell), (int)Math.Floor(p.Y / Cell), (int)Math.Floor(p.Z / Cell));

        private static Rect3D Grown(Rect3D box, double by) => new Rect3D(box.X - by, box.Y - by, box.Z - by, box.SizeX + by * 2, box.SizeY + by * 2, box.SizeZ + by * 2);

        private static Shine ReadDot(Picture[] time, int at, Func<Picture, byte[]> of)
        {
            byte[] color = of(time[1]), from = of(time[2]);
            double Part(int i) => from[at * 4 + i] / 255.0 * 2 - 1;
            return new Shine { Bright = BitConverter.ToUInt16(of(time[0]), at * 2), Blue = color[at * 4] / 255.0, Red = color[at * 4 + 1] / 255.0, From = new Vector3D(Part(2), Part(1), Part(0)) };
        }

        private int[] Around(Rect3D box)
        {
            box = Grown(box, Reach);
            (int x, int y, int z) = CellOf(box.Location);
            (int lastX, int lastY, int lastZ) = CellOf(box.Location + (Vector3D)box.Size);
            if ((lastX - x + 1.0) * (lastY - y + 1.0) * (lastZ - z + 1.0) > known.Cells.Count)
                return known.Cells.Where(c => c.Key.Item1 >= x && c.Key.Item1 <= lastX && c.Key.Item2 >= y && c.Key.Item2 <= lastY && c.Key.Item3 >= z && c.Key.Item3 <= lastZ).SelectMany(c => c.Value).OrderBy(i => i).ToArray();
            List<int> around = new List<int>();
            for (int i = x; i <= lastX; i++)
            {
                for (int j = y; j <= lastY; j++)
                {
                    for (int k = z; k <= lastZ; k++)
                    {
                        if (known.Cells.TryGetValue((i, j, k), out List<int> inCell))
                            around.AddRange(inCell);
                    }
                }
            }
            return around.ToArray();
        }

        // the mean of the dots around, mostly of those in line with the face and close to it
        private Shine[] At(Point3D spot, Vector3D way, int[] around)
        {
            double all = 0;
            Shine[] mean = new Shine[pictures.Length];
            foreach (int i in around)
            {
                Vector3D by = known.Places[i] - spot;
                double alike = Vector3D.DotProduct(known.Ways[i], way), far = by.LengthSquared;
                if (alike <= LeastAlike || far > Reach * Reach)
                    continue;
                double off = Vector3D.DotProduct(by, way), away = far + (OffPlane * OffPlane - 1) * off * off + Near * Near;
                alike = (alike - LeastAlike) / (1 - LeastAlike);
                double share = known.Shares[i] * alike * alike / (away * away);
                all += share;
                for (int t = 0; t < mean.Length; t++)
                {
                    Shine light = known.Lights[i][t];
                    mean[t].Bright += Math.Log(light.Bright + Dark) * share;
                    mean[t].Red += light.Red * share;
                    mean[t].Blue += light.Blue * share;
                    mean[t].From += light.From * share;
                }
            }
            if (!(all > 0))
                return null;
            for (int t = 0; t < mean.Length; t++)
                mean[t] = new Shine { Bright = Math.Max(0, Math.Exp(mean[t].Bright / all) - Dark), Red = mean[t].Red / all, Blue = mean[t].Blue / all, From = mean[t].From / all };
            return mean;
        }

        // for each dot and time. Dots that have nothing of the model take the light of the nearest one, null when there is no light at all
        private Shine[][] LightsOf(MapItem item, Layout layout, out Vector3D[] ways)
        {
            Model model = models[item.Mesh];
            int[] around = Around(item.Bounds);
            Shine[][] lights = new Shine[layout.Triangle.Length][];
            ways = new Vector3D[lights.Length];
            for (int i = 0; i < lights.Length; i++)
            {
                if (layout.Triangle[i] < 0)
                    continue;
                ways[i] = WayOf(model, layout.Triangle[i], item.Place);
                lights[i] = At(item.Place.Transform(layout.Places[i]), ways[i], around);
            }
            List<int> lit = Enumerable.Range(0, lights.Length).Where(i => lights[i] != null).ToList();
            if (lit.Count == 0)
                return null;
            int Away(int a, int b) => (a % layout.Width - b % layout.Width) * (a % layout.Width - b % layout.Width) + (a / layout.Width - b / layout.Width) * (a / layout.Width - b / layout.Width);
            foreach (int i in Enumerable.Range(0, lights.Length).Where(i => lights[i] == null).ToList())
            {
                int nearest = lit.OrderBy(l => Away(l, i)).First();
                ways[i] = ways[nearest];
                lights[i] = lights[nearest].ToArray();
            }
            return lights;
        }

        // the ones that several of the game's things have
        private bool[] SharedDots()
        {
            bool[] isUsed = new bool[files.Width * files.Height], isShared = new bool[isUsed.Length];
            foreach (LightPatch patch in files.Patches.Values)
                ForDots(patch, 0, dot => { isShared[dot] = isUsed[dot]; isUsed[dot] = true; });
            return isShared;
        }

        // the stored light is what comes to the face itself, so its other half depends on that
        private static void TurnToFace(Shine[][] lights, Vector3D[] ways)
        {
            const double LeastFrom = 0.1;
            for (int i = 0; i < lights.Length; i++)
            {
                for (int t = 0; t < lights[i].Length; t++)
                {
                    lights[i][t].From += ways[i] * Math.Max(0, LeastFrom - Vector3D.DotProduct(lights[i][t].From, ways[i]));
                    lights[i][t].OnFace = 0.5 + 0.5 * Vector3D.DotProduct(lights[i][t].From, ways[i]);
                }
            }
        }

        private void Write(Shine[][] lights, Vector3D[] ways, Layout layout, int left, int top, bool[] onlyBlackBut)
        {
            TurnToFace(lights, ways);
            byte ToByte(double part) => (byte)Math.Round(Math.Max(0, Math.Min(1, part)) * 255);
            for (int i = 0; i < lights.Length; i++)
            {
                int at = (top + i / layout.Width) * files.Width + left + i % layout.Width;
                if (onlyBlackBut != null && (!layout.IsInside[i] || !IsBlack(at) || onlyBlackBut[at]))
                    continue;
                for (int t = 0; t < pictures.Length; t++)
                {
                    Shine light = lights[i][t];
                    BitConverter.GetBytes((ushort)Math.Min(ushort.MaxValue, Math.Round(light.Bright))).CopyTo(pictures[t][0].Data, at * 2);
                    new byte[] { ToByte(light.Blue), ToByte(light.Red), 0, 0 }.CopyTo(pictures[t][1].Data, at * 4);
                    new[] { ToByte(light.From.Z * 0.5 + 0.5), ToByte(light.From.Y * 0.5 + 0.5), ToByte(light.From.X * 0.5 + 0.5), ToByte(light.OnFace) }.CopyTo(pictures[t][2].Data, at * 4);
                    foreach (Picture picture in pictures[t])
                        picture.IsChanged = true;
                }
            }
        }

        // finds room between the dots that the game uses, the biggest have to come first. Null for those that don't fit anymore
        private Point?[] Pack(List<Layout> sorted)
        {
            int wide = files.Width, high = files.Height;
            bool[] isUsed = new bool[wide * high];
            foreach (LightPatch patch in files.Patches.Values)
                ForDots(patch, 0, dot => isUsed[dot] = true);
            foreach (LightPatch patch in files.Ground())
                ForDots(patch, 1, dot => isUsed[dot] = true);
            for (int kind = 0; kind < Kinds.Length; kind++)
            {
                foreach (Picture picture in pictures.Select(t => t[kind]))
                {
                    for (int i = 0; i < picture.Data.Length; i++)
                    {
                        if (picture.Data[i] != 0)
                            isUsed[i / DotSizes[kind]] = true;
                    }
                }
            }

            int LastUsed(int left, int top, Layout layout)
            {
                for (int y = top; y < top + layout.Height; y++)
                {
                    for (int x = left + layout.Width - 1; x >= left; x--)
                    {
                        if (isUsed[y * wide + x])
                            return x;
                    }
                }
                return -1;
            }

            Point?[] spots = new Point?[sorted.Count];
            Dictionary<(int, int), int> next = new Dictionary<(int, int), int>();
            for (int i = 0; i < sorted.Count; i++)
            {
                Layout layout = sorted[i];
                next.TryGetValue((layout.Width, layout.Height), out int at);
                for (; at / wide + layout.Height <= high; at++)
                {
                    int x = at % wide, y = at / wide;
                    if (x + layout.Width > wide)
                    {
                        at += wide - x - 1;
                        continue;
                    }
                    int used = LastUsed(x, y, layout);
                    if (used >= 0)
                    {
                        at += used - x;
                        continue;
                    }
                    ForDots(new LightPatch { X = x, Y = y, Width = layout.Width, Height = layout.Height }, 0, dot => isUsed[dot] = true);
                    spots[i] = new Point(x, y);
                    break;
                }
                next[(layout.Width, layout.Height)] = at;
            }
            return spots;
        }

        // how many dots the game mostly gives these models
        private Dictionary<ResAssetEntry, (int, int)> UsualSizes(IReadOnlyList<MapItem> added)
        {
            HashSet<ResAssetEntry> wanted = new HashSet<ResAssetEntry>(added.Select(i => i.Mesh).Where(m => ModelOf(m) != null));
            return things.Where(t => wanted.Contains(t.Mesh)).Select(t => new { t.Mesh, Patch = PatchOf(ModelOf(t.Mesh), t) }).Where(t => t.Patch != null).GroupBy(t => t.Mesh)
                .ToDictionary(m => m.Key, m => m.GroupBy(t => SizeOf(t.Patch)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Item1 * g.Key.Item2).First().Key);
        }

        // for a model the game has nowhere in the level with stored light. Its spots keep half a dot away from the border, so that says how many it was made for
        private static (int, int) SizeFor(Model model, Matrix3D place)
        {
            int Fits(int axis)
            {
                double least = 1;
                for (int i = 3 + axis; i < model.Corners.Length; i += 5)
                    least = Math.Min(least, Math.Min(model.Corners[i], 1 - model.Corners[i]));
                return least > 0.004 && least < 0.2 ? (int)Math.Round(0.5 / least) : 0;
            }
            int width = Fits(0), height = Fits(1);
            if (width == 0 || height == 0)
            {
                double size = 0;
                for (int i = 0; i < model.Corners.Length; i += 15)
                    size += AcrossOf(model, i / 15, place).Length / 2;
                width = height = (int)Math.Ceiling(Math.Sqrt(size) * DotsPerMeter);
            }
            return (Math.Max(LeastDots, Math.Min(MostDots, width)), Math.Max(LeastDots, Math.Min(MostDots, height)));
        }

        private LightPatch PatchOf(Model model, MapItem thing) => IdsOf(model.Id, thing.Place).Select(id => files.Patches.TryGetValue(id, out LightPatch patch) ? patch : null).FirstOrDefault(p => p != null);

        private Model ModelOf(ResAssetEntry mesh)
        {
            if (mesh == null)
                return null;
            if (!models.TryGetValue(mesh, out Model model))
                models[mesh] = model = ReadModel(mesh);
            return model;
        }

        // null when the game stores no light for it
        private static Model ReadModel(ResAssetEntry mesh)
        {
            try
            {
                EbxAssetEntry entry = App.AssetManager.GetEbxEntry(mesh.Name);
                EbxAsset asset = entry != null ? App.AssetManager.GetEbx(entry) : null;
                if (!IsWanted(asset?.RootObject))
                    return null;
                MeshSet meshSet = App.AssetManager.GetResAs<MeshSet>(mesh);
                if (meshSet.Type == MeshType.MeshType_Composite)
                    return null;
                MeshSetLod lod = meshSet.Lods[0];
                byte[] data = ModelShape.DataOf(lod);
                List<float> corners = new List<float>();
                foreach (MeshSetSection section in lod.Sections.Where(s => ModelShape.IsShown(lod, s)))
                {
                    CornerReader reader = new CornerReader(lod, section, data, VertexElementUsage.RadiosityTexCoord);
                    for (long i = 0; reader.HasSpots && i < section.PrimitiveCount * 3; i++)
                    {
                        int point = reader.PointAt(i);
                        for (int axis = 0; axis < 3; axis++)
                            corners.Add(reader.PlaceAt(point, axis));
                        corners.Add(reader.SpotAt(point, 0));
                        corners.Add(reader.SpotAt(point, 1));
                    }
                }
                return corners.Count != 0 ? new Model { Id = asset.RootInstanceGuid.ToByteArray(), Corners = corners.ToArray() } : null;
            }
            catch (Exception)
            {
                // the map already said what is wrong with it
                return null;
            }
        }

        private Layout LayoutOf(ResAssetEntry mesh, int width, int height)
        {
            if (!layouts.TryGetValue((mesh, width, height), out Layout layout))
                layouts[(mesh, width, height)] = layout = Lay(models[mesh].Corners, width, height);
            return layout;
        }

        // which triangle is at the middle of each dot, or close to it
        private static Layout Lay(float[] corners, int width, int height)
        {
            Layout layout = new Layout { Width = width, Height = height, Triangle = Enumerable.Repeat(-1, width * height).ToArray(), IsInside = new bool[width * height], Places = new Point3D[width * height] };
            double[] away = Enumerable.Repeat(MostOutside * MostOutside, width * height).ToArray();
            for (int i = 0; i < corners.Length; i += 15)
            {
                Point[] c = new Point[3];
                for (int n = 0; n < 3; n++)
                    c[n] = new Point(corners[i + n * 5 + 3] * width, corners[i + n * 5 + 4] * height);
                double turn = Vector.CrossProduct(c[1] - c[0], c[2] - c[0]);
                if (Math.Abs(turn) < 1e-9)
                    continue;
                int left = Math.Max(0, (int)Math.Floor(c.Min(p => p.X) - MostOutside - 0.5)), right = Math.Min(width - 1, (int)Math.Ceiling(c.Max(p => p.X) + MostOutside));
                int top = Math.Max(0, (int)Math.Floor(c.Min(p => p.Y) - MostOutside - 0.5)), bottom = Math.Min(height - 1, (int)Math.Ceiling(c.Max(p => p.Y) + MostOutside));
                for (int y = top; y <= bottom; y++)
                {
                    for (int x = left; x <= right; x++)
                    {
                        int dot = y * width + x;
                        if (layout.IsInside[dot])
                            continue;
                        Point middle = new Point(x + 0.5, y + 0.5);
                        double[] parts = PartsAt(c, turn, middle, out double off);
                        if (off >= away[dot])
                            continue;
                        away[dot] = off;
                        layout.Triangle[dot] = i / 15;
                        layout.IsInside[dot] = off == 0;
                        double At(int axis) => Enumerable.Range(0, 3).Sum(n => corners[i + n * 5 + axis] * parts[n]);
                        layout.Places[dot] = new Point3D(At(0), At(1), At(2));
                    }
                }
            }
            return layout;
        }

        // how much each corner counts at the spot of a triangle that is nearest to a point, and how far that is, squared
        private static double[] PartsAt(Point[] c, double turn, Point point, out double off)
        {
            off = 0;
            double b = Vector.CrossProduct(point - c[0], c[2] - c[0]) / turn, d = Vector.CrossProduct(c[1] - c[0], point - c[0]) / turn;
            if (b >= -1e-6 && d >= -1e-6 && b + d <= 1 + 1e-6)
                return new[] { 1 - b - d, b, d };
            double[] best = null;
            off = double.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                int next = (i + 1) % 3;
                Vector side = c[next] - c[i], by = point - c[i];
                double at = side.LengthSquared > 0 ? Math.Max(0, Math.Min(1, side * by / side.LengthSquared)) : 0, away = (by - side * at).LengthSquared;
                if (away >= off)
                    continue;
                off = away;
                best = new double[3];
                best[i] = 1 - at;
                best[next] = at;
            }
            return best;
        }

        // square to a triangle in the level, twice as long as the triangle is big
        private static Vector3D AcrossOf(Model model, int triangle, Matrix3D place)
        {
            Point3D Corner(int n) => place.Transform(new Point3D(model.Corners[triangle * 15 + n * 5], model.Corners[triangle * 15 + n * 5 + 1], model.Corners[triangle * 15 + n * 5 + 2]));
            Point3D first = Corner(0);
            Vector3D across = Vector3D.CrossProduct(Corner(1) - first, Corner(2) - first);
            return place.Determinant < 0 ? -across : across;
        }

        private static Vector3D WayOf(Model model, int triangle, Matrix3D place)
        {
            Vector3D way = AcrossOf(model, triangle, place);
            if (way.LengthSquared > 0)
                way.Normalize();
            return way;
        }

        // The number the game finds the dots of a thing by: from its model, place, turn and size. Where one of those is right between two steps
        // the game could end up on either side, so there is a number for both
        private static List<uint> IdsOf(byte[] model, Matrix3D place)
        {
            float[] m = { (float)place.M11, (float)place.M12, (float)place.M13, (float)place.M21, (float)place.M22, (float)place.M23, (float)place.M31, (float)place.M32, (float)place.M33 };
            float At(int row, int column) => m[row * 3 + column];
            float[] turn = new float[4];
            float sum = (float)((float)(At(0, 0) + At(1, 1)) + At(2, 2));
            if (sum > 0)
            {
                turn[3] = (float)((float)Math.Sqrt((float)(sum + 1f)) * 0.5f);
                float by = (float)(1f / (float)(turn[3] * 4f));
                for (int i = 0; i < 3; i++)
                    turn[i] = (float)((float)(At((i + 1) % 3, (i + 2) % 3) - At((i + 2) % 3, (i + 1) % 3)) * by);
            }
            else
            {
                int i = At(1, 1) > At(0, 0) ? 1 : 0;
                if (At(2, 2) > At(i, i))
                    i = 2;
                int j = (i + 1) % 3, k = (j + 1) % 3;
                turn[i] = (float)((float)Math.Sqrt((float)((float)(At(i, i) - (float)(At(k, k) + At(j, j))) + 1f)) * 0.5f);
                float by = (float)(1f / (float)(turn[i] * 4f));
                turn[3] = (float)((float)(At(j, k) - At(k, j)) * by);
                turn[j] = (float)((float)(At(i, j) + At(j, i)) * by);
                turn[k] = (float)((float)(At(i, k) + At(k, i)) * by);
            }

            List<int[]> steps = new List<int[]> { new int[10] };
            void Put(int index, float value, float by, double unsure)
            {
                float scaled = (float)((float)(value * by) + 0.4999f);
                int step = (int)scaled;
                List<int> all = new[] { scaled - unsure, scaled + unsure }.Select(v => (int)v).Where(v => v != step).Distinct().ToList();
                foreach (int[] s in steps)
                    s[index] = step;
                steps.AddRange(all.SelectMany(other => steps.Select(s => { int[] copy = (int[])s.Clone(); copy[index] = other; return copy; })).ToList());
            }
            float[] spot = { (float)place.OffsetX, (float)place.OffsetY, (float)place.OffsetZ };
            for (int i = 0; i < 3; i++)
                Put(i, spot[i], 100f, 0.02);
            for (int i = 0; i < 4; i++)
                Put(3 + i, turn[i], 10000f, 0.005);
            for (int i = 0; i < 3; i++)
                Put(7 + i, (float)Math.Sqrt((float)((float)((float)(At(i, 0) * At(i, 0)) + (float)(At(i, 1) * At(i, 1))) + (float)(At(i, 2) * At(i, 2)))), 100f, 0.002);
            return steps.Select(s => HashOf(model.Concat(s.SelectMany(BitConverter.GetBytes)))).ToList();
        }

        private static uint HashOf(IEnumerable<byte> data) => data.Aggregate(0x811C9DC5, (hash, part) => unchecked(hash * 0x01000193) ^ part);
    }
}
