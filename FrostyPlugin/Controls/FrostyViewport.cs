using Frosty.Core.Viewport;
using System;
using System.Windows.Controls;
using D3D11=SharpDX.Direct3D11;
using SharpDX.DXGI;
using System.ComponentModel;
using System.Windows;
using SharpDX.Direct3D;
using System.Windows.Media;
using System.Diagnostics;
using System.Windows.Input;
using System.Threading;
using System.Collections.Generic;

namespace Frosty.Core.Controls
{
    public class FrostyViewport : Image, IViewport
    {
        public const double FixedFrameTime = 1 / 120.0;

        public int ViewportWidth => viewportWidth;
        public int ViewportHeight => viewportHeight;
        public float LastFrameTime => lastFrameTime;
        public float TotalTime => totalTime;

        public SwapChain SwapChain => null;
        public D3D11.Device Device => device ?? (device = FrostyDeviceManager.Current.GetDevice());
        public D3D11.DeviceContext Context => Device.ImmediateContext;
        public D3D11.Texture2D ColorBuffer => backBuffer;
        public D3D11.RenderTargetView ColorBufferRTV => backBufferRTV;
        public D3D11.Texture2D DepthBuffer => depthBuffer;
        public D3D11.DepthStencilView DepthBufferDSV => depthBufferDSV;
        public D3D11.ShaderResourceView DepthBufferSRV => depthBufferSRV;

        public Screen Screen
        {
            get => screen;
            set
            {
                DisposeScreen(s => s.DisposeBuffers());
                screen?.Closed();
                screen?.SetViewport(null);
                screen = value;
                screen?.SetViewport(this);
                if (device != null)
                {
                    screen?.Opened();
                    try
                    {
                        screen?.CreateBuffers();
                        bFirstLoad = false;
                    }
                    catch (Exception e)
                    {
                        // [Editor fix] so the render thread tries it again the next time the preview is shown
                        bFirstLoad = true;
                        ReportError(e);
                    }
                }
            }
        }

        private D3D11.Device device;
        private D3D11.Texture2D backBuffer;
        private D3D11.RenderTargetView backBufferRTV;
        private D3D11.Texture2D depthBuffer;
        private D3D11.DepthStencilView depthBufferDSV;
        private D3D11.ShaderResourceView depthBufferSRV;

        private Screen screen;
        private FrostyRenderImage imageSource;
        private FrostyRenderImage shownImage;
        private Stopwatch stopwatch = new Stopwatch();
        private float lastFrameTime = 0.0f;
        private float totalTime = 0.0f;

        private int viewportHeight;
        private int viewportWidth;

        private bool bShutdownRenderThread = false;
        private volatile bool bResize = false;
        private bool bDisposed = false;
        private bool bFirstLoad = true;
        private bool bPaused = false;
        private volatile bool bFailed = false;
        private volatile int sizeChangedAt;
        private int resizedAt;

        // [Editor fix] new buffers for another size only, the tab stayed open
        internal bool IsResizing { get; private set; }

        private string previewName = "The 3D preview";
        private string lastError;

        // [Editor fix] one frame at a time, all previews share the graphics card's state. The main thread never waits for it
        private static readonly object frameLock = new object();

        private Thread renderThread;
        private readonly HashSet<Key> heldKeys = new HashSet<Key>();
        private bool wasAltUsed;

        static FrostyViewport()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostyViewport), new FrameworkPropertyMetadata(typeof(FrostyViewport)));
        }

        public FrostyViewport()
        {
            Focusable = true;
            Stretch = Stretch.Fill;
            SnapsToDevicePixels = true;

            Loaded += FrostyViewport_Loaded;
            Unloaded += FrostyViewport_Unloaded;
            SizeChanged += FrostyViewport_SizeChanged;
            Dispatcher.ShutdownStarted += Dispatcher_ShutdownStarted;

            MouseDown += FrostyViewport_MouseDown;
            MouseUp += FrostyViewport_MouseUp;
            MouseMove += FrostyViewport_MouseMove;
            MouseLeave += FrostyViewport_MouseLeave;
            MouseWheel += FrostyViewport_MouseWheel;

            KeyDown += FrostyViewport_KeyDown;
            KeyUp += FrostyViewport_KeyUp;
            TextInput += FrostyViewport_TextInput;            
            LostKeyboardFocus += FrostyViewport_LostKeyboardFocus;
        }

        public void SetPaused(bool newPause)
        {
            bPaused = newPause;
            if (!newPause)
                RetryAfterError();
        }

        // [Editor fix] a preview that stopped on an error tries again when it gets new data
        internal void RetryAfterError()
        {
            if (!bFailed)
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!bFailed || bDisposed || !IsLoaded)
                    return;

                StopRenderThread();
                lastError = null;
                StartRenderThread();
            }));
        }

        public void Shutdown()
        {
            if (bDisposed)
                return;

            // [Editor fix] it kept every closed preview in memory
            Dispatcher.ShutdownStarted -= Dispatcher_ShutdownStarted;
            StopRenderThread();

            DisposeBuffers();
            bDisposed = true;

            // dipose of UI
            DisposeImages();

            // remove current viewport from manager
            if (FrostyDeviceManager.Current.CurrentViewport == this)
                FrostyDeviceManager.Current.CurrentViewport = null;
        }

        private void ThreadCallback()
        {
            try
            {
                // create any viewport dependent buffers
                // [Editor fix] cleared first, because the size can change again while the buffers are made
                bResize = false;
                CreateSizeDependentBuffers();

                if (bFirstLoad)
                {
                    // load screen buffers
                    lock (frameLock)
                    {
                        UseOwnTarget();
                        screen?.CreateBuffers();
                    }
                    bFirstLoad = false;
                }

                while (!bShutdownRenderThread)
                {
                    if (bResize && !bPaused && !IsTimeToResize())
                    {
                        Thread.Sleep(5);
                        continue;
                    }

                    double frameTime = stopwatch.Elapsed.TotalSeconds;
                    lastFrameTime = (float)frameTime;
                    totalTime += lastFrameTime;
                    stopwatch.Restart();

                    if (!bPaused)
                    {
                        if (bResize)
                        {
                            bResize = false;
                            IsResizing = viewportWidth > 1;
                            DisposeSizeDependentBuffers();
                            CreateSizeDependentBuffers();
                            IsResizing = false;
                        }

                        Update(frameTime);
                        Render();
                        lastError = null;
                    }

                    double elapsedTime = stopwatch.Elapsed.TotalSeconds;
                    if (elapsedTime < FixedFrameTime)
                        Thread.Sleep((int)((FixedFrameTime - elapsedTime) * 1000));
                }
            }
            catch (ThreadAbortException)
            {
            }
            catch (Exception e)
            {
                // [Editor fix] an error here stops only this preview, it used to close the Editor without a message
                if (!(e.GetBaseException() is ThreadAbortException))
                    ReportError(e);
            }
            finally
            {
                IsResizing = false;
                // dispose of any buffers that are dependent on viewport
                DisposeSizeDependentBuffers();
            }
        }

        // [Editor fix] may not wait for the main thread, which can be waiting for this one to end
        private void ReportError(Exception e)
        {
            bFailed = true;

            // [Editor fix] closing the Editor cancels what a preview is waiting for, which is not an error
            if (Dispatcher.HasShutdownStarted)
                return;

            FrostySdk.DiagnosticLog.Detail("Preview error: " + e);

            // [Editor fix] logged once, not again each time the tab is opened
            string message = e.GetBaseException().Message.Trim();
            if (message != lastError)
            {
                lastError = message;
                if (e is SharpDX.SharpDXException dx && (dx.ResultCode == ResultCode.DeviceRemoved || dx.ResultCode == ResultCode.DeviceReset || dx.ResultCode == ResultCode.DeviceHung))
                    App.Logger.LogError("{0} stopped because the graphics driver was reset. Restart the Editor to see previews again.", previewName);
                else
                    App.Logger.LogError("{0} stopped working: {1}. Close its tab and open it again to try again.", previewName, message.TrimEnd('.'));
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!bFailed)
                    return;

                DisposeImages();
            }));
        }

        private void Update(double frameTime)
        {
            screen?.Update(frameTime);
        }

        private void Render()
        {
            if (backBuffer == null || screen == null)
                return;

            lock (frameLock)
            {
                UseOwnTarget();
                screen?.Render();
                Device.ImmediateContext.Flush();
            }

            imageSource?.CopyPicture(Device.ImmediateContext);
            Dispatcher.Invoke(ShowImage);
        }

        private void ShowImage()
        {
            imageSource?.ShowPicture();
            if (shownImage == imageSource)
                return;

            Source = imageSource?.ImageSource;
            shownImage?.Dispose();
            shownImage = imageSource;
        }

        private void DisposeImages()
        {
            Source = null;
            imageSource?.Dispose();
            shownImage?.Dispose();
            imageSource = null;
            shownImage = null;
        }

        public Point TranslateMousePointToScreen(Point point)
        {
            return PointToScreen(point);
        }

        private void FrostyViewport_TextInput(object sender, TextCompositionEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Text))
                return;
            screen?.CharTyped(e.Text[0]);
        }

        private void FrostyViewport_KeyUp(object sender, KeyEventArgs e)
        {
            // after a drag with Alt the menu bar would take it
            if (wasAltUsed && e.Key == Key.System && (e.SystemKey == Key.LeftAlt || e.SystemKey == Key.RightAlt))
            {
                e.Handled = true;
                wasAltUsed = false;
            }
            // with Alt held by then, a letter comes as a system key
            Key key = e.Key == Key.System && heldKeys.Contains(e.SystemKey) ? e.SystemKey : e.Key;
            heldKeys.Remove(key);
            screen?.KeyUp((int)key);
        }

        private void FrostyViewport_KeyDown(object sender, KeyEventArgs e)
        {
            heldKeys.Add(e.Key);
            screen?.KeyDown((int)e.Key);
        }

        // [Editor fix] a key let go in another window (the S of Ctrl+S under the save window) stayed held, so the camera kept moving
        private void FrostyViewport_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            foreach (Key key in heldKeys)
                screen?.KeyUp((int)key);
            heldKeys.Clear();
        }

        private void FrostyViewport_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            screen?.MouseScroll(e.Delta);
        }

        private void FrostyViewport_MouseLeave(object sender, MouseEventArgs e)
        {
            Point mousePos = e.GetPosition(this);
            if (e.LeftButton == MouseButtonState.Pressed)
                screen?.MouseUp((int)mousePos.X, (int)mousePos.Y, Viewport.MouseButton.Left);
            else if (e.MiddleButton == MouseButtonState.Pressed)
                screen?.MouseUp((int)mousePos.X, (int)mousePos.Y, Viewport.MouseButton.Middle);
            else if (e.RightButton == MouseButtonState.Pressed)
                screen?.MouseUp((int)mousePos.X, (int)mousePos.Y, Viewport.MouseButton.Right);

            screen?.MouseLeave();
        }

        private void FrostyViewport_MouseDown(object sender, MouseButtonEventArgs e)
        {
            Keyboard.Focus(this);
            wasAltUsed = Viewport.DXUT.BaseCamera.IsAltHeld;
            Point mousePos = e.GetPosition(this);
            if (e.ChangedButton == System.Windows.Input.MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
                Screen?.MouseDown((int)mousePos.X, (int)mousePos.Y, Viewport.MouseButton.Left);
            else if (e.ChangedButton == System.Windows.Input.MouseButton.Middle && e.ButtonState == MouseButtonState.Pressed)
                Screen?.MouseDown((int)mousePos.X, (int)mousePos.Y, Viewport.MouseButton.Middle);
            else if (e.ChangedButton == System.Windows.Input.MouseButton.Right && e.ButtonState == MouseButtonState.Pressed)
                Screen?.MouseDown((int)mousePos.X, (int)mousePos.Y, Viewport.MouseButton.Right);
        }

        private void FrostyViewport_MouseUp(object sender, MouseButtonEventArgs e)
        {
            Point mousePos = e.GetPosition(this);
            if (e.ChangedButton == System.Windows.Input.MouseButton.Left && e.ButtonState == MouseButtonState.Released)
                Screen?.MouseUp((int)mousePos.X, (int)mousePos.Y, Viewport.MouseButton.Left);
            else if (e.ChangedButton == System.Windows.Input.MouseButton.Middle && e.ButtonState == MouseButtonState.Released)
                Screen?.MouseUp((int)mousePos.X, (int)mousePos.Y, Viewport.MouseButton.Middle);
            else if (e.ChangedButton == System.Windows.Input.MouseButton.Right && e.ButtonState == MouseButtonState.Released)
                Screen?.MouseUp((int)mousePos.X, (int)mousePos.Y, Viewport.MouseButton.Right);
        }

        private void FrostyViewport_MouseMove(object sender, MouseEventArgs e)
        {
            Point mousePos = e.GetPosition(this);
            screen?.MouseMove((int)mousePos.X, (int)mousePos.Y);
        }

        public bool IsInDesignMode => DesignerProperties.GetIsInDesignMode(this);

        private void FrostyViewport_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ResizeBuffers();
        }

        private void FrostyViewport_Loaded(object sender, RoutedEventArgs e)
        {
            if (IsInDesignMode)
                return;

            // [Editor fix] read here for the error text, since the render thread can't read it
            if (TemplatedParent is FrostyAssetEditor editor && editor.AssetEntry != null)
                previewName = "The preview of " + editor.AssetEntry.Name;

            // notify screen we are returning
            screen?.Opened();

            // start the render thread
            StartRenderThread();

            // assign viewport to manager
            FrostyDeviceManager.Current.CurrentViewport = this;
        }

        private void FrostyViewport_Unloaded(object sender, RoutedEventArgs e)
        {
            if (bDisposed)
                return;

            // notify screen that we are closing (not necessarily shutting down)
            screen?.Closed();

            // stop the render thread
            StopRenderThread();
            
            // dipose of UI
            DisposeImages();
        }

        private void Dispatcher_ShutdownStarted(object sender, EventArgs e)
        {
            Shutdown();
        }

        private void StopRenderThread()
        {
            if (renderThread == null)
                return;

            renderThread.Abort();
            while (renderThread.IsAlive)
                Thread.Sleep(1);

            // [Editor fix] only for a thread that was stopped in the middle of an error
            DisposeSizeDependentBuffers();
        }

        private void StartRenderThread()
        {
            // [Editor fix] Loaded can come twice in a row, and two threads drawing at once crashed the Editor
            if (bDisposed || (renderThread != null && renderThread.IsAlive))
                return;

            bShutdownRenderThread = false;
            bFailed = false;
            renderThread = new Thread(new ThreadStart(ThreadCallback));
            renderThread.Start();
        }

        private void ResizeBuffers()
        {
            sizeChangedAt = Environment.TickCount;
            bResize = true;
        }

        // [Editor fix] while an edge is dragged the last picture is stretched, with a new one a few times a second. Drawing for every step held up the window
        private bool IsTimeToResize()
        {
            int now = Environment.TickCount;
            return viewportWidth <= 1 || now - sizeChangedAt >= 80 || now - resizedAt >= 150;
        }

        private void CreateSizeDependentBuffers()
        {
            if (backBuffer != null)
                return;

            viewportWidth = (ActualWidth < 1.0) ? 1 : (int)ActualWidth;
            viewportHeight = (ActualHeight < 1.0) ? 1 : (int)ActualHeight;

            backBuffer = new D3D11.Texture2D(Device, new D3D11.Texture2DDescription
            {
                BindFlags = D3D11.BindFlags.RenderTarget | D3D11.BindFlags.ShaderResource,
                Format = Format.B8G8R8A8_UNorm,
                Width = viewportWidth,
                Height = viewportHeight,
                MipLevels = 1,
                SampleDescription = new SampleDescription(1, 0),
                Usage = D3D11.ResourceUsage.Default,
                OptionFlags = D3D11.ResourceOptionFlags.None,
                CpuAccessFlags = D3D11.CpuAccessFlags.None,
                ArraySize = 1
            }) {DebugName = "BackBuffer"};

            backBufferRTV = new D3D11.RenderTargetView(Device, backBuffer) {DebugName = "BackBuffer (RTV)"};

            depthBuffer = new D3D11.Texture2D(Device, new D3D11.Texture2DDescription
            {
                ArraySize = 1,
                BindFlags = D3D11.BindFlags.DepthStencil | D3D11.BindFlags.ShaderResource,
                CpuAccessFlags = D3D11.CpuAccessFlags.None,
                Format = Format.R24G8_Typeless,
                Width = viewportWidth,
                Height = viewportHeight,
                MipLevels = 1,
                OptionFlags = D3D11.ResourceOptionFlags.None,
                SampleDescription = new SampleDescription(1, 0),
                Usage = D3D11.ResourceUsage.Default
            }) {DebugName = "DepthBuffer"};

            depthBufferDSV = new D3D11.DepthStencilView(Device, depthBuffer, new D3D11.DepthStencilViewDescription()
            {
                Dimension = D3D11.DepthStencilViewDimension.Texture2D,
                Flags = D3D11.DepthStencilViewFlags.None,
                Format = Format.D24_UNorm_S8_UInt,
                Texture2D = new D3D11.DepthStencilViewDescription.Texture2DResource {MipSlice = 0}
            }) {DebugName = "DepthBuffer (DSV)"};

            depthBufferSRV = new D3D11.ShaderResourceView(Device, depthBuffer, new D3D11.ShaderResourceViewDescription()
            {
                Dimension = ShaderResourceViewDimension.Texture2D,
                Format = Format.R24_UNorm_X8_Typeless,
                Texture2D = new D3D11.ShaderResourceViewDescription.Texture2DResource()
                {
                    MipLevels = 1,
                    MostDetailedMip = 0
                }
            }) {DebugName = "DepthBuffer (SRV)"};

            lock (frameLock)
            {
                UseOwnTarget();
                screen?.CreateSizeDependentBuffers();
            }

            Dispatcher.Invoke(() =>
            {
                if (imageSource != shownImage)
                    imageSource?.Dispose();
                imageSource = new FrostyRenderImage();
                imageSource.SetBackBuffer(backBuffer);
                // [Editor fix] after a change of size the last picture stays until the first new one is there. Without a picture the control has no size
                if (Source == null)
                    ShowImage();
            });
            resizedAt = Environment.TickCount;
        }

        // [Editor fix] another preview can have drawn since the last frame
        private void UseOwnTarget()
        {
            Device.ImmediateContext.OutputMerger.SetRenderTargets(depthBufferDSV, backBufferRTV);
            Device.ImmediateContext.Rasterizer.SetViewport(new SharpDX.Viewport(0, 0, viewportWidth, viewportHeight));
        }

        private void DisposeSizeDependentBuffers()
        {
            if (backBuffer == null)
                return;

            DisposeScreen(s => s.DisposeSizeDependentBuffers());

            depthBufferSRV?.Dispose();
            depthBufferDSV?.Dispose();
            depthBuffer?.Dispose();
            backBufferRTV?.Dispose();
            backBuffer.Dispose();
            backBuffer = null;
        }
        private void DisposeBuffers()
        {
            DisposeScreen(s => s.DisposeBuffers());
            DisposeSizeDependentBuffers();
        }

        // [Editor fix] disposing a half-made screen fails at its first missing buffer
        private void DisposeScreen(Action<Screen> dispose)
        {
            if (screen == null)
                return;

            try
            {
                dispose(screen);
            }
            catch (Exception e)
            {
                FrostySdk.DiagnosticLog.Detail("Preview buffers not disposed: " + e);
            }
        }
    }
}
