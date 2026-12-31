using Frosty.Core.Viewport;
using FrostySdk.Resources;
using SharpDX.D3DCompiler;
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using D3D11 = SharpDX.Direct3D11;

namespace Frosty.Core.Screens
{
    public class TextureScreen : Screen, INotifyPropertyChanged
    {
        // less than this can hardly be seen
        private const float LeastAlpha = 0.12f;

        public event PropertyChangedEventHandler PropertyChanged;

        [StructLayout(LayoutKind.Sequential)]
        private struct Vertex
        {
            public SharpDX.Vector3 Position;
            public SharpDX.Vector2 TexCoord;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Constants
        {
            public SharpDX.Vector2 ViewportDim;
            public SharpDX.Vector2 TextureDim;
            public SharpDX.Matrix ChannelMask;
            public float SrgbEnabled;
            public float MipLevel;
            public float SliceLevel;
            public float Padding;
        }

        public bool RedChannelEnabled 
        { 
            get => redChannelEnabled;
            set => redChannelEnabled = value;
        }

        public bool GreenChannelEnabled 
        { 
            get => greenChannelEnabled;
            set => greenChannelEnabled = value;
        }

        public bool BlueChannelEnabled 
        { 
            get => blueChannelEnabled;
            set => blueChannelEnabled = value;
        }

        public bool AlphaChannelEnabled 
        { 
            get => alphaChannelEnabled;
            set
            {
                alphaChannelEnabled = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AlphaChannelEnabled)));
            }
        }

        // [Fork] the highest alpha anywhere in the texture, 0 to 1. Unknown before the first frame
        public float? HighestAlpha { get; private set; }

        // [Fork] with alpha the picture could hardly be seen, so it starts without
        public bool IsAlphaEmpty => HighestAlpha < LeastAlpha;

        public bool SrgbEnabled 
        { 
            get => srgbEnabled;
            set => srgbEnabled = value;
        }

        // [Fork] how bright it is, without color
        public bool Grayscale { get; set; }

        public int MipLevel 
        { 
            get => mipLevel;
            set => mipLevel = value;
        }

        public int SliceLevel 
        { 
            get => sliceLevel;
            set => sliceLevel = value;
        }
        public Texture TextureAsset
        {
            get => textureAsset;
            set
            {
                if (textureAsset != value)
                {
                    // [Editor fix] an import can come in another format, and Gamma goes by the one of the picture
                    if (textureAsset != null && value != null && IsSrgb(textureAsset) != IsSrgb(value))
                    {
                        srgbEnabled = !srgbEnabled;
                        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SrgbEnabled)));
                    }
                    textureAsset = value;
                    if (IsAlphaEmpty)
                        AlphaChannelEnabled = true;
                    HighestAlpha = null;
                    ResetTexture();
                    (Viewport as Controls.FrostyViewport)?.RetryAfterError();
                }
            }
        }

        // [Fork] the game's version. While it's set, the picture shows it left of SplitAt, which goes from 0 to 1
        public Texture GameTexture
        {
            get => gameTexture;
            set
            {
                gameTexture = value;
                recreateGameTexture = true;
            }
        }

        public float SplitAt { get; set; } = 0.5f;

        // it comes from the render thread
        public Action<Exception> GameTextureFailed { get; set; }

        private bool isGameAlphaEmpty;

        private Texture textureAsset;
        private volatile Texture gameTexture;

        private D3D11.Texture2D texture;
        private D3D11.ShaderResourceView textureSRV;
        private D3D11.Texture2D gameTexture2D;
        private D3D11.ShaderResourceView gameTextureSRV;
        private D3D11.SamplerState samplerState;
        private D3D11.RasterizerState rasterizerState;
        private D3D11.RasterizerState scissorState;
        private D3D11.DepthStencilState depthStencilState;
        private D3D11.BlendState blendState;
        private D3D11.InputLayout inputLayout;
        private D3D11.VertexShader vertexShader;
        private D3D11.PixelShader pixelShader;
        private D3D11.Buffer vertexBuffer;
        private D3D11.Buffer constantBuffer;

        private bool redChannelEnabled;
        private bool greenChannelEnabled;
        private bool blueChannelEnabled;
        private bool alphaChannelEnabled;
        private bool srgbEnabled;
        private int mipLevel;
        private int sliceLevel;
        private bool recreateTexture = false;
        private volatile bool recreateGameTexture = false;

        public TextureScreen(Texture inTexture)
        {
            textureAsset = inTexture;

            redChannelEnabled = true;
            greenChannelEnabled = true;
            blueChannelEnabled = true;
            alphaChannelEnabled = true;
            srgbEnabled = IsSrgb(textureAsset);
        }

        public TextureScreen()
        {
            redChannelEnabled = true;
            greenChannelEnabled = true;
            blueChannelEnabled = true;
            alphaChannelEnabled = true;
            srgbEnabled = false;
        }

        public override void CreateBuffers()
        {
            CreateGlobalResources();
            CreateTextureResources();
            CreateMeshResources();
        }

        public override void Update(double timestep)
        {
        }

        public override void Render()
        {
            if (textureAsset == null)
                return;

            if (recreateTexture)
            {
                LoadPicture(textureAsset, ref texture, ref textureSRV);

                recreateTexture = false;
                if (HighestAlpha == null)
                {
                    HighestAlpha = MeasureAlpha(textureAsset, texture, textureSRV);
                    if (IsAlphaEmpty)
                        AlphaChannelEnabled = false;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HighestAlpha)));
                }
            }

            // the mark first, it's set after the texture
            bool reload = recreateGameTexture;
            if (reload)
                recreateGameTexture = false;
            Texture game = gameTexture;
            if (reload)
            {
                try
                {
                    LoadPicture(game, ref gameTexture2D, ref gameTextureSRV);
                    isGameAlphaEmpty = game != null && MeasureAlpha(game, gameTexture2D, gameTextureSRV) < LeastAlpha;
                }
                catch (Exception e) when (!(e.GetBaseException() is ThreadAbortException))
                {
                    // the own picture stays
                    gameTexture = game = null;
                    GameTextureFailed?.Invoke(e);
                }
            }

            Viewport.Context.ClearRenderTargetView(Viewport.ColorBufferRTV, new SharpDX.Color4(0, 0, 0, 0));
            if (game == null)
            {
                Draw(GetConstants(textureAsset), blendState, textureSRV, rasterizerState);
                return;
            }

            int width = Viewport.ViewportWidth, line = (int)Math.Round(Math.Max(0, Math.Min(1, SplitAt)) * width);
            Viewport.Context.Rasterizer.SetScissorRectangle(0, 0, line, Viewport.ViewportHeight);
            Draw(GetConstants(game), blendState, gameTextureSRV, scissorState);
            Viewport.Context.Rasterizer.SetScissorRectangle(line, 0, width, Viewport.ViewportHeight);
            Draw(GetConstants(textureAsset), blendState, textureSRV, scissorState);
        }

        private static bool IsSrgb(Texture asset) => asset.PixelFormat.Contains("SRGB") || (asset.Flags & TextureFlags.SrgbGamma) != 0;

        private void LoadPicture(Texture asset, ref D3D11.Texture2D picture, ref D3D11.ShaderResourceView view)
        {
            view?.Dispose();
            picture?.Dispose();
            view = null;
            picture = null;
            if (asset == null)
                return;

            SharpDX.DXGI.Format format = TextureUtils.ToViewFormat(asset.PixelFormat, (asset.Flags & TextureFlags.SrgbGamma) != 0);
            if (format == SharpDX.DXGI.Format.Unknown)
                throw new NotSupportedException($"textures with the pixel format {asset.PixelFormat} can't be shown");

            picture = TextureUtils.LoadTexture(Viewport.Device, asset);

            // all texture types are represented by a 2D array (even a single T2D, just has one slice)
            view = new D3D11.ShaderResourceView(Viewport.Device, picture, new D3D11.ShaderResourceViewDescription()
            {
                Format = format,
                Dimension = SharpDX.Direct3D.ShaderResourceViewDimension.Texture2DArray,
                Texture2DArray = new D3D11.ShaderResourceViewDescription.Texture2DArrayResource()
                {
                    ArraySize = picture.Description.ArraySize,
                    FirstArraySlice = 0,
                    MipLevels = -1,
                    MostDetailedMip = 0
                }
            });
        }

        private Constants GetConstants(Texture asset)
        {
            SharpDX.Matrix channelMask = new SharpDX.Matrix();
            bool alphaChannelEnabled = this.alphaChannelEnabled && !(asset != textureAsset && isGameAlphaEmpty && (redChannelEnabled || greenChannelEnabled || blueChannelEnabled));

            if (redChannelEnabled)
            {
                channelMask.M11 = 1;
                channelMask.M12 = (!greenChannelEnabled && !blueChannelEnabled && !alphaChannelEnabled) ? 1 : 0;
                channelMask.M13 = (!greenChannelEnabled && !blueChannelEnabled && !alphaChannelEnabled) ? 1 : 0;
            }
            if (greenChannelEnabled)
            {
                channelMask.M21 = (!redChannelEnabled && !blueChannelEnabled && !alphaChannelEnabled) ? 1 : 0;
                channelMask.M22 = 1;
                channelMask.M23 = (!redChannelEnabled && !blueChannelEnabled && !alphaChannelEnabled) ? 1 : 0;
            }
            if (blueChannelEnabled)
            {
                channelMask.M31 = (!redChannelEnabled && !greenChannelEnabled && !alphaChannelEnabled) ? 1 : 0;
                channelMask.M32 = (!redChannelEnabled && !greenChannelEnabled && !alphaChannelEnabled) ? 1 : 0;
                channelMask.M33 = 1;
            }
            if (alphaChannelEnabled)
            {
                channelMask.M41 = (!redChannelEnabled && !greenChannelEnabled && !blueChannelEnabled) ? 1 : 0;
                channelMask.M42 = (!redChannelEnabled && !greenChannelEnabled && !blueChannelEnabled) ? 1 : 0;
                channelMask.M43 = (!redChannelEnabled && !greenChannelEnabled && !blueChannelEnabled) ? 1 : 0;
                channelMask.M44 = (redChannelEnabled || greenChannelEnabled || blueChannelEnabled && alphaChannelEnabled) ? 1 : 0;
            }
            // [Fork] the shown channels together, by how bright they look. A texture with one channel has nothing but red
            if (redChannelEnabled && TextureUtils.IsOneChannel(asset.PixelFormat))
                channelMask.M12 = channelMask.M13 = channelMask.M11;
            else if (Grayscale && (redChannelEnabled || greenChannelEnabled || blueChannelEnabled))
            {
                float red = redChannelEnabled ? 0.2126f : 0, green = greenChannelEnabled ? 0.7152f : 0, blue = blueChannelEnabled ? 0.0722f : 0, all = red + green + blue;
                channelMask.M11 = channelMask.M12 = channelMask.M13 = red / all;
                channelMask.M21 = channelMask.M22 = channelMask.M23 = green / all;
                channelMask.M31 = channelMask.M32 = channelMask.M33 = blue / all;
            }
            channelMask.Transpose();

            SharpDX.ViewportF[] viewports = Viewport.Context.Rasterizer.GetViewports<SharpDX.ViewportF>();

            // Gamma is for the own picture. The game's can be stored the other way
            bool gamma = srgbEnabled == (IsSrgb(asset) == IsSrgb(textureAsset));
            return new Constants
            {
                TextureDim =
                {
                    X = asset.Width,
                    Y = asset.Height
                },

                ViewportDim =
                {
                    X = viewports[0].Width,
                    Y = viewports[0].Height
                },

                ChannelMask = channelMask,
                SrgbEnabled = gamma ? 1.0f : 0.0f,
                MipLevel = mipLevel,
                SliceLevel = sliceLevel
            };
        }

        // [Fork] an empty alpha made the whole picture see-through, which looked as if the texture didn't open
        private float MeasureAlpha(Texture asset, D3D11.Texture2D picture, D3D11.ShaderResourceView pictureView)
        {
            const int size = 256;
            int mip = 0;
            while (mip < asset.MipCount - 1 && Math.Max(asset.Width >> mip, asset.Height >> mip) > size)
                mip++;
            int width = Math.Max(1, Math.Min(size, asset.Width >> mip)), height = Math.Max(1, Math.Min(size, asset.Height >> mip));

            D3D11.DeviceContext context = Viewport.Context;
            D3D11.Texture2DDescription desc = new D3D11.Texture2DDescription()
            {
                BindFlags = D3D11.BindFlags.RenderTarget,
                Format = SharpDX.DXGI.Format.R8G8B8A8_UNorm,
                Width = width,
                Height = height,
                MipLevels = 1,
                ArraySize = 1,
                SampleDescription = new SharpDX.DXGI.SampleDescription(1, 0),
                Usage = D3D11.ResourceUsage.Default
            };
            D3D11.Texture2DDescription readable = desc;
            readable.BindFlags = D3D11.BindFlags.None;
            readable.CpuAccessFlags = D3D11.CpuAccessFlags.Read;
            readable.Usage = D3D11.ResourceUsage.Staging;

            SharpDX.ViewportF[] viewports = context.Rasterizer.GetViewports<SharpDX.ViewportF>();
            D3D11.RenderTargetView[] targets = context.OutputMerger.GetRenderTargets(1, out D3D11.DepthStencilView depth);
            byte highest = 0;
            using (D3D11.Texture2D target = new D3D11.Texture2D(Viewport.Device, desc))
            using (D3D11.RenderTargetView view = new D3D11.RenderTargetView(Viewport.Device, target))
            using (D3D11.Texture2D copy = new D3D11.Texture2D(Viewport.Device, readable))
            {
                context.OutputMerger.SetRenderTargets(view);
                context.Rasterizer.SetViewport(0, 0, width, height);

                // the alpha as gray
                Constants constants = new Constants { MipLevel = mip };
                constants.ChannelMask.M14 = constants.ChannelMask.M24 = constants.ChannelMask.M34 = 1;
                byte[] row = new byte[width * 4];
                for (int slice = 0; slice < picture.Description.ArraySize && highest < 255; slice++)
                {
                    constants.SliceLevel = slice;
                    Draw(constants, null, pictureView, rasterizerState);
                    context.CopyResource(target, copy);
                    SharpDX.DataBox box = context.MapSubresource(copy, 0, D3D11.MapMode.Read, D3D11.MapFlags.None);
                    for (int y = 0; y < height; y++)
                    {
                        Marshal.Copy(box.DataPointer + y * box.RowPitch, row, 0, row.Length);
                        for (int x = 0; x < row.Length; x += 4)
                            highest = Math.Max(highest, row[x]);
                    }
                    context.UnmapSubresource(copy, 0);
                }
                context.OutputMerger.SetRenderTargets(depth, targets);
                context.Rasterizer.SetViewport(viewports[0]);
            }
            depth?.Dispose();
            foreach (D3D11.RenderTargetView target in targets)
                target?.Dispose();

            return highest / 255f;
        }

        private void Draw(Constants constants, D3D11.BlendState blending, D3D11.ShaderResourceView view, D3D11.RasterizerState raster)
        {
            Viewport.Context.UpdateSubresource(ref constants, constantBuffer, 0);

            Viewport.Context.OutputMerger.BlendState = blending;
            Viewport.Context.OutputMerger.DepthStencilState = depthStencilState;
            Viewport.Context.Rasterizer.State = raster;

            Viewport.Context.InputAssembler.PrimitiveTopology = SharpDX.Direct3D.PrimitiveTopology.TriangleList;
            Viewport.Context.InputAssembler.InputLayout = inputLayout;
            Viewport.Context.InputAssembler.SetVertexBuffers(0, new D3D11.VertexBufferBinding(vertexBuffer, SharpDX.Utilities.SizeOf<Vertex>(), 0));

            Viewport.Context.VertexShader.SetConstantBuffer(0, constantBuffer);
            Viewport.Context.PixelShader.SetConstantBuffer(0, constantBuffer);

            {
                Viewport.Context.VertexShader.Set(vertexShader);
                Viewport.Context.PixelShader.Set(pixelShader);
                Viewport.Context.PixelShader.SetShaderResource(0, view);
                Viewport.Context.PixelShader.SetSampler(0, samplerState);

                Viewport.Context.Draw(6, 0);
            }
        }

        public override void DisposeBuffers()
        {
            vertexShader.Dispose();
            pixelShader.Dispose();
            inputLayout.Dispose();

            if (texture != null)
            {
                textureSRV.Dispose();
                texture.Dispose();
            }
            gameTextureSRV?.Dispose();
            gameTexture2D?.Dispose();

            vertexBuffer.Dispose();
            constantBuffer.Dispose();

            samplerState.Dispose();
            blendState.Dispose();
            rasterizerState.Dispose();
            scissorState.Dispose();
            depthStencilState.Dispose();
        }

        private void ResetTexture()
        {
            CreateTextureResources();
        }

        private void CreateGlobalResources()
        {
            D3D11.RasterizerStateDescription raster = new D3D11.RasterizerStateDescription()
            {
                CullMode = D3D11.CullMode.None,
                DepthBias = 0,
                DepthBiasClamp = 0,
                FillMode = D3D11.FillMode.Solid,
                IsAntialiasedLineEnabled = false,
                IsDepthClipEnabled = false,
                IsFrontCounterClockwise = false,
                IsMultisampleEnabled = false,
                IsScissorEnabled = false,
                SlopeScaledDepthBias = 0
            };
            rasterizerState = new D3D11.RasterizerState(Viewport.Device, raster);
            raster.IsScissorEnabled = true;
            scissorState = new D3D11.RasterizerState(Viewport.Device, raster);

            D3D11.BlendStateDescription desc = new D3D11.BlendStateDescription();
            desc.RenderTarget[0].IsBlendEnabled = true;
            desc.RenderTarget[0].SourceBlend = D3D11.BlendOption.SourceAlpha;
            desc.RenderTarget[0].DestinationBlend = D3D11.BlendOption.InverseSourceAlpha;
            desc.RenderTarget[0].BlendOperation = D3D11.BlendOperation.Add;
            desc.RenderTarget[0].SourceAlphaBlend = D3D11.BlendOption.One;
            desc.RenderTarget[0].DestinationAlphaBlend = D3D11.BlendOption.One;
            desc.RenderTarget[0].AlphaBlendOperation = D3D11.BlendOperation.Add;
            desc.RenderTarget[0].RenderTargetWriteMask = D3D11.ColorWriteMaskFlags.All;
            blendState = new D3D11.BlendState(Viewport.Device, desc);

            samplerState = new D3D11.SamplerState(Viewport.Device, new D3D11.SamplerStateDescription()
            {
                AddressU = D3D11.TextureAddressMode.Wrap,
                AddressV = D3D11.TextureAddressMode.Wrap,
                AddressW = D3D11.TextureAddressMode.Wrap,
                BorderColor = new SharpDX.Color(0, 0, 0),
                ComparisonFunction = D3D11.Comparison.Always,
                Filter = D3D11.Filter.MinMagMipPoint,
                MaximumAnisotropy = 16,
                MaximumLod = 20,
                MinimumLod = 0,
                MipLodBias = 0
            });
            depthStencilState = new D3D11.DepthStencilState(Viewport.Device, new D3D11.DepthStencilStateDescription()
            {
                IsDepthEnabled = false,
                IsStencilEnabled = false
            });
        }

        private void CreateTextureResources()
        {
            recreateTexture = true;
            recreateGameTexture = gameTexture != null;
        }

        private void CreateMeshResources()
        {
            Vertex[] vertices = new Vertex[]
            {
                new Vertex() { Position = new SharpDX.Vector3(-1.0f, -1.0f, 0.0f), TexCoord = new SharpDX.Vector2(0, 1) },
                new Vertex() { Position = new SharpDX.Vector3( 1.0f, -1.0f, 0.0f), TexCoord = new SharpDX.Vector2(1, 1) },
                new Vertex() { Position = new SharpDX.Vector3(-1.0f,  1.0f, 0.0f), TexCoord = new SharpDX.Vector2(0, 0) },

                new Vertex() { Position = new SharpDX.Vector3( 1.0f,  1.0f, 0.0f), TexCoord = new SharpDX.Vector2(1, 0) },
                new Vertex() { Position = new SharpDX.Vector3(-1.0f,  1.0f, 0.0f), TexCoord = new SharpDX.Vector2(0, 0) },
                new Vertex() { Position = new SharpDX.Vector3( 1.0f, -1.0f, 0.0f), TexCoord = new SharpDX.Vector2(1, 1) }
            };
            vertexBuffer = D3D11.Buffer.Create(Viewport.Device, D3D11.BindFlags.VertexBuffer, vertices);

            vertexShader = FrostyShaderDb.GetShaderWithSignature<D3D11.VertexShader>(Viewport.Device, "Texture", out ShaderSignature signature);
            pixelShader = FrostyShaderDb.GetShader<D3D11.PixelShader>(Viewport.Device, "Texture");

            D3D11.InputElement[] elements = new D3D11.InputElement[]
            {
                new D3D11.InputElement("POSITION", 0, SharpDX.DXGI.Format.R32G32B32_Float, 0, 0, D3D11.InputClassification.PerVertexData, 0),
                new D3D11.InputElement("TEXCOORD", 0, SharpDX.DXGI.Format.R32G32_Float, 12, 0, D3D11.InputClassification.PerVertexData, 0)
            };
            inputLayout = new D3D11.InputLayout(Viewport.Device, signature, elements);
            signature.Dispose();

            constantBuffer = new D3D11.Buffer(Viewport.Device, SharpDX.Utilities.SizeOf<Constants>(), D3D11.ResourceUsage.Default,
                D3D11.BindFlags.ConstantBuffer, D3D11.CpuAccessFlags.None, D3D11.ResourceOptionFlags.None, 0);
        }
    }
}
