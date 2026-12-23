using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;

namespace Frosty.Core.Windows
{
    // [Fork] taskbar progress without WPF's Window.TaskbarItemInfo, which also sends thumbnail button updates that crash inside explorerframe.dll on Windows 11 24H2 and later
    public static class TaskbarProgress
    {
        private static readonly ConditionalWeakTable<Window, TaskbarButton> buttons = new ConditionalWeakTable<Window, TaskbarButton>();
        private static readonly int taskbarButtonCreated = RegisterWindowMessage("TaskbarButtonCreated");

        public static TaskbarItemInfo For(Window window) => buttons.GetValue(window, w => new TaskbarButton(w)).Info;

        private sealed class TaskbarButton
        {
            public readonly TaskbarItemInfo Info = new TaskbarItemInfo();
            private readonly Window window;
            private ITaskbarList3 taskbar;
            private int? stateSent;

            public TaskbarButton(Window inWindow)
            {
                window = inWindow;
                Info.Changed += (s, e) => Apply();

                if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
                    Hook();
                else
                    window.SourceInitialized += (s, e) => Hook();
            }

            private void Hook()
            {
                // no handle: the window closed while it was still opening (key prompt cancelled)
                IntPtr handle = new WindowInteropHelper(window).Handle;
                HwndSource source = handle != IntPtr.Zero ? HwndSource.FromHwnd(handle) : null;
                if (source == null)
                    return;

                // when run as administrator, Windows blocks Explorer's message unless it's allowed
                ChangeWindowMessageFilterEx(source.Handle, taskbarButtonCreated, 1, IntPtr.Zero);
                source.AddHook(WndProc);
            }

            private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
            {
                if (msg == taskbarButtonCreated)
                {
                    stateSent = null;
                    Apply();
                }
                return IntPtr.Zero;
            }

            private void Apply()
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return;

                try
                {
                    if (taskbar == null)
                    {
                        taskbar = (ITaskbarList3)new TaskbarList();
                        if (taskbar.HrInit() < 0)
                        {
                            Release();
                            return;
                        }
                    }

                    TaskbarItemProgressState state = Info.ProgressState;
                    int flags = ToNative(state);
                    int hr = 0;
                    if (stateSent != flags)
                    {
                        hr = taskbar.SetProgressState(hwnd, flags);
                        stateSent = (hr >= 0) ? flags : (int?)null;
                    }
                    if (hr >= 0 && (state == TaskbarItemProgressState.Normal || state == TaskbarItemProgressState.Error || state == TaskbarItemProgressState.Paused))
                        hr = taskbar.SetProgressValue(hwnd, (ulong)(Info.ProgressValue * 1000), 1000);

                    // Explorer isn't running: start over when it makes a new taskbar button
                    if (hr == InvalidWindowHandle || hr == NotImplemented)
                        Release();
                }
                catch (Exception)
                {
                    Release();
                }
            }

            private void Release()
            {
                if (taskbar != null)
                    Marshal.ReleaseComObject(taskbar);
                taskbar = null;
                stateSent = null;
            }

            private static int ToNative(TaskbarItemProgressState state)
            {
                switch (state)
                {
                    case TaskbarItemProgressState.Indeterminate: return 0x1;
                    case TaskbarItemProgressState.Normal: return 0x2;
                    case TaskbarItemProgressState.Error: return 0x4;
                    case TaskbarItemProgressState.Paused: return 0x8;
                    default: return 0x0;
                }
            }
        }

        private const int InvalidWindowHandle = unchecked((int)0x80070578);
        private const int NotImplemented = unchecked((int)0x80004001);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string message);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, int message, int action, IntPtr changeFilterStruct);

        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090"), ClassInterface(ClassInterfaceType.None)]
        private class TaskbarList
        {
        }

        // only the methods up to SetProgressState, in vtable order; the thumbnail button methods are never called
        [ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITaskbarList3
        {
            [PreserveSig] int HrInit();
            [PreserveSig] int AddTab(IntPtr hwnd);
            [PreserveSig] int DeleteTab(IntPtr hwnd);
            [PreserveSig] int ActivateTab(IntPtr hwnd);
            [PreserveSig] int SetActiveAlt(IntPtr hwnd);
            [PreserveSig] int MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);
            [PreserveSig] int SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
            [PreserveSig] int SetProgressState(IntPtr hwnd, int flags);
        }
    }
}
