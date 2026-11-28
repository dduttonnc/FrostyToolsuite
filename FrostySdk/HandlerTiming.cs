using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace FrostySdk
{
    // [SWBF2 fix] Diagnostic Logging: how long each custom handler took while applying mods, and how much of that was Frosty's own reading, writing and compressing
    public static class HandlerTiming
    {
        public enum Part
        {
            GetData,
            ReadEbx,
            WriteEbx,
            Compress
        }

        private const int NotTimed = -2;
        private static readonly string[] s_partNames = { "getting the game's data", "reading ebx", "writing ebx", "compressing" };

        private class Total
        {
            public int Count;
            public long Ticks;
            public long[] Parts = new long[s_partNames.Length];
            public string Slowest;
            public long SlowestTicks;
        }

        [ThreadStatic] private static long[] t_parts;
        [ThreadStatic] private static int t_part;
        [ThreadStatic] private static long t_since;
        [ThreadStatic] private static long t_started;

        private static readonly Dictionary<Type, Total> s_totals = new Dictionary<Type, Total>();

        public static void Reset()
        {
            lock (s_totals)
                s_totals.Clear();
        }

        public static void Begin()
        {
            if (!DiagnosticLog.Enabled)
                return;

            t_parts = new long[s_partNames.Length];
            t_part = -1;
            t_started = Stopwatch.GetTimestamp();
        }

        public static void End(Type handler, string resource)
        {
            long[] parts = t_parts;
            if (parts == null)
                return;

            t_parts = null;
            long ticks = Stopwatch.GetTimestamp() - t_started;

            lock (s_totals)
            {
                if (!s_totals.TryGetValue(handler, out Total total))
                    s_totals.Add(handler, total = new Total());

                total.Count++;
                total.Ticks += ticks;
                for (int i = 0; i < parts.Length; i++)
                    total.Parts[i] += parts[i];

                if (ticks > total.SlowestTicks)
                {
                    total.SlowestTicks = ticks;
                    total.Slowest = resource;
                }
            }
        }

        // a part can start inside another one (reading ebx gets the data first); each keeps only its own time
        public static int Enter(Part part)
        {
            if (t_parts == null)
                return NotTimed;

            long now = Stopwatch.GetTimestamp();
            int previous = t_part;
            if (previous >= 0)
                t_parts[previous] += now - t_since;

            t_part = (int)part;
            t_since = now;
            return previous;
        }

        public static void Leave(int previous)
        {
            if (previous == NotTimed || t_parts == null)
                return;

            long now = Stopwatch.GetTimestamp();
            t_parts[t_part] += now - t_since;
            t_part = previous;
            t_since = now;
        }

        public static void Report(double handlerSeconds, double restSeconds)
        {
            lock (s_totals)
            {
                if (!DiagnosticLog.Enabled || s_totals.Count == 0)
                    return;

                DiagnosticLog.Log($"Custom handlers changed {s_totals.Values.Sum(t => t.Count)} resources in {handlerSeconds:0.0}s; the rest of this step took {restSeconds:0.0}s. "
                    + "The handler times below are added up over all CPU threads, so together they can be more than that");

                foreach (KeyValuePair<Type, Total> kv in s_totals.OrderByDescending(t => t.Value.Ticks))
                {
                    Total total = kv.Value;
                    long own = total.Ticks - total.Parts.Sum();
                    string parts = string.Join(", ", s_partNames.Select((name, i) => $"{name} {Seconds(total.Parts[i])}"));

                    DiagnosticLog.Log($"  {kv.Key.Name} ({kv.Key.Assembly.GetName().Name}.dll): {total.Count} resources, {Seconds(total.Ticks)} ({parts}, the handler's own work {Seconds(own)}); "
                        + $"slowest: {total.Slowest} {Seconds(total.SlowestTicks)}");
                }
            }
        }

        private static string Seconds(long ticks) => $"{(double)ticks / Stopwatch.Frequency:0.0}s";
    }
}
