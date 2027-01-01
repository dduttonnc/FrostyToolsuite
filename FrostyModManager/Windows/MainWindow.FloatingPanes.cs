using Frosty.Controls;
using Frosty.Core;
using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace FrostyModManager
{
    // [Fork] Floating Panes option: the top bar, Available Mods and Applied Mods become separate windows
    public partial class MainWindow
    {
        private const string FloatKey = "FloatingPanes";
        private const string BarBoundsKey = "FloatingBarBounds";
        private const string AvailableBoundsKey = "FloatingAvailableBounds";
        private const string AppliedBoundsKey = "FloatingAppliedBounds";
        private const string MoveTogetherKey = "FloatingPanesMoveTogether";
        private const string MainBoundsKey = "MainWindowBounds";
        private const string MainMaximizedKey = "MainWindowMaximized";
        private const int WM_SYSCOMMAND = 0x0112;
        private const int SC_MINIMIZE = 0xF020;
        private const int SC_MAXIMIZE = 0xF030;
        private const int WM_NCCALCSIZE = 0x0083;
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_SIZING = 0x0214;
        private const int WM_EXITSIZEMOVE = 0x0232;
        private const int WVR_REDRAW = 0x0300;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int GWL_STYLE = -16;
        private const int WS_MAXIMIZEBOX = 0x10000;
        private const uint SWP_REFRESHFRAME = 0x0037;
        private const double BarGrip = 6;
        private const double PaneGap = 4;
        private const double TitleBarHeight = 32;

        private static MainWindow floatingHost;
        private static bool dialogHandlerAdded;

        private FrostyWindow availableWindow;
        private FrostyWindow appliedWindow;
        private bool floating;
        private bool closingPanes;
        private Rect dockedBounds;
        private double barHeight;
        private double paneSplit = 0.5;
        private bool moveTogether;
        private bool trackBar;
        private bool sizingBar;
        private Point lastBarPosition;
        private bool barWasMinimized;

        private void InitFloatingPanes()
        {
            floatingHost = this;
            SourceInitialized += (s, e) => RestoreMainBounds();
            Loaded += (s, e) =>
            {
                HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(BarWndProc);
                ApplyLayoutAndPanes();
            };
            IsVisibleChanged += (s, e) => ShowPanes(IsVisible);
            LocationChanged += Bar_LocationChanged;
            FrostyFontScale.ScaleChanged += FontScale_Changed;
            Closed += (s, e) => FrostyFontScale.ScaleChanged -= FontScale_Changed;

            if (!dialogHandlerAdded)
            {
                dialogHandlerAdded = true;
                EventManager.RegisterClassHandler(typeof(Window), LoadedEvent, new RoutedEventHandler(AnyWindow_Loaded));
            }
        }

        private void ApplyFloatingPanes()
        {
            bool wanted = Config.Get<bool>(FloatKey, false);
            moveTogether = Config.Get<bool>(MoveTogetherKey, false);
            floatingPanesMenuItem.IsChecked = wanted;
            resetPanesMenuItem.Visibility = wanted ? Visibility.Visible : Visibility.Collapsed;

            if (wanted == floating)
                return;

            if (wanted)
                FloatPanes();
            else
                DockPanes();
        }

        // [Fork] the top bar has a fixed height, which follows the Font Size option
        private void FontScale_Changed(double oldScale, double newScale)
        {
            if (!floating || closingPanes || oldScale <= 0)
                return;

            if (HasPages)
            {
                Dispatcher.BeginInvoke(new Action(ApplyV2FloatingPage), DispatcherPriority.Loaded);
                return;
            }

            barHeight = Math.Round(barHeight * newScale / oldScale);
            MaxHeight = double.PositiveInfinity;
            MinHeight = barHeight;
            MaxHeight = barHeight;
            Height = barHeight;
        }

        private void SetFloatingPanes(bool on)
        {
            Config.Add(FloatKey, on);
            ApplyFloatingPanes();
            Config.Save();
        }

        private void FloatPanes()
        {
            if (WindowState != WindowState.Normal)
                WindowState = WindowState.Normal;
            UpdateLayout();

            Rect work = SystemParameters.WorkArea;
            dockedBounds = new Rect(
                double.IsNaN(Left) ? work.Left + 40 : Left,
                double.IsNaN(Top) ? work.Top + 40 : Top,
                ActualWidth, ActualHeight);

            Grid host = FloatHost;
            if (!unreal && host.ActualWidth > 0)
                paneSplit = Math.Min(0.8, Math.Max(0.2, host.ColumnDefinitions[0].ActualWidth / host.ActualWidth));

            // what is left of the window without the two panels: title bar, menu and toolbar
            // [Fork] the panels are measured before the Font Size scale
            double scale = FrostyFontScale.Scale;
            barHeight = ActualHeight - (contentGrid.ActualHeight + contentGrid.Margin.Top + contentGrid.Margin.Bottom) * scale;
            if (double.IsNaN(barHeight) || barHeight < 60 * scale || barHeight > 200 * scale)
                barHeight = 98 * scale;
            if (HasPages)
                barHeight = MeasureV2BarHeight();

            Rect bar = LoadBounds(BarBoundsKey) ?? new Rect(dockedBounds.Left, dockedBounds.Top, dockedBounds.Width, barHeight);

            FrameworkElement left = FloatLeft;
            FrameworkElement right = FloatRight;
            Detach(left);
            Detach(right);
            host.Visibility = Visibility.Collapsed;
            rootGrid.Children.Remove(imagePanel);

            availableWindow = CreatePane(HasPages ? "Mod Collection" : "Available Mods", left, null);
            // the large screenshot shows over the pane that has the Description tab
            appliedWindow = CreatePane(v2 ? V2PackTitle : unreal || workbench ? "Load Order" : "Applied Mods", right, imagePanel);
            if (unreal || workbench)
                appliedWindow.MinWidth = 400 * scale; // room for the buttons above the load order

            floating = true;
            FrostyFontScale.SetKeepSize(this, true);
            MinWidth = 400;
            MinHeight = barHeight;
            MaxHeight = barHeight;
            Height = barHeight;
            Left = bar.Left;
            Top = bar.Top;
            Width = bar.Width;
            UpdateMaximizeButton();
            UpdateBarFrame();

            DefaultPaneBounds(out Rect available, out Rect applied);
            PlacePane(availableWindow, LoadBounds(AvailableBoundsKey) ?? available);
            PlacePane(appliedWindow, LoadBounds(AppliedBoundsKey) ?? applied);
            ShowPanes(IsVisible);

            lastBarPosition = new Point(Left, Top);
            trackBar = true;
            if (unreal)
                ApplyUnrealSizes();
            if (workbench)
                ApplyWorkbenchPage();
            if (HasPages)
                ApplyV2FloatingPage();
            if (Math.Abs(bar.Height - barHeight) > 2)
                MovePanesBelowBar(bar.Bottom);
        }

        // [Fork] UIv1 floats Available Mods and Applied Mods, UIv2 the Mod Collection and Active Pack cards, Unreal the Mod Collection and everything else on its Mods page, Workbench its two halves
        private FrameworkElement FloatLeft => workbench ? wb.CollectionPanel : unreal ? ui.CollectionPanel : v2 ? (FrameworkElement)v2LibraryCard : availablePanel;
        private FrameworkElement FloatRight => workbench ? wb.OrderPanel : unreal ? ui.WorkFrame : v2 ? (FrameworkElement)v2PackCard : appliedPanel;
        private Grid FloatHost => workbench ? wb.ModsPage : unreal ? ui.ModsPage : v2 ? v2ModsPage : contentGrid;

        private void SetBarHeight(double height)
        {
            MaxHeight = double.PositiveInfinity;
            MinHeight = height;
            MaxHeight = height;
            Height = height;
        }

        // [Fork] the bar can be higher than when the panes were placed, in another layout or Font Size
        private void MovePanesBelowBar(double oldBottom)
        {
            foreach (FrostyWindow pane in new[] { availableWindow, appliedWindow })
            {
                bool beside = pane.Left >= Left + Width || pane.Left + pane.Width <= Left;
                if (pane.Top <= Top || beside || pane.WindowState != WindowState.Normal)
                    continue;

                double move = Top + barHeight + PaneGap - pane.Top;
                bool attached = Math.Abs(pane.Top - oldBottom - PaneGap) <= 2;
                if (move <= 0 && !attached)
                    continue;
                pane.Top += move;
                pane.Height = Math.Max(pane.MinHeight, pane.Height - move);
            }
        }

        private void DockPanes()
        {
            StoreFloatingBounds();
            floating = false;
            trackBar = false;
            showAvailableButton.Visibility = Visibility.Collapsed;
            showAppliedButton.Visibility = Visibility.Collapsed;

            closingPanes = true;
            ClosePane(availableWindow);
            ClosePane(appliedWindow);
            closingPanes = false;
            availableWindow = null;
            appliedWindow = null;

            if (unreal)
            {
                ui.WorkArea.Children.Add(ui.CollectionPanel);
                ui.ModsPage.Children.Add(ui.WorkFrame);
                ApplyUnrealSizes();
                ApplyUnrealPage();
            }
            else if (workbench)
            {
                wb.ModsPage.Children.Add(wb.CollectionPanel);
                wb.ModsPage.Children.Add(wb.OrderPanel);
                ApplyWorkbenchPage();
            }
            else if (v2)
            {
                v2ModsPage.Children.Insert(0, v2LibraryCard);
                v2ModsPage.Children.Add(v2PackCard);
                v2ModsPage.Visibility = v2ModsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                availablePanel.Margin = new Thickness(0, 0, original ? 0 : 3, 0);
                appliedPanel.Margin = new Thickness(original ? 0 : 3, 0, 0, 0);
                contentGrid.Children.Insert(0, availablePanel);
                contentGrid.Children.Add(appliedPanel);
                contentGrid.Visibility = Visibility.Visible;
            }
            rootGrid.Children.Add(imagePanel);

            FrostyFontScale.SetKeepSize(this, false);
            ClearValue(MinWidthProperty);
            ClearValue(MinHeightProperty);
            ClearValue(MaxHeightProperty);
            Width = dockedBounds.Width;
            Height = dockedBounds.Height;
            UpdateMaximizeButton();
            UpdateBarFrame();
        }

        private FrostyWindow CreatePane(string title, FrameworkElement panel, UIElement overlay)
        {
            panel.Margin = new Thickness(0);

            Grid inner = new Grid { Margin = new Thickness(6) };
            inner.Children.Add(panel);

            Grid host = new Grid();
            host.SetResourceReference(Panel.BackgroundProperty, "WindowBackground");
            host.Children.Add(inner);
            if (overlay != null)
                host.Children.Add(overlay);

            FrostyWindow pane = new FrostyWindow
            {
                Title = title,
                Icon = Icon,
                Content = host,
                Owner = this,
                ShowInTaskbar = false,
                ShowActivated = false,
                AllowDrop = true,
                MinWidth = 320,
                MinHeight = 240,
                WindowStartupLocation = WindowStartupLocation.Manual
            };
            FrostyFontScale.SetKeepSize(pane, true);
            // the panels use styles and converters kept in this window's resources
            pane.Resources.MergedDictionaries.Add(Resources);
            pane.DragOver += FrostyWindow_DragOver;
            pane.Drop += FrostyWindow_Drop;
            pane.Closing += Pane_Closing;
            pane.StateChanged += Pane_StateChanged;
            pane.Loaded += Pane_Loaded;
            return pane;
        }

        private static void ClosePane(Window pane)
        {
            if (pane == null)
                return;

            Grid host = (Grid)pane.Content;
            ((Grid)host.Children[0]).Children.Clear();
            host.Children.Clear();
            pane.Close();
        }

        private static void PlacePane(Window pane, Rect bounds)
        {
            if (pane.WindowState != WindowState.Normal)
                pane.WindowState = WindowState.Normal;
            pane.Left = bounds.Left;
            pane.Top = bounds.Top;
            pane.Width = Math.Max(pane.MinWidth, bounds.Width);
            pane.Height = Math.Max(pane.MinHeight, bounds.Height);
        }

        // under the bar, side by side, the way the single window looks
        private void DefaultPaneBounds(out Rect available, out Rect applied)
        {
            double top = Top + barHeight + PaneGap;
            double height = dockedBounds.Height - barHeight - PaneGap;
            double availableWidth = Math.Round((Width - PaneGap) * paneSplit);

            available = new Rect(Left, top, availableWidth, height);
            applied = new Rect(Left + availableWidth + PaneGap, top, Width - PaneGap - availableWidth, height);
        }

        private void ShowPanes(bool show)
        {
            if (!floating || closingPanes)
                return;

            // [Fork] UIv2: the Plugins, Dex Mods and Log pages show in the bar, the mod panes wait behind
            show = show && !V2PageOverPanes;

            foreach (Window pane in new Window[] { availableWindow, appliedWindow })
            {
                if (!show)
                    pane.Hide();
                else if (!pane.IsVisible && !IsPaneMinimized(pane))
                    pane.Show();
            }
        }

        private Button ShowButtonFor(Window pane)
        {
            return (pane == availableWindow) ? showAvailableButton : showAppliedButton;
        }

        private bool IsPaneMinimized(Window pane)
        {
            return ShowButtonFor(pane).Visibility == Visibility.Visible;
        }

        // a minimized pane is hidden, and its button on the top bar brings it back
        private void SetPaneMinimized(Window pane, bool minimized)
        {
            ShowButtonFor(pane).Visibility = minimized ? Visibility.Visible : Visibility.Collapsed;
            if (minimized)
            {
                pane.Hide();
            }
            else if (IsVisible && !V2PageOverPanes)
            {
                pane.Show();
                pane.Activate();
            }
        }

        private bool RestoreMinimizedPanes()
        {
            bool restored = false;
            foreach (Window pane in new Window[] { availableWindow, appliedWindow })
            {
                if (IsPaneMinimized(pane))
                {
                    SetPaneMinimized(pane, false);
                    restored = true;
                }
            }
            return restored;
        }

        private void showPaneButton_Click(object sender, RoutedEventArgs e)
        {
            if (floating)
                SetPaneMinimized((sender == showAvailableButton) ? availableWindow : appliedWindow, false);
        }

        private void Pane_Loaded(object sender, RoutedEventArgs e)
        {
            Window pane = (Window)sender;
            pane.Loaded -= Pane_Loaded;

            // the title bar button would leave a stub above the taskbar
            if (pane.Template?.FindName("minimizeButton", pane) is Button button)
            {
                button.Command = null;
                button.Click += (s, a) => SetPaneMinimized(pane, true);
            }
        }

        // the close button on a pane puts both panes back in the main window
        private void Pane_Closing(object sender, CancelEventArgs e)
        {
            if (closingPanes)
                return;

            e.Cancel = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (closingPanes || !floating || PresentationSource.FromVisual((Window)sender) == null)
                    return;

                SetFloatingPanes(false);
                App.Logger.Log("Floating Panes turned off. Turn it back on with Tools > Floating Panes.");
            }));
        }

        // minimized another way, such as Win+Down
        private void Pane_StateChanged(object sender, EventArgs e)
        {
            Window pane = (Window)sender;
            if (pane.WindowState != WindowState.Minimized)
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!floating || closingPanes)
                    return;

                pane.WindowState = WindowState.Normal;
                SetPaneMinimized(pane, true);
            }));
        }

        private IntPtr BarWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_EXITSIZEMOVE)
                sizingBar = false;
            if (!floating || closingPanes)
                return IntPtr.Zero;

            if (msg == WM_SYSCOMMAND)
            {
                int command = (int)(wParam.ToInt64() & 0xFFF0);
                // a click on the taskbar button while a pane is minimized brings the pane back instead of minimizing the rest
                if (command == SC_MINIMIZE)
                    handled = RestoreMinimizedPanes();
                else if (command == SC_MAXIMIZE)
                    handled = true;
            }
            else if (msg == WM_NCCALCSIZE)
            {
                // the bar fills its whole window, a strip of system frame showed at the right edge
                handled = true;
                return new IntPtr(wParam != IntPtr.Zero ? WVR_REDRAW : 0);
            }
            else if (msg == WM_NCHITTEST)
            {
                int side = BarSideAt(hwnd, lParam);
                if (side != 0)
                {
                    handled = true;
                    return new IntPtr(side);
                }
            }
            else if (msg == WM_SIZING)
            {
                sizingBar = true;
            }
            return IntPtr.Zero;
        }

        // the left and right ends of the bar resize it, in every row
        private int BarSideAt(IntPtr hwnd, IntPtr lParam)
        {
            if (WindowState != WindowState.Normal || !GetWindowRect(hwnd, out RECT rect))
                return 0;
            int x = unchecked((short)(lParam.ToInt64() & 0xFFFF));
            int y = unchecked((short)((lParam.ToInt64() >> 16) & 0xFFFF));
            if (y < rect.Top || y >= rect.Bottom)
                return 0;
            int grip = (int)Math.Round(BarGrip * ToDevice().M11);
            if (x >= rect.Left && x < rect.Left + grip)
                return HTLEFT;
            if (x < rect.Right && x >= rect.Right - grip)
                return HTRIGHT;
            return 0;
        }

        // the bar has a fixed height, so it cannot be maximized or snapped to the top of the screen
        private void UpdateBarFrame()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return;
            int style = GetWindowLong(hwnd, GWL_STYLE);
            int wanted = floating ? (style & ~WS_MAXIMIZEBOX) : (style | WS_MAXIMIZEBOX);
            if (wanted != style)
                SetWindowLong(hwnd, GWL_STYLE, wanted);
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_REFRESHFRAME);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int index, int value);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        // Move Panes Together option: the panes follow the top bar when it is dragged
        private void Bar_LocationChanged(object sender, EventArgs e)
        {
            // a minimized window reports -32000
            if (!trackBar || WindowState != WindowState.Normal || double.IsNaN(Left) || double.IsNaN(Top) || Left <= -30000 || Top <= -30000)
                return;

            Vector moved = new Point(Left, Top) - lastBarPosition;
            lastBarPosition = new Point(Left, Top);
            if (!moveTogether || sizingBar)
                return;

            foreach (Window pane in new Window[] { availableWindow, appliedWindow })
            {
                if (pane.WindowState == WindowState.Normal)
                {
                    pane.Left += moved.X;
                    pane.Top += moved.Y;
                }
            }
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (!floating)
                return;

            UpdateMaximizeButton();
            if (WindowState == WindowState.Maximized)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (floating && WindowState == WindowState.Maximized)
                        WindowState = WindowState.Normal;
                }));
                return;
            }
            if (WindowState == WindowState.Normal)
                Dispatcher.BeginInvoke(new Action(() => { if (floating && !closingPanes) UpdateBarFrame(); }));

            // restoring Frosty brings every pane back, minimized ones too
            if (WindowState == WindowState.Minimized)
            {
                barWasMinimized = true;
            }
            else if (barWasMinimized)
            {
                barWasMinimized = false;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (floating && !closingPanes)
                        RestoreMinimizedPanes();
                }));
            }
        }

        private void UpdateMaximizeButton()
        {
            if (Template?.FindName("maximizeButton", this) is Button button)
                button.Visibility = (floating || WindowState == WindowState.Maximized) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void FloatingPanesClosing()
        {
            StoreWindowBounds();

            // the panes close with this window
            closingPanes = true;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => closingPanes = false));
        }

        private void StoreWindowBounds()
        {
            StoreMainBounds();
            StoreFloatingBounds();
        }

        // [Fork] the main window opens where and how big it was last time; kept without the Font Size scale, which is applied on load
        private void StoreMainBounds()
        {
            if (floating || !IsLoaded)
                return;

            if (WindowState != WindowState.Minimized)
                Config.Add(MainMaximizedKey, WindowState == WindowState.Maximized);
            Rect bounds = (WindowState == WindowState.Normal) ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
            if (bounds.IsEmpty || double.IsNaN(bounds.Left) || double.IsNaN(bounds.Top) || bounds.Left <= -30000)
                return;

            double scale = FrostyFontScale.Scale;
            Config.Add(MainBoundsKey, string.Format(CultureInfo.InvariantCulture, "{0:0},{1:0},{2:0},{3:0}", bounds.Left, bounds.Top, bounds.Width / scale, bounds.Height / scale));
        }

        private void RestoreMainBounds()
        {
            Rect? saved = LoadBounds(MainBoundsKey);
            if (saved == null)
                return;

            Rect bounds = saved.Value;
            bool maximized = Config.Get<bool>(MainMaximizedKey, false);
            // a maximized window is not resized by the scale on load
            double scale = maximized ? FrostyFontScale.Scale : 1.0;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = bounds.Left;
            Top = bounds.Top;
            Width = bounds.Width * scale;
            Height = bounds.Height * scale;
            if (maximized)
                WindowState = WindowState.Maximized;
        }

        private void StoreFloatingBounds()
        {
            if (!floating)
                return;

            StoreBounds(BarBoundsKey, this, barHeight);
            StoreBounds(AvailableBoundsKey, availableWindow);
            StoreBounds(AppliedBoundsKey, appliedWindow);
        }

        private static void StoreBounds(string key, Window window, double? height = null)
        {
            Rect bounds = (window.WindowState == WindowState.Normal)
                ? new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight)
                : window.RestoreBounds;
            if (bounds.IsEmpty || double.IsNaN(bounds.Left) || double.IsNaN(bounds.Top))
                return;

            Config.Add(key, string.Format(CultureInfo.InvariantCulture, "{0:0},{1:0},{2:0},{3:0}", bounds.Left, bounds.Top, bounds.Width, height ?? bounds.Height));
        }

        // null when nothing is saved or the saved spot is no longer on a screen
        private Rect? LoadBounds(string key)
        {
            string[] parts = (Config.Get<string>(key, "") ?? "").Split(',');
            double[] values = new double[4];
            if (parts.Length != 4)
                return null;
            for (int i = 0; i < 4; i++)
            {
                if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
                    return null;
            }
            if (values[2] < 100 || values[3] < 60)
                return null;

            Rect bounds = new Rect(values[0], values[1], values[2], values[3]);
            return IsOnScreen(bounds) ? bounds : (Rect?)null;
        }

        // enough of the title bar must be on a screen to grab it
        private bool IsOnScreen(Rect bounds)
        {
            Matrix toDevice = ToDevice();
            System.Drawing.Rectangle titleBar = new System.Drawing.Rectangle(
                (int)(bounds.Left * toDevice.M11), (int)(bounds.Top * toDevice.M22),
                (int)(bounds.Width * toDevice.M11), (int)(TitleBarHeight * toDevice.M22));

            foreach (Forms.Screen screen in Forms.Screen.AllScreens)
            {
                System.Drawing.Rectangle visible = System.Drawing.Rectangle.Intersect(screen.WorkingArea, titleBar);
                if (visible.Width >= 100 && visible.Height >= titleBar.Height / 2)
                    return true;
            }
            return false;
        }

        private Matrix ToDevice()
        {
            return PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        }

        private void floatingPanesMenuItem_Click(object sender, RoutedEventArgs e)
        {
            SetFloatingPanes(floatingPanesMenuItem.IsChecked);
        }

        private void resetPanesMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (!floating)
                return;
            if (V2PageOverPanes)
                ModsPageTab.IsChecked = true;

            Width = dockedBounds.Width;
            DefaultPaneBounds(out Rect available, out Rect applied);
            PlacePane(availableWindow, available);
            PlacePane(appliedWindow, applied);

            RestoreMinimizedPanes();
        }

        // a dialog centered on a bar at the top of the screen would open with its title bar off the screen
        private static void AnyWindow_Loaded(object sender, RoutedEventArgs e)
        {
            MainWindow main = floatingHost;
            if (main == null || !main.floating || !(sender is Window window))
                return;
            if (window == main || window == main.availableWindow || window == main.appliedWindow)
                return;
            if (!(window.Top < main.Top) || window.Left >= main.Left + main.ActualWidth || window.Left + window.ActualWidth <= main.Left)
                return;

            IntPtr handle = new WindowInteropHelper(main).Handle;
            double screenTop = Forms.Screen.FromHandle(handle).WorkingArea.Top / main.ToDevice().M22;
            if (window.Top < screenTop)
                window.Top = screenTop;
        }
    }
}
