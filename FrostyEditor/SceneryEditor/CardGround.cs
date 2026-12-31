using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Frosty.Core;
using FrostySdk.Managers.Entries;
using SharpDX;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Buffer = SharpDX.Direct3D11.Buffer;
using Device = SharpDX.Direct3D11.Device;

namespace FrostyEditor.Scenery
{
    // which textures lie on the ground of a level. No file says it, these were matched by eye with the game
    public sealed class GroundLook
    {
        public sealed class Earth
        {
            public int[] Layers { get; set; }
            public string Texture { get; set; }

            // how many meters the texture goes over
            public float Meters { get; set; }
        }

        // the shader has room for this many
        internal const int MostEarths = 4;

        public string Rock { get; set; }
        public float RockMeters { get; set; }
        public string Snow { get; set; }
        public float SnowMeters { get; set; }
        public int[] SnowLayers { get; set; }

        // a frozen river
        public string Ice { get; set; }
        public float IceMeters { get; set; }
        public int IceLayer { get; set; }

        // dirt, grass and so on. Each lies on the ones before it
        public Earth[] Earths { get; set; }

        // further down there is snow on them too
        public float LowestEarth { get; set; }
    }

    // the ground outside on the graphics card: the textures of the game, and for every square of it a picture of where they lie
    internal sealed class CardGround
    {
        public sealed class Cover
        {
            public ShaderResourceView View;
            public Rect Area;

            // more than rock, snow and ice
            public bool HasEarth;

            // what the shader has to know about it
            public Buffer Constants;

            public void Dispose()
            {
                View?.Dispose();
                Constants?.Dispose();
            }
        }

        // what a square is painted with, for one after another
        private sealed class Brush
        {
            public readonly byte[][] Layers = new byte[256][];

            // two pictures, each with its smaller versions
            public readonly byte[][][] Pictures = Enumerable.Range(0, 2).Select(p => Enumerable.Range(0, Sizes).Select(i => new byte[(Pixels >> i) * (Pixels >> i) * 4]).ToArray()).ToArray();
        }

        private const int Pixels = 256, Sizes = 9;

        private readonly CardSkins skins;
        private readonly GroundLook look;

        // null for those that aren't ready
        private readonly Dictionary<Terrain.Square, Cover> covers = new Dictionary<Terrain.Square, Cover>();
        private readonly List<CardSkins.Shared> shared = new List<CardSkins.Shared>();
        private readonly Queue<Terrain.Square> asked = new Queue<Terrain.Square>();

        // those that nobody has seen yet come after them
        private Queue<Terrain.Square> others = new Queue<Terrain.Square>();
        private Terrain terrain;
        private int readers;
        private bool hasTexturesAsked;

        // a picture was drawn without some of them
        private bool isMissed;
        private long told;

        // no textures to be had, or nobody wants them any more
        private bool isOver;

        // rock, snow, ice and the others. Null until they are there
        public ShaderResourceView[] Textures { get; private set; }
        public float[] Meters { get; }
        public int Left { get; private set; }

        public CardGround(CardSkins skins, GroundLook look)
        {
            this.skins = skins;
            this.look = look;
            Meters = new[] { look.RockMeters, look.SnowMeters, look.IceMeters }.Concat(look.Earths.Select(e => e.Meters)).ToArray();
        }

        public Cover Find(Terrain.Square square)
        {
            lock (covers)
            {
                if (isOver)
                    return null;
                if (!covers.TryGetValue(square, out Cover cover))
                {
                    covers[square] = null;
                    asked.Enqueue(square);
                    Left++;
                    if (terrain != square.Terrain)
                    {
                        terrain = square.Terrain;
                        others = new Queue<Terrain.Square>(terrain.Items.Select(i => i.Ground));
                    }
                    if (readers < CardSkins.MostReaders)
                    {
                        readers++;
                        new Thread(ReadAll) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Scenery Editor ground" }.Start();
                    }
                }
                isMissed |= cover == null;
                return Textures != null ? cover : null;
            }
        }

        private void ReadAll()
        {
            try
            {
                Brush brush = new Brush();
                if (IsFirst())
                {
                    ReadTextures();
                    skins.Tell();
                }
                while (Take(out Terrain.Square square, out bool isAsked))
                {
                    Cover cover = null;
                    try
                    {
                        cover = Read(square, brush);
                    }
                    catch (Exception e)
                    {
                        App.Logger.LogWarning("Scenery Editor: a part of the ground stays without textures: {0}", e.Message);
                    }
                    bool isNewPicture;
                    lock (covers)
                    {
                        if (isAsked && !isOver)
                            Left--;
                        if (isOver)
                            cover?.Dispose();
                        else
                            covers[square] = cover;
                        // not one for every single square
                        long now = Stopwatch.GetTimestamp();
                        isNewPicture = isMissed && (Left == 0 || now - told > Stopwatch.Frequency / 4);
                        if (isNewPicture)
                        {
                            isMissed = false;
                            told = now;
                        }
                    }
                    if (isNewPicture)
                        skins.Tell();
                }
            }
            catch (Exception e)
            {
                // it stays plain then
                App.Logger.LogWarning("Scenery Editor: the ground stays without textures: {0}", e.Message);
                lock (covers)
                {
                    isOver = true;
                    Left = 0;
                    isMissed = true;
                    if (--readers == 0)
                        terrain.Forget();
                }
            }
            lock (covers)
            {
                if (!isMissed)
                    return;
                isMissed = false;
            }
            skins.Tell();
        }

        // one of them reads the textures
        private bool IsFirst()
        {
            lock (covers)
            {
                bool isFirst = !hasTexturesAsked;
                hasTexturesAsked = true;
                return isFirst;
            }
        }

        // false when there is nothing left to do
        private bool Take(out Terrain.Square square, out bool isAsked)
        {
            lock (covers)
            {
                isAsked = asked.Count != 0;
                square = isAsked ? asked.Dequeue() : null;
                while (square == null && others.Count != 0 && !skins.IsShort)
                {
                    Terrain.Square other = others.Dequeue();
                    if (!covers.ContainsKey(other))
                        covers[square = other] = null;
                }
                if (square != null && !isOver)
                    return true;
                if (--readers == 0)
                    terrain.Forget();
                return false;
            }
        }

        private void ReadTextures()
        {
            foreach (string name in new[] { look.Rock, look.Snow, look.Ice }.Concat(look.Earths.Select(e => e.Texture)))
            {
                ResAssetEntry entry = App.AssetManager.GetResEntry(name);
                CardSkins.Shared texture = entry != null ? skins.Share(entry) : null;
                if (texture?.View == null)
                    throw new InvalidOperationException(name + " can't be read");
                shared.Add(texture);
            }
            lock (covers)
                Textures = shared.Select(t => t.View).ToArray();
        }

        private Cover Read(Terrain.Square square, Brush brush)
        {
            byte[][] layers = square.Paint(Pixels, brush.Layers);
            if (layers == null)
                throw new InvalidOperationException("the level doesn't say what lies where");
            // how the ground is turned, snow and ice. Then the others
            byte[] first = brush.Pictures[0][0], second = brush.Pictures[1][0];
            Array.Clear(first, 0, first.Length);
            Array.Clear(second, 0, second.Length);
            PaintTurns(square, first);
            foreach (int layer in look.SnowLayers)
                AddMost(layers, layer, first, 2);
            AddMost(layers, look.IceLayer, first, 3);

            var range = square.Range();
            bool hasEarth = false;
            for (int e = 0; e < Math.Min(look.Earths.Length, GroundLook.MostEarths); e++)
            {
                foreach (int layer in look.Earths[e].Layers)
                {
                    if (range.Highest < look.LowestEarth)
                        AddMost(layers, layer, first, 2);
                    else
                        hasEarth |= AddMost(layers, layer, second, e);
                }
            }
            if (hasEarth && range.Lowest < look.LowestEarth)
                hasEarth = CoverLowEarth(square, first, second);
            return Make(square.Area, hasEarth ? 2 : 1, brush);
        }

        private static void PaintTurns(Terrain.Square square, byte[] picture)
        {
            int[] points = Enumerable.Range(0, Pixels).Select(i => square.PointAt(i, Pixels)).ToArray();
            for (int z = 0; z < Pixels; z++)
            {
                int row = z * Pixels * 4;
                if (z > 0 && points[z] == points[z - 1])
                {
                    System.Buffer.BlockCopy(picture, row - Pixels * 4, picture, row, Pixels * 4);
                    continue;
                }
                byte right = 0, front = 0;
                for (int x = 0; x < Pixels; x++)
                {
                    if (x == 0 || points[x] != points[x - 1])
                    {
                        var rise = square.RiseAt(points[x], points[z]);
                        float length = (float)Math.Sqrt(rise.Right * rise.Right + rise.Front * rise.Front + 1);
                        right = Packed(-rise.Right / length);
                        front = Packed(-rise.Front / length);
                    }
                    picture[row + x * 4] = right;
                    picture[row + x * 4 + 1] = front;
                }
            }
        }

        // true when there is something of the layer
        private static bool AddMost(byte[][] layers, int number, byte[] picture, int part)
        {
            byte[] layer = number < layers.Length ? layers[number] : null;
            if (layer == null)
                return false;
            bool hasSome = false;
            for (int i = 0; i < layer.Length; i++)
            {
                byte much = layer[i];
                if (much == 0)
                    continue;
                hasSome = true;
                if (much > picture[i * 4 + part])
                    picture[i * 4 + part] = much;
            }
            return hasSome;
        }

        // false when all of it is low
        private bool CoverLowEarth(Terrain.Square square, byte[] first, byte[] second)
        {
            bool hasEarth = false;
            for (int i = 0; i < Pixels * Pixels; i++)
            {
                int at = i * 4;
                byte most = Math.Max(Math.Max(second[at], second[at + 1]), Math.Max(second[at + 2], second[at + 3]));
                if (most == 0)
                    continue;
                if (square.HeightAt(i % Pixels, i / Pixels, Pixels) >= look.LowestEarth)
                {
                    hasEarth = true;
                    continue;
                }
                first[at + 2] = Math.Max(first[at + 2], most);
                second[at] = second[at + 1] = second[at + 2] = second[at + 3] = 0;
            }
            return hasEarth;
        }

        private static byte Packed(float value) => (byte)((value + 1) * 127.5f);

        private Cover Make(Rect area, int count, Brush brush)
        {
            List<GCHandle> pinned = new List<GCHandle>();
            try
            {
                List<DataBox> levels = new List<DataBox>();
                long size = 0;
                foreach (byte[][] picture in brush.Pictures.Take(count))
                {
                    for (int i = 0; i < Sizes; i++)
                    {
                        if (i > 0)
                            Halve(picture[i - 1], picture[i], Pixels >> i);
                        pinned.Add(GCHandle.Alloc(picture[i], GCHandleType.Pinned));
                        levels.Add(new DataBox(pinned[pinned.Count - 1].AddrOfPinnedObject(), (Pixels >> i) * 4, 0));
                        size += picture[i].Length;
                    }
                }
                Texture2DDescription description = new Texture2DDescription
                {
                    Width = Pixels, Height = Pixels, MipLevels = Sizes, ArraySize = count, Format = Format.R8G8B8A8_UNorm, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Immutable, BindFlags = BindFlags.ShaderResource
                };
                return new Cover { Area = area, HasEarth = count > 1, View = skins.Make(size, device =>
                {
                    using (Texture2D made = new Texture2D(device, description, levels.ToArray()))
                    {
                        return new ShaderResourceView(device, made, new ShaderResourceViewDescription
                        {
                            Format = description.Format, Dimension = ShaderResourceViewDimension.Texture2DArray, Texture2DArray = new ShaderResourceViewDescription.Texture2DArrayResource { ArraySize = count, MipLevels = Sizes }
                        });
                    }
                }) };
            }
            finally
            {
                pinned.ForEach(p => p.Free());
            }
        }

        private static void Halve(byte[] pixels, byte[] result, int side)
        {
            int row = side * 8;
            for (int z = 0; z < side; z++)
            {
                for (int x = 0; x < side; x++)
                {
                    int at = z * 2 * row + x * 8, to = (z * side + x) * 4;
                    for (int i = 0; i < 4; i++)
                        result[to + i] = (byte)((pixels[at + i] + pixels[at + i + 4] + pixels[at + i + row] + pixels[at + i + row + 4] + 2) / 4);
                }
            }
        }

        // the textures belong to the skins
        public void Dispose()
        {
            lock (covers)
            {
                isOver = true;
                asked.Clear();
                others.Clear();
                foreach (Cover cover in covers.Values)
                    cover?.Dispose();
                covers.Clear();
                Textures = null;
            }
        }
    }
}
