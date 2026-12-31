using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Frosty.Core;
using SharpDX.D3DCompiler;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Buffer = SharpDX.Direct3D11.Buffer;
using Device = SharpDX.Direct3D11.Device;
using MapFlags = SharpDX.Direct3D11.MapFlags;

namespace FrostyEditor.Scenery
{
    // draws the map on the graphics card, the same way MapPicture does it on the processor
    public sealed class MapCard : IDisposable
    {
        // a drawn map, it stays on the card
        public sealed class Page : IDisposable
        {
            public MapCard Card { get; internal set; }
            public int Width { get; internal set; }
            public int Height { get; internal set; }

            // milliseconds: for the card to draw it, for this program to wait until that was done, and for the window to let the picture in
            public double Drawing { get; internal set; }
            public double Waiting { get; internal set; }
            public double Locking { get; internal set; }

            // the same for reading it back where the window can't show it from the card
            public double Copying { get; internal set; }

            // parts of the time before the card got to work: textures and how simple each model can be, what is drawn together, where each thing is, and the orders to the card
            public double Looking { get; internal set; }
            public double Batching { get; internal set; }
            public double Placing { get; internal set; }
            public double Calling { get; internal set; }
            public int Things { get; internal set; }
            public long Triangles { get; internal set; }

            internal Texture2D Color;

            // how big its textures are, the page is a corner of them
            internal int RoomWidth, RoomHeight;

            // for every pixel the number of what is seen, the same for added pieces, and how near it is
            internal Texture2D[] Numbers;
            internal RenderTargetView[] Targets;

            // for the next picture of this size
            public void Free() => Card.Return(this);

            public void Dispose()
            {
                foreach (RenderTargetView target in Targets)
                    target.Dispose();
                foreach (Texture2D number in Numbers)
                    number.Dispose();
                Color.Dispose();
            }
        }

        // a model on the card. For when it is only a few pixels big there are simpler ones of it
        private sealed class CardShape : IDisposable
        {
            // the last one is the model itself. -1 where a simpler one isn't made yet or would hardly save anything
            public readonly Buffer[] Corners = new Buffer[Cells.Length + 1];
            public readonly int[] Counts = new int[Cells.Length + 1];

            // where its things are in the list of what is drawn, one more than the place
            public readonly int[] Batches = new int[(Cells.Length + 1) * 2];
            public int Round;

            // when it was in view last, on the clock of DropShapes
            public long Used;

            public void Dispose()
            {
                foreach (Buffer corners in Corners)
                    corners?.Dispose();
            }
        }

        private sealed class Simple
        {
            public CardShape Shape;
            public ModelShape Model;
            public int Level;
            public float[] Corners;
        }

        // things that are drawn together. Whole ones are nowhere near the cut
        private sealed class Batch
        {
            public CardShape Shape;
            public CardSkins.Skin Skin;
            public CardGround.Cover Ground;
            public int Level, Count, First;
            public bool IsWhole;

            // of a square of the ground, how near its nearest corner can be
            public double Near;
        }

        private sealed class NearestFirst : IComparer<Batch>
        {
            public static readonly NearestFirst Order = new NearestFirst();

            // as near as another one, then in the order they had
            public int Compare(Batch a, Batch b)
            {
                int order = b.Near.CompareTo(a.Near);
                return order != 0 ? order : a.First.CompareTo(b.First);
            }
        }

        // what the things are drawn to before the colors are mixed
        private sealed class Stage : IDisposable
        {
            public int Width, Height;
            public RenderTargetView Seen, Near, SeenAdded, NearAdded, Line, Skin;
            public DepthStencilView Depth;
            public ShaderResourceView[] Drawn;
            public readonly List<IDisposable> Parts = new List<IDisposable>();

            // something is drawn there, or they are new. Otherwise they are still clear from the last picture
            public bool HasAdded = true, HasLines = true;

            public void Dispose() => Parts.ForEach(p => p.Dispose());
        }

        // 28 bytes for every pixel, so this is more than half a gigabyte
        public static bool HasRoomFor(double width, double height) => Math.Max(width, height) <= 16384 && width * height <= 20e6;

        private static readonly Color Sky = Color.FromRgb(0x2A, 0x30, 0x3C);

        [StructLayout(LayoutKind.Sequential)]
        private struct Settings
        {
            public float Width, Height, Sin, Cos;
            public float Cut, Lowest, FarNear, NearRange;
            public float Under, Meter, Samples, Shadow;

            // 1 through how far the eye is from the middle, and how near a thing can come to it. The first things are the ground,
            // drawn from both sides (0), from above (1), or without its edges too (2)
            public float Eye, Front, Grounds, GroundSide;
            public Row ViewX, ViewY, ViewNear, Ground, Sky;

            // where in the level the middle of the picture is
            public Row Middle;

            // the number of the thing that isn't cut off
            public Row Whole;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public Row[] Fills;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public Row[] Lines;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Row
        {
            public float X, Y, Z, W;

            public Row(double x, double y, double z, double w)
            {
                X = (float)x;
                Y = (float)y;
                Z = (float)z;
                W = (float)w;
            }

            public Row(Color color) : this(color.R / 255.0, color.G / 255.0, color.B / 255.0, 1)
            {
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Thing
        {
            public Row X, Y, Near;
            public uint Number;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GroundSquare
        {
            // X and Z of its corner, and 1 through its size
            public Row Area;

            // how many meters each of the textures goes over
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)] public Row[] Meters;
        }

        // where a wall goes through the cut
        [StructLayout(LayoutKind.Sequential)]
        private struct CutLine
        {
            public float X1, Z1, X2, Z2;
            public uint Number;
            public float Paint;
        }

        private readonly Device device;
        private readonly DeviceContext context;
        private readonly VertexShader thingVertex, skinVertex, rockVertex, lineVertex, screenVertex;
        private readonly PixelShader thingPixel, wholePixel, linePixel, colorPixel, plainPixel, skinPixel, wholeSkinPixel, holePixel, blackHolePixel, groundPixel, earthPixel, rockPixel, wholeRockPixel;
        private readonly InputLayout thingLayout, skinLayout, lineLayout;
        private readonly SamplerState skinSampler, coverSampler;
        private readonly RasterizerState bothSides;
        private readonly DepthStencilState nearest, noDepth;
        private readonly Dictionary<ModelShape, CardShape> shapes = new Dictionary<ModelShape, CardShape>();
        private readonly Dictionary<MapItem, float[]> cuts = new Dictionary<MapItem, float[]>();
        private double cutsAt = double.NaN;

        // the last ones, of the map and of its backdrop
        private readonly List<Stage> stages = new List<Stage>();
        private readonly List<Page> freePages = new List<Page>();
        private Stage stage;

        // how many pixels big a thing can be for each of the simpler models
        private static readonly int[] Cells = { 8, 16, 32, 64, 128 };

        // kept from picture to picture, new ones all the time would make the garbage collector busy
        private readonly List<Batch> batches = new List<Batch>();
        private readonly List<Batch> grounds = new List<Batch>();
        private readonly Stack<Batch> spare = new Stack<Batch>();
        private int[] levels = new int[0], batchOf = new int[0];
        private double[] nearOf = new double[0];

        // null for things without textures
        private CardSkins skins;
        private CardSkins.Skin[] skinOf = new CardSkins.Skin[0];
        private uint[] colorOf = new uint[0];
        private readonly long memory;
        private Thing[] things = new Thing[0];
        private uint[] looks = new uint[0];
        private CutLine[] lines = new CutLine[0];
        private Buffer places, lookBuffer, settingsBuffer, lineBuffer;
        private int lineRoom;
        private byte[] settingsData;
        private ShaderResourceView lookView;
        private int round;
        private long droppedAt, drawnAt, looked;

        // one pixel of each of the numbers of a page
        private readonly Texture2D[] pixels = new Texture2D[3];
        private readonly Query finished, clock, started, ended;
        private readonly CardWindow window;

        // set by the card when it is done, null where Windows can't do that
        private readonly AutoResetEvent done;
        private readonly SharpDX.DXGI.Device2 waker;
        private bool canWake;

        // the simpler models are made next to the drawing, some of them take long
        private readonly BlockingCollection<Simple> asked = new BlockingCollection<Simple>();
        private readonly ConcurrentQueue<Simple> made = new ConcurrentQueue<Simple>();

        // the card can only do one thing at a time
        private readonly object inUse = new object();
        private volatile bool isDisposed;

        // whether the window can show what is drawn from the card, without a copy in normal memory
        public bool CanShow { get; private set; }

        public string Name { get; private set; }

        // how many models still get their textures, and the megabytes of those that have them
        public int SkinsLeft => (skins?.Left ?? 0) + (skins?.Ground?.Left ?? 0);
        public long SkinMegabytes => (skins?.Bytes ?? 0) >> 20;

        // more textures are ready. Not on the thread of the window
        public event Action SkinsLoaded;

        public MapCard()
        {
            try
            {
                device = new Device(DriverType.Hardware, DeviceCreationFlags.BgraSupport, FeatureLevel.Level_11_0);
                context = device.ImmediateContext;
                // all at once. One that fails is tried again below, which says why
                Parallel.ForEach(ShaderNames, name =>
                {
                    try
                    {
                        Compile(name, name.EndsWith("Vertex") ? "vs_5_0" : "ps_5_0");
                    }
                    catch
                    {
                    }
                });
                byte[] thing = Compile("ThingVertex", "vs_5_0"), skin = Compile("SkinVertex", "vs_5_0"), cut = Compile("LineVertex", "vs_5_0");
                thingVertex = new VertexShader(device, thing);
                skinVertex = new VertexShader(device, skin);
                rockVertex = new VertexShader(device, Compile("RockVertex", "vs_5_0"));
                lineVertex = new VertexShader(device, cut);
                screenVertex = new VertexShader(device, Compile("ScreenVertex", "vs_5_0"));
                thingPixel = new PixelShader(device, Compile("ThingPixel", "ps_5_0"));
                wholePixel = new PixelShader(device, Compile("WholePixel", "ps_5_0"));
                linePixel = new PixelShader(device, Compile("LinePixel", "ps_5_0"));
                colorPixel = new PixelShader(device, Compile("ColorPixel", "ps_5_0"));
                plainPixel = new PixelShader(device, Compile("PlainPixel", "ps_5_0"));
                skinPixel = new PixelShader(device, Compile("SkinPixel", "ps_5_0"));
                wholeSkinPixel = new PixelShader(device, Compile("WholeSkinPixel", "ps_5_0"));
                holePixel = new PixelShader(device, Compile("HolePixel", "ps_5_0"));
                blackHolePixel = new PixelShader(device, Compile("BlackHolePixel", "ps_5_0"));
                groundPixel = new PixelShader(device, Compile("GroundPixel", "ps_5_0"));
                earthPixel = new PixelShader(device, Compile("EarthPixel", "ps_5_0"));
                rockPixel = new PixelShader(device, Compile("RockPixel", "ps_5_0"));
                wholeRockPixel = new PixelShader(device, Compile("WholeRockPixel", "ps_5_0"));
                InputElement[] elements =
                {
                    new InputElement("CORNER", 0, Format.R32G32B32_Float, 0, 0),
                    new InputElement("ROW", 0, Format.R32G32B32A32_Float, 0, 1, InputClassification.PerInstanceData, 1),
                    new InputElement("ROW", 1, Format.R32G32B32A32_Float, 16, 1, InputClassification.PerInstanceData, 1),
                    new InputElement("ROW", 2, Format.R32G32B32A32_Float, 32, 1, InputClassification.PerInstanceData, 1),
                    new InputElement("NUMBER", 0, Format.R32_UInt, 48, 1, InputClassification.PerInstanceData, 1)
                };
                thingLayout = new InputLayout(device, thing, elements);
                skinLayout = new InputLayout(device, skin, elements.Concat(new[] { new InputElement("SPOT", 0, Format.R32G32_Float, 12, 0) }).ToArray());
                skinSampler = new SamplerState(device, new SamplerStateDescription
                {
                    Filter = Filter.Anisotropic, MaximumAnisotropy = 4, AddressU = TextureAddressMode.Wrap, AddressV = TextureAddressMode.Wrap, AddressW = TextureAddressMode.Wrap, ComparisonFunction = Comparison.Never, MaximumLod = float.MaxValue
                });
                coverSampler = new SamplerState(device, new SamplerStateDescription
                {
                    Filter = Filter.Anisotropic, MaximumAnisotropy = 4, AddressU = TextureAddressMode.Clamp, AddressV = TextureAddressMode.Clamp, AddressW = TextureAddressMode.Clamp, ComparisonFunction = Comparison.Never, MaximumLod = float.MaxValue
                });
                lineLayout = new InputLayout(device, cut, new[]
                {
                    new InputElement("ENDS", 0, Format.R32G32B32A32_Float, 0, 0, InputClassification.PerInstanceData, 1),
                    new InputElement("NUMBER", 0, Format.R32_UInt, 16, 0, InputClassification.PerInstanceData, 1),
                    new InputElement("PAINT", 0, Format.R32_Float, 20, 0, InputClassification.PerInstanceData, 1)
                });
                bothSides = new RasterizerState(device, new RasterizerStateDescription { CullMode = CullMode.None, FillMode = FillMode.Solid, IsDepthClipEnabled = false });
                nearest = new DepthStencilState(device, new DepthStencilStateDescription { IsDepthEnabled = true, DepthWriteMask = DepthWriteMask.All, DepthComparison = Comparison.Greater });
                noDepth = new DepthStencilState(device, new DepthStencilStateDescription { IsDepthEnabled = false, DepthComparison = Comparison.Always });
                finished = new Query(device, new QueryDescription { Type = QueryType.Event });
                clock = new Query(device, new QueryDescription { Type = QueryType.TimestampDisjoint });
                started = new Query(device, new QueryDescription { Type = QueryType.Timestamp });
                ended = new Query(device, new QueryDescription { Type = QueryType.Timestamp });
                using (SharpDX.DXGI.Device dxgi = device.QueryInterface<SharpDX.DXGI.Device>())
                using (Adapter adapter = dxgi.Adapter)
                {
                    Name = adapter.Description.Description?.TrimEnd('\0', ' ');
                    memory = adapter.Description.DedicatedVideoMemory;
                }
                waker = device.QueryInterfaceOrNull<SharpDX.DXGI.Device2>();
                done = waker != null ? new AutoResetEvent(false) : null;
                canWake = waker != null;
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = new Texture2D(device, Readable(1, 1, NumberFormats[i]));
            }
            catch
            {
                Dispose();
                throw;
            }
            Task.Factory.StartNew(Simplify, TaskCreationOptions.LongRunning);
            try
            {
                window = new CardWindow(device);
                CanShow = true;
            }
            catch (Exception e)
            {
                CantShow(e);
            }
        }

        private void CantShow(Exception e)
        {
            CanShow = false;
            App.Logger.Log("Scenery Editor: the graphics card can't draw right into the window, so the map is copied there: {0}", e.Message);
        }

        // one that is missing here still works, it is only compiled alone
        private static readonly string[] ShaderNames =
        {
            "ThingVertex", "SkinVertex", "RockVertex", "LineVertex", "ScreenVertex", "ThingPixel", "WholePixel", "LinePixel", "ColorPixel", "PlainPixel", "SkinPixel", "WholeSkinPixel", "HolePixel", "BlackHolePixel",
            "GroundPixel", "EarthPixel", "RockPixel", "WholeRockPixel"
        };

        // the next Scenery Editor doesn't have to wait for them again
        private static readonly ConcurrentDictionary<string, byte[]> compiled = new ConcurrentDictionary<string, byte[]>();

        private static byte[] Compile(string name, string profile)
        {
            return compiled.GetOrAdd(name, n =>
            {
                using (CompilationResult result = ShaderBytecode.Compile(Shaders, n, profile, ShaderFlags.OptimizationLevel3))
                    return result.Bytecode?.Data ?? throw new InvalidOperationException(result.Message);
            });
        }

        // the textures of the game, with at most so many pixels on a side. 0 for none
        public void UseSkins(Level level, int sharpest)
        {
            lock (inUse)
            {
                if (isDisposed || (sharpest == 0 ? skins == null : skins != null && skins.Level == level && skins.Sharpest == sharpest))
                    return;
                DropSkins();
                if (sharpest == 0)
                    return;
                // the game or another program may need the card too
                skins = new CardSkins(device, level, sharpest, Math.Max(512L << 20, Math.Min(6L << 30, memory / 3)));
                skins.Loaded += () => SkinsLoaded?.Invoke();
            }
        }

        // the next picture is the one around the view
        public bool IsBackdrop { get; set; }

        public void DropSkins()
        {
            lock (inUse)
            {
                skins?.Dispose();
                skins = null;
            }
        }

        public Page Draw(MapView view, double pixels, int samples, double floor, double cut, double lowest, List<MapItem> items, MapPaint[] paints, bool[] isDim, Color ground, Color[] fills, Color[] lines, int groundSide, int whole)
        {
            int width = Math.Max(1, (int)Math.Ceiling(view.Size.Width * pixels)), height = Math.Max(1, (int)Math.Ceiling(view.Size.Height * pixels));
            lock (inUse)
            {
                if (isDisposed)
                    throw new ObjectDisposedException(nameof(MapCard));
                Page page = TakePage(width, height);
                try
                {
                    Draw(page, view, pixels, samples, floor, cut, lowest, items, paints, isDim, ground, fills, lines, groundSide, whole);
                    Stopwatch watch = Stopwatch.StartNew();
                    Finish(2000);
                    page.Waiting = watch.Elapsed.TotalMilliseconds;
                    page.Drawing = TimeOfCard();
                    return page;
                }
                catch
                {
                    page.Dispose();
                    throw;
                }
            }
        }

        private void Draw(Page page, MapView view, double pixels, int samples, double floor, double cut, double lowest, List<MapItem> items, MapPaint[] paints, bool[] isDim, Color ground, Color[] fills, Color[] lines, int groundSide, int whole)
        {
            int width = page.Width, height = page.Height;
            stage = StageOf(width * samples, height * samples);
            double perDip = pixels * samples, scale = view.Scale * perDip;
            long at = Stopwatch.GetTimestamp();
            LookAt(view, items, scale, samples, cut, lowest, groundSide, whole, out double farthest, out double range);
            page.Looking = Since(ref at);
            page.Batching = page.Placing = page.Calling = 0;
            Row viewX = RowOf(view, new Vector3D(1, 0, 0), scale), viewY = RowOf(view, new Vector3D(0, 1, 0), scale);
            Settings settings = new Settings
            {
                Width = width * samples, Height = height * samples, Sin = (float)view.TiltSin, Cos = (float)view.TiltCos,
                Cut = (float)Math.Min(1e9, (cut - view.Height) * scale), Lowest = (float)Math.Max(-1e9, (lowest - view.Height) * scale), FarNear = (float)farthest, NearRange = (float)range,
                Under = (float)(floor - view.Height), Meter = (float)scale, Samples = samples, Shadow = Math.Max(1, (int)(view.Eye == 0 ? 0.05 * scale : 2 * perDip)),
                Eye = view.Eye == 0 ? 0 : (float)(1 / (view.Eye * perDip)), Front = (float)view.Front, Grounds = paints.TakeWhile(p => p == MapPaint.Ground).Count(), GroundSide = groundSide, ViewNear = RowOf(view, new Vector3D(0, 0, 1), scale), Sky = new Row(Sky), Middle = new Row(view.Center.X, view.Height, view.Center.Y, 0),
                ViewX = viewX, ViewY = viewY, Ground = new Row(skins?.Ground?.Textures != null ? CutGround : ground), Whole = new Row { X = whole + 1 },
                Fills = fills.Select(c => new Row(c)).ToArray(), Lines = lines.Select(c => new Row(c)).ToArray()
            };
            // the middle of the window, not of the whole pixels
            settings.ViewX.W = (float)(view.Size.Width * perDip / 2);
            settings.ViewY.W = (float)(view.Size.Height * perDip / 2);

            context.Begin(clock);
            context.End(started);
            page.Things = items.Count;
            page.Triangles = 0;
            page.Locking = page.Copying = 0;
            try
            {
                Buffer constants = Constants(settings);
                context.VertexShader.SetConstantBuffer(0, constants);
                context.PixelShader.SetConstantBuffer(0, constants);
                context.Rasterizer.State = bothSides;
                context.Rasterizer.SetViewport(0, 0, width * samples, height * samples);
                context.OutputMerger.SetBlendState(null);

                page.Calling += Since(ref at);
                DrawThings(page, view, scale, settings, items, null, stage.Seen, stage.Near, stage.Skin);
                DrawThings(page, view, scale, settings, items, paints, stage.SeenAdded, stage.NearAdded);
                at = Stopwatch.GetTimestamp();
                DrawLines(view, cut, items, paints, whole);
                SetLooks(items, paints, isDim);
                context.OutputMerger.SetDepthStencilState(noDepth);
                context.OutputMerger.SetTargets((DepthStencilView)null, page.Targets);
                context.Rasterizer.SetViewport(0, 0, width, height);
                context.InputAssembler.InputLayout = null;
                context.InputAssembler.PrimitiveTopology = PrimitiveTopology.TriangleList;
                context.VertexShader.Set(screenVertex);
                context.PixelShader.Set(colorPixel);
                context.PixelShader.SetShaderResources(0, stage.Drawn);
                context.PixelShader.SetShaderResource(stage.Drawn.Length, lookView);
                context.Draw(3, 0);
                DropShapes(items);
                page.Calling += Since(ref at);
            }
            finally
            {
                context.End(ended);
                context.End(clock);
                context.ClearState();
            }
        }

        // where the ground is cut, next to the one with textures
        private static readonly Color CutGround = Color.FromRgb(0x2B, 0x28, 0x25);

        // a warm yellow that doesn't get dark on any side
        private const uint Flame = 1024 | 2048 | (22u << 11 | 36u << 5 | 7u) << 16;

        private void SetLooks(List<MapItem> items, MapPaint[] paints, bool[] isDim)
        {
            if (looks.Length < items.Count || lookView == null)
            {
                looks = new uint[Math.Max(1024, items.Count * 5 / 4)];
                lookView?.Dispose();
                lookView = null;
                lookBuffer?.Dispose();
                lookBuffer = null;
                lookBuffer = new Buffer(device, looks.Length * 4, ResourceUsage.Dynamic, BindFlags.ShaderResource, CpuAccessFlags.Write, ResourceOptionFlags.None, 0);
                lookView = new ShaderResourceView(device, lookBuffer, new ShaderResourceViewDescription
                {
                    Format = Format.R32_UInt, Dimension = ShaderResourceViewDimension.Buffer, Buffer = new ShaderResourceViewDescription.BufferResource { ElementCount = looks.Length }
                });
            }
            for (int i = 0; i < items.Count; i++)
                looks[i] = (uint)paints[i] | (isDim[i] ? 256u : 0) | (items[i].IsHuge ? 512u : 0) | (items[i].IsFlame ? Flame : colorOf[i] != 0 ? 1024u | colorOf[i] << 16 : 0) | (items[i].IsPlant ? 2048u : 0) | (items[i].IsLand ? 4096u : 0);
            Write(lookBuffer, looks, items.Count);
        }

        private void Write<T>(Buffer to, T[] data, int count) where T : struct
        {
            SharpDX.DataBox box = context.MapSubresource(to, 0, MapMode.WriteDiscard, MapFlags.None);
            SharpDX.Utilities.Write(box.DataPointer, data, 0, count);
            context.UnmapSubresource(to, 0);
        }

        private static T Keep<T>(List<IDisposable> used, T resource) where T : IDisposable
        {
            used.Add(resource);
            return resource;
        }

        private static double Since(ref long at)
        {
            long now = Stopwatch.GetTimestamp();
            double milliseconds = (now - at) * 1000.0 / Stopwatch.Frequency;
            at = now;
            return milliseconds;
        }

        // the settings of a picture, in the same buffer every time
        private Buffer Constants(Settings settings)
        {
            if (settingsData == null)
                settingsData = new byte[Marshal.SizeOf<Settings>()];
            GCHandle pinned = GCHandle.Alloc(settingsData, GCHandleType.Pinned);
            try
            {
                Marshal.StructureToPtr(settings, pinned.AddrOfPinnedObject(), false);
                if (settingsBuffer == null)
                    settingsBuffer = new Buffer(device, settingsData.Length, ResourceUsage.Default, BindFlags.ConstantBuffer, CpuAccessFlags.None, ResourceOptionFlags.None, 0);
                context.UpdateSubresource(new SharpDX.DataBox(pinned.AddrOfPinnedObject()), settingsBuffer);
            }
            finally
            {
                pinned.Free();
            }
            return settingsBuffer;
        }

        private Buffer ConstantsOf<T>(T values) where T : struct
        {
            byte[] data = new byte[Marshal.SizeOf<T>()];
            GCHandle pinned = GCHandle.Alloc(data, GCHandleType.Pinned);
            Marshal.StructureToPtr(values, pinned.AddrOfPinnedObject(), false);
            pinned.Free();
            return Buffer.Create(device, BindFlags.ConstantBuffer, data);
        }

        #region -- Things --

        // how a direction of the level goes over the screen, right, down or towards the eye
        private static Row RowOf(MapView view, Vector3D axis, double scale)
        {
            System.Windows.Vector right = MapView.Turn(new System.Windows.Vector(1, 0), view.Angle), down = MapView.Turn(new System.Windows.Vector(0, 1), view.Angle);
            double x = axis.X * right.X + axis.Y * right.Y * view.TiltCos + axis.Z * right.Y * view.TiltSin;
            double y = axis.Y * -view.TiltSin + axis.Z * view.TiltCos;
            double z = axis.X * down.X + axis.Y * down.Y * view.TiltCos + axis.Z * down.Y * view.TiltSin;
            return new Row(x * scale, y * scale, z * scale, 0);
        }

        // how near the things are, and how simple the model of each can be
        private void LookAt(MapView view, List<MapItem> items, double scale, int samples, double cut, double lowest, int groundSide, int whole, out double farthest, out double range)
        {
            if (levels.Length < items.Count)
            {
                levels = new int[items.Count * 5 / 4];
                batchOf = new int[levels.Length];
                skinOf = new CardSkins.Skin[levels.Length];
                colorOf = new uint[levels.Length];
                nearOf = new double[levels.Length];
            }
            skins?.StartPicture(IsBackdrop);
            Row toEye = RowOf(view, new Vector3D(0, 0, 1), scale);
            double low = double.MaxValue, high = double.MinValue, perNear = view.Eye == 0 ? 0 : view.Scale / (view.Eye * scale);
            double centerX = view.Center.X, centerY = view.Height, centerZ = view.Center.Y;
            double eyeX = toEye.X, eyeY = toEye.Y, eyeZ = toEye.Z, reachX = Math.Abs(toEye.X), reachY = Math.Abs(toEye.Y), reachZ = Math.Abs(toEye.Z);
            for (int i = 0; i < items.Count; i++)
            {
                MapItem item = items[i];
                Rect3D box = item.Bounds;
                double middle = (box.X + box.SizeX / 2 - centerX) * eyeX + (box.Y + box.SizeY / 2 - centerY) * eyeY + (box.Z + box.SizeZ / 2 - centerZ) * eyeZ;
                double reach = (box.SizeX * reachX + box.SizeY * reachY + box.SizeZ * reachZ) / 2;
                low = Math.Min(low, middle - reach);
                high = Math.Max(high, middle + reach);
                nearOf[i] = middle + reach;

                int level = Cells.Length;
                double depth = 1 - (middle + reach) * perNear, size = item.Size * scale / samples;
                // the tiles of the ground have to fit together
                if (depth > 0 && !item.IsGround)
                {
                    while (level > 0 && size <= Cells[level - 1] * depth)
                        level--;
                }
                colorOf[i] = 0;
                skinOf[i] = item.IsGround ? null : skins?.Find(item, depth > 0 ? size / depth : double.MaxValue, out colorOf[i]);
                bool isWhole = i == whole || (item.IsGround ? groundSide == 0 : box.Y >= lowest) && box.Y + box.SizeY <= cut;
                levels[i] = level * 2 + (isWhole ? 1 : 0);
            }
            skins?.EndPicture();
            farthest = items.Count != 0 ? low - 1 : 0;
            range = items.Count != 0 ? high - low + 2 : 1;
        }

        // all things, or only the added ones when there are paints
        private void DrawThings(Page page, MapView view, double scale, Settings settings, List<MapItem> items, MapPaint[] paints, RenderTargetView numbers, RenderTargetView nears, RenderTargetView skin = null)
        {
            long at = Stopwatch.GetTimestamp();
            FindBatches(items, paints);
            page.Batching += Since(ref at);
            // most of the time nothing is added, then they are still clear from the last picture
            bool isAdded = paints != null;
            if (!isAdded || batches.Count != 0 || stage.HasAdded)
            {
                if (skin != null)
                    context.ClearRenderTargetView(skin, new SharpDX.Mathematics.Interop.RawColor4(0, 0, 0, 0));
                context.ClearRenderTargetView(numbers, new SharpDX.Mathematics.Interop.RawColor4(0, 0, 0, 0));
                context.ClearRenderTargetView(nears, new SharpDX.Mathematics.Interop.RawColor4(float.MinValue, 0, 0, 0));
                context.ClearDepthStencilView(stage.Depth, DepthStencilClearFlags.Depth, 0, 0);
            }
            if (isAdded)
                stage.HasAdded = batches.Count != 0;
            page.Calling += Since(ref at);
            if (batches.Count == 0)
                return;

            int count = 0;
            foreach (Batch batch in batches)
            {
                batch.First = count;
                count += batch.Count;
                batch.Count = 0;
            }
            if (things.Length < count || places == null)
            {
                things = new Thing[Math.Max(1024, count * 5 / 4)];
                places?.Dispose();
                places = null;
                places = new Buffer(device, things.Length * Marshal.SizeOf<Thing>(), ResourceUsage.Dynamic, BindFlags.VertexBuffer, CpuAccessFlags.Write, ResourceOptionFlags.None, 0);
            }
            Row toEye = RowOf(view, new Vector3D(0, 0, 1), scale), viewX = settings.ViewX, viewY = settings.ViewY;
            double centerX = view.Center.X, centerY = view.Height, centerZ = view.Center.Y;
            Thing[] rows = things;
            int[] batchOfThing = batchOf;
            for (int i = 0; i < items.Count; i++)
            {
                if (batchOfThing[i] < 0)
                    continue;
                Batch batch = batches[batchOfThing[i]];
                MapItem item = items[i];
                Matrix3D m = item.Place;
                // read once, a Matrix3D checks itself every time one of its numbers is asked for
                double m11 = m.M11, m12 = m.M12, m13 = m.M13, m21 = m.M21, m22 = m.M22, m23 = m.M23, m31 = m.M31, m32 = m.M32, m33 = m.M33;
                double x = m.OffsetX - centerX, y = m.OffsetY - centerY, z = m.OffsetZ - centerZ;
                ref Thing thing = ref rows[batch.First + batch.Count++];
                thing.X = new Row(m11 * viewX.X + m12 * viewX.Y + m13 * viewX.Z, m21 * viewX.X + m22 * viewX.Y + m23 * viewX.Z, m31 * viewX.X + m32 * viewX.Y + m33 * viewX.Z, x * viewX.X + y * viewX.Y + z * viewX.Z + viewX.W);
                thing.Y = new Row(m11 * viewY.X + m12 * viewY.Y + m13 * viewY.Z, m21 * viewY.X + m22 * viewY.Y + m23 * viewY.Z, m31 * viewY.X + m32 * viewY.Y + m33 * viewY.Z, x * viewY.X + y * viewY.Y + z * viewY.Z + viewY.W);
                thing.Near = new Row(m11 * toEye.X + m12 * toEye.Y + m13 * toEye.Z, m21 * toEye.X + m22 * toEye.Y + m23 * toEye.Z, m31 * toEye.X + m32 * toEye.Y + m33 * toEye.Z, x * toEye.X + y * toEye.Y + z * toEye.Z + 0);
                thing.Number = (uint)i + 1 | (item.Finish != null ? 1u << 23 : 0);
            }
            Write(places, things, count);
            page.Placing += Since(ref at);

            context.OutputMerger.SetDepthStencilState(nearest);
            context.OutputMerger.SetTargets(stage.Depth, skin != null ? new[] { numbers, nears, skin } : new[] { numbers, nears });
            context.InputAssembler.PrimitiveTopology = PrimitiveTopology.TriangleList;
            context.InputAssembler.SetVertexBuffers(1, new VertexBufferBinding(places, Marshal.SizeOf<Thing>(), 0));
            context.PixelShader.SetSampler(0, skinSampler);
            // the card can leave out what is hidden behind whole things without looking at every pixel
            foreach (bool isWhole in new[] { true, false })
            {
                DrawSkins(page, isWhole);
                context.InputAssembler.InputLayout = thingLayout;
                context.VertexShader.Set(thingVertex);
                context.PixelShader.Set(isWhole ? wholePixel : thingPixel);
                foreach (Batch batch in batches)
                {
                    if (batch.IsWhole != isWhole || batch.Skin != null || skin != null && batch.Ground != null)
                        continue;
                    int corners = batch.Shape.Counts[batch.Level];
                    context.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(batch.Shape.Corners[batch.Level], 12, 0));
                    context.DrawInstanced(corners, batch.Count, 0, batch.First);
                    page.Triangles += (long)corners / 3 * batch.Count;
                }
                // its pixels cost the most, and much of it is behind the castle
                if (isWhole && skin != null)
                    DrawGround(page);
            }
            page.Calling += Since(ref at);
        }

        private void DrawGround(Page page)
        {
            ShaderResourceView[] textures = skins?.Ground?.Textures;
            grounds.Clear();
            foreach (Batch batch in batches)
            {
                if (batch.Ground != null)
                    grounds.Add(batch);
            }
            if (textures == null || grounds.Count == 0)
                return;
            // near to far, then the card doesn't color in what ends up behind a hill
            grounds.Sort(NearestFirst.Order);
            context.InputAssembler.InputLayout = thingLayout;
            context.VertexShader.Set(thingVertex);
            context.PixelShader.SetSampler(1, coverSampler);
            context.PixelShader.SetShaderResources(9, textures);
            foreach (Batch batch in grounds)
            {
                batch.Ground.Constants = batch.Ground.Constants ?? ConstantsOf(SquareOf(batch.Ground.Area));
                context.PixelShader.SetConstantBuffer(1, batch.Ground.Constants);
                context.PixelShader.Set(batch.Ground.HasEarth ? earthPixel : groundPixel);
                context.PixelShader.SetShaderResource(8, batch.Ground.View);
                int corners = batch.Shape.Counts[batch.Level];
                context.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(batch.Shape.Corners[batch.Level], 12, 0));
                context.DrawInstanced(corners, batch.Count, 0, batch.First);
                page.Triangles += (long)corners / 3 * batch.Count;
            }
        }

        private GroundSquare SquareOf(Rect area)
        {
            float[] meters = skins.Ground.Meters.Concat(new float[8]).ToArray();
            return new GroundSquare { Area = new Row(area.X, area.Y, 1 / area.Width, 0), Meters = new[] { new Row(meters[0], meters[1], meters[2], meters[3]), new Row(meters[4], meters[5], meters[6], meters[7]) } };
        }

        private PixelShader PixelOf(CardSkins.Part part, bool isWhole)
        {
            if (part.Texture == null)
                return plainPixel;
            if (part.HasHoles)
                return part.HasBlackHoles ? blackHolePixel : holePixel;
            if (part.IsSnowy)
                return isWhole ? wholeRockPixel : rockPixel;
            return isWhole ? wholeSkinPixel : skinPixel;
        }

        private void DrawSkins(Page page, bool isWhole)
        {
            context.InputAssembler.InputLayout = skinLayout;
            // setting a shader or texture the card already has costs as much as a new one
            VertexShader vertex = null;
            PixelShader pixel = null;
            ShaderResourceView texture = null;
            bool hasTexture = false;
            foreach (bool hasHoles in new[] { false, true })
            {
                foreach (Batch batch in batches)
                {
                    if (batch.Skin == null || batch.IsWhole != isWhole)
                        continue;
                    bool isBound = false;
                    foreach (CardSkins.Part part in batch.Level == 0 ? batch.Skin.Coarse : batch.Skin.Fine)
                    {
                        if (part.HasHoles != hasHoles)
                            continue;
                        if (!isBound)
                            context.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(batch.Skin.Corners, Marshal.SizeOf<ModelSkin.Corner>(), 0));
                        isBound = true;
                        VertexShader partVertex = part.IsSnowy ? rockVertex : skinVertex;
                        if (!ReferenceEquals(partVertex, vertex))
                            context.VertexShader.Set(vertex = partVertex);
                        PixelShader partPixel = PixelOf(part, isWhole);
                        if (!ReferenceEquals(partPixel, pixel))
                            context.PixelShader.Set(pixel = partPixel);
                        if (!hasTexture || !ReferenceEquals(part.Texture, texture))
                            context.PixelShader.SetShaderResource(7, texture = part.Texture);
                        hasTexture = true;
                        context.DrawInstanced(part.Count, batch.Count, part.First, batch.First);
                        page.Triangles += (long)part.Count / 3 * batch.Count;
                    }
                }
            }
        }

        private void FindBatches(List<MapItem> items, MapPaint[] paints)
        {
            foreach (Batch old in batches)
            {
                old.Shape = null;
                old.Skin = null;
                old.Ground = null;
                spare.Push(old);
            }
            batches.Clear();
            round++;
            TakeSimpler();
            for (int i = 0; i < items.Count; i++)
            {
                batchOf[i] = -1;
                if (paints != null && paints[i] < MapPaint.Added)
                    continue;
                if (skinOf[i] != null)
                {
                    AddToBatch(i, skinOf[i]);
                    continue;
                }
                ModelShape model = items[i].Shape;
                if (!shapes.TryGetValue(model, out CardShape shape))
                {
                    shapes[model] = shape = new CardShape();
                    shape.Counts[Cells.Length] = model.Corners.Length / 3;
                    shape.Corners[Cells.Length] = Buffer.Create(device, BindFlags.VertexBuffer, model.Corners);
                }
                if (shape.Round != round)
                    Array.Clear(shape.Batches, 0, shape.Batches.Length);
                shape.Round = round;
                shape.Used = looked;

                int level = levels[i] / 2;
                if (shape.Counts[level] == 0 && level < Cells.Length)
                {
                    shape.Counts[level] = -1;
                    if (model.Corners.Length >= 100 * 9)
                        asked.Add(new Simple { Shape = shape, Model = model, Level = level });
                }
                if (shape.Counts[level] <= 0)
                    level = Cells.Length;
                int kind = level * 2 + levels[i] % 2;
                if (shape.Batches[kind] == 0)
                {
                    Batch batch = NewBatch(level, levels[i] % 2 != 0);
                    batch.Shape = shape;
                    batch.Ground = items[i].IsGround && paints == null ? skins?.Ground?.Find(items[i].Ground) : null;
                    shape.Batches[kind] = batches.Count;
                }
                batchOf[i] = shape.Batches[kind] - 1;
                Batch found = batches[batchOf[i]];
                found.Count++;
                if (found.Ground != null && nearOf[i] > found.Near)
                    found.Near = nearOf[i];
            }
        }

        // thousands for every picture, so the ones of the last picture are used again
        private Batch NewBatch(int level, bool isWhole)
        {
            Batch batch = spare.Count != 0 ? spare.Pop() : new Batch();
            batch.Level = level;
            batch.IsWhole = isWhole;
            batch.Count = 0;
            batch.First = 0;
            batch.Near = double.MinValue;
            batches.Add(batch);
            return batch;
        }

        private void AddToBatch(int i, CardSkins.Skin skin)
        {
            if (skin.Round != round)
                Array.Clear(skin.Batches, 0, skin.Batches.Length);
            skin.Round = round;
            // the simpler one where the plain model would be a simpler one too
            int level = levels[i] / 2 == Cells.Length ? 1 : 0, kind = level * 2 + levels[i] % 2;
            if (skin.Batches[kind] == 0)
            {
                NewBatch(level, levels[i] % 2 != 0).Skin = skin;
                skin.Batches[kind] = batches.Count;
            }
            batchOf[i] = skin.Batches[kind] - 1;
            batches[batchOf[i]].Count++;
        }

        private void Simplify()
        {
            foreach (Simple simple in asked.GetConsumingEnumerable())
            {
                if (isDisposed)
                    return;
                float[] corners = simple.Model.Simpler(Cells[simple.Level]);
                if (corners.Length == 0 || corners.Length > simple.Model.Corners.Length * 0.8)
                    continue;
                simple.Corners = corners;
                made.Enqueue(simple);
            }
        }

        // the ones that are ready, a few for each picture
        private void TakeSimpler()
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 1 && made.TryDequeue(out Simple simple))
            {
                if (!shapes.TryGetValue(simple.Model, out CardShape shape) || shape != simple.Shape)
                    continue;
                shape.Corners[simple.Level] = Buffer.Create(device, BindFlags.VertexBuffer, simple.Corners);
                shape.Counts[simple.Level] = simple.Corners.Length / 3;
            }
        }

        // those of other rooms and older projects would pile up. What was in view in the last minute of looking around stays, or looking away and back would make them all again
        private void DropShapes(List<MapItem> items)
        {
            long now = Stopwatch.GetTimestamp();
            // a pause doesn't count, or the first picture after one would drop all that it doesn't show
            looked += Math.Min(now - drawnAt, Stopwatch.Frequency / 4);
            drawnAt = now;
            if (shapes.Count < 1000 || now - droppedAt < Stopwatch.Frequency * 5)
                return;
            droppedAt = now;
            // things drawn with their textures are in view too
            HashSet<ModelShape> drawn = new HashSet<ModelShape>();
            foreach (MapItem item in items)
            {
                if (drawn.Add(item.Shape) && shapes.TryGetValue(item.Shape, out CardShape inView))
                    inView.Used = looked;
            }
            if (shapes.Count < drawn.Count * 2)
                return;
            List<ModelShape> old = null;
            foreach (KeyValuePair<ModelShape, CardShape> shape in shapes)
            {
                if (looked - shape.Value.Used > Stopwatch.Frequency * 60)
                    (old ?? (old = new List<ModelShape>())).Add(shape.Key);
            }
            if (old == null)
                return;
            foreach (ModelShape shape in old)
            {
                shapes[shape].Dispose();
                shapes.Remove(shape);
            }
        }

        #endregion

        #region -- Lines --

        private void DrawLines(MapView view, double cut, List<MapItem> items, MapPaint[] paints, int whole)
        {
            if (cutsAt != cut || cuts.Count > 20000)
                cuts.Clear();
            cutsAt = cut;
            int count = 0;
            double centerX = view.Center.X, centerZ = view.Center.Y;
            // from below the cut they would show through everything
            bool isOver = view.RiseOver(cut) > 0;
            for (int i = 0; isOver && i < items.Count; i++)
            {
                if (i == whole || paints[i] <= MapPaint.Floor || skinOf[i] != null && items[i].IsPlant || items[i].Top <= cut || items[i].Floor >= cut)
                    continue;
                if (!cuts.TryGetValue(items[i], out float[] ends))
                    cuts[items[i]] = ends = CutOf(items[i], cut);
                if (lines.Length < count + ends.Length / 4)
                    Array.Resize(ref lines, Math.Max(1024, (count + ends.Length / 4) * 5 / 4));
                Matrix3D place = items[i].Place;
                double x = place.OffsetX, z = place.OffsetZ;
                for (int e = 0; e < ends.Length; e += 4)
                {
                    lines[count++] = new CutLine
                    {
                        X1 = (float)(ends[e] + x - centerX), Z1 = (float)(ends[e + 1] + z - centerZ), X2 = (float)(ends[e + 2] + x - centerX), Z2 = (float)(ends[e + 3] + z - centerZ),
                        Number = (uint)i + 1, Paint = (float)paints[i]
                    };
                }
            }
            if (count == 0 && !stage.HasLines)
                return;
            context.ClearRenderTargetView(stage.Line, new SharpDX.Mathematics.Interop.RawColor4(0, 0, 0, 0));
            stage.HasLines = count != 0;
            if (count == 0)
                return;
            context.ClearDepthStencilView(stage.Depth, DepthStencilClearFlags.Depth, 0, 0);
            if (lineRoom < count || lineBuffer == null)
            {
                lineBuffer?.Dispose();
                lineBuffer = null;
                lineRoom = lines.Length;
                lineBuffer = new Buffer(device, lineRoom * Marshal.SizeOf<CutLine>(), ResourceUsage.Dynamic, BindFlags.VertexBuffer, CpuAccessFlags.Write, ResourceOptionFlags.None, 0);
            }
            Write(lineBuffer, lines, count);
            context.OutputMerger.SetDepthStencilState(nearest);
            context.OutputMerger.SetTargets(stage.Depth, stage.Line);
            context.InputAssembler.InputLayout = lineLayout;
            context.InputAssembler.PrimitiveTopology = PrimitiveTopology.TriangleStrip;
            context.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(lineBuffer, Marshal.SizeOf<CutLine>(), 0));
            context.VertexShader.Set(lineVertex);
            context.PixelShader.Set(linePixel);
            context.DrawInstanced(4, count, 0, 0);
        }

        // X and Z of both ends of every line, from where the thing stands
        private static float[] CutOf(MapItem item, double cut)
        {
            List<float> ends = new List<float>();
            float[] c = item.Shape.Corners;
            Matrix3D m = item.Place;
            m.OffsetX = m.OffsetZ = 0;
            m.OffsetY -= cut;
            Point3D[] p = new Point3D[3];
            for (int i = 0; i < c.Length; i += 9)
            {
                for (int k = 0; k < 3; k++)
                    p[k] = m.Transform(new Point3D(c[i + k * 3], c[i + k * 3 + 1], c[i + k * 3 + 2]));
                if (p[0].Y > 0 == p[1].Y > 0 && p[1].Y > 0 == p[2].Y > 0)
                    continue;
                for (int k = 0; k < 3; k++)
                {
                    Point3D from = p[k], to = p[(k + 1) % 3];
                    if (from.Y > 0 == to.Y > 0)
                        continue;
                    double part = -from.Y / (to.Y - from.Y);
                    ends.Add((float)(from.X + (to.X - from.X) * part));
                    ends.Add((float)(from.Z + (to.Z - from.Z) * part));
                }
            }
            return ends.ToArray();
        }

        #endregion

        #region -- Pages --

        private static readonly Format[] NumberFormats = { Format.R32_UInt, Format.R32_UInt, Format.R32_Float };

        // in steps, or a window that gets resized would need new ones for every pixel
        private static int RoomFor(int size) => Math.Max(size, Math.Min(16384, (size + 127) / 128 * 128));

        private Stage StageOf(int width, int height)
        {
            width = RoomFor(width);
            height = RoomFor(height);
            Stage found = stages.Find(s => s.Width == width && s.Height == height);
            stages.Remove(found);
            while (stages.Count > 1)
            {
                stages[0].Dispose();
                stages.RemoveAt(0);
            }
            if (found == null)
            {
                found = new Stage { Width = width, Height = height };
                try
                {
                    List<ShaderResourceView> views = new List<ShaderResourceView>();
                    found.Seen = Target(found, Format.R32_UInt, views);
                    found.Near = Target(found, Format.R32_Float, views);
                    found.SeenAdded = Target(found, Format.R32_UInt, views);
                    found.NearAdded = Target(found, Format.R32_Float, views);
                    found.Line = Target(found, Format.R32_UInt, views);
                    found.Skin = Target(found, Format.R8G8B8A8_UNorm, views);
                    found.Drawn = views.ToArray();
                    found.Depth = Keep(found.Parts, new DepthStencilView(device, Keep(found.Parts, new Texture2D(device, Sized(width, height, Format.D32_Float, BindFlags.DepthStencil)))));
                }
                catch
                {
                    found.Dispose();
                    throw;
                }
            }
            stages.Add(found);
            return found;
        }

        private RenderTargetView Target(Stage of, Format format, List<ShaderResourceView> views)
        {
            Texture2D texture = Keep(of.Parts, new Texture2D(device, Sized(of.Width, of.Height, format, BindFlags.RenderTarget | BindFlags.ShaderResource)));
            views.Add(Keep(of.Parts, new ShaderResourceView(device, texture)));
            return Keep(of.Parts, new RenderTargetView(device, texture));
        }

        private static Texture2DDescription Sized(int width, int height, Format format, BindFlags flags)
        {
            return new Texture2DDescription { Width = width, Height = height, MipLevels = 1, ArraySize = 1, Format = format, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = flags };
        }

        private static Texture2DDescription Readable(int width, int height, Format format)
        {
            Texture2DDescription description = Sized(width, height, format, BindFlags.None);
            description.Usage = ResourceUsage.Staging;
            description.CpuAccessFlags = CpuAccessFlags.Read;
            return description;
        }

        private Page TakePage(int width, int height)
        {
            int roomWidth = RoomFor(width), roomHeight = RoomFor(height);
            lock (freePages)
            {
                Page free = freePages.Find(p => p.RoomWidth == roomWidth && p.RoomHeight == roomHeight);
                if (free != null)
                {
                    freePages.Remove(free);
                    free.Width = width;
                    free.Height = height;
                    return free;
                }
            }
            List<IDisposable> made = new List<IDisposable>();
            try
            {
                Texture2D[] parts = new[] { Format.B8G8R8A8_UNorm }.Concat(NumberFormats).Select(f => Keep(made, new Texture2D(device, Sized(roomWidth, roomHeight, f, BindFlags.RenderTarget)))).ToArray();
                RenderTargetView[] targets = parts.Select(p => Keep(made, new RenderTargetView(device, p))).ToArray();
                return new Page { Card = this, Width = width, Height = height, RoomWidth = roomWidth, RoomHeight = roomHeight, Color = parts[0], Numbers = parts.Skip(1).ToArray(), Targets = targets };
            }
            catch
            {
                made.ForEach(m => m.Dispose());
                throw;
            }
        }

        // one is kept for the map and one for its backdrop
        private void Return(Page page)
        {
            lock (freePages)
            {
                freePages.Add(page);
                while (freePages.Count > (isDisposed ? 0 : 2))
                {
                    freePages[0].Dispose();
                    freePages.RemoveAt(0);
                }
            }
        }

        [DllImport("kernel32.dll")]
        private static extern uint WaitForSingleObject(SafeHandle handle, uint milliseconds);

        private bool CanWake()
        {
            if (!canWake)
                return false;
            // the last time may have been over before anyone waited for it
            done.Reset();
            try
            {
                waker.EnqueueSetEvent(done.SafeWaitHandle.DangerousGetHandle());
            }
            catch (SharpDX.SharpDXException)
            {
                canWake = false;
            }
            return canWake;
        }

        private void Finish(int longest)
        {
            context.End(finished);
            bool isAsleep = CanWake();
            if (!isAsleep)
                context.Flush();
            Stopwatch watch = Stopwatch.StartNew();
            long nap = 10;
            while (!context.IsDataAvailable(finished) && watch.ElapsedMilliseconds < longest)
            {
                if (isAsleep)
                {
                    // WaitOne would let the window do other things in the middle of this
                    isAsleep = WaitForSingleObject(done.SafeWaitHandle, 50) == 258;
                    nap = watch.ElapsedMilliseconds + 10;
                    device.DeviceRemovedReason.CheckError();
                }
                // a sleep can take 15 ms
                else if (watch.ElapsedMilliseconds < nap)
                    Thread.Yield();
                else
                {
                    device.DeviceRemovedReason.CheckError();
                    Thread.Sleep(1);
                }
            }
            device.DeviceRemovedReason.CheckError();
        }

        private double TimeOfCard()
        {
            bool isKnown = context.GetData(clock, AsynchronousFlags.DoNotFlush, out QueryDataTimestampDisjoint time) & context.GetData(started, AsynchronousFlags.DoNotFlush, out long from) & context.GetData(ended, AsynchronousFlags.DoNotFlush, out long to);
            return isKnown && !time.Disjoint && time.Frequency > 0 ? (to - from) * 1000.0 / time.Frequency : 0;
        }

        public int[] ReadColors(Page page)
        {
            lock (inUse)
            {
                int[] colors = new int[page.Width * page.Height];
                using (Texture2D copy = new Texture2D(device, Readable(page.Width, page.Height, Format.B8G8R8A8_UNorm)))
                {
                    context.CopySubresourceRegion(page.Color, 0, new ResourceRegion(0, 0, 0, page.Width, page.Height, 1), copy, 0);
                    SharpDX.DataBox box = context.MapSubresource(copy, 0, MapMode.Read, MapFlags.None);
                    for (int y = 0; y < page.Height; y++)
                        Marshal.Copy(box.DataPointer + y * box.RowPitch, colors, y * page.Width, page.Width);
                    context.UnmapSubresource(copy, 0);
                }
                return colors;
            }
        }

        // the numbers of one pixel, false when the card is gone
        public bool Read(Page page, int x, int y, out int seen, out int seenAdded, out float near)
        {
            seen = seenAdded = 0;
            near = float.MinValue;
            lock (inUse)
            {
                if (isDisposed)
                    return false;
                try
                {
                    for (int i = 0; i < pixels.Length; i++)
                        context.CopySubresourceRegion(page.Numbers[i], 0, new ResourceRegion(x, y, 0, x + 1, y + 1, 1), pixels[i], 0);
                    int[] numbers = pixels.Select(p =>
                    {
                        int number = Marshal.ReadInt32(context.MapSubresource(p, 0, MapMode.Read, MapFlags.None).DataPointer);
                        context.UnmapSubresource(p, 0);
                        return number;
                    }).ToArray();
                    seen = numbers[0];
                    seenAdded = numbers[1];
                    near = BitConverter.ToSingle(BitConverter.GetBytes(numbers[2]), 0);
                    return true;
                }
                catch (SharpDX.SharpDXException)
                {
                    return false;
                }
            }
        }

        // puts the page into the image, which takes shown from there. False when that can't be done
        public bool Show(Page page, D3DImage image, ref CardWindow.Picture shown, bool isNew)
        {
            lock (inUse)
            {
                if (isDisposed || !CanShow)
                    return false;
                try
                {
                    if (isNew)
                    {
                        shown?.Dispose();
                        shown = null;
                        shown = window.Create(page.Width, page.Height);
                    }
                    Stopwatch watch = Stopwatch.StartNew();
                    image.Lock();
                    page.Locking = watch.Elapsed.TotalMilliseconds;
                    try
                    {
                        context.CopySubresourceRegion(page.Color, 0, new ResourceRegion(0, 0, 0, page.Width, page.Height, 1), shown.Texture, 0);
                        Finish(200);
                        if (isNew)
                            image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, shown.Surface, true);
                        image.AddDirtyRect(new Int32Rect(0, 0, page.Width, page.Height));
                    }
                    finally
                    {
                        image.Unlock();
                    }
                    return true;
                }
                catch (Exception e)
                {
                    CantShow(e);
                    return false;
                }
            }
        }

        #endregion

        public void Dispose()
        {
            lock (inUse)
            {
                isDisposed = true;
                DropSkins();
                asked.CompleteAdding();
                lock (freePages)
                {
                    freePages.ForEach(p => p.Dispose());
                    freePages.Clear();
                }
                stages.ForEach(s => s.Dispose());
                stages.Clear();
                foreach (CardShape shape in shapes.Values)
                    shape.Dispose();
                shapes.Clear();
                window?.Dispose();
                foreach (Texture2D pixel in pixels)
                    pixel?.Dispose();
                foreach (IDisposable part in new IDisposable[] { lookView, lookBuffer, settingsBuffer, places, lineBuffer, finished, clock, started, ended, waker, done, thingVertex, skinVertex, lineVertex, screenVertex, thingPixel, wholePixel, linePixel, colorPixel, plainPixel, skinPixel, wholeSkinPixel, holePixel, blackHolePixel, groundPixel, earthPixel, rockVertex, rockPixel, wholeRockPixel, thingLayout, skinLayout, lineLayout, skinSampler, coverSampler, bothSides, nearest, noDepth, context, device })
                    part?.Dispose();
            }
        }

        // keep in step with Fill, DrawCut and ColorAt in MapPicture
        private const string Shaders = @"
cbuffer Settings : register(b0)
{
    float Width, Height, Sin, Cos;
    float Cut, Lowest, FarNear, NearRange;
    float Under, Meter, Samples, Shadow;
    float Eye, Front, Grounds, GroundSide;
    float4 ViewX, ViewY, ViewNear, Ground, Sky, Middle, Whole;
    float4 Fills[8];
    float4 Lines[8];
};

float4 OnScreen(float x, float y, float depth)
{
    return float4(x / Width * 2 - 1, 1 - y / Height * 2, depth, 1);
}

// how far from the eye, 1 is as far as the middle
float DepthAt(float near)
{
    return 1 - near * Eye;
}

float HeightAt(float y, float near)
{
    return near * Cos - (y - ViewY.w) * DepthAt(near) * Sin;
}

struct ThingCorner
{
    float4 Position : SV_Position;
    float Near : NEAR;
    nointerpolation uint Number : NUMBER;
    float Clip : SV_ClipDistance;
};

ThingCorner ThingVertex(float3 corner : CORNER, float4 toX : ROW0, float4 toY : ROW1, float4 toNear : ROW2, uint number : NUMBER)
{
    float4 from = float4(corner, 1);
    ThingCorner result;
    result.Near = dot(toNear, from);
    float2 at = float2(dot(toX, from), dot(toY, from));
    float depth = DepthAt(result.Near);
    if (Eye == 0)
        result.Position = OnScreen(at.x, at.y, (result.Near - FarNear) / NearRange);
    else
    {
        at += float2(ViewX.w, ViewY.w) * (depth - 1);
        result.Position = float4(at.x / Width * 2 - depth, depth - at.y / Height * 2, Front, depth);
    }
    result.Clip = depth - Front;
    // the highest bit is for the rocks
    result.Number = number & 0x7FFFFF;
    return result;
}

float3 UpOf(ThingCorner from)
{
    float3 at = float3((from.Position.xy - float2(ViewX.w, ViewY.w)) * DepthAt(from.Near), from.Near);
    return normalize(cross(ddx(at), ddy(at)));
}

uint SeenOf(ThingCorner from, float3 up)
{
    float lit = dot(up, float3(-0.42, -0.42, 0.8));
    return from.Number | (uint)(255 * saturate(0.25 + 0.75 * lit)) << 24;
}

// nothing of it is cut off
void WholePixel(ThingCorner from, out uint seen : SV_Target0, out float near : SV_Target1, out float4 skin : SV_Target2)
{
    skin = 0;
    seen = SeenOf(from, UpOf(from));
    near = from.Near;
}

void ThingPixel(ThingCorner from, out uint seen : SV_Target0, out float near : SV_Target1, out float4 skin : SV_Target2)
{
    skin = 0;
    float3 up = UpOf(from);
    float height = HeightAt(from.Position.y, from.Near);
    if (from.Number != (uint)Whole.x && (height > Cut || height < Lowest && from.Number > Grounds))
        discard;
    // from below the ground would hide everything
    if (GroundSide > 0 && from.Number <= Grounds && up.z * Cos - up.y * Sin < (GroundSide > 1 ? 0.1 : -0.02))
        discard;
    seen = SeenOf(from, up);
    near = from.Near;
}

Texture2D Skin : register(t7);
SamplerState SkinSampler : register(s0);

struct SkinCorner
{
    ThingCorner Thing;
    float2 Spot : SPOT;
};

SkinCorner SkinVertex(float3 corner : CORNER, float2 spot : SPOT, float4 toX : ROW0, float4 toY : ROW1, float4 toNear : ROW2, uint number : NUMBER)
{
    SkinCorner result;
    result.Thing = ThingVertex(corner, toX, toY, toNear, number);
    result.Spot = spot;
    return result;
}

// a part of a model with textures that has none itself
void PlainPixel(SkinCorner from, out uint seen : SV_Target0, out float near : SV_Target1, out float4 skin : SV_Target2)
{
    ThingPixel(from.Thing, seen, near, skin);
}

void SkinPixel(SkinCorner from, out uint seen : SV_Target0, out float near : SV_Target1, out float4 skin : SV_Target2)
{
    float3 color = Skin.Sample(SkinSampler, from.Spot).rgb;
    ThingPixel(from.Thing, seen, near, skin);
    skin = float4(color, 1);
}

void WholeSkinPixel(SkinCorner from, out uint seen : SV_Target0, out float near : SV_Target1, out float4 skin : SV_Target2)
{
    WholePixel(from.Thing, seen, near, skin);
    skin = float4(Skin.Sample(SkinSampler, from.Spot).rgb, 1);
}

// the leaves would get thinner in the smaller versions of the texture
float4 LeafAt(float2 spot)
{
    float4 color = Skin.Sample(SkinSampler, spot);
    if (color.a * (1 + 0.25 * max(0, Skin.CalculateLevelOfDetail(SkinSampler, spot))) < 0.4)
        discard;
    return color;
}

void HolePixel(SkinCorner from, out uint seen : SV_Target0, out float near : SV_Target1, out float4 skin : SV_Target2)
{
    float4 color = LeafAt(from.Spot);
    ThingPixel(from.Thing, seen, near, skin);
    skin = float4(color.rgb, 0.5);
}

// the black must not show at the edges
void BlackHolePixel(SkinCorner from, out uint seen : SV_Target0, out float near : SV_Target1, out float4 skin : SV_Target2)
{
    float4 color = LeafAt(from.Spot);
    ThingPixel(from.Thing, seen, near, skin);
    skin = float4(color.rgb / max(0.1, color.a), 0.5);
}

cbuffer GroundSquare : register(b1)
{
    // X and Z of its corner, and 1 through its size
    float4 Area;

    // how many meters each texture goes over: rock, snow, ice, then the others
    float4 Meters, MoreMeters;
};

// how the ground is turned, how much snow and how much ice there is. Then the others
Texture2DArray Cover : register(t8);
Texture2D Tiles[7] : register(t9);
SamplerState CoverSampler : register(s1);

float3 LevelAt(ThingCorner from)
{
    float2 at = (from.Position.xy - float2(ViewX.w, ViewY.w)) * DepthAt(from.Near);
    return Middle.xyz + (ViewX.xyz * at.x + ViewY.xyz * at.y + ViewNear.xyz * from.Near) / (Meter * Meter);
}

// from far away one would see that it is the same over and over, so there it gets bigger
float3 TileAt(Texture2D tile, float2 at, float meters, float pixel)
{
    return lerp(tile.Sample(SkinSampler, at / meters).rgb, tile.Sample(SkinSampler, at.yx / meters / 7.3).rgb, smoothstep(meters / 200, meters / 40, pixel));
}

// from all sides, on something steep it would get long otherwise
float3 SidesAt(Texture2D tile, float3 at, float3 up, float meters, float pixel)
{
    float3 share = pow(abs(up), 4);
    share /= share.x + share.y + share.z;
    return TileAt(tile, at.zy, meters, pixel) * share.x + TileAt(tile, at.xz, meters, pixel) * share.y + TileAt(tile, at.xy, meters, pixel) * share.z;
}

float3 Paler(float3 color, float much)
{
    return lerp(color, dot(color, float3(0.3, 0.6, 0.1)), much);
}

// the light makes it bright enough
static const float3 SnowTint = float3(0.78, 0.79, 0.8);

float3 GroundAt(ThingCorner from, float3 at, float pixel, out float3 up)
{
    float4 cover = Cover.Sample(CoverSampler, float3((at.xz - Area.xy) * Area.z, 0));
    up = float3(cover.x * 2 - 1, 0, cover.y * 2 - 1);
    up.y = sqrt(max(0.01, 1 - dot(up, up)));
    float3 color = Paler(SidesAt(Tiles[0], at, up, Meters.x, pixel), 0.45);
    if (cover.w > 0)
        color = lerp(color, Tiles[2].Sample(SkinSampler, at.xz / Meters.z).rgb, cover.w);
    // where it is even the snow stays
    return lerp(color, TileAt(Tiles[1], at.xz, Meters.y, pixel) * SnowTint, max(cover.z, smoothstep(0.8, 0.95, up.y) * (1 - cover.w)));
}

uint SeenGround(ThingCorner from, float3 up)
{
    return SeenOf(from, float3(dot(ViewX.xyz, up), dot(ViewY.xyz, up), dot(ViewNear.xyz, up)) / Meter);
}

void GroundPixel(ThingCorner from, out uint seen : SV_Target0, out float near : SV_Target1, out float4 skin : SV_Target2)
{
    float3 at = LevelAt(from), up;
    float pixel = max(length(ddx(at)), length(ddy(at)));
    float3 color = GroundAt(from, at, pixel, up);
    ThingPixel(from, seen, near, skin);
    seen = SeenGround(from, up);
    skin = float4(color, 1);
}

void EarthPixel(ThingCorner from, out uint seen : SV_Target0, out float near : SV_Target1, out float4 skin : SV_Target2)
{
    float3 at = LevelAt(from), up;
    float pixel = max(length(ddx(at)), length(ddy(at)));
    float3 color = GroundAt(from, at, pixel, up);
    float4 more = Cover.Sample(CoverSampler, float3((at.xz - Area.xy) * Area.z, 1));
    color = lerp(color, Tiles[3].Sample(SkinSampler, at.xz / Meters.w).rgb, more.x);
    color = lerp(color, Tiles[4].Sample(SkinSampler, at.xz / MoreMeters.x).rgb, more.y);
    color = lerp(color, Tiles[5].Sample(SkinSampler, at.xz / MoreMeters.y).rgb, more.z);
    // the blades of the grass aren't drawn
    color = lerp(color, Paler(Tiles[6].Sample(SkinSampler, at.xz / MoreMeters.z).rgb, 0.35) * float3(0.76, 0.84, 0.58), more.w);
    ThingPixel(from, seen, near, skin);
    seen = SeenGround(from, up);
    skin = float4(color, 1);
}

struct RockCorner
{
    ThingCorner Thing;
    float3 Up : UP;
    nointerpolation float Snow : SNOW;
};

RockCorner RockVertex(float3 corner : CORNER, float2 turned : SPOT, float4 toX : ROW0, float4 toY : ROW1, float4 toNear : ROW2, uint number : NUMBER)
{
    float3 up = float3(turned.x, 1 - abs(turned.x) - abs(turned.y), turned.y);
    if (up.y < 0)
        up.xz = (1 - abs(up.zx)) * (up.xz >= 0 ? 1 : -1);
    RockCorner result;
    result.Thing = ThingVertex(corner, toX, toY, toNear, number);
    result.Snow = number >> 23 ? 0 : 1;
    result.Up = normalize(float3(dot(toX.xyz, up), dot(toY.xyz, up), dot(toNear.xyz, up)));
    return result;
}

float4 RockAt(RockCorner from)
{
    float3 at = LevelAt(from.Thing), up = normalize(ViewX.xyz * from.Up.x + ViewY.xyz * from.Up.y + ViewNear.xyz * from.Up.z);
    float pixel = max(length(ddx(at)), length(ddy(at)));
    float3 color = SidesAt(Skin, at, up, 7, pixel);
    // the snow ends in the cracks of the stone
    float snow = smoothstep(0.66, 0.74, up.y + (color.g - 0.55) * 0.6) * from.Snow;
    return float4(lerp(color * 0.75, float3(0.53, 0.55, 0.6), snow), 1);
}

void RockPixel(RockCorner from, out uint seen : SV_Target0, out float near : SV_Target1, out float4 skin : SV_Target2)
{
    float4 color = RockAt(from);
    ThingPixel(from.Thing, seen, near, skin);
    seen = SeenOf(from.Thing, normalize(from.Up));
    skin = color;
}

void WholeRockPixel(RockCorner from, out uint seen : SV_Target0, out float near : SV_Target1, out float4 skin : SV_Target2)
{
    near = from.Thing.Near;
    seen = SeenOf(from.Thing, normalize(from.Up));
    skin = RockAt(from);
}

struct LineCorner
{
    float4 Position : SV_Position;
    nointerpolation uint Number : NUMBER;
};

// from the middle, and how near
float3 LineEnd(float2 spot)
{
    return float3(spot.x * ViewX.x + spot.y * ViewX.z, spot.x * ViewY.x + spot.y * ViewY.z - Cut * Sin, spot.x * ViewNear.x + spot.y * ViewNear.z + Cut * Cos);
}

// the part of a line before the eye ends where the picture starts
float2 LineSpot(float3 end, float3 other)
{
    float depth = DepthAt(end.z), otherDepth = DepthAt(other.z);
    if (depth < Front && otherDepth > Front)
        end = lerp(end, other, (Front - depth) / (otherDepth - depth));
    return float2(ViewX.w, ViewY.w) + (max(depth, otherDepth) > Front ? end.xy / DepthAt(end.z) : -1e5);
}

LineCorner LineVertex(float4 ends : ENDS, uint number : NUMBER, float paint : PAINT, uint corner : SV_VertexID)
{
    float3 first = LineEnd(ends.xy), last = LineEnd(ends.zw);
    float2 a = LineSpot(first, last), b = LineSpot(last, first);
    float2 along = b - a;
    along = dot(along, along) > 1e-6 ? normalize(along) : float2(1, 0);
    float2 side = float2(-along.y, along.x);
    float2 at = (corner & 2 ? b + along : a - along) + (corner & 1 ? side : -side) + 0.5;
    LineCorner result;
    result.Position = OnScreen(at.x, at.y, 0.1 + paint / 10);
    result.Number = number;
    return result;
}

uint LinePixel(LineCorner from) : SV_Target
{
    return from.Number;
}

Texture2D<uint> Seen : register(t0);
Texture2D<float> Near : register(t1);
Texture2D<uint> SeenAdded : register(t2);
Texture2D<float> NearAdded : register(t3);
Texture2D<uint> CutLines : register(t4);
Texture2D<float4> Skins : register(t5);
Buffer<uint> Looks : register(t6);

float4 ScreenVertex(uint corner : SV_VertexID) : SV_Position
{
    return float4(corner == 1 ? 3 : -1, corner == 2 ? -3 : 1, 0, 1);
}

bool IsEdge(Texture2D<uint> numbers, Texture2D<float> nears, int2 at)
{
    int2 last = int2(Width - 1, Height - 1);
    int2 left = clamp(at + int2(-1, 0), 0, last), right = clamp(at + int2(1, 0), 0, last), up = clamp(at + int2(0, -1), 0, last), down = clamp(at + int2(0, 1), 0, last);
    uint number = numbers[at] & 0xFFFFFF;
    bool4 isOther = bool4((numbers[left] & 0xFFFFFF) != number, (numbers[right] & 0xFFFFFF) != number, (numbers[up] & 0xFFFFFF) != number, (numbers[down] & 0xFFFFFF) != number);
    bool isEdge = false;
    // inside of a thing there is nothing more to read
    [branch] if (any(isOther))
    {
        float near = nears[at];
        isEdge = isOther.x && near >= nears[left] || isOther.y && near >= nears[right] || isOther.z && near >= nears[up] || isOther.w && near >= nears[down];
    }
    return isEdge;
}

float3 ColorAt(int2 at)
{
    uint number = CutLines[at];
    if (number != 0)
    {
        uint look = Looks[number - 1];
        return Lines[look & 255].rgb * (look & 256 ? 0.7 : 1);
    }

    uint seen = Seen[at];
    number = seen & 0xFFFFFF;
    float3 color = Cos + (at.y - ViewY.w) * Eye * Sin > 0 ? Ground.rgb : Sky.rgb;
    if (number != 0)
    {
        uint look = Looks[number - 1];
        // the ground only gets darker under other things, a mountain would be dark all over
        bool isGround = (look & 255) == 0, isLand = isGround || look & 4096;
        float4 skin = Skins[at];
        // too small for a texture, then it has the average color
        if (skin.a == 0 && look & 1024)
            skin = float4(look >> 27, look >> 21 & 63, look >> 16 & 31, look & 2048 ? 0.5 : 1) / float4(31, 63, 31, 1);
        bool isLeaf = skin.a > 0.25 && skin.a < 0.75;
        // the leaves point everywhere, with the full light they would flicker
        float strength = isLeaf ? 0.65 + 0.35 * (seen >> 24) / 255.0 : 0.3 + 0.8 * (seen >> 24) / 255.0;
        float under = Under - HeightAt(at.y + 0.5, Near[at]) / Meter;
        if (under > 0 && !isLand)
            strength *= max(0.7, 1 - under * 0.03);
        int2 shade = at - int2(Shadow, Shadow);
        if (all(shade >= 0) && Near[shade] > Near[at] + 0.08 * Meter)
        {
            uint above = Seen[shade] & 0xFFFFFF;
            if (!isLand || above > Grounds && !(Looks[above - 1] & 4096))
                strength *= 0.65;
        }
        if (look & 256)
            strength *= 0.65;
        // the ground and the leaves have no edges
        [branch] if (!isGround && !isLeaf)
        {
            if (IsEdge(Seen, Near, at))
                strength *= (look & 255) == 1 ? 0.85 : skin.a > 0 ? 0.7 : 0.45;
        }
        color = Fills[look & 255].rgb;
        // the picked one and what the project adds still stand out
        if (skin.a > 0)
            color = lerp(min(1, skin.rgb * 1.4), color, (look & 255) == 7 ? 0.5 : (look & 255) >= 5 ? 0.3 : 0);
        color *= strength;
    }

    uint hidden = SeenAdded[at] & 0xFFFFFF;
    if (hidden != 0 && hidden != number)
    {
        uint look = Looks[hidden - 1];
        color = lerp(color, Fills[look & 255].rgb, IsEdge(SeenAdded, NearAdded, at) ? 0.9 : look & 512 ? 0.04 : 0.18);
    }
    return color;
}

void ColorPixel(float4 position : SV_Position, out float4 color : SV_Target0, out uint seen : SV_Target1, out uint added : SV_Target2, out float near : SV_Target3)
{
    int samples = (int)Samples;
    int2 first = (int2)position.xy * samples;
    float3 sum = 0;
    [loop] for (int y = 0; y < samples; y++)
    {
        [loop] for (int x = 0; x < samples; x++)
            sum += ColorAt(first + int2(x, y));
    }
    uint3 mixed = (uint3)min(255, sum / (samples * samples) * 255);
    color = float4(mixed / 255.0, 1);

    int2 middle = first + samples / 2;
    uint cut = CutLines[middle];
    seen = cut != 0 ? cut : Seen[middle] & 0xFFFFFF;
    added = cut != 0 && (Looks[cut - 1] & 255) >= 6 ? cut : SeenAdded[middle] & 0xFFFFFF;
    near = Near[middle] / Meter;
}
";
    }
}
