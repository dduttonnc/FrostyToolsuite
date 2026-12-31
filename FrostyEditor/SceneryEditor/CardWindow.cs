using System;
using System.Runtime.InteropServices;
using System.Threading;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Device = SharpDX.Direct3D11.Device;

namespace FrostyEditor.Scenery
{
    // pictures on the graphics card that WPF can show from there. It only takes them from Direct3D 9
    public sealed class CardWindow : IDisposable
    {
        public sealed class Picture : IDisposable
        {
            public Texture2D Texture;

            // the same one for Direct3D 9
            public IntPtr Surface;
            internal IntPtr Texture9;

            public void Dispose()
            {
                Texture?.Dispose();
                Texture = null;
                Release(ref Surface);
                Release(ref Texture9);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PresentParameters
        {
            public uint Width, Height;
            public int Format;
            public uint Count;
            public int Samples;
            public uint Quality;
            public int SwapEffect;
            public IntPtr Window;
            public int IsWindowed, HasDepth, DepthFormat;
            public uint Flags, RefreshRate, Interval;
        }

        private delegate uint GetAdapterCount(IntPtr self);
        private delegate int GetAdapterLuid(IntPtr self, uint adapter, out long luid);
        private delegate int CreateDevice(IntPtr self, uint adapter, int type, IntPtr window, uint behavior, ref PresentParameters present, IntPtr mode, out IntPtr device);
        private delegate int CreateTexture(IntPtr self, uint width, uint height, uint levels, uint usage, int format, int pool, out IntPtr texture, ref IntPtr shared);
        private delegate int GetSurfaceLevel(IntPtr self, uint level, out IntPtr surface);

        [DllImport("d3d9.dll")]
        private static extern int Direct3DCreate9Ex(uint version, out IntPtr direct3D);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();

        [StructLayout(LayoutKind.Sequential)]
        private struct LockedRows
        {
            public int Pitch;
            public IntPtr Bits;
        }

        private delegate int CreatePlainSurface(IntPtr self, uint width, uint height, int format, int pool, out IntPtr surface, IntPtr shared);
        private delegate int CopyToMemory(IntPtr self, IntPtr from, IntPtr to);
        private delegate int LockRows(IntPtr self, out LockedRows rows, IntPtr area, uint flags);

        private delegate int Unlock(IntPtr self);

        private const int Argb = 21;

        private readonly Device device;
        private IntPtr direct3D, device9;

        public CardWindow(Device device)
        {
            this.device = device;
            try
            {
                Check(Direct3DCreate9Ex(32, out direct3D));
                PresentParameters present = new PresentParameters { Width = 1, Height = 1, Count = 1, SwapEffect = 1, Window = GetDesktopWindow(), IsWindowed = 1 };
                // hardware vertices, more than one thread, leave the processor's number settings alone
                Check(Method<CreateDevice>(direct3D, 20)(direct3D, FindAdapter(), 1, present.Window, 0x40 | 0x4 | 0x2, ref present, IntPtr.Zero, out device9));
                TrySharing();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // pictures can only be shared on the same card
        private uint FindAdapter()
        {
            using (SharpDX.DXGI.Device dxgi = device.QueryInterface<SharpDX.DXGI.Device>())
            using (Adapter adapter = dxgi.Adapter)
            {
                long wanted = adapter.Description.Luid;
                uint count = Method<GetAdapterCount>(direct3D, 4)(direct3D);
                for (uint i = 0; i < count; i++)
                {
                    if (Method<GetAdapterLuid>(direct3D, 21)(direct3D, i, out long luid) >= 0 && luid == wanted)
                        return i;
                }
            }
            throw new InvalidOperationException("the card isn't there in Direct3D 9");
        }

        // some drivers say yes and then show nothing
        private void TrySharing()
        {
            IntPtr copy = IntPtr.Zero;
            using (Picture picture = Create(16, 16))
            using (RenderTargetView target = new RenderTargetView(device, picture.Texture))
            {
                try
                {
                    device.ImmediateContext.ClearRenderTargetView(target, new SharpDX.Mathematics.Interop.RawColor4(1, 0, 1, 1));
                    device.ImmediateContext.Flush();
                    Check(Method<CreatePlainSurface>(device9, 36)(device9, 16, 16, Argb, 2, out copy, IntPtr.Zero));
                    for (int tries = 0; tries < 50; tries++)
                    {
                        Check(Method<CopyToMemory>(device9, 32)(device9, picture.Surface, copy));
                        Check(Method<LockRows>(copy, 13)(copy, out LockedRows rows, IntPtr.Zero, 0x10));
                        int color = Marshal.ReadInt32(rows.Bits);
                        Method<Unlock>(copy, 14)(copy);
                        if (color == unchecked((int)0xFFFF00FF))
                            return;
                        Thread.Sleep(5);
                    }
                    throw new InvalidOperationException("the shared picture stays empty");
                }
                finally
                {
                    Release(ref copy);
                }
            }
        }

        public Picture Create(int width, int height)
        {
            Picture picture = new Picture();
            try
            {
                picture.Texture = new Texture2D(device, new Texture2DDescription
                {
                    Width = width, Height = height, MipLevels = 1, ArraySize = 1, Format = Format.B8G8R8A8_UNorm, SampleDescription = new SampleDescription(1, 0),
                    Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource, OptionFlags = ResourceOptionFlags.Shared
                });
                IntPtr handle;
                using (SharpDX.DXGI.Resource resource = picture.Texture.QueryInterface<SharpDX.DXGI.Resource>())
                    handle = resource.SharedHandle;
                if (handle == IntPtr.Zero)
                    throw new InvalidOperationException("the picture can't be shared");
                Check(Method<CreateTexture>(device9, 23)(device9, (uint)width, (uint)height, 1, 1, Argb, 0, out picture.Texture9, ref handle));
                Check(Method<GetSurfaceLevel>(picture.Texture9, 18)(picture.Texture9, 0, out picture.Surface));
                return picture;
            }
            catch
            {
                picture.Dispose();
                throw;
            }
        }

        private static T Method<T>(IntPtr self, int number) where T : class
        {
            IntPtr methods = Marshal.ReadIntPtr(self);
            return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(methods, number * IntPtr.Size));
        }

        private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

        private static void Release(ref IntPtr part)
        {
            if (part != IntPtr.Zero)
                Marshal.Release(part);
            part = IntPtr.Zero;
        }

        public void Dispose()
        {
            Release(ref device9);
            Release(ref direct3D);
        }
    }
}
