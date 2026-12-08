using Frosty.Controls;
using Frosty.Core;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace FrostyModManager
{
    // [DAI fix] Single Instance option: a second Mod Manager asks whether to end the one already running
    public static class SingleInstance
    {
        private const int RestartWaitMs = 15000;
        private const int CloseWaitMs = 3000;
        private const int EndWaitMs = 5000;

        // false when the other copy stays, so this one has to close
        public static bool Check()
        {
            if (!Config.Get<bool>("SingleInstance", true))
                return true;

            List<int> others = Others();

            // a Frosty that restarted itself into this one is still closing
            int parent = ParentProcessId();
            if (others.Contains(parent))
                WaitForExit(parent, RestartWaitMs);
            others = others.Where(IsRunning).ToList();
            if (others.Count == 0)
                return true;

            // without this, closing the message box before any window is open would end this copy
            ShutdownMode mode = Application.Current.ShutdownMode;
            Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try
            {
                if (FrostyMessageBox.Show(Question(others), "Universal Frosty Mod Manager", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                {
                    App.Logger.Log("Universal Frosty Mod Manager is already running, closing this copy");
                    return false;
                }

                foreach (int id in others)
                    End(id);

                if (others.Any(id => !WaitForExit(id, 2000)))
                {
                    FrostyMessageBox.Show("The other copy of Universal Frosty Mod Manager couldn't be ended. It may be running as administrator.\r\n\r\nClose it yourself and start Frosty again.", "Universal Frosty Mod Manager");
                    return false;
                }

                App.Logger.Log("Ended the copy of Universal Frosty Mod Manager that was already running");

                // the other copy saves its settings as it closes
                try
                {
                    Config.Load();
                }
                catch (Exception e)
                {
                    App.Logger.LogWarning("Settings couldn't be read again: {0}", e.Message);
                }
                return true;
            }
            finally
            {
                Application.Current.ShutdownMode = mode;
            }
        }

        private static string Question(List<int> others)
        {
            bool one = others.Count == 1;
            string text = one
                ? "Universal Frosty Mod Manager is already running."
                : $"{others.Count} other copies of Universal Frosty Mod Manager are already running.";

            if (others.Any(id => InstanceMarks.IsSet(InstanceMarks.ApplyingMods, id)))
                text += $"\r\n\r\n{(one ? "It" : "One of them")} is applying mods right now. Ending it stops that part way, and ModData may have to be rebuilt.";
            else if (others.Any(id => InstanceMarks.IsSet(InstanceMarks.WaitingForGame, id)))
                text += $"\r\n\r\n{(one ? "It" : "One of them")} is waiting in the background for a game to close. If you end it, it can't finish up when the game closes (Launch Platform, Dead Space add-on files, Diagnostic Logging).";
            else if (one && !HasWindow(others[0]))
                text += "\r\n\r\nIt has no window on screen. It may be in the system tray.";

            text += one
                ? "\r\n\r\nEnd it and continue?\r\n\r\nYes ends the other copy and opens this one. No keeps it and closes this one."
                : "\r\n\r\nEnd them and continue?\r\n\r\nYes ends the other copies and opens this one. No keeps them and closes this one.";
            text += "\r\n\r\nThis check can be turned off in Options > Startup and Loading (Single Instance).";
            return text;
        }

        // other Mod Managers of this Windows user, from any folder
        private static List<int> Others()
        {
            List<int> ids = new List<int>();
            using (Process self = Process.GetCurrentProcess())
            {
                foreach (Process process in Process.GetProcessesByName(self.ProcessName))
                {
                    using (process)
                    {
                        if (process.Id != self.Id && process.SessionId == self.SessionId)
                            ids.Add(process.Id);
                    }
                }
            }
            return ids;
        }

        private static bool IsRunning(int id)
        {
            try
            {
                using (Process process = Process.GetProcessById(id))
                    return !process.HasExited;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (Exception)
            {
                // an elevated copy can't be asked
                return true;
            }
        }

        private static bool WaitForExit(int id, int milliseconds)
        {
            Stopwatch waited = Stopwatch.StartNew();
            while (IsRunning(id))
            {
                if (waited.ElapsedMilliseconds >= milliseconds)
                    return false;
                Thread.Sleep(100);
            }
            return true;
        }

        private static bool HasWindow(int id)
        {
            try
            {
                using (Process process = Process.GetProcessById(id))
                    return process.MainWindowHandle != IntPtr.Zero;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void End(int id)
        {
            try
            {
                using (Process process = Process.GetProcessById(id))
                {
                    // closed like a click on X when it can be, so it saves its settings
                    if (process.MainWindowHandle != IntPtr.Zero && process.CloseMainWindow() && process.WaitForExit(CloseWaitMs))
                        return;

                    process.Kill();
                    process.WaitForExit(EndWaitMs);
                }
            }
            catch (ArgumentException)
            {
                // already closed
            }
            catch (Exception e) when (e is Win32Exception || e is InvalidOperationException || e is NotSupportedException)
            {
                App.Logger.LogWarning("The other copy of Universal Frosty Mod Manager couldn't be ended: {0}", e.Message);
            }
        }

        private static int ParentProcessId()
        {
            try
            {
                ProcessBasicInformation info = new ProcessBasicInformation();
                using (Process self = Process.GetCurrentProcess())
                {
                    if (NtQueryInformationProcess(self.Handle, 0, ref info, Marshal.SizeOf(info), out int length) != 0)
                        return 0;
                }
                return info.InheritedFromUniqueProcessId.ToInt32();
            }
            catch (Exception)
            {
                return 0;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessBasicInformation
        {
            public IntPtr ExitStatus;
            public IntPtr PebBaseAddress;
            public IntPtr AffinityMask;
            public IntPtr BasePriority;
            public IntPtr UniqueProcessId;
            public IntPtr InheritedFromUniqueProcessId;
        }

        [DllImport("ntdll.dll")]
        private static extern int NtQueryInformationProcess(IntPtr process, int informationClass, ref ProcessBasicInformation information, int informationLength, out int returnLength);
    }
}
