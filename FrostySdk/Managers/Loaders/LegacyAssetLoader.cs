using FrostySdk.IO;
using System;
using System.Collections.Generic;
using System.IO;
using FrostySdk.Managers.Entries;
using System.Threading.Tasks;

namespace FrostySdk.Managers
{
    public partial class AssetManager
    {
        internal class LegacyAssetLoader : IAssetLoader
        {
            private const int PreloadMaxBundles = 256;

            private class PreloadedSuperBundle
            {
                public bool BaseTocFound;
                public DbObject BaseToc;
                public bool PatchTocFound;
                public DbObject PatchToc;
                public List<DbObject> BundleList;
                public DbObject[] Bundles;
            }

            public void Load(AssetManager parent, BinarySbDataHelper helper)
            {
                // [DAI fix] parsed ahead on other threads, added here in the original order
                List<string> superBundleNames = new List<string>(parent.m_fileSystem.SuperBundles);
                Task<PreloadedSuperBundle>[] preloads = new Task<PreloadedSuperBundle>[superBundleNames.Count];
                int window = Math.Max(2, WorkerPool.MaxThreads);

                for (int i = 0; i < Math.Min(window, superBundleNames.Count); i++)
                    preloads[i] = StartPreload(parent, superBundleNames[i]);

                BinaryPipeline binary = new BinaryPipeline(parent, superBundleNames, preloads, 2 * window);
                SuperBundleList loadingList = new SuperBundleList(parent, superBundleNames, preloads, binary, window);

                long sbStart = LoadTimings.Now;
                for (int sbIndex = 0; sbIndex < superBundleNames.Count; sbIndex++)
                {
                    string superBundleName = superBundleNames[sbIndex];
                    if (sbIndex > 0)
                        LoadTimings.AddSuperBundle(superBundleNames[sbIndex - 1], sbStart);
                    sbStart = LoadTimings.Now;
                    PreloadedSuperBundle preload = preloads[sbIndex].GetAwaiter().GetResult();
                    LoadTimings.Add(LoadTimings.Step.WaitTocs, sbStart);

                    binary.Close(sbIndex - 1);
                    binary.Open(sbIndex, preload);
                    preloads[sbIndex] = null;

                    if (sbIndex + window < superBundleNames.Count)
                        preloads[sbIndex + window] = StartPreload(parent, superBundleNames[sbIndex + window]);

                    binary.Fill(sbIndex);

                    parent.m_superBundles.Add(new SuperBundleEntry() { Name = superBundleName });
                    bool patchFileExists = false;

                    // process base toc, bail out if it doesnt exist
                    if (!preload.BaseTocFound)
                        continue;
                    long tocStart = LoadTimings.Now;
                    DbObject baseToc = parent.ProcessTocChunks(preload.BaseToc, string.Format("native_data/{0}.toc", superBundleName), helper, true);
                    LoadTimings.Add(LoadTimings.Step.TocChunks, tocStart);
                    bool isBinarySuperBundle = !baseToc.GetValue<bool>("cas");

                    // [DAI fix] show the count and progress, since several superbundles are in flight at once
                    parent.WriteToLog("Loading Data {0}/{1} (up to {2} at once): {3}", sbIndex + 1, superBundleNames.Count, WorkerPool.MaxThreads, superBundleName);
                    parent.WriteToLog("progress:{0}", (sbIndex + 1) * 100.0 / superBundleNames.Count);
                    loadingList.Update(sbIndex, "adding");

                    // process patch toc
                    tocStart = LoadTimings.Now;
                    DbObject patchToc = (preload.PatchTocFound)
                        ? parent.ProcessTocChunks(preload.PatchToc, string.Format("native_patch/{0}.toc", superBundleName), helper, false)
                        : null;
                    LoadTimings.Add(LoadTimings.Step.TocChunks, tocStart);

                    // default to base bundles first
                    DbObject baseBundleList = baseToc.GetValue<DbObject>("bundles");
                    DbObject patchBundleList = baseBundleList;

                    // no bundles, move on
                    if (baseBundleList.Count == 0)
                        continue;

                    if (patchToc != null)
                    {
                        // use patch bundle list instead
                        patchBundleList = patchToc.GetValue<DbObject>("bundles");
                        patchFileExists = true;
                    }

                    if (preload.Bundles != null)
                    {
                        AddBundles(parent, helper, preload.BundleList, 0, preload.Bundles);
                        continue;
                    }

                    if (isBinarySuperBundle)
                    {
                        LoadBinaryBundles(parent, helper, binary, loadingList, sbIndex);
                        continue;
                    }

                    // [DAI fix] the superbundle files are read on other threads, so this one only adds
                    string basePath = parent.m_fileSystem.ResolvePath(string.Format("native_data/{0}.sb", superBundleName));
                    string patchPath = patchFileExists
                        ? parent.m_fileSystem.ResolvePath(string.Format("native_patch/{0}.sb", superBundleName))
                        : basePath;

                    LoadCasBundles(parent, helper, patchBundleList, basePath, patchPath);
                }

                if (superBundleNames.Count > 0)
                    LoadTimings.AddSuperBundle(superBundleNames[superBundleNames.Count - 1], sbStart);
                binary.Dispose();
            }

            // [DAI fix] the superbundles in flight, for the splash screen
            private class SuperBundleList
            {
                private readonly AssetManager parent;
                private readonly List<string> superBundleNames;
                private readonly Task<PreloadedSuperBundle>[] preloads;
                private readonly BinaryPipeline binary;
                private readonly int window;

                public SuperBundleList(AssetManager inParent, List<string> inSuperBundleNames, Task<PreloadedSuperBundle>[] inPreloads, BinaryPipeline inBinary, int inWindow)
                {
                    parent = inParent;
                    superBundleNames = inSuperBundleNames;
                    preloads = inPreloads;
                    binary = inBinary;
                    window = inWindow;
                }

                public void Update(int sbIndex, string currentState)
                {
                    int end = Math.Min(sbIndex + window, superBundleNames.Count);
                    parent.m_loadingList?.Update(end - sbIndex, line =>
                    {
                        int i = sbIndex + line;
                        string state = currentState;
                        if (line != 0)
                        {
                            if (binary.IsStarted(i))
                                state = "unpacking";
                            else if (preloads[i] == null || !preloads[i].IsCompleted)
                                state = "reading";
                            else
                                state = "ready";
                        }

                        return superBundleNames[i] + "  (" + state + ")";
                    });
                }
            }

            private class BinaryBundleWork
            {
                public DbObject Sb;
                public PreparedBundleData Prepared;
            }

            private class BinarySuperBundle
            {
                public string BasePath;
                public string PatchPath;
                public List<DbObject> Bundles;
                public Dictionary<string, BaseBundleInfo> BaseBundles;
                public Task<BinaryBundleWork>[] Work;
                public long[] Sizes;
                public int Started;
            }

            // [DAI fix] runs across superbundle boundaries so cores don't idle at the end of each one
            private class BinaryPipeline : IDisposable
            {
                private readonly AssetManager parent;
                private readonly List<string> superBundleNames;
                private readonly Task<PreloadedSuperBundle>[] preloads;
                // [DAI fix] small bundles may run further ahead, so one slow bundle doesn't leave the other threads idle
                private const long AheadBytes = 256L * 1024 * 1024;

                private readonly int maxInFlight;
                private readonly int maxAhead;
                private readonly Dictionary<int, BinarySuperBundle> opened = new Dictionary<int, BinarySuperBundle>();
                private int feedIndex;
                private int inFlight;
                private long inFlightBytes;

                public BinaryPipeline(AssetManager inParent, List<string> inSuperBundleNames, Task<PreloadedSuperBundle>[] inPreloads, int inMaxInFlight)
                {
                    parent = inParent;
                    superBundleNames = inSuperBundleNames;
                    preloads = inPreloads;
                    maxInFlight = inMaxInFlight;
                    maxAhead = 8 * inMaxInFlight;
                }

                public void Open(int sbIndex, PreloadedSuperBundle preload)
                {
                    if (!opened.ContainsKey(sbIndex))
                        opened[sbIndex] = Create(sbIndex, preload);
                }

                public BinarySuperBundle Get(int sbIndex) => opened[sbIndex];

                public bool IsStarted(int sbIndex) => opened.TryGetValue(sbIndex, out BinarySuperBundle sb) && sb != null && sb.Started > 0;

                // only superbundles whose tocs were already read ahead are started, so this never waits
                public void Fill(int currentIndex)
                {
                    if (feedIndex < currentIndex)
                        feedIndex = currentIndex;

                    while (inFlight < maxAhead && feedIndex < superBundleNames.Count)
                    {
                        if (!opened.TryGetValue(feedIndex, out BinarySuperBundle sb))
                        {
                            Task<PreloadedSuperBundle> preload = preloads[feedIndex];
                            if (preload == null || preload.Status != TaskStatus.RanToCompletion)
                                return;

                            sb = Create(feedIndex, preload.Result);
                            opened[feedIndex] = sb;
                        }

                        if (sb == null || sb.Started == sb.Bundles.Count)
                        {
                            feedIndex++;
                            continue;
                        }

                        if (inFlight >= maxInFlight && inFlightBytes + sb.Sizes[sb.Started] > AheadBytes)
                            return;

                        StartNext(sb);
                    }
                }

                public BinaryBundleWork Take(BinarySuperBundle sb, int index)
                {
                    while (sb.Started <= index)
                        StartNext(sb);

                    long waitStart = LoadTimings.Now;
                    BinaryBundleWork result = sb.Work[index].GetAwaiter().GetResult();
                    LoadTimings.Add(LoadTimings.Step.WaitWorkers, waitStart);
                    sb.Work[index] = null;
                    inFlight--;
                    inFlightBytes -= sb.Sizes[index];
                    return result;
                }

                public void Close(int sbIndex) => opened.Remove(sbIndex);

                public void Dispose() => opened.Clear();

                private void StartNext(BinarySuperBundle sb)
                {
                    sb.Work[sb.Started] = StartBinaryBundle(parent, sb.Bundles[sb.Started], sb.BaseBundles, sb.BasePath, sb.PatchPath);
                    inFlightBytes += sb.Sizes[sb.Started];
                    sb.Started++;
                    inFlight++;
                }

                // same choices as the loading thread makes: null for anything that isn't a binary superbundle with bundles
                private BinarySuperBundle Create(int sbIndex, PreloadedSuperBundle preload)
                {
                    if (!preload.BaseTocFound || preload.BaseToc == null || preload.BaseToc.GetValue<bool>("cas"))
                        return null;

                    DbObject baseBundleList = preload.BaseToc.GetValue<DbObject>("bundles");
                    if (baseBundleList == null || baseBundleList.Count == 0)
                        return null;

                    BinarySuperBundle sb = new BinarySuperBundle
                    {
                        Bundles = new List<DbObject>(),
                        BaseBundles = new Dictionary<string, BaseBundleInfo>()
                    };

                    foreach (DbObject bundle in baseBundleList)
                    {
                        BaseBundleInfo bi = new BaseBundleInfo
                        {
                            Name = bundle.GetValue<string>("id"),
                            Offset = bundle.GetValue<long>("offset"),
                            Size = bundle.GetValue<long>("size")
                        };
                        sb.BaseBundles.Add(bi.Name.ToLower(), bi);
                    }

                    bool patchFileExists = preload.PatchTocFound && preload.PatchToc != null;
                    DbObject bundleList = patchFileExists ? preload.PatchToc.GetValue<DbObject>("bundles") : baseBundleList;
                    foreach (DbObject bundle in bundleList)
                        sb.Bundles.Add(bundle);
                    sb.Work = new Task<BinaryBundleWork>[sb.Bundles.Count];

                    // what a bundle holds in memory while it waits its turn: its own bytes plus its base bundle's
                    sb.Sizes = new long[sb.Bundles.Count];
                    for (int i = 0; i < sb.Sizes.Length; i++)
                    {
                        DbObject bundle = sb.Bundles[i];
                        sb.Sizes[i] = bundle.GetValue<long>("size");
                        if (bundle.GetValue<bool>("delta") && sb.BaseBundles.TryGetValue(bundle.GetValue<string>("id").ToLower(), out BaseBundleInfo bi))
                            sb.Sizes[i] += bi.Size;
                    }

                    string superBundleName = superBundleNames[sbIndex];
                    sb.BasePath = parent.m_fileSystem.ResolvePath(string.Format("native_data/{0}.sb", superBundleName));
                    sb.PatchPath = patchFileExists
                        ? parent.m_fileSystem.ResolvePath(string.Format("native_patch/{0}.sb", superBundleName))
                        : sb.BasePath;
                    return sb;
                }
            }

            private static void LoadBinaryBundles(AssetManager parent, BinarySbDataHelper helper, BinaryPipeline binary, SuperBundleList loadingList, int sbIndex)
            {
                BinarySuperBundle sb = binary.Get(sbIndex);

                for (int i = 0; i < sb.Bundles.Count; i++)
                {
                    BinaryBundleWork result = binary.Take(sb, i);
                    binary.Fill(sbIndex);
                    loadingList.Update(sbIndex, string.Format("adding bundle {0}/{1}", i + 1, sb.Bundles.Count));

                    string bundleName = sb.Bundles[i].GetValue<string>("id").ToLower();
                    parent.m_bundles.Add(new BundleEntry() { Name = bundleName, SuperBundleId = parent.m_superBundles.Count - 1 });
                    int bundleId = parent.m_bundles.Count - 1;

                    long addStart = LoadTimings.Now;
                    if (result.Prepared != null)
                        helper.AddPreparedBundleData(result.Prepared);
                    LoadTimings.Add(LoadTimings.Step.AddPatched, addStart);

                    AddBundle(parent, helper, result.Sb, bundleId);
                }

                binary.Close(sbIndex);
            }

            // [DAI fix] one part of a superbundle file, read by the thread that parses it
            private static byte[] ReadBundleBytes(string path, long offset, long size)
            {
                long start = LoadTimings.Now;
                byte[] data = new byte[(int)size];
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    stream.Position = offset;
                    int total = 0;
                    while (total < data.Length)
                    {
                        int read = stream.Read(data, total, data.Length - total);
                        if (read == 0)
                            break;
                        total += read;
                    }
                }
                LoadTimings.Add(LoadTimings.Step.WorkRead, start);
                return data;
            }

            private static Task<BinaryBundleWork> StartBinaryBundle(AssetManager parent, DbObject bundle, Dictionary<string, BaseBundleInfo> baseBundles, string basePath, string patchPath)
            {
                string bundleName = bundle.GetValue<string>("id").ToLower();
                long offset = bundle.GetValue<long>("offset");
                long size = bundle.GetValue<long>("size");
                bool isDeltaBundle = bundle.GetValue<bool>("delta");
                bool isBaseBundle = bundle.GetValue<bool>("base");

                string path = isBaseBundle ? basePath : patchPath;

                if (!isDeltaBundle)
                {
                    return WorkerPool.Run(() =>
                    {
                        Stream stream = new MemoryStream(ReadBundleBytes(path, offset, size));
                        long start = LoadTimings.Now;
                        using (BinarySbReader reader = new LegacyBinarySbReader(stream, offset, parent.m_fileSystem.CreateDeobfuscator()))
                        {
                            BinaryBundleWork work = new BinaryBundleWork { Sb = reader.ReadDbObject() };
                            LoadTimings.Add(LoadTimings.Step.WorkParse, start);
                            return work;
                        }
                    });
                }

                BaseBundleInfo bi = (baseBundles.ContainsKey(bundleName)) ? baseBundles[bundleName] : null;

                return WorkerPool.Run(() =>
                {
                    Stream stream = new MemoryStream(ReadBundleBytes(path, offset, size));

                    // the base bundle is read once and used twice (it was read from disk twice)
                    byte[] baseBytes = (bi != null) ? ReadBundleBytes(basePath, bi.Offset, bi.Size) : null;
                    Stream baseStream = (bi != null) ? new MemoryStream(baseBytes, false) : null;
                    Stream baseSbStream = (bi != null) ? new MemoryStream(baseBytes, false) : null;

                    long parseStart = LoadTimings.Now;
                    DbObject sb;
                    using (BinarySbReader reader = new LegacyBinarySbReader(baseStream, stream, parent.m_fileSystem.CreateDeobfuscator()))
                        sb = reader.ReadDbObject();

                    DbObject baseSb = null;
                    if (bi != null)
                    {
                        using (BinarySbReader reader = new LegacyBinarySbReader(baseSbStream, bi.Offset, parent.m_fileSystem.CreateDeobfuscator()))
                            baseSb = reader.ReadDbObject();
                    }
                    LoadTimings.Add(LoadTimings.Step.WorkParse, parseStart);

                    return new BinaryBundleWork { Sb = sb, Prepared = BinarySbDataHelper.PrepareBundleData(baseSb, sb) };
                });
            }

            private static Task<PreloadedSuperBundle> StartPreload(AssetManager parent, string superBundleName)
            {
                return WorkerPool.Run(() =>
                {
                    long start = LoadTimings.Now;
                    PreloadedSuperBundle preload = Preload(parent, superBundleName);
                    LoadTimings.Add(LoadTimings.Step.WorkTocs, start);
                    return preload;
                });
            }

            // reads only; anything that changes the asset lists happens on the loading thread
            private static PreloadedSuperBundle Preload(AssetManager parent, string superBundleName)
            {
                PreloadedSuperBundle result = new PreloadedSuperBundle();

                string baseTocPath = parent.m_fileSystem.ResolvePath(string.Format("native_data/{0}.toc", superBundleName));
                if (baseTocPath == "")
                    return result;

                result.BaseTocFound = true;
                result.BaseToc = ReadToc(parent, baseTocPath);

                string patchTocPath = parent.m_fileSystem.ResolvePath(string.Format("native_patch/{0}.toc", superBundleName));
                if (patchTocPath != "")
                {
                    result.PatchTocFound = true;
                    result.PatchToc = ReadToc(parent, patchTocPath);
                }

                // bundles of small cas superbundles are parsed here too; larger ones load in batches later
                DbObject baseBundleList = result.BaseToc?.GetValue<DbObject>("bundles");
                if (result.BaseToc == null || !result.BaseToc.GetValue<bool>("cas") || baseBundleList == null || baseBundleList.Count == 0)
                    return result;

                DbObject patchBundleList = (result.PatchToc != null) ? result.PatchToc.GetValue<DbObject>("bundles") : baseBundleList;
                if (patchBundleList == null || patchBundleList.Count > PreloadMaxBundles)
                    return result;

                List<DbObject> bundleList = new List<DbObject>();
                foreach (DbObject bundle in patchBundleList)
                    bundleList.Add(bundle);

                Stream[] streams = new Stream[bundleList.Count];
                using (NativeReader baseMf = new NativeReader(new FileStream(parent.m_fileSystem.ResolvePath(string.Format("native_data/{0}.sb", superBundleName)), FileMode.Open, FileAccess.Read)))
                using (NativeReader patchMf = (result.PatchToc != null) ? new NativeReader(new FileStream(parent.m_fileSystem.ResolvePath(string.Format("native_patch/{0}.sb", superBundleName)), FileMode.Open, FileAccess.Read)) : null)
                {
                    for (int i = 0; i < bundleList.Count; i++)
                    {
                        DbObject bundle = bundleList[i];
                        NativeReader mf = (bundle.GetValue<bool>("base") || patchMf == null) ? baseMf : patchMf;
                        streams[i] = mf.CreateViewStream(bundle.GetValue<long>("offset"), bundle.GetValue<long>("size"));
                    }
                }

                DbObject[] bundles = new DbObject[streams.Length];
                for (int i = 0; i < streams.Length; i++)
                {
                    using (DbReader reader = new DbReader(streams[i], parent.m_fileSystem.CreateDeobfuscator()))
                        bundles[i] = reader.ReadDbObject();
                }

                result.BundleList = bundleList;
                result.Bundles = bundles;
                return result;
            }

            private static DbObject ReadToc(AssetManager parent, string path)
            {
                using (DbReader reader = new DbReader(new FileStream(path, FileMode.Open, FileAccess.Read), parent.m_fileSystem.CreateDeobfuscator()))
                    return reader.ReadDbObject();
            }

            // [DAI fix] bundles of large superbundles are parsed on several cores, then added one at a time in toc order
            private static void LoadCasBundles(AssetManager parent, BinarySbDataHelper helper, DbObject bundleList, string basePath, string patchPath)
            {
                const int batchSize = 256;

                List<DbObject> tocBundles = new List<DbObject>();
                foreach (DbObject bundle in bundleList)
                    tocBundles.Add(bundle);

                Task<DbObject[]> parsing = null;
                int parsingStart = 0;

                for (int start = 0; start < tocBundles.Count; start += batchSize)
                {
                    int batchStart = start;
                    int batchCount = Math.Min(batchSize, tocBundles.Count - start);

                    // the next batch is read and parsed while this thread adds the previous one
                    Task<DbObject[]> next = WorkerPool.Run(() => ParseBundles(parent, ReadBundles(tocBundles, batchStart, batchCount, basePath, patchPath)));
                    if (parsing != null)
                        AddBundles(parent, helper, tocBundles, parsingStart, WaitParsed(parsing));

                    parsing = next;
                    parsingStart = start;
                }

                if (parsing != null)
                    AddBundles(parent, helper, tocBundles, parsingStart, WaitParsed(parsing));
            }

            private static DbObject[] WaitParsed(Task<DbObject[]> parsing)
            {
                long start = LoadTimings.Now;
                DbObject[] sbs = parsing.GetAwaiter().GetResult();
                LoadTimings.Add(LoadTimings.Step.WaitWorkers, start);
                return sbs;
            }

            private static Stream[] ReadBundles(List<DbObject> tocBundles, int start, int count, string basePath, string patchPath)
            {
                long readStart = LoadTimings.Now;
                Stream[] streams = new Stream[count];
                NativeReader baseMf = null;
                NativeReader patchMf = null;
                try
                {
                    for (int i = 0; i < count; i++)
                    {
                        DbObject bundle = tocBundles[start + i];
                        NativeReader mf;
                        if (bundle.GetValue<bool>("base") || patchPath == basePath)
                            mf = baseMf ?? (baseMf = new NativeReader(new FileStream(basePath, FileMode.Open, FileAccess.Read)));
                        else
                            mf = patchMf ?? (patchMf = new NativeReader(new FileStream(patchPath, FileMode.Open, FileAccess.Read)));
                        streams[i] = mf.CreateViewStream(bundle.GetValue<long>("offset"), bundle.GetValue<long>("size"));
                    }
                }
                finally
                {
                    baseMf?.Dispose();
                    patchMf?.Dispose();
                }
                LoadTimings.Add(LoadTimings.Step.WorkRead, readStart);
                return streams;
            }

            private static DbObject[] ParseBundles(AssetManager parent, Stream[] streams)
            {
                DbObject[] result = new DbObject[streams.Length];
                WorkerPool.For(streams.Length, i =>
                {
                    long start = LoadTimings.Now;
                    using (DbReader reader = new DbReader(streams[i], parent.m_fileSystem.CreateDeobfuscator()))
                        result[i] = reader.ReadDbObject();
                    LoadTimings.Add(LoadTimings.Step.WorkParse, start);
                });
                return result;
            }

            private static void AddBundles(AssetManager parent, BinarySbDataHelper helper, List<DbObject> tocBundles, int start, DbObject[] sbs)
            {
                for (int i = 0; i < sbs.Length; i++)
                {
                    string bundleName = tocBundles[start + i].GetValue<string>("id").ToLower();

                    parent.m_bundles.Add(new BundleEntry() { Name = bundleName, SuperBundleId = parent.m_superBundles.Count - 1 });
                    int bundleId = parent.m_bundles.Count - 1;

                    AddBundle(parent, helper, sbs[i], bundleId);
                }
            }

            private static void AddBundle(AssetManager parent, BinarySbDataHelper helper, DbObject sb, int bundleId)
            {
                long start = LoadTimings.Now;
                parent.ProcessBundleEbx(sb, bundleId, helper);
                LoadTimings.Add(LoadTimings.Step.AddEbx, start);

                start = LoadTimings.Now;
                parent.ProcessBundleRes(sb, bundleId, helper);
                LoadTimings.Add(LoadTimings.Step.AddRes, start);

                start = LoadTimings.Now;
                parent.ProcessBundleChunks(sb, bundleId, helper);
                LoadTimings.Add(LoadTimings.Step.AddChunks, start);
            }
        }
    }
}
