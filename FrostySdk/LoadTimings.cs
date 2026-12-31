using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace FrostySdk
{
    // where startup and the cache build spend their time, for the log
    public static class LoadTimings
    {
        public enum Step
        {
            FileSystem, Catalogs, TypesAndPlugins, ReadCache, Load, SavePatchedData, Cleanup, WriteCache,
            WaitTocs, TocChunks, ReadBundles, WaitWorkers, AddPatched, AddEbx, AddRes, AddChunks,
            WorkTocs, WorkRead, WorkParse, WorkMatch, WorkCompress,
            Index, WriteIndex,
            Count
        }

        private static readonly long[] ticks = new long[(int)Step.Count];
        private static readonly List<KeyValuePair<string, double>> superBundles = new List<KeyValuePair<string, double>>();
        private static readonly List<string> problems = new List<string>();
        private static int fullCleanups;
        private static int indexed;
        private static int indexedAlone;
        private static string superBundle;
        private static long superBundleStart;

        public static bool CacheBuilt { get; set; }
        public static string MemoryLine { get; set; }

        public static long Now => Stopwatch.GetTimestamp();

        public static void Add(Step step, long start) => Interlocked.Add(ref ticks[(int)step], Stopwatch.GetTimestamp() - start);

        // loading thread only: the time from one superbundle's start to the next one's
        public static void BeginSuperBundle(string name)
        {
            EndSuperBundle();
            superBundle = name;
            superBundleStart = Stopwatch.GetTimestamp();
        }

        public static void EndSuperBundle()
        {
            if (superBundle == null)
                return;

            double seconds = (Stopwatch.GetTimestamp() - superBundleStart) / (double)Stopwatch.Frequency;
            if (seconds >= 0.05)
                superBundles.Add(new KeyValuePair<string, double>(superBundle, seconds));
            superBundle = null;
        }

        public static void CountCleanups(int before) => fullCleanups = GC.CollectionCount(2) - before;

        public static void AddProblem(string text) => problems.Add("  " + text);

        public static void CountIndexed(int count, int alone)
        {
            indexed = count;
            indexedAlone = alone;
        }

        public static void Reset()
        {
            indexed = indexedAlone = 0;
            problems.Clear();
            Array.Clear(ticks, 0, ticks.Length);
            superBundles.Clear();
            superBundle = null;
            fullCleanups = 0;
            CacheBuilt = false;
            MemoryLine = null;
        }

        private static double Seconds(Step step) => Interlocked.Read(ref ticks[(int)step]) / (double)Stopwatch.Frequency;

        private static string Part(string name, Step step) => $"{name} {Seconds(step):0.0}s";

        // only the Editor indexes
        private static void AddIndexLine(List<string> lines)
        {
            if (indexed > 0)
                lines.Add($"  Indexing ({indexed} ebx, {indexedAlone} read one by one): " + string.Join(", ", Part("reading", Step.Index), Part("saving the index", Step.WriteIndex)));
        }

        public static List<string> Report(int threads)
        {
            List<string> lines = new List<string>(problems)
            {
                "  Before loading: " + string.Join(", ", Part("file system", Step.FileSystem), Part("catalogs", Step.Catalogs), Part("types and plugins", Step.TypesAndPlugins))
            };

            if (!CacheBuilt)
            {
                lines.Add("  " + Part("Reading the cache", Step.ReadCache));
                AddIndexLine(lines);
                return lines;
            }

            double load = Seconds(Step.Load);
            // steps a game's loader doesn't have are left out
            Step[] mainSteps = { Step.WaitTocs, Step.WaitWorkers, Step.ReadBundles, Step.TocChunks, Step.AddPatched, Step.AddEbx, Step.AddRes, Step.AddChunks };
            double other = Math.Max(0, load - mainSteps.Sum(s => Seconds(s)));
            List<string> parts = new List<string> { Part("waiting on tocs", Step.WaitTocs), Part("waiting on bundles", Step.WaitWorkers) };
            if (Seconds(Step.ReadBundles) >= 0.05)
                parts.Add(Part("reading bundles from disk", Step.ReadBundles));
            if (Seconds(Step.TocChunks) >= 0.05)
                parts.Add(Part("toc chunks", Step.TocChunks));
            if (Seconds(Step.AddPatched) >= 0.05)
                parts.Add(Part("adding patched data", Step.AddPatched));
            parts.AddRange(new[] { Part("adding ebx", Step.AddEbx), Part("adding res", Step.AddRes), Part("adding chunks", Step.AddChunks), $"other {other:0.0}s" });
            lines.Add($"  Loading thread ({load:0.0}s, one thread): " + string.Join(", ", parts));

            Step[] workSteps = { Step.WorkTocs, Step.WorkRead, Step.WorkParse, Step.WorkMatch, Step.WorkCompress };
            double work = workSteps.Sum(s => Seconds(s));
            double busy = (load > 0) ? work / load : 0;
            bool readsApart = Seconds(Step.WorkRead) >= 0.05;
            parts = new List<string> { Part("tocs", Step.WorkTocs) };
            if (readsApart)
                parts.Add(Part("reading bundles from disk", Step.WorkRead));
            parts.Add(Part(readsApart ? "parsing bundles" : "reading and parsing bundles", Step.WorkParse));
            if (Seconds(Step.WorkMatch) >= 0.05)
                parts.Add(Part("matching patched data", Step.WorkMatch));
            if (Seconds(Step.WorkCompress) >= 0.05)
                parts.Add(Part("compressing", Step.WorkCompress));
            lines.Add($"  Other threads ({work:0.0}s of work, {busy:0.0} of {threads} busy on average): " + string.Join(", ", parts));

            lines.Add("  After loading: " + string.Join(", ", Part("saving patched data", Step.SavePatchedData), Part("memory cleanup", Step.Cleanup),
                Part("writing the cache", Step.WriteCache)) + $" ({fullCleanups} full memory cleanups in all)");
            if (MemoryLine != null)
                lines.Add(MemoryLine);

            AddIndexLine(lines);
            if (superBundles.Count > 0)
            {
                lines.Add("  Slowest superbundles on the loading thread: " + string.Join(", ",
                    superBundles.OrderByDescending(s => s.Value).Take(8).Select(s => $"{s.Key} {s.Value:0.0}s")));
            }

            return lines;
        }
    }
}
