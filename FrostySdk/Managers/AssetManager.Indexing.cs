using Frosty.Hash;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace FrostySdk.Managers
{
    public partial class AssetManager
    {
        // reads every ebx on the worker pool, in the order they are on the drive; the results are used in list order
        private class EbxIndexer
        {
            private const int MostGap = 128 * 1024;
            private const int RunSize = 4 * 1024 * 1024;
            private const int BatchSize = 64;

            private struct Place
            {
                public int Entry;
                public string Path;
                public long Offset;
                public int Size;
            }

            private readonly AssetManager parent;
            private readonly EbxAssetEntry[] entries;
            private readonly EbxHeader[] headers;
            private readonly ConcurrentBag<byte[]> buffers = new ConcurrentBag<byte[]>();
            private readonly Stopwatch timer = Stopwatch.StartNew();
            private long lastUpdate = -1000;
            private int done;

            // what each thread reads right now, for the Detailed progress view
            private readonly ILoadingListLogger listLogger;
            private readonly ConcurrentDictionary<int, string> reading = new ConcurrentDictionary<int, string>();

            private int oneByOne;
            public int OneByOne => oneByOne;

            public EbxIndexer(AssetManager inParent, EbxAssetEntry[] inEntries)
            {
                parent = inParent;
                listLogger = parent.m_logger as ILoadingListLogger;
                entries = inEntries;
                headers = new EbxHeader[entries.Length];
            }

            // null for an ebx without data
            public EbxHeader[] Read()
            {
                List<Place> places = new List<Place>(entries.Length);
                List<int> others = new List<int>();
                Dictionary<string, string> paths = new Dictionary<string, string>();
                for (int i = 0; i < entries.Length; i++)
                {
                    if (parent.TryLocate(entries[i], paths, out string path, out long offset, out long size) && size > 0 && size <= 64 * 1024 * 1024)
                        places.Add(new Place { Entry = i, Path = path, Offset = offset, Size = (int)size });
                    else
                        others.Add(i);
                }

                Place[] sorted = places.ToArray();
                Array.Sort(sorted, (a, b) =>
                {
                    int order = string.CompareOrdinal(a.Path, b.Path);
                    return (order != 0) ? order : (a.Offset != b.Offset) ? a.Offset.CompareTo(b.Offset) : a.Entry.CompareTo(b.Entry);
                });

                List<Action> jobs = new List<Action>();
                for (int start = 0; start < sorted.Length;)
                {
                    int first = start;
                    long end = sorted[first].Offset + sorted[first].Size;
                    int next = first + 1;
                    while (next < sorted.Length && sorted[next].Path == sorted[first].Path && sorted[next].Offset - end <= MostGap
                        && Math.Max(end, sorted[next].Offset + sorted[next].Size) - sorted[first].Offset <= RunSize)
                    {
                        end = Math.Max(end, sorted[next].Offset + sorted[next].Size);
                        next++;
                    }

                    int last = next;
                    int length = (int)(end - sorted[first].Offset);
                    jobs.Add(() => ReadRun(sorted, first, last, length));
                    start = next;
                }
                for (int start = 0; start < others.Count; start += BatchSize)
                {
                    int first = start;
                    jobs.Add(() =>
                    {
                        Reading("patched files", Math.Min(BatchSize, others.Count - first));
                        for (int i = first; i < Math.Min(first + BatchSize, others.Count); i++)
                        {
                            headers[others[i]] = ReadAlone(entries[others[i]]);
                            Count();
                        }
                    });
                }

                WorkerPool.ForEach(jobs, job => job());
                listLogger?.LogLoadingList("");
                return headers;
            }

            private void Reading(string name, int count)
            {
                if (listLogger != null)
                    reading[Thread.CurrentThread.ManagedThreadId] = name + "  (" + count + " ebx)";
            }

            private void ReadRun(Place[] places, int first, int last, int length)
            {
                Reading(Path.GetFileName(Path.GetDirectoryName(places[first].Path)) + "/" + Path.GetFileName(places[first].Path), last - first);
                if (!buffers.TryTake(out byte[] buffer) || buffer.Length < length)
                    buffer = new byte[Math.Max(RunSize, length)];

                int filled = 0;
                try
                {
                    using (FileStream file = new FileStream(places[first].Path, FileMode.Open, FileAccess.Read, FileShare.Read, 1))
                    {
                        file.Position = places[first].Offset;
                        int read;
                        while (filled < length && (read = file.Read(buffer, filled, length - filled)) > 0)
                            filled += read;
                    }
                }
                // tried again one by one, which also gives the usual message
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    filled = 0;
                }

                for (int i = first; i < last; i++)
                {
                    int start = (int)(places[i].Offset - places[first].Offset);
                    EbxHeader header = (start + places[i].Size <= filled) ? ReadHeader(buffer, start, places[i].Size) : null;
                    headers[places[i].Entry] = header ?? ReadAlone(entries[places[i].Entry]);
                    Count();
                }

                if (buffer.Length == RunSize)
                    buffers.Add(buffer);
            }

            private static EbxHeader ReadHeader(byte[] buffer, int start, int size)
            {
                try
                {
                    using (CasReader reader = new CasReader(new MemoryStream(buffer, start, size)))
                    {
                        if (!EbxHeader.IsAtStart)
                        {
                            byte[] whole = reader.Read();
                            return EbxHeader.Read(whole, whole.Length);
                        }

                        byte[] block = reader.ReadBlock();
                        EbxHeader header = (block != null) ? EbxHeader.Read(block, block.Length) : null;
                        if (header != null || block == null || reader.Position >= reader.Length)
                            return header;

                        byte[] rest = reader.Read();
                        byte[] data = new byte[block.Length + rest.Length];
                        Buffer.BlockCopy(block, 0, data, 0, block.Length);
                        Buffer.BlockCopy(rest, 0, data, block.Length, rest.Length);
                        return EbxHeader.Read(data, data.Length);
                    }
                }
                catch (Exception e) when (!(e is OutOfMemoryException))
                {
                    return null;
                }
            }

            private EbxHeader ReadAlone(EbxAssetEntry entry)
            {
                Interlocked.Increment(ref oneByOne);
                Stream stream = parent.GetEbxStream(entry);
                if (stream == null)
                    return null;

                byte[] data = (stream as MemoryStream)?.ToArray();
                EbxHeader header = (data != null) ? EbxHeader.Read(data, data.Length) : null;
                if (header != null)
                    return header;

                // rare, and not made for several threads at once
                lock (entries)
                using (EbxReader reader = EbxReader.CreateReader(stream, parent.m_fileSystem, IsPatched(entry)))
                {
                    header = new EbxHeader { FileGuid = reader.FileGuid, TypeName = reader.RootType ?? "", Links = reader.imports.Select(i => i.FileGuid).Distinct().ToArray() };
                    reader.Position = reader.stringsOffset;
                    header.Name = reader.ReadNullTerminatedString();
                    return header;
                }
            }

            private static bool IsPatched(EbxAssetEntry entry)
            {
                return ProfilesLibrary.DataVersion == (int)ProfileVersion.Anthem && entry.ExtraData.CasPath.StartsWith("native_patch");
            }

            // a message for every ebx took longer than reading it
            private void Count()
            {
                int count = Interlocked.Increment(ref done);
                long now = timer.ElapsedMilliseconds;
                if (now - Interlocked.Read(ref lastUpdate) < 100 || !Monitor.TryEnter(timer))
                    return;

                try
                {
                    Interlocked.Exchange(ref lastUpdate, now);
                    double percent = count / (double)entries.Length * 100.0;
                    parent.WriteToLog("Initial load - Indexing data ({0}%)", (int)percent);
                    parent.WriteToLog("progress:{0}", percent);
                    listLogger?.LogLoadingList(string.Join("\n", reading.OrderBy(r => r.Key).Select(r => r.Value)));
                }
                finally
                {
                    Monitor.Exit(timer);
                }
            }
        }

        // the file an ebx lies in as one plain piece; false for patched, encrypted and missing ones
        private bool TryLocate(EbxAssetEntry entry, Dictionary<string, string> paths, out string path, out long offset, out long size)
        {
            path = null;
            offset = 0;
            size = entry.Size;
            if (entry.ModifiedEntry != null)
                return false;

            string name;
            switch (entry.Location)
            {
                case AssetDataLocation.Cas:
                    return entry.ExtraData == null && m_resourceManager.TryLocate(entry.Sha1, out path, out offset, out size);

                case AssetDataLocation.SuperBundle:
                    if (entry.ExtraData == null)
                        return false;
                    name = (entry.ExtraData.IsPatch ? "native_patch/" : "native_data/") + m_superBundles[entry.ExtraData.SuperBundleId].Name + ".sb";
                    break;

                case AssetDataLocation.CasNonIndexed:
                    if (entry.ExtraData?.CasPath == null)
                        return false;
                    name = entry.ExtraData.CasPath;
                    break;

                case AssetDataLocation.Cache:
                    if (entry.ExtraData == null)
                        return false;
                    path = m_fileSystem.CacheName + "_sbdata.cas";
                    offset = entry.ExtraData.DataOffset;
                    return true;

                default:
                    return false;
            }

            if (!paths.TryGetValue(name, out path))
            {
                path = m_fileSystem.ResolvePath(name);
                paths.Add(name, path);
            }
            offset = entry.ExtraData.DataOffset;
            return path != "";
        }

        public void DoEbxIndexing()
        {
            if (m_ebxGuidList.Count > 0)
                return;

            long start = LoadTimings.Now;
            WriteToLog("Initial load - Indexing data (0%)");
            EbxAssetEntry[] entries = m_ebxList.Values.ToArray();
            EbxIndexer indexer = new EbxIndexer(this, entries);

            Thread thread = Thread.CurrentThread;
            ThreadPriority oldPriority = thread.Priority;
            thread.Priority = WorkerPool.Priority;
            EbxHeader[] headers;
            try
            {
                headers = indexer.Read();
            }
            finally
            {
                thread.Priority = oldPriority;
            }

            EbxIndex index = new EbxIndex { Head = m_fileSystem.Head, Items = new EbxIndex.Item[entries.Length] };
            BundleNamer namer = new BundleNamer(this);

            for (int i = 0; i < entries.Length; i++)
            {
                EbxAssetEntry entry = entries[i];
                EbxHeader header = headers[i];
                EbxIndex.Item item = new EbxIndex.Item { Sha1 = entry.Sha1, CacheName = entry.Name, Name = entry.Name };

                if (header != null)
                {
                    // the actual asset name, only if the lower case one matches
                    if (Fnv1.HashString(header.Name.ToLower()) == Fnv1.HashString(entry.Name.ToLower()))
                        item.Name = header.Name;

                    item.Type = header.TypeName ?? header.TypeGuid.ToString("B");
                    item.Guid = header.FileGuid;
                    item.Links = header.Links;
                    index.Apply(ref item, entry);

                    if (!m_ebxGuidList.ContainsKey(entry.Guid))
                    {
                        m_ebxGuidList.Add(entry.Guid, entry);
                        namer.Name(entry);
                    }
                }
                // encrypted or missing, neither can be loaded
                else if (m_resourceManager.IsEncrypted(entry.Sha1))
                {
                    item.State = EbxIndex.State.Encrypted;
                    index.Apply(ref item, entry);
                    namer.Name(entry);
                }
                else
                {
                    item.State = EbxIndex.State.Unreadable;
                    m_ebxList.Remove(entry.Name);
                    namer.Name(entry);
                }
                index.Items[i] = item;
            }

            LoadTimings.Add(LoadTimings.Step.Index, start);
            LoadTimings.CountIndexed(entries.Length, indexer.OneByOne);

            start = LoadTimings.Now;
            WriteToLog("Initial load - Saving the index");
            try
            {
                index.Write(EbxIndex.PathFor(m_fileSystem));
            }
            // made again at the next start
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                LoadTimings.AddProblem("The index could not be saved: " + e.Message);
            }
            LoadTimings.Add(LoadTimings.Step.WriteIndex, start);
            WriteToLog("Initial load - Indexing complete");
        }

        // SWBF2/BFV/SWS: the cache only has the hash of a bundle's name, its ebx has the name
        private class BundleNamer
        {
            private readonly AssetManager parent;
            private readonly bool isUsed = ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5, ProfileVersion.StarWarsSquadrons);
            private readonly string uiType = ProfilesLibrary.IsLoaded(ProfileVersion.Battlefield5) ? "UIItemDescriptionAsset" : "UIMetaDataAsset";
            private readonly Dictionary<string, int> kinds = new Dictionary<string, int>();
            private readonly Dictionary<string, int> bundles = new Dictionary<string, int>();

            public BundleNamer(AssetManager inParent)
            {
                parent = inParent;
                if (!isUsed)
                    return;

                for (int i = 0; i < parent.m_bundles.Count; i++)
                {
                    if (!bundles.ContainsKey(parent.m_bundles[i].Name))
                        bundles.Add(parent.m_bundles[i].Name, i);
                }
            }

            public void Name(EbxAssetEntry entry)
            {
                if (!isUsed || entry.Type == null)
                    return;

                if (!kinds.TryGetValue(entry.Type, out int kind))
                {
                    kind = (TypeLibrary.IsSubClassOf(entry.Type, "BlueprintBundle") || TypeLibrary.IsSubClassOf(entry.Type, "SubWorldData")) ? 1
                        : TypeLibrary.IsSubClassOf(entry.Type, uiType) ? 2 : 0;
                    kinds.Add(entry.Type, kind);
                }

                if (kind == 1)
                {
                    string name = entry.Name;
                    if (!name.StartsWith("win32/", StringComparison.OrdinalIgnoreCase))
                        name = "win32/" + name;
                    parent.m_bundles[entry.Bundles[0]].Name = name;
                }
                else if (kind == 2)
                {
                    string name = "win32/" + entry.Name.ToLower() + "_bundle";
                    string hash = Fnv1.HashString(name).ToString("x8");
                    if (!bundles.TryGetValue(hash, out int id))
                        return;

                    // named already, so another bundle can have the same hash
                    if (parent.m_bundles[id].Name != hash)
                        id = parent.m_bundles.FindIndex(b => b.Name.Equals(hash));
                    if (id >= 0)
                        parent.m_bundles[id].Name = name;
                }
            }
        }

        // SWBF2: patch weapon bundles with incorrect start
        private void FixBundleNames()
        {
            foreach (BundleEntry bundle in m_bundles)
            {
                if (bundle.Name.StartsWith("win32/Win32"))
                    bundle.Name = bundle.Name.Remove(0, 6);
            }
        }
    }
}
