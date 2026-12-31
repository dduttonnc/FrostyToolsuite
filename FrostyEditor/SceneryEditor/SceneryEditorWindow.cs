using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using FrostyEditor.Docking;
using FrostyEditor.Windows;
using Forms = System.Windows.Forms;

namespace FrostyEditor.Scenery
{
    public class SceneryEditorWindow : FrostyWindow
    {
        public const string BuildNumber = "29", BuildName = "SE Build " + BuildNumber;

        private const string BoundsKey = "SceneryEditorWindowBounds";
        private const string MaximizedKey = "SceneryEditorWindowMaximized";

        public static readonly DependencyProperty MenuBarProperty = DependencyProperty.Register("MenuBar", typeof(object), typeof(SceneryEditorWindow));
        public object MenuBar
        {
            get => GetValue(MenuBarProperty);
            set => SetValue(MenuBarProperty, value);
        }

        // next to the title, with a star while something in it isn't saved
        public static readonly DependencyProperty ProjectNameProperty = DependencyProperty.Register("ProjectName", typeof(string), typeof(SceneryEditorWindow));
        public string ProjectName
        {
            get => (string)GetValue(ProjectNameProperty);
            set => SetValue(ProjectNameProperty, value);
        }

        private static SceneryEditorWindow opened;
        private static bool isWatching;

        // it opened at its place, or closed
        public static event EventHandler Placed;

        private readonly SceneryEditor editor = new SceneryEditor();
        private readonly MainWindow mainWindow = (MainWindow)Application.Current.MainWindow;
        private FrostyProject project;
        private bool wasInMainWindow;
        private bool areMonitorsNew;

        private static DependencyPropertyDescriptor ExplorerItems => DependencyPropertyDescriptor.FromProperty(FrostyDataExplorer.ItemsSourceProperty, typeof(FrostyDataExplorer));

        static SceneryEditorWindow()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(SceneryEditorWindow), new FrameworkPropertyMetadata(typeof(SceneryEditorWindow)));
        }

        public static void Open()
        {
            if (opened == null)
            {
                if (!isWatching)
                    Application.Current.MainWindow.Activated += (s, e) => SceneryEditor.NoteSaved();
                isWatching = true;
                SceneryEditor.NoteSaved();
                opened = new SceneryEditorWindow();
                opened.Show();
            }
            BringToFront(opened);
        }

        // puts typed numbers into the project before it is saved or closed, false when the user cancelled
        public static bool CommitTyped() => opened == null || opened.editor.FinishChanges();

        // false when something was found that the user wants to look at first, then the window shows it
        public static bool MayExport()
        {
            if (SceneryEditor.MayExport(out List<SceneryCheck.Finding> findings))
            {
                opened?.editor.CloseFindings();
                return true;
            }
            Open();
            opened.editor.ShowFindings(findings);
            return false;
        }

        private static string lastError;
        private static string lastLogged;
        private static DateTime lastErrorAt;

        // an error in this window doesn't have to close the whole Editor. Keys, the mouse and timers get here, buttons say it themselves.
        // What the main window does for this one stays its own
        public static bool Catches(Exception error)
        {
            string all = error.ToString();
            if (opened == null || error is OutOfMemoryException || !all.Contains(typeof(SceneryEditorWindow).Namespace + ".") || all.Contains("." + nameof(RunFromBar) + "("))
                return false;
            // some come with every move of the mouse
            bool isKnown = error.Message == lastError && DateTime.Now - lastErrorAt < TimeSpan.FromSeconds(10);
            lastErrorAt = DateTime.Now;
            if (!isKnown || all != lastLogged)
                App.Logger.LogError("Scenery Editor: {0}", all);
            lastLogged = all;
            if (isKnown)
                return true;
            lastError = error.Message;
            Mouse.Capture(null);
            FrostyMessageBox.Show("Something went wrong.\n\n" + error.Message, "Scenery Editor");
            lastErrorAt = DateTime.Now;
            return true;
        }

        public static void BringToFront(Window window)
        {
            if (window.WindowState == WindowState.Minimized)
                SystemCommands.RestoreWindow(window);
            window.Activate();
            // the active one can still be behind another
            BringWindowToTop(new WindowInteropHelper(window).Handle);
        }

        private SceneryEditorWindow()
        {
            Title = "Scenery Editor (" + BuildName + ")";
            Icon = mainWindow.Icon;
            MinWidth = 900;
            MinHeight = 520;
            Width = Math.Min(1500, SystemParameters.WorkArea.Width);
            Height = Math.Min(900, SystemParameters.WorkArea.Height);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            // this window has its own look, whatever theme the Editor has
            Resources.MergedDictionaries.Add(SceneryEditor.Look);
            EditorBar bar = new EditorBar(mainWindow, RunFromBar);
            MenuBar = bar.Menu;
            editor.FileBar = bar.File;
            editor.ModBar = bar.Mod;
            Content = editor;
            editor.Changed += ShowProjectName;
            ShowProjectName();
            AddHandler(ToolTipService.ToolTipOpeningEvent, new ToolTipEventHandler(DressToolTip));

            project = mainWindow.Project;
            mainWindow.Activated += MainWindow_Activated;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += MonitorsChanged;
            ExplorerItems.AddValueChanged(Frosty.Core.App.EditorWindow.DataExplorer, Explorer_ItemsChanged);
        }

        private void ShowProjectName() => ProjectName = project == null ? "" : project.DisplayName + (project.IsDirty ? "*" : "");

        // a tip opens outside of the window, where only the Editor's theme counts
        private static void DressToolTip(object sender, ToolTipEventArgs e)
        {
            if (!(e.OriginalSource is FrameworkElement owner) || !(owner.ToolTip is string text))
                return;
            ToolTip tip = new ToolTip { Content = text };
            tip.Resources.MergedDictionaries.Add(SceneryEditor.Look);
            owner.SetCurrentValue(ToolTipProperty, tip);
        }

        private void MainWindow_Activated(object sender, EventArgs e)
        {
            wasInMainWindow = true;
            Frosty.Core.App.WorkWindow = null;
            editor.CheckSaved();
        }

        // something from the main window's menu or icon bar
        private void RunFromBar(Action action)
        {
            if (!editor.FinishChanges())
                return;
            List<object> tabs = Tabs.Items.Cast<object>().ToList();
            action();
            if (Frosty.Core.App.EditorWindow == null)
                return;
            editor.CheckSaved();
            // an import that only changes files the game already has doesn't fill the list again
            CheckProject();
            ShowProjectName();
            // a plugin's dialog can still lift the main window, and a tab that was opened is to be seen
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                if (!tabs.Contains(Tabs.SelectedItem))
                    BringToFront(mainWindow);
                else if (opened == this && Application.Current.Windows.OfType<Window>().All(w => !w.IsActive || w == mainWindow || w == this))
                    BringToFront(this);
            }));
        }

        private Selector Tabs => mainWindow.TabControl;

        // the list is filled again for every new or opened project, a moment before the project itself is there, and after an import
        private void Explorer_ItemsChanged(object sender, EventArgs e)
        {
            if (Frosty.Core.App.EditorWindow.DataExplorer.ItemsSource != null)
                Dispatcher.BeginInvoke(new Action(CheckProject));
        }

        private void CheckProject()
        {
            if (project == mainWindow.Project)
            {
                editor.Reload();
                return;
            }
            project = mainWindow.Project;
            editor.ShowNewProject();
            ShowProjectName();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            Frosty.Core.App.WorkWindow = this;
            if (!wasInMainWindow || Frosty.Core.App.EditorWindow == null)
                return;
            editor.CheckSaved();
            wasInMainWindow = !editor.Reload();
            // or the click that brought the window to the front hits rows that are gone
            editor.UpdateLayout();
            ShowProjectName();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            // new, open, save and save as. While the mouse drags something S flies back, also with Ctrl held down
            if (e.Key != Key.S && e.Key != Key.N && e.Key != Key.O || e.IsRepeat || Mouse.Captured is RoomMap)
                return;
            RoutedCommand command = mainWindow.CommandBindings.Cast<CommandBinding>().Select(b => b.Command).OfType<RoutedCommand>()
                .FirstOrDefault(c => c.InputGestures.Cast<InputGesture>().Any(g => g.Matches(this, e)));
            if (command == null)
                return;
            e.Handled = true;
            RunFromBar(() => command.Execute(null, mainWindow));
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (!e.Cancel && !editor.FinishChanges())
                e.Cancel = true;
            if (!e.Cancel)
                StoreBounds();
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            opened = null;
            Placed?.Invoke(this, EventArgs.Empty);
            Frosty.Core.App.WorkWindow = null;
            mainWindow.Activated -= MainWindow_Activated;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= MonitorsChanged;
            if (Frosty.Core.App.EditorWindow != null)
                ExplorerItems.RemoveValueChanged(Frosty.Core.App.EditorWindow.DataExplorer, Explorer_ItemsChanged);
        }

        #region -- Size and place --

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            PlaceWindow();
            // again once it shows, since a screen with another scale can resize it
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                PlaceWindow();
                Placed?.Invoke(this, EventArgs.Empty);
            }));
        }

        // Windows moves it off a monitor that went away, but it can end up where the mouse doesn't get to
        private async void MonitorsChanged(object sender, EventArgs e)
        {
            areMonitorsNew = true;
            await Task.Delay(1500);
            CheckMonitor();
        }

        private void CheckMonitor()
        {
            if (opened != this || !areMonitorsNew || WindowState == WindowState.Minimized)
                return;
            areMonitorsNew = false;
            if (!DockScreen.IsReachable(DockScreen.GetBounds(this)))
            {
                StoreBounds();
                PlaceWindow();
            }
            Placed?.Invoke(this, EventArgs.Empty);
        }

        // Windows can minimize it along with its monitor
        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            Dispatcher.BeginInvoke(new Action(CheckMonitor));
        }

        private void StoreBounds()
        {
            Placement placement = Placement.Empty;
            if (!GetWindowPlacement(new WindowInteropHelper(this).Handle, ref placement))
                return;
            bool isMaximized = placement.ShowCommand == ShowMaximized || (placement.ShowCommand == ShowMinimized && (placement.Flags & RestoresMaximized) != 0);
            Config.Add(BoundsKey, string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", placement.Left, placement.Top, placement.Right - placement.Left, placement.Bottom - placement.Top));
            Config.Add(MaximizedKey, isMaximized);
            Config.Save();
        }

        private void PlaceWindow()
        {
            int[] saved = Config.Get(BoundsKey, "").Split(',').Select(t => int.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) ? value : 0).ToArray();
            if (saved.Length != 4 || saved[2] < 100 || saved[3] < 100)
                return;

            // the screen it was on can be gone or smaller now
            System.Drawing.Rectangle screen = DockScreen.NearestTo(new Int32Rect(saved[0], saved[1], saved[2], saved[3])).WorkingArea;
            // a placement counts from the corner of the main screen's work area
            Forms.Screen main = Forms.Screen.PrimaryScreen;
            screen.Offset(main.Bounds.X - main.WorkingArea.X, main.Bounds.Y - main.WorkingArea.Y);
            int width = Math.Min(saved[2], screen.Width), height = Math.Min(saved[3], screen.Height);
            Placement placement = Placement.Empty;
            placement.ShowCommand = Config.Get(MaximizedKey, false) ? ShowMaximized : ShowNormal;
            placement.Left = Math.Max(screen.Left, Math.Min(saved[0], screen.Right - width));
            placement.Top = Math.Max(screen.Top, Math.Min(saved[1], screen.Bottom - height));
            placement.Right = placement.Left + width;
            placement.Bottom = placement.Top + height;
            SetWindowPlacement(new WindowInteropHelper(this).Handle, ref placement);
        }

        private const int ShowNormal = 1;
        private const int ShowMinimized = 2;
        private const int ShowMaximized = 3;
        private const int RestoresMaximized = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct Placement
        {
            public int Length, Flags, ShowCommand, MinimizedX, MinimizedY, MaximizedX, MaximizedY, Left, Top, Right, Bottom;

            public static Placement Empty => new Placement { Length = Marshal.SizeOf(typeof(Placement)), MinimizedX = -1, MinimizedY = -1, MaximizedX = -1, MaximizedY = -1 };
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowPlacement(IntPtr window, ref Placement placement);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPlacement(IntPtr window, ref Placement placement);

        #endregion

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr window);
    }
}
