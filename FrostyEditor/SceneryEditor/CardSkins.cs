using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Frosty.Core;
using Frosty.Core.Viewport;
using FrostySdk.Managers.Entries;
using FrostySdk.Resources;
using SharpDX;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Buffer = SharpDX.Direct3D11.Buffer;
using Device = SharpDX.Direct3D11.Device;

namespace FrostyEditor.Scenery
{
    // the models with textures on the graphics card. They are read next to the drawing, the biggest ones on the screen first
    internal sealed class CardSkins : IDisposable
    {
        public struct Part
        {
            public int First, Count;

            // null for plain ones
            public ShaderResourceView Texture;
            public bool HasHoles;

            // the holes of this one are black in the texture
            public bool HasBlackHoles;

            // a rock outside
            public bool IsSnowy;
        }

        public sealed class Skin
        {
            public Buffer Corners;
            public Part[] Fine, Coarse;

            // where its things are in the list of what is drawn, one more than the place
            public readonly int[] Batches = new int[4];
            public int Round;

            // the average of its textures, 0 when it has none. Red, green and blue in 5, 6 and 5 bits
            public uint Color;

            internal List<Shared> Textures = new List<Shared>();
            internal long Bytes;
            internal readonly int[] Seen = new int[2];
        }

        // what is known of a model with one of its looks. Every thing keeps the one it has, so a picture doesn't look thousands of them up
        internal sealed class Slot
        {
            public CardSkins Of;
            public ResAssetEntry Mesh;
            public uint Variation;

            // null until it is read, and after it was dropped
            public Skin Skin;
            public bool HasColor;
            public uint Color;

            // the picture that asked for it last
            public int Asked;
        }

        // more than one model can have the same texture
        internal sealed class Shared
        {
            public ResAssetEntry Entry;
            public ShaderResourceView View;
            public Format Format;
            public Color3 Average;
            public bool IsRead;
            public int Users;
            public long Bytes;
        }

        private struct Wanted
        {
            public (ResAssetEntry Mesh, uint Variation) Key;
            public EbxAssetEntry Room;
            public double Size;
        }

        // more would take too much from the drawing
        internal static int MostReaders => Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2));

        // smaller ones only get the average color, nobody sees a texture there
        private const double SmallestSize = 16;

        private readonly Device device;
        private readonly SkinMaterials materials;
        private readonly long mostBytes;

        // only for the thread that draws
        private readonly Dictionary<(ResAssetEntry, uint), Slot> slots = new Dictionary<(ResAssetEntry, uint), Slot>();
        private readonly List<Wanted> missing = new List<Wanted>();
        private int asking;

        // how many pictures there were of the view, and of what is around it in 2D
        private readonly int[] pictures = new int[2];
        private int kind;
        private bool isViewShort;

        private readonly ConcurrentQueue<((ResAssetEntry, uint) Key, Skin Skin)> done = new ConcurrentQueue<((ResAssetEntry, uint), Skin)>();
        private readonly Dictionary<ResAssetEntry, Shared> textures = new Dictionary<ResAssetEntry, Shared>();

        // what the readers work on
        private readonly object sync = new object();
        private readonly HashSet<(ResAssetEntry, uint)> taken = new HashSet<(ResAssetEntry, uint)>();
        private Wanted[] wanted = new Wanted[0];
        private int next;

        // the device has to stay while something is made with it
        private readonly object making = new object();
        private volatile bool isDisposed;
        private long bytes;
        private long told;

        public Level Level { get; }

        // the longest side of a texture in pixels
        public int Sharpest { get; }

        // null when the level has none
        public CardGround Ground { get; }

        // how many models still wait for their textures
        public int Left { get; private set; }
        public bool IsFull => Interlocked.Read(ref bytes) > mostBytes;
        public long Bytes => Interlocked.Read(ref bytes);

        // room only for what is in sight
        public bool IsShort => Bytes > mostBytes / 2;

        // not on the thread of the window
        public event Action Loaded;

        public CardSkins(Device device, Level level, int sharpest, long mostBytes)
        {
            this.device = device;
            this.mostBytes = mostBytes;
            Level = level;
            Sharpest = sharpest;
            materials = new SkinMaterials(level);
            Ground = level.Ground != null ? new CardGround(this, level.Ground) : null;
            for (int i = 0; i < MostReaders; i++)
                new Thread(ReadAll) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Scenery Editor textures" }.Start();
        }

        #region -- Drawing --

        public void StartPicture(bool isBackdrop)
        {
            kind = isBackdrop ? 1 : 0;
            pictures[kind]++;
            missing.Clear();
            asking++;
            while (done.TryDequeue(out var ready))
            {
                Slot slot = SlotOf(ready.Key.Item1, ready.Key.Item2);
                slot.Skin = ready.Skin;
                slot.HasColor = true;
                slot.Color = ready.Skin.Color;
            }
        }

        private Slot SlotOf(ResAssetEntry mesh, uint variation)
        {
            if (!slots.TryGetValue((mesh, variation), out Slot slot))
                slots[(mesh, variation)] = slot = new Slot { Of = this, Mesh = mesh, Variation = variation };
            return slot;
        }

        // null when it isn't there yet, has none, or is too small on the screen
        public Skin Find(MapItem item, double size, out uint color)
        {
            color = 0;
            if (item.Mesh == null || item.Room == null)
                return null;
            Slot slot = item.Slot;
            if (slot == null || slot.Of != this || slot.Mesh != item.Mesh || slot.Variation != item.Variation)
                item.Slot = slot = SlotOf(item.Mesh, item.Variation);
            color = slot.Color;
            if (size < SmallestSize && slot.HasColor)
                return null;
            Skin skin = slot.Skin;
            if (skin != null)
            {
                skin.Seen[kind] = pictures[kind];
                return skin.Corners != null ? skin : null;
            }
            if (slot.Asked != asking)
            {
                slot.Asked = asking;
                missing.Add(new Wanted { Key = (slot.Mesh, slot.Variation), Room = item.Room, Size = size });
            }
            return null;
        }

        public void EndPicture()
        {
            // the view comes first
            if (kind == 0)
                isViewShort = missing.Count != 0;
            else if (isViewShort)
                return;
            Left = IsFull ? 0 : missing.Count;
            if (missing.Count == 0)
                return;
            if (IsFull)
                DropUnseen();
            missing.Sort((a, b) => b.Size.CompareTo(a.Size));
            lock (sync)
            {
                wanted = missing.ToArray();
                next = 0;
                Monitor.PulseAll(sync);
            }
        }

        private void DropUnseen()
        {
            foreach (Slot old in slots.Values.Where(s => s.Skin?.Corners != null && s.Skin.Seen[0] != pictures[0] && (kind == 0 || s.Skin.Seen[1] != pictures[1])).OrderBy(s => s.Skin.Seen[0]).ToList())
            {
                if (Bytes < mostBytes / 10 * 9)
                    return;
                Skin skin = old.Skin;
                old.Skin = null;
                Drop(skin);
                lock (sync)
                    taken.Remove((old.Mesh, old.Variation));
            }
        }

        private void Drop(Skin skin)
        {
            skin.Corners?.Dispose();
            Interlocked.Add(ref bytes, -skin.Bytes);
            skin.Textures.ForEach(GiveBack);
        }

        #endregion

        #region -- Reading --

        private void ReadAll()
        {
            while (Take(out Wanted want))
            {
                Skin skin = null;
                try
                {
                    skin = Read(want);
                }
                catch (Exception e)
                {
                    App.Logger.LogWarning("Scenery Editor: {0} stays without textures: {1}", want.Key.Mesh.Filename, e.Message);
                }
                lock (sync)
                {
                    if (isDisposed)
                        skin?.Corners?.Dispose();
                    else
                        done.Enqueue((want.Key, skin ?? new Skin()));
                }
                // not a new picture for every single one
                long now = Stopwatch.GetTimestamp(), last = Interlocked.Read(ref told);
                bool isLast;
                lock (sync)
                    isLast = next >= wanted.Length || IsFull;
                if ((isLast || now - last > Stopwatch.Frequency / 4) && Interlocked.CompareExchange(ref told, now, last) == last)
                    Loaded?.Invoke();
            }
        }

        private bool Take(out Wanted want)
        {
            lock (sync)
            {
                while (!isDisposed)
                {
                    while (next < wanted.Length && !IsFull)
                    {
                        want = wanted[next++];
                        if (taken.Add(want.Key))
                            return true;
                    }
                    Monitor.Wait(sync);
                }
            }
            want = new Wanted();
            return false;
        }

        private Skin Read(Wanted want)
        {
            EbxAssetEntry mesh = App.AssetManager.GetEbxEntry(want.Key.Mesh.Name);
            ModelSkin model = mesh != null ? ModelSkin.Read(want.Key.Mesh, materials.Of(mesh, want.Key.Variation, want.Room)) : null;
            if (model == null || isDisposed)
                return null;
            Skin skin = new Skin();
            try
            {
                if (Fill(skin, model))
                    return skin;
            }
            catch
            {
                skin.Textures.ForEach(GiveBack);
                throw;
            }
            skin.Textures.ForEach(GiveBack);
            return null;
        }

        private bool Fill(Skin skin, ModelSkin model)
        {
            Dictionary<ResAssetEntry, Shared> used = new Dictionary<ResAssetEntry, Shared>();
            Part[] Load(ModelSkin.Part[] parts) => parts.Select(p =>
            {
                Shared texture = null;
                if (p.Texture != null && !used.TryGetValue(p.Texture.Entry, out texture))
                {
                    used[p.Texture.Entry] = texture = Share(p.Texture.Entry);
                    skin.Textures.Add(texture);
                }
                return new Part { First = p.First, Count = p.Count, Texture = texture?.View, HasHoles = p.Texture?.HasHoles == true, IsSnowy = texture?.View != null && p.Texture.IsSnowy, HasBlackHoles = texture?.Format == Format.BC1_UNorm };
            }).ToArray();
            skin.Fine = Load(model.Fine);
            skin.Coarse = model.Coarse == model.Fine ? skin.Fine : Load(model.Coarse);
            Color3 sum = new Color3();
            int counted = 0;
            for (int i = 0; i < model.Fine.Length; i++)
            {
                if (skin.Fine[i].Texture == null)
                    continue;
                sum += used[model.Fine[i].Texture.Entry].Average * skin.Fine[i].Count;
                counted += skin.Fine[i].Count;
            }
            if (counted != 0)
                skin.Color = (uint)(sum.Red / counted * 31) << 11 | (uint)(sum.Green / counted * 63) << 5 | (uint)(sum.Blue / counted * 31);
            lock (making)
            {
                if (!isDisposed && skin.Fine.Any(p => p.Texture != null))
                {
                    skin.Bytes = (long)model.Corners.Length * Marshal.SizeOf<ModelSkin.Corner>();
                    skin.Corners = Buffer.Create(device, model.Corners, new BufferDescription((int)skin.Bytes, ResourceUsage.Immutable, BindFlags.VertexBuffer, CpuAccessFlags.None, ResourceOptionFlags.None, 0));
                    Interlocked.Add(ref bytes, skin.Bytes);
                    return true;
                }
            }
            return false;
        }

        internal Shared Share(ResAssetEntry entry)
        {
            Shared texture;
            lock (textures)
            {
                if (!textures.TryGetValue(entry, out texture))
                    textures[entry] = texture = new Shared { Entry = entry };
                texture.Users++;
            }
            lock (texture)
            {
                if (!texture.IsRead)
                {
                    texture.IsRead = true;
                    try
                    {
                        Load(texture);
                    }
                    catch (Exception e)
                    {
                        App.Logger.LogWarning("Scenery Editor: the texture {0} can't be shown: {1}", entry.Filename, e.Message);
                    }
                }
            }
            return texture;
        }

        internal void Tell() => Loaded?.Invoke();

        // null when this is over already
        internal ShaderResourceView Make(long size, Func<Device, ShaderResourceView> make)
        {
            lock (making)
            {
                if (isDisposed)
                    return null;
                Interlocked.Add(ref bytes, size);
                return make(device);
            }
        }

        private void GiveBack(Shared texture)
        {
            lock (textures)
            {
                if (--texture.Users > 0)
                    return;
                textures.Remove(texture.Entry);
                texture.View?.Dispose();
                Interlocked.Add(ref bytes, -texture.Bytes);
            }
        }

        private void Load(Shared shared)
        {
            FrostySdk.Resources.Texture texture = FrostySdk.Resources.Texture.ReadHeader(App.AssetManager, shared.Entry);
            ChunkAssetEntry chunk = App.AssetManager.GetChunkEntry(texture.ChunkId);
            if (texture.Type != TextureType.TT_2d || chunk == null)
                throw new InvalidDataException("not a plain texture");
            Format format = PlainOf(TextureUtils.ToShaderFormat(texture.PixelFormat));
            PackedFile file = new PackedFile(chunk);
            int block = BlockOf(format), width = texture.Width, height = texture.Height, skipped = 0;
            // the file can lack the biggest ones
            long at = 0, missing = Math.Max(0, texture.ChunkSize - file.Length);
            while (skipped < texture.MipCount - 1 && (Math.Min(width, height) > Sharpest || at < missing))
            {
                at += texture.MipSizes[skipped++];
                width = Math.Max(1, width / 2);
                height = Math.Max(1, height / 2);
            }
            at -= missing;
            if (at < 0 || at >= file.Length)
                throw new InvalidDataException("the file ends too early");
            byte[] data = file.Read(at, out int start);
            start = (int)(at - start);

            if (shared.Entry.Name.EndsWith("_m", StringComparison.OrdinalIgnoreCase))
                MakeGrey(data, start, format);
            else if (shared.Entry.Name.Equals(SkinTexture.Ice, StringComparison.OrdinalIgnoreCase))
                MakeIce(data, start, format);

            GCHandle pinned = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                List<DataBox> levels = new List<DataBox>();
                int next = start, small = start;
                for (int mip = skipped, w = width, h = height; mip < texture.MipCount; mip++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
                {
                    int row = block > 0 ? (w + 3) / 4 * block : w * 4, rows = block > 0 ? (h + 3) / 4 : h;
                    if (next + (long)row * rows > data.Length)
                        break;
                    if (w >= 4 && h >= 4)
                        small = next;
                    levels.Add(new DataBox(pinned.AddrOfPinnedObject() + next, row, 0));
                    next += row * rows;
                }
                if (levels.Count == 0)
                    throw new InvalidDataException("the file has no pixels");
                shared.Average = AverageOf(data, small, format);
                lock (making)
                {
                    if (isDisposed)
                        return;
                    Texture2DDescription description = new Texture2DDescription
                    {
                        Width = width, Height = height, MipLevels = levels.Count, ArraySize = 1, Format = format, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Immutable, BindFlags = BindFlags.ShaderResource
                    };
                    using (Texture2D made = new Texture2D(device, description, levels.ToArray()))
                        shared.View = new ShaderResourceView(device, made);
                    shared.Format = format;
                    shared.Bytes = next - start;
                    Interlocked.Add(ref bytes, shared.Bytes);
                }
            }
            finally
            {
                pinned.Free();
            }
        }

        // the colors of a mask only tell the game which of its threads to draw. Its holes are right
        private static void MakeGrey(byte[] data, int start, Format format)
        {
            if (format != Format.BC2_UNorm && format != Format.BC3_UNorm)
                throw new InvalidDataException("a mask in another format");
            byte[] grey = { 0x34, 0xA5, 0x34, 0xA5, 0, 0, 0, 0 };
            for (int at = start + 8; at + 8 <= data.Length; at += 16)
                System.Buffer.BlockCopy(grey, 0, data, at, 8);
        }

        // green is how deep one sees into it, red its bands and blue the cracks
        private static void MakeIce(byte[] data, int start, Format format)
        {
            if (format != Format.BC3_UNorm)
                throw new InvalidDataException("the ice in another format");
            for (int at = start + 8; at + 8 <= data.Length; at += 16)
            {
                for (int i = at; i < at + 4; i += 2)
                {
                    Color3 mask = ColorOf(BitConverter.ToUInt16(data, i));
                    float light = (mask.Green - 0.88f) * 0.25f + (mask.Red - 0.26f) * 0.15f;
                    int Bits(float value, int most) => (int)(Math.Max(0, Math.Min(1, value)) * most + 0.5f);
                    int ice = Bits(0.19f + light + mask.Blue * 0.8f, 31) << 11 | Bits(0.35f + light + mask.Blue * 0.65f, 63) << 5 | Bits(0.46f + light + mask.Blue * 0.55f, 31);
                    data[i] = (byte)ice;
                    data[i + 1] = (byte)(ice >> 8);
                }
            }
        }

        // of the first 4 x 4 pixels, which are the whole texture in its smallest version
        private static Color3 AverageOf(byte[] data, int at, Format format)
        {
            Color3 sum = new Color3();
            if (format == Format.R8G8B8A8_UNorm || format == Format.BC7_UNorm)
                return format == Format.BC7_UNorm ? new Color3(0.4f) : new Color3(data[at] / 255f, data[at + 1] / 255f, data[at + 2] / 255f);
            if (format != Format.BC1_UNorm)
                at += 8;
            int first = BitConverter.ToUInt16(data, at), second = BitConverter.ToUInt16(data, at + 2), counted = 0;
            uint pixels = BitConverter.ToUInt32(data, at + 4);
            Color3 one = ColorOf(first), other = ColorOf(second);
            bool hasThree = format == Format.BC1_UNorm && first <= second;
            for (int i = 0; i < 16; i++, pixels >>= 2)
            {
                uint which = pixels & 3;
                // a hole
                if (hasThree && which == 3)
                    continue;
                sum += which == 0 ? one : which == 1 ? other : hasThree ? (one + other) * 0.5f : which == 2 ? (one * 2 + other) * (1 / 3f) : (one + other * 2) * (1 / 3f);
                counted++;
            }
            return counted != 0 ? sum * (1f / counted) : (one + other) * 0.5f;
        }

        private static Color3 ColorOf(int bits) => new Color3((bits >> 11) / 31f, (bits >> 5 & 63) / 63f, (bits & 31) / 31f);

        // the map draws the colors as they are in the file
        private static Format PlainOf(Format format)
        {
            switch (format)
            {
                case Format.BC1_UNorm_SRgb:
                    return Format.BC1_UNorm;
                case Format.BC2_UNorm_SRgb:
                    return Format.BC2_UNorm;
                case Format.BC3_UNorm_SRgb:
                    return Format.BC3_UNorm;
                case Format.BC7_UNorm_SRgb:
                    return Format.BC7_UNorm;
                case Format.R8G8B8A8_UNorm_SRgb:
                    return Format.R8G8B8A8_UNorm;
                default:
                    return format;
            }
        }

        // the bytes of 4 x 4 pixels, 0 when the pixels stand one by one
        private static int BlockOf(Format format)
        {
            switch (format)
            {
                case Format.BC1_UNorm:
                    return 8;
                case Format.BC2_UNorm:
                case Format.BC3_UNorm:
                case Format.BC7_UNorm:
                    return 16;
                case Format.R8G8B8A8_UNorm:
                    return 0;
                default:
                    throw new InvalidDataException("the format " + format);
            }
        }

        #endregion

        public void Dispose()
        {
            lock (sync)
            {
                isDisposed = true;
                Monitor.PulseAll(sync);
            }
            lock (making)
            {
                while (done.TryDequeue(out var ready))
                    ready.Skin.Corners?.Dispose();
                foreach (Slot slot in slots.Values)
                {
                    slot.Skin?.Corners?.Dispose();
                    slot.Skin = null;
                    slot.Of = null;
                }
                slots.Clear();
                Ground?.Dispose();
                lock (textures)
                {
                    foreach (Shared texture in textures.Values)
                        texture.View?.Dispose();
                    textures.Clear();
                }
            }
        }
    }
}
