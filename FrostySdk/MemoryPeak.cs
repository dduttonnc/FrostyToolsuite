using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace FrostySdk
{
    // [DAI fix] the most memory Frosty used while a build ran, for the log
    public sealed class MemoryPeak : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Counters
        {
            public uint Size;
            public uint PageFaultCount;
            public UIntPtr PeakWorkingSetSize;
            public UIntPtr WorkingSetSize;
            public UIntPtr QuotaPeakPagedPoolUsage;
            public UIntPtr QuotaPagedPoolUsage;
            public UIntPtr QuotaPeakNonPagedPoolUsage;
            public UIntPtr QuotaNonPagedPoolUsage;
            public UIntPtr PagefileUsage;
            public UIntPtr PeakPagefileUsage;
            public UIntPtr PrivateUsage;
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("psapi.dll")]
        private static extern bool GetProcessMemoryInfo(IntPtr process, out Counters counters, uint size);

        private const int IntervalMs = 100;

        private readonly object sync = new object();
        private readonly int cleanupsBefore = GC.CollectionCount(2);
        private Timer timer;
        private long peakInUse;
        private long peakPrivate;

        public MemoryPeak()
        {
            Sample();
            timer = new Timer(state => Sample(), null, IntervalMs, IntervalMs);
        }

        // stops watching; "after" is read now, so call it once the build's data has been let go
        public string Finish(bool withCleanups)
        {
            Dispose();
            Sample();
            if (peakInUse == 0)
                return null;

            Read(out long inUse, out long privateBytes);
            string cleanups = withCleanups ? $", {GC.CollectionCount(2) - cleanupsBefore} full memory cleanups" : "";
            return $"  Memory: {Gb(peakInUse)} GB at the most ({Gb(peakPrivate)} GB private), {Gb(inUse)} GB after{cleanups}";
        }

        public void Dispose()
        {
            lock (sync)
            {
                timer?.Dispose();
                timer = null;
            }
        }

        private void Sample()
        {
            if (!Read(out long inUse, out long privateBytes))
                return;

            lock (sync)
            {
                peakInUse = Math.Max(peakInUse, inUse);
                peakPrivate = Math.Max(peakPrivate, privateBytes);
            }
        }

        private static bool Read(out long inUse, out long privateBytes)
        {
            inUse = 0;
            privateBytes = 0;
            try
            {
                Counters counters = new Counters { Size = (uint)Marshal.SizeOf(typeof(Counters)) };
                if (!GetProcessMemoryInfo(GetCurrentProcess(), out counters, counters.Size))
                    return false;

                inUse = (long)counters.WorkingSetSize.ToUInt64();
                privateBytes = (long)counters.PrivateUsage.ToUInt64();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string Gb(long bytes) => (bytes / 1073741824.0).ToString("0.0");
    }
}
