using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Media3D;
using Frosty.Core;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // the ground outside, which is no model but a grid of heights. How its file is built comes from the level editor of the Frosty team
    public class Terrain
    {
        // a square of the ground on the map, and what is needed to give it textures
        public class Square
        {
            private readonly ushort[] heights;

            public Terrain Terrain { get; }
            public Rect Area { get; }

            internal Square(Terrain terrain, Rect area, ushort[] heights)
            {
                Terrain = terrain;
                this.heights = heights;
                Area = area;
            }

            // how much there is of each layer, null when the level doesn't say. The spare arrays are used again for each square
            public byte[][] Paint(int pixels, byte[][] spare) => Terrain.cover?.Paint(Area, pixels, spare);

            public (float Lowest, float Highest) Range() => (heights.Min() * Terrain.highest / ushort.MaxValue, heights.Max() * Terrain.highest / ushort.MaxValue);

            public float HeightAt(int x, int z, int pixels)
            {
                float step = (float)Terrain.Cells / pixels, right = (x + 0.5f) * step, down = (z + 0.5f) * step;
                int column = Math.Min(Terrain.Cells, (int)right), row = Math.Min(Terrain.Cells, (int)down);
                right -= column;
                down -= row;
                return (Height(column, row) * (1 - right) + Height(column + 1, row) * right) * (1 - down) + (Height(column, row + 1) * (1 - right) + Height(column + 1, row + 1) * right) * down;
            }

            // the height that is next to a pixel, the same in both directions
            public int PointAt(int pixel, int pixels) => Math.Min(Terrain.Cells, (int)((pixel + 0.5f) * ((float)Terrain.Cells / pixels) + 0.5f));

            // how much the ground rises to the right and to the front, in meters for each meter
            public (float Right, float Front) RiseAt(int column, int row)
            {
                float cell = (float)Area.Width / Terrain.Cells;
                return ((Height(column + 1, row, column, row) - Height(column - 1, row, column, row)) / (2 * cell), (Height(column, row + 1, column, row) - Height(column, row - 1, column, row)) / (2 * cell));
            }

            private float Height(int x, int z) => heights[(z + Terrain.border) * Terrain.side + x + Terrain.border] * Terrain.highest / ushort.MaxValue;

            // next to a hole the ground goes on evenly
            private float Height(int x, int z, int nearX, int nearZ)
            {
                float height = Height(x, z);
                return height == 0 ? Height(nearX, nearZ) : height;
            }
        }

        // a square of the ground. Four smaller ones with more detail can take its place
        private class Tile
        {
            public int Level;
            public int X;
            public int Z;
            public Rect Area;
            public ushort[] Heights;
            public readonly List<Tile> Parts = new List<Tile>();
        }

        // where the heights of a tile are, further in they are together with those of the three beside it
        private class Source
        {
            public Guid Own;
            public Guid OfParts;
        }

        // the order in which the four parts of a tile come
        private static readonly int[] PartX = { 0, 1, 1, 0 }, PartZ = { 0, 0, 1, 1 };

        // further out than this some mountains would stand before the castle in a tilted view
        private const double Near = 1000;

        // heights along one side of a tile, and the bytes for all of them
        private int side;
        private int size;

        // the heights overlap with those of the tiles around by this many
        private int border;

        // how many meters the highest number is
        private float highest;

        private readonly List<Tile> tiles = new List<Tile>();

        private readonly Dictionary<Tuple<int, int, int>, Source> sources = new Dictionary<Tuple<int, int, int>, Source>();

        // the tiles that have their heights in a chunk
        private readonly HashSet<Tuple<int, int, int>> stored = new HashSet<Tuple<int, int, int>>();

        // tiles next to each other need the same ones, so they stay until Forget
        private readonly ConcurrentDictionary<Guid, byte[]> chunks = new ConcurrentDictionary<Guid, byte[]>();
        private TerrainCover cover;

        public IReadOnlyList<MapItem> Items { get; private set; }

        // those around the castle
        public IReadOnlyList<MapItem> NearItems { get; private set; }

        private int Cells => side - 1 - 2 * border;

        // null when the level has none. The most detail goes where the level is built
        public static Terrain Read(Level level, Rect built)
        {
            ResAssetEntry file = App.AssetManager.EnumerateRes((uint)ResourceType.TerrainStreamingTree).FirstOrDefault(r => level.IsInside(r.Name));
            if (file == null)
                return null;

            Terrain terrain = new Terrain();
            Tile root;
            using (NativeReader reader = new NativeReader(App.AssetManager.GetRes(file)))
            {
                reader.Position = 26;
                // the heights are the first of a few grids, the others say what lies and grows on the ground
                if (reader.ReadByte() != 0)
                    throw new InvalidDataException("no heights in " + file.Name);
                long end = reader.ReadUInt() + reader.Position;
                root = terrain.ReadHeights(reader);
                if (reader.Position != end)
                    throw new InvalidDataException("the heights in " + file.Name + " are built in another way");
                reader.Position = end;
                for (byte kind = reader.ReadByte(); kind != 0xFF; kind = reader.ReadByte())
                {
                    end = reader.ReadUInt() + reader.Position;
                    if (kind == 1)
                        terrain.ReadCover(reader, file.Name);
                    reader.Position = end;
                }
                terrain.ReadSources(reader, 0, 0, 0);
            }

            terrain.Pick(root, built);
            Parallel.ForEach(terrain.tiles, new ParallelOptions { MaxDegreeOfParallelism = 4 }, t => t.Heights = terrain.ReadTile(t));
            var items = terrain.tiles.AsParallel().AsOrdered().Select(t => new { Item = terrain.Build(t, built), Far = Away(t.Area, built) }).Where(i => i.Item != null).ToList();
            terrain.Items = items.Select(i => i.Item).ToList();
            terrain.NearItems = items.Where(i => i.Far < Near).Select(i => i.Item).ToList();
            terrain.Forget();
            return terrain;
        }

        public void Forget() => chunks.Clear();

        private void ReadCover(NativeReader reader, string name)
        {
            try
            {
                cover = new TerrainCover(reader, CoverAt);
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Scenery Editor: the ground stays without textures, {0} can't be read: {1}", name, e.Message);
            }
        }

        private Tile ReadHeights(NativeReader reader)
        {
            side = reader.ReadInt();
            reader.Position += 12;
            highest = reader.ReadFloat();
            reader.Position += 13;
            int lowHighDepth = reader.ReadInt(), coverDepth = reader.ReadInt(), extra = reader.ReadInt();
            reader.Position += 28;
            border = reader.ReadInt();
            // the lowest and highest of parts of the tile, and what it hides
            int lowHigh = 2 * Enumerable.Range(0, lowHighDepth).Sum(i => 2 * (1 << i) * (1 << i)), cover = 2 * Enumerable.Range(0, coverDepth).Sum(i => ((1 << i) + 1) * ((1 << i) + 1));
            size = 2 * side * side + lowHigh + cover + extra * extra;
            return ReadHeights(reader, 0, 0, 0, lowHigh);
        }

        private Tile ReadHeights(NativeReader reader, int level, int x, int z, int lowHigh)
        {
            Tile tile = new Tile { Level = level, X = x, Z = z };
            float left = reader.ReadFloat();
            reader.ReadFloat();
            float back = reader.ReadFloat(), right = reader.ReadFloat();
            reader.ReadFloat();
            tile.Area = new Rect(new Point(left, back), new Point(right, reader.ReadFloat()));
            if (reader.ReadBoolean())
                return null;
            bool hasLowHigh = reader.ReadBoolean(), hasHeights = reader.ReadBoolean();
            reader.ReadBoolean();
            bool isInside = reader.ReadBoolean();
            if (hasLowHigh)
                reader.Position += lowHigh;
            if (hasHeights && isInside)
                tile.Heights = HeightsAt(reader.ReadBytes(size), 0);
            else if (hasHeights)
                stored.Add(Tuple.Create(level, x, z));
            if (reader.ReadBoolean())
            {
                for (int i = 0; i < 4; i++)
                {
                    if (ReadHeights(reader, level + 1, PartX[i] + 2 * x, PartZ[i] + 2 * z, lowHigh) is Tile part)
                        tile.Parts.Add(part);
                }
            }
            return hasHeights ? tile : null;
        }

        private void ReadSources(NativeReader reader, int level, int x, int z)
        {
            Source source = sources[Tuple.Create(level, x, z)] = new Source();
            reader.ReadUInt();
            source.Own = reader.ReadGuid();
            if (reader.ReadBoolean())
            {
                reader.ReadUInt();
                source.OfParts = reader.ReadGuid();
            }
            reader.ReadBoolean();
            if (!reader.ReadBoolean())
                return;
            for (int i = 0; i < 4; i++)
                ReadSources(reader, level + 1, PartX[i] + 2 * x, PartZ[i] + 2 * z);
        }

        private ushort[] HeightsAt(byte[] data, int start)
        {
            ushort[] heights = new ushort[side * side];
            Buffer.BlockCopy(data, start, heights, 0, heights.Length * 2);
            return heights;
        }

        private ushort[] ReadTile(Tile tile)
        {
            if (tile.Heights != null)
                return tile.Heights;
            try
            {
                var found = DataOf(tile.Level, tile.X, tile.Z, HeightsOf);
                return found == null ? null : HeightsAt(found.Value.Data, found.Value.Start);
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Scenery Editor: a part of the ground is missing on the map: {0}", e.Message);
                return null;
            }
        }

        // the bytes that a tile's heights take in a chunk
        private int HeightsOf(int level, int x, int z) => stored.Contains(Tuple.Create(level, x, z)) ? size : 0;

        // the layers come after all the heights
        private (byte[] Data, int Start)? CoverAt(int level, int x, int z, Func<int, int, int, int> sizeOf)
        {
            var found = DataOf(level, x, z, sizeOf);
            if (found == null)
                return null;
            bool isAlone = sources.ContainsKey(Tuple.Create(level, x, z));
            return (found.Value.Data, found.Value.Start + (isAlone ? HeightsOf(level, x, z) : Enumerable.Range(0, 4).Sum(i => HeightsOf(level, PartX[i] + x / 2 * 2, PartZ[i] + z / 2 * 2))));
        }

        // the chunk that a tile is in, and where it starts there among those beside it
        private (byte[] Data, int Start)? DataOf(int level, int x, int z, Func<int, int, int, int> sizeOf)
        {
            int start = 0;
            Guid id = Guid.Empty;
            if (sources.TryGetValue(Tuple.Create(level, x, z), out Source source))
                id = source.Own;
            else if (sources.TryGetValue(Tuple.Create(level - 1, x / 2, z / 2), out source))
            {
                id = source.OfParts;
                // the last part comes first
                for (int i = 3; PartX[i] != x % 2 || PartZ[i] != z % 2; i--)
                    start += sizeOf(level, PartX[i] + x / 2 * 2, PartZ[i] + z / 2 * 2);
            }
            if (chunks.TryGetValue(id, out byte[] data))
                return (data, start);
            ChunkAssetEntry chunk = App.AssetManager.GetChunkEntry(id);
            if (chunk == null)
                return null;
            chunks[id] = data = PackedFile.ReadAll(chunk);
            return (data, start);
        }

        private static double Away(Rect area, Rect from)
        {
            double x = Math.Max(0, Math.Max(area.Left - from.Right, from.Left - area.Right)), z = Math.Max(0, Math.Max(area.Top - from.Bottom, from.Top - area.Bottom));
            return Math.Sqrt(x * x + z * z);
        }

        private double CellOf(Tile tile) => tile.Area.Width / Cells;

        private void Pick(Tile tile, Rect built)
        {
            double away = Away(tile.Area, built), wanted = away < 100 ? 1 : away < 400 ? 2 : away / 200;
            if (tile.Parts.Count == 4 && CellOf(tile) > wanted)
                tile.Parts.ForEach(p => Pick(p, built));
            else
                tiles.Add(tile);
        }

        #region -- Triangles --

        // triangles that get smaller only where the ground isn't even, each is cut in half until it fits
        private MapItem Build(Tile tile, Rect built)
        {
            if (tile.Heights == null)
                return null;
            int cells = Cells, points = cells + 1;
            float cell = (float)CellOf(tile), low = float.MaxValue;
            float[] heights = new float[points * points];
            for (int i = 0; i < heights.Length; i++)
            {
                heights[i] = tile.Heights[(i / points + border) * side + i % points + border] * highest / ushort.MaxValue;
                if (heights[i] > 0)
                    low = Math.Min(low, heights[i]);
            }
            if (low == float.MaxValue)
                return null;

            float[] errors = ErrorsOf(heights, points);
            float most = (float)Math.Max(0.1 * cell, Away(tile.Area, built) / 400);
            List<float> corners = new List<float>();
            void Add(int x, int z, float down = 0)
            {
                corners.Add(x * cell);
                corners.Add(heights[z * points + x] - low - down);
                corners.Add(z * cell);
            }
            // tiles don't fit together exactly, so at the edges there is a bit of ground below
            void AddEdge(int ax, int az, int bx, int bz)
            {
                if (!(ax == bx && (ax == 0 || ax == cells) || az == bz && (az == 0 || az == cells)))
                    return;
                Add(ax, az);
                Add(bx, bz);
                Add(ax, az, 3 * cell);
                Add(bx, bz);
                Add(bx, bz, 3 * cell);
                Add(ax, az, 3 * cell);
            }
            void Cut(int ax, int az, int bx, int bz, int cx, int cz)
            {
                int x = (ax + bx) / 2, z = (az + bz) / 2;
                if (Math.Abs(ax - cx) + Math.Abs(az - cz) > 1 && errors[z * points + x] > most)
                {
                    Cut(cx, cz, ax, az, x, z);
                    Cut(bx, bz, cx, cz, x, z);
                    return;
                }
                // the castle's cellars and stairs go through holes, there the height is 0
                if (heights[az * points + ax] == 0 || heights[bz * points + bx] == 0 || heights[cz * points + cx] == 0)
                    return;
                Add(ax, az);
                Add(bx, bz);
                Add(cx, cz);
                AddEdge(ax, az, bx, bz);
                AddEdge(bx, bz, cx, cz);
                AddEdge(cx, cz, ax, az);
            }
            Cut(0, 0, cells, cells, cells, 0);
            Cut(cells, cells, 0, 0, 0, cells);
            if (corners.Count == 0)
                return null;

            ModelShape shape = new ModelShape(corners.ToArray());
            Matrix3D place = Matrix3D.Identity;
            place.Translate(new Vector3D(tile.Area.X, low, tile.Area.Y));
            return new MapItem("Ground", Guid.Empty, null, place, shape.Box(), shape) { Ground = new Square(this, tile.Area, tile.Heights) };
        }

        // how far off the ground would be with each point left out, and all the smaller triangles that need it
        private static float[] ErrorsOf(float[] heights, int points)
        {
            int cells = points - 1, all = cells * cells * 2 - 2, parents = all - cells * cells;
            float[] errors = new float[points * points];
            for (int i = all - 1; i >= 0; i--)
            {
                int id = i + 2, ax = 0, az = 0, bx = 0, bz = 0, cx = 0, cz = 0;
                if ((id & 1) != 0)
                    bx = bz = cx = cells;
                else
                    ax = az = cz = cells;
                while ((id >>= 1) > 1)
                {
                    int x = (ax + bx) / 2, z = (az + bz) / 2;
                    if ((id & 1) != 0)
                    {
                        bx = ax;
                        bz = az;
                        ax = cx;
                        az = cz;
                    }
                    else
                    {
                        ax = bx;
                        az = bz;
                        bx = cx;
                        bz = cz;
                    }
                    cx = x;
                    cz = z;
                }
                int middle = (az + bz) / 2 * points + (ax + bx) / 2;
                float error = Math.Max(errors[middle], Math.Abs((heights[az * points + ax] + heights[bz * points + bx]) / 2 - heights[middle]));
                if (i < parents)
                    error = Math.Max(error, Math.Max(errors[(az + cz) / 2 * points + (ax + cx) / 2], errors[(bz + cz) / 2 * points + (bx + cx) / 2]));
                errors[middle] = error;
            }
            return errors;
        }

        #endregion

        // NaN in a hole and outside
        public double HeightAt(double x, double z)
        {
            Tile tile = tiles.Find(t => t.Heights != null && x >= t.Area.Left && x < t.Area.Right && z >= t.Area.Top && z < t.Area.Bottom);
            if (tile == null)
                return double.NaN;
            double cell = CellOf(tile), right = (x - tile.Area.X) / cell, down = (z - tile.Area.Y) / cell;
            int column = (int)right, row = (int)down, at = (row + border) * side + column + border;
            right -= column;
            down -= row;
            ushort a = tile.Heights[at], b = tile.Heights[at + 1], c = tile.Heights[at + side], d = tile.Heights[at + side + 1];
            if (a == 0 || b == 0 || c == 0 || d == 0)
                return double.NaN;
            return ((a + (b - a) * right) * (1 - down) + (c + (d - c) * right) * down) * highest / ushort.MaxValue;
        }
    }
}
