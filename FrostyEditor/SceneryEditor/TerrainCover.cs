using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using FrostySdk.IO;

namespace FrostyEditor.Scenery
{
    // what lies where on the ground. For each layer, like snow or grass, there is a grid that says how much of it there is
    public class TerrainCover
    {
        // a square of the level with its grids. Four smaller ones have more detail
        private class Tile
        {
            public int Level, X, Z;
            public Rect Area;
            public readonly List<Grid> Grids = new List<Grid>();

            // how many of the grids are in the data, the full ones aren't
            public int Stored;
            public byte[] Data;
            public readonly List<Tile> Parts = new List<Tile>();
        }

        private struct Grid
        {
            public int Layer;
            public Rect Area;

            // the place in the data, -1 when the layer is everywhere in it
            public int Place;
        }

        // a grid that lies in a square, and where its data is
        private struct Found
        {
            public Grid Grid;
            public byte[] Data;
            public int Start;
        }

        // the order in which the four parts of a tile come
        private static readonly int[] PartX = { 0, 1, 1, 0 }, PartZ = { 0, 0, 1, 1 };

        // pixels along one side of a grid, the outer ones are the same as those of the grid beside it
        private readonly int side;
        private readonly Tile root;

        // the data of a tile, and where its grids start there
        private readonly Func<int, int, int, Func<int, int, int, int>, (byte[] Data, int Start)?> find;

        public int Layers { get; private set; }

        public TerrainCover(NativeReader reader, Func<int, int, int, Func<int, int, int, int>, (byte[] Data, int Start)?> find)
        {
            this.find = find;
            side = reader.ReadInt();
            reader.Position += 20;
            float left = reader.ReadFloat(), back = reader.ReadFloat(), right = reader.ReadFloat(), front = reader.ReadFloat();
            reader.Position += 12;
            root = Read(reader, 0, 0, 0, new Rect(new Point(left, back), new Point(right, front)));
        }

        private Tile Read(NativeReader reader, int level, int x, int z, Rect area)
        {
            Tile tile = new Tile { Level = level, X = x, Z = z, Area = area };
            bool isEmpty = reader.ReadBoolean();
            int count = reader.ReadUShort();
            tile.Stored = reader.ReadUShort();
            reader.ReadUShort();
            if (isEmpty || count == 0)
                return tile;
            int stored = 0;
            for (int i = 0; i < count; i++)
            {
                Grid grid = new Grid { Layer = reader.ReadByte() };
                float left = reader.ReadFloat(), back = reader.ReadFloat(), right = reader.ReadFloat();
                grid.Area = new Rect(new Point(left, back), new Point(right, reader.ReadFloat()));
                reader.ReadByte();
                grid.Place = reader.ReadBoolean() ? -1 : stored++;
                int more = reader.ReadUShort();
                reader.Position += more;
                tile.Grids.Add(grid);
                Layers = Math.Max(Layers, grid.Layer + 1);
            }
            if (stored > tile.Stored)
                throw new InvalidDataException("the layers of the ground are built in another way");
            if (reader.ReadBoolean())
                tile.Data = reader.ReadBytes(tile.Stored * side * side);
            if (reader.ReadBoolean())
            {
                for (int i = 0; i < 4; i++)
                    tile.Parts.Add(Read(reader, level + 1, PartX[i] + 2 * x, PartZ[i] + 2 * z, new Rect(area.X + area.Width / 2 * PartX[i], area.Y + area.Height / 2 * PartZ[i], area.Width / 2, area.Height / 2)));
            }
            return tile;
        }

        // how much of each layer there is in a square, null for those that aren't there at all. The result is made of the spare arrays, one for each layer
        public byte[][] Paint(Rect area, int pixels, byte[][] spare)
        {
            List<Found> grids = new List<Found>();
            FindGrids(root, area, pixels, grids);
            // the last one that is as big as the square hides all before it
            byte[][] layers = new byte[Layers][];
            int[] first = new int[Layers], columns = new int[pixels];
            float[] parts = new float[pixels];
            for (int i = 0; i < grids.Count; i++)
            {
                if (grids[i].Grid.Area.Contains(area))
                    first[grids[i].Grid.Layer] = i;
            }
            for (int i = 0; i < grids.Count; i++)
            {
                int layer = grids[i].Grid.Layer;
                if (i < first[layer])
                    continue;
                if (layers[layer] == null)
                {
                    layers[layer] = spare[layer] = spare[layer] ?? new byte[pixels * pixels];
                    Array.Clear(layers[layer], 0, layers[layer].Length);
                }
                Paint(grids[i], area, pixels, layers[layer], columns, parts);
            }
            return layers;
        }

        // the bigger ones come first
        private void FindGrids(Tile tile, Rect area, int pixels, List<Found> grids)
        {
            if (!Overlaps(tile.Area, area))
                return;
            byte[] data = tile.Data;
            int start = 0;
            foreach (Grid grid in tile.Grids.Where(g => Overlaps(g.Area, area)))
            {
                if (grid.Place >= 0 && data == null)
                {
                    var found = find(tile.Level, tile.X, tile.Z, (l, x, z) => StoredIn(l, x, z) * side * side);
                    // what the bigger tile says has to do then
                    if (found == null || found.Value.Start + tile.Stored * side * side > found.Value.Data.Length)
                        break;
                    (data, start) = found.Value;
                }
                grids.Add(new Found { Grid = grid, Data = data, Start = start });
            }
            // more detail wouldn't show
            if (tile.Area.Width / 2 / (side - 2) > area.Width / pixels * 1.01)
                tile.Parts.ForEach(p => FindGrids(p, area, pixels, grids));
        }

        private void Paint(Found found, Rect area, int pixels, byte[] layer, int[] columns, float[] parts)
        {
            Grid grid = found.Grid;
            byte[] data = found.Data;
            double pixel = area.Width / pixels, step = (side - 2) / grid.Area.Width;
            int left = Math.Max(0, (int)Math.Ceiling((grid.Area.Left - area.Left) / pixel - 0.5)), right = Math.Min(pixels, (int)Math.Ceiling((grid.Area.Right - area.Left) / pixel - 0.5));
            int back = Math.Max(0, (int)Math.Ceiling((grid.Area.Top - area.Top) / pixel - 0.5)), front = Math.Min(pixels, (int)Math.Ceiling((grid.Area.Bottom - area.Top) / pixel - 0.5));
            for (int x = left; x < right; x++)
            {
                double across = (area.Left + (x + 0.5) * pixel - grid.Area.Left) * step + 0.5;
                columns[x] = Math.Min(side - 2, (int)across);
                parts[x] = (float)(across - columns[x]);
            }
            for (int z = back; z < front; z++)
            {
                if (grid.Place < 0)
                {
                    for (int x = left; x < right; x++)
                        layer[z * pixels + x] = byte.MaxValue;
                    continue;
                }
                // the pixels at the edge belong to the neighbors, so it can always be mixed from four
                double down = (area.Top + (z + 0.5) * pixel - grid.Area.Top) * step + 0.5;
                int row = Math.Min(side - 2, (int)down), at = found.Start + side * (grid.Place * side + row);
                float much = (float)(down - row);
                for (int x = left; x < right; x++)
                {
                    int i = at + columns[x];
                    byte a = data[i], b = data[i + 1], c = data[i + side], d = data[i + side + 1];
                    float part = parts[x];
                    layer[z * pixels + x] = a == b && a == c && a == d ? a : (byte)((a * (1 - part) + b * part) * (1 - much) + (c * (1 - part) + d * part) * much + 0.5f);
                }
            }
        }

        private int StoredIn(int level, int x, int z)
        {
            Tile tile = root;
            while (tile != null && tile.Level < level)
            {
                int down = level - tile.Level - 1;
                tile = tile.Parts.Find(p => p.X == x >> down && p.Z == z >> down);
            }
            return tile?.Stored ?? 0;
        }

        private static bool Overlaps(Rect one, Rect other) => one.Left < other.Right && other.Left < one.Right && one.Top < other.Bottom && other.Top < one.Bottom;
    }
}
