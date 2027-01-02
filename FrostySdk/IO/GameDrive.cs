using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace FrostySdk.IO
{
    public class DriveNotAnsweringException : IOException
    {
        public string FilePath { get; }
        public string Drive { get; }

        public DriveNotAnsweringException(string path, Exception inner)
            : base($"Drive {GameDrive.NameOf(path)} stopped responding while reading {path}", inner)
        {
            FilePath = path;
            Drive = GameDrive.NameOf(path);
            HResult = inner.HResult;
        }
    }

    // [Fork] a drive that stops answering for a moment gets a few more tries
    public static class GameDrive
    {
        // winerror.h: what Windows says when a drive, its cable or the network is the problem
        private static readonly HashSet<int> driveErrors = new HashSet<int>
        {
            21, 22, 23, 27, 31, 53, 55, 59, 64, 67, 121, 433, 483, 995, 1006, 1110, 1111, 1112, 1117, 1167, 1231, 1232, 1617
        };
        private static readonly int[] waits = { 2000, 5000, 10000 };
        private const int GiveUpMs = 30000;
        private const uint NoAttributes = 0xFFFFFFFF;
        private const uint NoErrorBoxes = 1;
        private const int NotReady = 21;

        private static readonly object sync = new object();
        private static DateTime gaveUp = DateTime.MinValue;
        private static int recovered;
        private static string knownFile;

        public static Action<string> Log { get; set; }

        // a game file that is there for sure: once it's gone too, the drive is gone and not just one file
        public static void Watch(string file) => knownFile = File.Exists(file) ? file : null;

        // the drive letter, or the share of a network path
        public static string NameOf(string path) => RootOf(path).TrimEnd('\\', '/');

        public static bool IsDriveError(Exception e) => e is IOException && (e.HResult & 0xFFFF0000) == 0x80070000 && driveErrors.Contains(e.HResult & 0xFFFF);

        public static T Retry<T>(string path, Func<T> action)
        {
            try
            {
                return action();
            }
            catch (IOException e) when (ShouldRetry(e, path))
            {
                return TryAgain(path, action, e);
            }
        }

        // like File.Exists and Directory.Exists, which also say no when the drive doesn't answer
        public static bool Exists(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            if (File.Exists(path) || Directory.Exists(path))
                return true;

            return Retry(path, () =>
            {
                int error = Look(path);
                if (IsNotFound(error))
                    error = DriveIsGone(path) ? NotReady : Look(path);
                if (driveErrors.Contains(error))
                    throw new IOException(new Win32Exception(error).Message, unchecked((int)0x80070000) | error);
                return error == 0;
            });
        }

        private static int Look(string path)
        {
            SetThreadErrorMode(NoErrorBoxes, out uint oldMode);
            int error = (GetFileAttributes(path) != NoAttributes) ? 0 : Marshal.GetLastWin32Error();
            SetThreadErrorMode(oldMode, out _);
            return error;
        }

        internal static bool ShouldRetry(Exception e, string path)
        {
            if (!(e is IOException) || e is DriveNotAnsweringException)
                return false;

            // the files of an unplugged drive are just not found, and it can be back by now
            return IsDriveError(e) || ((e.HResult & 0xFFFF0000) == 0x80070000 && IsNotFound(e.HResult & 0xFFFF) && (DriveIsGone(path) || File.Exists(path)));
        }

        private static bool IsNotFound(int error) => error == 2 || error == 3;

        private static bool DriveIsGone(string path)
        {
            string known = knownFile;
            return (known != null && string.Equals(RootOf(known), RootOf(path), StringComparison.OrdinalIgnoreCase)) ? !File.Exists(known) : !Directory.Exists(RootOf(path));
        }

        internal static T TryAgain<T>(string path, Func<T> action, Exception error)
        {
            // waiting here would freeze the window
            if (SynchronizationContext.Current != null)
                throw new DriveNotAnsweringException(Path.GetFullPath(path), error);

            int before = Volatile.Read(ref recovered);

            // one at a time, so a weak drive isn't hit by every worker thread at once
            lock (sync)
            {
                if ((DateTime.UtcNow - gaveUp).TotalMilliseconds < GiveUpMs)
                    throw new DriveNotAnsweringException(Path.GetFullPath(path), error);

                for (int i = 0; i < waits.Length; i++)
                {
                    // no wait when another thread just saw the drive come back
                    bool wait = i > 0 || recovered == before;
                    if (wait)
                    {
                        Log?.Invoke($"Drive {NameOf(path)} isn't answering, trying again ({i + 1} of {waits.Length})");
                        Thread.Sleep(waits[i]);
                    }

                    try
                    {
                        T result = action();
                        recovered++;
                        if (wait)
                            Log?.Invoke($"Drive {NameOf(path)} is answering again");
                        return result;
                    }
                    catch (IOException e) when (ShouldRetry(e, path))
                    {
                        error = e;
                    }
                }

                gaveUp = DateTime.UtcNow;
                throw new DriveNotAnsweringException(Path.GetFullPath(path), error);
            }
        }

        private static string RootOf(string path) => Path.GetPathRoot(Path.GetFullPath(path));

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFileAttributes(string fileName);

        [DllImport("kernel32.dll")]
        private static extern bool SetThreadErrorMode(uint newMode, out uint oldMode);
    }
}
