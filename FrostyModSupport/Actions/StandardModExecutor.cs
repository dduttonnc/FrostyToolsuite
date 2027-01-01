using Frosty.Hash;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using FrostySdk.Managers.Entries;
using System.Diagnostics;

namespace Frosty.ModSupport
{
    public partial class FrostyModExecutor
    {
        private class SuperBundleAction
        {
            internal class BaseBundleInfo
            {
                public string Name;
                public long Offset;
                public long Size;
            }

            internal class AssetInfo
            {
                public string Name;
                public int NameHash;
                public Guid Id;
                public bool Modified;
                public bool Inserted;
                public bool Removed;
                public DbObject Asset;
                public DbObject BaseAsset;
                public DbObject Meta;
            }

            public string SuperBundle => superBundle;
            public List<Sha1> CasRefs => casRefs;
            public List<ChunkAssetEntry> ChunkEntries => chunkEntries;
            public bool HasErrored => errorException != null;
            public Exception Exception => errorException;
            public bool TocModified = false;
            public bool SbModified = false;

            // [Fork] per-step times for the log
            public double Seconds;
            public double ReadSeconds;
            public double CompressSeconds;
            public long CompressBytes;

            // [Fork] read by the detailed progress window
            public volatile string Phase;
            public long StartTicks;
            public volatile int BundleIndex;
            public volatile int BundleCount;

            private string superBundle;
            private ManualResetEvent doneEvent;
            private FrostyModExecutor parent;

            private List<Sha1> casRefs = new List<Sha1>();
            private HashSet<Sha1> casRefSet = new HashSet<Sha1>();
            private List<ChunkAssetEntry> chunkEntries = new List<ChunkAssetEntry>();
            private Exception errorException;

            private string modPath;
            private CancellationToken cancelToken;
            private DbReader baseSbReader;
            private DbReader patchSbReader;

            // [DAI fix] 1.0.6.4 routing; DLC chunkgroups only get added chunks that replace a game chunk
            private ModBundleInfo GetChunkBundle(string superBundle)
            {
                if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
                {
                    if (!parent.m_modifiedBundles.TryGetValue(s_chunksBundleHash, out ModBundleInfo chunks))
                        return null;
                    if (superBundle.Equals("win32/chunks0", StringComparison.OrdinalIgnoreCase))
                        return chunks;
                    if (!superBundle.Contains("chunks"))
                        return new ModBundleInfo() { Name = s_chunksBundleHash, Modify = chunks.Modify };

                    ModBundleInfo replacedOnly = new ModBundleInfo() { Name = s_chunksBundleHash, Modify = chunks.Modify };
                    foreach (Guid id in chunks.Add.Chunks)
                    {
                        if (parent.m_am.GetChunkEntry(id) != null)
                            replacedOnly.Add.Chunks.Add(id);
                    }
                    return replacedOnly;
                }

                int sbId = parent.m_am.GetSuperBundleId(superBundle);
                return parent.m_modifiedSuperBundles.TryGetValue(sbId, out ModBundleInfo info) ? info : null;
            }

            public SuperBundleAction(string inSuperBundle, ManualResetEvent inDoneEvent, FrostyModExecutor inParent, string inModPath, CancellationToken inCancelToken)
            {
                superBundle = inSuperBundle;
                doneEvent = inDoneEvent;
                parent = inParent;
                modPath = inModPath;
                cancelToken = inCancelToken;
            }

            public string Describe()
            {
                string phase = Phase;
                if (phase == null)
                    return null;
                double seconds = (Stopwatch.GetTimestamp() - StartTicks) / (double)Stopwatch.Frequency;
                if (phase == "bundles")
                    phase = $"bundle {BundleIndex} of {BundleCount}";
                return $"{superBundle}  ({phase}, {seconds:0.0}s)";
            }

            public void Run()
            {
                Stopwatch runWatch = Stopwatch.StartNew();
                StartTicks = Stopwatch.GetTimestamp();
                Phase = "reading";
                string path = parent.m_fs.ResolvePath(superBundle + ".toc");

                try
                {
                    List<Sha1> localCasRefs = new List<Sha1>();
                    DbObject toc = null;

                    bool containsBundlesToModify = false;
                    bool isBinary = false;
                    bool isBase = false;

                    string basePath = parent.m_fs.ResolvePath("native_data/" + superBundle + ".toc");
                    if (basePath.Equals(path))
                        isBase = true;

                    if (path != "")
                    {
                        if (!File.Exists(path.Replace(".toc", ".sb")))
                        {
                            // no point doing anything with this, as it has no
                            // superbundle
                            return;
                        }

                        // read base or patch toc
                        using (DbReader reader = new DbReader(new FileStream(path, FileMode.Open, FileAccess.Read), parent.m_fs.CreateDeobfuscator()))
                            toc = reader.ReadDbObject();
                    }
                    else
                    {
                        // create new toc
                        toc = new DbObject();
                        toc.SetValue("bundles", new DbObject(false));
                        toc.SetValue("chunks", new DbObject(false));
                        toc.SetValue("cas", true);
                        toc.SetValue("name", superBundle);
                        toc.SetValue("alwaysEmitSuperbundle", false);
                        containsBundlesToModify = true;
                    }

                    // binary superbundle
                    isBinary = !toc.GetValue<bool>("cas");

                    bool tocChanged = false;
                    bool sbChanged = false;

                    // special handling for chunk bundles
                    //if (superBundle.Contains("chunks"))
                    if (toc.HasValue("chunks") && toc.GetValue<DbObject>("chunks").Count > 0)
                    {
#if FROSTY_DEVELOPER
                        Debug.Assert(toc.HasValue("bundles") ? toc.GetValue<DbObject>("bundles").Count == 0 : true);
#endif
                        ModBundleInfo chunkBundle = GetChunkBundle(superBundle);
                        if (chunkBundle != null)
                        {
                            Phase = "chunks";
                            FileInfo sbFi = new FileInfo(parent.m_fs.BasePath + modPath + "/" + superBundle + ".sb");

                            if (isBinary)
                            {
                                byte[] chunkBuffer = null;
                                if (isBase)
                                {
                                    // create new toc
                                    toc = new DbObject();
                                    toc.AddValue("bundles", new DbObject(false));
                                    toc.AddValue("chunks", new DbObject(false));
                                    chunkBuffer = new byte[0];
                                }
                                else
                                {
                                    // read in existing sb data to be appended to
                                    using (NativeReader reader = new NativeReader(new FileStream(path.Replace(".toc", ".sb"), FileMode.Open, FileAccess.Read)))
                                        chunkBuffer = reader.ReadToEnd();
                                }

                                bool isModified = false;

                                DbObject chunkList = new DbObject(false);
                                if (!string.IsNullOrEmpty(basePath))
                                {
                                    DbObject baseToc = null;
                                    using (DbReader reader = new DbReader(new FileStream(basePath, FileMode.Open, FileAccess.Read), parent.m_fs.CreateDeobfuscator()))
                                        baseToc = reader.ReadDbObject();
                                    
                                    // update chunk list with base chunks
                                    foreach (DbObject chunk in baseToc.GetValue<DbObject>("chunks"))
                                        chunkList.Add(chunk);
                                }
                                
                                // update chunk list with patch chunks
                                foreach (DbObject chunk in toc.GetValue<DbObject>("chunks"))
                                {
                                    Guid chunkId = chunk.GetValue<Guid>("id");
                                    int index = chunkList.FindIndex((object o) => { return ((DbObject)o).GetValue<Guid>("id") == chunkId; });
                                    if (index != -1)
                                    {
                                        chunk.SetValue("modified", true);
                                        chunkList.SetAt(index, chunk);
                                    }
                                    else
                                    {
                                        chunk.SetValue("modified", true);
                                        chunkList.Add(chunk);
                                    }
                                }

                                // check for modified or added chunks
                                foreach (DbObject chunk in chunkList)
                                {
                                    Guid id = chunk.GetValue<Guid>("id");
                                    if (chunkBundle.Modify.Chunks.Contains(id))
                                    {
                                        isModified = true;
                                        break;
                                    }
                                    if (chunkBundle.Add.Chunks.Count > 0)
                                    {
                                        isModified = true;
                                        break;
                                    }
                                }

                                if (isModified)
                                {
                                    // modify superbundle/toc
                                    if (!Directory.Exists(sbFi.DirectoryName))
                                        Directory.CreateDirectory(sbFi.DirectoryName);

                                    using (NativeWriter writer = new NativeWriter(new FileStream(sbFi.FullName, FileMode.Create, FileAccess.Write)))
                                    {
                                        long offset = chunkBuffer.Length;
                                        writer.Write(chunkBuffer);

                                        toc.SetValue("chunks", new DbObject(false));
                                        foreach (DbObject chunk in chunkList)
                                        {
                                            Guid id = chunk.GetValue<Guid>("id");
                                            if (chunkBundle.Modify.Chunks.Contains(id))
                                            {
                                                isModified = true;
                                                ChunkAssetEntry entry = parent.m_modifiedChunks[id];

                                                chunk.RemoveValue("modified");
                                                chunk.SetValue("sha1", entry.Sha1);
                                                chunk.SetValue("size", entry.Size);
                                                chunk.SetValue("offset", offset);
                                                toc.GetValue<DbObject>("chunks").Add(chunk);

                                                offset += entry.Size;
                                                writer.Write(parent.m_archiveData[entry.Sha1].Data);
                                            }
                                            else if (chunk.GetValue<bool>("modified"))
                                            {
                                                chunk.RemoveValue("modified");
                                                toc.GetValue<DbObject>("chunks").Add(chunk);
                                            }
                                        }

                                        foreach (Guid id in chunkBundle.Add.Chunks)
                                        {
                                            isModified = true;
                                            ChunkAssetEntry entry = parent.m_modifiedChunks[id];

                                            DbObject chunk = new DbObject();
                                            chunk.SetValue("id", entry.Id);
                                            chunk.SetValue("sha1", entry.Sha1);
                                            chunk.SetValue("size", entry.Size);
                                            chunk.SetValue("offset", offset);
                                            toc.GetValue<DbObject>("chunks").Add(chunk);

                                            offset += entry.Size;
                                            writer.Write(parent.m_archiveData[entry.Sha1].Data);
                                        }

                                        using (DbWriter tocWriter = new DbWriter(new FileStream(sbFi.FullName.Replace(".sb", ".toc"), FileMode.Create), true))
                                            tocWriter.Write(toc);

                                        TocModified = true;
                                        SbModified = true;
                                        return;
                                    }
                                }
                            }
                            else
                            {
                                // DAI stores only delta chunks in patch chunks bundles, so need to
                                // read the base one
                                if (ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition || ProfilesLibrary.DataVersion == (int)ProfileVersion.Battlefield4 || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeed || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeedRivals)
                                {
                                    if (isBase)
                                    {
                                        // create new toc
                                        toc = new DbObject();
                                        toc.AddValue("bundles", new DbObject(false));
                                        toc.AddValue("chunks", new DbObject(false));
                                        toc.AddValue("cas", true);
                                    }

                                    // iterate thru base toc looking for chunks
                                    DbObject chunkList = toc.GetValue<DbObject>("chunks");
                                    if (!string.IsNullOrEmpty(basePath))
                                    {
                                        DbObject baseToc = null;
                                        using (DbReader reader = new DbReader(new FileStream(basePath, FileMode.Open, FileAccess.Read), parent.m_fs.CreateDeobfuscator()))
                                            baseToc = reader.ReadDbObject();

                                        foreach (DbObject chunk in baseToc.GetValue<DbObject>("chunks"))
                                        {
                                            Guid id = chunk.GetValue<Guid>("id");
                                            if (chunkBundle.Modify.Chunks.Contains(id))
                                            {
                                                DbObject chunkToEdit = chunk;
                                                bool bFound = false;

                                                foreach (DbObject patchChunk in toc.GetValue<DbObject>("chunks"))
                                                {
                                                    Guid patchId = patchChunk.GetValue<Guid>("id");
                                                    if (patchId == id)
                                                    {
                                                        chunkToEdit = patchChunk;
                                                        bFound = true;
                                                        break;
                                                    }
                                                }

                                                if (!bFound)
                                                    chunkList.Insert(0, chunkToEdit);

                                                ChunkAssetEntry entry = parent.m_modifiedChunks[id];
                                                chunkToEdit.SetValue("sha1", entry.Sha1);
                                                chunkToEdit.RemoveValue("base");
                                                chunkToEdit.SetValue("delta", true);

                                                if (casRefSet.Add(entry.Sha1))
                                                {
                                                    casRefs.Add(entry.Sha1);
                                                    chunkEntries.Add(entry);
                                                }

                                                tocChanged = true;
                                            }
                                        }
                                    }

                                    // add any required chunks
                                    foreach (Guid id in chunkBundle.Add.Chunks)
                                    {
                                        ChunkAssetEntry entry = parent.m_modifiedChunks[id];

                                        DbObject chunk = new DbObject();
                                        chunk.SetValue("id", entry.Id);
                                        chunk.SetValue("sha1", entry.Sha1);
                                        chunkList.Add(chunk);

                                        if (casRefSet.Add(entry.Sha1))
                                        {
                                            casRefs.Add(entry.Sha1);
                                            chunkEntries.Add(entry);
                                        }

                                        tocChanged = true;
                                    }
                                }
                                else
                                {
                                    // update toc with chunks
                                    foreach (DbObject chunk in toc.GetValue<DbObject>("chunks"))
                                    {
                                        Guid id = chunk.GetValue<Guid>("id");
                                        if (chunkBundle.Modify.Chunks.Contains(id))
                                        {
                                            ChunkAssetEntry entry = parent.m_modifiedChunks[id];
                                            //if (entry.ExtraData != null)
                                            //{
                                            //    // invoke custom handler to modify the base data with the custom data
                                            //    HandlerExtraData extraData = (HandlerExtraData)entry.ExtraData;
                                            //    Stream baseData = parent.rm.GetResourceData(chunk.GetValue<Sha1>("sha1"));

                                            //    byte[] data = null;
                                            //    entry = (ChunkAssetEntry)extraData.Handler.Modify(entry, baseData, null, null, extraData.Data, out data);

                                            //    // needs to be added to the archive data list (bad for threading)
                                            //    parent.archiveData.Add(entry.Sha1, new ArchiveInfo() { Data = data, RefCount = 1 });
                                            //}

                                            chunk.SetValue("sha1", entry.Sha1);

                                            if (casRefSet.Add(entry.Sha1))
                                            {
                                                casRefs.Add(entry.Sha1);
                                                chunkEntries.Add(entry);
                                            }

                                            tocChanged = true;
                                        }
                                    }

                                    // add any required chunks
                                    foreach (Guid id in chunkBundle.Add.Chunks)
                                    {
                                        ChunkAssetEntry entry = parent.m_modifiedChunks[id];

                                        DbObject chunk = new DbObject();
                                        chunk.SetValue("id", entry.Id);
                                        chunk.SetValue("sha1", entry.Sha1);
                                        toc.GetValue<DbObject>("chunks").Add(chunk);

                                        if (casRefSet.Add(entry.Sha1))
                                        {
                                            casRefs.Add(entry.Sha1);
                                            chunkEntries.Add(entry);
                                        }

                                        tocChanged = true;
                                    }
                                }
                            }
                        }
                    }

                    // make sure superbundle has bundles requiring modification
                    foreach (DbObject bundle in toc.GetValue<DbObject>("bundles"))
                    {
                        int bundleName = Fnv1.HashString(bundle.GetValue<string>("id").ToLower());
                        if (parent.m_modifiedBundles.ContainsKey(bundleName))
                        {
                            containsBundlesToModify = true;
                            break;
                        }
                    }

                    // added bundles count as bundles to modify
                    int sbHash = Fnv1a.HashString(superBundle.ToLower());
                    containsBundlesToModify |= parent.m_addedBundles.ContainsKey(sbHash);

                    if (!containsBundlesToModify && isBase)
                    {
                        // to prevent symlinking
                        TocModified = true;
                        SbModified = true;
                        return;
                    }

                    if (containsBundlesToModify)
                    {
                        if (isBinary)
                        {
                            Dictionary<int, BaseBundleInfo> baseBundles = new Dictionary<int, BaseBundleInfo>();
                            string baseSbPath = parent.m_fs.ResolvePath("native_data/" + superBundle + ".sb");
                            NativeReader baseSb = new NativeReader(new FileStream(baseSbPath, FileMode.Open, FileAccess.Read));
                            bool readPartly = ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition);
                            NativeReader patchSb = null;

                            DbObject baseToc = null;
                            using (DbReader reader = new DbReader(new FileStream(basePath, FileMode.Open, FileAccess.Read), parent.m_fs.CreateDeobfuscator()))
                                baseToc = reader.ReadDbObject();

                            // Add new bundles to the TOC
                            if (parent.m_addedBundles.ContainsKey(sbHash))
                            {
                                foreach (string newBundle in parent.m_addedBundles[sbHash])
                                {
                                    DbObject newTocBundle = new DbObject();
                                    newTocBundle.SetValue("id", newBundle);
                                    newTocBundle.SetValue("offset", (long)0xDEADBEEF);
                                    newTocBundle.SetValue("size", 0L);
                                    newTocBundle.SetValue("delta", true);
                                    toc.GetValue<DbObject>("bundles").Add(newTocBundle);
                                    tocChanged = true;
                                }
                            }

                            foreach (DbObject bundle in baseToc.GetValue<DbObject>("bundles"))
                            {
                                BaseBundleInfo info = new BaseBundleInfo
                                {
                                    Name = bundle.GetValue<string>("id"),
                                    Offset = bundle.GetValue<long>("offset"),
                                    Size = bundle.GetValue<long>("size")
                                };
                                baseBundles.Add(Fnv1.HashString(info.Name.ToLower()), info);
                            }

                            if (!isBase)
                            {
                                // only load patch superbundle if we actually have one
                                patchSb = new NativeReader(new FileStream(parent.m_fs.ResolvePath("native_patch/" + superBundle + ".sb"), FileMode.Open, FileAccess.Read));
                            }

                            // make sure directory exists
                            FileInfo sbFi = new FileInfo(parent.m_fs.BasePath + modPath + "/" + superBundle + ".sb");
                            Directory.CreateDirectory(sbFi.DirectoryName);

                            long bundleOffset = 0;
                            BundleCount = toc.GetValue<DbObject>("bundles").Count;
                            Phase = "bundles";
                            foreach (DbObject bundle in toc.GetValue<DbObject>("bundles"))
                            {
                                cancelToken.ThrowIfCancellationRequested();
                                BundleIndex++;
                                int bundleName = Fnv1.HashString(bundle.GetValue<string>("id").ToLower());

                                List<AssetInfo> totalAssetInfo = new List<AssetInfo>();
                                List<AssetInfo> ebxAssetInfo = new List<AssetInfo>();
                                List<AssetInfo> resAssetInfo = new List<AssetInfo>();
                                List<AssetInfo> chunkAssetInfo = new List<AssetInfo>();

                                bool isDelta = bundle.GetValue<bool>("delta");
                                long baseBundleDataOffset = 0;
                                bool isModified = false;
                                bool isAdded = false;

                                // Is this a new bundle?
                                if (bundle.GetValue<long>("offset") == 0xDEADBEEF)
                                {
                                    isAdded = true;
                                    isModified = true;
                                }

                                if (isDelta && !isAdded)
                                {
                                    if (parent.m_modifiedBundles.ContainsKey(bundleName))
                                    {
                                        // all delta bundles must be modified
                                        isModified = true;
                                        BaseBundleInfo bi = null;
                                        Stream baseSbStream = null;
                                        DbObject baseSbBundle = null;

                                        // if bundle has a base bundle version
                                        if (baseBundles.ContainsKey(bundleName))
                                        {
                                            bi = baseBundles[bundleName];
                                            baseSbStream = OpenBaseBundle(baseSb, baseSbPath, bi, readPartly);

                                            // read in base bundle unpatched
                                            using (BinarySbReader reader = new LegacyBinarySbReader(baseSbStream, 0, parent.m_fs.CreateDeobfuscator()))
                                                baseSbBundle = reader.ReadDbObject();
                                            baseBundleDataOffset = baseSbBundle.GetValue<long>("dataOffset");
                                            baseSbStream = OpenBaseBundle(baseSb, baseSbPath, bi, readPartly);
                                        }

                                        Stream patchSbStream = patchSb.CreateViewStream(bundle.GetValue<long>("offset"), bundle.GetValue<long>("size"));
                                        DbObject sbBundle = null;

                                        // read in bundle and patch it
                                        Stopwatch readWatch = Stopwatch.StartNew();
                                        if (readPartly)
                                        {
                                            // [DAI fix] only the data that gets written is unpacked, not the game's whole bundle
                                            try
                                            {
                                                sbBundle = LegacyDeltaSbReader.Read(baseSbStream, patchSbStream, baseSbBundle, true);
                                            }
                                            catch (InvalidDataException)
                                            {
                                                // unpacked whole below
                                            }

                                            if (sbBundle == null)
                                            {
                                                baseSbStream?.Dispose();
                                                baseSbStream = (bi != null) ? baseSb.CreateViewStream(bi.Offset, bi.Size) : null;
                                                patchSbStream.Position = 0;
                                            }
                                        }
                                        if (sbBundle == null)
                                        {
                                            using (BinarySbReader reader = new LegacyBinarySbReader(baseSbStream, patchSbStream, parent.m_fs.CreateDeobfuscator()))
                                                sbBundle = reader.ReadDbObject();
                                        }
                                        ReadSeconds += readWatch.Elapsed.TotalSeconds;

                                        baseSbStream?.Dispose();
                                        patchSbStream.Dispose();

                                        // [Fork] lookup tables instead of a scan per asset; first match still wins
                                        Dictionary<int, DbObject> patchEbxByHash = new Dictionary<int, DbObject>();
                                        foreach (DbObject patchEbx in sbBundle.GetValue<DbObject>("ebx"))
                                        {
                                            int patchHash = patchEbx.GetValue<int>("nameHash");
                                            if (!patchEbxByHash.ContainsKey(patchHash))
                                                patchEbxByHash.Add(patchHash, patchEbx);
                                        }
                                        HashSet<int> ebxHashes = new HashSet<int>();

                                        // ebx
                                        if (baseSbBundle != null)
                                        {
                                            // iterate base bundle first
                                            foreach (DbObject ebx in baseSbBundle.GetValue<DbObject>("ebx"))
                                            {
                                                int hash = Fnv1.HashString(ebx.GetValue<string>("name"));
                                                bool bFound = patchEbxByHash.TryGetValue(hash, out DbObject foundObject);
                                                bool bModified = bFound && (ebx.GetValue<Sha1>("sha1") != foundObject.GetValue<Sha1>("sha1"));

                                                AssetInfo info = new AssetInfo { Name = ebx.GetValue<string>("name") };
                                                info.NameHash = Fnv1.HashString(info.Name);
                                                info.Removed = !bFound;
                                                info.Modified = bModified;
                                                info.Asset = (bFound) ? foundObject : ebx;
                                                info.BaseAsset = ebx;
                                                ebxAssetInfo.Add(info);
                                                ebxHashes.Add(info.NameHash);
                                            }
                                        }
                                        // add in all delta bundle items
                                        foreach (DbObject ebx in sbBundle.GetValue<DbObject>("ebx"))
                                        {
                                            int hash = Fnv1.HashString(ebx.GetValue<string>("name"));
                                            if (!ebxHashes.Contains(hash))
                                            {
                                                AssetInfo info = new AssetInfo
                                                {
                                                    Name = ebx.GetValue<string>("name"),
                                                    Inserted = true,
                                                    Asset = ebx
                                                };

                                                info.NameHash = Fnv1.HashString(info.Name);
                                                ebxAssetInfo.Add(info);
                                                ebxHashes.Add(info.NameHash);
                                            }
                                        }

                                        Dictionary<int, DbObject> patchResByHash = new Dictionary<int, DbObject>();
                                        foreach (DbObject patchRes in sbBundle.GetValue<DbObject>("res"))
                                        {
                                            int patchHash = patchRes.GetValue<int>("nameHash");
                                            if (!patchResByHash.ContainsKey(patchHash))
                                                patchResByHash.Add(patchHash, patchRes);
                                        }
                                        HashSet<int> resHashes = new HashSet<int>();

                                        // res
                                        if (baseSbBundle != null)
                                        {
                                            // iterate base bundle first
                                            foreach (DbObject res in baseSbBundle.GetValue<DbObject>("res"))
                                            {
                                                int hash = Fnv1.HashString(res.GetValue<string>("name"));
                                                bool bFound = patchResByHash.TryGetValue(hash, out DbObject foundObject);
                                                bool bModified = bFound && (res.GetValue<Sha1>("sha1") != foundObject.GetValue<Sha1>("sha1"));

                                                AssetInfo info = new AssetInfo
                                                {
                                                    Name = res.GetValue<string>("name"),
                                                    Removed = !bFound,
                                                    Modified = bModified,
                                                    Asset = (bFound) ? foundObject : res,
                                                    BaseAsset = res
                                                };

                                                info.NameHash = Fnv1.HashString(info.Name);

                                                resAssetInfo.Add(info);
                                                resHashes.Add(info.NameHash);
                                            }
                                        }
                                        // add in all delta bundle items
                                        foreach (DbObject res in sbBundle.GetValue<DbObject>("res"))
                                        {
                                            int hash = Fnv1.HashString(res.GetValue<string>("name"));
                                            if (!resHashes.Contains(hash))
                                            {
                                                AssetInfo info = new AssetInfo
                                                {
                                                    Name = res.GetValue<string>("name"),
                                                    Inserted = true,
                                                    Asset = res
                                                };
                                                info.NameHash = Fnv1.HashString(info.Name);
                                                resAssetInfo.Add(info);
                                                resHashes.Add(info.NameHash);
                                            }
                                        }

                                        DbObject patchChunks = sbBundle.GetValue<DbObject>("chunks");
                                        Dictionary<Guid, int> patchChunkIndex = new Dictionary<Guid, int>();
                                        for (int j = 0; j < patchChunks.Count; j++)
                                        {
                                            Guid patchId = ((DbObject)patchChunks[j]).GetValue<Guid>("id");
                                            if (!patchChunkIndex.ContainsKey(patchId))
                                                patchChunkIndex.Add(patchId, j);
                                        }
                                        HashSet<Guid> chunkIds = new HashSet<Guid>();

                                        // chunk
                                        int k = 0;
                                        if (baseSbBundle != null)
                                        {
                                            // iterate base bundle first
                                            foreach (DbObject chunk in baseSbBundle.GetValue<DbObject>("chunks"))
                                            {
                                                DbObject foundObject = null;
                                                DbObject foundMeta = (DbObject)baseSbBundle.GetValue<DbObject>("chunkMeta")[k];

                                                Guid id = chunk.GetValue<Guid>("id");
                                                bool bFound = patchChunkIndex.TryGetValue(id, out int j);
                                                bool bModified = false;
                                                if (bFound)
                                                {
                                                    foundObject = (DbObject)patchChunks[j];
                                                    bModified = (chunk.GetValue<Sha1>("sha1") != foundObject.GetValue<Sha1>("sha1"));
                                                    foundMeta = (DbObject)sbBundle.GetValue<DbObject>("chunkMeta")[j];
                                                }

                                                AssetInfo info = new AssetInfo
                                                {
                                                    Id = id,
                                                    Removed = !bFound,
                                                    Modified = bModified,
                                                    Asset = (bFound) ? foundObject : chunk,
                                                    BaseAsset = chunk,
                                                    Meta = foundMeta
                                                };
                                                chunkAssetInfo.Add(info);
                                                chunkIds.Add(id);
                                                k++;
                                            }
                                        }
                                        k = 0;
                                        // add in all delta bundle items
                                        foreach (DbObject chunk in patchChunks)
                                        {
                                            if (!chunkIds.Contains(chunk.GetValue<Guid>("id")))
                                            {
                                                AssetInfo info = new AssetInfo
                                                {
                                                    Id = chunk.GetValue<Guid>("id"),
                                                    Inserted = true,
                                                    Asset = chunk,
                                                    Meta = (DbObject)sbBundle.GetValue<DbObject>("chunkMeta")[k]
                                                };
                                                chunkAssetInfo.Add(info);
                                                chunkIds.Add(info.Id);
                                            }
                                            k++;
                                        }
                                    }
                                    else
                                    {
                                        patchSb.Position = bundle.GetValue<long>("offset");
                                        using (NativeWriter writer = new NativeWriter(new FileStream(parent.m_fs.BasePath + modPath + "/" + superBundle + ".sb", FileMode.Append, FileAccess.Write)))
                                        {
                                            byte[] buf = new byte[1024 * 1024];
                                            long size = bundle.GetValue<long>("size");

                                            while (size > 0)
                                            {
                                                int bufSize = (size > 1024 * 1024) ? 1024 * 1024 : (int)size;

                                                patchSb.Read(buf, 0, bufSize);
                                                writer.Write(buf, 0, bufSize);

                                                size -= bufSize;
                                            }
                                        }

                                        bundle.SetValue("offset", bundleOffset);
                                        bundleOffset += bundle.GetValue<int>("size");
                                    }
                                }
                                else
                                {
                                    // only base bundles that have affected assets are modified
                                    if (parent.m_modifiedBundles.ContainsKey(bundleName) && !isAdded)
                                    {
                                        isModified = true;
                                        BaseBundleInfo bi = baseBundles[bundleName];

                                        Stream baseSbStream = OpenBaseBundle(baseSb, baseSbPath, bi, readPartly);
                                        DbObject baseSbBundle = null;

                                        // read in base bundle unpatched
                                        using (BinarySbReader reader = new LegacyBinarySbReader(baseSbStream, 0, parent.m_fs.CreateDeobfuscator()))
                                            baseSbBundle = reader.ReadDbObject();
                                        baseBundleDataOffset = baseSbBundle.GetValue<long>("dataOffset");

                                        foreach (DbObject ebx in baseSbBundle.GetValue<DbObject>("ebx"))
                                        {
                                            AssetInfo info = new AssetInfo
                                            {
                                                Name = ebx.GetValue<string>("name"),
                                                Asset = ebx,
                                                BaseAsset = ebx
                                            };

                                            info.NameHash = Fnv1.HashString(info.Name);
                                            ebxAssetInfo.Add(info);

                                        }
                                        foreach (DbObject res in baseSbBundle.GetValue<DbObject>("res"))
                                        {
                                            AssetInfo info = new AssetInfo
                                            {
                                                Name = res.GetValue<string>("name"),
                                                Asset = res,
                                                BaseAsset = res
                                            };

                                            info.NameHash = Fnv1.HashString(info.Name);
                                            resAssetInfo.Add(info);
                                        }
                                        int k = 0;
                                        foreach (DbObject chunk in baseSbBundle.GetValue<DbObject>("chunks"))
                                        {
                                            AssetInfo info = new AssetInfo
                                            {
                                                Id = chunk.GetValue<Guid>("id"),
                                                Asset = chunk,
                                                BaseAsset = chunk,
                                                Meta = (DbObject)baseSbBundle.GetValue<DbObject>("chunkMeta")[k++]
                                            };
                                            chunkAssetInfo.Add(info);
                                        }
                                        baseSbStream.Dispose();
                                    }
                                }

                                if (!isModified)
                                    continue;

                                sbChanged = true;
                                if (parent.m_modifiedBundles.ContainsKey(bundleName))
                                {
                                    ModBundleInfo modifiedBundle = parent.m_modifiedBundles[bundleName];

                                    // [Fork] mod removals were ignored in binary bundles
                                    foreach (AssetInfo info in ebxAssetInfo)
                                    {
                                        if (modifiedBundle.Remove.Ebx.Contains(info.Name.ToLower()))
                                            info.Removed = true;
                                    }
                                    foreach (AssetInfo info in resAssetInfo)
                                    {
                                        if (modifiedBundle.Remove.Res.Contains(info.Name.ToLower()))
                                            info.Removed = true;
                                    }
                                    foreach (AssetInfo info in chunkAssetInfo)
                                    {
                                        if (!modifiedBundle.Remove.Chunks.Contains(info.Id) || info.Removed)
                                            continue;

                                        // [DAI fix] chunk meta isn't in chunk order here; drop the removed chunk's own meta, not the one at its position
                                        if (parent.m_removedChunkHashes.TryGetValue(info.Id, out int h32) && (info.Meta == null || info.Meta.GetValue<int>("h32") != h32))
                                        {
                                            AssetInfo owner = chunkAssetInfo.Find(o => o != info && !o.Removed && o.Meta != null && o.Meta.GetValue<int>("h32") == h32);
                                            if (owner != null)
                                            {
                                                DbObject meta = owner.Meta;
                                                owner.Meta = info.Meta;
                                                info.Meta = meta;
                                            }
                                        }
                                        info.Removed = true;
                                    }

                                    // now add in custom modifications
                                    foreach (AssetInfo info in ebxAssetInfo)
                                    {
                                        if (modifiedBundle.Modify.Ebx.Contains(info.Name.ToLower()) && !info.Removed)
                                        {
                                            EbxAssetEntry entry = parent.m_modifiedEbx[info.Name.ToLower()];
                                            DbObject newObj = new DbObject();

                                            newObj.SetValue("name", info.Name);
                                            newObj.SetValue("sha1", info.Asset.GetValue<Sha1>("sha1"));
                                            newObj.SetValue("originalSize", entry.OriginalSize);
                                            newObj.SetValue("data", parent.m_archiveData[entry.Sha1].Data);
                                            newObj.SetValue("dataCompressed", true);

                                            info.BaseAsset = (info.Modified) ? info.BaseAsset : info.Asset;
                                            info.Modified = true;
                                            info.Asset = newObj;
                                            isModified = true;
                                        }
                                    }
                                    foreach (string name in modifiedBundle.Add.Ebx)
                                    {
                                        EbxAssetEntry entry = parent.m_modifiedEbx[name];
                                        DbObject newObj = DbObject.CreateObject();

                                        newObj.SetValue("name", entry.Name);
                                        newObj.SetValue("sha1", entry.Sha1);
                                        newObj.SetValue("originalSize", entry.OriginalSize);
                                        newObj.SetValue("data", parent.m_archiveData[entry.Sha1].Data);
                                        newObj.SetValue("dataCompressed", true);

                                        AssetInfo info = new AssetInfo
                                        {
                                            Name = entry.Name,
                                            BaseAsset = newObj,
                                            Modified = true,
                                            Inserted = true,
                                            Asset = newObj
                                        };
                                        info.NameHash = Fnv1.HashString(info.Name);
                                        isModified = true;

                                        ebxAssetInfo.Add(info);
                                    }
                                    foreach (AssetInfo info in resAssetInfo)
                                    {
                                        if (modifiedBundle.Modify.Res.Contains(info.Name.ToLower()) && !info.Removed)
                                        {
                                            ResAssetEntry entry = parent.m_modifiedRes[info.Name.ToLower()];
                                            DbObject newObj = new DbObject();

                                            newObj.SetValue("name", info.Name);
                                            newObj.SetValue("sha1", info.Asset.GetValue<Sha1>("sha1"));
                                            newObj.SetValue("originalSize", entry.OriginalSize);
                                            newObj.SetValue("data", parent.m_archiveData[entry.Sha1].Data);
                                            newObj.SetValue("dataCompressed", true);
                                            newObj.SetValue("resRid", entry.ResRid);
                                            newObj.SetValue("resMeta", entry.ResMeta);
                                            newObj.SetValue("resType", entry.ResType);

                                            info.BaseAsset = (info.Modified) ? info.BaseAsset : info.Asset;
                                            info.Modified = true;
                                            info.Asset = newObj;
                                            isModified = true;
                                        }
                                    }
                                    // [Fork] name order, since the set is in the order the threads finished
                                    foreach (string name in modifiedBundle.Add.Res.OrderBy(n => n, StringComparer.Ordinal))
                                    {
                                        ResAssetEntry entry = parent.m_modifiedRes[name];
                                        DbObject newObj = DbObject.CreateObject();

                                        newObj.SetValue("name", entry.Name);
                                        newObj.SetValue("sha1", entry.Sha1);
                                        newObj.SetValue("originalSize", entry.OriginalSize);
                                        newObj.SetValue("data", parent.m_archiveData[entry.Sha1].Data);
                                        newObj.SetValue("dataCompressed", true);
                                        newObj.SetValue("resRid", entry.ResRid);
                                        newObj.SetValue("resMeta", entry.ResMeta);
                                        newObj.SetValue("resType", entry.ResType);

                                        AssetInfo info = new AssetInfo
                                        {
                                            Name = entry.Name,
                                            BaseAsset = newObj,
                                            Modified = true,
                                            Inserted = true,
                                            Asset = newObj
                                        };
                                        info.NameHash = Fnv1.HashString(info.Name);
                                        isModified = true;

                                        resAssetInfo.Add(info);
                                    }
                                    foreach (AssetInfo info in chunkAssetInfo)
                                    {
                                        if (modifiedBundle.Modify.Chunks.Contains(info.Id) && !info.Removed)
                                        {
                                            ChunkAssetEntry entry = parent.m_modifiedChunks[info.Id];
                                            DbObject newObj = new DbObject();

                                            byte[] data = parent.m_archiveData[entry.Sha1].Data;
                                            if (entry.LogicalOffset != 0)
                                            {
                                                data = new byte[entry.RangeEnd - entry.RangeStart];
                                                Array.Copy(parent.m_archiveData[entry.Sha1].Data, entry.RangeStart, data, 0, data.Length);
                                            }

                                            newObj.SetValue("id", info.Id);
                                            newObj.SetValue("sha1", info.Asset.GetValue<Sha1>("sha1"));
                                            newObj.SetValue("logicalOffset", entry.LogicalOffset);
                                            newObj.SetValue("logicalSize", entry.LogicalSize);
                                            newObj.SetValue("originalSize", (entry.LogicalOffset & 0xFFFF) | entry.LogicalSize);
                                            newObj.SetValue("data", data);
                                            newObj.SetValue("dataCompressed", true);
                                            //if (entry.FirstMip != -1)
                                            //{
                                            //    info.Meta.GetValue<DbObject>("meta").SetValue("firstMip", entry.FirstMip);
                                            //}

                                            info.BaseAsset = (info.Modified) ? info.BaseAsset : info.Asset;
                                            info.Modified = true;
                                            info.Asset = newObj;
                                            isModified = true;
                                        }
                                    }
                                    foreach (Guid id in modifiedBundle.Add.Chunks)
                                    {
                                        ChunkAssetEntry entry = parent.m_modifiedChunks[id];
                                        DbObject newObj = DbObject.CreateObject();

                                        byte[] data = parent.m_archiveData[entry.Sha1].Data;
                                        if (entry.LogicalOffset != 0)
                                        {
                                            data = new byte[entry.RangeEnd - entry.RangeStart];
                                            Array.Copy(parent.m_archiveData[entry.Sha1].Data, entry.RangeStart, data, 0, data.Length);
                                        }

                                        newObj.SetValue("id", entry.Id);
                                        newObj.SetValue("sha1", entry.Sha1);
                                        newObj.SetValue("logicalOffset", entry.LogicalOffset);
                                        newObj.SetValue("logicalSize", entry.LogicalSize);
                                        newObj.SetValue("originalSize", (entry.LogicalOffset & 0xFFFF) | entry.LogicalSize);
                                        newObj.SetValue("data", data);
                                        newObj.SetValue("dataCompressed", true);

                                        DbObject meta = new DbObject();
                                        meta.SetValue("h32", entry.H32);
                                        meta.SetValue("meta", new DbObject());
                                        if (entry.FirstMip != -1)
                                        {
                                            meta.GetValue<DbObject>("meta").SetValue("firstMip", entry.FirstMip);
                                        }

                                        AssetInfo info = new AssetInfo
                                        {
                                            Id = entry.Id,
                                            BaseAsset = newObj,
                                            Modified = true,
                                            Inserted = true,
                                            Asset = newObj,
                                            Meta = meta
                                        };
                                        isModified = true;

                                        chunkAssetInfo.Add(info);
                                    }
                                }

                                resAssetInfo = PlaceInsertedRes(resAssetInfo);

                                totalAssetInfo.AddRange(ebxAssetInfo);
                                totalAssetInfo.AddRange(resAssetInfo);
                                totalAssetInfo.AddRange(chunkAssetInfo);

                                // count asset types
                                int ebxTotalCount = 0;
                                foreach (AssetInfo info in ebxAssetInfo)
                                {
                                    if (!info.Removed)
                                        ebxTotalCount++;
                                }
                                int resTotalCount = 0;
                                foreach (AssetInfo info in resAssetInfo)
                                {
                                    if (!info.Removed)
                                        resTotalCount++;
                                }
                                int chunkTotalCount = 0;
                                foreach (AssetInfo info in chunkAssetInfo)
                                {
                                    if (!info.Removed)
                                        chunkTotalCount++;
                                }

                                // now write out new patched binary superbundle
                                using (NativeWriter writer = new NativeWriter(new FileStream(parent.m_fs.BasePath + modPath + "/" + superBundle + ".sb", FileMode.Append, FileAccess.Write)))
                                {
                                    writer.Write(0x01, Endian.Big);
                                    writer.Write(0x00, Endian.Big);
                                    writer.Write(0xDEADBABE, Endian.Big);
                                    writer.Write(0xDEADBABE, Endian.Big);
                                    writer.Write(0xDEADBABE, Endian.Big);
                                    writer.Write(0xDEADBABE, Endian.Big);

                                    long startPos = writer.Position;

                                    writer.Write(0x9D798ED5, Endian.Big);
                                    writer.Write(ebxTotalCount + resTotalCount + chunkTotalCount, Endian.Big);
                                    writer.Write(ebxTotalCount, Endian.Big);
                                    writer.Write(resTotalCount, Endian.Big);
                                    writer.Write(chunkTotalCount, Endian.Big);
                                    writer.Write(0xDEADBABE, Endian.Big);
                                    writer.Write(0xDEADBABE, Endian.Big);
                                    writer.Write(0xDEADBABE, Endian.Big);

                                    // sha1's
                                    foreach (AssetInfo info in totalAssetInfo)
                                    {
                                        if (!info.Removed)
                                            writer.Write(info.Asset.GetValue<Sha1>("sha1"));
                                    }

                                    // names
                                    long nameOffset = 0;
                                    Dictionary<uint, long> stringToOffsetMap = new Dictionary<uint, long>();
                                    List<string> stringsToPrint = new List<string>();
                                    foreach (AssetInfo info in totalAssetInfo)
                                    {
                                        if (!info.Removed && info.Name != null)
                                        {
                                            uint hash = (uint)Fnv1.HashString(info.Asset.GetValue<string>("name"));
                                            if (!stringToOffsetMap.ContainsKey(hash))
                                            {
                                                stringsToPrint.Add(info.Asset.GetValue<string>("name"));
                                                stringToOffsetMap.Add(hash, nameOffset);
                                                nameOffset += NativeWriter.GetStringBytes(info.Asset.GetValue<string>("name")).Length + 1;
                                            }
                                            writer.Write((uint)stringToOffsetMap[hash], Endian.Big);
                                            writer.Write(info.Asset.GetValue<int>("originalSize"), Endian.Big);
                                        }
                                    }

                                    // res
                                    foreach (AssetInfo info in resAssetInfo)
                                    {
                                        if (!info.Removed)
                                            writer.Write(info.Asset.GetValue<int>("resType"), Endian.Big);
                                    }
                                    foreach (AssetInfo info in resAssetInfo)
                                    {
                                        if (!info.Removed)
                                            writer.Write(info.Asset.GetValue<byte[]>("resMeta"));
                                    }
                                    foreach (AssetInfo info in resAssetInfo)
                                    {
                                        if (!info.Removed)
                                            writer.Write(info.Asset.GetValue<long>("resRid"), Endian.Big);
                                    }

                                    // chunks
                                    foreach (AssetInfo info in chunkAssetInfo)
                                    {
                                        if (!info.Removed)
                                        {
                                            writer.Write(info.Asset.GetValue<Guid>("id"), Endian.Big);
                                            writer.Write(info.Asset.GetValue<int>("logicalOffset"), Endian.Big);
                                            writer.Write(info.Asset.GetValue<int>("logicalSize"), Endian.Big);
                                        }
                                    }

                                    // meta
                                    long metaOffset = 0;
                                    long metaSize = 0;
                                    if (chunkAssetInfo.Count > 0)
                                    {
                                        DbObject meta = new DbObject(false);
                                        foreach (AssetInfo info in chunkAssetInfo)
                                        {
                                            if (!info.Removed)
                                                meta.Add(info.Meta);
                                        }

                                        metaOffset = writer.Position - startPos;
                                        using (DbWriter metaWriter = new DbWriter(new MemoryStream()))
                                            writer.Write(metaWriter.WriteDbObject("chunkMeta", meta));
                                        metaSize = ((writer.Position - startPos) - metaOffset);
                                    }

                                    // strings
                                    long stringsOffset = writer.Position - startPos;
                                    foreach (string str in stringsToPrint)
                                        writer.WriteNullTerminatedString(str);

                                    while ((writer.Position - (startPos - 4)) % 16 != 0)
                                        writer.Write((byte)0x00);

                                    // base bundle data offset
                                    if (baseBundleDataOffset > 0)
                                        writer.Write((uint)baseBundleDataOffset | 0x40000000, Endian.Big);

                                    // delta data offset
                                    long dataOffset = writer.Position - startPos;

                                    // [Fork] compress on all threads, then write in the original order
                                    List<int> toCompress = new List<int>();
                                    for (int y = 0; y < totalAssetInfo.Count; y++)
                                    {
                                        AssetInfo info = totalAssetInfo[y];
                                        if (!info.Removed && (info.Inserted || info.Modified) && !info.Asset.GetValue<bool>("dataCompressed"))
                                            toCompress.Add(y);
                                    }
                                    List<byte[]> uncompressedData = new List<byte[]>();
                                    List<ResourceType> resTypes = new List<ResourceType>();
                                    foreach (int y in toCompress)
                                    {
                                        uncompressedData.Add(totalAssetInfo[y].Asset.GetValue<byte[]>("data"));
                                        resTypes.Add((ResourceType)totalAssetInfo[y].Asset.GetValue<int>("resType", -1));
                                        CompressBytes += uncompressedData[uncompressedData.Count - 1].Length;
                                    }
                                    Stopwatch compressWatch = Stopwatch.StartNew();
                                    Phase = "compressing";
                                    byte[][] compressedList = Utils.CompressFiles(uncompressedData, resTypes);
                                    Phase = "bundles";
                                    CompressSeconds += compressWatch.Elapsed.TotalSeconds;
                                    byte[][] compressedData = new byte[totalAssetInfo.Count][];
                                    for (int c = 0; c < toCompress.Count; c++)
                                        compressedData[toCompress[c]] = compressedList[c];

                                    // write data
                                    for (int y = 0; y < totalAssetInfo.Count; y++)
                                    {
                                        AssetInfo info = totalAssetInfo[y];

                                        long size = info.Asset.GetValue<long>("originalSize");
                                        uint blockSize = (uint)((size / 0x10000) + ((size % 0x10000) != 0 ? 1 : 0));

                                        if (info.Removed)
                                        {
                                            // [Fork] skip the base copy's blocks; an asset only in the delta has none
                                            long baseSize = info.Inserted ? 0 : (info.BaseAsset ?? info.Asset).GetValue<long>("originalSize");
                                            uint baseBlockSize = (uint)((baseSize / 0x10000) + ((baseSize % 0x10000) != 0 ? 1 : 0));
                                            if (baseBlockSize > 0)
                                            {
                                                // asset was removed so skip over data
                                                writer.Write(baseBlockSize | 0x40000000, Endian.Big);
                                            }
                                        }
                                        else if (info.Inserted || info.Modified)
                                        {
                                            // asset was added or modified, so use delta data
                                            byte[] data = compressedData[y] ?? info.Asset.GetValue<byte[]>("data");

                                            if (!info.Inserted)
                                            {
                                                long origSize = info.BaseAsset.GetValue<long>("originalSize");
                                                uint origBlockSize = (uint)((origSize / 0x10000) + ((origSize % 0x10000) != 0 ? 1 : 0));
                                                if (origBlockSize > 0)
                                                    writer.Write(origBlockSize | 0x40000000, Endian.Big);
                                            }

                                            writer.Write(blockSize | 0x30000000, Endian.Big);
                                            writer.Write(data);
                                        }
                                        else
                                        {
                                            writer.Write(blockSize, Endian.Big);
                                        }
                                    }
                                    long dataSize = (writer.Position - startPos) - dataOffset;

                                    // update bundle data
                                    bundle.RemoveValue("base");
                                    bundle.SetValue("delta", true);
                                    bundle.SetValue("offset", bundleOffset);
                                    bundle.SetValue("size", (int)(writer.Position - (startPos - 0x18)));

                                    // update all relevant offsets
                                    writer.Position = startPos + 0x14;
                                    writer.Write((uint)(stringsOffset), Endian.Big);
                                    writer.Write((uint)(metaOffset), Endian.Big);
                                    writer.Write((uint)(metaSize), Endian.Big);

                                    writer.Position = startPos - 16;
                                    writer.Write((uint)(dataOffset + 8), Endian.Big);
                                    writer.Write((uint)(dataSize), Endian.Big);
                                    if (baseBundleDataOffset != 0)
                                        dataOffset -= 4;
                                    writer.Write((uint)(dataOffset), Endian.Big);
                                    writer.Write((uint)((dataOffset) | 0x80000000), Endian.Big);

                                    bundleOffset += bundle.GetValue<int>("size");
                                }
                            }

                            baseSb?.Dispose();
                            patchSb?.Dispose();

                            // remove non required fields (in case they exist)
                            toc.RemoveValue("tag");
                            toc.RemoveValue("name");
                            toc.RemoveValue("totalSize");
                            toc.RemoveValue("alwaysEmitSuperbundle");

                            tocChanged = true;
                        }
                        else
                        {
                            if (parent.m_addedBundles.ContainsKey(sbHash))
                            {
                                foreach (string bundle in parent.m_addedBundles[sbHash])
                                {
                                    DbObject tocEntry = new DbObject();
                                    tocEntry.SetValue("id", bundle);
                                    tocEntry.SetValue("offset", (long)0xDEADBEEF);
                                    tocEntry.SetValue("size", (long)0);
                                    toc.GetValue<DbObject>("bundles").Add(tocEntry);
                                    tocChanged = true;
                                }
                            }

                            MemoryStream outSbStream = new MemoryStream();
                            List<long> bundleOffsets = new List<long>();
                            bool copyUntouchedBundles = ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition, ProfileVersion.MassEffectAndromeda);
                            List<long> bundleSizes = new List<long>();

                            // modify bundles
                            BundleCount = toc.GetValue<DbObject>("bundles").Count;
                            Phase = "bundles";
                            foreach (DbObject bundle in toc.GetValue<DbObject>("bundles"))
                            {
                                cancelToken.ThrowIfCancellationRequested();
                                BundleIndex++;

                                bool baseBundle = false;
                                if (ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition || ProfilesLibrary.DataVersion == (int)ProfileVersion.Battlefield4 || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeed || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeedRivals)
                                    baseBundle = !(bundle.GetValue<bool>("delta"));

                                bool modified = false;
                                int bundleName = Fnv1.HashString(bundle.GetValue<string>("id").ToLower());

                                DbObject sbBundle = null;
                                byte[] rawBundle = null;
                                if (bundle.GetValue<long>("offset") == 0xDEADBEEF)
                                {
                                    sbBundle = new DbObject();
                                    sbBundle.SetValue("path", bundle.GetValue<string>("id"));
                                    sbBundle.SetValue("magicSalt", 0x7065636d);
                                    sbBundle.SetValue("ebx", new DbObject(false));
                                    sbBundle.SetValue("res", new DbObject(false));
                                    sbBundle.SetValue("chunks", new DbObject(false));
                                    sbBundle.SetValue("chunkMeta", new DbObject(false));
                                    sbBundle.SetValue("alignMembers", false);
                                    sbBundle.SetValue("ridSupport", true);
                                    sbBundle.SetValue("storeCompressedSizes", false);
                                    if (ProfilesLibrary.DataVersion != (int)ProfileVersion.DragonAgeInquisition && ProfilesLibrary.DataVersion != (int)ProfileVersion.Battlefield4 && ProfilesLibrary.DataVersion != (int)ProfileVersion.NeedForSpeed && ProfilesLibrary.DataVersion != (int)ProfileVersion.NeedForSpeedRivals)
                                    {
                                        sbBundle.SetValue("chunkBundleSize", 0);
                                        sbBundle.SetValue("resBundleSize", 0);
                                        sbBundle.SetValue("ebxBundleSize", 0);
                                        sbBundle.SetValue("dbxBundleSize", 0);
                                    }
                                    sbBundle.SetValue("totalSize", 0);
                                    if (ProfilesLibrary.DataVersion != (int)ProfileVersion.DragonAgeInquisition && ProfilesLibrary.DataVersion != (int)ProfileVersion.Battlefield4 && ProfilesLibrary.DataVersion != (int)ProfileVersion.NeedForSpeed && ProfilesLibrary.DataVersion != (int)ProfileVersion.NeedForSpeedRivals)
                                        sbBundle.SetValue("dbxTotalSize", 0);
                                }
                                // [Fork] unmodified base bundles are never written back, so skip parsing them
                                else if (!baseBundle || parent.m_modifiedBundles.ContainsKey(bundleName))
                                {
                                    // In DAI/NFS a toc may reference either a base or delta bundle for each individual entry;
                                    // other games tocs only specify all base or all delta
                                    DbReader reader = (baseBundle || isBase)
                                        ? baseSbReader ?? (baseSbReader = OpenSbReader("native_data/"))
                                        : patchSbReader ?? (patchSbReader = OpenSbReader("native_patch/"));

                                    reader.BaseStream.Position = bundle.GetValue<long>("offset");

                                    // [DAI fix] [MEA fix] bundles no mod touches are copied as they are instead of being decoded and written again
                                    if (copyUntouchedBundles && !parent.m_modifiedBundles.ContainsKey(bundleName))
                                        rawBundle = reader.ReadBytes((int)bundle.GetValue<long>("size"));
                                    else
                                        sbBundle = reader.ReadDbObject();
                                }

                                if (parent.m_modifiedBundles.ContainsKey(bundleName))
                                {
                                    sbChanged = true;
                                    modified = true;
                                    ModBundleInfo modBundle = parent.m_modifiedBundles[bundleName];

                                    long chunkBundleSize = 0;
                                    long resBundleSize = 0;
                                    long ebxBundleSize = 0;

                                    // @temp
                                    sbBundle.RemoveValue("bmm");
                                    sbBundle.RemoveValue("dbx");

                                    ModBundleInfo info = parent.m_modifiedBundles[bundleName];

                                    // modify ebx
                                    int ebxIndex = 0;
                                    List<int> ebxToRemove = new List<int>();
                                    foreach (DbObject ebx in sbBundle.GetValue<DbObject>("ebx"))
                                    {
                                        string name = ebx.GetValue<string>("name");
                                        ebxIndex++;

                                        if (modBundle.Remove.Ebx.Contains(name))
                                        {
                                            ebxToRemove.Add(ebxIndex - 1);
                                            // [DAI fix] a removed file was never counted, so there's nothing to take off
                                            if (ProfilesLibrary.DataVersion != (int)ProfileVersion.DragonAgeInquisition)
                                                ebxBundleSize -= ebx.GetValue<long>("size");
                                            continue;
                                        }

                                        if (modBundle.Modify.Ebx.Contains(name))
                                        {
                                            EbxAssetEntry ebxEntry = parent.m_modifiedEbx[name];

                                            ebx.SetValue("sha1", ebxEntry.Sha1);
                                            ebx.SetValue("size", ebxEntry.Size);
                                            ebx.SetValue("originalSize", ebxEntry.OriginalSize);

                                            if (ebxEntry.IsInline)
                                                ebx.SetValue("idata", parent.m_archiveData[ebxEntry.Sha1].Data);
                                            // [DAI fix] the game's inline copy no longer matches the modded data
                                            else if (ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition)
                                                ebx.RemoveValue("idata");

                                            if (ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition || ProfilesLibrary.DataVersion == (int)ProfileVersion.Battlefield4 || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeed || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeedRivals)
                                            {
                                                ebx.SetValue("casPatchType", 1);
                                                ebx.RemoveValue("baseSha1");
                                                ebx.RemoveValue("deltaSha1");
                                            }

                                            if (casRefSet.Add(ebxEntry.Sha1))
                                            {
                                                casRefs.Add(ebxEntry.Sha1);
                                                chunkEntries.Add(null);
                                            }
                                        }

                                        ebxBundleSize += ebx.GetValue<long>("size");
                                    }

                                    // remove ebx
                                    // [Fork] remove back to front so the indices don't shift
                                    for (int removeIdx = ebxToRemove.Count - 1; removeIdx >= 0; removeIdx--)
                                        sbBundle.GetValue<DbObject>("ebx").RemoveAt(ebxToRemove[removeIdx]);

                                    // add new ebx
                                    foreach (string name in modBundle.Add.Ebx)
                                    {
                                        modified = true;
                                        EbxAssetEntry entry = parent.m_modifiedEbx[name];

                                        DbObject ebx = new DbObject();
                                        ebx.SetValue("name", entry.Name);
                                        ebx.SetValue("sha1", entry.Sha1);
                                        ebx.SetValue("size", entry.Size);
                                        ebx.SetValue("originalSize", entry.OriginalSize);

                                        if (casRefSet.Add(entry.Sha1))
                                        {
                                            casRefs.Add(entry.Sha1);
                                            chunkEntries.Add(null);
                                        }

                                        sbBundle.GetValue<DbObject>("ebx").Add(ebx);
                                        ebxBundleSize += ebx.GetValue<long>("size");
                                    }

                                    // modify res
                                    int resIndex = 0;
                                    List<int> resToRemove = new List<int>();
                                    foreach (DbObject res in sbBundle.GetValue<DbObject>("res"))
                                    {
                                        string name = res.GetValue<string>("name");
                                        resIndex++;

                                        if (modBundle.Remove.Res.Contains(name))
                                        {
                                            resToRemove.Add(resIndex - 1);
                                            if (ProfilesLibrary.DataVersion != (int)ProfileVersion.DragonAgeInquisition)
                                                resBundleSize -= res.GetValue<long>("size");
                                            continue;
                                        }

                                        if (modBundle.Modify.Res.Contains(name))
                                        {
                                            ResAssetEntry resEntry = parent.m_modifiedRes[name];

                                            res.SetValue("sha1", resEntry.Sha1);
                                            res.SetValue("size", resEntry.Size);
                                            res.SetValue("originalSize", resEntry.OriginalSize);
                                            res.SetValue("resRid", (long)resEntry.ResRid);
                                            res.SetValue("resMeta", (byte[])resEntry.ResMeta);

                                            if (resEntry.IsInline)
                                                res.SetValue("idata", parent.m_archiveData[resEntry.Sha1].Data);
                                            // [DAI fix] the game's inline copy no longer matches the modded data
                                            else if (ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition)
                                                res.RemoveValue("idata");

                                            if (ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition || ProfilesLibrary.DataVersion == (int)ProfileVersion.Battlefield4 || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeed || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeedRivals)
                                            {
                                                res.SetValue("casPatchType", 1);
                                                res.RemoveValue("baseSha1");
                                                res.RemoveValue("deltaSha1");
                                            }

                                            if (casRefSet.Add(resEntry.Sha1))
                                            {
                                                casRefs.Add(resEntry.Sha1);
                                                chunkEntries.Add(null);
                                            }
                                        }

                                        resBundleSize += res.GetValue<long>("size");
                                    }

                                    // remove res
                                    // [Fork] remove back to front so the indices don't shift
                                    for (int removeIdx = resToRemove.Count - 1; removeIdx >= 0; removeIdx--)
                                        sbBundle.GetValue<DbObject>("res").RemoveAt(resToRemove[removeIdx]);

                                    // add new res
                                    foreach (string name in modBundle.Add.Res)
                                    {
                                        modified = true;
                                        ResAssetEntry entry = parent.m_modifiedRes[name];

                                        DbObject res = new DbObject();
                                        res.SetValue("name", entry.Name);
                                        res.SetValue("sha1", entry.Sha1);
                                        res.SetValue("size", entry.Size);
                                        res.SetValue("originalSize", entry.OriginalSize);
                                        res.SetValue("resType", entry.ResType);
                                        res.SetValue("resMeta", (byte[])entry.ResMeta);
                                        res.SetValue("resRid", (long)entry.ResRid);
                                        if (entry.IsInline)
                                            res.SetValue("idata", parent.m_archiveData[entry.Sha1].Data);

                                        if (casRefSet.Add(entry.Sha1))
                                        {
                                            casRefs.Add(entry.Sha1);
                                            chunkEntries.Add(null);
                                        }

                                        sbBundle.GetValue<DbObject>("res").Add(res);
                                        resBundleSize += res.GetValue<long>("size");
                                    }

                                    // modify chunks
                                    List<int> chunksToRemove = new List<int>();
                                    if (sbBundle.GetValue<DbObject>("chunks") != null)
                                    {
                                        int index = 0;
                                        foreach (DbObject chunk in sbBundle.GetValue<DbObject>("chunks"))
                                        {
                                            index++;
                                            Guid id = chunk.GetValue<Guid>("id");
                                            if (modBundle.Remove.Chunks.Contains(id))
                                            {
                                                chunksToRemove.Add(index - 1);
                                                chunkBundleSize -= chunk.GetValue<long>("bundledSize");
                                                continue;
                                            }

                                            if (modBundle.Modify.Chunks.Contains(id))
                                            {
                                                ChunkAssetEntry chunkEntry = parent.m_modifiedChunks[id];

                                                chunk.SetValue("sha1", chunkEntry.Sha1);
                                                chunk.SetValue("size", (int)chunkEntry.Size);

                                                if (chunkEntry.FirstMip != -1)
                                                {
                                                    DbObject chunkMeta = null;
                                                    foreach (DbObject curMeta in sbBundle.GetValue<DbObject>("chunkMeta"))
                                                    {
                                                        if (curMeta.GetValue<int>("h32") == chunkEntry.H32)
                                                            curMeta.GetValue<DbObject>("meta").SetValue("firstMip", chunkEntry.FirstMip);
                                                    }
                                                    // [DAI fix] DAI Mod Manager leaves out an empty range; writing 0..0 gives an endless load screen
                                                    if (ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition && chunkEntry.RangeStart == chunkEntry.RangeEnd)
                                                    {
                                                        chunk.RemoveValue("rangeStart");
                                                        chunk.RemoveValue("rangeEnd");
                                                    }
                                                    else
                                                    {
                                                        chunk.SetValue("rangeStart", (int)chunkEntry.RangeStart);
                                                        chunk.SetValue("rangeEnd", (int)chunkEntry.RangeEnd);
                                                    }

                                                    //chunkMeta.GetValue<DbObject>("meta").RemoveValue("firstMip");
                                                    //chunkMeta.GetValue<DbObject>("meta").RemoveValue("firstMip");
                                                    if (ProfilesLibrary.DataVersion == (int)ProfileVersion.MassEffectAndromeda || ProfilesLibrary.DataVersion == (int)ProfileVersion.Fifa18 || ProfilesLibrary.DataVersion == (int)ProfileVersion.StarWarsBattlefrontII || ProfilesLibrary.DataVersion == (int)ProfileVersion.Madden19)
                                                        chunk.SetValue("bundledSize", (int)(chunkEntry.RangeEnd - chunkEntry.RangeStart));
                                                }
                                                else
                                                {
                                                    if (ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition || ProfilesLibrary.DataVersion == (int)ProfileVersion.Battlefield4 || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeed || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeedRivals)
                                                    {
                                                        chunk.RemoveValue("rangeStart");
                                                        chunk.RemoveValue("rangeEnd");
                                                    }

                                                    if (ProfilesLibrary.DataVersion == (int)ProfileVersion.MassEffectAndromeda || ProfilesLibrary.DataVersion == (int)ProfileVersion.Fifa18 || ProfilesLibrary.DataVersion == (int)ProfileVersion.StarWarsBattlefrontII || ProfilesLibrary.DataVersion == (int)ProfileVersion.Madden19)
                                                        chunk.SetValue("bundledSize", (int)chunkEntry.Size);
                                                }

                                                chunk.SetValue("logicalOffset", (int)chunkEntry.LogicalOffset);
                                                chunk.SetValue("logicalSize", (int)chunkEntry.LogicalSize);

                                                if (chunkEntry.IsInline)
                                                    chunk.SetValue("idata", parent.m_archiveData[chunkEntry.Sha1].Data);
                                                else
                                                    chunk.RemoveValue("idata");

                                                if (ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition || ProfilesLibrary.DataVersion == (int)ProfileVersion.Battlefield4 || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeed || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeedRivals)
                                                    chunk.SetValue("casPatchType", 1);

                                                if (casRefSet.Add(chunkEntry.Sha1))
                                                {
                                                    casRefs.Add(chunkEntry.Sha1);
                                                    chunkEntries.Add(chunkEntry);
                                                }
                                            }

                                            chunkBundleSize += (ProfilesLibrary.DataVersion == (int)ProfileVersion.MassEffectAndromeda || ProfilesLibrary.DataVersion == (int)ProfileVersion.Fifa18 || ProfilesLibrary.DataVersion == (int)ProfileVersion.StarWarsBattlefrontII || ProfilesLibrary.DataVersion == (int)ProfileVersion.Madden19)
                                                ? chunk.GetValue<long>("bundledSize")
                                                : LoadedChunkSize(chunk);
                                        }
                                    }

                                    // remove chunks
                                    // [Fork] remove back to front, and keep chunkMeta (parallel to chunks) in step
                                    DbObject chunksList = sbBundle.GetValue<DbObject>("chunks");
                                    DbObject chunkMetaList = sbBundle.GetValue<DbObject>("chunkMeta");
                                    bool metaIsParallel = chunksList != null && chunkMetaList != null && chunkMetaList.Count == chunksList.Count;
                                    for (int removeIdx = chunksToRemove.Count - 1; removeIdx >= 0; removeIdx--)
                                    {
                                        chunksList.RemoveAt(chunksToRemove[removeIdx]);
                                        if (metaIsParallel)
                                            chunkMetaList.RemoveAt(chunksToRemove[removeIdx]);
                                    }

                                    // add new chunks
                                    if (modBundle.Add.Chunks.Count != 0 && sbBundle.GetValue<DbObject>("chunks") == null)
                                    {
                                        sbBundle.AddValue("chunks", new DbObject(false));
                                        sbBundle.AddValue("chunkMeta", new DbObject(false));
                                    }
                                    foreach (Guid id in modBundle.Add.Chunks)
                                    {
                                        modified = true;

                                        ChunkAssetEntry entry = parent.m_modifiedChunks[id];

                                        DbObject chunkMeta = new DbObject();
                                        chunkMeta.AddValue("h32", entry.H32);
                                        chunkMeta.AddValue("meta", new DbObject());

                                        DbObject chunk = new DbObject();
                                        chunk.SetValue("id", entry.Id);
                                        chunk.SetValue("sha1", entry.Sha1);
                                        chunk.SetValue("size", (int)entry.Size);

                                        if (entry.FirstMip != -1)
                                        {
                                            // [DAI fix] leave out an empty range (see above)
                                            if (!(ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition && entry.RangeStart == entry.RangeEnd))
                                            {
                                                chunk.SetValue("rangeStart", (int)entry.RangeStart);
                                                chunk.SetValue("rangeEnd", (int)entry.RangeEnd);
                                            }

                                            chunkMeta.GetValue<DbObject>("meta").SetValue("firstMip", entry.FirstMip);
                                            if (ProfilesLibrary.DataVersion == (int)ProfileVersion.MassEffectAndromeda || ProfilesLibrary.DataVersion == (int)ProfileVersion.Fifa18 || ProfilesLibrary.DataVersion == (int)ProfileVersion.StarWarsBattlefrontII || ProfilesLibrary.DataVersion == (int)ProfileVersion.Madden19)
                                                chunk.SetValue("bundledSize", (int)(entry.RangeEnd - entry.RangeStart));
                                        }
                                        else
                                        {
                                            if (ProfilesLibrary.DataVersion == (int)ProfileVersion.MassEffectAndromeda || ProfilesLibrary.DataVersion == (int)ProfileVersion.Fifa18 || ProfilesLibrary.DataVersion == (int)ProfileVersion.StarWarsBattlefrontII || ProfilesLibrary.DataVersion == (int)ProfileVersion.Madden19)
                                                chunk.SetValue("bundledSize", (int)entry.Size);
                                        }

                                        chunk.SetValue("logicalOffset", (int)entry.LogicalOffset);
                                        chunk.SetValue("logicalSize", (int)entry.LogicalSize);

                                        if (entry.IsInline)
                                            chunk.SetValue("idata", parent.m_archiveData[entry.Sha1].Data);

                                        if (casRefSet.Add(entry.Sha1))
                                        {
                                            casRefs.Add(entry.Sha1);
                                            chunkEntries.Add(entry);
                                        }

                                        sbBundle.GetValue<DbObject>("chunks").Add(chunk);
                                        sbBundle.GetValue<DbObject>("chunkMeta").Add(chunkMeta);

                                        chunkBundleSize += (ProfilesLibrary.DataVersion == (int)ProfileVersion.MassEffectAndromeda || ProfilesLibrary.DataVersion == (int)ProfileVersion.Fifa18 || ProfilesLibrary.DataVersion == (int)ProfileVersion.StarWarsBattlefrontII || ProfilesLibrary.DataVersion == (int)ProfileVersion.Madden19)
                                            ? chunk.GetValue<long>("bundledSize")
                                            : LoadedChunkSize(chunk);
                                    }

                                    if (ProfilesLibrary.DataVersion != (int)ProfileVersion.DragonAgeInquisition && ProfilesLibrary.DataVersion != (int)ProfileVersion.Battlefield4 && ProfilesLibrary.DataVersion != (int)ProfileVersion.NeedForSpeed && ProfilesLibrary.DataVersion != (int)ProfileVersion.NeedForSpeedRivals)
                                    {
                                        sbBundle.SetValue("chunkBundleSize", chunkBundleSize);
                                        sbBundle.SetValue("resBundleSize", resBundleSize);
                                        sbBundle.SetValue("ebxBundleSize", ebxBundleSize);
                                        sbBundle.SetValue("dbxBundleSize", (long)0);
                                    }

                                    sbBundle.SetValue("totalSize", chunkBundleSize + resBundleSize + ebxBundleSize);
                                    if (ProfilesLibrary.DataVersion != (int)ProfileVersion.DragonAgeInquisition && ProfilesLibrary.DataVersion != (int)ProfileVersion.Battlefield4 && ProfilesLibrary.DataVersion != (int)ProfileVersion.NeedForSpeed && ProfilesLibrary.DataVersion != (int)ProfileVersion.NeedForSpeedRivals)
                                        sbBundle.SetValue("dbxTotalSize", (long)0);
                                }

                                // only add modified base bundles or delta bundles
                                if ((baseBundle && modified) || !baseBundle)
                                {
                                    bundleOffsets.Add(outSbStream.Position);
                                    if (rawBundle != null)
                                    {
                                        outSbStream.Write(rawBundle, 0, rawBundle.Length);
                                    }
                                    else
                                    {
                                        using (DbWriter writer = new DbWriter(outSbStream, false, true))
                                            writer.Write(sbBundle);
                                    }

                                    bundle.SetValue("size", (int)(outSbStream.Position - bundleOffsets[bundleOffsets.Count - 1]));

                                    if (baseBundle)
                                    {
                                        // turn base bundle into delte bundle
                                        bundle.RemoveValue("base");
                                        bundle.AddValue("delta", true);
                                    }
                                }
                                else
                                {
                                    // record base bundle offset
                                    bundleOffsets.Add(bundle.GetValue<long>("offset"));
                                    if (baseBundle)
                                    {
                                        // for DAI, mark it as a base bundle
                                        bundle.AddValue("base", true);
                                    }
                                }
                            }

                            if (sbChanged)
                            {
                                // write out actual SuperBundle
                                FileInfo fi = new FileInfo(parent.m_fs.BasePath + modPath + "/" + superBundle + ".sb");
                                Directory.CreateDirectory(fi.DirectoryName);

                                int bundleListSize = (int)(outSbStream.Length + 1);
                                int totalSize = Calc7BitEncodedIntSize(bundleListSize) + bundleListSize + 10;

                                long offset = 0;
                                outSbStream.Position = 0;

                                // need to write it out manually so that the offset to the first bundle can be obtained
                                using (NativeWriter writer = new NativeWriter(new FileStream(fi.FullName, FileMode.Create)))
                                {
                                    writer.Write((byte)0x82);
                                    writer.Write7BitEncodedInt(totalSize);
                                    writer.Write((byte)0x01);
                                    writer.WriteNullTerminatedString("bundles");
                                    writer.Write7BitEncodedInt(bundleListSize);

                                    offset = writer.Position;

                                    writer.Write(outSbStream.ToArray());
                                    writer.Write((ushort)0x00);
                                }
                                outSbStream.Dispose();

                                // modify toc bundle offsets

                                int idx = 0;
                                foreach (DbObject bundle in toc.GetValue<DbObject>("bundles"))
                                    bundle.SetValue("offset", (offset + bundleOffsets[idx++]));

                                tocChanged = true;
                            }
                        }
                    }

                    if (tocChanged)
                    {
                        Phase = "writing";
                        FileInfo fi = new FileInfo(parent.m_fs.BasePath + modPath + "/" + superBundle + ".toc");
                        Directory.CreateDirectory(fi.DirectoryName);

                        // write out modified toc file
                        using (DbWriter writer = new DbWriter(new FileStream(fi.FullName, FileMode.Create), true))
                            writer.Write(toc);
                    }

                    TocModified = tocChanged;
                    SbModified = sbChanged;
                }
                catch (Exception e)
                {
                    // thread exception caught
                    errorException = e;
                }
                finally
                {
                    baseSbReader?.Dispose();
                    patchSbReader?.Dispose();
                    Seconds = runWatch.Elapsed.TotalSeconds;
                    Phase = null;
                }
            }

            // [DAI fix] the game's totalSize only counts the part of a chunk in its range, not the whole chunk
            private static long LoadedChunkSize(DbObject chunk)
            {
                long rangeEnd = chunk.GetValue<long>("rangeEnd");
                if (ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition && rangeEnd > 0)
                    return rangeEnd - chunk.GetValue<long>("rangeStart");
                return chunk.GetValue<long>("size");
            }

            private static uint ResTypeOf(AssetInfo info) => (uint)info.Asset.GetValue<int>("resType");

            // [Fork] the game expects res by type (found by BreakfastBrainz2); base res never move, their data is read in base order
            private static List<AssetInfo> PlaceInsertedRes(List<AssetInfo> resAssetInfo)
            {
                List<AssetInfo> inserted = resAssetInfo.Where(info => info.Inserted).OrderBy(ResTypeOf).ToList();
                List<AssetInfo> placed = new List<AssetInfo>(resAssetInfo.Count);
                int next = 0;

                foreach (AssetInfo info in resAssetInfo)
                {
                    if (info.Inserted)
                        continue;

                    while (!info.Removed && next < inserted.Count && ResTypeOf(inserted[next]) < ResTypeOf(info))
                        placed.Add(inserted[next++]);
                    placed.Add(info);
                }

                placed.AddRange(inserted.Skip(next));
                return placed;
            }

            // [Fork] a game bundle read from the file only where asked, instead of all of it copied into memory
            private static Stream OpenBaseBundle(NativeReader baseSb, string baseSbPath, BaseBundleInfo bi, bool readPartly)
            {
                if (readPartly)
                    return new FileWindowStream(baseSbPath, bi.Offset, bi.Size);
                return baseSb.CreateViewStream(bi.Offset, bi.Size);
            }

            // [Fork] one reader per .sb file instead of reopening it for every bundle
            private DbReader OpenSbReader(string root)
            {
                string path = parent.m_fs.ResolvePath(root + superBundle + ".sb");
                return new DbReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16), parent.m_fs.CreateDeobfuscator());
            }

            public void ThreadPoolCallback(object threadContext)
            {
                Run();

                // are all threads done?
                if (Interlocked.Decrement(ref parent.m_numTasks) == 0)
                    doneEvent.Set();
            }

            private int Calc7BitEncodedIntSize(int value)
            {
                int outSize = 0;
                uint v = (uint)value;
                while (v >= 0x80)
                {
                    outSize++;
                    v >>= 7;
                }
                outSize++;
                return outSize;
            }
        }
    }
}
