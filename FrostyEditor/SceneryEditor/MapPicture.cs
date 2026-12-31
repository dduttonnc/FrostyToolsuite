using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using Frosty.Core;

namespace FrostyEditor.Scenery
{
    // which part of the level the map shows. Everything keeps its size, however far away it is, unless there is an eye
    public struct MapView
    {
        // the middle of the map, a spot on this height
        public Point Center;
        public double Height;
        public double Scale;
        public double Angle;

        // 0 looks straight down
        public double Tilt;
        public Size Size;

        // how far the eye is from the middle, in the units of the window. 0 is no perspective
        public double Eye;

        // things nearer to the eye than this part of the way to the middle are left out, 15 cm
        public double Front => Eye == 0 ? 0.02 : 0.15 * Scale / Eye;

        private const double Farthest = 5000;

        // for RiseOver, below this a height is seen almost from the side
        public const double NearlyLevel = 0.35;

        public double TiltSin => Math.Sin(Tilt * Math.PI / 180);
        public double TiltCos => Math.Cos(Tilt * Math.PI / 180);

        private Point Middle => new Point(Size.Width / 2, Size.Height / 2);

        public static Vector Turn(Vector v, double degrees)
        {
            double sin = Math.Sin(degrees * Math.PI / 180), cos = Math.Cos(degrees * Math.PI / 180);
            return new Vector(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
        }

        public Point ToScreen(double x, double y, double z)
        {
            Vector v = Turn(new Point(x, z) - Center, Angle);
            return Middle + new Vector(v.X, v.Y * TiltCos - (y - Height) * TiltSin) * (Scale / Math.Max(Front, DepthOf(x, y, z)));
        }

        public Point ToScreen(Point3D spot) => ToScreen(spot.X, spot.Y, spot.Z);

        // how far from the eye, 1 is as far as the middle
        public double DepthOf(double x, double y, double z)
        {
            return Eye == 0 ? 1 : DepthAt(Turn(new Point(x, z) - Center, Angle).Y * TiltSin + (y - Height) * TiltCos);
        }

        public double DepthOf(Point3D spot) => DepthOf(spot.X, spot.Y, spot.Z);

        private double DepthAt(double near) => Eye == 0 ? 1 : 1 - near * Scale / Eye;

        // how many meters the eye is from the middle
        public double EyeAway => Eye / Scale;

        public Point3D EyeSpot => SpotOf(Middle, EyeAway);

        // the eye goes along with it
        public MapView MovedBy(Vector3D by)
        {
            MapView moved = this;
            moved.Center += new Vector(by.X, by.Z);
            moved.Height += by.Y;
            return moved;
        }

        // looks the same, but the middle that everything is measured from is nearer or further away
        public MapView WithMiddleAt(double meters)
        {
            MapView other = this;
            other.Scale = Eye / Math.Max(0.3, Math.Min(2000, meters));
            return other.MovedBy(EyeSpot - other.EyeSpot);
        }

        // turned around the eye, or around something at that spot of the window as far away as the middle
        public MapView TurnedTo(double angle, double tilt, Point? around)
        {
            MapView turned = this;
            turned.Angle = angle;
            turned.Tilt = tilt;
            return turned.MovedBy(around != null ? SpotOf(around.Value, 0) - turned.SpotOf(around.Value, 0) : EyeSpot - turned.EyeSpot);
        }

        // for a spot on the height of the view
        public Point ToScreen(Point level) => ToScreen(level.X, Height, level.Y);

        public Point ToLevel(Point screen) => ToLevel(screen, Height);

        // how far something on a height goes when the mouse pulls it. With an eye it stays before the horizon
        public Vector WayBetween(Point from, Point to, double y, double depth, bool isAboveEye = false)
        {
            if (Eye == 0)
                return ToLevel(to, y) - ToLevel(from, y);
            double rise = RiseOver(y);
            if (rise < NearlyLevel)
            {
                // seen from the side the spot under the mouse goes very far with every pixel, so up is just further away
                Vector way = (to - from) / Scale * depth;
                return Turn(new Vector(way.X, way.Y * (isAboveEye ? -2 : 2)), -Angle);
            }
            Point start = Before(from, rise, 4);
            to += start - from;
            from = start;
            return ToLevel(Before(to, rise, 2 * DepthAt(NearOf(from, y))), y) - ToLevel(from, y);
        }

        // how high the eye is over a height, 1 is as far as the middle
        public double RiseOver(double y) => Eye == 0 ? 1 : TiltCos - (y - Height) * Scale / Eye;

        // further down where it would be too far away
        private Point Before(Point screen, double rise, double depth)
        {
            double down = TiltSin < 0.001 ? double.MinValue : (rise / depth - TiltCos) / TiltSin * Eye;
            return new Point(screen.X, Math.Max(screen.Y, Middle.Y + down));
        }

        // the spot on a height that is seen there
        public Point ToLevel(Point screen, double y)
        {
            Point3D spot = SpotOf(screen, NearOf(screen, y));
            return new Point(spot.X, spot.Z);
        }

        // whether one can see that height there, with an eye the horizon is in the way
        public bool Reaches(Point screen, double y)
        {
            double near = NearOf(screen, y);
            return DepthAt(near) > 0 && DepthAt(near) < Math.Max(8, 100 / EyeAway);
        }

        private double NearOf(Point screen, double y)
        {
            double down = (screen.Y - Middle.Y) / Scale, slope = TiltCos;
            if (Eye == 0)
                return (y - Height + down * TiltSin) / slope;
            slope += down * TiltSin * Scale / Eye;
            return slope > 0.0001 ? Math.Max(-Farthest, (y - Height + down * TiltSin) / slope) : -Farthest;
        }

        // how near something is to the eye, the height when looking straight down
        public Point3D SpotOf(Point screen, double near)
        {
            Vector v = (screen - Middle) / Scale * DepthAt(near);
            Point spot = Center + Turn(new Vector(v.X, v.Y * TiltCos + near * TiltSin), -Angle);
            return new Point3D(spot.X, near * TiltCos - v.Y * TiltSin + Height, spot.Y);
        }

        public Rect Around(Rect3D box)
        {
            Rect area = Rect.Empty;
            for (int c = 0; c < 8; c++)
            {
                double x = box.X + ((c & 1) != 0 ? box.SizeX : 0), y = box.Y + ((c & 2) != 0 ? box.SizeY : 0), z = box.Z + ((c & 4) != 0 ? box.SizeZ : 0);
                // around the eye it can be anywhere
                if (DepthOf(x, y, z) < Front)
                    return new Rect(Size);
                area.Union(ToScreen(x, y, z));
            }
            return area;
        }
    }

    public enum MapPaint
    {
        Ground,
        Floor,
        Thing,
        Plant,
        Wall,
        // added in another room or as a part of the room itself, nothing to pick
        New,
        Added,
        Current
    }

    // the models of the room from above, cut off a bit over the head of the player
    public class MapPicture
    {
        // what is seen where nothing stands
        public static readonly Color Ground = Color.FromRgb(0x4A, 0x43, 0x39);

        private static readonly Color[] Fills = { Ground, Color.FromRgb(0x4C, 0x55, 0x68), Color.FromRgb(0xC4, 0xB5, 0x8E), Color.FromRgb(0x72, 0xAC, 0x90), Color.FromRgb(0x98, 0xA2, 0xB4), Color.FromRgb(0xF2, 0xA0, 0x3D), Color.FromRgb(0xF2, 0xA0, 0x3D), Color.FromRgb(0xFF, 0x4D, 0x6D) };
        private static readonly Color[] Lines = { Ground, Color.FromRgb(0x2E, 0x34, 0x40), Color.FromRgb(0x3A, 0x33, 0x22), Color.FromRgb(0x20, 0x33, 0x2A), Color.FromRgb(0xD5, 0xDC, 0xE8), Color.FromRgb(0xFF, 0xE0, 0xB0), Color.FromRgb(0xFF, 0xE0, 0xB0), Color.FromRgb(0xFF, 0xFF, 0xFF) };

        public MapView View { get; }

        // milliseconds it took to find what is in it
        public double Culling { get; set; }

        // pixels of the image per unit of the window
        public double Pixels { get; }

        // null when it was called off, or when it is still on the card
        public ImageSource Image { get; private set; }

        // the size of the image in pixels
        public int Width { get; }
        public int Height { get; }

        // of a picture from the graphics card
        public MapCard.Page Page { get; }

        // the card is gone, and what is seen where went with it
        public bool IsLost { get; private set; }

        // the last pixel read from the card
        private int lastX = -1, lastY, lastItem, lastAdded;
        private float lastNear;

        private readonly List<MapItem> items;
        private readonly MapPaint[] paints;
        private readonly bool[] isDim;
        private readonly double cut;
        // the thing that isn't cut off, -1 without one
        private readonly int whole;
        private readonly double lowest;
        private readonly double floor;
        private readonly double sin;
        private readonly double cos;

        // a pixel of the image is a square of these
        private readonly int samples;
        private readonly double perDip;
        private readonly int width;

        // for every pixel of the image the number of the item in it plus one
        private readonly int[] seen;
        private readonly int[] seenAdded;

        // how near it is, in meters
        private readonly float[] near;

        private struct Placed
        {
            public float[] Corners;

            // its first and last row
            public float High;
            public float Low;
        }

        // a few rows of the picture, so that all of them never take memory at once
        private class Band
        {
            public int First;
            public int End;
            public readonly float[] Top;
            public readonly byte[] Light;
            public readonly int[] Seen;
            public readonly int[] CutLine;
            public readonly float[] TopAdded;
            public readonly int[] SeenAdded;

            public Band(int size)
            {
                Top = new float[size];
                Light = new byte[size];
                Seen = new int[size];
                CutLine = new int[size];
                TopAdded = new float[size];
                SeenAdded = new int[size];
            }
        }

        public MapPicture(MapView view, double pixels, int samples, double floor, double cut, double lowest, List<MapItem> items, MapPaint[] paints, bool[] isDim, MapCard card, Func<bool> isOld, int groundSide = 0, MapItem whole = null)
        {
            if (card != null && !MapCard.HasRoomFor(view.Size.Width * pixels * samples, view.Size.Height * pixels * samples))
                samples = 1;
            View = view;
            Pixels = pixels;
            this.samples = samples;
            this.items = items;
            this.paints = paints;
            this.isDim = isDim;
            this.floor = floor;
            this.cut = cut;
            this.lowest = lowest;
            this.whole = items.IndexOf(whole);
            sin = view.TiltSin;
            cos = view.TiltCos;
            perDip = pixels * samples;
            int imageWidth = Math.Max(1, (int)Math.Ceiling(view.Size.Width * pixels)), imageHeight = Math.Max(1, (int)Math.Ceiling(view.Size.Height * pixels));
            Width = imageWidth;
            Height = imageHeight;
            width = imageWidth * samples;
            if (card != null)
            {
                Page = card.Draw(view, pixels, samples, floor, cut, lowest, items, this.paints, this.isDim, Ground, Fills, Lines, groundSide, this.whole);
                try
                {
                    if (!card.CanShow)
                    {
                        Stopwatch watch = Stopwatch.StartNew();
                        CopyFromCard();
                        Page.Copying = watch.Elapsed.TotalMilliseconds;
                    }
                }
                catch
                {
                    Page.Free();
                    throw;
                }
                return;
            }
            seen = new int[imageWidth * imageHeight];
            seenAdded = new int[imageWidth * imageHeight];
            near = new float[imageWidth * imageHeight];
            int[] colors = new int[imageWidth * imageHeight];

            Placed[] things = new Placed[items.Count];
            Parallel.For(0, items.Count, i => things[i] = Place(items[i]));
            int bands = Math.Min(imageHeight, 32);
            int bandSize = ((imageHeight / bands + 1) * samples + ShadowLength + 2) * width;
            Parallel.For(0, bands, () => new Band(bandSize), (b, state, band) =>
            {
                if (isOld())
                    return band;
                int from = imageHeight * b / bands, to = imageHeight * (b + 1) / bands;
                Draw(band, things, from * samples - ShadowLength - 1, to * samples + 1);
                for (int y = from; y < to; y++)
                {
                    for (int x = 0; x < imageWidth; x++)
                    {
                        int middle = ((y * samples + samples / 2) - band.First) * width + x * samples + samples / 2;
                        colors[y * imageWidth + x] = Mix(band, x * samples, y * samples);
                        int line = band.CutLine[middle];
                        seen[y * imageWidth + x] = line != 0 ? line : band.Seen[middle];
                        near[y * imageWidth + x] = (float)(band.Top[middle] / (view.Scale * perDip));
                        seenAdded[y * imageWidth + x] = line != 0 && paints[line - 1] >= MapPaint.Added ? line : band.SeenAdded[middle];
                    }
                }
                return band;
            }, band => { });
            if (isOld())
                return;
            Image = ImageOf(colors, imageWidth, imageHeight);
        }

        // the slow way, through normal memory
        private void CopyFromCard() => Image = ImageOf(Page.Card.ReadColors(Page), Width, Height);

        // only for the thread of the window, which the frame belongs to. Without an image after it the card is gone
        public void ShowIn(CardFrame frame)
        {
            if (Image != null || Page == null)
                return;
            if (frame.Show(Page))
            {
                Image = frame.Image;
                return;
            }
            try
            {
                CopyFromCard();
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Scenery Editor: the graphics card stopped working: {0}", e.Message);
            }
        }

        private static BitmapSource ImageOf(int[] colors, int width, int height)
        {
            BitmapSource image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, colors, width * 4);
            image.Freeze();
            return image;
        }

        private int ShadowLength => Math.Max(1, (int)(0.05 * View.Scale * perDip));

        // what is seen at a spot of the image, added pieces also when something is over them
        public MapItem ItemAt(Point screen, bool isAdded)
        {
            Read(screen, out int item, out int itemAdded, out _);
            if (isAdded)
                item = itemAdded;
            return item != 0 ? items[item - 1] : null;
        }

        // the spot of what is seen there, null where nothing is
        public Point3D? SpotAt(Point screen)
        {
            Read(screen, out int item, out _, out float nearest);
            return item == 0 || nearest < -1e6 ? (Point3D?)null : View.SpotOf(screen, nearest);
        }

        private void Read(Point screen, out int item, out int itemAdded, out float nearest)
        {
            item = itemAdded = 0;
            nearest = float.MinValue;
            int x = (int)Math.Floor(screen.X * Pixels), y = (int)Math.Floor(screen.Y * Pixels);
            if (x < 0 || y < 0 || x >= Width || y >= Height)
                return;
            if (Page != null)
            {
                if (x != lastX || y != lastY)
                {
                    IsLost = !Page.Card.Read(Page, x, y, out lastItem, out lastAdded, out lastNear);
                    lastX = x;
                    lastY = y;
                }
                item = lastItem;
                itemAdded = lastAdded;
                nearest = lastNear;
                return;
            }
            item = seen[y * Width + x];
            itemAdded = seenAdded[y * Width + x];
            nearest = near[y * Width + x];
        }

        #region -- Triangles --

        private void Draw(Band band, Placed[] things, int first, int end)
        {
            band.First = first;
            band.End = end;
            int size = (end - first) * width;
            for (int i = 0; i < size; i++)
                band.Top[i] = band.TopAdded[i] = float.MinValue;
            Array.Clear(band.Seen, 0, size);
            Array.Clear(band.SeenAdded, 0, size);
            Array.Clear(band.CutLine, 0, size);
            for (int i = 0; i < things.Length; i++)
            {
                if (things[i].Low >= first - 2 && things[i].High <= end + 2)
                    Fill(band, i, things[i].Corners);
            }
        }

        // the corners in pixels, with how near they are in pixels too
        private Placed Place(MapItem item)
        {
            double pixelSize = Math.Max(item.Bounds.SizeX, item.Bounds.SizeZ) * View.Scale * Pixels;
            float[] from = pixelSize < 5 ? item.Shape.Rough : item.Shape.Corners;
            float[] to = new float[from.Length];
            float high = float.MaxValue, low = float.MinValue;
            Matrix3D m = item.Place;
            double scale = View.Scale * perDip;
            Vector right = MapView.Turn(new Vector(scale, 0), View.Angle), down = MapView.Turn(new Vector(0, scale), View.Angle);
            for (int i = 0; i < from.Length; i += 3)
            {
                double x = from[i], y = from[i + 1], z = from[i + 2];
                double levelX = x * m.M11 + y * m.M21 + z * m.M31 + m.OffsetX - View.Center.X;
                double levelZ = x * m.M13 + y * m.M23 + z * m.M33 + m.OffsetZ - View.Center.Y;
                to[i] = (float)(levelX * right.X + levelZ * down.X + View.Size.Width * perDip / 2);
                double back = levelX * right.Y + levelZ * down.Y, height = (x * m.M12 + y * m.M22 + z * m.M32 + m.OffsetY - View.Height) * scale;
                to[i + 1] = (float)(back * cos - height * sin + View.Size.Height * perDip / 2);
                to[i + 2] = (float)(height * cos + back * sin);
                high = Math.Min(high, to[i + 1]);
                low = Math.Max(low, to[i + 1]);
            }
            return new Placed { Corners = to, High = high, Low = low };
        }

        // over the height of the view, in pixels
        private float HeightAt(double y, float near) => (float)(near * cos - (y - View.Size.Height * perDip / 2) * sin);

        private void Fill(Band band, int item, float[] c)
        {
            float cutAt = item == whole ? float.MaxValue : (float)((cut - View.Height) * View.Scale * perDip);
            float lowestAt = item == whole || paints[item] == MapPaint.Ground ? float.MinValue : (float)((lowest - View.Height) * View.Scale * perDip);
            bool isAdded = paints[item] >= MapPaint.Added;
            bool hasLines = paints[item] > MapPaint.Floor;
            for (int i = 0; i < c.Length; i += 9)
            {
                float minY = Math.Min(c[i + 1], Math.Min(c[i + 4], c[i + 7])), maxY = Math.Max(c[i + 1], Math.Max(c[i + 4], c[i + 7]));
                if (maxY < band.First - 2 || minY > band.End + 2)
                    continue;
                float h1 = HeightAt(c[i + 1], c[i + 2]), h2 = HeightAt(c[i + 4], c[i + 5]), h3 = HeightAt(c[i + 7], c[i + 8]);
                float highest = Math.Max(h1, Math.Max(h2, h3));
                if (Math.Min(h1, Math.Min(h2, h3)) >= cutAt || highest < lowestAt)
                    continue;
                if (hasLines && highest > cutAt)
                    DrawCut(band, item, c, i, cutAt);
                float minH = Math.Min(c[i + 2], Math.Min(c[i + 5], c[i + 8])), maxH = Math.Max(c[i + 2], Math.Max(c[i + 5], c[i + 8]));

                double ax = c[i + 3] - c[i], ay = c[i + 4] - c[i + 1], ah = c[i + 5] - c[i + 2];
                double bx = c[i + 6] - c[i], by = c[i + 7] - c[i + 1], bh = c[i + 8] - c[i + 2];
                double nx = ay * bh - ah * by, ny = ah * bx - ax * bh, nh = ax * by - ay * bx;
                if (Math.Abs(nh) < 1e-3)
                    continue;
                if (nh < 0)
                {
                    nx = -nx;
                    ny = -ny;
                    nh = -nh;
                }
                // the light comes from the upper left of the map
                double lit = (-0.42 * nx - 0.42 * ny + 0.8 * nh) / Math.Sqrt(nx * nx + ny * ny + nh * nh);
                byte shade = (byte)(255 * Math.Max(0, Math.Min(1, 0.25 + 0.75 * lit)));
                double slopeX = -nx / nh, slopeY = -ny / nh;

                int firstRow = Math.Max(band.First, (int)Math.Ceiling(minY - 0.5f)), lastRow = Math.Min(band.End - 1, (int)Math.Floor(maxY - 0.5f));
                for (int y = firstRow; y <= lastRow; y++)
                {
                    double left = double.MaxValue, right = double.MinValue, middle = y + 0.5;
                    for (int e = 0; e < 3; e++)
                    {
                        int p = i + e * 3, q = i + (e + 1) % 3 * 3;
                        double py = c[p + 1], qy = c[q + 1];
                        if (py <= middle == qy <= middle)
                            continue;
                        double x = c[p] + (c[q] - c[p]) * (middle - py) / (qy - py);
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                    }
                    if (left >= right || right < 0 || left > width)
                        continue;
                    int firstX = (int)Math.Ceiling(Math.Max(0, left - 0.5)), lastX = (int)Math.Ceiling(Math.Min(width, right - 0.5)) - 1;
                    for (int x = firstX; x <= lastX; x++)
                    {
                        float h = (float)(c[i + 2] + (x + 0.5 - c[i]) * slopeX + (middle - c[i + 1]) * slopeY);
                        h = Math.Max(minH, Math.Min(maxH, h));
                        float height = HeightAt(middle, h);
                        if (height > cutAt || height < lowestAt)
                            continue;
                        int at = (y - band.First) * width + x;
                        if (h > band.Top[at])
                        {
                            band.Top[at] = h;
                            band.Seen[at] = item + 1;
                            band.Light[at] = shade;
                        }
                        if (isAdded && h > band.TopAdded[at])
                        {
                            band.TopAdded[at] = h;
                            band.SeenAdded[at] = item + 1;
                        }
                    }
                }
            }
        }

        // upright faces can't be seen from above, their line at the cut is what makes a wall
        private void DrawCut(Band band, int item, float[] c, int i, float cutAt)
        {
            double x1 = 0, y1 = 0, x2 = 0, y2 = 0;
            int found = 0;
            for (int e = 0; e < 3; e++)
            {
                int p = i + e * 3, q = i + (e + 1) % 3 * 3;
                float start = HeightAt(c[p + 1], c[p + 2]), end = HeightAt(c[q + 1], c[q + 2]);
                if (start > cutAt == end > cutAt)
                    continue;
                double part = (cutAt - start) / (end - start);
                double x = c[p] + (c[q] - c[p]) * part, y = c[p + 1] + (c[q + 1] - c[p + 1]) * part;
                if (found++ == 0)
                {
                    x1 = x;
                    y1 = y;
                }
                else
                {
                    x2 = x;
                    y2 = y;
                }
            }
            if (found != 2 || Math.Max(x1, x2) < 0 || Math.Min(x1, x2) > width)
                return;

            double steps = Math.Ceiling(Math.Max(Math.Abs(x2 - x1), Math.Abs(y2 - y1)));
            double from = 0, to = 1;
            Clip(x1, x2, -2, width + 1, ref from, ref to);
            Clip(y1, y2, band.First - 2, band.End + 1, ref from, ref to);
            for (double s = Math.Floor(from * steps); s <= to * steps; s++)
            {
                double part = steps == 0 ? 0 : s / steps;
                int x = (int)Math.Floor(x1 + (x2 - x1) * part), y = (int)Math.Floor(y1 + (y2 - y1) * part);
                for (int d = 0; d < 4; d++)
                {
                    int px = x + (d & 1), py = y + (d >> 1);
                    int at = (py - band.First) * width + px;
                    if (px >= 0 && px < width && py >= band.First && py < band.End && (band.CutLine[at] == 0 || paints[item] > paints[band.CutLine[at] - 1]))
                        band.CutLine[at] = item + 1;
                }
            }
        }

        // the part of a line that lies between two borders
        private static void Clip(double start, double end, double low, double high, ref double from, ref double to)
        {
            if (start == end)
            {
                if (start < low || start > high)
                    to = -1;
                return;
            }
            double a = (low - start) / (end - start), b = (high - start) / (end - start);
            from = Math.Max(from, Math.Min(a, b));
            to = Math.Min(to, Math.Max(a, b));
        }

        #endregion

        #region -- Colors --

        private int Mix(Band band, int fromX, int fromY)
        {
            double r = 0, g = 0, b = 0;
            for (int y = fromY; y < fromY + samples; y++)
            {
                for (int x = fromX; x < fromX + samples; x++)
                {
                    ColorAt(band, x, y, out double red, out double green, out double blue);
                    r += red;
                    g += green;
                    b += blue;
                }
            }
            int count = samples * samples;
            return Math.Min(255, (int)(r / count)) << 16 | Math.Min(255, (int)(g / count)) << 8 | Math.Min(255, (int)(b / count));
        }

        private void ColorAt(Band band, int x, int y, out double r, out double g, out double b)
        {
            int at = (y - band.First) * width + x;
            int item = band.CutLine[at];
            if (item != 0)
            {
                Set(Lines[(int)paints[item - 1]], isDim[item - 1] ? 0.7 : 1, out r, out g, out b);
                return;
            }

            item = band.Seen[at];
            Set(Ground, 1, out r, out g, out b);
            if (item != 0)
            {
                // the ground only gets darker under other things, a mountain would be dark all over
                bool isGround = paints[item - 1] == MapPaint.Ground;
                double strength = 0.3 + 0.8 * band.Light[at] / 255;
                double under = floor - View.Height - HeightAt(y + 0.5, band.Top[at]) / (View.Scale * perDip);
                if (under > 0 && !isGround)
                    strength *= Math.Max(0.7, 1 - under * 0.03);
                int shadow = ShadowLength;
                if (x >= shadow && band.Top[at - shadow * (width + 1)] > band.Top[at] + 0.08 * View.Scale * perDip && (!isGround || paints[band.Seen[at - shadow * (width + 1)] - 1] != MapPaint.Ground))
                    strength *= 0.65;
                if (isDim[item - 1])
                    strength *= 0.65;
                Color fill = Fills[(int)paints[item - 1]];
                if (!isGround && IsEdge(band.Seen, band.Top, x, at))
                    strength *= paints[item - 1] == MapPaint.Floor ? 0.85 : 0.45;
                Set(fill, strength, out r, out g, out b);
            }

            int hidden = band.SeenAdded[at];
            if (hidden != 0 && hidden != item)
            {
                double part = IsEdge(band.SeenAdded, band.TopAdded, x, at) ? 0.9 : items[hidden - 1].IsHuge ? 0.04 : 0.18;
                Color added = Fills[(int)paints[hidden - 1]];
                r += (added.R - r) * part;
                g += (added.G - g) * part;
                b += (added.B - b) * part;
            }
        }

        private static void Set(Color color, double strength, out double r, out double g, out double b)
        {
            r = color.R * strength;
            g = color.G * strength;
            b = color.B * strength;
        }

        // the outline belongs to the higher one of two things
        private bool IsEdge(int[] numbers, float[] heights, int x, int at)
        {
            return x > 0 && IsOver(numbers, heights, at, at - 1) || x < width - 1 && IsOver(numbers, heights, at, at + 1)
                || IsOver(numbers, heights, at, at - width) || IsOver(numbers, heights, at, at + width);
        }

        private static bool IsOver(int[] numbers, float[] heights, int at, int other) => numbers[at] != numbers[other] && heights[at] >= heights[other];

        #endregion
    }
}
