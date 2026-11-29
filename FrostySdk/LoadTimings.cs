using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace FrostySdk
{
    // [DAI fix] where startup and the cache build spend their time, for the log
    public static class LoadTimings
    {
        public enum Step
        {
            FileSystem, Catalogs, TypesAndPlugins, ReadCache, Load, SavePatchedData, Cleanup, WriteCache,
            WaitTocs, TocChunks, ReadBundles, WaitWorkers, AddPatched, AddEbx, AddRes, AddChunks,
            WorkTocs, WorkParse, WorkMatch, WorkCompress,
            Count
        }

        private static readonly long[] ticks = new long[(int)Step.Count];
        private static readonly List<KeyValuePair<string, double>> superBundles = new List<KeyValuePair<string, double>>();
        private static int fullCleanups;

        public static bool CacheBuilt { get; set; }

        public static long Now => Stopwatch.GetTimestamp();

        public static void Add(Step step, long start) => Interlocked.Add(ref ticks[(int)step], Stopwatch.GetTimestamp() - start);

        public static void AddSuperBundle(string name, long start)
        {
            double seconds = (Stopwatch.GetTimestamp() - start) / (double)Stopwatch.Frequency;
            if (seconds >= 0.05)
                superBundles.Add(new KeyValuePair<string, double>(name, seconds));
        }

        public static void CountCleanups(int before) => fullCleanups = GC.CollectionCount(2) - before;

        public static void Reset()
        {
            Array.Clear(ticks, 0, ticks.Length);
            superBundles.Clear();
            fullCleanups = 0;
            CacheBuilt = false;
        }

        private static double Seconds(Step step) => Interlocked.Read(ref ticks[(int)step]) / (double)Stopwatch.Frequency;

        private static string Part(string name, Step step) => $"{name} {Seconds(step):0.0}s";

        public static List<string> Report(int threads)
        {
            List<string> lines = new List<string>
            {
                "  Before loading: " + string.Join(", ", Part("file system", Step.FileSystem), Part("catalogs", Step.Catalogs), Part("types and plugins", Step.TypesAndPlugins))
            };

            if (!CacheBuilt)
            {
                lines.Add("  " + Part("Reading the cache", Step.ReadCache));
                return lines;
            }

            double load = Seconds(Step.Load);
            Step[] mainSteps = { Step.WaitTocs, Step.WaitWorkers, Step.ReadBundles, Step.TocChunks, Step.AddPatched, Step.AddEbx, Step.AddRes, Step.AddChunks };
            double other = Math.Max(0, load - mainSteps.Sum(s => Seconds(s)));
            lines.Add($"  Loading thread ({load:0.0}s, one thread): " + string.Join(", ",
                Part("waiting on tocs", Step.WaitTocs), Part("waiting on bundles", Step.WaitWorkers), Part("reading bundles from disk", Step.ReadBundles),
                Part("toc chunks", Step.TocChunks), Part("adding patched data", Step.AddPatched), Part("adding ebx", Step.AddEbx), Part("adding res", Step.AddRes),
                Part("adding chunks", Step.AddChunks), $"other {other:0.0}s"));

            Step[] workSteps = { Step.WorkTocs, Step.WorkParse, Step.WorkMatch, Step.WorkCompress };
            double work = workSteps.Sum(s => Seconds(s));
            double busy = (load > 0) ? work / load : 0;
            lines.Add($"  Other threads ({work:0.0}s of work, {busy:0.0} of {threads} busy on average): " + string.Join(", ",
                Part("tocs and small superbundles", Step.WorkTocs), Part("parsing bundles", Step.WorkParse), Part("matching patched data", Step.WorkMatch),
                Part("compressing", Step.WorkCompress)));

            lines.Add("  After loading: " + string.Join(", ", Part("saving patched data", Step.SavePatchedData), Part("memory cleanup", Step.Cleanup),
                Part("writing the cache", Step.WriteCache)) + $" ({fullCleanups} full memory cleanups in all)");

            if (superBundles.Count > 0)
            {
                lines.Add("  Slowest superbundles on the loading thread: " + string.Join(", ",
                    superBundles.OrderByDescending(s => s.Value).Take(8).Select(s => $"{s.Key} {s.Value:0.0}s")));
            }

            return lines;
        }
    }
}
