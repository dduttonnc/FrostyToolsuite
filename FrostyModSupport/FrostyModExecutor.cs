using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Handlers;
using Frosty.Core.Mod;
using Frosty.Hash;
using FrostySdk;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Media;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Frosty.ModSupport
{
    public partial class FrostyModExecutor
    {
        private class ArchiveInfo
        {
            public byte[] Data;
            public int RefCount;
        }
        private class ModBundleInfo
        {
            public class ModBundleAction
            {
                public HashSet<string> Ebx = new HashSet<string>();
                public HashSet<string> Res = new HashSet<string>();
                public HashSet<Guid> Chunks = new HashSet<Guid>();

                public void AddEbx(string name)
                {
                    lock (Ebx)
                    {
                        Ebx.Add(name);
                    }
                }
                public void AddRes(string name)
                {
                    lock (Res)
                    {
                        Res.Add(name);
                    }
                }
                public void AddChunk(Guid guid)
                {
                    lock (Chunks)
                    {
                        Chunks.Add(guid);
                    }
                }
            }
            public int Name;
            public ModBundleAction Add = new ModBundleAction();
            public ModBundleAction Remove = new ModBundleAction();
            public ModBundleAction Modify = new ModBundleAction();
        }
        private class CasFileEntry
        {
            public ManifestFileInfo FileInfo;
            public ChunkAssetEntry Entry;
            public bool IsBundle;
        }
        private class CasDataEntry
        {
            public string Catalog { get; }
            public bool HasEntries => dataRefs.Count != 0;

            private HashSet<Sha1> dataRefs = new HashSet<Sha1>();
            private Dictionary<Sha1, List<CasFileEntry>> fileInfos = new Dictionary<Sha1, List<CasFileEntry>>();

            public CasDataEntry(string inCatalog, params Sha1[] sha1)
            {
                Catalog = inCatalog;
                if (sha1.Length != 0)
                    dataRefs.UnionWith(sha1);
            }

            public void Add(Sha1 sha1, ChunkAssetEntry entry = null, ManifestFileInfo file = null)
            {
                if (!dataRefs.Contains(sha1))
                {
                    dataRefs.Add(sha1);
                    fileInfos.Add(sha1, new List<CasFileEntry>());
                }

                if (entry != null || file != null)
                    fileInfos[sha1].Add(new CasFileEntry() { Entry = entry, FileInfo = file });
            }

            public bool Contains(Sha1 sha1) => dataRefs.Contains(sha1);

            public IEnumerable<Sha1> EnumerateDataRefs()
            {
                foreach (Sha1 sha1 in dataRefs)
                    yield return sha1;
            }

            public IEnumerable<CasFileEntry> EnumerateFileInfos(Sha1 sha1)
            {
                if (!dataRefs.Contains(sha1))
                    yield break;
                if (!fileInfos.ContainsKey(sha1))
                    yield break;
                foreach (CasFileEntry fi in fileInfos[sha1])
                    yield return fi;
            }
        }
        private class CasDataInfo
        {
            private Dictionary<string, CasDataEntry> entries = new Dictionary<string, CasDataEntry>();
            public void Add(string catalog, Sha1 sha1, ChunkAssetEntry entry = null, ManifestFileInfo file = null)
            {
                if (!entries.ContainsKey(catalog))
                {
                    entries.Add(catalog, new CasDataEntry(catalog));
                }
                entries[catalog].Add(sha1, entry, file);
            }

            public IEnumerable<CasDataEntry> EnumerateEntries()
            {
                foreach (CasDataEntry entry in entries.Values)
                    yield return entry;
            }

            public int CountEntries()
            {
                return entries.Count;
            }
        }

        [JsonObject(NamingStrategyType = typeof(SnakeCaseNamingStrategy))]
        private class ModInfo
        {
            public string Name { get; set; }
            public string Version { get; set; }
            public string Category { get; set; }
            public string Link { get; set; }
            public string FileName { get; set; }
            public string Hash { get; set; }


            public override bool Equals(object obj)
            {
                if (obj is ModInfo other)
                {
                    return Equals(other);
                }

                return false;
            }

            public bool Equals(ModInfo other)
            {
                return Name == other.Name && Version == other.Version && Category == other.Category && FileName == other.FileName;
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hashCode = (Name != null ? Name.GetHashCode() : 0);
                    hashCode = (hashCode * 397) ^ (Version != null ? Version.GetHashCode() : 0);
                    hashCode = (hashCode * 397) ^ (Category != null ? Category.GetHashCode() : 0);
                    return hashCode;
                }
            }
        }

        private struct SymLinkStruct
        {
            public readonly string dest;
            public readonly string src;
            public readonly bool isFolder;

            public SymLinkStruct(string inDst, string inSrc, bool inFolder)
            {
                dest = inDst;
                src = inSrc;
                isFolder = inFolder;
            }
        };

        private FileSystemManager m_fs;
        private ResourceManager m_rm;
        private AssetManager m_am;
        private ILogger m_logger;
        private MemoryPeak m_memory;

        private List<string> m_addedSuperBundles = new List<string>();

        private ConcurrentDictionary<int, ModBundleInfo> m_modifiedSuperBundles = new ConcurrentDictionary<int, ModBundleInfo>();
        private ConcurrentDictionary<int, ModBundleInfo> m_modifiedBundles = new ConcurrentDictionary<int, ModBundleInfo>();
        private ConcurrentDictionary<int, HashSet<string>> m_addedBundles = new ConcurrentDictionary<int, HashSet<string>>();

        private ConcurrentDictionary<string, EbxAssetEntry> m_modifiedEbx = new ConcurrentDictionary<string, EbxAssetEntry>();
        private ConcurrentDictionary<string, ResAssetEntry> m_modifiedRes = new ConcurrentDictionary<string, ResAssetEntry>();
        private ConcurrentDictionary<Guid, ChunkAssetEntry> m_modifiedChunks = new ConcurrentDictionary<Guid, ChunkAssetEntry>();
        private ConcurrentDictionary<string, DbObject> m_modifiedFs = new ConcurrentDictionary<string, DbObject>();

        private ConcurrentDictionary<Sha1, ArchiveInfo> m_archiveData = new ConcurrentDictionary<Sha1, ArchiveInfo>();
        private int m_numArchiveEntries = 0;
        private int m_numTasks;
        private CancellationToken m_cancelToken;

        private CasDataInfo m_casData = new CasDataInfo();
        private static int s_chunksBundleHash = Fnv1.HashString("chunks"); // should not be used, only here to ignore old mods adding assets to it
        private Dictionary<int, Dictionary<int, Dictionary<uint, CatResourceEntry>>> m_resources = new Dictionary<int, Dictionary<int, Dictionary<uint, CatResourceEntry>>>();
        private string m_modDirName = "ModData";
        private string m_patchPath = "Patch";
        private bool m_hasPatchFolder = true;
        private bool m_hasUpdateFolder = true;
        private bool m_useAltSymLink = Config.Get<bool>("UseAltSymLink", false) && !WineSupport.IsWine;

        public ILogger Logger { get => m_logger; set => m_logger = value; }

        // [Fork] Build ModData in the Mod Manager: stops once ModData is written, without launching
        public bool BuildOnly { get; set; }
        public bool ForceRebuild { get; set; }
        public bool ModDataBuilt { get; private set; }

        // [Fork] Launch on the Load Profile window: CheckOnly only reports whether ModData needs building, NoBuild launches only when it doesn't
        public bool CheckOnly { get; set; }
        public bool NoBuild { get; set; }
        public bool NeedsBuild { get; private set; }

        // [DAI fix] asked with the mods that have hair only on LOD0 while the fix is off; true fixes them in this build
        public Func<List<string>, bool> AskDaiHairLodFix { get; set; }

        // [Fork] true only while ModData is half-written, so a cancel doesn't delete ModData that was untouched or finished
        public bool ModDataChanging { get; private set; }

        private void PrintLog(string modPackName)
        {
            // [Fork] dated file in Logs (was log.txt next to the exe), so Automatic Log Cleanup can delete old ones
            string path;
            FileStream stream;
            try
            {
                string folder = DiagnosticLog.LogsFolder;
                Directory.CreateDirectory(folder);
                path = Path.Combine(folder, $"ModDataBuild_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.txt");
                stream = new FileStream(path, FileMode.Create, FileAccess.Write);
            }
            catch (Exception ex)
            {
                App.Logger.LogWarning("ModData Build Log could not be written: {0}", ex.Message);
                return;
            }

            using (NativeWriter writer = new NativeWriter(stream))
            {
                try
                {
                    writer.WriteLine($"Frosty {App.FullVersion}");
                    writer.WriteLine($"{ProfilesLibrary.DisplayName}, pack '{modPackName}', {DateTime.Now}");
                    writer.WriteLine(string.Empty);

                    // [DAI fix] which meshes Fix Stretched Mod Outfits changed or had to leave
                    if (m_shadowRepairLog.Count > 0)
                    {
                        writer.WriteLine("Fix Stretched Mod Outfits:");
                        foreach (IGrouping<string, KeyValuePair<string, string>> mod in m_shadowRepairLog.GroupBy(l => l.Key).OrderBy(g => g.Key))
                        {
                            writer.WriteLine($"  {mod.Key}:");
                            foreach (string line in mod.Select(l => l.Value).OrderBy(l => l))
                            {
                                writer.WriteLine($"    - {line}");
                            }
                        }
                        writer.WriteLine(string.Empty);
                    }

                    // [DAV fix] which meshes Repair Blurry Mod Outfits changed or had to leave
                    if (m_depthRepairLog.Count > 0)
                    {
                        writer.WriteLine("Repair Blurry Mod Outfits:");
                        foreach (IGrouping<string, KeyValuePair<string, string>> mod in m_depthRepairLog.GroupBy(l => l.Key).OrderBy(g => g.Key))
                        {
                            writer.WriteLine($"  {mod.Key}:");
                            foreach (string line in mod.Select(l => l.Value).OrderBy(l => l))
                            {
                                writer.WriteLine($"    - {line}");
                            }
                        }
                        writer.WriteLine(string.Empty);
                    }

                    // [DAV fix] which meshes Fill Empty Mesh Parts changed or had to leave
                    if (m_emptyPartLog.Count > 0)
                    {
                        writer.WriteLine("Fill Empty Mesh Parts:");
                        foreach (IGrouping<string, KeyValuePair<string, string>> mod in m_emptyPartLog.GroupBy(l => l.Key).OrderBy(g => g.Key))
                        {
                            writer.WriteLine($"  {mod.Key}:");
                            foreach (string line in mod.Select(l => l.Value).OrderBy(l => l))
                            {
                                writer.WriteLine($"    - {line}");
                            }
                        }
                        writer.WriteLine(string.Empty);
                    }

                    if (m_addedSuperBundles.Count > 0)
                    {
                        writer.WriteLine("Added SuperBundles:");
                        foreach (string sb in m_addedSuperBundles)
                        {
                            writer.WriteLine($"  - {sb}");
                        }
                        writer.WriteLine(string.Empty);
                    }

                    if (m_modifiedSuperBundles.Count > 0)
                    {
                        writer.WriteLine("Modified SuperBundles:");
                        foreach (var kv in m_modifiedSuperBundles)
                        {
                            writer.WriteLine($"  {m_am.GetSuperBundle(kv.Key).Name}:");

                            List<Guid> sortedChunks = new List<Guid>(kv.Value.Modify.Chunks);
                            sortedChunks.Sort();

                            if (kv.Value.Modify.Chunks.Count > 0)
                            {
                                writer.WriteLine($"    Modified Chunks:");
                                foreach (Guid chunkId in sortedChunks)
                                {
                                    writer.WriteLine($"    - {chunkId}");
                                }
                            }

                            sortedChunks = new List<Guid>(kv.Value.Add.Chunks);
                            sortedChunks.Sort();

                            if (kv.Value.Add.Chunks.Count > 0)
                            {
                                writer.WriteLine($"    Added Chunks:");
                                foreach (Guid chunkId in sortedChunks)
                                {
                                    writer.WriteLine($"    - {chunkId}");
                                }
                            }
                        }
                        writer.WriteLine(string.Empty);
                    }

                    if (m_modifiedBundles.Count > 0)
                    {
                        Dictionary<int, string> bundleHashMap = new Dictionary<int, string>();
                        foreach (BundleEntry be in m_am.EnumerateBundles())
                        {
                            if (!bundleHashMap.ContainsKey(HashBundle(be)))
                                bundleHashMap.Add(HashBundle(be), be.Name);
                        }
                        writer.WriteLine("Modified Bundles:");

                        List<int> bundles = m_modifiedBundles.Keys.ToList();
                        bundles.Sort();

                        foreach (int hash in bundles)
                        {
                            var kv = m_modifiedBundles[hash];
                            writer.WriteLine($"  {(bundleHashMap.TryGetValue(hash, out string bundleName) ? bundleName : "chunks")}:");

                            if (kv.Modify.Ebx.Count > 0)
                            {
                                writer.WriteLine($"    Modified Ebx:");
                                List<string> sorted = new List<string>(kv.Modify.Ebx);
                                sorted.Sort();
                                foreach (string name in sorted)
                                {
                                    writer.WriteLine($"    - {name}");
                                }
                            }
                            if (kv.Add.Ebx.Count > 0)
                            {
                                writer.WriteLine($"    Added Ebx:");
                                List<string> sorted = new List<string>(kv.Add.Ebx);
                                sorted.Sort();
                                foreach (string name in sorted)
                                {
                                    writer.WriteLine($"    - {name}");
                                }
                            }

                            if (kv.Modify.Res.Count > 0)
                            {
                                writer.WriteLine($"    Modified Res:");
                                List<string> sorted = new List<string>(kv.Modify.Res);
                                sorted.Sort();
                                foreach (string name in sorted)
                                {
                                    writer.WriteLine($"    - {name}");
                                }
                            }
                            if (kv.Add.Res.Count > 0)
                            {
                                writer.WriteLine($"    Added Res:");
                                List<string> sorted = new List<string>(kv.Add.Res);
                                sorted.Sort();
                                foreach (string name in sorted)
                                {
                                    writer.WriteLine($"    - {name}");
                                }
                            }

                            if (kv.Modify.Chunks.Count > 0)
                            {
                                writer.WriteLine($"    Modified Chunks:");
                                List<Guid> sorted = new List<Guid>(kv.Modify.Chunks);
                                sorted.Sort();
                                foreach (Guid chunkId in sorted)
                                {
                                    writer.WriteLine($"    - {chunkId}");
                                }
                            }
                            if (kv.Add.Chunks.Count > 0)
                            {
                                writer.WriteLine($"    Added Chunks:");
                                List<Guid> sorted = new List<Guid>(kv.Add.Chunks);
                                sorted.Sort();
                                foreach (Guid chunkId in sorted)
                                {
                                    writer.WriteLine($"    - {chunkId}");
                                }
                            }
                        }
                        writer.WriteLine(string.Empty);
                    }
                }
                catch (Exception ex)
                {
                    writer.WriteLine(string.Empty);
                    writer.WriteLine($"Failed: {ex.Message}");
                }
            }
            App.Logger.Log("ModData Build Log saved to {0}", path);
        }

        // [Fork] the Detailed progress window: finished steps with their times, the current step and each running task
        private class ProgressDetails
        {
            private const int MaxLines = 32;
            // seven steps in all; "Applying mods" is the fifth and can list a task per CPU thread under it
            private const int StepCount = 7;
            private const int TaskStep = 5;

            private readonly ILoadingListLogger logger;
            private readonly int room;
            private readonly List<string> doneSteps = new List<string>();
            private readonly Stopwatch stepWatch = new Stopwatch();
            private readonly Stopwatch timer = Stopwatch.StartNew();
            private long lastUpdate = -1000;
            private string step;

            public ProgressDetails(ILogger inLogger, bool listsTasks)
            {
                if (Frosty.Core.Windows.ModManagerOptionsData.IsDetailedProgressView())
                    logger = inLogger as ILoadingListLogger;

                int tasks = Math.Min(WorkerPool.MaxThreads, MaxLines) + ((WorkerPool.MaxThreads > MaxLines) ? 1 : 0);
                room = Math.Max(StepCount, listsTasks ? TaskStep + tasks : 0);
            }

            public bool Due => logger != null && timer.ElapsedMilliseconds - lastUpdate >= 100;

            public void Begin(string name)
            {
                step = name;
                stepWatch.Restart();
                Show(null);
            }

            public void Done(string name, double seconds)
            {
                doneSteps.Add($"{name}  ({seconds:0.0}s)");
                step = null;
                Show(null);
            }

            public void Show(string state, IEnumerable<string> tasks = null)
            {
                if (logger == null)
                    return;
                lastUpdate = timer.ElapsedMilliseconds;

                List<string> lines = new List<string>(doneSteps);
                if (step != null)
                {
                    lines.Add((state != null) ? $"{step}  ({state}, {stepWatch.Elapsed.TotalSeconds:0.0}s)" : $"{step}  ({stepWatch.Elapsed.TotalSeconds:0.0}s)");

                    List<string> running = tasks?.Where(t => t != null).ToList() ?? new List<string>();
                    for (int i = 0; i < running.Count; i++)
                    {
                        if (i == MaxLines)
                        {
                            lines.Add($"    ... and {running.Count - i} more");
                            break;
                        }
                        lines.Add("    " + running[i]);
                    }
                }

                // blank lines up to the most that can show, so the window keeps one height
                while (lines.Count < room)
                    lines.Add("");

                logger.LogLoadingList(string.Join("\n", lines));
            }
        }

        private int m_lastProgress = -1;

        // [Fork] only tell the window when the bar moves by 0.1%, not once per file
        private void ReportProgress(int current, int total)
        {
            if (total > 0)
            {
                int permille = (int)(current * 1000L / total);
                if (Interlocked.Exchange(ref m_lastProgress, permille) != permille)
                    Logger.Log("progress:" + current / (float)total * 100d);
            }
        }

        private Dictionary<int, Dictionary<uint, CatResourceEntry>> LoadCatalog(string filename, out int catFileHash)
        {
            catFileHash = 0;
            string fullPath = m_fs.ResolvePath(filename);
            if (!File.Exists(fullPath))
                return null;

            catFileHash = Fnv1.HashString(fullPath.ToLower());
            Dictionary<int, Dictionary<uint, CatResourceEntry>> resources = new Dictionary<int, Dictionary<uint, CatResourceEntry>>();
            using (CatReader reader = new CatReader(new FileStream(fullPath, FileMode.Open, FileAccess.Read), m_fs.CreateDeobfuscator()))
            {
                for (int i = 0; i < reader.ResourceCount; i++)
                {
                    CatResourceEntry entry = reader.ReadResourceEntry();
                    if (!resources.ContainsKey(entry.ArchiveIndex))
                        resources.Add(entry.ArchiveIndex, new Dictionary<uint, CatResourceEntry>());
                    resources[entry.ArchiveIndex].Add(entry.Offset, entry);
                }
            }

            return resources;
        }

        private int HashBundle(BundleEntry bentry)
        {
            int hash = Fnv1.HashString(bentry.Name.ToLower());

            if (bentry.Name.Length == 8 && int.TryParse(bentry.Name, System.Globalization.NumberStyles.HexNumber, null, out int tmp))
                hash = tmp;

            return hash;
        }

        public class NullEntryException : Exception
        {
            public NullEntryException() : base() { }
        }

        // [Fork] archive ref counts are updated from several threads
        private readonly object archiveDataLock = new object();

        private void AddArchiveRef(Sha1 sha1, byte[] data)
        {
            lock (archiveDataLock)
            {
                if (!m_archiveData.TryAdd(sha1, new ArchiveInfo() { Data = data, RefCount = 1 }))
                    m_archiveData[sha1].RefCount++;
            }
        }

        private bool ReleaseArchiveRef(Sha1 sha1)
        {
            lock (archiveDataLock)
            {
                if (!m_archiveData.TryGetValue(sha1, out ArchiveInfo info))
                    return false;

                info.RefCount--;
                if (info.RefCount <= 0)
                    m_archiveData.TryRemove(sha1, out _);
                return true;
            }
        }

        // [DAI fix] DAI uses the 1.0.6.4 "chunks" pseudo-bundle; the superbundle route marked replaced chunks as deltas
        private static bool IsDai => ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition);

        private static bool DaiShadowRepairOn => Config.Get<bool>(Frosty.Core.Windows.DaiPatchVersionOptionsData.ShadowRepairKey, true, ConfigScope.Game);
        private static bool DaiHairLodFixOn => Config.Get<bool>(Frosty.Core.Windows.DaiPatchVersionOptionsData.HairLodKey, false, ConfigScope.Game);

        private static bool IsDav => ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard);
        private static bool DavCombineSwapModsOn => Config.Get<bool>(Frosty.Core.Windows.VeilguardOptionsData.CombineSwapModsKey, true);

        // 0 off, 1 repair the copies the mod has, 2 also fill copies a creator emptied on purpose
        private static int DavDepthRepairMode => Config.Get<int>(Frosty.Core.Windows.VeilguardOptionsData.DepthRepairKey, 0, ConfigScope.Game);
        private static bool DavFillListIdsOn => Config.Get<bool>(Frosty.Core.Windows.VeilguardOptionsData.FillListIdsKey, false, ConfigScope.Game);
        private static bool DavFillEmptyPartsOn => Config.Get<bool>(Frosty.Core.Windows.VeilguardOptionsData.FillEmptyPartsKey, true, ConfigScope.Game);

        // [DAV fix] set when two or more mods change the root description file, so their bundle lists are combined
        private SwapLibraryActionHandler m_swapLibrary;

        // [Fork] another Frosty version (e.g. the Frosty Linux Patch) writes mods.json in its own format, which stopped the launch
        private static List<ModInfo> ReadModsJson(string path)
        {
            try
            {
                List<ModInfo> mods = JsonConvert.DeserializeObject<List<ModInfo>>(File.ReadAllText(path));
                if (mods != null && !mods.Contains(null))
                    return mods;
            }
            catch (JsonException e)
            {
                DiagnosticLog.Log($"mods.json: {e.Message}");
            }
            return null;
        }

        // an option that changes what is written is part of the marker, so switching it rebuilds ModData once
        // [Fork] the marker also notes when mods.json was written, so ModData another Frosty version rebuilt is noticed
        private string ModsJsonStamp(string modDataPath)
        {
            FileInfo modsJson = new FileInfo(Path.Combine(modDataPath, m_patchPath, "mods.json"));
            return modsJson.Exists ? "mods.json " + modsJson.LastWriteTimeUtc.Ticks + " " + modsJson.Length : "";
        }

        private string ModDataMarker => DataVersions.ModDataVersion.ToString() + ((IsDai && !DaiShadowRepairOn) ? " shadow repair off" : "") + ((IsDai && DaiHairLodFixOn) ? " hair lods" : "") + ((IsDai && !DaiBundleLists.Enabled) ? " bundle edits not combined" : "") + ((IsDav && !DavCombineSwapModsOn) ? " swap mods not combined" : "") + ((IsDav && DavDepthRepairMode > 0) ? " depth repair on" : "") + ((IsDav && DavFillListIdsOn) ? " list ids filled" : "") + ((IsDav && !DavFillEmptyPartsOn) ? " empty mesh parts left" : "")
            + ((ProfilesLibrary.IsLoaded(ProfileVersion.NeedForSpeedUnbound) && Config.Get<bool>("DisableShaderCacheSymLink", false)) ? " no shader cache" : "") // [NFSU fix]
            + (BattlefrontModelMemory.Enabled ? BattlefrontModelMemory.Marker(m_fs.BasePath) : "");

        // [Fork] a hash per kind of what the mods change, in any order, so Rebuild can tell whether the old ModData was different
        private string ContentStamp()
        {
            ulong ebx = 0, res = 0, chunks = 0, bundles = 0, initfs = 0;
            foreach (EbxAssetEntry entry in m_modifiedEbx.Values)
                ebx += StampHash($"{entry.Name} {entry.Sha1}", 0);
            foreach (ResAssetEntry entry in m_modifiedRes.Values)
                res += StampHash($"{entry.Name} {entry.Sha1} {entry.ResType} {entry.ResRid} {(entry.ResMeta != null ? BitConverter.ToString(entry.ResMeta) : "")}", 0);
            foreach (ChunkAssetEntry entry in m_modifiedChunks.Values)
                chunks += StampHash($"{entry.Id} {entry.Sha1} {entry.H32} {entry.FirstMip} {entry.LogicalOffset} {entry.LogicalSize} {entry.RangeStart} {entry.RangeEnd}", 0);

            foreach (ModBundleInfo bundle in m_modifiedBundles.Values.Concat(m_modifiedSuperBundles.Values))
            {
                int kind = 0;
                foreach (ModBundleInfo.ModBundleAction action in new[] { bundle.Add, bundle.Remove, bundle.Modify })
                {
                    ulong seed = ((ulong)(uint)bundle.Name << 8) + (ulong)kind++ * 4;
                    foreach (string name in action.Ebx)
                        bundles += StampHash(name, seed);
                    foreach (string name in action.Res)
                        bundles += StampHash(name, seed + 1);
                    foreach (Guid id in action.Chunks)
                        bundles += StampHash(id.ToString(), seed + 2);
                }
            }
            foreach (KeyValuePair<int, HashSet<string>> added in m_addedBundles)
            {
                foreach (string name in added.Value)
                    bundles += StampHash(name, ((ulong)(uint)added.Key << 8) + 255);
            }

            using (DbWriter writer = new DbWriter(new MemoryStream()))
            {
                foreach (KeyValuePair<string, DbObject> file in m_modifiedFs)
                    initfs += StampHash($"{file.Key} {Utils.GenerateSha1(writer.WriteDbObject("", file.Value))}", 0);
            }

            return $"ebx:{ebx:x16} res:{res:x16} chunks:{chunks:x16} bundles:{bundles:x16} initfs:{initfs:x16}";
        }

        // path, size and time of the files Frosty wrote
        private string WrittenFilesStamp(string modDataPath)
        {
            ulong files = 0;
            foreach (FileInfo fi in WrittenFiles(modDataPath, out _))
            {
                if (s_gameDataFiles.Contains(fi.Extension.ToLowerInvariant()) || fi.Name.Equals("initfs_win32", StringComparison.OrdinalIgnoreCase))
                {
                    fi.Refresh();
                    files += StampHash($"{fi.FullName.Substring(modDataPath.Length).ToLowerInvariant()} {fi.Length} {fi.LastWriteTimeUtc.Ticks}", 0);
                }
            }
            return $"files:{files:x16}";
        }

        private static readonly string[] s_gameDataFiles = { ".cas", ".cat", ".toc", ".sb" };

        private static ulong StampHash(string text, ulong seed)
        {
            ulong hash = 0xcbf29ce484222325 ^ seed;
            hash *= 0x100000001b3;
            foreach (char c in text)
                hash = (hash ^ c) * 0x100000001b3;
            hash ^= hash >> 32;
            hash *= 0x9fb21c651e98df25;
            return hash ^ (hash >> 32);
        }

        // never stops a build: without stamps the next Rebuild just can't compare
        private string ReadStamp(Func<string> stamp)
        {
            try
            {
                return stamp();
            }
            catch (Exception e)
            {
                DiagnosticLog.Log($"ModData comparison skipped: {e.Message}");
                return "";
            }
        }

        private void LogRebuildResult(string[] oldMarker, string oldFiles, string newContent)
        {
            // a question during the build can turn an option on
            if (oldMarker[0].Trim() != ModDataMarker)
            {
                App.Logger.Log("Rebuild: an option that changes ModData was changed during this build");
                return;
            }

            if (oldMarker.Length < 4 || oldMarker[2] == "" || oldMarker[3] == "" || oldFiles == "" || newContent == "")
            {
                App.Logger.Log("Rebuild: the old ModData can't be compared with the new one. It was made before Mod Manager 1.9, or its files couldn't be read");
                return;
            }

            string[] different = newContent.Split(' ').Except(oldMarker[2].Split(' ')).Select(part => part.Split(':')[0]).ToArray();
            if (different.Length > 0)
                App.Logger.LogWarning("Rebuild: the old ModData was different ({0}), even though it counted as up to date. Please report this together with this log", string.Join(", ", different));
            else if (oldMarker[3] != oldFiles)
                App.Logger.Log("Rebuild: files in the old ModData were changed, replaced or deleted after Frosty made them, the rebuild put them right");
            else
                App.Logger.Log("Rebuild: no difference found between the old ModData and the new one");
        }

        private void AddChunkSuperBundles(ChunkAssetEntry chunkEntry, HashSet<int> bundles, List<int> superBundles)
        {
            if (IsDai)
                bundles.Add(s_chunksBundleHash);
            else
                superBundles.AddRange(chunkEntry.SuperBundles);
        }

        private void AddToChunksBundle(Guid id, bool isAdded)
        {
            m_modifiedBundles.TryAdd(s_chunksBundleHash, new ModBundleInfo() { Name = s_chunksBundleHash });
            ModBundleInfo chunksBundle = m_modifiedBundles[s_chunksBundleHash];
            if (isAdded)
                chunksBundle.Add.AddChunk(id);
            else
                chunksBundle.Modify.AddChunk(id);
        }

        // [Fork] a file saved by a plugin this game doesn't load (e.g. Dead Space text from another Frosty) stays vanilla instead of crashing
        private void WarnNoHandler(IResourceContainer fmod, BaseModResource resource)
        {
            string mod = (fmod as IFrostyMod)?.ModDetails?.Title ?? "A mod";
            App.Logger.LogWarning("{0}: {1} was saved by a plugin that isn't loaded for this game, so it is left unchanged", mod, resource.Name);
        }

        private bool IsGameCopy(AssetEntry plain, AssetEntry original)
        {
            return original != null && (plain.Sha1 == original.Sha1 || (original.Sha1 == Sha1.Zero && plain.Sha1 == Utils.GenerateSha1(NativeReader.ReadInStream(m_am.GetRawStream(original)))));
        }

        // [Fork] an earlier mod that only adds the game's file to more bundles leaves a plain copy of it, which an edit takes the place of
        private bool CanEditOver(AssetEntry plain, AssetEntry original, bool hasHandler, IResourceContainer fmod, BaseModResource resource)
        {
            if (!hasHandler)
            {
                WarnNoHandler(fmod, resource);
                return false;
            }

            if (IsGameCopy(plain, original))
                return true;

            App.Logger.LogWarning("{0}: an earlier mod has its own full version of {1}, so this mod's edits to it are left out", (fmod as IFrostyMod)?.ModDetails?.Title ?? "A mod", resource.Name);
            return false;
        }

        private void ProcessModResources(IResourceContainer fmod)
        {
            // Bundle whitelist may not contain the chunk bundle. This adds it to prevent issues
            if (App.WhitelistedBundles.Count != 0)
            {
                App.WhitelistedBundles.Add(s_chunksBundleHash);
            }

            // [Fork] handlers finish in any order, so what they add is put in name order
            List<BaseModResource> resources = ((fmod is RuntimeResources) ? fmod.Resources.OrderBy(r => r.Name, StringComparer.Ordinal) : fmod.Resources).ToList();
            Tuple<HashSet<int>, List<int>, List<int>>[] bundleLists = new Tuple<HashSet<int>, List<int>, List<int>>[resources.Count];

            WorkerPool.For(resources.Count, index =>
            {
                BaseModResource resource = resources[index];

                // pull existing bundles from asset manager
                HashSet<int> bundles = new HashSet<int>();

                // get superbundles which have modified chunks
                List<int> superBundles = new List<int>();

                // get superbundles which have added chunks
                List<int> addedSuperBundles = new List<int>();

                if (resource.Type == ModResourceType.Ebx)
                {
                    if (resource.IsModified || !m_modifiedEbx.ContainsKey(resource.Name))
                    {
                        bool combineSwap = m_swapLibrary != null && resource.IsModified && !resource.HasHandler && SwapLibraryActionHandler.IsDescription(resource.Name);
                        if (resource.HasHandler || combineSwap)
                        {
                            HandlerExtraData extraData;
                            byte[] data = fmod.GetResourceData(resource);

                            if (m_modifiedEbx.TryGetValue(resource.Name, out EbxAssetEntry plain) && !(plain.ExtraData is HandlerExtraData))
                            {
                                // [DAV fix] swap mods replace any plain copy, as a later plain copy would have done
                                if (!combineSwap && !CanEditOver(plain, m_am.GetEbxEntry(resource.Name), App.PluginManager.GetCustomHandler((uint)resource.Handler) != null, fmod, resource))
                                    goto label_add_bundles;

                                ReleaseArchiveRef(plain.Sha1);
                                if (m_modifiedEbx.TryRemove(resource.Name, out _))
                                    m_numArchiveEntries--;
                            }

                            if (m_modifiedEbx.TryGetValue(resource.Name, out EbxAssetEntry entry))
                            {
                                extraData = (HandlerExtraData)entry.ExtraData;
                            }
                            else
                            {
                                entry = new EbxAssetEntry();
                                extraData = new HandlerExtraData();

                                resource.FillAssetEntry(entry);
                                // the rest of the chunk will be populated via the handler

                                IModCustomActionHandler handler = combineSwap ? (IModCustomActionHandler)m_swapLibrary : App.PluginManager.GetCustomHandler((uint)resource.Handler);
                                if (handler == null)
                                {
                                    WarnNoHandler(fmod, resource);
                                    return;
                                }
                                extraData.Handler = handler;

                                // add in existing bundles
                                var ebxEntry = m_am.GetEbxEntry(resource.Name);
                                if (ebxEntry == null)
                                {
                                    App.Logger.LogWarning("{0}: {1} isn't in this game, so the mod's edits to it are left out", (fmod as IFrostyMod)?.ModDetails?.Title ?? "A mod", resource.Name);
                                    return;
                                }
                                foreach (int bid in ebxEntry.Bundles)
                                {
                                    bundles.Add(HashBundle(m_am.GetBundleEntry(bid)));
                                }

                                entry.ExtraData = extraData;
                                m_modifiedEbx.TryAdd(resource.Name, entry);
                            }

                            // merge new and old data together
                            if (extraData != null)
                                extraData.Data = extraData.Handler.Load(extraData.Data, data);
                        }
                        else
                        {
                            if (m_modifiedEbx.TryGetValue(resource.Name, out EbxAssetEntry existingEntry))
                            {
                                if (existingEntry.ExtraData != null)
                                    goto label_add_bundles;
                                if (existingEntry.Sha1 == resource.Sha1)
                                    goto label_add_bundles;

                                // [Fork] thread-safe
                                if (!ReleaseArchiveRef(existingEntry.Sha1))
                                {
                                    return;
                                }

                                m_modifiedEbx.TryRemove(resource.Name, out _);
                                m_numArchiveEntries--;
                            }

                            EbxAssetEntry entry = new EbxAssetEntry();
                            resource.FillAssetEntry(entry);

                            byte[] data = fmod.GetResourceData(resource);
                            var ebxEntry = m_am.GetEbxEntry(resource.Name);
                            NoteAreaFile(entry, data);
                            NoteEbxMod(entry, data);

                            if (data == null)
                            {
                                try
                                {
                                    data = NativeReader.ReadInStream(m_am.GetRawStream(ebxEntry));
                                }
                                catch (System.NullReferenceException)
                                {
                                    throw new NullEntryException();
                                }

                                entry.Sha1 = ebxEntry.Sha1;
                                entry.OriginalSize = ebxEntry.OriginalSize;
                            }
                            else if (ebxEntry != null)
                            {
                                // add in existing bundles
                                foreach (int bid in ebxEntry.Bundles)
                                {
                                    bundles.Add(HashBundle(m_am.GetBundleEntry(bid)));
                                }
                            }

                            entry.Size = data.Length;

                            m_modifiedEbx.TryAdd(entry.Name, entry);
                            AddArchiveRef(entry.Sha1, data); // [Fork] thread-safe
                            m_numArchiveEntries++;
                        }
                    }
                }
                else if (resource.Type == ModResourceType.Res)
                {
                    if (resource.IsModified || !m_modifiedRes.ContainsKey(resource.Name))
                    {
                        if (resource.HasHandler)
                        {
                            HandlerExtraData extraData;

                            byte[] data = fmod.GetResourceData(resource);

                            object fullVersion = null;
                            if (m_modifiedRes.TryGetValue(resource.Name, out ResAssetEntry plain) && !(plain.ExtraData is HandlerExtraData))
                            {
                                ResAssetEntry gameEntry = m_am.GetResEntry(resource.Name);
                                ICustomActionHandler plainHandler = App.PluginManager.GetCustomHandler((ResourceType)plain.ResType);
                                if (plainHandler is IFullVersionHandler fullHandler && gameEntry != null && !IsGameCopy(plain, gameEntry) && m_archiveData.TryGetValue(plain.Sha1, out ArchiveInfo plainInfo))
                                    fullVersion = fullHandler.LoadFullVersion(null, plain, plainInfo.Data);
                                else if (!CanEditOver(plain, gameEntry, plainHandler != null, fmod, resource))
                                    goto label_add_bundles;

                                ReleaseArchiveRef(plain.Sha1);
                                if (m_modifiedRes.TryRemove(resource.Name, out _))
                                    m_numArchiveEntries--;
                            }

                            if (m_modifiedRes.TryGetValue(resource.Name, out ResAssetEntry entry))
                            {
                                extraData = (HandlerExtraData)entry.ExtraData;
                            }
                            else
                            {
                                entry = new ResAssetEntry();
                                extraData = new HandlerExtraData();

                                resource.FillAssetEntry(entry);
                                // the rest of the chunk will be populated via the handler

                                ICustomActionHandler handler = App.PluginManager.GetCustomHandler((ResourceType)entry.ResType);
                                if (handler == null)
                                {
                                    WarnNoHandler(fmod, resource);
                                    return;
                                }
                                extraData.Handler = handler;
                                extraData.Data = fullVersion;

                                // add in existing bundles
                                var resEntry = m_am.GetResEntry(resource.Name);
                                if (resEntry == null)
                                {
                                    App.Logger.LogWarning("{0}: {1} isn't in this game, so the mod's edits to it are left out", (fmod as IFrostyMod)?.ModDetails?.Title ?? "A mod", resource.Name);
                                    return;
                                }
                                foreach (int bid in resEntry.Bundles)
                                {
                                    bundles.Add(HashBundle(m_am.GetBundleEntry(bid)));
                                }

                                entry.ExtraData = extraData;
                                m_modifiedRes.TryAdd(resource.Name, entry);
                            }

                            // merge new and old data together
                            if (extraData != null)
                                extraData.Data = extraData.Handler.Load(extraData.Data, data);
                        }
                        else
                        {
                            if (m_modifiedRes.TryGetValue(resource.Name, out ResAssetEntry existingEntry))
                            {
                                if (existingEntry.ExtraData is HandlerExtraData edits && edits.Handler is IFullVersionHandler fullHandler && fmod.GetResourceData(resource) is byte[] fullData)
                                {
                                    ResAssetEntry fullEntry = new ResAssetEntry();
                                    resource.FillAssetEntry(fullEntry);
                                    edits.Data = fullHandler.LoadFullVersion(edits.Data, fullEntry, fullData);
                                }
                                if (existingEntry.ExtraData != null)
                                    goto label_add_bundles;
                                if (existingEntry.Sha1 == resource.Sha1)
                                    goto label_add_bundles;

                                // [Fork] thread-safe
                                if (!ReleaseArchiveRef(existingEntry.Sha1))
                                {
                                    return;
                                }

                                m_modifiedRes.TryRemove(resource.Name, out _);
                                m_numArchiveEntries--;
                            }

                            ResAssetEntry entry = new ResAssetEntry();
                            resource.FillAssetEntry(entry);

                            byte[] data = fmod.GetResourceData(resource);
                            var resEntry = m_am.GetResEntry(resource.Name);

                            if (data == null)
                            {
                                try
                                {
                                    data = NativeReader.ReadInStream(m_am.GetRawStream(resEntry));
                                }
                                catch (System.NullReferenceException)
                                {
                                    throw new NullEntryException();
                                }

                                entry.Sha1 = resEntry.Sha1;
                                entry.OriginalSize = resEntry.OriginalSize;
                                entry.ResMeta = resEntry.ResMeta;
                                entry.ResRid = resEntry.ResRid;
                                entry.ResType = resEntry.ResType;
                            }
                            else if (resEntry != null)
                            {
                                // add in existing bundles
                                foreach (int bid in resEntry.Bundles)
                                {
                                    bundles.Add(HashBundle(m_am.GetBundleEntry(bid)));
                                }
                            }

                            entry.Size = data.Length;

                            m_modifiedRes.TryAdd(entry.Name, entry);
                            NoteMeshMod(entry);
                            AddArchiveRef(entry.Sha1, data); // [Fork] thread-safe
                            m_numArchiveEntries++;
                        }
                    }
                }
                else if (resource.Type == ModResourceType.Chunk)
                {
                    Guid guid = new Guid(resource.Name);
                    if (resource.IsModified || !m_modifiedChunks.ContainsKey(guid))
                    {
                        if (resource.HasHandler)
                        {
                            HandlerExtraData extraData;
                            byte[] data = fmod.GetResourceData(resource);

                            if (m_modifiedChunks.TryGetValue(guid, out ChunkAssetEntry plain) && !(plain.ExtraData is HandlerExtraData))
                            {
                                bool hasHandler = (uint)resource.Handler == 0xBD9BFB65 || App.PluginManager.GetCustomHandler((uint)resource.Handler) != null;
                                if (!CanEditOver(plain, m_am.GetChunkEntry(guid), hasHandler, fmod, resource))
                                    goto label_add_bundles;

                                ReleaseArchiveRef(plain.Sha1);
                                if (m_modifiedChunks.TryRemove(guid, out _))
                                    m_numArchiveEntries--;
                            }

                            if (m_modifiedChunks.TryGetValue(guid, out ChunkAssetEntry entry))
                            {
                                extraData = (HandlerExtraData)entry.ExtraData;
                            }
                            else
                            {
                                entry = new ChunkAssetEntry();
                                extraData = new HandlerExtraData();

                                entry.Id = guid;
                                // the rest of the chunk will be populated via the handler

                                if ((uint)resource.Handler == 0xBD9BFB65)
                                {
                                    // hack to ensure handler for legacy assets is set properly
                                    extraData.Handler = new Frosty.Core.Handlers.LegacyCustomActionHandler();
                                }
                                else
                                {
                                    ICustomActionHandler handler = App.PluginManager.GetCustomHandler((uint)resource.Handler);
                                    if (handler == null)
                                    {
                                        WarnNoHandler(fmod, resource);
                                        return;
                                    }
                                    extraData.Handler = handler;
                                }

                                // add in existing bundles
                                var chunkEntry = m_am.GetChunkEntry(guid);
                                foreach (int bid in chunkEntry.Bundles)
                                {
                                    bundles.Add(HashBundle(m_am.GetBundleEntry(bid)));
                                }

                                // add in existing superbundles
                                AddChunkSuperBundles(chunkEntry, bundles, superBundles);

                                entry.ExtraData = extraData;
                                m_modifiedChunks.TryAdd(guid, entry);
                            }

                            // merge new and old data together
                            extraData.Data = extraData.Handler.Load(extraData.Data, data);
                        }
                        else
                        {
                            if (m_modifiedChunks.TryGetValue(guid, out ChunkAssetEntry existingEntry))
                            {
                                if (existingEntry.ExtraData != null)
                                    goto label_add_bundles;
                                if (existingEntry.Sha1 == resource.Sha1)
                                    goto label_add_bundles;

                                // [Fork] thread-safe
                                if (!ReleaseArchiveRef(existingEntry.Sha1))
                                {
                                    return;
                                }

                                m_modifiedChunks.TryRemove(guid, out _);
                                m_numArchiveEntries--;
                            }

                            ChunkAssetEntry entry = new ChunkAssetEntry();
                            resource.FillAssetEntry(entry);

                            byte[] data = fmod.GetResourceData(resource);
                            var chunkEntry = m_am.GetChunkEntry(guid);

                            if (data == null)
                            {
                                try
                                {
                                    data = NativeReader.ReadInStream(m_am.GetRawStream(chunkEntry));
                                }
                                catch (System.NullReferenceException)
                                {
                                    throw new NullEntryException();
                                }

                                entry.Sha1 = (chunkEntry.Sha1 == Sha1.Zero) ? Utils.GenerateSha1(data) : chunkEntry.Sha1;
                                entry.OriginalSize = chunkEntry.OriginalSize;
                                entry.LogicalSize = chunkEntry.LogicalSize;
                                entry.LogicalOffset = chunkEntry.LogicalOffset;
                                entry.RangeStart = chunkEntry.RangeStart;
                                entry.RangeEnd = chunkEntry.RangeEnd;

                                if (chunkEntry.LogicalOffset != 0 && chunkEntry.RangeStart == 0)
                                {
                                    // need to calculate range start, since manifest bundle layouts don't store it directly
                                    // however it is used to store chunk portions in bundles
                                    // @todo: Move to mod export

                                    using (NativeReader reader = new NativeReader(new MemoryStream(data)))
                                    {
                                        long uncompressedSize = entry.LogicalOffset + entry.LogicalSize;
                                        long uncompressedBundledSize = (entry.LogicalOffset & 0xFFFF) | entry.LogicalSize;
                                        long logicalOffset = uncompressedSize - uncompressedBundledSize;
                                        uint size = 0;

                                        while (true)
                                        {
                                            int decompressedSize = reader.ReadInt(Endian.Big);
                                            ushort compressionType = reader.ReadUShort();
                                            int bufferSize = reader.ReadUShort(Endian.Big);

                                            int flags = ((compressionType & 0xFF00) >> 8);

                                            if ((flags & 0x0F) != 0)
                                                bufferSize = ((flags & 0x0F) << 0x10) + bufferSize;
                                            if ((decompressedSize & 0xFF000000) != 0)
                                                decompressedSize &= 0x00FFFFFF;

                                            logicalOffset -= decompressedSize;
                                            if (logicalOffset < 0)
                                                break;

                                            compressionType = (ushort)(compressionType & 0x7F);
                                            if (compressionType == 0x00)
                                                bufferSize = decompressedSize;

                                            size += (uint)(bufferSize + 8);
                                            reader.Position += bufferSize;
                                        }

                                        entry.RangeStart = size;
                                        entry.RangeEnd = (uint)data.Length;
                                    }
                                }

                                if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5))
                                {
                                    if (m_fs.GetManifestChunk(chunkEntry.Id) != null)
                                    {
                                        entry.TocChunkSpecialHack = true;
                                        if (chunkEntry.Bundles.Count == 0)
                                        {
                                            resource.ClearAddedBundles();
                                        }
                                    }
                                }
                            }
                            else if (chunkEntry != null)
                            {
                                // add in existing bundles
                                foreach (int bid in chunkEntry.Bundles)
                                {
                                    bundles.Add(HashBundle(m_am.GetBundleEntry(bid)));
                                }

                                // add in existing superbundles
                                AddChunkSuperBundles(chunkEntry, bundles, superBundles);
                            }
                            else if (!resource.IsAdded && !IsDai)
                            {
                                // old mods had their IsAdded flag overridden so we have to manually set the flag and add it to chunks superbundles
                                resource.IsAdded = true;
                                foreach (var superBundle in m_am.EnumerateSuperBundles())
                                {
                                    // StandardModExecutor.cs had hack with "chunks" and FifaModExecutor.cs had hack with globals.toc 
                                    if (superBundle.Name.Contains("chunks") || superBundle.Name.Equals("Win32/globals", StringComparison.OrdinalIgnoreCase) || superBundle.Name.Equals("<none>"))
                                    {
                                        addedSuperBundles.Add(m_am.GetSuperBundleId(superBundle));
                                    }
                                }
                            }

                            // add in added superbundles
                            addedSuperBundles.AddRange(entry.AddedSuperBundles);

                            entry.Size = data.Length;

                            m_modifiedChunks.TryAdd(guid, entry);
                            AddArchiveRef(entry.Sha1, data); // [Fork] thread-safe
                            m_numArchiveEntries++;
                        }
                    }
                    else
                    {
                        if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5))
                        {
                            var chunkEntry = m_am.GetChunkEntry(guid);
                            var entry = m_modifiedChunks[guid];

                            if (m_fs.GetManifestChunk(chunkEntry.Id) != null)
                            {
                                entry.TocChunkSpecialHack = true;
                                if (chunkEntry.Bundles.Count == 0)
                                    resource.ClearAddedBundles();
                            }
                        }
                    }
                }
                else if (resource.Type == ModResourceType.FsFile)
                {
                    DbObject fileStub;
                    using (DbReader reader = new DbReader(new MemoryStream(fmod.GetResourceData(resource)), null))
                    {
                        fileStub = reader.ReadDbObject();
                    }

                    if (!m_modifiedFs.ContainsKey(resource.Name))
                    {
                        m_modifiedFs.TryAdd(resource.Name, null);
                    }

                    m_modifiedFs[resource.Name] = fileStub;
                }

                label_add_bundles:
                bundleLists[index] = Tuple.Create(bundles, superBundles, addedSuperBundles);
            });

            // [Fork] one file after the other, so every build lists added files in the same order
            for (int i = 0; i < resources.Count; i++)
            {
                if (bundleLists[i] == null)
                    continue;

                BaseModResource resource = resources[i];
                List<int> addedSuperBundles = bundleLists[i].Item3;

                if (resource.Type == ModResourceType.Bundle)
                {
                    BundleEntry bEntry = new BundleEntry();
                    resource.FillAssetEntry(bEntry);

                    m_addedBundles.TryAdd(bEntry.SuperBundleId, new HashSet<string>());
                    m_addedBundles[bEntry.SuperBundleId].Add(bEntry.Name);
                }

                // modified bundle actions (these are pulled from the asset manager during applying)
                foreach (int bundleHash in bundleLists[i].Item1)
                {
                    // Skips bundle if the whitelist has more than one element and doesn't contain the bundle hash
                    if (App.WhitelistedBundles.Count != 0 && !App.WhitelistedBundles.Contains(bundleHash))
                    {
                        continue;
                    }

                    ModBundleInfo modBundle = GetBundleInfo(m_modifiedBundles, bundleHash);
                    switch (resource.Type)
                    {
                        case ModResourceType.Ebx: modBundle.Modify.AddEbx(resource.Name); break;
                        case ModResourceType.Res: modBundle.Modify.AddRes(resource.Name); break;
                        case ModResourceType.Chunk: modBundle.Modify.AddChunk(new Guid(resource.Name)); break;
                    }
                }

                // add bundle actions (these are stored in the mod)
                foreach (int bundleHash in resource.AddedBundles)
                {
                    // Skips bundle if the whitelist has more than one element and doesn't contain the bundle hash
                    // [DAI fix] DAI keeps the mod's own "chunks" actions, as 1.0.6.4 did
                    if ((App.WhitelistedBundles.Count != 0 && !App.WhitelistedBundles.Contains(bundleHash)) || (bundleHash == s_chunksBundleHash && !IsDai))
                    {
                        continue;
                    }

                    ModBundleInfo modBundle = GetBundleInfo(m_modifiedBundles, bundleHash);
                    switch (resource.Type)
                    {
                        case ModResourceType.Ebx: modBundle.Add.AddEbx(resource.Name); break;
                        case ModResourceType.Res: modBundle.Add.AddRes(resource.Name); break;
                        case ModResourceType.Chunk: modBundle.Add.AddChunk(new Guid(resource.Name)); break;
                    }
                }

                // modified superbundle actions (these are pulled from the asset manager during applying)
                foreach (int superBundleId in bundleLists[i].Item2)
                {
                    ModBundleInfo modBundle = GetBundleInfo(m_modifiedSuperBundles, superBundleId);

                    modBundle.Modify.AddChunk(new Guid(resource.Name));
                }

                // add superbundle actions (these are stored in the mod)
                if (IsDai && addedSuperBundles.Count > 0 && resource.Type == ModResourceType.Chunk)
                {
                    AddToChunksBundle(new Guid(resource.Name), true);
                    addedSuperBundles.Clear();
                }

                foreach (int superBundleId in addedSuperBundles)
                {
                    ModBundleInfo modBundle = GetBundleInfo(m_modifiedSuperBundles, superBundleId);

                    modBundle.Add.AddChunk(new Guid(resource.Name));
                }

                bundleLists[i] = null;
            }
        }

        private static ModBundleInfo GetBundleInfo(ConcurrentDictionary<int, ModBundleInfo> bundles, int id)
        {
            if (!bundles.TryGetValue(id, out ModBundleInfo bundle))
                bundle = bundles.GetOrAdd(id, new ModBundleInfo() { Name = id });
            return bundle;
        }

        private void ProcessLegacyModResources(string modPath)
        {
            DbObject mod = null;
            using (DbReader reader = new DbReader(new FileStream(modPath, FileMode.Open, FileAccess.Read), null))
                mod = reader.ReadDbObject();

            string magic = mod.GetValue<string>("magic");
            int ver = int.Parse(magic.Replace("FBMODV", ""));
            bool isConvertedDaimod = IsDai && mod.GetValue<string>("description", "").StartsWith("(Converted from .daimod)");

            DbObject resourceList = mod.GetValue<DbObject>("resources");
            List<DbObject> resources = new List<DbObject>();
            foreach (DbObject resource in resourceList)
                resources.Add(resource);
            LegacyResourceData[] resourceData = ReadLegacyResourceData(modPath, resources);
            if (resourceData.Any(d => d != null && d.Buffer == null))
            {
                App.Logger.LogWarning("{0} was left out: its .archive file is missing from the Mods folder. Install the mod again to get it back", Path.GetFileName(modPath));
                return;
            }

            HashSet<int> sharedChunks = new HashSet<int>();
            HashSet<int> keptGameChunks = new HashSet<int>();
            Dictionary<int, HashSet<int>> textureGameBundles = new Dictionary<int, HashSet<int>>();
            if (isConvertedDaimod)
                DaiReuseGameChunkIds(resources, resourceData, sharedChunks, keptGameChunks, textureGameBundles);

            // obtain bundles to modify
            HashSet<int> modifiedIds = new HashSet<int>();
            HashSet<Tuple<int, int>> listedActions = new HashSet<Tuple<int, int>>();
            Dictionary<int, int> leftOut = new Dictionary<int, int>();
            foreach (DbObject action in mod.GetValue<DbObject>("actions"))
            {
                int bundle = Fnv1.HashString(action.GetValue<string>("bundle").ToLower());
                string actionType = action.GetValue<string>("type");
                int resourceId = action.GetValue<int>("resourceId");

                if (actionType == "remove" && keptGameChunks.Contains(resourceId))
                    continue;

                // [DAI fix] a bundle without the game's texture would get the header but no data, which crashes the game
                if (bundle != s_chunksBundleHash && textureGameBundles.TryGetValue(resourceId, out HashSet<int> gameBundles) && !gameBundles.Contains(bundle))
                {
                    leftOut[resourceId] = leftOut.TryGetValue(resourceId, out int count) ? count + 1 : 1;
                    continue;
                }

                if (actionType == "add" && sharedChunks.Contains(resourceId) && bundle != s_chunksBundleHash)
                    actionType = "modify";

                if (bundle == s_chunksBundleHash && !IsDai)
                {
                    continue;
                }

                if (!m_modifiedBundles.ContainsKey(bundle))
                    m_modifiedBundles.TryAdd(bundle, new ModBundleInfo() { Name = bundle });

                ModBundleInfo modBundle = m_modifiedBundles[bundle];
                DbObject resource = resourceList[resourceId] as DbObject;

                listedActions.Add(Tuple.Create(bundle, resourceId));
                if (actionType == "modify" && bundle != s_chunksBundleHash)
                    modifiedIds.Add(resourceId);

                string resName = resource.GetValue<string>("name");
                string resType = resource.GetValue<string>("type");

                if (actionType == "modify")
                {
                    switch (resType)
                    {
                        case "ebx": modBundle.Modify.Ebx.Add(resName); break;
                        case "res": modBundle.Modify.Res.Add(resName); break;
                        case "chunk": modBundle.Modify.Chunks.Add(new Guid(resName)); break;
                    }
                }
                else if (actionType == "add")
                {
                    switch (resType)
                    {
                        case "ebx": modBundle.Add.Ebx.Add(resName); break;
                        case "res": modBundle.Add.Res.Add(resName); break;
                        case "chunk": modBundle.Add.Chunks.Add(new Guid(resName)); break;
                    }
                }
                else if (actionType == "remove")
                {
                    switch (resType)
                    {
                        case "ebx": modBundle.Remove.Ebx.Add(resName); break;
                        case "res": modBundle.Remove.Res.Add(resName); break;
                        case "chunk": modBundle.Remove.Chunks.Add(new Guid(resName)); break;
                    }
                }
            }

            foreach (KeyValuePair<int, int> skipped in leftOut)
            {
                DbObject resource = resourceList[skipped.Key] as DbObject;
                if (resource.GetValue<string>("type") == "res")
                    DiagnosticLog.Log($"Textures: {resource.GetValue<string>("name")} from '{Path.GetFileName(modPath)}' left out of {skipped.Value} bundle(s) the game doesn't keep it in");
            }

            // [DAI fix] old mods and converted .daimods list only the bundles their author knew, which leaves out DLC areas
            if (IsDai)
            {
                foreach (int resourceId in modifiedIds)
                {
                    DbObject resource = resourceList[resourceId] as DbObject;
                    string resName = resource.GetValue<string>("name");
                    string resType = resource.GetValue<string>("type");

                    AssetEntry original = null;
                    switch (resType)
                    {
                        case "ebx": original = m_am.GetEbxEntry(resName); break;
                        case "res": original = m_am.GetResEntry(resName); break;
                        case "chunk": original = m_am.GetChunkEntry(new Guid(resName)); break;
                    }
                    if (original == null)
                        continue;

                    foreach (int bid in original.Bundles)
                    {
                        int bundle = HashBundle(m_am.GetBundleEntry(bid));
                        if (listedActions.Contains(Tuple.Create(bundle, resourceId)))
                            continue;

                        ModBundleInfo modBundle = m_modifiedBundles.GetOrAdd(bundle, new ModBundleInfo() { Name = bundle });
                        switch (resType)
                        {
                            case "ebx": modBundle.Modify.AddEbx(resName); break;
                            case "res": modBundle.Modify.AddRes(resName); break;
                            case "chunk": modBundle.Modify.AddChunk(new Guid(resName)); break;
                        }
                    }
                }

                DaiCarryMeshChunks(resources, resourceData, modifiedIds, listedActions);
            }

            // [MEA fix] old mods store whole texture chunks; split them at the header's first mip like the importer does
            Dictionary<Guid, LegacyTextureLayout> textureLayouts = ProfilesLibrary.IsLoaded(ProfileVersion.MassEffectAndromeda)
                ? ReadLegacyTextureLayouts(modPath, resourceList)
                : new Dictionary<Guid, LegacyTextureLayout>();

            // obtain resources to modify
            for (int resourceIndex = 0; resourceIndex < resources.Count; resourceIndex++)
            {
                DbObject resource = resources[resourceIndex];

                // [DAI fix] .daimod removal entries have no data, just a name for "remove" actions
                if (resource.GetValue<bool>("isRemoval", false))
                    continue;

                string resourceType = resource.GetValue<string>("type");
                if (resourceType == "superbundle")
                {
                    string name = resource.GetValue<string>("name");
                    m_addedSuperBundles.Add(name);
                }
                else if (resourceType == "bundle")
                {
                    string name = resource.GetValue<string>("name");
                    string superBundle = resource.GetValue<string>("sb");

                    int hash = Fnv1a.HashString(superBundle.ToLower());
                    if (!m_addedBundles.ContainsKey(hash))
                        m_addedBundles.TryAdd(hash, new HashSet<string>());

                    m_addedBundles[hash].Add(name);
                }
                else if (resourceType == "ebx")
                {
                    string name = resource.GetValue<string>("name");

                    if (m_modifiedEbx.ContainsKey(name))
                    {
                        EbxAssetEntry existingEntry = m_modifiedEbx[name];
                        if (existingEntry.Sha1 == resource.GetValue<Sha1>("sha1"))
                            continue;

                        if (!m_archiveData.ContainsKey(existingEntry.Sha1))
                        {
                            // [Fork] skip only this asset, as 1.0.6.3 did
                            continue;
                        }

                        m_archiveData[existingEntry.Sha1].RefCount--;
                        if (m_archiveData[existingEntry.Sha1].RefCount == 0)
                            m_archiveData.TryRemove(existingEntry.Sha1, out _);

                        m_modifiedEbx.TryRemove(name, out _);
                        m_numArchiveEntries--;
                    }

                    EbxAssetEntry entry = new EbxAssetEntry
                    {
                        Name = name,
                        OriginalSize = resource.GetValue<long>("uncompressedSize"),
                        Size = resource.GetValue<long>("compressedSize")
                    };

                    byte[] buffer = resourceData[resourceIndex].Buffer;
                    if (resource.HasValue("archiveIndex"))
                        entry.IsInline = resource.GetValue<bool>("shouldInline");

                    entry.Sha1 = resourceData[resourceIndex].Sha1;
                    NoteAreaFile(entry, buffer);

                    m_modifiedEbx.TryAdd(entry.Name, entry);
                    if (!m_archiveData.ContainsKey(entry.Sha1))
                        m_archiveData.TryAdd(entry.Sha1, new ArchiveInfo() { Data = buffer, RefCount = 1 });
                    else
                        m_archiveData[entry.Sha1].RefCount++;
                    m_numArchiveEntries++;
                }
                else if (resourceType == "res")
                {
                    string name = resource.GetValue<string>("name");

                    if (m_modifiedRes.ContainsKey(name))
                    {
                        ResAssetEntry existingEntry = m_modifiedRes[name];
                        if (existingEntry.ExtraData is HandlerExtraData edits && edits.Handler is IFullVersionHandler fullHandler)
                        {
                            ResAssetEntry fullEntry = new ResAssetEntry
                            {
                                Name = name,
                                Sha1 = resourceData[resourceIndex].Sha1,
                                OriginalSize = resource.GetValue<long>("uncompressedSize"),
                                ResRid = (ulong)resource.GetValue<long>("resRid"),
                                ResType = (uint)resource.GetValue<int>("resType"),
                                ResMeta = resource.GetValue<byte[]>("resMeta")
                            };
                            edits.Data = fullHandler.LoadFullVersion(edits.Data, fullEntry, resourceData[resourceIndex].Buffer);
                            continue;
                        }
                        if (existingEntry.Sha1 == resource.GetValue<Sha1>("sha1"))
                            continue;

                        if (!m_archiveData.ContainsKey(existingEntry.Sha1))
                        {
                            // [Fork] skip only this asset, as 1.0.6.3 did
                            continue;
                        }

                        m_archiveData[existingEntry.Sha1].RefCount--;
                        if (m_archiveData[existingEntry.Sha1].RefCount == 0)
                            m_archiveData.TryRemove(existingEntry.Sha1, out _);

                        m_modifiedRes.TryRemove(name, out _);
                        m_numArchiveEntries--;
                    }

                    ResAssetEntry entry = new ResAssetEntry
                    {
                        Name = name,
                        OriginalSize = resource.GetValue<long>("uncompressedSize"),
                        Size = resource.GetValue<long>("compressedSize"),
                        ResRid = (ulong)resource.GetValue<long>("resRid"),
                        ResType = (uint)resource.GetValue<int>("resType"),
                        ResMeta = resource.GetValue<byte[]>("resMeta")
                    };

                    byte[] buffer = resourceData[resourceIndex].Buffer;
                    if (resource.HasValue("archiveIndex"))
                        entry.IsInline = resource.GetValue<bool>("shouldInline");

                    entry.Sha1 = resourceData[resourceIndex].Sha1;

                    m_modifiedRes.TryAdd(entry.Name, entry);
                    NoteMeshMod(entry);
                    if (!m_archiveData.ContainsKey(entry.Sha1))
                        m_archiveData.TryAdd(entry.Sha1, new ArchiveInfo() { Data = buffer, RefCount = 1 });
                    else
                        m_archiveData[entry.Sha1].RefCount++;
                    m_numArchiveEntries++;
                }
                else if (resourceType == "chunk")
                {
                    Guid chunkId = new Guid(resource.GetValue<string>("name"));
                    if (m_modifiedChunks.ContainsKey(chunkId))
                    {
                        ChunkAssetEntry existingEntry = m_modifiedChunks[chunkId];
                        if (existingEntry.Sha1 == resource.GetValue<Sha1>("sha1"))
                            continue;

                        if (!m_archiveData.ContainsKey(existingEntry.Sha1))
                        {
                            // [Fork] skip only this asset, as 1.0.6.3 did
                            continue;
                        }

                        m_archiveData[existingEntry.Sha1].RefCount--;
                        if (m_archiveData[existingEntry.Sha1].RefCount == 0)
                            m_archiveData.TryRemove(existingEntry.Sha1, out _);

                        m_modifiedChunks.TryRemove(chunkId, out _);
                        m_numArchiveEntries--;
                    }

                    ChunkAssetEntry entry = new ChunkAssetEntry
                    {
                        Id = chunkId,
                        Size = resource.GetValue<long>("compressedSize"),
                        LogicalOffset = resource.GetValue<uint>("logicalOffset"),
                        LogicalSize = resource.GetValue<uint>("logicalSize"),
                        RangeStart = resource.GetValue<uint>("rangeStart"),
                        RangeEnd = resource.GetValue<uint>("rangeEnd"),
                        FirstMip = resource.GetValue<int>("firstMip", -1),
                        H32 = resource.GetValue<int>("h32", 0)
                    };

                    byte[] buffer = resourceData[resourceIndex].Buffer;
                    if (resource.HasValue("archiveIndex"))
                    {
                        // obtain data from archive
                        entry.IsInline = resource.GetValue<bool>("shouldInline", false);
                    }
                    else
                    {
                        if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5))
                        {
                            if (entry.LogicalOffset != 0)
                            {
                                // calculate range values from cas data
                                using (NativeReader reader = new NativeReader(new MemoryStream(buffer)))
                                {
                                    int totalSize = 0;
                                    while (totalSize != entry.LogicalOffset)
                                    {
                                        int uncompressedSize = reader.ReadInt(Endian.Big);
                                        ushort compressCode = reader.ReadUShort(Endian.Big);
                                        ushort blockSize = reader.ReadUShort(Endian.Big);

                                        totalSize += uncompressedSize;
                                        if (totalSize > entry.LogicalOffset)
                                        {
                                            reader.Position -= 8;
                                            break;
                                        }

                                        reader.Position += blockSize;
                                    }

                                    entry.RangeStart = (uint)reader.Position;
                                    entry.RangeEnd = (uint)buffer.Length;
                                }
                            }
                        }
                    }

                    bool hasLayout = textureLayouts.TryGetValue(entry.Id, out LegacyTextureLayout layout);
                    if (hasLayout && entry.LogicalOffset == 0 && entry.RangeStart == 0)
                        SplitLegacyTextureChunk(layout, buffer, entry);

                    // [MEA fix] an upscaled texture can load forever if the bundle's chunkMeta keeps the game's first mip
                    bool streamed = hasLayout && entry.LogicalOffset != 0 && entry.RangeEnd > entry.RangeStart;
                    if (streamed)
                    {
                        entry.H32 = layout.NameHash;
                        entry.FirstMip = layout.FirstMip;
                    }

                    // [DAI fix] split .daimod textures break up close or on Low; keep them whole, as DAI Mod Manager does
                    if (isConvertedDaimod && entry.LogicalOffset != 0 && entry.RangeStart != 0)
                    {
                        entry.LogicalSize += entry.LogicalOffset;
                        entry.LogicalOffset = 0;
                        entry.RangeStart = 0;
                        entry.RangeEnd = (uint)entry.Size;
                        entry.FirstMip = 0;
                    }

                    entry.Sha1 = resourceData[resourceIndex].Sha1;

                    m_modifiedChunks.TryAdd(entry.Id, entry);
                    if (!m_archiveData.ContainsKey(entry.Sha1))
                        m_archiveData.TryAdd(entry.Sha1, new ArchiveInfo() { Data = buffer, RefCount = 1 });
                    else
                        m_archiveData[entry.Sha1].RefCount++;
                    m_numArchiveEntries++;

                    ChunkAssetEntry originalEntry = m_am.GetChunkEntry(entry.Id);
                    if (IsDai)
                    {
                        // [DAI fix] 1.0.6.4 routing; other chunks come from the mod's own "chunks" actions
                        if (ver < 2)
                            AddToChunksBundle(entry.Id, false);
                        else if (ver == 3 && entry.FirstMip != -1)
                            AddToChunksBundle(entry.Id, true);
                    }
                    else if (originalEntry != null)
                    {
                        // pull superbundles from am
                        foreach (int sbId in originalEntry.SuperBundles)
                        {
                            m_modifiedSuperBundles.TryAdd(sbId, new ModBundleInfo() { Name = sbId });

                            ModBundleInfo chunksBundle = m_modifiedSuperBundles[sbId];
                            chunksBundle.Modify.Chunks.Add(entry.Id);
                        }
                    }
                    else
                    {
                        // need to add it to some superbundle
                        foreach (var superBundle in m_am.EnumerateSuperBundles())
                        {
                            // StandardModExecutor.cs had hack with "chunks" and FifaModExecutor.cs had hack with globals.toc 
                            if (superBundle.Name.Contains("chunks") || superBundle.Name.Equals("Win32/globals", StringComparison.OrdinalIgnoreCase) || superBundle.Name.Equals("<none>"))
                            {
                                int sbId = m_am.GetSuperBundleId(superBundle);
                                m_modifiedSuperBundles.TryAdd(sbId, new ModBundleInfo() { Name = sbId });

                                ModBundleInfo chunksBundle = m_modifiedSuperBundles[sbId];
                                chunksBundle.Add.Chunks.Add(entry.Id);
                            }
                        }
                    }

                    if (ver < 2 && !streamed)
                    {
                        // new code requires first mip to be set to modify range values, however
                        // old mods didnt modify this. So lets force it, hopefully not too many
                        // issues result from this.
                        entry.FirstMip = 0;
                    }

                    if (entry.FirstMip == -1 && entry.RangeEnd != 0)
                        entry.FirstMip = 0;
                }
            }
        }

        // where changed game files go inside ModData\<pack>
        public static string GetPatchPath()
        {
            // old fb3 games use an update folder
            if (ProfilesLibrary.IsLoaded(ProfileVersion.Fifa17,
                ProfileVersion.DragonAgeInquisition,
                ProfileVersion.Battlefield4,
                ProfileVersion.NeedForSpeed,
                ProfileVersion.PlantsVsZombiesGardenWarfare2,
                ProfileVersion.NeedForSpeedRivals))
                return "Update\\Patch\\Data";

            // bfv doesnt have a patch directory
            if (ProfilesLibrary.IsLoaded(ProfileVersion.Battlefield5, ProfileVersion.NeedForSpeedUnbound, ProfileVersion.DragonAgeTheVeilguard, ProfileVersion.DeadSpace))
                return "Data";

            return "Patch";
        }

        public int Run(FileSystemManager inFs, CancellationToken cancelToken, ILogger inLogger, string rootPath, string modPackName, string additionalArgs, params string[] modPaths)
        {
            s_launchAgain = null;

            // [Fork] a second Mod Manager warns before it ends this one part way through
            using (CheckOnly ? null : InstanceMarks.Set(InstanceMarks.ApplyingMods))
            {
                CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancelToken);
                try
                {
                    m_cancelToken = stop.Token;
                    return RunMods(inFs, stop.Token, inLogger, rootPath, modPackName, additionalArgs, modPaths);
                }
                catch (Exception e) when (!CheckOnly && DiskSpace.IsFull(e))
                {
                    stop.Cancel();
                    WaitForBundleTasks();
                    StopForDiskSpace(e, modPackName);
                    return -1;
                }
                catch (OperationCanceledException)
                {
                    WaitForBundleTasks();
                    throw;
                }
                catch (Exception e) when (!CheckOnly && (IsFileInUse(e.GetBaseException()) || (ModDataChanging && e.GetBaseException() is UnauthorizedAccessException)))
                {
                    WaitForBundleTasks();
                    App.Logger.LogError("Stopped, a file could not be used: {0}", e.GetBaseException().Message);
                    DiagnosticLog.Log(e.ToString());
                    FrostyMessageBox.Show($"Frosty had to stop because another program seems to be using a file it needs.\r\n\r\n{e.GetBaseException().Message}\r\n\r\nIf {ProfilesLibrary.DisplayName} is open, close it and try again.{(ModDataChanging ? " ModData wasn't finished, so Frosty will build it again." : "")}", "Frosty Toolsuite");
                    return -1;
                }
                finally
                {
                    ReleaseBuildData();
                    stop.Dispose();
                }
            }
        }

        private bool m_oldModDataDeleted;

        // [Fork] the half-written ModData goes, so the drive has its space back and the next launch builds it again
        private void StopForDiskSpace(Exception e, string modPackName)
        {
            string message = (e as LowDiskSpaceException)?.Message;
            if (message == null)
            {
                string drive = new[] { m_fs.BasePath, AppDomain.CurrentDomain.BaseDirectory, Path.GetTempPath() }.OrderBy(p => DiskSpace.Free(p) ?? long.MaxValue).First();
                message = $"Drive {Path.GetPathRoot(Path.GetFullPath(drive))} is full.";
            }
            App.Logger.LogError("Stopped: {0}", message.Replace("\r\n", " "));
            DiagnosticLog.Log(e.ToString());

            string left = m_oldModDataDeleted ? "The ModData made for an older version of the game was removed." : "Your ModData wasn't changed.";
            if (ModDataChanging)
            {
                left = "The unfinished ModData was removed, and Frosty builds it again the next time.";
                Logger.Log("Removing the unfinished ModData");
                // frees the data and closes files a failed step left open
                ReleaseBuildData();
                GC.WaitForPendingFinalizers();
                try
                {
                    // [DS fix] keep what add-ons made there
                    if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
                        SaveAddOnFiles(m_fs.BasePath, m_fs.BasePath + m_modDirName);
                    List<string> failed = DeleteModData(m_fs.BasePath, modPackName);
                    if (failed.Count > 0)
                    {
                        App.Logger.LogWarning("Could not remove all of the unfinished ModData, first one {0}. It is rebuilt the next time.", failed[0]);
                        left = "Some of the unfinished ModData couldn't be removed. Frosty builds it again the next time.";
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    App.Logger.LogWarning("Could not remove the unfinished ModData ({0}). It is rebuilt the next time.", ex.Message);
                    left = "The unfinished ModData couldn't be removed. Frosty builds it again the next time.";
                }
            }

            FrostyMessageBox.Show($"Frosty stopped applying mods.\r\n\r\n{message}\r\n\r\n{left} Your game files weren't changed.\r\n\r\nFree up some space and try again.{(App.IsEditor ? "" : " ModData of packs you no longer use can be deleted too: select the pack, then pick Delete ModData in the Advanced tools.")}", "Not Enough Disk Space");
        }

        // [Fork] before ModData is touched, so a pack that can't fit leaves everything as it was
        private void CheckRoomForBuild(string modDataPath)
        {
            long minimum = DiskSpace.Minimum;
            if (minimum == 0 || !(DiskSpace.Free(modDataPath) is long free))
                return;

            long needed = m_archiveData.Values.Sum(a => (long)a.Data.Length);
            long old = Directory.Exists(modDataPath) ? DiskSpace.SizeOf(modDataPath) : 0;
            DiagnosticLog.Log($"Free space: {DiskSpace.Text(free)}, the mods need at least {DiskSpace.Text(needed)}, the old ModData frees {DiskSpace.Text(old)}, minimum {DiskSpace.Text(minimum)}");
            if (free + old - needed < minimum)
                throw new LowDiskSpaceException($"Drive {Path.GetPathRoot(modDataPath)} has {DiskSpace.Text(free)} free{(old > 0 ? $", plus {DiskSpace.Text(old)} from this pack's old ModData" : "")}. These mods need at least {DiskSpace.Text(needed)}, and Frosty keeps {DiskSpace.Text(minimum)} free. You can change that in Options > Mods & ModData.");
        }

        // a full drive makes closing fail too, but the file is let go
        private static void CloseAfterError(NativeWriter writer)
        {
            try
            {
                writer?.Close();
            }
            catch (IOException)
            {
            }
        }

        private readonly Stopwatch m_spaceWatch = Stopwatch.StartNew();

        // needed: what is about to be written, checked right away
        private void CheckFreeSpace(long needed = 0)
        {
            if (needed == 0 && m_spaceWatch.ElapsedMilliseconds < 500)
                return;
            m_spaceWatch.Restart();

            long minimum = DiskSpace.Minimum;
            if (minimum > 0 && DiskSpace.Free(m_fs.BasePath + m_modDirName) is long free && free - needed < minimum)
                throw new LowDiskSpaceException($"Drive {Path.GetPathRoot(m_fs.BasePath)} has {DiskSpace.Text(free)} left{(needed > 0 ? $", the mods need {DiskSpace.Text(needed)} more" : "")}, and Frosty keeps {DiskSpace.Text(minimum)} free. You can change that in Options > Mods & ModData.");
        }

        // [Fork] a cancel left superbundle threads writing into ModData while it was deleted
        private void WaitForBundleTasks()
        {
            Stopwatch wait = Stopwatch.StartNew();
            while (Volatile.Read(ref m_numTasks) > 0 && wait.Elapsed.TotalMinutes < 5)
                Thread.Sleep(20);
        }

        // [Fork] the mod data and the game's asset lists stayed in memory after a build until some later cleanup, which an idle Frosty may never run
        private void ReleaseBuildData()
        {
            m_memory?.Dispose();
            if (m_am == null && m_archiveData.IsEmpty)
                return;

            m_archiveData.Clear();
            m_modifiedEbx.Clear();
            m_ebxMods.Clear();
            m_modifiedRes.Clear();
            m_modifiedChunks.Clear();
            m_modifiedFs.Clear();
            m_modifiedBundles.Clear();
            m_modifiedSuperBundles.Clear();
            m_addedBundles.Clear();
            m_resources.Clear();
            m_casData = new CasDataInfo();
            m_am = null;
            m_rm = null;

            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect();
        }

        private int RunMods(FileSystemManager inFs, CancellationToken cancelToken, ILogger inLogger, string rootPath, string modPackName, string additionalArgs, string[] modPaths)
        {
            m_modDirName = "ModData\\" + modPackName;
            cancelToken.ThrowIfCancellationRequested();

            if (!CheckOnly)
                App.Logger.Log(BuildOnly ? "Building ModData" : "Launching");

            m_fs = inFs;
            Logger = inLogger;

            string modDataPath = m_fs.BasePath + m_modDirName + "\\";

            m_patchPath = GetPatchPath();
            m_hasPatchFolder = m_patchPath != "Data";

            // [DS fix] Dead Space has no Patch or Update folder: changed files go into ModData's Data folder
            if (ProfilesLibrary.IsLoaded(ProfileVersion.Fifa17, ProfileVersion.DragonAgeTheVeilguard, ProfileVersion.DeadSpace))
            {
                m_hasUpdateFolder = false;
            }

            DiagnosticLog.Log($"{(CheckOnly ? "Launch check" : BuildOnly ? "Build" : "Launch")}: pack '{modPackName}', ModData {modDataPath}, changed game files go under {m_patchPath}, extra arguments '{additionalArgs}', {modPaths.Length} mods applied");

            // [Linux fix] Wine deletes or rewrites the game's own file through a Linux file link, and Frosty never makes those, so any found are removed first
            if (WineSupport.IsWine && Directory.Exists(modDataPath))
            {
                List<string> removedLinks = WineSupport.RemoveFileLinks(modDataPath);
                if (removedLinks.Count > 0)
                    App.Logger.Log("Linux: removed {0} Linux file link(s) from ModData left by another tool, first one {1}", removedLinks.Count, removedLinks[0]);
            }

            if (ProfilesLibrary.IsLoaded(ProfileVersion.Madden20))
            {
                string lcuPath = Environment.ExpandEnvironmentVariables(@"%ProgramData%\Frostbite\Madden NFL 20");
                if (Directory.Exists(lcuPath))
                {
                    DirectoryInfo di = new DirectoryInfo(lcuPath);
                    FrostyMessageBox.Show("Frosty has detected the presence of a Live Content Update. This must be removed and the game taken offline for mods to take effect.\r\n\r\nThe location of this update is:\r\n\r\n" + di.FullName, "Frosty Toolsuite");
                    return -1;
                }
            }

            if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
                m_deadSpaceModData = modDataPath;

            // check for already running process ([Fork] always for a build, since the game holds ModData's files open; a plain build checks once it knows a rebuild is needed)
            bool checkGameLater = (BuildOnly && !ForceRebuild) || CheckOnly;
            bool checkGame = BuildOnly || !Config.Get<bool>("DisableLaunchProcessCheck", false);
            if (!checkGameLater && checkGame && !EndRunningGame(!BuildOnly))
                return -1;

            // [DS fix] before ModData can be rebuilt
            if (!checkGameLater && ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace) && Directory.Exists(modDataPath))
                SaveAddOnFiles(m_fs.BasePath, modDataPath);

            Stopwatch watch = new Stopwatch();
            watch.Start();

            cancelToken.ThrowIfCancellationRequested();
            Logger.Log("Loading Mods");

            bool needsModding = false;
            string oldModData = null;
            List<ModInfo> currentModInfoList = null;
            if (!File.Exists(Path.Combine(modDataPath, m_patchPath, "mods.json")))
            {
                needsModding = true;
                DiagnosticLog.Log("ModData needs building: it has no mods.json yet");
            }
            else
            {
                List<ModInfo> oldModInfoList = ReadModsJson(Path.Combine(modDataPath, m_patchPath, "mods.json"));
                currentModInfoList = GenerateModInfoList(modPaths, rootPath);

                // check if the mod data needs recreating
                // ie. mod change or patch
                bool hashMatch = true;

                if (oldModInfoList == null)
                {
                    hashMatch = false;
                    App.Logger.Log("ModData is damaged or was made by another version of Frosty, rebuilding");
                }
                else if (oldModInfoList.SequenceEqual(currentModInfoList))
                {
                    for (int i = 0; i < oldModInfoList.Count; i++)
                    {
                        if (oldModInfoList[i].Hash != currentModInfoList[i].Hash)
                        {
                            hashMatch = false;
                            break;
                        }
                    }
                }
                else
                {
                    hashMatch = false;
                }

                bool samePatch = IsSamePatch(modDataPath + m_patchPath, out oldModData);
                if (!samePatch || !hashMatch)
                {
                    needsModding = true;
                    DiagnosticLog.Log(samePatch ? "ModData needs rebuilding: the mod list or a mod file changed" : "ModData needs rebuilding: the game was updated since it was built, or ModData has no layout.toc");
                }
            }

            // [Fork] ModData from a Frosty version that applied this game's mods differently is rebuilt
            string dataVersionPath = Path.Combine(modDataPath, m_patchPath, "moddata_version.txt");
            string[] marker = File.Exists(dataVersionPath) ? File.ReadAllLines(dataVersionPath) : new string[0];
            if (!needsModding && (marker.Length == 0 || marker[0].Trim() != ModDataMarker))
            {
                bool sameVersion = marker.Length > 0 && marker[0].Trim().Split(' ')[0] == DataVersions.ModDataVersion.ToString();
                App.Logger.Log(sameVersion ? "An option that changes ModData was changed, rebuilding" : "ModData was created by an older version of Frosty, rebuilding");
                needsModding = true;
            }
            else if (!needsModding && marker.Length > 1 && !string.IsNullOrWhiteSpace(marker[1]) && marker[1].Trim() != ModsJsonStamp(modDataPath))
            {
                // older Frosty versions rebuild ModData without removing this marker
                App.Logger.Log("ModData was rebuilt by another version of Frosty, rebuilding");
                needsModding = true;
            }

            MatchDataFolderName(modDataPath, false);

            // [Fork] ModData saved as finished but missing links to the game (left by an older build, or the game folder was moved) is rebuilt
            if (!needsModding)
            {
                try
                {
                    if (GetBaseLinks(modDataPath).Any(link => !LinkUsable(link.dest, link.isFolder, link.src)))
                    {
                        DiagnosticLog.Log("ModData needs rebuilding: some of its links to the game's data are missing or broken");
                        needsModding = true;
                    }
                }
                catch (Exception e)
                {
                    DiagnosticLog.Log($"ModData link check skipped: {e.Message}");
                }
            }

            string oldFilesStamp = null;
            if (ForceRebuild && !needsModding)
            {
                oldFilesStamp = ReadStamp(() => WrittenFilesStamp(modDataPath));
                App.Logger.Log("Rebuilding ModData even though it is up to date");
                needsModding = true;
            }

            if (CheckOnly || (NoBuild && needsModding))
            {
                NeedsBuild = needsModding;
                return needsModding ? 1 : 0;
            }

            if (checkGameLater && needsModding)
            {
                if (!EndRunningGame(false))
                    return -1;
                if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace) && Directory.Exists(modDataPath))
                    SaveAddOnFiles(m_fs.BasePath, modDataPath);
            }

            if (oldModData != null)
            {
                if (!CleanModData(() => DeleteOldModData(oldModData), cancelToken))
                    return -1;
                m_oldModDataDeleted = true;
            }

            cancelToken.ThrowIfCancellationRequested();
            if (needsModding)
            {
                cancelToken.ThrowIfCancellationRequested();
                // [Fork] each step's time goes to the log, to see where applying mods spends its time
                Stopwatch stepWatch = Stopwatch.StartNew();
                m_memory = new MemoryPeak();
                // [Fork] taken before the mods are read, so a mod file replaced during the build is noticed next time
                if (currentModInfoList == null)
                    currentModInfoList = GenerateModInfoList(modPaths, rootPath);
                bool listsTasks = !ProfilesLibrary.IsLoaded(ProfileVersion.Fifa19, ProfileVersion.Fifa20, ProfileVersion.Madden20,
                    ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5, ProfileVersion.StarWarsSquadrons);
                ProgressDetails progress = new ProgressDetails(m_logger, listsTasks);
                Action<string> logStepTime = step =>
                {
                    App.Logger.Log($"{step} took {stepWatch.Elapsed.TotalSeconds:0.0}s");
                    progress.Done(step, stepWatch.Elapsed.TotalSeconds);
                    stepWatch.Restart();
                };

                progress.Begin("Loading the cache");
                Logger.Log("Initializing Resources");

                if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5, ProfileVersion.StarWarsSquadrons))
                {
                    foreach (string catalogName in m_fs.Catalogs)
                    {
                        Dictionary<int, Dictionary<uint, CatResourceEntry>> entries = LoadCatalog("native_data/" + catalogName + "/cas.cat", out int hash);
                        if (entries != null)
                            m_resources.Add(hash, entries);

                        entries = LoadCatalog("native_patch/" + catalogName + "/cas.cat", out hash);
                        if (entries != null)
                            m_resources.Add(hash, entries);
                    }
                }

                // [Fork] the Mod Manager already has this game's cache loaded, so it isn't loaded a second time
                AssetManager loaded = App.IsEditor ? null : App.AssetManager;
                if (loaded != null && App.ResourceManager != null && loaded.FileSystem != null && loaded.FileSystem.Head == m_fs.Head
                    && string.Equals(loaded.FileSystem.BasePath, m_fs.BasePath, StringComparison.OrdinalIgnoreCase))
                {
                    m_rm = App.ResourceManager;
                    m_am = loaded;
                }
                else
                {
                    m_rm = new ResourceManager(m_fs);
                    m_rm.SetLogger(m_logger);
                    m_rm.Initialize();

                    cancelToken.ThrowIfCancellationRequested();
                    Logger.Log("Loading " + ProfilesLibrary.CacheName + ".cache");

                    m_am = new AssetManager(m_fs, m_rm);
                    m_am.SetLogger(m_logger);
                    m_am.Initialize(additionalStartup: false);
                }
                logStepTime("Loading the cache");

                cancelToken.ThrowIfCancellationRequested();
                progress.Begin("Loading mods");
                Logger.Log("Loading Mods");
                App.Logger.Log("Loading Mods");

                // Get Full Modlist
                List<FrostyMod> modList = new List<FrostyMod>();
                foreach (string path in modPaths)
                {
                    FileInfo fi = new FileInfo(Path.Combine(rootPath, path));

                    if (fi.Extension == ".fbmod")
                        modList.Add(new FrostyMod(fi.FullName, false));

                    else if (fi.Extension == ".fbcollection")
                    {
                        FrostyModCollection collection = new FrostyModCollection(fi.FullName);
                        modList.AddRange(collection.Mods);
                        foreach (string skipped in collection.OtherVersionMods)
                            App.Logger.LogWarning("{0}: {1} was left out, because the collection was made with another version of it", collection.ModDetails.Title, skipped);
                    }
                }

                if (DiagnosticLog.Enabled)
                    LogDiagnostics(() => LogModDiagnostics(modList));

                int swapMods = IsDav && DavCombineSwapModsOn ? modList.Count(mod => mod.NewFormat && mod.Resources.Any(r => r.Type == ModResourceType.Ebx && r.IsModified && !r.HasHandler && SwapLibraryActionHandler.IsDescription(r.Name))) : 0;
                m_swapLibrary = swapMods >= 2 ? new SwapLibraryActionHandler(() => m_loadingMod) : null;
                if (m_swapLibrary != null)
                    App.Logger.Log("Swap mods: {0} applied mods change the root description file, combining their bundles (experimental, Options > Dragon Age The Veilguard)", swapMods);

                // Load Mod Resources
                int currentMod = 0;
                foreach (FrostyMod mod in modList)
                {
                    Logger.Log($"Loading Mods ({mod.ModDetails?.Title ?? mod.Filename.Replace(".fbmod", "")})");
                    m_loadingMod = mod.ModDetails?.Title ?? mod.Filename.Replace(".fbmod", "");
                    progress.Show($"{currentMod + 1} of {modList.Count}", new[] { mod.ModDetails?.Title ?? mod.Filename.Replace(".fbmod", "") });
                    foreach (string warning in mod.Warnings)
                        App.Logger.LogWarning("{0}: {1}", mod.Filename, warning);
                    if (mod.NewFormat)
                    {
                        try
                        {
                            ProcessModResources(mod);
                        }
                        // [Fork] the worker pool rethrows the error unwrapped, so catch both forms
                        catch (Exception caught) when (caught is AggregateException || caught is NullEntryException)
                        {
                            AggregateException ae = caught as AggregateException ?? new AggregateException(caught);
                            string nullEntryText = "\"{0}\" is incompatible with the installed version of the game.\n\nPlease remove it from the 'Applied Mods' list and try again.";

                            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
                            {
                                if (GameVersions.DragonAgeTheVeilguardEA.Contains((int)m_fs.Head) && GameVersions.DragonAgeTheVeilguardSteam.Contains(mod.GameVersion))
                                {
                                    nullEntryText = nullEntryText.Replace("installed", "EA App");
                                }
                                else if (GameVersions.DragonAgeTheVeilguardSteam.Contains((int)m_fs.Head) && GameVersions.DragonAgeTheVeilguardEA.Contains(mod.GameVersion))
                                {
                                    nullEntryText = nullEntryText.Replace("installed", "Steam");
                                }
                            }

                            var ignoredExceptions = new List<Exception>();

                            foreach (var ex in ae.Flatten().InnerExceptions)
                            {
                                if (ex is NullEntryException)
                                {
                                    SystemSounds.Exclamation.Play();
                                    FrostyMessageBox.Show(string.Format(nullEntryText, mod.ModDetails.Title), "Failed to create ModData");
                                    throw new OperationCanceledException();
                                }
                                else
                                {
                                    ignoredExceptions.Add(ex);
                                }
                            }
                            if (ignoredExceptions.Count > 0)
                            {
                                throw new AggregateException(ignoredExceptions);
                            }
                        }
                    }
                    else
                    {
                        ProcessLegacyModResources(mod.Path);
                    }
                    ReportProgress(currentMod++, modList.Count);
                }
                m_loadingMod = null;
                CombineDaiBundleLists();

                logStepTime("Loading mods");
                DiagnosticLog.Log($"All mods together change {m_modifiedEbx.Count} ebx, {m_modifiedRes.Count} res and {m_modifiedChunks.Count} chunks in {m_modifiedBundles.Count} bundles; "
                    + $"they add {m_addedBundles.Values.Sum(b => b.Count)} bundles and {m_addedSuperBundles.Count} superbundles, and change chunks listed in {m_modifiedSuperBundles.Count} superbundle tocs");
                progress.Begin("Applying handlers");
                Logger.Log("Applying Handlers");
                App.Logger.Log("Applying Handlers");

                // apply handlers
                RuntimeResources runtimeResources = new RuntimeResources();

                List<AssetEntry> assetEntries = new List<AssetEntry>();
                assetEntries.AddRange(m_modifiedEbx.Values);
                assetEntries.AddRange(m_modifiedRes.Values);
                assetEntries.AddRange(m_modifiedChunks.Values);

                // [SWBF2 fix] with Diagnostic Logging on, the log shows how long each handler took and on what
                HandlerTiming.Reset();
                Stopwatch handlerWatch = Stopwatch.StartNew();

                int currentResource = 0;
                WorkerPool.ForEach(assetEntries, entry =>
                {
                    if (entry.ExtraData is HandlerExtraData handlerExtaData)
                    {
                        HandlerTiming.Begin();
                        handlerExtaData.Handler.Modify(entry, m_am, runtimeResources, handlerExtaData.Data, out byte[] data);
                        HandlerTiming.End(handlerExtaData.Handler.GetType(), entry.Name);

                        if (!m_archiveData.TryAdd(entry.Sha1, new ArchiveInfo() { Data = data, RefCount = 1 }))
                            m_archiveData[entry.Sha1].RefCount++;
                    }
                    ReportProgress(currentResource++, assetEntries.Count);
                });

                double handlerSeconds = handlerWatch.Elapsed.TotalSeconds;

                // process any new resources added during custom handler modification
                ProcessModResources(runtimeResources);

                // [DAI fix] texture mods that overlap, or old .daimod conversions without their remove steps, left extra chunks in bundles
                if (IsDai)
                {
                    ReconcileTextureChunks();
                    KeepWinningMeshChunks();
                }

                if (IsDai && DaiShadowRepairOn)
                    RepairDaiShadowSections();

                if (IsDai)
                    FixDaiHairLods();

                // the Editor puts its own project right when it exports, so this is the Mod Manager's pass
                if (IsDav && !App.IsEditor && DavDepthRepairMode > 0)
                    RepairDavDepthCopies();

                // after the blur repair, whose depth copies of an empty part are empty too
                if (IsDav && !App.IsEditor && DavFillEmptyPartsOn)
                    FillEmptyMeshParts();

                if (IsDav && !App.IsEditor)
                    FillMissingListIds();

#if FROSTY_DEVELOPER
                PrintLog(modPackName);
#elif !FROSTY_DEVELOPER
                if (Config.Get<bool>("PrintLog", false))
                {
                    PrintLog(modPackName);
                }
#endif

                HandlerTiming.Report(handlerSeconds, handlerWatch.Elapsed.TotalSeconds - handlerSeconds);

                cancelToken.ThrowIfCancellationRequested();
                logStepTime("Applying handlers");

                // [Fork] the EA app can start the game again seconds after it was ended
                if (checkGame && !EndRunningGame(false))
                    return -1;

                CheckRoomForBuild(modDataPath);

                progress.Begin("Cleaning up ModData");
                Logger.Log("Cleaning Up ModData");
                ModDataChanging = true;
                App.Logger.Log("Cleaning Up ModData");

                List<SymLinkStruct> cmdArgs = new List<SymLinkStruct>();
                bool newInstallation = false;

                // [DS fix] ModData made with another folder layout can link straight into the game's folders: start it over so nothing in the game is changed
                bool otherLayout = PathGoesThroughLink(modDataPath, m_patchPath);
                if (otherLayout)
                    App.Logger.Log("ModData was made with a different folder layout and is rebuilt from scratch");

                m_fs.ResetManifest();
                bool cleaned = CleanModData(() =>
                {
                    if (otherLayout)
                        DeleteWithoutFollowingLinks(new DirectoryInfo(modDataPath));
                    DeleteSelectFiles(modDataPath + m_patchPath);
                }, cancelToken);
                if (!cleaned)
                    return -1;

                // [Fork] the links to the game's data are checked on every build, not only for a new folder, so ModData left half-made (Frosty closed or crashed before the links were made) gets them back
                if (!Directory.Exists(modDataPath))
                {
                    newInstallation = true;
                    Logger.Log("Creating ModData");

                    // create mod path
                    Directory.CreateDirectory(modDataPath);
                }
                MatchDataFolderName(modDataPath, true);

                foreach (SymLinkStruct link in GetBaseLinks(modDataPath))
                {
                    if (IsPlainFolderInsteadOfLink(link.dest, link.isFolder, link.src) && !RemovePlainFolder(link.dest, modDataPath))
                    {
                        FrostyMessageBox.Show($"Frosty couldn't remove the plain folder {link.dest} that stands where its link to the game's files belongs, so the game can't start with mods.\r\n\r\nClose anything that may be using it, delete the ModData folder in the game's folder and try again.", "Frosty Toolsuite");
                        return -1;
                    }

                    if (!LinkMissing(link.dest, link.isFolder, link.src))
                        continue;

                    Directory.CreateDirectory(Path.GetDirectoryName(link.dest));
                    if (!m_useAltSymLink)
                        cmdArgs.Add(link);
                    else if (link.isFolder)
                        Utils.Directory.CreateSymbolicLink(link.dest, link.src);
                    else
                        Utils.File.CreateSymbolicLink(link.dest, link.src);
                }

                bool repairingLinks = !newInstallation && cmdArgs.Count > 0;

                // if there is a gamedir/shader_cache folder, symlink it
                string shaderCacheFolder = ProfilesLibrary.IsLoaded(ProfileVersion.NeedForSpeedUnbound) ? "shadercache" : "shader_cache"; // [NFSU fix]
                string baseShaderCachePath = Path.Combine(m_fs.BasePath, shaderCacheFolder);
                string shaderCacheLinkPath = Path.Combine(modDataPath, shaderCacheFolder);
                if (Directory.Exists(baseShaderCachePath))
                {
                    DirectoryInfo shaderCacheLink = new DirectoryInfo(shaderCacheLinkPath);
                    if (Config.Get<bool>("DisableShaderCacheSymLink", false))
                    {
                        if (shaderCacheLink.Exists)
                        {
                            try
                            {
                                // [Linux fix] Wine can't remove a Linux folder link itself
                                if (WineSupport.IsWine)
                                    WineSupport.RemoveLink(shaderCacheLinkPath);
                                else
                                    shaderCacheLink.Delete();
                            }
                            catch
                            {
                                App.Logger.Log("Error deleting shader cache symbolic link");
                            }
                        }
                    }
                    else if (!shaderCacheLink.Exists)
                    {
                        if (m_useAltSymLink)
                        {
                            Utils.Directory.CreateSymbolicLink(shaderCacheLinkPath, baseShaderCachePath);
                        }
                        else
                        {
                            cmdArgs.Add(new SymLinkStruct(shaderCacheLinkPath, baseShaderCachePath, true));
                        }
                    }
                }

                // add cas files to link
                foreach (string catalog in m_fs.Catalogs)
                {
                    string path = m_fs.ResolvePath("native_patch/" + catalog + "/cas.cat");
                    if (!m_hasPatchFolder) //again, no patch directory. fun.
                    {
                        path = m_fs.ResolvePath("native_data/" + catalog + "/cas.cat");
                    }
                    if (!File.Exists(path))
                        continue;

                    FileInfo catInfo = new FileInfo(path);
                    string destPath = catInfo.Directory.FullName.Replace("\\" + m_patchPath.ToLower(), "\\" + m_modDirName.ToLower() + "\\" + m_patchPath.ToLower());

                    if (!Directory.Exists(destPath))
                        Directory.CreateDirectory(destPath);

                    foreach (FileInfo fi in catInfo.Directory.GetFiles())
                    {
                        string tempPath = Path.Combine(destPath, fi.Name);
                        if (fi.Extension == ".cas")
                        {
                            if (File.Exists(tempPath))
                                continue;

                            if (m_useAltSymLink)
                            {
                                Utils.File.CreateSymbolicLink(tempPath, fi.FullName);
                            }
                            else
                            {
                                cmdArgs.Add(new SymLinkStruct(tempPath, fi.FullName, false));
                            }
                        }
                        else if (fi.Extension == ".cat")
                            fi.CopyTo(tempPath, false).IsReadOnly = false; // mods write to it later
                    }
                }

                DiagnosticLog.Log($"ModData folder {(newInstallation ? "created" : repairingLinks ? "reused, some links to the game's data were missing" : "reused")}; {cmdArgs.Count} links to the game's data to create{(m_useAltSymLink ? ", alternate link method on" : "")}");
                foreach (SymLinkStruct link in cmdArgs)
                    DiagnosticLog.Detail($"  link {link.dest} -> {link.src}");

                if (cmdArgs.Count > 0)
                {
                    string reason = "New patch detected.";
                    if (newInstallation)
                        reason = "New installation detected.";
                    else if (repairingLinks)
                        reason = "Some of ModData's links to the game's files are missing, so they will be made again.";

                    // [Linux fix] Wine has no elevation prompt to accept
                    if (!WineSupport.IsWine)
                        FrostyMessageBox.Show(reason + "\r\n\r\nShortly you will be prompted for elevated privileges, this is required to create symbolic links between the original data and the new modified data. Please ensure that you accept this to avoid any issues.", "Frosty Toolsuite");
                    if (!RunSymbolicLinkProcess(cmdArgs))
                    {
                        if (!WineSupport.IsWine)
                            FrostyMessageBox.Show("Frosty needs to generate symbolic links, please ensure that you accept this so you don't have to regenerate ModData.", "Frosty Toolsuite");
                        if (!RunSymbolicLinkProcess(cmdArgs))
                        {
                            // [Linux fix] left for the next launch to rebuild, so nothing is deleted while links may still be appearing
                            if (!WineSupport.IsWine)
                                Directory.Delete(modDataPath, true);
                            FrostyMessageBox.Show(WineSupport.IsWine ? LinuxLinkFailedMessage : LinkFailedMessage, "Frosty Toolsuite");
                            return -1;
                        }
                    }
                }

                logStepTime("Cleaning up ModData");
                List<string> slowSuperBundles = new List<string>();

                // modify tocs and sbs
                cancelToken.ThrowIfCancellationRequested();
                progress.Begin("Applying mods");
                Logger.Log("Applying Mods");
                App.Logger.Log("Applying Mods");

                cmdArgs.Clear();

                // nfs heat and pvzbfn
                if (ProfilesLibrary.IsLoaded(ProfileVersion.Anthem, ProfileVersion.NeedForSpeedHeat,
                    ProfileVersion.PlantsVsZombiesBattleforNeighborville, ProfileVersion.Fifa21,
                    ProfileVersion.Madden22, ProfileVersion.Fifa22,
                    ProfileVersion.Madden23, ProfileVersion.NeedForSpeedUnbound, ProfileVersion.DragonAgeTheVeilguard, ProfileVersion.DeadSpace))
                {
                    CasBundleAction.CasFiles.Clear();
                    foreach (string catalog in m_fs.Catalogs)
                    {
                        int casIndex = 1;
                        string path = m_fs.BasePath + m_patchPath + "\\" + catalog + "\\cas_" + casIndex.ToString("D2") + ".cas";

                        while (File.Exists(path))
                        {
                            casIndex++;
                            path = m_fs.BasePath + m_patchPath + "\\" + catalog + "\\cas_" + casIndex.ToString("D2") + ".cas";
                        }

                        // [DS fix] Dead Space cas numbering can have gaps: new cas files go after the highest one
                        // [NFSU fix] Unbound too: writing into a gap ran on into the game's own cas files
                        if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace, ProfileVersion.NeedForSpeedUnbound))
                            casIndex = Math.Max(casIndex, HighestCasIndex(m_fs.BasePath + m_patchPath + "\\" + catalog) + 1);

                        CasBundleAction.CasFiles.Add(catalog, casIndex);
                    }

                    List<CasBundleAction> actions = new List<CasBundleAction>();
                    ManualResetEvent doneEvent = new ManualResetEvent(false);

                    // @todo: Added bundles

                    int totalTasks = 0;
                    foreach (SuperBundleInfo superBundle in m_fs.EnumerateSuperBundleInfos())
                    {
                        if (m_fs.ResolvePath(superBundle.Name + ".toc") == "")
                            continue;

                        CasBundleAction action = new CasBundleAction(superBundle, doneEvent, this);
                        WorkerPool.Post(() => action.ThreadPoolCallback(null));
                        actions.Add(action);
                        Interlocked.Increment(ref m_numTasks);
                        totalTasks++;
                    }

                    while (m_numTasks != 0)
                    {
                        // show progress
                        cancelToken.ThrowIfCancellationRequested();
                        CheckFreeSpace();
                        ReportProgress(totalTasks - m_numTasks, totalTasks);
                        if (progress.Due)
                            progress.Show($"{totalTasks - m_numTasks} of {totalTasks} superbundles done", actions.Select(a => a.Describe()));
                        Thread.Sleep(1);
                    }

                    foreach (CasBundleAction completedAction in actions)
                    {
                        if (completedAction.HasErrored)
                        {
                            // if any of the threads caused an exception, throw it to the global handler
                            // as the game data is now in an inconsistent state
                            throw completedAction.Exception;
                        }

                        string srcPath = m_fs.ResolvePath($"native_patch/{completedAction.SuperBundleInfo.Name}.toc");
                        if (!m_hasPatchFolder)
                        {
                            srcPath = m_fs.ResolvePath($"native_data/{completedAction.SuperBundleInfo.Name}.toc");
                        }
                        FileInfo sbFi = new FileInfo(modDataPath + m_patchPath + "/" + completedAction.SuperBundleInfo.Name + ".toc");
                        if (!sbFi.Exists && srcPath != string.Empty)
                        {
                            Directory.CreateDirectory(sbFi.DirectoryName);

                            if (m_useAltSymLink)
                            {
                                Utils.File.CreateSymbolicLink(sbFi.FullName, srcPath);
                            }
                            else
                            {
                                cmdArgs.Add(new SymLinkStruct(sbFi.FullName, srcPath, false));
                            }
                        }

                        foreach (string catalog in completedAction.SuperBundleInfo.SplitSuperBundles)
                        {
                            string name = completedAction.SuperBundleInfo.Name.Replace("win32", catalog);
                            srcPath = m_fs.ResolvePath($"native_patch/{name}.toc");
                            if (!m_hasPatchFolder)
                            {
                                srcPath = m_fs.ResolvePath($"native_data/{name}.toc");
                            }
                            sbFi = new FileInfo(modDataPath + m_patchPath + "/" + name + ".toc");
                            if (!sbFi.Exists && srcPath != string.Empty)
                            {
                                Directory.CreateDirectory(sbFi.DirectoryName);

                                if (m_useAltSymLink)
                                {
                                    Utils.File.CreateSymbolicLink(sbFi.FullName, srcPath);
                                }
                                else
                                {
                                    cmdArgs.Add(new SymLinkStruct(sbFi.FullName, srcPath, false));
                                }
                            }
                        }

                        if (completedAction.HasSb)
                        {
                            srcPath = m_fs.ResolvePath($"native_patch/{completedAction.SuperBundleInfo.Name}.sb");
                            if (!m_hasPatchFolder)
                            {
                                srcPath = m_fs.ResolvePath($"native_data/{completedAction.SuperBundleInfo.Name}.sb");
                            }
                            sbFi = new FileInfo(modDataPath + m_patchPath + "/" + completedAction.SuperBundleInfo.Name + ".sb");
                            if (!sbFi.Exists && srcPath != string.Empty)
                            {
                                Directory.CreateDirectory(sbFi.DirectoryName);

                                if (m_useAltSymLink)
                                {
                                    Utils.File.CreateSymbolicLink(sbFi.FullName, srcPath);
                                }
                                else
                                {
                                    cmdArgs.Add(new SymLinkStruct(sbFi.FullName, srcPath, false));
                                }
                            }

                            foreach (string catalog in completedAction.SuperBundleInfo.SplitSuperBundles)
                            {
                                string name = completedAction.SuperBundleInfo.Name.Replace("win32", catalog);
                                srcPath = m_fs.ResolvePath($"native_patch/{name}.sb");
                                if (!m_hasPatchFolder)
                                {
                                    srcPath = m_fs.ResolvePath($"native_data/{name}.sb");
                                }
                                sbFi = new FileInfo(modDataPath + m_patchPath + "/" + name + ".sb");
                                if (!sbFi.Exists && srcPath != string.Empty)
                                {
                                    Directory.CreateDirectory(sbFi.DirectoryName);

                                    if (m_useAltSymLink)
                                    {
                                        Utils.File.CreateSymbolicLink(sbFi.FullName, srcPath);
                                    }
                                    else
                                    {
                                        cmdArgs.Add(new SymLinkStruct(sbFi.FullName, srcPath, false));
                                    }
                                }
                            }
                        }
                    }
                }

                // fifa19-20 and madden20
                else if (ProfilesLibrary.IsLoaded(ProfileVersion.Fifa19, ProfileVersion.Fifa20, ProfileVersion.Madden20))
                {
                    DbObject layout = null;
                    using (DbReader reader = new DbReader(new FileStream(m_fs.BasePath + m_patchPath + "/layout.toc", FileMode.Open, FileAccess.Read), m_fs.CreateDeobfuscator()))
                        layout = reader.ReadDbObject();

                    FifaBundleAction.CasFileCount = m_fs.CasFileCount;
                    List<FifaBundleAction> actions = new List<FifaBundleAction>();
                    ManualResetEvent doneEvent = new ManualResetEvent(false);

                    // @todo: Added bundles

                    int totalTasks = 0;
                    foreach (CatalogInfo ci in m_fs.EnumerateCatalogInfos())
                    {
                        FifaBundleAction action = new FifaBundleAction(ci, doneEvent, this, cancelToken);
                        WorkerPool.Post(() => action.ThreadPoolCallback(null));
                        actions.Add(action);
                        Interlocked.Increment(ref m_numTasks);
                        totalTasks++;
                    }

                    while (m_numTasks != 0)
                    {
                        // show progress
                        cancelToken.ThrowIfCancellationRequested();
                        CheckFreeSpace();
                        ReportProgress(totalTasks - m_numTasks, totalTasks);
                        Thread.Sleep(1);
                    }

                    foreach (FifaBundleAction completedAction in actions)
                    {
                        if (completedAction.HasErrored)
                        {
                            // if any of the threads caused an exception, throw it to the global handler
                            // as the game data is now in an inconsistent state
                            throw completedAction.Exception;
                        }

                        if (completedAction.CasFiles.Count > 0)
                        {
                            DbObject installManifest = layout.GetValue<DbObject>("installManifest");
                            foreach (DbObject installChunk in installManifest.GetValue<DbObject>("installChunks"))
                            {
                                if (completedAction.CatalogInfo.Name.Equals("win32/" + installChunk.GetValue<string>("name")))
                                {
                                    foreach (int idx in completedAction.CasFiles.Keys)
                                    {
                                        DbObject casFileEntry = DbObject.CreateObject();
                                        casFileEntry.SetValue("id", idx);
                                        casFileEntry.SetValue("path", completedAction.CasFiles[idx]);
                                        installChunk.GetValue<DbObject>("files").Add(casFileEntry);
                                    }
                                    break;
                                }
                            }
                        }
                    }

                    // write out layout.toc with additional cas entries where required
                    using (DbWriter writer = new DbWriter(new FileStream(modDataPath + m_patchPath + "/layout.toc", FileMode.Create), true))
                        writer.Write(layout);
                }

                // swbf2, bfv, and sws
                else if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5, ProfileVersion.StarWarsSquadrons))
                {
                    List<ManifestBundleAction> actions = new List<ManifestBundleAction>();
                    ManualResetEvent doneEvent = new ManualResetEvent(false);

                    if (m_addedBundles.Count != 0)
                    {
                        int hash = Fnv1a.HashString("<none>");
                        // only new bundles that get files: the manifest can't list an empty one
                        foreach (string bundleName in m_addedBundles[hash])
                        {
                            int bundleHash = Fnv1.HashString(bundleName);
                            if (m_modifiedBundles.ContainsKey(bundleHash) && m_fs.GetManifestBundle(bundleHash) == null)
                                m_fs.AddManifestBundle(new ManifestBundleInfo() { hash = bundleHash });
                        }
                    }

                    Dictionary<string, List<ModBundleInfo>> tasks = new Dictionary<string, List<ModBundleInfo>>();
                    foreach (ModBundleInfo bundle in m_modifiedBundles.Values)
                    {
                        ManifestBundleInfo manifestBundle = m_fs.GetManifestBundle(bundle.Name);
                        if (manifestBundle == null)
                        {
                            App.Logger.LogWarning("Bundle {0:x8} was skipped: it wasn't found in the game or in an applied mod", bundle.Name);
                            continue;
                        }
                        // [SWBF2 fix] a bundle added by a mod has no files yet: the catalog ManifestBundleAction puts it in
                        string catalog = m_fs.GetCatalog(manifestBundle.files.Count == 0 ? new ManifestFileRef(1, false, 0) : manifestBundle.files[0].file);

                        if (!tasks.ContainsKey(catalog))
                            tasks.Add(catalog, new List<ModBundleInfo>());

                        tasks[catalog].Add(bundle);
                    }

                    int totalTasks = 0;
                    foreach (List<ModBundleInfo> task in tasks.Values)
                    {
                        ManifestBundleAction action = new ManifestBundleAction(task, doneEvent, this, cancelToken);
                        WorkerPool.Post(() => action.ThreadPoolCallback(null));
                        actions.Add(action);
                        Interlocked.Increment(ref m_numTasks);
                        totalTasks++;
                    }

                    while (m_numTasks != 0)
                    {
                        // show progress
                        cancelToken.ThrowIfCancellationRequested();
                        CheckFreeSpace();
                        ReportProgress(totalTasks - m_numTasks, totalTasks);
                        Thread.Sleep(1);
                    }

                    // [SWBF2 fix] data shared by many bundles is written once, in the catalog that is always installed, like the game does itself
                    bool shareData = ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII);

                    foreach (ManifestBundleAction completedAction in actions)
                    {
                        if (completedAction.Exception != null)
                        {
                            // if any of the threads caused an exception, throw it to the global handler
                            // as the game data is now in an inconsistent state
                            throw completedAction.Exception;
                        }

                        if (completedAction.DataRefs.Count > 0)
                        {
                            // add refs to be added to cas (and manifest)
                            for (int i = 0; i < completedAction.DataRefs.Count; i++)
                            {
                                CasFileEntry casFile = completedAction.FileInfos[i];
                                if (shareData && !casFile.IsBundle)
                                    casFile.FileInfo.file = new ManifestFileRef(0, false, 0);

                                m_casData.Add(m_fs.GetCatalog(casFile.FileInfo.file), completedAction.DataRefs[i], casFile.Entry, casFile.FileInfo);
                            }
                        }
                    }

                    // now process manifest chunk changes
                    if (m_modifiedSuperBundles.ContainsKey(0))
                    {
                        foreach (Guid id in m_modifiedSuperBundles[0].Modify.Chunks)
                        {
                            ChunkAssetEntry entry = m_modifiedChunks[id];
                            ManifestChunkInfo ci = m_fs.GetManifestChunk(entry.Id);

                            if (ci != null)
                            {
                                if (entry.TocChunkSpecialHack || shareData)
                                {
                                    // change to using the first catalog
                                    ci.file.file = new ManifestFileRef(0, false, 0);
                                }

                                m_casData.Add(m_fs.GetCatalog(ci.file.file), entry.Sha1, entry, ci.file);
                            }
                        }
                        foreach (Guid id in m_modifiedSuperBundles[0].Add.Chunks)
                        {
                            ChunkAssetEntry entry = m_modifiedChunks[id];

                            ManifestChunkInfo ci = new ManifestChunkInfo
                            {
                                guid = entry.Id,
                                file = new ManifestFileInfo { file = new ManifestFileRef(0, false, 0), isChunk = true }
                            };
                            m_fs.AddManifestChunk(ci);

                            m_casData.Add(m_fs.GetCatalog(ci.file.file), entry.Sha1, entry, ci.file);
                        }
                    }
                }

                // remaining games
                else
                {
                    // [Fork] superbundles, mod loading and handlers run on WorkerPool (CPU threads / priority options)
                    List<SuperBundleAction> actions = new List<SuperBundleAction>();
                    ManualResetEvent doneEvent = new ManualResetEvent(false);

                    foreach (string superBundle in m_fs.SuperBundles)
                    {
                        if (m_fs.ResolvePath(superBundle + ".toc") == "")
                            continue;

                        actions.Add(new SuperBundleAction(superBundle, doneEvent, this, m_modDirName + "/" + m_patchPath, cancelToken));
                    }

                    foreach (string superBundle in m_addedSuperBundles)
                        actions.Add(new SuperBundleAction(superBundle, doneEvent, this, m_modDirName + "/" + m_patchPath, cancelToken));

                    // [DAI fix] [MEA fix] start the biggest superbundles first; results are still used in the original order
                    List<SuperBundleAction> startOrder = new List<SuperBundleAction>(actions);
                    if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition, ProfileVersion.MassEffectAndromeda))
                        startOrder = actions.OrderByDescending(a => GetSuperBundleSize(a.SuperBundle)).ToList();

                    int totalTasks = actions.Count;
                    m_numTasks += totalTasks;
                    foreach (SuperBundleAction action in startOrder)
                        WorkerPool.Post(() => action.ThreadPoolCallback(null));

                    while (m_numTasks != 0)
                    {
                        // show progress
                        cancelToken.ThrowIfCancellationRequested();
                        CheckFreeSpace();
                        ReportProgress(totalTasks - m_numTasks, totalTasks);
                        if (progress.Due)
                            progress.Show($"{totalTasks - m_numTasks} of {totalTasks} superbundles done", startOrder.Select(a => a.Describe()));
                        Thread.Sleep(1);
                    }

                    foreach (SuperBundleAction completedAction in actions)
                    {
                        if (completedAction.HasErrored)
                        {
                            // if any of the threads caused an exception, throw it to the global handler
                            // as the game data is now in an inconsistent state
                            throw completedAction.Exception;
                        }

                        // [Fork] nothing to link when the game has no such file (a failed link now stops the build)
                        string tocSrcPath = completedAction.TocModified ? string.Empty : m_fs.ResolvePath(completedAction.SuperBundle + ".toc");
                        if (tocSrcPath != string.Empty)
                        {
                            FileInfo sbFi = new FileInfo(modDataPath + m_patchPath + "/" + completedAction.SuperBundle + ".toc");

                            if (!Directory.Exists(sbFi.DirectoryName))
                                Directory.CreateDirectory(sbFi.DirectoryName);

                            if (m_useAltSymLink)
                            {
                                Utils.File.CreateSymbolicLink(sbFi.FullName, tocSrcPath);
                            }
                            else
                            {
                                cmdArgs.Add(new SymLinkStruct(sbFi.FullName, tocSrcPath, false));
                            }
                        }

                        string sbSrcPath = completedAction.SbModified ? string.Empty : m_fs.ResolvePath(completedAction.SuperBundle + ".sb");
                        if (sbSrcPath != string.Empty)
                        {
                            FileInfo sbFi = new FileInfo(modDataPath + m_patchPath + "/" + completedAction.SuperBundle + ".sb");

                            if (!Directory.Exists(sbFi.DirectoryName))
                                Directory.CreateDirectory(sbFi.DirectoryName);

                            if (m_useAltSymLink)
                            {
                                Utils.File.CreateSymbolicLink(sbFi.FullName, sbSrcPath);
                            }
                            else
                            {
                                cmdArgs.Add(new SymLinkStruct(sbFi.FullName, sbSrcPath, false));
                            }
                        }

                        if (completedAction.CasRefs.Count != 0)
                        {
                            string catalogPath = m_fs.GetCatalogFromSuperBundle(completedAction.SuperBundle);
                            for (int i = 0; i < completedAction.CasRefs.Count; i++)
                                m_casData.Add(catalogPath, completedAction.CasRefs[i]);
                        }
                    }

                    // [Fork] the slowest superbundles go to the log, to see what holds up this step
                    foreach (SuperBundleAction slowAction in actions.Where(a => a.Seconds >= 1.0).OrderByDescending(a => a.Seconds).Take(3))
                    {
                        string details = (slowAction.ReadSeconds + slowAction.CompressSeconds > 0)
                            ? $" (unpacking {slowAction.ReadSeconds:0.0}s, compressing {slowAction.CompressBytes / 1048576.0:0} MB took {slowAction.CompressSeconds:0.0}s)"
                            : "";
                        slowSuperBundles.Add($"  {slowAction.SuperBundle} took {slowAction.Seconds:0.0}s{details}");
                    }
                }

                cancelToken.ThrowIfCancellationRequested();
                if (cmdArgs.Count > 0)
                {
                    DiagnosticLog.Log($"{cmdArgs.Count} links to unchanged toc/sb files to create");
                    if (!RunSymbolicLinkProcess(cmdArgs))
                    {
                        // [Fork] ModData missing these links was saved as finished, so the game started without them on every launch after
                        DiagnosticLog.Log("Some of those links could not be created");
                        if (!WineSupport.IsWine)
                            FrostyMessageBox.Show("Frosty needs to generate symbolic links, please ensure that you accept this so you don't have to regenerate ModData.", "Frosty Toolsuite");
                        if (!RunSymbolicLinkProcess(cmdArgs))
                        {
                            // [Linux fix] left for the next launch to rebuild, so nothing is deleted while links may still be appearing
                            if (!WineSupport.IsWine)
                                Directory.Delete(modDataPath, true);
                            FrostyMessageBox.Show(WineSupport.IsWine ? LinuxLinkFailedMessage : LinkFailedMessage, "Frosty Toolsuite");
                            return -1;
                        }
                    }
                }

                logStepTime("Applying mods");
                foreach (string line in slowSuperBundles)
                    App.Logger.Log(line);
                progress.Begin("Writing archive data");
                Logger.Log("Writing Archive Data");
                App.Logger.Log("Writing Archive Data");

                CheckFreeSpace(m_casData.EnumerateEntries().Sum(entry => entry.EnumerateDataRefs().Sum(sha1 => m_archiveData.TryGetValue(sha1, out ArchiveInfo info) ? (long)info.Data.Length : 0)));

                int totalEntries = m_casData.CountEntries();
                int currentEntry = 0;
                if (totalEntries > 0)
                {
                    ReportProgress(currentEntry, totalEntries);
                }

                // write out cas and modify cats
                foreach (CasDataEntry entry in m_casData.EnumerateEntries())
                {
                    if (!entry.HasEntries)
                        continue;

                    cancelToken.ThrowIfCancellationRequested();
                    if (!File.Exists(modDataPath + m_patchPath + "\\" + entry.Catalog + "\\cas.cat"))
                    {
                        if (!File.Exists(m_fs.BasePath + "data\\" + entry.Catalog + "\\cas.cat"))
                            continue;

                        using (NativeReader reader = new NativeReader(new FileStream(m_fs.BasePath + "data\\" + entry.Catalog + "\\cas.cat", FileMode.Open, FileAccess.Read)))
                        {
                            FileInfo fi = new FileInfo(modDataPath + m_patchPath + "\\" + entry.Catalog + "\\cas.cat");
                            if (!fi.Directory.Exists)
                                Directory.CreateDirectory(fi.Directory.FullName);

                            using (NativeWriter writer = new NativeWriter(new FileStream(modDataPath + m_patchPath + "\\" + entry.Catalog + "\\cas.cat", FileMode.Create)))
                            {
                                writer.Write(reader.ReadBytes(0x23C));
                                writer.Write(0x00);
                                writer.Write(0x00);
                                if (ProfilesLibrary.IsLoaded(ProfileVersion.MassEffectAndromeda,
                                    ProfileVersion.Fifa17,
                                    ProfileVersion.Fifa18,
                                    ProfileVersion.StarWarsBattlefrontII,
                                    ProfileVersion.NeedForSpeedPayback,
                                    ProfileVersion.Madden19,
                                    ProfileVersion.Battlefield5,
                                    ProfileVersion.StarWarsSquadrons))
                                {
                                    writer.Write(0x00);
                                    writer.Write(0x00);
                                    writer.Write(-1);
                                    writer.Write(-1);
                                }
                            }
                        }
                    }

                    if (progress.Due)
                        progress.Show($"{currentEntry} of {totalEntries}", new[] { entry.Catalog });
                    WriteArchiveData(modDataPath + m_patchPath + "\\" + entry.Catalog, entry);

                    ReportProgress(currentEntry++, totalEntries);
                }

                cancelToken.ThrowIfCancellationRequested();

                logStepTime("Writing archive data");
                progress.Begin("Writing manifest");
                Logger.Log("Writing Manifest");
                App.Logger.Log("Writing Manifest");

                // finally copy in the left over patch data
                if (m_modifiedFs.Count > 0)
                {
                    m_fs.WriteInitFs(m_fs.BasePath + m_patchPath + "/initfs_win32", modDataPath + m_patchPath + "/initfs_win32", m_modifiedFs);
                }
                else
                {
                    CopyInitFsIfChanged(Path.Combine(m_fs.BasePath, m_patchPath, "initfs_win32"), Path.Combine(modDataPath, m_patchPath, "initfs_win32"));
                }


                if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition,
                    ProfileVersion.Battlefield4,
                    ProfileVersion.NeedForSpeed,
                    ProfileVersion.PlantsVsZombiesGardenWarfare2,
                    ProfileVersion.NeedForSpeedRivals))
                {
                    // modify layout.toc for any new superbundles added
                    DbObject layout = null;
                    using (DbReader reader = new DbReader(new FileStream(m_fs.BasePath + m_patchPath + "/layout.toc", FileMode.Open, FileAccess.Read), m_fs.CreateDeobfuscator()))
                        layout = reader.ReadDbObject();

                    foreach (string path in Directory.EnumerateFiles(modDataPath + m_patchPath, "*.sb", SearchOption.AllDirectories))
                    {
                        // remove path, and extension and replace \ with /
                        string sbName = path.Replace(modDataPath + m_patchPath + "\\", "").Replace("\\", "/").Replace(".sb", "");
                        foreach (DbObject entry in layout.GetValue<DbObject>("superBundles"))
                        {
                            if (entry.GetValue<string>("name").Equals(sbName, StringComparison.OrdinalIgnoreCase))
                            {
                                entry.RemoveValue("same");
                                entry.SetValue("delta", true);
                            }
                        }
                    }

                    using (DbWriter writer = new DbWriter(new FileStream(modDataPath + m_patchPath + "/layout.toc", FileMode.Create), true))
                        writer.Write(layout);
                }

                else if (!ProfilesLibrary.IsLoaded(ProfileVersion.Fifa19, ProfileVersion.Fifa20, ProfileVersion.Madden20))
                {
                    DbObject layout = null;
                    using (DbReader reader = new DbReader(new FileStream(m_fs.ResolvePath("layout.toc"), FileMode.Open, FileAccess.Read), m_fs.CreateDeobfuscator()))
                        layout = reader.ReadDbObject();

                    // write out new manifest
                    if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5, ProfileVersion.StarWarsSquadrons))
                    {
                        DbObject manifest = layout.GetValue<DbObject>("manifest");
                        ManifestFileRef fileRef = (ManifestFileRef)manifest.GetValue<int>("file");

                        byte[] tmpBuf = m_fs.WriteManifest();
                        string catalog = m_fs.GetCatalog(fileRef);

                        // find the next available cas
                        int casIndex = 1;
                        while (File.Exists(modDataPath + m_patchPath + "/" + (string.Format("{0}\\cas_{1}.cas", catalog, casIndex.ToString("D2")))))
                            casIndex++;

                        Sha1 sha1 = Utils.GenerateSha1(tmpBuf);

                        m_archiveData.TryAdd(sha1, new ArchiveInfo() { Data = tmpBuf });
                        WriteArchiveData(modDataPath + m_patchPath + "/" + catalog, new CasDataEntry("", sha1));

                        manifest.SetValue("size", tmpBuf.Length);
                        manifest.SetValue("offset", 0);
                        manifest.SetValue("sha1", sha1);
                        if (ProfilesLibrary.IsLoaded(ProfileVersion.Battlefield5)) //more patch directory shenanigans
                            manifest.SetValue("file", (int)new ManifestFileRef(fileRef.CatalogIndex, false, casIndex));
                        else
                            manifest.SetValue("file", (int)new ManifestFileRef(fileRef.CatalogIndex, true, casIndex));
                    }

                    // add any new superbundles
                    if (m_addedSuperBundles.Count > 0)
                    {
                        foreach (string superBundle in m_addedSuperBundles)
                        {
                            DbObject sbobj = new DbObject();
                            sbobj.SetValue("name", superBundle);
                            layout.GetValue<DbObject>("superBundles").Add(sbobj);

                            DbObject chunk = (DbObject)layout.GetValue<DbObject>("installManifest").GetValue<DbObject>("installChunks")[1];
                            chunk.GetValue<DbObject>("superbundles").Add(superBundle);
                        }
                    }

                    string layoutLocation = modDataPath + m_patchPath + "/layout.toc";
                    if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5, ProfileVersion.StarWarsSquadrons))
                        layoutLocation = modDataPath + "Data/layout.toc";

                    using (DbWriter writer = new DbWriter(new FileStream(layoutLocation, FileMode.Create), true))
                        writer.Write(layout);
                }

                // fifa17, bf4, nfs, nfsr, gw2 (dai writes its own after this block)
                if (ProfilesLibrary.IsLoaded(ProfileVersion.Fifa17,
                    ProfileVersion.Battlefield4,
                    ProfileVersion.NeedForSpeed,
                    ProfileVersion.NeedForSpeedRivals,
                    ProfileVersion.PlantsVsZombiesGardenWarfare2))
                {
                    // copy additional files
                    CopyFileIfRequired(m_fs.BasePath + m_patchPath + "/../package.mft", modDataPath + m_patchPath + "/../package.mft");
                }

                // swbf2, bfv, sws
                if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5, ProfileVersion.StarWarsSquadrons))
                {
                    // copy from old data to new data
                    CopyFileIfRequired(m_fs.BasePath + "Data/chunkmanifest", modDataPath + "Data/chunkmanifest");
                    if (m_modifiedFs.Count > 0 || BattlefrontModelMemory.Enabled)
                    {
                        m_fs.WriteInitFs(m_fs.BasePath + "Data/initfs_Win32", modDataPath + "Data/initfs_Win32", m_modifiedFs, BattlefrontModelMemory.Enabled ? BattlefrontModelMemory.Raise : (Action<string, DbObject>)null);
                    }
                    else
                    {
                        CopyInitFsIfChanged(Path.Combine(m_fs.BasePath, "Data", "initfs_Win32"), Path.Combine(modDataPath, "Data", "initfs_Win32"));
                    }
                }

                // Process DEX Mods              
                string dexModPath = Path.Combine(modDataPath, m_patchPath, "DAVExtender");
                DirectoryInfo dexModDir = new DirectoryInfo(dexModPath);

                if (Directory.Exists(dexModPath))
                {
                    dexModDir.Delete(true);
                }

                foreach (FrostyMod mod in modList)
                {
                    if (mod.NewFormat && mod.ModDetails.HasDexResource)
                    {
                        Parallel.ForEach(mod.Resources, resource =>
                        {
                            if (resource.Type == ModResourceType.Embedded && resource.Name == "DexResource" && resource.Size != 0)
                            {
                                Directory.CreateDirectory(Path.Combine(dexModPath, mod.Filename));

                                byte[] dexResource = mod.GetResourceData(resource);

                                Stream data = new MemoryStream(dexResource);

                                ZipArchive archive = new ZipArchive(data);
                                archive.ExtractToDirectory(Path.Combine(dexModPath, mod.Filename));
                            }
                        });
                    }
                }

                // create the frosty mod list file
                File.WriteAllText(Path.Combine(modDataPath, m_patchPath, "mods.json"), JsonConvert.SerializeObject(currentModInfoList, Formatting.Indented));
                string contentStamp = ReadStamp(ContentStamp);
                File.WriteAllLines(dataVersionPath, new[] { ModDataMarker, ModsJsonStamp(modDataPath), contentStamp, ReadStamp(() => WrittenFilesStamp(modDataPath)) });
                ModDataChanging = false;
                ModDataBuilt = true;
                logStepTime("Writing manifest");
                if (DiagnosticLog.Enabled)
                    LogDiagnostics(() => LogModDataContents(modDataPath));

                // stopwatch
                watch.Stop();
                if (watch.Elapsed.Minutes > 0)
                {
                    App.Logger.Log($"Applied Mods in {watch.Elapsed.Minutes}m {watch.Elapsed.Seconds}s ({WorkerPool.MaxThreads} CPU threads)");
                }
                else
                {
                    App.Logger.Log($"Applied Mods in {watch.Elapsed.TotalSeconds:0.0}s ({WorkerPool.MaxThreads} CPU threads)");
                }
                if (oldFilesStamp != null)
                    LogRebuildResult(marker, oldFilesStamp, contentStamp);

                // [Fork] the most memory the build used and what is left once its data is let go, to see what a change does to memory
                MemoryPeak memory = m_memory;
                ReleaseBuildData();
                string memoryLine = memory.Finish(true);
                if (memoryLine != null)
                    App.Logger.Log(memoryLine);
            }
            else
            {
                App.Logger.Log(BuildOnly ? "ModData is already up to date." : "Launching with previously generated data.");
            }

            // [DAI fix] written on every launch, so a changed patch version choice needs no rebuild
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
                DaiPatchVersion.WriteModDataManifest(m_fs.BasePath, modDataPath, App.Logger);

            if (BuildOnly)
            {
                App.Logger.Log("Done");
                GC.Collect();
                return 0;
            }

            cancelToken.ThrowIfCancellationRequested();

            // [Fork] a game the EA app started during the build runs on ModData that wasn't finished
            if (ModDataBuilt && checkGame && IsGameRunning())
            {
                if (!EndRunningGame(true))
                    return -1;

                // the EA app needs a moment after a game closes
                Logger.Log("Waiting a moment before launching");
                Thread.Sleep(3000);
                cancelToken.ThrowIfCancellationRequested();
            }

            bool usesCryptBase = UsesCryptBase;
            if (usesCryptBase)
            {
                // delete old useless bcrypt
                if (File.Exists(m_fs.BasePath + "bcrypt.dll"))
                    File.Delete(m_fs.BasePath + "bcrypt.dll");

                // copy over new CryptBase
                CopyFileIfRequired("ThirdParty/CryptBase.dll", m_fs.BasePath + "CryptBase.dll");
                if (CryptBaseMissing(m_fs.BasePath))
                {
                    const string missing = "CryptBase.dll is missing from Frosty's ThirdParty folder and the game folder, so the game won't load mods. Antivirus may have removed it: restore it from the Frosty download and allow it in your antivirus";
                    App.Logger.LogWarning(missing);
                    DiagnosticLog.Log(missing);
                }
                if (DiagnosticLog.Enabled)
                    DiagnosticLog.Log("Frosty's CryptBase.dll in the game folder: " + DiagnosticLog.DescribeFile(m_fs.BasePath + "CryptBase.dll"));
            }

            // [DAV fix] install the version.dll startup shim so the bypass loads early
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
            {
                string shimResult = StartupShim.Apply(m_fs.BasePath, "ThirdParty", Config.Get<bool>("EarlyModLoader", true));
                if (!string.IsNullOrEmpty(shimResult))
                {
                    App.Logger.Log(shimResult);
                    DiagnosticLog.Log(shimResult);
                    if (DiagnosticLog.Enabled)
                        DiagnosticLog.Log("Early mod loader version.dll in the game folder: " + DiagnosticLog.DescribeFile(m_fs.BasePath + "version.dll"));
                }
                else
                {
                    App.Logger.Log("Early mod loader is off (Options > Dragon Age The Veilguard > Early Mod Loader).");
                }

                // removing needs Frosty's marker, so it's safe on any copy
                bool noRestart = Config.Get<bool>("SteamNoRestart", false);
                if (!noRestart || SteamCompatMode.IsSteamCopy(m_fs.BasePath, m_fs.Head))
                {
                    string appIdResult = SteamAppIdFile.Apply(m_fs.BasePath, "1845910", noRestart);
                    if (!string.IsNullOrEmpty(appIdResult))
                    {
                        App.Logger.Log(appIdResult);
                        DiagnosticLog.Log(appIdResult);
                    }
                }
            }
            CopyFileIfRequired(m_fs.BasePath + "user.cfg", modDataPath + "user.cfg");

            // [MEC fix] gets the game past EA's shut down servers
            if (ProfilesLibrary.IsLoaded(ProfileVersion.MirrorsEdgeCatalyst) && MirrorsEdgeOfflineFix.Enabled)
                MirrorsEdgeOfflineFix.Install(m_fs.BasePath);

            // FIFA games require a fifaconfig workaround
            if (ProfilesLibrary.IsLoaded(ProfileVersion.Fifa17,
                ProfileVersion.Fifa18,
                ProfileVersion.Fifa19,
                ProfileVersion.Fifa20))
            {
                FileInfo fi = new FileInfo(m_fs.BasePath + "FIFASetup\\fifaconfig_orig.exe");
                if (!fi.Exists)
                {
                    fi = new FileInfo(m_fs.BasePath + "FIFASetup\\fifaconfig.exe");
                    fi.MoveTo(fi.FullName.Replace(".exe", "_orig.exe"));
                }

                CopyFileIfRequired("thirdparty/fifaconfig.exe", m_fs.BasePath + "FIFASetup\\fifaconfig.exe");
            }

            // [Fork] Diagnostic Logging: ModData's links and rewritten files, built now or reused
            if (DiagnosticLog.Enabled)
            {
                LogDiagnostics(() => ModDataDiagnostics.CheckLinks(modDataPath));
                LogDiagnostics(() => ModDataDiagnostics.CheckRewrittenFiles(m_fs, modDataPath));
            }

            // [Linux fix] Wine uses its own cryptbase/version.dll unless told to use the game folder's
            if (WineSupport.IsWine && usesCryptBase && !PrepareWineDlls(m_fs.BasePath, m_modDirName))
            {
                App.Logger.Log("Launch cancelled");
                return -1;
            }

            if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
            {
                SteamFirst.Wait(m_fs.BasePath, Logger, cancelToken);
                ShowFirstStartMessage(modDataPath);
            }

            // launch the game (redirecting to the modPath directory)
            Logger.Log("Launching Game");

            try
            {
                //KillEADesktop();
                //ModifyInstallerData($"-dataPath \"{modDataPath.Trim('\\')}\" {additionalArgs}");
                LaunchGame(m_fs.BasePath, m_modDirName, modDataPath, additionalArgs);
                //WaitForGame();
                //CleanUpInstalledData();
            }
            catch (Exception ex)
            {
                App.Logger.Log("Error Launching Game: " + ex);
            }

            App.Logger.Log("Done");

            GC.Collect();
            return 0;
        }

        // [Fork] a game left running (e.g. its window closed but the process stayed) can be ended from here
        // launching false: for Build ModData and Delete ModData, which can't change ModData while the game has it open
        public bool EndRunningGame(bool launching) => EndRunningGame(launching, ProfilesLibrary.ProfileName, ProfilesLibrary.DisplayName, null);

        // when the player agreed to end the game: if it comes back by itself within a minute, it is ended once more without asking
        private DateTime m_gameEnded;

        // [DS fix] ModData of the pack being launched or built, null in other games
        private string m_deadSpaceModData;

        // the player chose End Game Only
        public bool EndedGameOnly { get; private set; }

        // nextGame: Launch on the Load Profile window is about to start another game, and the EA app signs out when two run at once
        public bool EndRunningGame(bool launching, string processName, string gameName, string nextGame)
        {
            List<int> ids = GetRunningGameIds(processName, null);
            if (ids.Count == 0)
                return true;

            string idText = string.Join(", ", ids);
            string step = launching ? "Launch" : "ModData";
            DiagnosticLog.Log($"{step}: {processName}.exe is already running (process ID {idText})");

            bool endOnly = false;
            bool cameBack = (DateTime.UtcNow - m_gameEnded).TotalSeconds < 60;
            if (cameBack)
            {
                App.Logger.Log("{0} started again by itself, so it is ended again", gameName);
            }
            else if (nextGame != null)
            {
                if (FrostyMessageBox.Show($"{gameName} is still running (process ID {idText}), so {nextGame} can't be launched yet.\r\n\r\nDo you want Frosty to end {gameName} now and then launch {nextGame}? Anything not saved in {gameName} will be lost.",
                    "Frosty Toolsuite", System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes)
                {
                    DiagnosticLog.Log("Launch: cancelled, the other game was left running");
                    return false;
                }
            }
            else if (!launching)
            {
                if (FrostyMessageBox.Show($"{gameName} is running (process ID {idText}), and Frosty can't change its ModData while the game is using it.\r\n\r\nDo you want Frosty to end {gameName} now? Anything not saved in the game will be lost.",
                    "Frosty Toolsuite", System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes)
                {
                    DiagnosticLog.Log("ModData: cancelled, the game was left running");
                    return false;
                }
            }
            else if (!Config.Get<bool>("TerminateStuckGame", true))
            {
                if (FrostyMessageBox.Show($"{gameName} is already running (process ID {idText}), so it can't be launched again. This can happen when the game closes but doesn't fully shut down.{SlowStartNote()}\r\n\r\nDo you want Frosty to turn on Terminate Stuck Game and end {gameName} now? Anything not saved in that game will be lost. The option can be turned off again in Options.",
                    "Frosty Toolsuite", System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes)
                {
                    DiagnosticLog.Log("Launch: cancelled, the game was left running (Terminate Stuck Game is off)");
                    return false;
                }

                Config.Add("TerminateStuckGame", true);
                Config.Save();
                DiagnosticLog.Log("Launch: Terminate Stuck Game turned on");
            }
            else
            {
                System.Windows.MessageBoxResult answer = FrostyMessageBox.ShowYesNoCancel($"{gameName} is still running (process ID {idText}), so it can't be launched again yet. This can happen when the game closes but doesn't fully shut down.{SlowStartNote()}\r\n\r\nFrosty can end it and launch it again, or only end it. Anything not saved in that game will be lost.",
                    "Frosty Toolsuite", "End and Launch", "End Game Only");
                if (answer != System.Windows.MessageBoxResult.Yes && answer != System.Windows.MessageBoxResult.No)
                {
                    DiagnosticLog.Log("Launch: cancelled, the game was left running");
                    return false;
                }
                endOnly = answer == System.Windows.MessageBoxResult.No;
            }

            // the question can stay open for a while, and Windows reuses process IDs
            ids = GetRunningGameIds(processName, null);

            Logger.Log("Ending the running game");
            List<int> denied = new List<int>();
            foreach (int id in ids)
            {
                try
                {
                    using (Process process = Process.GetProcessById(id))
                        process.Kill();
                }
                catch (ArgumentException)
                {
                    // already exited
                }
                catch (System.ComponentModel.Win32Exception e)
                {
                    // Windows gives the same "access denied" for a process that is already closing
                    bool closing = MayEndProcess(id);
                    DiagnosticLog.Log($"{step}: could not end process {id}: {e.Message}{(closing ? " (it is already closing, admin rights aren't the problem)" : "")}");
                    if (!closing)
                        denied.Add(id);
                }
                catch (Exception e)
                {
                    DiagnosticLog.Log($"{step}: could not end process {id}: {e.Message}");
                }
            }

            bool adminRefused = false;
            bool adminFailed = false;
            bool endedAsAdmin = false;
            denied = GetRunningGameIds(processName, denied);
            if (denied.Count > 0)
            {
                DiagnosticLog.Log($"{step}: asking for admin rights to end the game");
                try
                {
                    ProcessStartInfo info = new ProcessStartInfo("taskkill.exe", "/F " + string.Join(" ", denied.Select(id => "/PID " + id)))
                    {
                        UseShellExecute = true,
                        Verb = "runas",
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    using (Process taskkill = Process.Start(info))
                    {
                        endedAsAdmin = true;
                        if (taskkill != null)
                            DiagnosticLog.Log($"{step}: taskkill as admin {(taskkill.WaitForExit(15000) ? "finished with exit code " + DescribeExitCode(taskkill) : "didn't finish within 15s")}");
                    }
                }
                catch (System.ComponentModel.Win32Exception e)
                {
                    // 1223: the Windows admin prompt was answered No
                    adminRefused = e.NativeErrorCode == 1223;
                    adminFailed = !adminRefused;
                    DiagnosticLog.Log($"{step}: ending the game as admin failed: {e.Message}");
                }
            }

            Logger.Log("Waiting for the game to close");
            Stopwatch wait = Stopwatch.StartNew();
            while (GetRunningGameIds(processName, ids).Count > 0 && !adminRefused && !adminFailed && wait.Elapsed.TotalSeconds < 20)
                Thread.Sleep(250);

            List<int> left = GetRunningGameIds(processName, ids);
            if (left.Count == 0)
            {
                DiagnosticLog.Log($"{step}: the old game process closed after {wait.Elapsed.TotalSeconds:0.0}s");
                m_gameEnded = cameBack ? DateTime.MinValue : DateTime.UtcNow;
                if (m_deadSpaceModData != null)
                    MarkGameClosed(m_deadSpaceModData);
                if (!endOnly)
                    return true;

                EndedGameOnly = true;
                App.Logger.Log("{0} was ended, nothing was launched", gameName);
                FrostyMessageBox.Show($"{gameName} was ended. Frosty didn't launch it again.", "Frosty Toolsuite");
                return false;
            }

            bool stuck = !adminRefused && !adminFailed;
            DiagnosticLog.Log($"{step}: the game is still running (process ID {string.Join(", ", left)}), cancelled. Reason: {(stuck ? "not gone after the wait" : adminRefused ? "admin prompt declined" : "admin prompt failed")}");
            if (stuck)
            {
                if (m_deadSpaceModData != null)
                    MarkGameClosed(m_deadSpaceModData);
                FrostyMessageBox.Show($"{gameName} (process ID {string.Join(", ", left)}) seems to be stuck while closing. Windows was told to end it{(endedAsAdmin ? " with admin rights" : "")}, but it was still there after {wait.Elapsed.TotalSeconds:0} seconds.{(endedAsAdmin ? "" : " Running Frosty as administrator usually doesn't help.")}\r\n\r\n1. Wait a minute. It may still close by itself.\r\n2. {(launching ? "Launch the game again from Frosty." : "Try again in Frosty.")}\r\n3. If you see this message again, restart your PC. Choose Restart instead of Shut down.",
                    "Frosty Toolsuite");
                return false;
            }

            string reason = adminRefused ? "Windows needs admin rights to end it, and the admin prompt was declined." : "Windows needs admin rights to end it, and Frosty couldn't ask for them.";
            FrostyMessageBox.Show($"Frosty couldn't end {gameName} (process ID {string.Join(", ", left)}). {reason}\r\n\r\nTo end it yourself:\r\n1. Press Ctrl+Shift+Esc to open Task Manager. If that doesn't open it, press Ctrl+Alt+Del and choose Task Manager.\r\n2. If it opens as a small window, click More details.\r\n3. Go to the Details tab (on Windows 11 it's in the list on the left).\r\n4. Find {processName}.exe, right-click it and choose End task.\r\n5. If Windows asks whether you want to end it, click End process.\r\n6. {(launching ? "Launch the game again from Frosty." : "Try again in Frosty.")}\r\n\r\nIf it still won't close, restart your PC.",
                "Frosty Toolsuite");
            return false;
        }

        public static bool IsGameRunning() => GetRunningGameIds(ProfilesLibrary.ProfileName, null).Count > 0;

        // ids of the game's processes still running; only those in 'among' when it is given
        private static List<int> GetRunningGameIds(string processName, List<int> among)
        {
            List<int> ids = new List<int>();
            foreach (Process process in Process.GetProcessesByName(processName))
            {
                if (among == null || among.Contains(process.Id))
                    ids.Add(process.Id);
                process.Dispose();
            }
            return ids;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        // whether Windows lets Frosty end this process, without ending it
        private static bool MayEndProcess(int id)
        {
            const uint processTerminate = 1;
            IntPtr handle = OpenProcess(processTerminate, false, id);
            if (handle == IntPtr.Zero)
                return false;
            CloseHandle(handle);
            return true;
        }

        private static string DescribeExitCode(Process process)
        {
            try
            {
                return process.ExitCode.ToString();
            }
            catch (Exception e)
            {
                return $"unknown ({e.Message})";
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);

        // [DS fix] a start that lasted this long has its shaders; the slowest first start seen took a bit over a minute
        private const int ShadersReadySeconds = 180;

        // an unknown close time counts as long enough, or the message would come back at every launch when Frosty closes after launching
        private static bool ShadersReady(DateTime started, DateTime closed, string mark) => mark == ReadyMarker || closed == DateTime.MaxValue || (closed - started).TotalSeconds >= ShadersReadySeconds;

        // a few seconds can also be the game handing over to the EA app, which then starts it again
        private const int HandOverSeconds = 20;

        private static bool CutShort(DateTime started, DateTime closed, string mark) => !ShadersReady(started, closed, mark) && (mark == ShortMarker || (closed - started).TotalSeconds >= HandOverSeconds);

        // what the next start keeps from the last one
        private static string NextMark(DateTime started, DateTime closed, string mark) => ShadersReady(started, closed, mark) ? ReadyMarker : CutShort(started, closed, mark) ? ShortMarker : "";

        private string SlowStartNote()
        {
            if (m_deadSpaceModData == null || !TryReadLastLaunch(m_deadSpaceModData, out DateTime started, out DateTime closed, out string mark) || mark == ReadyMarker || closed != DateTime.MaxValue)
                return "";

            double seconds = (DateTime.UtcNow - started).TotalSeconds;
            return (seconds < 0 || seconds >= ShadersReadySeconds) ? "" : $"\r\n\r\nIt was started {seconds:0} seconds ago and may still be preparing its shaders. A black screen is normal then and can last a minute or longer, so waiting may be all it needs.";
        }

        // [DS fix] Windows keeps shaders per exe path, so a new pack starts without any and looks frozen
        private static void ShowFirstStartMessage(string modDataPath)
        {
            bool startedBefore = TryReadLastLaunch(modDataPath, out DateTime started, out DateTime closed, out string mark);
            if ((startedBefore ? !CutShort(started, closed, mark) : File.Exists(Path.Combine(modDataPath, LastStartFileName))) || !Config.Get<bool>(Frosty.Core.Windows.DeadSpaceOptionsData.FirstStartMessageKey, true, ConfigScope.Game))
                return;

            bool dontAsk = false;
            string text = startedBefore
                ? "The last start of this pack was cut short, so Dead Space may still have to prepare its shaders. The screen can stay black for a minute or longer.\r\n\r\nPlease don't close the game, even if it looks frozen. Later starts will be faster."
                : "This is the first start of this pack. Dead Space has to prepare its shaders, so the screen can stay black for a minute or longer.\r\n\r\nPlease don't close the game. The next start will be faster.";
            FrostyMessageBox.Show(text, startedBefore ? "Dead Space: Slow Start" : "Dead Space: First Start", System.Windows.MessageBoxButton.OK, ref dontAsk);
            if (dontAsk)
            {
                Config.Add(Frosty.Core.Windows.DeadSpaceOptionsData.FirstStartMessageKey, false, ConfigScope.Game);
                Config.Save();
            }
        }

        // [DS fix] hard links to the exe, its DLLs and add-ons in the game folder (same drive, no extra space), checked each launch so a game update or a new add-on is picked up
        private static string PrepareExeInModData(string basePath, string modDataPath)
        {
            string exeName = $"{ProfilesLibrary.ProfileName}.exe";
            bool addOns = Config.Get<bool>(Frosty.Core.Windows.DeadSpaceOptionsData.AddOnsKey, true, ConfigScope.Game);
            bool listedAll = true;

            DeadSpaceOtherFrosty.RemoveFromModData(modDataPath);

            List<string> files = new List<string> { exeName };
            if (addOns)
            {
                string root = basePath.TrimEnd('\\', '/');
                List<string> found = new List<string>();
                listedAll = ListGameFolderFiles(root, root, modDataPath, found);
                files.AddRange(found.Where(f => !f.Equals(exeName, StringComparison.OrdinalIgnoreCase)));
            }
            else
            {
                files.AddRange(Directory.EnumerateFiles(basePath, "*.dll").Select(Path.GetFileName).Where(f => !DeadSpaceOtherFrosty.SkipFile(basePath, f)));
                if (Directory.Exists(Path.Combine(basePath, "x64")))
                    files.AddRange(Directory.EnumerateFiles(Path.Combine(basePath, "x64"), "*.dll").Select(f => Path.Combine("x64", Path.GetFileName(f))));
            }

            // a folder link here (left by a manual test) would put the DLLs into the game's own x64 folder
            DirectoryInfo x64Folder = new DirectoryInfo(Path.Combine(modDataPath, "x64"));
            if (x64Folder.Exists && x64Folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                if (WineSupport.IsWine)
                    WineSupport.RemoveLink(x64Folder.FullName);
                else
                    x64Folder.Delete(false);
            }

            string listPath = Path.Combine(modDataPath, LinkedFilesListName);
            bool firstRun = !File.Exists(listPath);
            Dictionary<string, string> linkedBefore = ReadLinkedFiles(listPath);
            bool listReadable = linkedBefore != null;
            if (!listReadable)
                linkedBefore = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // entries are only dropped when the file was found to be someone else's or was removed
            Dictionary<string, string> linkedNow = new Dictionary<string, string>(linkedBefore, StringComparer.OrdinalIgnoreCase);
            int relinked = 0, kept = 0;

            foreach (string file in files)
            {
                try
                {
                    LinkResult result = LinkIntoModData(basePath, modDataPath, file, file == exeName, firstRun, linkedBefore);
                    if (result == LinkResult.Kept)
                    {
                        kept++;
                        linkedNow[file] = KeptMarker;
                    }
                    else if (result != LinkResult.Skipped)
                    {
                        if (result == LinkResult.Linked)
                            relinked++;
                        linkedNow[file] = DescribeForList(Path.Combine(modDataPath, file));
                    }
                }
                catch (Exception ex) when (file != exeName)
                {
                    App.Logger.Log($"Could not link {file} into ModData: {ex.Message}");
                    DiagnosticLog.Log($"Could not link {file} into ModData: {ex.Message}");
                }
            }

            int removed = 0;
            if (listReadable)
            {
                // a folder that couldn't be listed doesn't mean its add-ons were removed
                if (listedAll)
                    removed = RemoveOldLinks(basePath, modDataPath, linkedBefore, files, addOns, linkedNow);
                try
                {
                    File.WriteAllLines(listPath, linkedNow.Select(f => f.Key + "|" + f.Value));
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Log($"Could not write {LinkedFilesListName}: {ex.Message}");
                }
            }
            DiagnosticLog.Log($"Dead Space: {files.Count} files from the game folder, {relinked} linked into ModData now, {kept} left as they are because ModData has its own copy, {removed} old links removed");

            // stops the Steam API from restarting the game from its normal folder
            if (File.Exists(Path.Combine(basePath, "steam_api64.dll")))
                File.WriteAllText(Path.Combine(modDataPath, "steam_appid.txt"), DeadSpaceSteamAppId);

            return Path.Combine(modDataPath, exeName);
        }

        private const string DeadSpaceSteamAppId = "1693980";
        private const string LinkedFilesListName = "FrostyLinkedFiles.txt";
        private const string KeptMarker = "kept";
        private const string LastStartFileName = "FrostyLastLaunch.txt";
        private const string ReadyMarker = "ready";
        private const string ShortMarker = "short";
        private static readonly object s_linkLock = new object();
        private static readonly HashSet<string> ProgramExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".exe", ".dll", ".asi", ".sys", ".bat", ".cmd", ".ps1", ".vbs", ".com", ".scr" };

        // [DS fix] files add-ons make in ModData (screenshots, presets, logs) move to the game folder and are linked back; program files stay, and a game folder file is never replaced
        public static void SaveAddOnFiles(string basePath, string modDataPath)
        {
            if (!Config.Get<bool>(Frosty.Core.Windows.DeadSpaceOptionsData.AddOnsKey, true, ConfigScope.Game) || !Config.Get<bool>(Frosty.Core.Windows.DeadSpaceOptionsData.SaveFilesKey, true, ConfigScope.Game))
                return;

            lock (s_linkLock)
            {
                string listPath = Path.Combine(modDataPath, LinkedFilesListName);
                if (!File.Exists(listPath))
                    return;

                Dictionary<string, string> linked = ReadLinkedFiles(listPath);
                if (linked == null || !TryReadLastLaunch(modDataPath, out DateTime lastStart, out DateTime lastClose))
                    return;

                string root = modDataPath.TrimEnd('\\', '/');
                List<string> found = new List<string>();
                ListGameFolderFiles(root, root, "", found);

                int saved = 0;
                foreach (string file in found)
                {
                    FileInfo made = new FileInfo(Path.Combine(modDataPath, file));
                    string gameFile = Path.Combine(basePath, file);
                    string folder = Path.GetDirectoryName(file);
                    if (folder.Length > 0 && PathGoesThroughLink(basePath, folder))
                        continue;

                    try
                    {
                        // only files made while the game last ran from here, so files put in ModData by hand stay there
                        if (linked.ContainsKey(file) || made.CreationTimeUtc < lastStart || made.CreationTimeUtc > lastClose || File.Exists(gameFile) || Directory.Exists(gameFile)
                            || made.Attributes.HasFlag(FileAttributes.ReadOnly) || IsProgramFile(made.FullName))
                            continue;

                        Directory.CreateDirectory(Path.GetDirectoryName(gameFile));
                        File.Move(made.FullName, gameFile);
                        if (!CreateHardLink(made.FullName, gameFile, IntPtr.Zero))
                        {
                            DiagnosticLog.Log($"Dead Space: could not link {file} back into ModData (error {Marshal.GetLastWin32Error()}), left it in ModData");
                            File.Move(gameFile, made.FullName);
                            continue;
                        }
                        linked[file] = DescribeForList(made.FullName);
                        saved++;
                    }
                    catch (Exception ex)
                    {
                        DiagnosticLog.Log($"Dead Space: could not save {file} to the game folder: {ex.Message}");
                    }
                }

                if (saved > 0)
                {
                    try
                    {
                        File.WriteAllLines(listPath, linked.Select(f => f.Key + "|" + f.Value));
                    }
                    catch (Exception ex)
                    {
                        DiagnosticLog.Log($"Could not write {LinkedFilesListName}: {ex.Message}");
                    }
                }
                DiagnosticLog.Log($"Dead Space: {saved} files that add-ons made in ModData moved to the game folder");
            }
        }

        // start and close times of the last game run from this ModData; the close time is only known when Frosty saw the game close
        private static bool TryReadLastLaunch(string modDataPath, out DateTime started, out DateTime closed) => TryReadLastLaunch(modDataPath, out started, out closed, out _);

        // mark: whether an earlier start lasted long enough for the shaders (ready) or was cut short (short)
        private static bool TryReadLastLaunch(string modDataPath, out DateTime started, out DateTime closed, out string mark)
        {
            mark = "";
            started = DateTime.MaxValue;
            closed = DateTime.MaxValue;
            try
            {
                string path = Path.Combine(modDataPath, LastStartFileName);
                if (!File.Exists(path))
                    return false;

                string[] times = File.ReadAllText(path).Trim().Split('|');
                if (!long.TryParse(times[0], out long startTicks))
                    return false;
                started = new DateTime(startTicks, DateTimeKind.Utc);
                if (times.Length > 1 && long.TryParse(times[1], out long closeTicks))
                    closed = new DateTime(closeTicks, DateTimeKind.Utc);
                mark = times.Length > 2 ? times[2] : "";
                return true;
            }
            catch (Exception ex)
            {
                DiagnosticLog.Log($"Could not read {LastStartFileName}: {ex.Message}");
                return false;
            }
        }

        private static void MarkGameClosed(string modDataPath)
        {
            lock (s_linkLock)
            {
                if (!TryReadLastLaunch(modDataPath, out DateTime started, out DateTime closed, out string mark) || closed != DateTime.MaxValue)
                    return;
                try
                {
                    File.WriteAllText(Path.Combine(modDataPath, LastStartFileName), $"{started.Ticks}|{DateTime.UtcNow.Ticks}{(mark != "" ? "|" + mark : "")}");
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Log($"Could not write {LastStartFileName}: {ex.Message}");
                }
            }
        }

        // by extension, or a Windows program file under another name (e.g. ReShade's .addon64)
        private static bool IsProgramFile(string path)
        {
            if (ProgramExtensions.Contains(Path.GetExtension(path)))
                return true;

            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return stream.ReadByte() == 'M' && stream.ReadByte() == 'Z';
        }

        // the files are saved as soon as the game closes, if Frosty is still open; otherwise on the next launch
        private static void StartDeadSpace(string executable, string args, string basePath, string modDataPath)
        {
            Process process = new Process();
            process.StartInfo.FileName = executable;
            process.StartInfo.WorkingDirectory = Path.GetDirectoryName(executable);
            process.StartInfo.Arguments = args;
            process.StartInfo.UseShellExecute = false;
            process.EnableRaisingEvents = true;
            process.Exited += (sender, e) =>
            {
                try
                {
                    DiagnosticLog.Log("Dead Space closed");
                    MarkGameClosed(modDataPath);
                    SaveAddOnFiles(basePath, modDataPath);
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Log($"Dead Space: saving add-on files failed: {ex.Message}");
                }
                finally
                {
                    process.Dispose();
                }
            };

            try
            {
                process.Start();
                s_startedGame = process;
                DiagnosticLog.Log($"Started {Path.GetFileName(executable)}{DescribeProcessId(process)}");
            }
            catch (Exception ex)
            {
                DiagnosticLog.Log($"Could not start {executable}: {ex.Message}");
                MarkGameClosed(modDataPath);
                process.Dispose();
            }
        }

        // keeps the started game's Process alive until it closes
        private static Process s_startedGame;

        // files Frosty writes into ModData itself
        private static readonly HashSet<string> NotLinkedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "steam_appid.txt", "user.cfg", LinkedFilesListName, LastStartFileName };
        private static readonly HashSet<string> NotLinkedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Data", "ModData", "Update", "Patch", "shader_cache" };

        private enum LinkResult { Linked, Same, Kept, Skipped }

        // everything in the game folder except its data, ModData and installer folders, with paths relative to the game folder; false if a folder couldn't be listed
        private static bool ListGameFolderFiles(string root, string folder, string modDataPath, List<string> found)
        {
            bool atRoot = folder.Length == root.Length;
            try
            {
                foreach (string file in Directory.GetFiles(folder))
                {
                    string relative = file.Substring(root.Length + 1);
                    if (!atRoot || (!NotLinkedFiles.Contains(relative) && !DeadSpaceOtherFrosty.SkipFile(root, relative)))
                        found.Add(relative);
                }

                bool listedAll = true;
                foreach (string subFolder in Directory.GetDirectories(folder))
                {
                    DirectoryInfo di = new DirectoryInfo(subFolder);
                    if (modDataPath.StartsWith(subFolder + "\\", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (atRoot && (NotLinkedFolders.Contains(di.Name) || di.Name.StartsWith("__") || di.Name.StartsWith(".") || DeadSpaceOtherFrosty.SkipFolder(di.Name)))
                        continue;
                    if (di.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        DiagnosticLog.Log($"Dead Space: skipped {subFolder}, it is a folder link");
                        continue;
                    }

                    listedAll &= ListGameFolderFiles(root, subFolder, modDataPath, found);
                }
                return listedAll;
            }
            catch (Exception ex)
            {
                DiagnosticLog.Log($"Dead Space: could not list {folder}: {ex.Message}");
                return false;
            }
        }

        private static LinkResult LinkIntoModData(string basePath, string modDataPath, string file, bool isExe, bool firstRun, Dictionary<string, string> linkedBefore)
        {
            // a folder link made by hand already shows the game's files, and replacing files inside it would delete the game's own
            string folder = Path.GetDirectoryName(file);
            if (folder.Length > 0 && PathGoesThroughLink(modDataPath, folder))
                return LinkResult.Skipped;

            FileInfo original = new FileInfo(Path.Combine(basePath, file));
            FileInfo existing = new FileInfo(Path.Combine(modDataPath, file));
            bool readOnly = original.Attributes.HasFlag(FileAttributes.ReadOnly);

            if (existing.Exists)
            {
                if (IsSameFile(existing.FullName, original.FullName))
                    return LinkResult.Same;

                // only the exe or a link Frosty recorded is replaced (before the list existed, the DLLs it always renewed); anything else is an add-on's settings or the user's own file
                bool frostysLink = linkedBefore.TryGetValue(file, out string described) && SameId(described, DescribeForList(existing.FullName));
                bool oldStyleLink = firstRun && (folder.Length == 0 || folder.Equals("x64", StringComparison.OrdinalIgnoreCase))
                    && Path.GetExtension(file).Equals(".dll", StringComparison.OrdinalIgnoreCase);
                if (!isExe && !frostysLink && !oldStyleLink)
                    return LinkResult.Kept;

                // a copy (read-only file, or where linking failed) that is still up to date
                if (frostysLink && existing.Length == original.Length && existing.LastWriteTimeUtc == original.LastWriteTimeUtc)
                    return LinkResult.Same;

                if (existing.Attributes.HasFlag(FileAttributes.ReadOnly))
                    existing.Attributes &= ~FileAttributes.ReadOnly;
                existing.Delete();
            }

            Directory.CreateDirectory(existing.DirectoryName);

            // a read-only link would share the flag and stop ModData from being deleted, so those are copied
            if (readOnly || !CreateHardLink(existing.FullName, original.FullName, IntPtr.Zero))
            {
                if (!readOnly)
                    DiagnosticLog.Log($"Could not link {file} into ModData (error {Marshal.GetLastWin32Error()}), copying it instead");
                File.Copy(original.FullName, existing.FullName, true);
                File.SetAttributes(existing.FullName, File.GetAttributes(existing.FullName) & ~FileAttributes.ReadOnly);
            }
            return LinkResult.Linked;
        }

        // Frosty's links from an earlier launch whose game folder file is gone (e.g. an add-on was uninstalled there), or all add-on links once the option is off
        private static int RemoveOldLinks(string basePath, string modDataPath, Dictionary<string, string> linkedBefore, List<string> files, bool addOns, Dictionary<string, string> linkedNow)
        {
            HashSet<string> current = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
            int removed = 0;

            foreach (KeyValuePair<string, string> entry in linkedBefore)
            {
                string file = entry.Key;
                string gameFile = Path.Combine(basePath, file);
                if (Path.IsPathRooted(file) || file.Contains(".."))
                    continue;

                // [DS fix] another Frosty version's files linked by an older build are removed even though the game folder still has them
                string[] parts = file.Split('\\', '/');
                bool otherFrosty = parts.Length > 1 ? DeadSpaceOtherFrosty.SkipFolder(parts[0]) : DeadSpaceOtherFrosty.SkipFile(basePath, file);
                if (!otherFrosty && (current.Contains(file) || (addOns && File.Exists(gameFile))))
                    continue;

                string folder = Path.GetDirectoryName(file);
                if (NotLinkedFolders.Contains(folder.Split('\\', '/')[0]) || (folder.Length > 0 && PathGoesThroughLink(modDataPath, folder)))
                    continue;

                FileInfo old = new FileInfo(Path.Combine(modDataPath, file));
                if (!old.Exists || !SameId(entry.Value, DescribeForList(old.FullName)))
                {
                    // a changed file stays as the user's own, remembered so it is never moved to the game folder
                    if (old.Exists)
                        linkedNow[file] = KeptMarker;
                    else
                        linkedNow.Remove(file);
                    continue;
                }

                // a hard link shares its attributes with the game folder's file, so read-only is put back on it
                bool readOnly = old.Attributes.HasFlag(FileAttributes.ReadOnly);
                try
                {
                    if (readOnly)
                        old.Attributes &= ~FileAttributes.ReadOnly;
                    old.Delete();
                    linkedNow.Remove(file);
                    removed++;

                    // and the folders it leaves empty
                    for (DirectoryInfo di = old.Directory; di.FullName.Length > modDataPath.TrimEnd('\\', '/').Length; di = di.Parent)
                    {
                        if (!di.Exists || di.Attributes.HasFlag(FileAttributes.ReparsePoint) || di.EnumerateFileSystemInfos().Any())
                            break;
                        di.Delete(false);
                    }
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Log($"Could not remove {file} from ModData: {ex.Message}");
                }
                finally
                {
                    try
                    {
                        if (readOnly && File.Exists(gameFile))
                            File.SetAttributes(gameFile, File.GetAttributes(gameFile) | FileAttributes.ReadOnly);
                        if (readOnly && File.Exists(old.FullName))
                            File.SetAttributes(old.FullName, File.GetAttributes(old.FullName) | FileAttributes.ReadOnly);
                    }
                    catch (Exception ex)
                    {
                        DiagnosticLog.Log($"Could not set {file} back to read-only: {ex.Message}");
                    }
                }
            }
            return removed;
        }

        // null if the list is there but can't be read
        private static Dictionary<string, string> ReadLinkedFiles(string listPath)
        {
            Dictionary<string, string> linked = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(listPath))
                {
                    foreach (string line in File.ReadAllLines(listPath))
                    {
                        int split = line.IndexOf('|');
                        if (split > 0)
                            linked[line.Substring(0, split)] = line.Substring(split + 1);
                    }
                }
                return linked;
            }
            catch (Exception ex)
            {
                DiagnosticLog.Log($"Could not read {LinkedFilesListName}: {ex.Message}");
                return null;
            }
        }

        // the file's NTFS id, so a link stays recognised however its contents change
        private static string DescribeForList(string path) => GetFileId(path, out ulong volume, out ulong index) ? $"{volume:X}:{index:X}" : "";

        private static bool SameId(string first, string second) => first.Length > 0 && first == second;

        private static bool IsSameFile(string first, string second) => SameId(DescribeForList(first), DescribeForList(second));

        private static bool GetFileId(string path, out ulong volume, out ulong index)
        {
            volume = 0;
            index = 0;
            using (Microsoft.Win32.SafeHandles.SafeFileHandle handle = CreateFile(path, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, BackupSemantics, IntPtr.Zero))
            {
                if (handle.IsInvalid || !GetFileInformationByHandle(handle, out ByHandleFileInformation info))
                    return false;
                volume = info.VolumeSerialNumber;
                index = ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow;
                return true;
            }
        }

        internal static uint GetLinkCount(string path)
        {
            using (Microsoft.Win32.SafeHandles.SafeFileHandle handle = CreateFile(path, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, BackupSemantics, IntPtr.Zero))
            {
                if (handle.IsInvalid || !GetFileInformationByHandle(handle, out ByHandleFileInformation info))
                    return 0;
                return info.NumberOfLinks;
            }
        }

        private const uint BackupSemantics = 0x02000000;

        [StructLayout(LayoutKind.Sequential)]
        private struct ByHandleFileInformation
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint VolumeSerialNumber;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint NumberOfLinks;
            public uint FileIndexHigh;
            public uint FileIndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string fileName, uint desiredAccess, FileShare shareMode, IntPtr securityAttributes, FileMode creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, out ByHandleFileInformation information);

        private static int HighestCasIndex(string catalogPath)
        {
            int highest = 0;
            if (!Directory.Exists(catalogPath))
                return highest;

            foreach (string casPath in Directory.EnumerateFiles(catalogPath, "cas_*.cas"))
            {
                string number = Path.GetFileNameWithoutExtension(casPath).Substring(4);
                if (int.TryParse(number, out int index) && index > highest)
                    highest = index;
            }
            return highest;
        }

        private static Action s_launchAgain;

        public static bool CanLaunchGameAgain => s_launchAgain != null;

        // [Fork] the last launch once more, for Launch Platform
        public static void LaunchGameAgain()
        {
            try
            {
                s_launchAgain?.Invoke();
            }
            catch (Exception ex)
            {
                App.Logger.Log("Error Launching Game: " + ex);
            }
        }

        public static void LaunchGame(string basePath, string modDirName, string modDataPath, string additionalArgs)
        {
            s_launchAgain = () => LaunchGame(basePath, modDirName, modDataPath, additionalArgs);

            string gameExecutable = Path.Combine(basePath, $"{ProfilesLibrary.ProfileName}.exe");
            string dataPathArgument = $"-dataPath \"{modDataPath.Trim('\\')}\" {additionalArgs}";

            // [DS fix] Dead Space never splits its command line, so -dataPath is never seen; with no dataPath it uses the exe's own folder as the data root
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
            {
                string moddedExecutable;
                lock (s_linkLock)
                    moddedExecutable = PrepareExeInModData(basePath, modDataPath);
                DiagnosticLog.Log($"Starting Dead Space from its ModData folder: \"{moddedExecutable}\" {additionalArgs}");
                try
                {
                    lock (s_linkLock)
                    {
                        string next = TryReadLastLaunch(modDataPath, out DateTime started, out DateTime closed, out string mark) ? NextMark(started, closed, mark) : "";
                        File.WriteAllText(Path.Combine(modDataPath, LastStartFileName), DateTime.UtcNow.Ticks + (next != "" ? "||" + next : ""));
                    }
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Log($"Could not write {LastStartFileName}: {ex.Message}");
                }
                StartDeadSpace(moddedExecutable, additionalArgs, basePath, modDataPath);
                return;
            }

            // [DAI fix] DAI and MEA Steam copies launch through Steam, as in 1.0.6.3
            bool steamCopy = (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition) || ProfilesLibrary.IsLoaded(ProfileVersion.MassEffectAndromeda))
                && File.Exists(Path.Combine(basePath, "steam_appid.txt"))
                && !Config.Get<bool>("DatapathFixEnabled", false);

            // [Linux fix] Steam copies start through Steam, so the game runs in its own Proton setup with its saves
            string linuxSteamAppId = null;
            if (WineSupport.IsWine && !Config.Get<bool>("DatapathFixEnabled", false)
                && !Config.Get("PlatformLaunchingEnabled", false, ConfigScope.Game))
                WineLaunch.FindSteamApp(basePath, out linuxSteamAppId, out _);

            if (steamCopy || Config.Get<bool>("UseSteamProtocol", false) || linuxSteamAppId != null)
            {
                string steamAppIdFilePath = Path.Combine(basePath, "steam_appid.txt");
                string steamAppId = linuxSteamAppId;

                if (steamAppId == null && File.Exists(steamAppIdFilePath))
                {
                    steamAppId = File.ReadLines(steamAppIdFilePath).FirstOrDefault();
                }

                if (string.IsNullOrEmpty(steamAppId) && ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
                {
                    steamAppId = "1845910";
                }

                if (!string.IsNullOrEmpty(steamAppId))
                {
                    string arguments = $"-dataPath \"{modDirName.Replace('\\', '/')}\" {additionalArgs}".Trim();
                    string encodedArguments = Uri.EscapeDataString(arguments);
                    string steamUrl = $"steam://run/{steamAppId}//{encodedArguments}/";

                    // [Linux fix] Steam asks before passing outside arguments, but not its own Launch Options
                    if (linuxSteamAppId != null && ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) && string.IsNullOrWhiteSpace(additionalArgs))
                    {
                        bool inLaunchOptions = WineLaunch.LaunchOptionsHaveDataPath(steamAppId, modDirName, out string detail);
                        if (detail != null)
                        {
                            App.Logger.Log("{0}", detail);
                            DiagnosticLog.Log(detail);
                        }
                        if (inLaunchOptions)
                        {
                            steamUrl = $"steam://rungameid/{steamAppId}";
                        }
                        else
                        {
                            string hint = $"Linux: to skip Steam's question about launch arguments, add this to the game's Launch Options in Steam: {WineLaunch.SteamLaunchOptions(new[] { "cryptbase", "version" }, modDirName)}";
                            App.Logger.Log("{0}", hint);
                            DiagnosticLog.Log(hint);
                        }
                    }

                    if (steamUrl.StartsWith("steam://run/"))
                    {
                        App.Logger.Log($"Launch: {arguments}");
                        App.Logger.Log($"Encoded: {encodedArguments}");
                    }
                    DiagnosticLog.Log($"Launching through Steam ({(steamCopy ? "Steam copy of DAI or MEA" : linuxSteamAppId != null ? "Steam copy on Linux" : "Launch Game Using Steam Protocol option")}): {steamUrl}");

                    try
                    {
                        Process.Start(steamUrl);
                    }
                    catch (Exception ex) when (linuxSteamAppId != null)
                    {
                        // [Linux fix] no steam:// handler in this Wine setup
                        DiagnosticLog.Log($"Linux: could not start the game through Steam ({ex.Message}), starting the exe directly: \"{gameExecutable}\" {dataPathArgument}");
                        ExecuteProcess(gameExecutable, dataPathArgument);
                    }
                }
                else
                {
                    // fallback
                    DiagnosticLog.Log($"No Steam app id found, starting the exe directly: \"{gameExecutable}\" {dataPathArgument}");
                    ExecuteProcess(gameExecutable, dataPathArgument);
                }
            }
            else
            {
                DiagnosticLog.Log($"Starting the exe directly: \"{gameExecutable}\" {dataPathArgument}");
                ExecuteProcess(gameExecutable, dataPathArgument);
            }
        }

        private static string DescribeProcessId(Process process)
        {
            try
            {
                return $" (process {process.Id})";
            }
            catch
            {
                return "";
            }
        }

        // diagnostics must never stop mods from being applied
        private static void LogDiagnostics(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                DiagnosticLog.Log("(diagnostics failed: " + e.Message + ")");
            }
        }

        // [Fork] Diagnostic Logging: what each applied mod contains and which game version it was made for
        private void LogModDiagnostics(List<FrostyMod> modList)
        {
            DiagnosticLog.Log($"Applying {modList.Count} mods in this order:");
            for (int i = 0; i < modList.Count; i++)
            {
                FrostyMod mod = modList[i];
                string contents = IsDai ? "old format (FBMOD, e.g. a converted .daimod)" : "old format (FBMOD)";
                if (mod.NewFormat)
                {
                    contents = string.Join(", ", mod.Resources.GroupBy(r => r.Type).Select(g => $"{g.Count()} {g.Key}"));
                    int handlers = mod.Resources.Count(r => r.HasHandler);
                    if (handlers > 0)
                        contents += $", {handlers} merged by handlers";
                }

                string version = mod.NewFormat ? $"made for game version {DiagnosticLog.DescribeGameVersion(mod.GameVersion)}{((mod.GameVersion == m_fs.Head) ? " (same as the game)" : " (game is " + DiagnosticLog.DescribeGameVersion(m_fs.Head) + ")")}" : "game version not stored";
                DiagnosticLog.Log($"  {i + 1}. '{mod.ModDetails?.Title ?? mod.Filename}' v{mod.ModDetails?.Version} by {mod.ModDetails?.Author}, {DiagnosticLog.DescribeFile(mod.Path)}, {version}; {contents}");
            }
        }

        private void LogModDataContents(string modDataPath)
        {
            List<FileInfo> written = WrittenFiles(modDataPath, out int links);

            DiagnosticLog.Log($"ModData now holds {written.Count} files Frosty wrote ({DiagnosticLog.Size(written.Sum(fi => fi.Length))}) and {links} links to unchanged game files; the list is in the diagnostic log file");
            foreach (FileInfo fi in written)
                DiagnosticLog.Detail($"  wrote {fi.FullName} ({DiagnosticLog.Size(fi.Length)})");
        }

        private static List<FileInfo> WrittenFiles(string modDataPath, out int links)
        {
            links = 0;
            List<FileInfo> written = new List<FileInfo>();

            // linked folders (e.g. DAI's Data) point into the game, so they aren't walked
            Stack<DirectoryInfo> folders = new Stack<DirectoryInfo>();
            folders.Push(new DirectoryInfo(modDataPath));
            while (folders.Count > 0)
            {
                foreach (FileSystemInfo item in folders.Pop().EnumerateFileSystemInfos())
                {
                    if (item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        links++;
                    else if (item is DirectoryInfo folder)
                        folders.Push(folder);
                    else if (item is FileInfo fi)
                    {
                        // [Linux fix] under Wine the links to the game's files are hard links
                        if (WineSupport.IsWine && GetLinkCount(fi.FullName) > 1)
                        {
                            links++;
                            continue;
                        }
                        written.Add(fi);
                    }
                }
            }

            return written;
        }

        private void KillEADesktop()
        {
            foreach (Process process in Process.GetProcessesByName("EADesktop"))
            {
                try
                {
                    string processFilename = process?.MainModule?.ModuleName;
                    if (string.IsNullOrEmpty(processFilename))
                    {
                        continue;
                    }

                    FileInfo fi = new FileInfo(processFilename);
                    if (process.ProcessName.IndexOf("EADesktop.exe", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        break;
                    }
                }
                catch
                {
                }
            }
        }

        private void WaitForGame()
        {
            DateTime time = DateTime.UtcNow;
            TimeSpan maxTime = new TimeSpan(0, 0, 30);

            while (true)
            {
                foreach (Process process in Process.GetProcesses())
                {
                    try
                    {
                        string processFilename = process?.MainModule?.ModuleName;
                        if (string.IsNullOrEmpty(processFilename))
                        {
                            continue;
                        }

                        FileInfo fi = new FileInfo(processFilename);
                        if (process.ProcessName.IndexOf(ProfilesLibrary.ProfileName, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            break;
                        }
                    }
                    catch
                    {
                    }
                }
                if (DateTime.UtcNow > time + maxTime)
                {
                    break;
                }
            }
        }

        private void ModifyInstallerData(string parameters)
        {
            // clean up previous modification if it was not cleaned up already
            if (File.Exists(m_fs.BasePath + "__Installer/installerdata.xml.orig"))
            {
                if (File.Exists(m_fs.BasePath + "__Installer/installerdata.xml"))
                {
                    File.Delete(m_fs.BasePath + "__Installer/installerdata.xml");
                }
                File.Copy(m_fs.BasePath + "__Installer/installerdata.xml.orig", m_fs.BasePath + "__Installer/installerdata.xml");
            }
            else
            {
                if (File.Exists(m_fs.BasePath + "__Installer/installerdata.xml"))
                {
                    File.Copy(m_fs.BasePath + "__Installer/installerdata.xml", m_fs.BasePath + "__Installer/installerdata.xml.orig");
                }
            }

            System.Xml.Linq.XDocument doc = System.Xml.Linq.XDocument.Load(m_fs.BasePath + "__Installer/installerdata.xml");
            System.Xml.Linq.XElement parametersElem = doc.Root.Element("runtime")?.Elements("launcher").ToArray()[1].Element("parameters");
            parametersElem.SetValue(parameters);
            doc.Save(m_fs.BasePath + "__Installer/installerdata.xml");
        }

        private void CleanUpInstalledData()
        {
            if (File.Exists(m_fs.BasePath + "__Installer/installerdata.xml.orig") && File.Exists(m_fs.BasePath + "__Installer/installerdata.xml"))
            {
                File.Delete(m_fs.BasePath + "__Installer/installerdata.xml");
                File.Move(m_fs.BasePath + "__Installer/installerdata.xml.orig", m_fs.BasePath + "__Installer/installerdata.xml");
            }
        }

        private string GenerateModInfoHash(string filename)
        {
            FileInfo fi = new FileInfo(filename);

            return $"{fi.Length}{fi.LastWriteTimeUtc:ddMMyyyyHHmmss}";
        }

        // [Fork] the mods inside a collection and the .archive files of old mods count too
        private string GenerateModInfoHash(string filename, IEnumerable<string> otherFiles)
        {
            StringBuilder others = new StringBuilder();
            foreach (string file in otherFiles.Where(File.Exists))
                others.Append(Path.GetFileName(file)).Append('|').Append(GenerateModInfoHash(file)).Append('|');

            string hash = GenerateModInfoHash(filename);
            return others.Length == 0 ? hash : $"{hash}-{Utils.GenerateSha1(Encoding.UTF8.GetBytes(others.ToString()))}";
        }

        // name_NN.archive files by mod name, listed once per folder
        private static IEnumerable<string> GetModArchives(string modPath, Dictionary<string, ILookup<string, string>> folders)
        {
            string folder = Path.GetDirectoryName(modPath);
            if (!folders.TryGetValue(folder, out ILookup<string, string> archives))
            {
                archives = Directory.GetFiles(folder, "*.archive")
                    .Select(f => new { File = f, Match = Regex.Match(Path.GetFileName(f), @"^(.+)_[0-9]+\.archive$", RegexOptions.IgnoreCase) })
                    .Where(f => f.Match.Success)
                    .OrderBy(f => f.File, StringComparer.OrdinalIgnoreCase)
                    .ToLookup(f => f.Match.Groups[1].Value, f => f.File, StringComparer.OrdinalIgnoreCase);
                folders.Add(folder, archives);
            }
            return archives[Path.GetFileNameWithoutExtension(modPath)];
        }

        private List<ModInfo> GenerateModInfoList(string[] modPaths, string rootPath)
        {
            List<ModInfo> modInfoList = new List<ModInfo>();
            Dictionary<string, ILookup<string, string>> archives = new Dictionary<string, ILookup<string, string>>();

            foreach (string path in modPaths)
            {
                FileInfo fi = new FileInfo(Path.Combine(rootPath, path));
                FrostyMod fmod = new FrostyMod(fi.FullName, false);
                ModInfo modInfo;

                if (fmod.NewFormat)
                {
                    modInfo = new ModInfo
                    {
                        Name = fmod.ModDetails.Title,
                        Version = fmod.ModDetails.Version,
                        Category = fmod.ModDetails.Category,
                        Link = fmod.ModDetails.Link,
                        FileName = path,
                        Hash = GenerateModInfoHash(fi.FullName),
                    };
                }
                else
                {
                    FrostyModCollection fcollection = new FrostyModCollection(fi.FullName);
                    if (fcollection.IsValid)
                    {
                        modInfo = new ModInfo
                        {
                            Name = fcollection.ModDetails.Title,
                            Version = fcollection.ModDetails.Version,
                            Category = fcollection.ModDetails.Category,
                            Link = fcollection.ModDetails.Link,
                            FileName = path,
                            Hash = GenerateModInfoHash(fi.FullName, fcollection.ListedModPaths.SelectMany(mod => new[] { mod }.Concat(GetModArchives(mod, archives)))),
                        };
                    }
                    else
                    {
                        DbObject mod = null;
                        using (DbReader reader = new DbReader(new FileStream(fi.FullName, FileMode.Open, FileAccess.Read), null))
                            mod = reader.ReadDbObject();

                        modInfo = new ModInfo
                        {
                            Name = mod.GetValue<string>("title"),
                            Version = mod.GetValue<string>("version"),
                            Category = mod.GetValue<string>("category"),
                            FileName = path,
                            // [Fork] without it a reconfigured .daimod looked unchanged
                            Hash = GenerateModInfoHash(fi.FullName, GetModArchives(fi.FullName, archives))
                        };
                    }

                }
                modInfoList.Add(modInfo);
            }
            return modInfoList;
        }

        private void WriteArchiveData(string catalog, CasDataEntry casDataEntry)
        {
            List<int> casEntries = new List<int>();
            int casIndex = 1;
            int totalSize = 0;

            // find the next available cas
            while (File.Exists(string.Format("{0}\\cas_{1}.cas", catalog, casIndex.ToString("D2"))))
                casIndex++;

            // write data to cas
            Stream currentCasStream = null;
            try
            {
                foreach (Sha1 sha1 in casDataEntry.EnumerateDataRefs())
                {
                    ArchiveInfo info = m_archiveData[sha1];
                    CheckFreeSpace();

                    int casMaxBytes = 536870912;
                    switch (Config.Get("MaxCasFileSize", "1GB"))
                    {
                        case "1GB": casMaxBytes = 1073741824; break;
                        case "512MB": casMaxBytes = 536870912; break;
                        case "256MB": casMaxBytes = 268435456; break;
                    }

                    // if cas exceeds max size, create a new one (incrementing index)
                    if (currentCasStream == null || ((totalSize + info.Data.Length) > casMaxBytes))
                    {
                        if (currentCasStream != null)
                        {
                            currentCasStream.Dispose();
                            casIndex++;
                        }

                        FileInfo casFi = new FileInfo(string.Format("{0}\\cas_{1}.cas", catalog, casIndex.ToString("D2")));
                        Directory.CreateDirectory(casFi.DirectoryName);

                        currentCasStream = new FileStream(casFi.FullName, FileMode.Create, FileAccess.Write);
                        totalSize = 0;
                    }

                    if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition, ProfileVersion.Battlefield4, ProfileVersion.NeedForSpeed, ProfileVersion.NeedForSpeedRivals))
                    {
                        byte[] tmpBuf = new byte[0x20];
                        using (NativeWriter tmpWriter = new NativeWriter(new MemoryStream(tmpBuf)))
                        {
                            tmpWriter.Write(0xF00FCEFA);
                            tmpWriter.Write(sha1);
                            tmpWriter.Write((long)info.Data.Length);
                        }
                        currentCasStream.Write(tmpBuf, 0, 0x20);
                        totalSize += 0x20;
                    }

                    foreach (CasFileEntry casEntry in casDataEntry.EnumerateFileInfos(sha1))
                    {
                        if (casEntry.Entry != null && casEntry.Entry.RangeStart != 0 && !casEntry.FileInfo.isChunk)
                        {
                            casEntry.FileInfo.offset = (uint)(currentCasStream.Position + casEntry.Entry.RangeStart);
                            casEntry.FileInfo.size = (casEntry.Entry.RangeEnd - casEntry.Entry.RangeStart);
                        }
                        else
                        {
                            casEntry.FileInfo.offset = (uint)currentCasStream.Position;
                            casEntry.FileInfo.size = info.Data.Length;
                        }
                        if (ProfilesLibrary.IsLoaded(ProfileVersion.Battlefield5))
                        {
                            casEntry.FileInfo.file = new ManifestFileRef(casEntry.FileInfo.file.CatalogIndex, false, casIndex);
                        }
                        else
                        {
                            casEntry.FileInfo.file = new ManifestFileRef(casEntry.FileInfo.file.CatalogIndex, true, casIndex);
                        }
                    }

                    currentCasStream.Write(info.Data, 0, info.Data.Length);

                    casEntries.Add(casIndex);
                    totalSize += info.Data.Length;
                }
            }
            finally
            {
                // [Fork] also after an error, or ModData can't be deleted
                currentCasStream?.Dispose();
            }

            FileInfo fi = new FileInfo(string.Format("{0}\\cas.cat", catalog));
            List<CatResourceEntry> entries = new List<CatResourceEntry>();
            List<CatPatchEntry> patchEntries = new List<CatPatchEntry>();
            List<CatResourceEntry> encEntries = new List<CatResourceEntry>();
            byte[] header = null;

            // read in original cat
            using (CatReader reader = new CatReader(new FileStream(fi.FullName, FileMode.Open, FileAccess.Read), m_fs.CreateDeobfuscator()))
            {
                for (int i = 0; i < reader.ResourceCount; i++)
                    entries.Add(reader.ReadResourceEntry());

                if (ProfilesLibrary.IsLoaded(ProfileVersion.MassEffectAndromeda,
                    ProfileVersion.Fifa17,
                    ProfileVersion.Fifa18,
                    ProfileVersion.NeedForSpeedPayback,
                    ProfileVersion.Madden19))
                {
                    for (int i = 0; i < reader.EncryptedCount; i++)
                        encEntries.Add(reader.ReadEncryptedEntry());
                }

                for (int i = 0; i < reader.PatchCount; i++)
                    patchEntries.Add(reader.ReadPatchEntry());

                reader.Position = 0;
                header = reader.ReadBytes(0x22C);
            }

            // write out new modified cat
            using (NativeWriter writer = new NativeWriter(new FileStream(fi.FullName, FileMode.Create)))
            {
                int numEntries = 0;
                int numPatchEntries = 0;

                MemoryStream ms = new MemoryStream();
                using (NativeWriter tmpWriter = new NativeWriter(ms))
                {
                    // unmodified entries
                    foreach (CatResourceEntry entry in entries)
                    {
                        //if (casDataEntry.Contains(entry.Sha1))
                        //    continue;

                        tmpWriter.Write(entry.Sha1);
                        tmpWriter.Write(entry.Offset);
                        tmpWriter.Write(entry.Size);
                        if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition,
                            ProfileVersion.Battlefield4,
                            ProfileVersion.NeedForSpeed,
                            ProfileVersion.NeedForSpeedRivals))
                        {
                            tmpWriter.Write(entry.LogicalOffset);
                        }
                        tmpWriter.Write(entry.ArchiveIndex);
                        numEntries++;
                    }

                    int offset = 0, index = 0, currentCasIndex = casEntries.Count > 0 ? casEntries[0] : 1;

                    // new entries
                    foreach (Sha1 sha1 in casDataEntry.EnumerateDataRefs())
                    {
                        if (currentCasIndex != casEntries[index])
                        {
                            offset = 0;
                            currentCasIndex = casEntries[index];
                        }

                        if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition,
                            ProfileVersion.Battlefield4,
                            ProfileVersion.NeedForSpeed,
                            ProfileVersion.NeedForSpeedRivals))
                        {
                            offset += 0x20;
                        }

                        ArchiveInfo info = m_archiveData[sha1];

                        tmpWriter.Write(sha1);
                        tmpWriter.Write(offset);
                        tmpWriter.Write(info.Data.Length);
                        if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition,
                            ProfileVersion.Battlefield4,
                            ProfileVersion.NeedForSpeed,
                            ProfileVersion.NeedForSpeedRivals))
                        {
                            tmpWriter.Write(0x00);
                        }
                        tmpWriter.Write(casEntries[index++]);

                        offset += info.Data.Length;
                        numEntries++;
                    }

                    if (ProfilesLibrary.IsLoaded(ProfileVersion.MassEffectAndromeda,
                        ProfileVersion.Fifa17,
                        ProfileVersion.Fifa18,
                        ProfileVersion.NeedForSpeedPayback,
                        ProfileVersion.Madden19))
                    {
                        // encrypted entries
                        foreach (CatResourceEntry entry in encEntries)
                        {
                            tmpWriter.Write(entry.Sha1);
                            tmpWriter.Write(entry.Offset);
                            tmpWriter.Write(entry.EncryptedSize);
                            tmpWriter.Write(entry.LogicalOffset);
                            tmpWriter.Write(entry.ArchiveIndex);
                            tmpWriter.Write(entry.Unknown);
                            tmpWriter.WriteFixedSizedString(entry.KeyId, entry.KeyId.Length);
                            tmpWriter.Write(entry.UnknownData);
                        }
                    }

                    // unmodified patch entries
                    foreach (CatPatchEntry entry in patchEntries)
                    {
                        //if (casDataEntry.Contains(entry.Sha1))
                        //    continue;

                        tmpWriter.Write(entry.Sha1);
                        tmpWriter.Write(entry.BaseSha1);
                        tmpWriter.Write(entry.DeltaSha1);
                        numPatchEntries++;
                    }

                    // write it to file
                    if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition,
                        ProfileVersion.Battlefield4,
                        ProfileVersion.NeedForSpeed,
                        ProfileVersion.NeedForSpeedRivals))
                    {
                        writer.Write(header);
                    }
                    writer.WriteFixedSizedString("NyanNyanNyanNyan", 16);
                    if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition,
                        ProfileVersion.Battlefield4,
                        ProfileVersion.NeedForSpeed,
                        ProfileVersion.NeedForSpeedRivals))
                    {
                        writer.Write(numEntries);
                        writer.Write(numPatchEntries);
                        if (ProfilesLibrary.IsLoaded(ProfileVersion.MassEffectAndromeda,
                            ProfileVersion.Fifa17,
                            ProfileVersion.Fifa18,
                            ProfileVersion.StarWarsBattlefrontII,
                            ProfileVersion.NeedForSpeedPayback,
                            ProfileVersion.Madden19,
                            ProfileVersion.Battlefield5,
                            ProfileVersion.StarWarsSquadrons))
                        {
                            writer.Write(encEntries.Count);
                            writer.Write(0x00);
                            writer.Write(-1);
                            writer.Write(-1);
                        }
                    }
                    writer.Write(ms.ToArray());
                }
            }
        }

        private bool DeleteSelectFiles(string modPath)
        {
            DirectoryInfo di = new DirectoryInfo(modPath);
            if (di.Exists)
            {
                // [Linux fix] deleting a Linux file link from here would delete the game's file, so links go first (they're made again below)
                WineSupport.PrepareDelete(modPath);

                // [Fork] first, so ModData that is only half cleaned is always built again
                File.Delete(Path.Combine(modPath, "mods.json"));
                RecursiveDeleteFiles(modPath);
                foreach (string catalog in m_fs.Catalogs)
                {
                    string basePatchCatalog = m_fs.ResolvePath("native_patch/" + catalog);
                    if (!m_hasPatchFolder)
                    {
                        basePatchCatalog = m_fs.ResolvePath("native_data/" + catalog);
                    }

                    string modDataCatalog = $"{modPath}/{catalog}";

                    // [DS fix] skip a catalog folder that is a link into the game
                    if (Directory.Exists(modDataCatalog) && !new DirectoryInfo(modDataCatalog).Attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        foreach (string filename in Directory.EnumerateFiles(modDataCatalog))
                        {
                            FileInfo fi = new FileInfo(filename);

                            // delete if cas does not exist in base patch OR is not a symbolic link
                            if (!File.Exists(basePatchCatalog + "/" + fi.Name) || (fi.Attributes & FileAttributes.ReparsePoint) == 0)
                            {
                                File.Delete(fi.FullName);
                            }
                        }
                    }
                }

                return true;
            }
            return false;
        }

        private static void DeleteOldModData(string path)
        {
            if (!Directory.Exists(path))
                return;
            WineSupport.PrepareDelete(path);
            Directory.Delete(path, true);
        }

        // [Fork] a file still in use closed Frosty here
        private bool CleanModData(Action clean, CancellationToken cancelToken)
        {
            Stopwatch wait = Stopwatch.StartNew();
            string lastError = null;
            while (true)
            {
                try
                {
                    clean();
                    if (lastError != null)
                        Logger.Log("Cleaning Up ModData");
                    return true;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    if (e.Message != lastError)
                        App.Logger.LogWarning("Waiting for a ModData file: {0}", e.Message);
                    lastError = e.Message;
                }

                Logger.Log("Waiting for ModData to be free");
                if (IsGameRunning())
                {
                    if (!EndRunningGame(false))
                        return false;
                    wait.Restart();
                }
                else if (wait.Elapsed.TotalSeconds >= 10)
                {
                    if (FrostyMessageBox.Show($"Frosty can't clean up ModData because another program seems to be using one of its files.\r\n\r\n{lastError}\r\n\r\nClose the game and anything else that may be using it, then click Yes to try again. If you click No, Frosty stops here and builds ModData again the next time.\r\n\r\nIf this keeps happening, try running Frosty as administrator.",
                        "Frosty Toolsuite", System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes)
                    {
                        App.Logger.LogWarning("Stopped: ModData could not be cleaned up");
                        return false;
                    }
                    wait.Restart();
                }

                cancelToken.ThrowIfCancellationRequested();
                Thread.Sleep(500);
            }
        }

        // Windows errors: open elsewhere (32), locked (33), folder not empty yet (145), mapped by a program (1224)
        private static bool IsFileInUse(Exception e) => e is IOException && new[] { 32, 33, 145, 1224 }.Contains(e.HResult & 0xFFFF);

        // ModData from an older game patch is left for the caller, its path in oldModData
        private bool IsSamePatch(string modPath, out string oldModData)
        {
            oldModData = null;
            // [DS fix] [NFSU fix] no Patch folder either, so the layout was never found and ModData was rebuilt on every launch
            string baseLayoutPath = m_fs.ResolvePath("native_patch/layout.toc");
            if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5, ProfileVersion.StarWarsSquadrons, ProfileVersion.DragonAgeTheVeilguard, ProfileVersion.DeadSpace, ProfileVersion.NeedForSpeedUnbound))
            {
                baseLayoutPath = m_fs.ResolvePath("native_data/layout.toc");
            }

            string modLayoutPath = modPath + "/layout.toc";
            if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5, ProfileVersion.StarWarsSquadrons, ProfileVersion.DragonAgeTheVeilguard, ProfileVersion.DeadSpace, ProfileVersion.NeedForSpeedUnbound))
            {
                modLayoutPath = Directory.GetParent(modPath).FullName + "/Data/layout.toc";
            }

            if (!File.Exists(baseLayoutPath))
                return false;
            if (!File.Exists(modLayoutPath))
                return false;

            DbObject patchLayout = null;
            using (DbReader reader = new DbReader(new FileStream(baseLayoutPath, FileMode.Open, FileAccess.Read), m_fs.CreateDeobfuscator()))
                patchLayout = reader.ReadDbObject();

            DbObject modLayout = null;
            using (DbReader reader = new DbReader(new FileStream(modLayoutPath, FileMode.Open, FileAccess.Read), m_fs.CreateDeobfuscator()))
                modLayout = reader.ReadDbObject();

            int patchHead = patchLayout.GetValue<int>("head");
            int modHead = modLayout.GetValue<int>("head");

            string modPathParent = Directory.GetParent(modPath).FullName;

            if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII))
            {
                if (patchHead == 0xBDFB3 && modHead != patchHead)
                {
                    // SWBF2 new layout requires completely rebuilding ModData from scratch
                    oldModData = modPathParent;
                    return false;
                }
            }

            if (modHead != patchHead)
            {
                oldModData = modPathParent;
                return false;
            }

            return true;
        }

        // [DS fix] ModData's Data folder is named exactly like the game's: Dead Space crashes on start when it's "data"
        private void MatchDataFolderName(string modDataPath, bool create)
        {
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.Battlefield5, ProfileVersion.NeedForSpeedUnbound, ProfileVersion.DragonAgeTheVeilguard, ProfileVersion.DeadSpace))
                return;

            try
            {
                DirectoryInfo modData = new DirectoryInfo(modDataPath);
                if (!modData.Exists)
                    return;

                DirectoryInfo gameFolder = new DirectoryInfo(m_fs.BasePath).EnumerateDirectories().FirstOrDefault(d => d.Name.Equals(m_patchPath, StringComparison.OrdinalIgnoreCase));
                string name = gameFolder?.Name ?? m_patchPath;
                DirectoryInfo existing = modData.EnumerateDirectories().FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

                if (existing == null)
                {
                    if (create)
                        Directory.CreateDirectory(Path.Combine(modDataPath, name));
                }
                else if (existing.Name != name && WineSupport.IsWine && existing.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    // [Linux fix] renaming a Linux folder link under Wine would move the game's own folder
                    WineSupport.RemoveLink(existing.FullName);
                }
                else if (existing.Name != name)
                {
                    string oldName = existing.Name;
                    string tempPath = Path.Combine(modDataPath, name + "_rename");
                    existing.MoveTo(tempPath);
                    Directory.Move(tempPath, Path.Combine(modDataPath, name));
                    DiagnosticLog.Log($"ModData folder {oldName} renamed to {name}, like the game's");
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                DiagnosticLog.Log($"Could not check the name of ModData's {m_patchPath} folder: {e.Message}");
            }
        }

        private static bool PathGoesThroughLink(string modDataPath, string relativePath)
        {
            string path = modDataPath.TrimEnd('\\', '/');
            foreach (string part in relativePath.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                path = Path.Combine(path, part);
                DirectoryInfo di = new DirectoryInfo(path);
                if (!di.Exists)
                    return false;
                if (di.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    return true;
            }
            return false;
        }

        // [Fork] Delete ModData in the Mod Manager: links are removed, never what they point to, and anything that can't be deleted is skipped and returned
        public static List<string> DeleteModData(string basePath, string packFolderName)
        {
            List<string> failed = new List<string>();
            string modDataRoot = Path.GetFullPath(Path.Combine(basePath, "ModData")).TrimEnd('\\', '/');
            string target = Path.GetFullPath(Path.Combine(modDataRoot, packFolderName ?? ""));
            if (string.IsNullOrWhiteSpace(packFolderName) || !string.Equals(Path.GetDirectoryName(target), modDataRoot, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Path.GetFileName(target), packFolderName, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"{packFolderName} is not a pack folder in ModData");

            DirectoryInfo folder = new DirectoryInfo(target);
            if (!folder.Exists)
                return failed;

            lock (s_linkLock)
            {
                // [Linux fix] Wine can't remove Linux folder links, so all links go first
                if (WineSupport.IsWine)
                {
                    try
                    {
                        WineSupport.PrepareDelete(target);
                    }
                    catch (IOException e)
                    {
                        App.Logger.Log("Delete ModData: {0}", e.Message);
                        failed.Add(target);
                        return failed;
                    }
                    folder.Refresh();
                    if (!folder.Exists)
                        return failed;
                }

                if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    TryDelete(folder, null, failed);
                    return failed;
                }

                if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
                    SaveAddOnFiles(basePath, target);

                // these go first, so whatever can't be deleted is rebuilt on the next launch
                string patchPath = GetPatchPath();
                if (!PathGoesThroughLink(target, patchPath))
                {
                    foreach (string name in new[] { "mods.json", "moddata_version.txt" })
                    {
                        FileInfo file = new FileInfo(Path.Combine(target, patchPath, name));
                        if (file.Exists)
                            TryDelete(file, null, failed);
                    }
                }

                DeleteKeepingGoing(folder, target, basePath, failed);
            }

            if (failed.Count > 0)
                App.Logger.Log("Delete ModData: {0} item(s) could not be deleted", failed.Count);
            return failed;
        }

        private static void DeleteKeepingGoing(DirectoryInfo folder, string packPath, string basePath, List<string> failed)
        {
            int failedBefore = failed.Count;
            try
            {
                foreach (FileSystemInfo item in folder.GetFileSystemInfos())
                {
                    if (item is DirectoryInfo subFolder && !item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        DeleteKeepingGoing(subFolder, packPath, basePath, failed);
                    else
                        TryDelete(item, Path.Combine(basePath, item.FullName.Substring(packPath.Length).TrimStart('\\', '/')), failed);
                }
                Directory.Delete(folder.FullName, false);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                if (failed.Count == failedBefore)
                    failed.Add(folder.FullName);
            }
        }

        // gameFile: where the game folder's copy would be, for a hard link
        private static void TryDelete(FileSystemInfo item, string gameFile, List<string> failed)
        {
            string restoreReadOnly = null;
            try
            {
                if (item is DirectoryInfo)
                {
                    Directory.Delete(item.FullName, false);
                    return;
                }

                // a hard link shares read-only with the game's file, so it is put back on that one
                if (item.Attributes.HasFlag(FileAttributes.ReadOnly) && !item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    if (GetLinkCount(item.FullName) != 1)
                    {
                        if (gameFile == null || !File.Exists(gameFile) || !IsSameFile(gameFile, item.FullName))
                            throw new UnauthorizedAccessException("read-only, and linked to a file outside ModData");
                        restoreReadOnly = gameFile;
                    }
                    item.Attributes &= ~FileAttributes.ReadOnly;
                }
                item.Delete();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                DiagnosticLog.Log($"Delete ModData: {item.FullName}: {e.Message}");
                failed.Add(item.FullName);
            }
            finally
            {
                if (restoreReadOnly != null)
                {
                    try
                    {
                        File.SetAttributes(restoreReadOnly, File.GetAttributes(restoreReadOnly) | FileAttributes.ReadOnly);
                        if (File.Exists(item.FullName))
                            File.SetAttributes(item.FullName, File.GetAttributes(item.FullName) | FileAttributes.ReadOnly);
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        DiagnosticLog.Log($"Could not set {restoreReadOnly} back to read-only: {e.Message}");
                    }
                }
            }
        }

        // links are removed, never what they point to
        private static void DeleteWithoutFollowingLinks(DirectoryInfo folder)
        {
            if (!folder.Exists)
                return;

            if (WineSupport.IsWine)
            {
                WineSupport.PrepareDelete(folder.FullName);
                folder.Refresh();
                if (!folder.Exists)
                    return;
            }

            if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                Directory.Delete(folder.FullName, false);
                return;
            }

            foreach (FileSystemInfo item in folder.EnumerateFileSystemInfos())
            {
                bool isLink = item.Attributes.HasFlag(FileAttributes.ReparsePoint);
                if (item is DirectoryInfo subFolder)
                {
                    if (!isLink)
                        DeleteWithoutFollowingLinks(subFolder);
                    else
                        Directory.Delete(subFolder.FullName, false);
                }
                else
                {
                    item.Delete();
                }
            }

            Directory.Delete(folder.FullName, false);
        }

        private void RecursiveDeleteFiles(string path)
        {
            DirectoryInfo di = new DirectoryInfo(path);

            // [DS fix] never clean up inside a link to the game's own folders
            if (di.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return;

            DirectoryInfo[] paths = di.GetDirectories();
            FileInfo[] files = di.GetFiles();
            foreach (FileInfo fi in files)
            {
                // delete all cat/toc/sb files and the initfs_win32 and mods file
                if (fi.Extension == ".cat" || fi.Extension == ".toc" || fi.Extension == ".sb" || fi.Name.ToLower() == "mods.txt" || fi.Name.ToLower() == "mods.json")
                {
                    // dont delete layout.toc
                    if (fi.Name.ToLower() == "layout.toc")
                        continue;

                    fi.Delete();
                }
            }

            foreach (DirectoryInfo subDi in paths)
            {
                string tempPath = Path.Combine(path, subDi.Name);
                RecursiveDeleteFiles(tempPath);
            }
        }

        // [Fork] the links ModData needs to the game's own data, the same list for building ModData and for checking it before a launch
        private List<SymLinkStruct> GetBaseLinks(string modDataPath)
        {
            List<SymLinkStruct> links = new List<SymLinkStruct>();
            Action addCasLinks = () =>
            {
                foreach (string casFilename in Directory.EnumerateFiles(m_fs.BasePath + m_patchPath, "*.cas", SearchOption.AllDirectories))
                {
                    FileInfo casFi = new FileInfo(casFilename);
                    string destPath = casFi.Directory.FullName.ToLower().Replace("\\" + m_patchPath.ToLower(), "\\" + m_modDirName.ToLower() + "\\" + m_patchPath.ToLower());
                    links.Add(new SymLinkStruct(Path.Combine(destPath, casFi.Name), casFi.FullName, false));
                }
            };

            if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.StarWarsSquadrons))
            {
                links.Add(new SymLinkStruct(modDataPath + "Data/Win32", m_fs.BasePath + "Data/Win32", true));
            }
            else if (ProfilesLibrary.IsLoaded(ProfileVersion.Battlefield5, ProfileVersion.NeedForSpeedUnbound, ProfileVersion.DragonAgeTheVeilguard, ProfileVersion.DeadSpace))
            {
                // bfv and unbound dont have a patch directory so we need to rebuild the data folder structure instead
                addCasLinks();
            }
            else
            {
                // data path
                links.Add(new SymLinkStruct(modDataPath + "Data", m_fs.BasePath + "Data", true));
            }

            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition,
                ProfileVersion.Battlefield4,
                ProfileVersion.NeedForSpeed,
                ProfileVersion.PlantsVsZombiesGardenWarfare2,
                ProfileVersion.NeedForSpeedRivals))
            {
                // update paths, except the patch directory
                foreach (string path in Directory.Exists(m_fs.BasePath + "Update") ? Directory.EnumerateDirectories(m_fs.BasePath + "Update") : Enumerable.Empty<string>())
                {
                    DirectoryInfo di = new DirectoryInfo(path);
                    if (di.Name.ToLower() != "patch")
                        links.Add(new SymLinkStruct(modDataPath + "Update/" + di.Name, di.FullName, true));
                }
            }
            // [MEC fix] no Update link when the game has no Update folder: the dead link made ModData rebuild on every launch
            else if (m_hasUpdateFolder && Directory.Exists(m_fs.BasePath + "Update"))
            {
                links.Add(new SymLinkStruct(modDataPath + "Update", m_fs.BasePath + "Update", true));
            }

            if (ProfilesLibrary.IsLoaded(ProfileVersion.Fifa19, ProfileVersion.Anthem,
                ProfileVersion.Madden20, ProfileVersion.Fifa20,
                ProfileVersion.NeedForSpeedHeat, ProfileVersion.PlantsVsZombiesBattleforNeighborville,
                ProfileVersion.Fifa21, ProfileVersion.Madden22,
                ProfileVersion.Fifa22, ProfileVersion.Madden23))
            {
                addCasLinks();
            }

            return links;
        }

        // [Linux fix] false when the game can't start with mods yet
        private static bool PrepareWineDlls(string basePath, string modDirName)
        {
            List<string> dlls = new List<string> { "cryptbase" };
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) && Config.Get<bool>("EarlyModLoader", true))
                dlls.Add("version");
            string exeName = ProfilesLibrary.ProfileName + ".exe";

            string line = WineLaunch.PreferGameFolderDlls(exeName, dlls);
            App.Logger.Log(line);
            DiagnosticLog.Log(line);

            // Dead Space always starts from ModData in Frosty's own Proton setup
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace) || !WineLaunch.FindSteamApp(basePath, out string appId, out string steamApps))
                return true;

            WineLaunch.PrefixResult result = WineLaunch.PreferGameFolderDllsInSteamPrefix(steamApps, appId, exeName, dlls, out string detail);
            App.Logger.Log(detail);
            DiagnosticLog.Log(detail);

            if (result == WineLaunch.PrefixResult.NoPrefix)
            {
                return FrostyMessageBox.Show("Steam hasn't set up Proton for this game yet, so the mods may not load.\r\n\r\nStart the game once from Steam without mods, get to the main menu and quit. Then click Launch in Frosty again.\r\n\r\nLaunch anyway?",
                    "Frosty Toolsuite", System.Windows.MessageBoxButton.YesNo) == System.Windows.MessageBoxResult.Yes;
            }
            if (result == WineLaunch.PrefixResult.Failed)
            {
                FrostyMessageBox.Show("Frosty couldn't change the game's Proton settings, so the mods may not load.\r\n\r\nIf they don't, add this to the game's Launch Options in Steam (right-click the game > Properties) and start the game from Steam:\r\n\r\n"
                    + WineLaunch.SteamLaunchOptions(dlls, modDirName), "Frosty Toolsuite");
            }
            return true;
        }

        private const string LinuxLinkFailedMessage = "One or more links to the game's files could not be made.\r\n\r\nOn Linux the game must be on a Linux drive (ext4 or btrfs, like the Steam Deck's own drive or an SD card formatted by SteamOS). Drives formatted as exFAT or FAT32 can't hold links.\r\n\r\nTurn on Diagnostic Logging in Options, try again and send the log from Frosty's Logs folder.";

        private const string LinkFailedMessage = "One or more symbolic links could not be created. Restart Frosty as Administrator and make sure the game's drive is formatted as NTFS (not exFAT).\r\n\r\nIf it still fails, turn on Alternate SymLink Method in Options and run Frosty as Administrator.";

        // a link counts only while what it points to is still there
        private static bool LinkUsable(string path, bool isFolder, string src)
        {
            if (!(isFolder ? Directory.Exists(path) : File.Exists(path)))
                return false;

            if (IsPlainFolderInsteadOfLink(path, isFolder, src))
                return false;

            try
            {
                if (!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                    return true;

                if (isFolder)
                {
                    using (IEnumerator<string> entries = Directory.EnumerateFileSystemEntries(path).GetEnumerator())
                        entries.MoveNext();
                }
                else
                {
                    using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                    }
                }
                return true;
            }
            catch (IOException e) when (e is FileNotFoundException || e is DirectoryNotFoundException || e is DriveNotFoundException || (e.HResult & 0xFFFF) == 21)
            {
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }

        // [DAI fix] a plain folder where the Data or DLC link belongs hides the game's files from the game, which then hangs at start
        private static bool IsPlainFolderInsteadOfLink(string path, bool isFolder, string src)
        {
            if (!isFolder || src == null || WineSupport.IsWine || !ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
                return false;

            try
            {
                DirectoryInfo folder = new DirectoryInfo(path);
                if (!folder.Exists || folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    return false;

                // only when it is provably not the game's own folder seen through a link
                string id = DescribeForList(path);
                string srcId = DescribeForList(src);
                return id.Length > 0 && srcId.Length > 0 && id != srcId;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private bool RemovePlainFolder(string path, string modDataPath)
        {
            List<string> failed = new List<string>();
            DeleteKeepingGoing(new DirectoryInfo(path), modDataPath, m_fs.BasePath, failed);
            if (failed.Count == 0)
            {
                App.Logger.Log("Repaired ModData: {0} was a plain folder instead of a link to the game's files, so it was removed and the link is made again", path);
                return true;
            }

            App.Logger.Log("Repairing ModData: {0} is a plain folder instead of a link to the game's files, and {1} item(s) in it could not be removed, first {2}", path, failed.Count, failed[0]);
            return false;
        }

        // a link left pointing at a game folder that was moved or removed is taken away (only the link, never what it pointed to) so it can be made again
        private static bool LinkMissing(string path, bool isFolder, string src)
        {
            if (LinkUsable(path, isFolder, src))
                return false;

            try
            {
                FileAttributes attributes = File.GetAttributes(path);
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    if (attributes.HasFlag(FileAttributes.Directory) && WineSupport.IsWine)
                        WineSupport.RemoveLink(path);
                    else if (attributes.HasFlag(FileAttributes.Directory))
                        Directory.Delete(path, false);
                    else
                        File.Delete(path);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            return true;
        }

        private bool RunSymbolicLinkProcess(List<SymLinkStruct> cmdArgs)
        {
            if (WineSupport.IsWine)
                return RunLinuxLinks(cmdArgs);

            using (TextWriter writer = new StreamWriter(new FileStream(AppDomain.CurrentDomain.BaseDirectory + "\\run.bat", FileMode.Create)))
            {
                // [Fork] cmd reads run.bat in the PC's own code page, which garbles non-English letters
                if (cmdArgs.Any(l => (l.dest + l.src).Any(c => c > 127)))
                    writer.WriteLine("@chcp 65001 >nul");
                // [Fork] a single % in a batch file is dropped as part of a variable
                foreach (SymLinkStruct arg in cmdArgs)
                    writer.WriteLine("mklink" + ((arg.isFolder) ? "/D " : " ") + "\"" + arg.dest.Replace("%", "%%") + "\" \"" + arg.src.Replace("%", "%%") + "\"");
            }

            // create data and update symbolic links
            // [Fork] /S and the outer quotes keep a Frosty folder with & in its path in one piece
            ExecuteProcess("cmd.exe", "/S /C \"\"" + AppDomain.CurrentDomain.BaseDirectory + "\\run.bat\"\"", true, true);

            // delete batch
            if (File.Exists("run.bat"))
            {
                File.Delete("run.bat");
            }

            // validate
            foreach (SymLinkStruct arg in cmdArgs)
            {
                if ((arg.isFolder && (!Directory.Exists(arg.dest) || IsPlainFolderInsteadOfLink(arg.dest, true, arg.src))) || (!arg.isFolder && !File.Exists(arg.dest)))
                    return false;
            }

            return true;
        }

        // [Linux fix] no cmd mklink under Wine: file links are hard links, folder links Linux links
        private bool RunLinuxLinks(List<SymLinkStruct> cmdArgs)
        {
            if (DiagnosticLog.Enabled)
                DiagnosticLog.Log($"Linux: game folder {WineSupport.ToUnixPath(m_fs.BasePath)} on {WineSupport.DescribeFileSystem(m_fs.BasePath)}");
            List<string> errors = new List<string>();

            foreach (SymLinkStruct link in cmdArgs.Where(l => !l.isFolder))
            {
                if (!File.Exists(link.dest) && !WineSupport.CreateHardLink(link.dest, link.src, out int error))
                    errors.Add($"hard link {link.dest}: error {error}");
            }

            List<SymLinkStruct> folders = cmdArgs.Where(l => l.isFolder).ToList();
            if (folders.Count > 0)
            {
                if (!WineSupport.CreateFolderLinks(folders.Select(l => new KeyValuePair<string, string>(l.dest, l.src)).ToList(), out string folderErrors))
                    errors.Add("folder links not made: " + folderErrors);
                else if (!string.IsNullOrEmpty(folderErrors))
                    errors.Add(folderErrors);
            }

            List<SymLinkStruct> missing = cmdArgs.Where(l => l.isFolder ? !Directory.Exists(l.dest) : !File.Exists(l.dest)).ToList();
            App.Logger.Log("Linux: made {0} of {1} links to the game's files ({2} folder links)", cmdArgs.Count - missing.Count, cmdArgs.Count, folders.Count);
            if (missing.Count > 0)
                App.Logger.Log("Linux: {0} link(s) missing, first one {1}", missing.Count, missing[0].dest);
            foreach (string error in errors)
                App.Logger.Log("Linux: {0}", error);
            foreach (SymLinkStruct link in missing)
                DiagnosticLog.Log($"  missing link {WineSupport.ToUnixPath(link.dest)} -> {WineSupport.ToUnixPath(link.src)}");
            return missing.Count == 0;
        }

        public static void ExecuteProcess(string processName, string args = "", bool waitForExit = false, bool asAdmin = false, Dictionary<string, string> env = null)
        {
            using (Process process = new Process())
            {
                FileInfo fi = new FileInfo(processName);

                process.StartInfo.FileName = processName;
                process.StartInfo.WorkingDirectory = fi.DirectoryName;
                process.StartInfo.Arguments = args;
                process.StartInfo.UseShellExecute = false;

                if (env != null)
                {
                    foreach (string key in env.Keys)
                    {
                        process.StartInfo.EnvironmentVariables[key] = env[key];
                    }
                }

                if (asAdmin)
                {
                    process.StartInfo.UseShellExecute = true;
                    process.StartInfo.Verb = "runas";
                }

                try
                {
                    process.Start();
                    if (DiagnosticLog.Enabled)
                        DiagnosticLog.Log($"Started {fi.Name}{DescribeProcessId(process)}");

                    if (waitForExit)
                        process.WaitForExit();
                }
                catch (Exception e)
                {
                    DiagnosticLog.Log($"Could not start {processName}: {e.Message}");
                }
            }
        }

        private class TextureChunkInfo
        {
            public Guid ChunkId;
            public uint NameHash;
            public Guid OriginalChunkId;
            public HashSet<int> OriginalChunkBundles;
            public HashSet<int> ChunkBundles;
        }

        // [DAI fix] name hash of each game chunk a texture or mesh swap removes, to find its chunk meta in DLC bundles
        private ConcurrentDictionary<Guid, int> m_removedChunkHashes = new ConcurrentDictionary<Guid, int>();

        // the game keeps at most one chunk per texture in a bundle; keep the one the winning header points at
        private void ReconcileTextureChunks()
        {
            m_modifiedBundles.TryGetValue(s_chunksBundleHash, out ModBundleInfo chunksBundle);
            Dictionary<string, TextureChunkInfo> textures = new Dictionary<string, TextureChunkInfo>();
            HashSet<Guid> dropped = new HashSet<Guid>();
            HashSet<Guid> added = new HashSet<Guid>();

            foreach (ModBundleInfo bundle in m_modifiedBundles.Values)
            {
                if (bundle.Name == s_chunksBundleHash)
                    continue;

                foreach (string name in bundle.Modify.Res.Concat(bundle.Add.Res))
                {
                    if (!textures.TryGetValue(name, out TextureChunkInfo tex))
                    {
                        tex = ReadTextureChunkInfo(name);
                        textures.Add(name, tex);
                    }
                    if (tex == null)
                        continue;

                    bool hasChunk = tex.OriginalChunkBundles.Contains(bundle.Name) || tex.ChunkBundles.Contains(bundle.Name) || bundle.Add.Chunks.Contains(tex.ChunkId);
                    List<Guid> others = new List<Guid>();
                    foreach (Guid id in bundle.Add.Chunks)
                    {
                        if (id != tex.ChunkId && m_modifiedChunks.TryGetValue(id, out ChunkAssetEntry chunk) && (uint)chunk.H32 == tex.NameHash)
                            others.Add(id);
                    }

                    // a header-only bundle stays header-only, as in the game
                    if (!hasChunk && others.Count == 0)
                        continue;

                    if (tex.ChunkId == tex.OriginalChunkId)
                    {
                        bundle.Remove.Chunks.Remove(tex.ChunkId);
                    }
                    else if (m_modifiedChunks.ContainsKey(tex.ChunkId) || tex.ChunkBundles.Contains(bundle.Name))
                    {
                        if (tex.OriginalChunkId != Guid.Empty)
                        {
                            bundle.Remove.Chunks.Add(tex.OriginalChunkId);
                            m_removedChunkHashes[tex.OriginalChunkId] = (int)tex.NameHash;
                        }
                        if (!tex.ChunkBundles.Contains(bundle.Name) && bundle.Add.Chunks.Add(tex.ChunkId))
                            added.Add(tex.ChunkId);
                    }
                    else
                    {
                        continue;
                    }

                    foreach (Guid id in others)
                    {
                        bundle.Add.Chunks.Remove(id);
                        dropped.Add(id);
                    }
                }
            }

            // a dropped chunk no bundle uses any more doesn't need to go into chunks0 either
            if (chunksBundle != null)
            {
                foreach (ModBundleInfo bundle in m_modifiedBundles.Values)
                {
                    if (bundle.Name != s_chunksBundleHash)
                    {
                        dropped.ExceptWith(bundle.Add.Chunks);
                        dropped.ExceptWith(bundle.Modify.Chunks);
                    }
                }
                foreach (Guid id in dropped)
                    chunksBundle.Add.Chunks.Remove(id);
            }

            foreach (Guid id in added)
            {
                if (chunksBundle == null || (!chunksBundle.Add.Chunks.Contains(id) && !chunksBundle.Modify.Chunks.Contains(id)))
                    AddToChunksBundle(id, m_am.GetChunkEntry(id) == null);
            }
        }

        private TextureChunkInfo ReadTextureChunkInfo(string name)
        {
            if (!m_modifiedRes.TryGetValue(name, out ResAssetEntry entry) || entry.ResType != (uint)ResourceType.DxTexture || entry.ExtraData != null || !m_archiveData.TryGetValue(entry.Sha1, out ArchiveInfo data))
                return null;

            TextureChunkInfo tex = new TextureChunkInfo();
            try
            {
                byte[] header;
                using (CasReader reader = new CasReader(new MemoryStream(data.Data)))
                    header = reader.Read();
                if (header == null || header.Length < 112)
                    return null;
                tex.ChunkId = ReadDaiTextureChunkId(header);
                tex.NameHash = BitConverter.ToUInt32(header, 108);

                ResAssetEntry original = m_am.GetResEntry(name);
                if (original != null)
                {
                    using (NativeReader reader = new NativeReader(m_am.GetRes(original)))
                        tex.OriginalChunkId = ReadDaiTextureChunkId(reader.ReadToEnd());
                }
            }
            catch (Exception)
            {
                return null;
            }

            if (tex.ChunkId == Guid.Empty)
                return null;

            tex.OriginalChunkBundles = GetChunkBundleHashes(tex.OriginalChunkId);
            tex.ChunkBundles = (tex.ChunkId == tex.OriginalChunkId) ? tex.OriginalChunkBundles : GetChunkBundleHashes(tex.ChunkId);
            return tex;
        }

        private HashSet<int> GetChunkBundleHashes(Guid id)
        {
            HashSet<int> hashes = new HashSet<int>();
            ChunkAssetEntry chunk = (id == Guid.Empty) ? null : m_am.GetChunkEntry(id);
            if (chunk != null)
            {
                foreach (int bid in chunk.Bundles)
                    hashes.Add(HashBundle(m_am.GetBundleEntry(bid)));
            }
            return hashes;
        }

        // [DAI fix] the mod each mesh came from and one line per mesh, for the Fix Stretched Mod Outfits list in the ModData Build Log
        // [DAV fix] Veilguard notes them too, for the Repair Blurry Mod Outfits and Fill Empty Mesh Parts lists
        private string m_loadingMod;
        private ConcurrentDictionary<string, string> m_meshMods = new ConcurrentDictionary<string, string>();
        private List<KeyValuePair<string, string>> m_shadowRepairLog = new List<KeyValuePair<string, string>>();

        private void NoteMeshMod(ResAssetEntry entry)
        {
            if (m_loadingMod != null && entry.ResType == (uint)ResourceType.MeshSet && (IsDai || IsDav))
                m_meshMods[entry.Name] = m_loadingMod;
        }

        // [DAV fix] the mod each ebx came from, only for files a mod brings itself
        private ConcurrentDictionary<string, string> m_ebxMods = new ConcurrentDictionary<string, string>();

        private void NoteEbxMod(EbxAssetEntry entry, byte[] data)
        {
            if (!IsDav)
                return;
            if (data != null)
                m_ebxMods[entry.Name] = m_loadingMod ?? "(unknown mod)";
            else
                m_ebxMods.TryRemove(entry.Name, out _);
        }

        private sealed class AreaFile
        {
            public string Mod;
            public Sha1 Sha1;
            public byte[] Data;
        }

        // [DAI fix] every mod's copy of an area's description file, in load order
        private ConcurrentDictionary<string, List<AreaFile>> m_areaFiles = new ConcurrentDictionary<string, List<AreaFile>>();

        private void NoteAreaFile(EbxAssetEntry entry, byte[] data)
        {
            // a mod loads each of its files once and mods load one after another, so a list is never used by two threads
            if (data != null && m_loadingMod != null && DaiBundleLists.IsAreaFile(entry.Name) && DaiBundleLists.Enabled)
                m_areaFiles.GetOrAdd(entry.Name, name => new List<AreaFile>()).Add(new AreaFile() { Mod = m_loadingMod, Sha1 = entry.Sha1, Data = data });
        }

        private EbxAsset ReadAreaFile(AreaFile file)
        {
            if (Utils.GenerateSha1(file.Data) != file.Sha1)
                throw new InvalidDataException("the file is damaged");
            return DaiBundleLists.Read(DecompressArchiveData(file.Data), m_fs);
        }

        private void CombineDaiBundleLists()
        {
            Dictionary<string, int[]> added = new Dictionary<string, int[]>();
            List<string> areas = new List<string>();
            foreach (KeyValuePair<string, List<AreaFile>> pair in m_areaFiles.OrderBy(pair => pair.Key))
            {
                m_cancelToken.ThrowIfCancellationRequested();

                // the file that won the load order stays the base
                if (!m_modifiedEbx.TryGetValue(pair.Key, out EbxAssetEntry entry) || entry.ExtraData != null)
                    continue;
                AreaFile winner = pair.Value.FindLast(file => file.Sha1 == entry.Sha1);
                List<AreaFile> others = pair.Value.AsEnumerable().Reverse().Where(file => file.Sha1 != entry.Sha1).GroupBy(file => file.Sha1).Select(files => files.First()).ToList();
                EbxAssetEntry gameEntry = m_am.GetEbxEntry(pair.Key);
                if (winner == null || others.Count == 0 || gameEntry == null)
                    continue;

                try
                {
                    EbxAsset combined = ReadAreaFile(winner);
                    EbxAsset game = m_am.GetEbx(gameEntry, getUnmodifiedData: true);
                    if (game == null || !game.IsValid)
                        throw new InvalidDataException("the game's own file couldn't be read");

                    List<KeyValuePair<string, int[]>> addedHere = new List<KeyValuePair<string, int[]>>();
                    foreach (AreaFile other in others)
                    {
                        try
                        {
                            DaiBundleLists.AddMissing(combined, ReadAreaFile(other), game, out int bundles, out int superBundles);
                            if (bundles + superBundles > 0)
                                addedHere.Add(new KeyValuePair<string, int[]>(other.Mod, new[] { bundles, superBundles }));
                        }
                        catch (Exception e)
                        {
                            App.Logger.LogWarning("Bundle edits: couldn't read {0} from {1}, so its bundles there are left out ({2})", pair.Key, other.Mod, e.Message);
                        }
                    }
                    if (addedHere.Count == 0)
                        continue;

                    byte[] ebx = DaiBundleLists.Write(combined);
                    byte[] data = Utils.CompressFile(ebx);

                    ReleaseArchiveRef(entry.Sha1);
                    entry.Sha1 = Utils.GenerateSha1(data);
                    entry.Size = data.Length;
                    entry.OriginalSize = ebx.Length;
                    AddArchiveRef(entry.Sha1, data);

                    foreach (KeyValuePair<string, int[]> mod in addedHere)
                    {
                        if (!added.TryGetValue(mod.Key, out int[] total))
                            added.Add(mod.Key, total = new int[3]);
                        total[0] += mod.Value[0];
                        total[1] += mod.Value[1];
                        total[2]++;
                    }
                    string[] path = pair.Key.Split('/');
                    areas.Add($"{path[path.Length - 2]} ({DaiBundleLists.CountBundles(combined)})");
                }
                catch (Exception e)
                {
                    App.Logger.LogWarning("Bundle edits: couldn't combine {0}, so only the file from {1} is used there ({2})", pair.Key, winner.Mod, e.Message);
                }
            }
            m_areaFiles.Clear();
            if (areas.Count == 0)
                return;

            App.Logger.Log("Bundle edits: applied mods change the bundles of the same areas, combining them (experimental, Options > Dragon Age Inquisition)");
            foreach (KeyValuePair<string, int[]> mod in added)
                App.Logger.Log("Bundle edits: {0} adds {1} bundle(s) and {2} superbundle(s) in {3} area(s)", mod.Key, mod.Value[0], mod.Value[1], mod.Value[2]);
            App.Logger.Log("Bundle edits: {0} area(s) combined, with their number of bundles: {1}", areas.Count, string.Join(", ", areas));
        }

        // [DAI fix] meshes imported with the Editor can have the whole outfit or its shadow in one section; split it when it has too many bones
        private void RepairDaiShadowSections()
        {
            Dictionary<Sha1, List<KeyValuePair<byte[], byte[]>>> compressed = new Dictionary<Sha1, List<KeyValuePair<byte[], byte[]>>>();
            HashSet<Guid> rewritten = new HashSet<Guid>();
            HashSet<string> repairedMods = new HashSet<string>();
            int repaired = 0, unrepaired = 0;
            m_shadowRepairLog.Clear();

            foreach (ResAssetEntry res in m_modifiedRes.Values.OrderBy(r => r.Name, StringComparer.Ordinal))
            {
                if (res.ResType != (uint)ResourceType.MeshSet || res.ExtraData != null || res.ResMeta == null)
                    continue;

                try
                {
                    if (!m_archiveData.TryGetValue(res.Sha1, out ArchiveInfo resInfo))
                        continue;

                    DaiShadowRepair.Result result = DaiShadowRepair.Repair(DecompressArchiveData(resInfo.Data), res.ResMeta, id =>
                    {
                        // only whole chunks a mod supplies, and not one already rewritten for another mesh
                        if (rewritten.Contains(id) || !m_modifiedChunks.TryGetValue(id, out ChunkAssetEntry chunk) || chunk.ExtraData != null || chunk.LogicalOffset != 0 || chunk.RangeStart != 0)
                            return null;
                        return m_archiveData.TryGetValue(chunk.Sha1, out ArchiveInfo chunkInfo) ? DecompressArchiveData(chunkInfo.Data) : null;
                    }, out int unrepairedBones);

                    if (!m_meshMods.TryGetValue(res.Name, out string modName))
                        modName = "(unknown mod)";

                    if (unrepairedBones > 0)
                    {
                        unrepaired++;
                        m_shadowRepairLog.Add(new KeyValuePair<string, string>(modName, $"not repaired: {res.Name} ({unrepairedBones} bones in one section, it may look stretched in game)"));
                        DiagnosticLog.Log($"Outfit repair: {res.Name} from '{modName}' not repaired, {unrepairedBones} bones in one section");
                    }
                    if (result == null)
                        continue;

                    foreach (KeyValuePair<Guid, byte[]> pair in result.Chunks)
                    {
                        ChunkAssetEntry chunk = m_modifiedChunks[pair.Key];
                        rewritten.Add(pair.Key);

                        // the LODs of an imported mesh usually share one set of data
                        if (!compressed.TryGetValue(chunk.Sha1, out List<KeyValuePair<byte[], byte[]>> known))
                            compressed.Add(chunk.Sha1, known = new List<KeyValuePair<byte[], byte[]>>());
                        byte[] data = known.FirstOrDefault(k => k.Key.SequenceEqual(pair.Value)).Value;
                        if (data == null)
                        {
                            data = Utils.CompressFile(pair.Value);
                            known.Add(new KeyValuePair<byte[], byte[]>(pair.Value, data));
                        }

                        ReleaseArchiveRef(chunk.Sha1);
                        chunk.Sha1 = Utils.GenerateSha1(data);
                        chunk.Size = data.Length;
                        AddArchiveRef(chunk.Sha1, data);
                    }

                    byte[] resData = Utils.CompressFile(result.Res);
                    ReleaseArchiveRef(res.Sha1);
                    res.Sha1 = Utils.GenerateSha1(resData);
                    res.Size = resData.Length;
                    res.OriginalSize = result.Res.Length;
                    res.ResMeta = result.Meta;
                    AddArchiveRef(res.Sha1, resData);

                    repaired++;
                    repairedMods.Add(modName);
                    string bones = string.Join(", ", new[]
                    {
                        result.BonesBefore > 0 ? $"outfit {result.BonesBefore} -> {result.BonesAfter}" : null,
                        result.ShadowBonesBefore > 0 ? $"shadow {result.ShadowBonesBefore} -> {result.ShadowBonesAfter}" : null
                    }.Where(b => b != null));
                    m_shadowRepairLog.Add(new KeyValuePair<string, string>(modName, $"repaired: {res.Name} ({bones} bones in one section)"));
                    DiagnosticLog.Log($"Outfit repair: {res.Name} from '{modName}', {result.Sections} section(s) split, {result.Folded} with the least used bones merged, {bones}");
                }
                catch (Exception e)
                {
                    DiagnosticLog.Log($"Outfit repair skipped for {res.Name}: {e.Message}");
                }
            }

            // one line here, the meshes are listed in the ModData Build Log
            string where = Config.Get<bool>("PrintLog", false) ? "" : " (turn on ModData Build Log in Options to list them)";
            if (repaired > 0 && unrepaired > 0)
                App.Logger.Log("Repaired {0} outfit mesh(es) in {1} mod(s), {2} could not be repaired{3}", repaired, repairedMods.Count, unrepaired, where);
            else if (repaired > 0)
                App.Logger.Log("Repaired {0} outfit mesh(es) in {1} mod(s)", repaired, repairedMods.Count);
            else if (unrepaired > 0)
                App.Logger.Log("{0} outfit mesh(es) could not be repaired{1}", unrepaired, where);
        }


        // [DAV fix] a mod whose depth copies don't match the shaders its database links blurs under FSR and FG;
        // the mesh plugin rebuilds those copies while mods are applied, the mod files are left as they are
        private List<KeyValuePair<string, string>> m_depthRepairLog = new List<KeyValuePair<string, string>>();

        private void RepairDavDepthCopies()
        {
            Func<MeshRepairService.Request, MeshRepairService.Result> repair = null;
            foreach (ExecutionAction action in App.PluginManager.ExecutionActions)
            {
                if (action.MeshRepair != null)
                {
                    repair = action.MeshRepair;
                    break;
                }
            }

            if (repair == null)
            {
                DiagnosticLog.Log("Outfit blur repair: the mesh plugin is not loaded, so nothing was repaired");
                return;
            }

            m_depthRepairLog.Clear();
            HashSet<Guid> rewritten = new HashSet<Guid>();
            HashSet<string> repairedMods = new HashSet<string>();
            Dictionary<Sha1, List<KeyValuePair<byte[], byte[]>>> compressed = new Dictionary<Sha1, List<KeyValuePair<byte[], byte[]>>>();
            int repaired = 0, untouched = 0, failed = 0;
            object session = new object();

            // the mesh assets and databases the mod holds, read straight out of the mod's own data
            byte[] ModEbx(string name)
            {
                if (!m_modifiedEbx.TryGetValue(name, out EbxAssetEntry ebx))
                    return null;
                return m_archiveData.TryGetValue(ebx.Sha1, out ArchiveInfo info) ? DecompressArchiveData(info.Data) : null;
            }

            List<string> databases = new List<string>();
            foreach (EbxAssetEntry ebx in m_modifiedEbx.Values.OrderBy(e => e.Name, StringComparer.Ordinal))
            {
                EbxAssetEntry game = m_am.GetEbxEntry(ebx.Name);
                if ((game != null && game.Type == "MeshVariationDatabase")
                    || ebx.Name.IndexOf("meshvariationdb", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    databases.Add(ebx.Name);
                }
            }

            foreach (ResAssetEntry res in m_modifiedRes.Values.OrderBy(r => r.Name, StringComparer.Ordinal))
            {
                if (res.ResType != (uint)ResourceType.MeshSet || res.ExtraData != null || res.ResMeta == null)
                    continue;

                if (!m_meshMods.TryGetValue(res.Name, out string modName))
                    modName = "(unknown mod)";

                try
                {
                    if (!m_archiveData.TryGetValue(res.Sha1, out ArchiveInfo resInfo))
                        continue;

                    // a mod's own mesh goes into every bundle, data that's only added to more of them doesn't, so the two can't change together
                    bool gameMesh = IsGameCopy(res, m_am.GetResEntry(res.Name));

                    MeshRepairService.Result result = repair(new MeshRepairService.Request
                    {
                        Name = res.Name,
                        Res = DecompressArchiveData(resInfo.Data),
                        Meta = res.ResMeta,
                        Chunk = id =>
                        {
                            // only whole chunks a mod supplies, and not one already rewritten for another mesh
                            if (rewritten.Contains(id))
                            {
                                DiagnosticLog.Log($"Outfit blur repair: {res.Name} shares chunk {id} with a mesh already repaired, so it is left as it is");
                                return null;
                            }

                            if (!m_modifiedChunks.TryGetValue(id, out ChunkAssetEntry chunk) || chunk.ExtraData != null || chunk.LogicalOffset != 0 || chunk.RangeStart != 0 || IsGameCopy(chunk, m_am.GetChunkEntry(id)) != gameMesh)
                                return null;
                            return m_archiveData.TryGetValue(chunk.Sha1, out ArchiveInfo chunkInfo) ? DecompressArchiveData(chunkInfo.Data) : null;
                        },
                        Ebx = ModEbx,
                        Databases = databases,
                        Game = m_am,
                        FileSystem = m_fs,
                        RestoreEmptied = true,
                        Session = session
                    });

                    if (result.Res == null || result.Meta == null)
                    {
                        untouched++;
                        DiagnosticLog.Log($"Outfit blur repair: {res.Name} from '{modName}' left as it is ({result.LeftAlone})");
                        continue;
                    }

                    // everything is compressed before any entry is changed, so a mesh is never left half written
                    byte[] resData = Utils.CompressFile(result.Res);

                    foreach (KeyValuePair<Guid, byte[]> pair in result.Chunks)
                    {
                        ChunkAssetEntry chunk = m_modifiedChunks[pair.Key];
                        rewritten.Add(pair.Key);

                        // two LODs of a mesh can hold the same data
                        if (!compressed.TryGetValue(chunk.Sha1, out List<KeyValuePair<byte[], byte[]>> known))
                            compressed.Add(chunk.Sha1, known = new List<KeyValuePair<byte[], byte[]>>());
                        byte[] data = known.FirstOrDefault(k => k.Key.SequenceEqual(pair.Value)).Value;
                        if (data == null)
                        {
                            data = Utils.CompressFile(pair.Value);
                            known.Add(new KeyValuePair<byte[], byte[]>(pair.Value, data));
                        }

                        ReleaseArchiveRef(chunk.Sha1);
                        chunk.Sha1 = Utils.GenerateSha1(data);
                        chunk.Size = data.Length;

                        // the rebuilt copies make the data longer, and the bundle records both lengths
                        chunk.LogicalSize = (uint)pair.Value.Length;
                        if (chunk.RangeEnd != 0)
                            chunk.RangeEnd = (uint)data.Length;
                        AddArchiveRef(chunk.Sha1, data);
                    }

                    ReleaseArchiveRef(res.Sha1);
                    res.Sha1 = Utils.GenerateSha1(resData);
                    res.Size = resData.Length;
                    res.OriginalSize = result.Res.Length;
                    res.ResMeta = result.Meta;
                    AddArchiveRef(res.Sha1, resData);

                    repaired++;
                    repairedMods.Add(modName);
                    string added = result.SectionsAdded > 0 ? $", {result.SectionsAdded} section(s) added" : "";
                    m_depthRepairLog.Add(new KeyValuePair<string, string>(modName, $"repaired: {res.Name} ({result.CopiesPerLod} depth copies per detail level{added})"));
                    DiagnosticLog.Log($"Outfit blur repair: {res.Name} from '{modName}', {result.CopiesPerLod} depth copies per detail level{added}");
                }
                catch (Exception e)
                {
                    failed++;
                    m_depthRepairLog.Add(new KeyValuePair<string, string>(modName, $"not repaired: {res.Name} ({e.Message})"));
                    DiagnosticLog.Log($"Outfit blur repair skipped for {res.Name}: {e.Message}");
                }
            }

            // one line here, the meshes are listed in the ModData Build Log
            string where = Config.Get<bool>("PrintLog", false) ? "" : " (turn on ModData Build Log in Options to list them)";
            if (repaired > 0 && failed > 0)
                App.Logger.Log("Repaired the depth copies of {0} outfit mesh(es) in {1} mod(s), {2} could not be repaired{3}", repaired, repairedMods.Count, failed, where);
            else if (repaired > 0)
                App.Logger.Log("Repaired the depth copies of {0} outfit mesh(es) in {1} mod(s)", repaired, repairedMods.Count);
            else if (failed > 0)
                App.Logger.Log("{0} outfit mesh(es) could not be repaired{1}", failed, where);
            else if (untouched > 0)
                DiagnosticLog.Log($"Outfit blur repair: {untouched} mesh(es) looked at, none needed repairing");
        }

        // [DAV fix] with ray tracing on, a mesh part without triangles crashes the game; the mesh plugin gives each
        // a tiny one while mods are applied, the mod files are left as they are
        private List<KeyValuePair<string, string>> m_emptyPartLog = new List<KeyValuePair<string, string>>();

        private class FilledMesh
        {
            public ResAssetEntry Res;
            public string Mod;
            public MeshRepairService.Result Result;
            public string Problem;
            public Dictionary<AssetEntry, (byte[] Data, int Length)> Files = new Dictionary<AssetEntry, (byte[] Data, int Length)>();    // packed, with the unpacked length
        }

        private void FillEmptyMeshParts()
        {
            m_emptyPartLog.Clear();
            Func<MeshRepairService.Request, MeshRepairService.Result> fill = App.PluginManager.ExecutionActions.Select(a => a.EmptyPartFill).FirstOrDefault(f => f != null);
            if (fill == null)
            {
                DiagnosticLog.Log("Empty mesh parts: the mesh plugin is not loaded, so nothing was filled");
                return;
            }

            byte[] Data(AssetEntry entry) => entry != null && entry.ExtraData == null && m_archiveData.TryGetValue(entry.Sha1, out ArchiveInfo info) ? DecompressArchiveData(info.Data) : null;
            ResAssetEntry ByRid(ulong resRid) => m_modifiedRes.Values.FirstOrDefault(r => r.ResRid == resRid);
            // a file that's only added to more bundles stays the game's in all others, so it can't be changed here
            byte[] OwnData(AssetEntry entry, AssetEntry original) => entry != null && !IsGameCopy(entry, original) ? Data(entry) : null;
            object session = new object();

            List<FilledMesh> meshes = new List<FilledMesh>();
            Dictionary<Guid, int> chunkUsers = new Dictionary<Guid, int>();
            foreach (ResAssetEntry res in m_modifiedRes.Values.Where(r => r.ResType == (uint)ResourceType.MeshSet && r.ResMeta != null).OrderBy(r => r.Name).ToList())
            {
                m_cancelToken.ThrowIfCancellationRequested();
                FilledMesh mesh = new FilledMesh { Res = res, Mod = m_meshMods.TryGetValue(res.Name, out string modName) ? modName : "(unknown mod)" };
                try
                {
                    byte[] data = Data(res);
                    if (data == null)
                        continue;

                    mesh.Result = fill(new MeshRepairService.Request
                    {
                        Name = res.Name,
                        Res = data,
                        Meta = res.ResMeta,
                        // only whole chunks a mod supplies
                        Chunk = id => m_modifiedChunks.TryGetValue(id, out ChunkAssetEntry chunk) && chunk.LogicalOffset == 0 && chunk.RangeStart == 0 ? OwnData(chunk, m_am.GetChunkEntry(id)) : null,
                        Ebx = name => m_modifiedEbx.TryGetValue(name, out EbxAssetEntry ebx) ? Data(ebx) : null,
                        EbxNames = m_modifiedEbx.Keys,
                        ResByRid = resRid => OwnData(ByRid(resRid), m_am.GetResEntry(resRid)),
                        ResRids = m_modifiedRes.Values.Select(r => r.ResRid),
                        Game = m_am,
                        FileSystem = m_fs,
                        Session = session
                    });
                    foreach (Guid id in mesh.Result.LodChunks)
                        chunkUsers[id] = chunkUsers.TryGetValue(id, out int count) ? count + 1 : 1;

                    mesh.Problem = mesh.Result.LeftAlone;
                    if (mesh.Result.Res != null)
                    {
                        List<(AssetEntry Entry, byte[] Data)> files = new List<(AssetEntry Entry, byte[] Data)> { (res, mesh.Result.Res) };
                        files.AddRange(mesh.Result.Chunks.Select(c => ((AssetEntry)m_modifiedChunks[c.Key], c.Value)));
                        files.AddRange(mesh.Result.Cloth.Select(c => ((AssetEntry)ByRid(c.Key), c.Value)));

                        byte[][] compressed = new byte[files.Count][];
                        WorkerPool.For(files.Count, i => compressed[i] = Utils.CompressFile(files[i].Data));
                        for (int i = 0; i < files.Count; i++)
                            mesh.Files.Add(files[i].Entry, (compressed[i], files[i].Data.Length));
                    }
                }
                catch (Exception e)
                {
                    mesh.Problem = e.Message;
                    mesh.Files.Clear();
                    if (mesh.Result != null)
                        mesh.Result.StillEmpty |= mesh.Result.PartsFilled > 0;
                }

                // only the packed data is needed from here on
                if (mesh.Result != null)
                {
                    mesh.Result.Res = null;
                    mesh.Result.Chunks.Clear();
                    mesh.Result.Cloth.Clear();
                }
                if (mesh.Files.Count > 0 || mesh.Problem != null)
                    meshes.Add(mesh);
            }

            HashSet<AssetEntry> written = new HashSet<AssetEntry>();
            SortedSet<string> filledMods = new SortedSet<string>(), leftMods = new SortedSet<string>();
            foreach (FilledMesh mesh in meshes)
            {
                // a mesh gets all of its files or none
                if (mesh.Files.Count > 0 && (mesh.Result.LodChunks.Any(id => chunkUsers[id] > 1) || mesh.Files.Keys.Any(written.Contains)))
                {
                    mesh.Problem = "it shares its data with another mesh";
                    mesh.Result.StillEmpty |= mesh.Result.PartsFilled > 0;
                    mesh.Files.Clear();
                }

                foreach (KeyValuePair<AssetEntry, (byte[] Data, int Length)> file in mesh.Files)
                {
                    AssetEntry entry = file.Key;
                    written.Add(entry);
                    ReleaseArchiveRef(entry.Sha1);
                    entry.Sha1 = Utils.GenerateSha1(file.Value.Data);
                    entry.Size = file.Value.Data.Length;
                    AddArchiveRef(entry.Sha1, file.Value.Data);

                    if (entry is ChunkAssetEntry chunk)
                    {
                        chunk.LogicalSize = (uint)file.Value.Length;
                        if (chunk.RangeEnd != 0)
                            chunk.RangeEnd = (uint)file.Value.Data.Length;
                    }
                    else
                        entry.OriginalSize = file.Value.Length;
                }

                int parts = mesh.Result?.PartsFilled ?? 0, starts = mesh.Result?.StartsCorrected ?? 0;
                if (mesh.Files.Count > 0)
                {
                    mesh.Res.ResMeta = mesh.Result.Meta;
                    if (parts > 0)
                        filledMods.Add(mesh.Mod);
                    string done = parts > 0 ? $"{parts} part(s) filled" : $"{starts} start number(s) corrected";
                    m_emptyPartLog.Add(new KeyValuePair<string, string>(mesh.Mod, $"{mesh.Res.Name}: {done}"));
                }
                DiagnosticLog.Log($"Empty mesh parts: {mesh.Res.Name} from '{mesh.Mod}', {parts} part(s) filled, {starts} start number(s) corrected{(mesh.Files.Count > 0 ? "" : ", not used")}{(mesh.Problem == null ? "" : ": " + mesh.Problem)}");

                if (mesh.Problem != null)
                {
                    bool stillEmpty = mesh.Result?.StillEmpty == true;
                    if (stillEmpty)
                        leftMods.Add(mesh.Mod);
                    m_emptyPartLog.Add(new KeyValuePair<string, string>(mesh.Mod, $"{mesh.Res.Name}: {(stillEmpty ? "still has an empty part" : "left as it is")} ({mesh.Problem})"));
                }
            }

            string where = Config.Get<bool>("PrintLog", false) ? "" : " (turn on ModData Build Log in Options to list them)";
            string Names(SortedSet<string> mods) => string.Join(", ", mods.Take(5)) + (mods.Count > 5 ? $" and {mods.Count - 5} more{where}" : "");
            if (filledMods.Count > 0)
                App.Logger.Log("Filled empty mesh parts in {0} mod(s), which could crash the game with ray tracing on: {1}", filledMods.Count, Names(filledMods));
            if (leftMods.Count > 0)
                App.Logger.LogWarning("{0} mod(s) still have an empty mesh part, so the game can crash with ray tracing on: {1}", leftMods.Count, Names(leftMods));
        }

        // [DAV fix] older mods have no ids on their lists, and the game can crash on that without DEX
        private void FillMissingListIds()
        {
            bool fill = DavFillListIdsOn;
            SortedSet<string> mods = new SortedSet<string>();
            int filled = 0, left = 0, failed = 0;

            foreach (EbxAssetEntry entry in m_modifiedEbx.Values.ToList())
            {
                // what a handler wrote already has them
                if (entry.ExtraData != null || !m_ebxMods.TryGetValue(entry.Name, out string modName) || !m_archiveData.TryGetValue(entry.Sha1, out ArchiveInfo info))
                    continue;

                try
                {
                    byte[] data = DecompressArchiveData(info.Data);
                    int missing = EbxReflectionIds.CountMissing(data, out int total);
                    if (missing == 0)
                        continue;

                    if (!fill)
                    {
                        // the current version leaves an id empty too when the game has no clear one
                        if (missing == total)
                            mods.Add(modName);
                        continue;
                    }

                    byte[] result = EbxReflectionIds.Fill(data, m_fs, out int count);
                    if (count < missing)
                    {
                        left += missing - count;
                        DiagnosticLog.Log($"Missing IDs: {entry.Name} from '{modName}' keeps {missing - count} of {missing} empty, the game's type list has no clear ID for them");
                    }
                    if (result == null)
                        continue;

                    byte[] compressed = Utils.CompressFile(result);
                    ReleaseArchiveRef(entry.Sha1);
                    entry.Sha1 = Utils.GenerateSha1(compressed);
                    entry.Size = compressed.Length;
                    AddArchiveRef(entry.Sha1, compressed);

                    filled += count;
                    mods.Add(modName);
                    DiagnosticLog.Log($"Missing IDs: {count} filled in for {entry.Name} from '{modName}'");
                }
                catch (Exception e)
                {
                    failed++;
                    DiagnosticLog.Log($"Missing IDs: {entry.Name} from '{modName}' is used as it is: {e.Message}");
                }
            }

            string names = string.Join(", ", mods.Take(5)) + (mods.Count > 5 ? $" and {mods.Count - 5} more" : "");
            if (mods.Count > 5)
                DiagnosticLog.Log($"Missing IDs, all mods: {string.Join(", ", mods)}");
            if (!fill && mods.Count > 0)
                App.Logger.Log("{0} applied mod(s) were made with an older Frosty and have no IDs on their lists: {1}. If the game crashes with them, try Fill In Missing IDs (Options > Dragon Age The Veilguard)", mods.Count, names);
            if (filled > 0)
                App.Logger.Log("Filled in {0} missing ID(s) in {1} mod(s): {2}", filled, mods.Count, names);
            if (left > 0)
                App.Logger.Log("{0} missing ID(s) stay empty, because the game has no clear ID for them", left);
            if (fill && failed > 0)
                App.Logger.LogWarning("{0} mod file(s) could not be checked for missing IDs and are used as they are (Diagnostic Logging lists them)", failed);
        }

        // [DAI fix] most hair mods only replace LOD0, so the game's hair shows below Mesh Quality Ultra; their LOD0 is copied into every LOD
        private void FixDaiHairLods()
        {
            // a chunk another mesh also uses can't take this mesh's LOD0
            Dictionary<Guid, int> chunkUsers = new Dictionary<Guid, int>();
            foreach (ResAssetEntry res in m_modifiedRes.Values)
            {
                if (res.ResType != (uint)ResourceType.MeshSet || res.ExtraData != null || !m_archiveData.TryGetValue(res.Sha1, out ArchiveInfo info))
                    continue;
                try
                {
                    foreach (Guid id in ReadDaiMeshChunkIds(DecompressArchiveData(info.Data)))
                        chunkUsers[id] = chunkUsers.TryGetValue(id, out int count) ? count + 1 : 1;
                }
                catch (Exception)
                {
                }
            }

            // only whole chunks the mod supplies, used by this mesh alone
            bool Usable(Guid id, int meshHash) => m_modifiedChunks.TryGetValue(id, out ChunkAssetEntry chunk) && chunk.ExtraData == null && chunk.LogicalOffset == 0 && chunk.RangeStart == 0
                && m_archiveData.ContainsKey(chunk.Sha1) && chunkUsers.TryGetValue(id, out int users) && users == 1
                && !(m_am.GetChunkEntry(id) is ChunkAssetEntry game && game.H32 != 0 && game.H32 != meshHash);

            string ModOf(ResAssetEntry res) => m_meshMods.TryGetValue(res.Name, out string modName) ? modName : "(unknown mod)";

            List<KeyValuePair<ResAssetEntry, DaiHairLods.Fix>> found = new List<KeyValuePair<ResAssetEntry, DaiHairLods.Fix>>();
            foreach (ResAssetEntry res in m_modifiedRes.Values.OrderBy(r => r.Name, StringComparer.Ordinal))
            {
                if (res.ResType != (uint)ResourceType.MeshSet || res.ExtraData != null || res.ResMeta == null || !DaiHairLods.IsHairMesh(res.Name))
                    continue;

                try
                {
                    ResAssetEntry game = m_am.GetResEntry(res.Name);
                    if (game?.ResMeta == null || !m_archiveData.TryGetValue(res.Sha1, out ArchiveInfo resInfo))
                        continue;

                    byte[] modRes = DecompressArchiveData(resInfo.Data);
                    byte[] gameRes;
                    using (NativeReader reader = new NativeReader(m_am.GetRes(game)))
                        gameRes = reader.ReadToEnd();
                    if (!DaiHairLods.OnlyLod0Changed(modRes, res.ResMeta, gameRes, game.ResMeta))
                        continue;

                    int meshHash = Fnv1.HashString(res.Name);
                    DaiHairLods.Fix fix = DaiHairLods.CopyLod0(modRes, res.ResMeta);
                    if (fix == null || !Usable(fix.Lod0Chunk, meshHash) || fix.LodChunks.Any(id => !Usable(id, meshHash)))
                    {
                        DiagnosticLog.Log($"Hair LODs: {res.Name} from '{ModOf(res)}' only changes LOD0 but can't be fixed (its mesh or chunks can't be rewritten safely)");
                        continue;
                    }

                    found.Add(new KeyValuePair<ResAssetEntry, DaiHairLods.Fix>(res, fix));
                    DiagnosticLog.Log($"Hair LODs: {res.Name} from '{ModOf(res)}' only changes LOD0");
                }
                catch (Exception e)
                {
                    DiagnosticLog.Log($"Hair LOD check skipped for {res.Name}: {e.Message}");
                }
            }
            if (found.Count == 0)
                return;

            // only the Mod Manager fixes them, so a hair the Editor launches looks as the mod will ship
            List<string> mods = found.Select(pair => ModOf(pair.Key)).Distinct().OrderBy(name => name).ToList();
            if (AskDaiHairLodFix == null || (!DaiHairLodFixOn && !AskDaiHairLodFix(mods)))
            {
                App.Logger.Log("{0} hair mod(s) only show on Mesh Quality Ultra. Fix Hair Mods That Need Ultra in the Mod Manager's Options makes them show on every setting", mods.Count);
                return;
            }

            HashSet<string> fixedMods = new HashSet<string>();
            int fixedMeshes = 0;
            foreach (KeyValuePair<ResAssetEntry, DaiHairLods.Fix> pair in found)
            {
                ResAssetEntry res = pair.Key;
                DaiHairLods.Fix fix = pair.Value;
                try
                {
                    byte[] resData = Utils.CompressFile(fix.Res);
                    byte[] lod0 = DecompressArchiveData(m_archiveData[m_modifiedChunks[fix.Lod0Chunk].Sha1].Data);
                    byte[] lod0Compressed = Utils.CompressFile(lod0);
                    Sha1 lod0Sha1 = Utils.GenerateSha1(lod0Compressed);

                    foreach (Guid id in fix.LodChunks)
                    {
                        ChunkAssetEntry chunk = m_modifiedChunks[id];
                        ReleaseArchiveRef(chunk.Sha1);
                        chunk.Sha1 = lod0Sha1;
                        chunk.Size = lod0Compressed.Length;
                        chunk.LogicalSize = (uint)lod0.Length;
                        if (chunk.RangeEnd != 0)
                            chunk.RangeEnd = (uint)lod0Compressed.Length;
                        AddArchiveRef(lod0Sha1, lod0Compressed);
                    }

                    ReleaseArchiveRef(res.Sha1);
                    res.Sha1 = Utils.GenerateSha1(resData);
                    res.Size = resData.Length;
                    res.OriginalSize = fix.Res.Length;
                    res.ResMeta = fix.Meta;
                    AddArchiveRef(res.Sha1, resData);

                    fixedMeshes++;
                    fixedMods.Add(ModOf(res));
                    DiagnosticLog.Log($"Hair LODs: {res.Name} from '{ModOf(res)}' now uses LOD0 for all {fix.LodChunks.Count + 1} LODs");
                }
                catch (Exception e)
                {
                    DiagnosticLog.Log($"Hair LOD fix skipped for {res.Name}: {e.Message}");
                }
            }

            if (fixedMeshes > 0)
                App.Logger.Log("Hair from {0} mod(s) now shows on every Mesh Quality setting", fixedMods.Count);
            if (fixedMeshes < found.Count)
                App.Logger.Log("{0} hair mesh(es) that only show on Mesh Quality Ultra could not be fixed", found.Count - fixedMeshes);
        }

        private static byte[] DecompressArchiveData(byte[] data)
        {
            using (CasReader reader = new CasReader(new MemoryStream(data)))
                return reader.Read();
        }

        // [DAI fix] a .daimod moves each texture to a new chunk id, which shows garbage on Low and Very Low; keep the game's id instead
        private void DaiReuseGameChunkIds(List<DbObject> resources, LegacyResourceData[] data, HashSet<int> sharedChunks, HashSet<int> keptGameChunks, Dictionary<int, HashSet<int>> textureGameBundles)
        {
            Dictionary<Guid, int> added = new Dictionary<Guid, int>();
            Dictionary<Guid, int> removed = new Dictionary<Guid, int>();
            for (int i = 0; i < resources.Count; i++)
            {
                if (resources[i].GetValue<string>("type") != "chunk" || !Guid.TryParse(resources[i].GetValue<string>("name"), out Guid id))
                    continue;
                if (resources[i].GetValue<bool>("isRemoval", false))
                    removed[id] = i;
                else
                    added[id] = i;
            }

            HashSet<Guid> used = new HashSet<Guid>();
            for (int i = 0; i < resources.Count; i++)
            {
                DbObject resource = resources[i];
                if (resource.GetValue<string>("type") != "res" || (uint)resource.GetValue<int>("resType") != (uint)ResourceType.DxTexture || data[i]?.Buffer == null)
                    continue;

                try
                {
                    byte[] header;
                    using (CasReader reader = new CasReader(new MemoryStream(data[i].Buffer)))
                        header = reader.Read();
                    if (header == null || header.Length < 44)
                        continue;

                    ResAssetEntry original = m_am.GetResEntry(resource.GetValue<string>("name"));
                    if (original == null)
                        continue;

                    Guid gameId;
                    using (NativeReader reader = new NativeReader(m_am.GetRes(original)))
                        gameId = ReadDaiTextureChunkId(reader.ReadToEnd());

                    Guid modId = ReadDaiTextureChunkId(header);
                    if (modId == gameId || gameId == Guid.Empty || m_am.GetChunkEntry(gameId) == null || added.ContainsKey(gameId)
                        || !added.TryGetValue(modId, out int chunkIndex) || !removed.TryGetValue(gameId, out int removalIndex) || !used.Add(gameId))
                        continue;

                    HashSet<int> gameBundles = new HashSet<int>();
                    foreach (int bid in original.Bundles)
                        gameBundles.Add(HashBundle(m_am.GetBundleEntry(bid)));

                    Array.Copy(gameId.ToByteArray(), 0, header, 28, 16);
                    byte[] buffer = Utils.CompressFile(header);
                    data[i].Buffer = buffer;
                    data[i].Sha1 = Utils.GenerateSha1(buffer);
                    resource.SetValue("compressedSize", (long)buffer.Length);
                    resource.SetValue("sha1", data[i].Sha1);

                    resources[chunkIndex].SetValue("name", gameId.ToString());
                    sharedChunks.Add(chunkIndex);
                    keptGameChunks.Add(removalIndex);
                    textureGameBundles[i] = gameBundles;
                    textureGameBundles[chunkIndex] = gameBundles;
                }
                catch (Exception)
                {
                }
            }
        }

        // [DAI fix] a .daimod gives a mesh new chunks but lists only the bundles its author knew; the other bundles with the mesh need the same chunk swap
        private void DaiCarryMeshChunks(List<DbObject> resources, LegacyResourceData[] data, HashSet<int> modifiedIds, HashSet<Tuple<int, int>> listedActions)
        {
            Dictionary<Guid, int> added = new Dictionary<Guid, int>();
            Dictionary<Guid, int> removed = new Dictionary<Guid, int>();
            for (int i = 0; i < resources.Count; i++)
            {
                if (resources[i].GetValue<string>("type") != "chunk" || !Guid.TryParse(resources[i].GetValue<string>("name"), out Guid id))
                    continue;
                if (resources[i].GetValue<bool>("isRemoval", false))
                    removed[id] = i;
                else
                    added[id] = i;
            }
            if (added.Count == 0 && removed.Count == 0)
                return;

            // chunks the mod puts into a bundle itself, not only into the game's chunk list
            HashSet<int> bundled = new HashSet<int>();
            foreach (Tuple<int, int> action in listedActions)
            {
                if (action.Item1 != s_chunksBundleHash)
                    bundled.Add(action.Item2);
            }

            foreach (int resourceId in modifiedIds)
            {
                DbObject resource = resources[resourceId];
                if (resource.GetValue<string>("type") != "res" || (uint)resource.GetValue<int>("resType") != (uint)ResourceType.MeshSet || data[resourceId]?.Buffer == null)
                    continue;

                ResAssetEntry original = m_am.GetResEntry(resource.GetValue<string>("name"));
                if (original == null)
                    continue;

                List<Guid> modIds, gameIds;
                try
                {
                    modIds = ReadDaiMeshChunkIds(DecompressArchiveData(data[resourceId].Buffer));
                    using (NativeReader reader = new NativeReader(m_am.GetRes(original)))
                        gameIds = ReadDaiMeshChunkIds(reader.ReadToEnd());
                }
                catch (Exception)
                {
                    continue;
                }

                // chunk meta in a bundle carries the mesh's name hash
                int nameHash = Fnv1.HashString(original.Name.ToLower());
                List<Guid> oldIds = gameIds.FindAll(id => !modIds.Contains(id) && removed.ContainsKey(id));
                List<Guid> newIds = modIds.FindAll(id => !gameIds.Contains(id) && added.TryGetValue(id, out int index) && bundled.Contains(index));
                foreach (Guid id in oldIds)
                    m_removedChunkHashes[id] = nameHash;

                int carried = 0;
                foreach (int bid in original.Bundles)
                {
                    int bundle = HashBundle(m_am.GetBundleEntry(bid));
                    if (listedActions.Contains(Tuple.Create(bundle, resourceId)))
                        continue;

                    carried++;
                    ModBundleInfo modBundle = m_modifiedBundles.GetOrAdd(bundle, new ModBundleInfo() { Name = bundle });
                    foreach (Guid id in oldIds)
                    {
                        if (!listedActions.Contains(Tuple.Create(bundle, removed[id])) && GetChunkBundleHashes(id).Contains(bundle))
                            modBundle.Remove.AddChunk(id);
                    }
                    foreach (Guid id in newIds)
                    {
                        if (listedActions.Contains(Tuple.Create(bundle, added[id])))
                            continue;
                        if (GetChunkBundleHashes(id).Contains(bundle))
                            modBundle.Modify.AddChunk(id);
                        else
                            modBundle.Add.AddChunk(id);
                    }
                }

                if (carried > 0 && (oldIds.Count > 0 || newIds.Count > 0))
                    DiagnosticLog.Log($"Mesh chunks: {original.Name} gets {newIds.Count} new and loses {oldIds.Count} old chunk(s) in {carried} bundle(s) the mod doesn't list");
            }
        }

        // [DAI fix] one mod's chunk removal must not take a chunk the winning mesh still uses
        private void KeepWinningMeshChunks()
        {
            HashSet<Guid> removed = new HashSet<Guid>();
            foreach (ModBundleInfo bundle in m_modifiedBundles.Values)
                removed.UnionWith(bundle.Remove.Chunks);
            if (removed.Count == 0)
                return;

            HashSet<Guid> used = new HashSet<Guid>();
            foreach (ResAssetEntry res in m_modifiedRes.Values)
            {
                if (res.ResType != (uint)ResourceType.MeshSet || res.ExtraData != null || !m_archiveData.TryGetValue(res.Sha1, out ArchiveInfo info))
                    continue;

                try
                {
                    foreach (Guid id in ReadDaiMeshChunkIds(DecompressArchiveData(info.Data)))
                    {
                        if (removed.Contains(id))
                            used.Add(id);
                    }
                }
                catch (Exception)
                {
                }
            }
            if (used.Count == 0)
                return;

            // a remove with an add of the same id is a replace and stays
            foreach (ModBundleInfo bundle in m_modifiedBundles.Values)
                bundle.Remove.Chunks.RemoveWhere(id => used.Contains(id) && !bundle.Add.Chunks.Contains(id));
            DiagnosticLog.Log($"Mesh chunks: kept {used.Count} game chunk(s) a mod removes, the winning mesh uses them");
        }

        // DAI mesh: six LOD offsets at 32, each LOD's chunk id at 88
        private static List<Guid> ReadDaiMeshChunkIds(byte[] res)
        {
            List<Guid> ids = new List<Guid>();
            if (res == null || res.Length < 80)
                return ids;

            for (int i = 0; i < 6; i++)
            {
                long lod = BitConverter.ToInt64(res, 32 + i * 8);
                if (lod <= 0 || lod > res.Length - 104)
                    continue;

                byte[] guidBytes = new byte[16];
                Array.Copy(res, lod + 88, guidBytes, 0, 16);
                Guid id = new Guid(guidBytes);
                if (id != Guid.Empty && !ids.Contains(id))
                    ids.Add(id);
            }
            return ids;
        }

        // DAI texture header: chunk id at 28, name hash (the chunk meta's h32) at 108
        private static Guid ReadDaiTextureChunkId(byte[] header)
        {
            if (header == null || header.Length < 44)
                return Guid.Empty;

            byte[] guidBytes = new byte[16];
            Array.Copy(header, 28, guidBytes, 0, 16);
            return new Guid(guidBytes);
        }

        private class LegacyTextureLayout
        {
            public int NameHash;
            public int MipCount;
            public int FirstMip;
            public uint[] MipSizes = new uint[15];
        }

        // keyed by the chunk each texture header points at
        private Dictionary<Guid, LegacyTextureLayout> ReadLegacyTextureLayouts(string modPath, DbObject resourceList)
        {
            Dictionary<Guid, LegacyTextureLayout> layouts = new Dictionary<Guid, LegacyTextureLayout>();

            foreach (DbObject resource in resourceList)
            {
                if (resource.GetValue<string>("type") != "res" || !resource.HasValue("archiveIndex") || (uint)resource.GetValue<int>("resType") != (uint)ResourceType.Texture)
                    continue;

                // header version 12 and up (MEA uses 13)
                byte[] resMeta = resource.GetValue<byte[]>("resMeta");
                if (resMeta == null || resMeta.Length < 4 || BitConverter.ToUInt32(resMeta, 0) < 12)
                    continue;

                byte[] header;
                try
                {
                    byte[] buffer = GetResourceData(modPath, resource.GetValue<int>("archiveIndex"), resource.GetValue<long>("archiveOffset"), (int)resource.GetValue<long>("compressedSize"));
                    using (CasReader reader = new CasReader(new MemoryStream(buffer)))
                        header = reader.Read();
                }
                catch (Exception)
                {
                    continue;
                }

                // 30 = mipCount, 31 = firstMip, 32 = chunkId, 48 = mipSizes[15]
                if (header == null || header.Length < 108)
                    continue;

                LegacyTextureLayout layout = new LegacyTextureLayout
                {
                    NameHash = Fnv1.HashString(resource.GetValue<string>("name").ToLower()),
                    MipCount = header[30],
                    FirstMip = header[31]
                };
                for (int i = 0; i < 15; i++)
                    layout.MipSizes[i] = BitConverter.ToUInt32(header, 48 + i * 4);

                byte[] guidBytes = new byte[16];
                Array.Copy(header, 32, guidBytes, 0, 16);
                layouts[new Guid(guidBytes)] = layout;
            }

            return layouts;
        }

        // Same split as Utils.CompressTexture; leaves the entry alone if the data has no block boundary there.
        private static void SplitLegacyTextureChunk(LegacyTextureLayout layout, byte[] data, ChunkAssetEntry entry)
        {
            if (layout.MipCount <= 1 || layout.MipCount > 15 || layout.FirstMip <= 0 || layout.FirstMip >= layout.MipCount)
                return;

            long total = 0;
            for (int i = 0; i < layout.MipCount; i++)
                total += layout.MipSizes[i];
            if (total <= 0x10000 || total != entry.LogicalSize)
                return;

            // the bundled part keeps a minimum size of 0x10000, so it can start before firstMip
            long first = 0, second = total;
            for (int i = 0; i < layout.FirstMip && second > 0x10000; i++)
            {
                first += layout.MipSizes[i];
                second -= layout.MipSizes[i];
            }
            if (first == 0)
                return;

            long compressedPos = 0, uncompressedPos = 0, splitPos = -1;
            while (compressedPos + 8 <= data.Length)
            {
                if (uncompressedPos == first)
                    splitPos = compressedPos;

                int p = (int)compressedPos;
                int decompressedSize = ((data[p] << 24) | (data[p + 1] << 16) | (data[p + 2] << 8) | data[p + 3]) & 0x00FFFFFF;
                int compressionType = data[p + 4];
                int flags = data[p + 5];
                int bufferSize = (data[p + 6] << 8) | data[p + 7];

                if ((flags & 0x0F) != 0)
                    bufferSize += (flags & 0x0F) << 16;
                if ((compressionType & 0x7F) == 0x00)
                    bufferSize = decompressedSize;

                compressedPos += 8 + bufferSize;
                uncompressedPos += decompressedSize;
            }

            if (compressedPos != data.Length || uncompressedPos != total || splitPos < 0)
                return;

            entry.LogicalOffset = (uint)first;
            entry.LogicalSize = (uint)(total - first);
            entry.RangeStart = (uint)splitPos;
            entry.RangeEnd = (uint)data.Length;
        }

        private long GetSuperBundleSize(string superBundle)
        {
            string path = m_fs.ResolvePath(superBundle + ".sb");
            return (path != "" && File.Exists(path)) ? new FileInfo(path).Length : 0;
        }

        private class LegacyResourceData
        {
            public byte[] Buffer;
            public Sha1 Sha1;
        }

        // [Fork] read and hash on all threads; applying stays in mod order
        private LegacyResourceData[] ReadLegacyResourceData(string modPath, List<DbObject> resources)
        {
            LegacyResourceData[] result = new LegacyResourceData[resources.Count];
            int workers = Math.Max(1, Math.Min(WorkerPool.MaxThreads, resources.Count));

            WorkerPool.For(workers, worker =>
            {
                Dictionary<string, NativeReader> readers = new Dictionary<string, NativeReader>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    for (int i = worker; i < resources.Count; i += workers)
                    {
                        DbObject resource = resources[i];
                        string type = resource.GetValue<string>("type");
                        if (resource.GetValue<bool>("isRemoval", false) || (type != "ebx" && type != "res" && type != "chunk"))
                            continue;

                        bool fromArchive = resource.HasValue("archiveIndex");
                        string path = fromArchive
                            ? modPath.Replace(".fbmod", "_" + resource.GetValue<int>("archiveIndex").ToString("D2") + ".archive")
                            : m_fs.ResolvePath((ManifestFileRef)resource.GetValue<int>("file"));
                        long offset = fromArchive ? resource.GetValue<long>("archiveOffset") : resource.GetValue<int>("offset");

                        if (!readers.TryGetValue(path, out NativeReader reader))
                        {
                            reader = (fromArchive && !File.Exists(path)) ? null : new NativeReader(new FileStream(path, FileMode.Open, FileAccess.Read));
                            readers.Add(path, reader);
                        }

                        LegacyResourceData data = new LegacyResourceData();
                        if (reader != null)
                        {
                            reader.Position = offset;
                            data.Buffer = reader.ReadBytes((int)resource.GetValue<long>("compressedSize"));
                            data.Sha1 = Utils.GenerateSha1(data.Buffer);
                        }
                        result[i] = data;
                    }
                }
                finally
                {
                    foreach (NativeReader reader in readers.Values)
                        reader?.Dispose();
                }
            });

            return result;
        }

        private byte[] GetResourceData(string modFilename, int archiveIndex, long offset, int size)
        {
            string archiveFilename = modFilename.Replace(".fbmod", "_" + archiveIndex.ToString("D2") + ".archive");
            if (!File.Exists(archiveFilename))
                return null;

            using (NativeReader reader = new NativeReader(new FileStream(archiveFilename, FileMode.Open, FileAccess.Read)))
            {
                reader.Position = offset;
                return reader.ReadBytes(size);
            }
        }

        // [Fork] copies keep the game's date, so any other date or size means a removed mod changed it
        private void CopyInitFsIfChanged(string source, string dest)
        {
            FileInfo baseFi = new FileInfo(source);
            FileInfo modFi = new FileInfo(dest);
            if (baseFi.Exists && (!modFi.Exists || baseFi.LastWriteTimeUtc != modFi.LastWriteTimeUtc || baseFi.Length != modFi.Length))
            {
                // a copy of a write protected file is write protected too
                if (modFi.Exists)
                    modFi.IsReadOnly = false;
                File.Copy(baseFi.FullName, modFi.FullName, true);
            }
        }

        // DAI and NFS dont require bcrypt
        public static bool UsesCryptBase => !ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition,
            ProfileVersion.Battlefield4,
            ProfileVersion.NeedForSpeed,
            ProfileVersion.NeedForSpeedRivals);

        // [Fork] antivirus sometimes deletes it, and then the game rejects the mods without saying why
        public static bool CryptBaseMissing(string gamePath)
        {
            return UsesCryptBase && !File.Exists("ThirdParty/CryptBase.dll") && !File.Exists(gamePath + "CryptBase.dll");
        }

        private void CopyFileIfRequired(string source, string dest, bool checkLength = true)
        {
            FileInfo baseFi = new FileInfo(source);
            FileInfo modFi = new FileInfo(dest);
            // copy file if base file exists and recently modified. if checkLength, also check if different file size
            if (baseFi.Exists && (baseFi.LastWriteTimeUtc > modFi.LastWriteTimeUtc || (checkLength && (baseFi.Length != modFi.Length))))
            {
                File.Copy(baseFi.FullName, modFi.FullName, true);
            }
        }
    }
}
