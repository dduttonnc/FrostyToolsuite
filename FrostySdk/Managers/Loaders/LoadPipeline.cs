using FrostySdk.Interfaces;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;

namespace FrostySdk.Managers
{
    public partial class AssetManager
    {
        // [DAI fix] lists what is being loaded on the splash screen, at most ten times a second
        internal class LoadingList
        {
            private const int MaxLines = 32;

            private readonly AssetManager parent;
            private readonly ILoadingListLogger logger;
            private readonly Stopwatch timer = Stopwatch.StartNew();
            private long lastUpdate = -1000;
            private bool ownList;
            private int superBundleId = -1;
            private int firstBundleId;

            public LoadingList(AssetManager inParent)
            {
                parent = inParent;
                logger = parent.m_logger as ILoadingListLogger;
            }

            public void Update(int count, Func<int, string> line)
            {
                ownList = true;
                if (!IsDue())
                    return;

                StringBuilder text = new StringBuilder();
                for (int i = 0; i < count; i++)
                {
                    if (i == MaxLines)
                    {
                        text.AppendFormat("\n... and {0} more", count - i);
                        break;
                    }

                    if (i > 0)
                        text.Append('\n');
                    text.Append(line(i));
                }

                logger.LogLoadingList(text.ToString());
            }

            // a loader that lists nothing itself still gets a line for the bundle being added
            public void BundleAdded(int bundleId)
            {
                if (ownList || logger == null || bundleId < 0 || bundleId >= parent.m_bundles.Count)
                    return;

                int sbId = parent.m_bundles[bundleId].SuperBundleId;
                if (sbId != superBundleId)
                {
                    superBundleId = sbId;
                    firstBundleId = bundleId;
                }

                if (!IsDue() || sbId < 0 || sbId >= parent.m_superBundles.Count)
                    return;

                logger.LogLoadingList(string.Format("{0}  (adding bundle {1})", parent.m_superBundles[sbId].Name, bundleId - firstBundleId + 1));
            }

            public void Clear() => logger?.LogLoadingList("");

            private bool IsDue()
            {
                if (logger == null || timer.ElapsedMilliseconds - lastUpdate < 100)
                    return false;

                lastUpdate = timer.ElapsedMilliseconds;
                return true;
            }
        }

        internal class LoadPipeline<TToc> : LoadPipeline<TToc, DbObject>
        {
            public LoadPipeline(AssetManager inParent, IList<string> inNames, Func<int, TToc> inReadToc, Func<TToc, int> inBundleCount, Func<TToc, int, int, DbObject[]> inReadBundles, int inBatchSize = 64)
                : base(inParent, inNames, inReadToc, inBundleCount, inReadBundles, inBatchSize)
            {
            }
        }

        // [DAI fix] shared by the loaders: tocs and bundles are read ahead on the worker pool and handed back in load order
        internal class LoadPipeline<TToc, TBundle>
        {
            private class BundleBatch
            {
                public int SbIndex;
                public int Start;
                public Task<TBundle[]> Task;
            }

            private readonly AssetManager parent;
            private readonly IList<string> names;
            private readonly Func<int, TToc> readToc;
            private readonly Func<TToc, int> bundleCount;
            private readonly Func<TToc, int, int, TBundle[]> readBundles;
            private readonly Task<TToc>[] tocs;
            private readonly int tocWindow;
            private readonly int maxBatches;
            private readonly int batchSize;
            private readonly Queue<BundleBatch> batches = new Queue<BundleBatch>();
            private int nextToc;
            private int nextSb;
            private int nextStart;

            // readToc and readBundles run on worker threads and must only read
            public LoadPipeline(AssetManager inParent, IList<string> inNames, Func<int, TToc> inReadToc, Func<TToc, int> inBundleCount, Func<TToc, int, int, TBundle[]> inReadBundles, int inBatchSize = 64)
            {
                parent = inParent;
                names = inNames;
                readToc = inReadToc;
                bundleCount = inBundleCount;
                readBundles = inReadBundles;
                tocs = new Task<TToc>[names.Count];
                tocWindow = Math.Max(2, WorkerPool.MaxThreads);
                maxBatches = 2 * tocWindow;
                batchSize = inBatchSize;
            }

            public int Count => names.Count;

            public string Name(int sbIndex) => names[sbIndex];

            public TToc WaitToc(int sbIndex)
            {
                LoadTimings.BeginSuperBundle(names[sbIndex]);
                Pump(sbIndex);
                long start = LoadTimings.Now;
                TToc toc = tocs[sbIndex].GetAwaiter().GetResult();
                LoadTimings.Add(LoadTimings.Step.WaitTocs, start);
                Pump(sbIndex);
                return toc;
            }

            public TBundle[] WaitBatch(int sbIndex, int start)
            {
                if (batches.Count == 0)
                    Pump(sbIndex);

                BundleBatch batch = batches.Peek();
                Debug.Assert(batch.SbIndex == sbIndex && batch.Start == start);

                // keep scheduling while a toc that is holding up later batches finishes
                long waitStart = LoadTimings.Now;
                while (!batch.Task.IsCompleted)
                {
                    Task toc = BlockingToc();
                    if (toc == null)
                        Task.WaitAny(batch.Task);
                    else
                        Task.WaitAny(batch.Task, toc);
                    Pump(sbIndex);
                }

                batches.Dequeue();
                TBundle[] parsed = batch.Task.GetAwaiter().GetResult();
                LoadTimings.Add(LoadTimings.Step.WaitWorkers, waitStart);
                Pump(sbIndex);
                return parsed;
            }

            private Task BlockingToc()
            {
                if (batches.Count < maxBatches && nextSb < nextToc && !tocs[nextSb].IsCompleted)
                    return tocs[nextSb];
                return null;
            }

            private void Pump(int sbIndex)
            {
                while (nextToc < names.Count && nextToc < sbIndex + tocWindow)
                {
                    int i = nextToc++;
                    tocs[i] = WorkerPool.Run(() =>
                    {
                        long start = LoadTimings.Now;
                        TToc toc = readToc(i);
                        LoadTimings.Add(LoadTimings.Step.WorkTocs, start);
                        return toc;
                    });
                }

                while (batches.Count < maxBatches && nextSb < nextToc && tocs[nextSb].IsCompleted)
                {
                    TToc toc = tocs[nextSb].GetAwaiter().GetResult();
                    int total = bundleCount(toc);
                    if (nextStart >= total)
                    {
                        nextSb++;
                        nextStart = 0;
                        continue;
                    }

                    int start = nextStart;
                    int count = Math.Min(batchSize, total - start);
                    batches.Enqueue(new BundleBatch
                    {
                        SbIndex = nextSb,
                        Start = start,
                        Task = WorkerPool.Run(() =>
                        {
                            long workStart = LoadTimings.Now;
                            TBundle[] parsed = readBundles(toc, start, count);
                            LoadTimings.Add(LoadTimings.Step.WorkParse, workStart);
                            return parsed;
                        })
                    });
                    nextStart += count;
                }
            }

            public void UpdateList(int sbIndex, int added, int total)
            {
                int end = Math.Min(sbIndex + tocWindow, names.Count);
                parent.m_loadingList?.Update(end - sbIndex, line =>
                {
                    int i = sbIndex + line;
                    if (line == 0)
                        return string.Format("{0}  (adding {1}/{2} bundles)", names[i], added, total);

                    string state;
                    if (tocs[i] == null || !tocs[i].IsCompleted)
                        state = "reading";
                    else if (i > nextSb || (i == nextSb && nextStart == 0))
                        state = "waiting";
                    else
                        state = IsUnpacking(i) ? "unpacking" : "ready";

                    return names[i] + "  (" + state + ")";
                });
            }

            private bool IsUnpacking(int sbIndex)
            {
                if (sbIndex == nextSb)
                    return true;
                foreach (BundleBatch batch in batches)
                {
                    if (batch.SbIndex == sbIndex && !batch.Task.IsCompleted)
                        return true;
                }
                return false;
            }
        }
    }
}
