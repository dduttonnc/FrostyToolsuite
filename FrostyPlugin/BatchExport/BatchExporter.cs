using Frosty.Controls;
using Frosty.Core.Viewport;
using Frosty.Core.Windows;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;

namespace Frosty.Core
{
    // [Fork] what a batch export writes and where
    public class BatchExportJob
    {
        public string Title { get; set; } = "";
        public List<EbxAssetEntry> Meshes { get; set; } = new List<EbxAssetEntry>();
        public List<EbxAssetEntry> Textures { get; set; } = new List<EbxAssetEntry>();
        public List<EbxAssetEntry> Sounds { get; set; } = new List<EbxAssetEntry>();
        public List<EbxAssetEntry> Ebx { get; set; } = new List<EbxAssetEntry>();
        public string Root { get; set; } = "";
        public bool KeepStructure { get; set; } = true;
        public bool SkipExisting { get; set; } = true;
        public int Threads { get; set; } = 1;
        public bool SlowStorage { get; set; } = true;
        public BatchExportSettings Settings { get; set; } = new BatchExportSettings();
    }

    // [Fork] runs a batch export on one background thread, with Cancel, a log file and a summary
    public static class BatchExporter
    {
        public const long LowDiskFloor = 1L << 30;
        private const long DiskCheckBytes = 128L << 20;
        private const long CleanUpBytes = 2L << 30;
        public const int MaxPath = 259;
        private const int LongestSuffix = 8;
        private const int MaxLoggedFailures = 50;
        private const string LanguageMark = "LanguageFormat_";

        private static readonly HashSet<string> s_meshTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SkinnedMeshAsset", "RigidMeshAsset", "CompositeMeshAsset" };

        public static bool IsMesh(AssetEntry entry) => entry != null && s_meshTypes.Contains(entry.Type ?? "");
        public static bool IsTexture(AssetEntry entry) => entry != null && string.Equals(entry.Type, "TextureAsset", StringComparison.OrdinalIgnoreCase);

        private static readonly HashSet<string> s_soundTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SoundWaveAsset", "NewWaveAsset", "LocalizedWaveAsset" };

        public static bool IsSound(AssetEntry entry) => entry != null && s_soundTypes.Contains(entry.Type ?? "");

        public static BatchExportKind KindOf(AssetEntry entry)
        {
            return IsMesh(entry) ? BatchExportKind.Mesh : IsTexture(entry) ? BatchExportKind.Texture : IsSound(entry) ? BatchExportKind.Sound : BatchExportKind.Ebx;
        }

        // how Veilguard's voice sounds end, some of them followed by _stereo
        private static readonly Dictionary<string, string> s_voiceEndings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [".vo.en"] = "English", [".vo.fr"] = "French", [".vo.de"] = "German" };

        // "English" for name.LanguageFormat_English.VoiceOver or name.vo.en, null when the name has no language
        public static string LanguageOf(AssetEntry entry)
        {
            string name = entry.Filename;
            int start = name.IndexOf(LanguageMark, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                string plain = name.EndsWith("_stereo", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 7) : name;
                return plain.Length > 6 && s_voiceEndings.TryGetValue(plain.Substring(plain.Length - 6), out string language) ? language : null;
            }

            start += LanguageMark.Length;
            int end = name.IndexOf('.', start);
            return end < 0 ? name.Substring(start) : name.Substring(start, end - start);
        }

        // [Fork] the Editor's Language option, or English when its voices aren't installed (it's the text language too)
        public static string CurrentVoiceLanguage()
        {
            string language = Config.Get("Language", "English", ConfigScope.Game);
            if (language.Equals("English", StringComparison.OrdinalIgnoreCase))
                return "English";

            // the game lists the voices of languages that aren't installed, and has the audio of a few of them
            List<EbxAssetEntry> voices = App.AssetManager.EnumerateEbx().Where(e => IsSound(e) && string.Equals(LanguageOf(e), language, StringComparison.OrdinalIgnoreCase)).ToList();
            int step = Math.Max(1, voices.Count / 20);
            List<EbxAssetEntry> sample = voices.Where((e, i) => i % step == 0).ToList();
            return sample.Count(HasAudio) * 2 > sample.Count ? language : "English";
        }

        private static bool HasAudio(EbxAssetEntry sound)
        {
            try
            {
                dynamic soundWave = App.AssetManager.GetEbx(sound).RootObject;
                return soundWave.Chunks.Count > 0 && App.AssetManager.GetChunkEntry(soundWave.Chunks[0].ChunkId) != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool IsAvailable => ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition, ProfileVersion.DragonAgeTheVeilguard);

        // Veilguard's EBX hasn't been tried yet
        public static bool HasEbx => ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition);

        // the textures a mesh uses are listed in the game's variation data, in Veilguard in the mesh's own materials
        public static bool TexturesFromVariations => !ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard);

        public static bool CanExport(AssetEntry entry) => entry != null && (HasEbx || IsMesh(entry) || IsTexture(entry) || IsSound(entry));

        // loads the variation data the mesh to texture links come from; needs a task window the first time
        public static void EnsureVariationsLoaded(Window owner = null)
        {
            if (!TexturesFromVariations)
                return;
            if (MeshVariationDb.IsLoaded)
            {
                // the project can have changed some since, finding out takes a moment
                MeshVariationDb.FollowProject(true);
                return;
            }

            FrostyTaskCallback load = task =>
            {
                MeshVariationDb.LoadVariations(task);
                MeshVariationDb.LoadModifiedVariations();
            };
            if (owner != null && owner.IsLoaded)
                FrostyTaskWindow.Show(owner, "Loading Variations", "", load);
            else
                FrostyTaskWindow.Show("Loading Variations", "", load);
        }

        // every texture the mesh's variations list, all variations included
        public static List<EbxAssetEntry> TexturesUsedBy(EbxAssetEntry mesh, bool includePatterns)
        {
            return TexturesUsedBy(mesh, includePatterns, null);
        }

        // nonPattern also gets the textures used in at least one slot that isn't a Pattern slot
        public static List<EbxAssetEntry> TexturesUsedBy(EbxAssetEntry mesh, bool includePatterns, HashSet<EbxAssetEntry> nonPattern)
        {
            if (!TexturesFromVariations)
                return TexturesInMaterials(mesh, nonPattern);

            List<EbxAssetEntry> result = new List<EbxAssetEntry>();
            MeshVariationDbEntry mvEntry = MeshVariationDb.GetVariations(mesh.Guid);
            if (mvEntry == null)
                return result;

            HashSet<Guid> seen = new HashSet<Guid>();
            foreach (MeshVariation variation in mvEntry.Variations.Values)
            {
                foreach (MeshVariationMaterial material in variation.Materials)
                {
                    if (!(material.TextureParameters is System.Collections.IEnumerable parameters))
                        continue;

                    foreach (dynamic param in parameters)
                    {
                        string slot = param.ParameterName?.ToString() ?? "";
                        bool pattern = slot.StartsWith("Pattern", StringComparison.OrdinalIgnoreCase);
                        if (!includePatterns && pattern)
                            continue;

                        PointerRef value = param.Value;
                        if (value.Type != PointerRefType.External || value.External.FileGuid == Guid.Empty)
                            continue;

                        EbxAssetEntry texture = App.AssetManager.GetEbxEntry(value.External.FileGuid);
                        if (!IsTexture(texture))
                            continue;
                        if (!pattern)
                            nonPattern?.Add(texture);
                        if (seen.Add(value.External.FileGuid))
                            result.Add(texture);
                    }
                }
            }
            return result;
        }

        private class MaterialTextures
        {
            public readonly HashSet<EbxAssetEntry> Textures = new HashSet<EbxAssetEntry>();
            public readonly HashSet<EbxAssetEntry> ReadFrom = new HashSet<EbxAssetEntry>();
        }

        // a whole game takes a while to read, so what the project didn't change is read once
        private static readonly ConcurrentDictionary<EbxAssetEntry, MaterialTextures> s_materialTextures = new ConcurrentDictionary<EbxAssetEntry, MaterialTextures>();

        private static List<EbxAssetEntry> TexturesInMaterials(EbxAssetEntry mesh, HashSet<EbxAssetEntry> nonPattern)
        {
            if (!s_materialTextures.TryGetValue(mesh, out MaterialTextures found) || found.ReadFrom.Any(e => e.HasModifiedData))
            {
                found = ReadMaterialTextures(mesh);
                if (!found.ReadFrom.Any(e => e.HasModifiedData))
                    s_materialTextures[mesh] = found;
            }
            nonPattern?.UnionWith(found.Textures);
            return found.Textures.ToList();
        }

        private static MaterialTextures ReadMaterialTextures(EbxAssetEntry mesh)
        {
            MaterialTextures found = new MaterialTextures();
            found.ReadFrom.Add(mesh);
            dynamic meshAsset = App.AssetManager.GetEbx(mesh).RootObject;
            foreach (PointerRef materialRef in meshAsset.Materials)
            {
                dynamic material = materialRef.Internal;
                if (material == null)
                    continue;

                if (((object)material).GetType().GetProperty("DisplacementMap")?.GetValue((object)material) is PointerRef map && map.Type == PointerRefType.External)
                {
                    EbxAssetEntry displacement = App.AssetManager.GetEbxEntry(map.External.FileGuid);
                    if (IsTexture(displacement))
                        found.Textures.Add(displacement);
                }

                // a material can sit on a shader preset with textures of its own, and only names the ones it changes
                HashSet<string> slots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<EbxAssetEntry> presets = new HashSet<EbxAssetEntry>();
                dynamic shader = material.Shader;
                while (shader != null)
                {
                    foreach (dynamic param in shader.TextureParameters)
                    {
                        PointerRef value = param.Value;
                        EbxAssetEntry texture = value.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(value.External.FileGuid) : null;
                        if (slots.Add((string)param.ParameterName) && IsTexture(texture))
                            found.Textures.Add(texture);
                    }

                    PointerRef presetRef = shader.Shader;
                    EbxAssetEntry preset = presetRef.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(presetRef.External.FileGuid) : null;
                    shader = null;
                    if (preset != null && TypeLibrary.IsSubClassOf(preset.Type, "SurfaceShaderPreset") && presets.Add(preset))
                    {
                        shader = ((dynamic)App.AssetManager.GetEbx(preset).RootObject).ShaderPreset;
                        found.ReadFrom.Add(preset);
                    }
                }
            }
            return found;
        }

        public static string BasePath(string root, EbxAssetEntry entry, bool keepStructure, string flatName = null)
        {
            string name = SafeName(flatName ?? entry.Filename);
            if (!keepStructure)
                return Path.Combine(root, name);

            string folder = string.Join("\\", entry.Path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Select(SafeName));
            return Path.Combine(root, folder, name);
        }

        private static string SafeName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(name.Length);
            foreach (char c in name)
                sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
            string safe = sb.ToString().TrimEnd('.', ' ');
            // Windows won't make a file or folder called con, aux, com1 and so on, whatever comes after the dot
            int dot = safe.IndexOf('.');
            string stem = dot < 0 ? safe : safe.Substring(0, dot);
            return s_reservedNames.Contains(stem) ? "_" + safe : safe;
        }

        private static readonly HashSet<string> s_reservedNames = new HashSet<string>(new[] { "con", "prn", "aux", "nul" }
            .Concat(Enumerable.Range(1, 9).SelectMany(i => new[] { "com" + i, "lpt" + i })), StringComparer.OrdinalIgnoreCase);

        // one file per track; the numbers match the tracks in the sound editor
        public static string TrackPath(string basePath, int track, int trackCount)
        {
            return trackCount == 1 ? basePath + ".wav" : basePath + " track " + track.ToString(new string('0', Math.Max(2, trackCount.ToString().Length))) + ".wav";
        }

        // with the folder structure off, a taken name gets a number; sorted first so a rerun gives the same names
        private static Dictionary<EbxAssetEntry, string> FlatNames(IEnumerable<EbxAssetEntry> entries)
        {
            Dictionary<EbxAssetEntry, string> names = new Dictionary<EbxAssetEntry, string>();
            HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> next = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (EbxAssetEntry entry in entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
            {
                string safe = SafeName(entry.Filename);
                string name = safe;
                if (!next.TryGetValue(safe, out int i))
                    i = 2;
                for (; !taken.Add(name); i++)
                    name = safe + " (" + i + ")";
                next[safe] = i;
                names[entry] = name;
            }
            return names;
        }

        // not for sounds, whose files depend on how many tracks they have
        public static IEnumerable<string> PossibleFiles(string basePath, BatchExportKind kind, BatchExportSettings settings)
        {
            switch (kind)
            {
                case BatchExportKind.Mesh:
                    yield return basePath + "." + settings.MeshFormat;
                    yield break;
                case BatchExportKind.Ebx:
                    yield return basePath + "." + settings.EbxFormat;
                    yield break;
                case BatchExportKind.Sound:
                    yield break;
            }

            string ext = "." + settings.TextureFormat;
            yield return basePath + ext;
            yield return basePath + "_px" + ext;
            yield return basePath + "_nz" + ext;
            yield return basePath + "_000" + ext;
            if (settings.AlphaTexturesAsTga && settings.TextureFormat != "tga" && settings.TextureFormat != "dds")
                yield return basePath + ".tga";
        }

        private class Item
        {
            public EbxAssetEntry Entry;
            public BatchExportKind Kind;
            public bool IsMesh => Kind == BatchExportKind.Mesh;
            public string FlatName;
            // the sound and EBX files handed over for writing, for the cleanup after a failure
            public readonly List<string> Written = new List<string>();
            public BatchExportItemResult Result;
            public DateTime Started;
            public volatile string WriteError;
        }

        public static void Run(BatchExportJob job)
        {
            List<Item> items = new List<Item>();
            AddItems(items, job.Textures, BatchExportKind.Texture, job.KeepStructure);
            AddItems(items, job.Sounds, BatchExportKind.Sound, job.KeepStructure);
            AddItems(items, job.Ebx, BatchExportKind.Ebx, job.KeepStructure);
            AddItems(items, job.Meshes, BatchExportKind.Mesh, job.KeepStructure);
            job.Settings.SkipExisting = job.SkipExisting;

            Directory.CreateDirectory(job.Root);

            Stopwatch watch = Stopwatch.StartNew();
            RunState state = new RunState { Job = job, Items = items };
            state.Others = new ConcurrentQueue<Item>(items.Where(i => !i.IsMesh));
            state.Meshes = new ConcurrentQueue<Item>(items.Where(i => i.IsMesh));
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(job.Root));
                if (!root.StartsWith("\\\\"))
                    state.Drive = new DriveInfo(root);
            }
            catch (ArgumentException)
            {
            }

            int threads = job.SlowStorage ? 1 : Math.Max(1, job.Threads);
            App.Logger.Log("Batch export: {0} to {1}, {2}", CountsText(job.Meshes.Count, job.Textures.Count, job.Sounds.Count, job.Ebx.Count), job.Root, ThreadsText(job, threads));

            state.MeshSlots = new SemaphoreSlim(MeshesAtOnce(job, threads));
            state.Watch = Stopwatch.StartNew();
            BatchExportTiming.Reset();

            bool ended = false;
            FrostyTaskWindow.Show("Batch Export", "", task =>
            {
                state.Task = task;
                Thread writer = new Thread(() => state.Writes.WriteAll(state)) { IsBackground = true, Name = "Batch Export Writer" };
                writer.Start();

                // single texture export runs on the STA UI thread, so the texture converter gets the same here
                List<Thread> workers = new List<Thread>();
                for (int i = 0; i < threads; i++)
                {
                    Thread worker = new Thread(() => ConvertItems(state)) { IsBackground = true, Name = "Batch Export " + (i + 1), Priority = job.SlowStorage ? ThreadPriority.Normal : WorkerPool.Priority };
                    worker.SetApartmentState(ApartmentState.STA);
                    workers.Add(worker);
                    worker.Start();
                }
                foreach (Thread worker in workers)
                    worker.Join();

                task.Update("Finishing the last files", 100.0);
                state.Writes.Complete();
                writer.Join();
                state.WritesDone = state.Watch.Elapsed;

                // a file the writer couldn't save fails its asset; cleanup runs again here because the writer may have saved files after a failed asset was cleaned
                foreach (Item item in items.Where(i => i.WriteError != null))
                    item.Result = BatchExportItemResult.Failed(item.WriteError);
                foreach (Item item in items.Where(i => i.Result?.Status == BatchExportStatus.Failed && i.Started != DateTime.MinValue))
                    RemovePartialFiles(BasePath(job.Root, item.Entry, job.KeepStructure, item.FlatName), item, job.Settings);
                // .NET keeps what the last files needed for as long as the Editor sits idle
                CleanUp();
                task.Update("Writing the log", 100.0);
                ended = true;
            }, showCancelButton: true, cancelCallback: task => state.Cancel = true);

            // [Fork] the window was closed some other way: stop the threads still working
            if (!ended)
                state.Cancel = true;
            if (FrostyTaskWindow.LastTaskFailed && state.Error == null)
                state.Error = "the reason is in the error window and the Log window";
            watch.Stop();
            try
            {
                BatchExportTiming.RunEnd();
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Batch export: cleaning up after the run failed: {0}", e.Message);
            }
            Stop stop = state.Error != null ? Stop.Error : state.StoppedForDisk ? Stop.Disk : state.Cancel ? Stop.Cancelled : Stop.None;
            string phases = string.Join("", new[] { BatchExportKind.Texture, BatchExportKind.Sound, BatchExportKind.Ebx, BatchExportKind.Mesh }.Where(k => state.DoneTicks[(int)k] > 0)
                .Select(k => $"{s_kindNames[(int)k]} done by {FormatTime(TimeSpan.FromTicks(state.DoneTicks[(int)k]))}, ")) + $"last file written at {FormatTime(state.WritesDone)}";
            App.Logger.Log("Batch export timing: " + phases);
            if (job.Meshes.Count > 0)
                phases += "; mesh time summed over threads: " + BatchExportTiming.Summary();
            string logPath = WriteLog(job, items, watch.Elapsed, stop, state.Error, ThreadsText(job, threads) + "; " + phases);
            ShowSummary(job, items, watch.Elapsed, stop, state.Error, logPath);
        }

        private static readonly string[] s_kindNames = { "textures", "meshes", "sounds", "EBX" };

        // "3 meshes, 12 textures and 40 EBX files", kinds with nothing left out
        public static string CountsText(int meshes, int textures, int sounds, int ebx)
        {
            List<string> parts = new List<string>();
            if (meshes > 0)
                parts.Add($"{meshes} mesh{(meshes == 1 ? "" : "es")}");
            if (textures > 0)
                parts.Add($"{textures} texture{(textures == 1 ? "" : "s")}");
            if (sounds > 0)
                parts.Add($"{sounds} sound{(sounds == 1 ? "" : "s")}");
            if (ebx > 0)
                parts.Add($"{ebx} EBX file{(ebx == 1 ? "" : "s")}");
            if (parts.Count == 0)
                return "nothing";
            return parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }

        private static void AddItems(List<Item> items, List<EbxAssetEntry> entries, BatchExportKind kind, bool keepStructure)
        {
            if (entries.Count == 0)
                return;

            // sounds and EBX get their numbers from the whole game, so Skip can't take another asset's file from an earlier batch for this one's
            List<EbxAssetEntry> named = entries;
            if (kind == BatchExportKind.Ebx || kind == BatchExportKind.Sound)
                named = App.AssetManager.EnumerateEbx().Where(e => kind == BatchExportKind.Ebx || IsSound(e)).Union(entries).ToList();

            HashSet<EbxAssetEntry> wanted = new HashSet<EbxAssetEntry>(entries);
            Dictionary<EbxAssetEntry, string> names = keepStructure ? null : FlatNames(named);
            HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (EbxAssetEntry e in named.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
            {
                string name = names?[e];
                // two names in one folder can turn into the same file name once characters Windows doesn't allow are gone
                if (keepStructure && !taken.Add(BasePath("", e, true)))
                {
                    for (int i = 2; name == null || !taken.Add(BasePath("", e, true, name)); i++)
                        name = SafeName(e.Filename) + " (" + i + ")";
                }
                if (wanted.Contains(e))
                    items.Add(new Item { Entry = e, Kind = kind, FlatName = name });
            }
        }

        private static string ThreadsText(BatchExportJob job, int threads)
        {
            return job.SlowStorage ? "slow storage: one file at a time" : $"{threads} threads, up to {MeshesAtOnce(job, threads)} meshes at a time";
        }

        // [Fork] only one mesh at a time is inside the FBX library; the others read and decode theirs meanwhile
        private static int MeshesAtOnce(BatchExportJob job, int threads)
        {
            return job.SlowStorage ? 1 : Math.Min(4, threads);
        }

        private class RunState
        {
            public BatchExportJob Job;
            public List<Item> Items;
            public ConcurrentQueue<Item> Others;
            public ConcurrentQueue<Item> Meshes;
            public DriveInfo Drive;
            public FrostyTaskWindow Task;
            public readonly WriteQueue Writes = new WriteQueue();
            public SemaphoreSlim MeshSlots;
            public Stopwatch Watch;
            public readonly long[] DoneTicks = new long[4];
            public long NextUpdateTicks;
            public TimeSpan WritesDone;
            public readonly object DiskLock = new object();
            public int Started;
            public long BytesSinceDiskCheck;
            public volatile bool Cancel;
            public volatile bool StoppedForDisk;
            public volatile string Error;
        }

        // the FBX library writes its own files and isn't safe on several threads, so only a few meshes are worked on beside the rest
        private static void ConvertItems(RunState state)
        {
            try
            {
                while (!state.Cancel)
                {
                    // waits here while another thread shows the low disk box
                    lock (state.DiskLock)
                    {
                    }
                    if (state.Cancel)
                        break;

                    Item item = null;
                    bool holdsMeshLock = false;
                    try
                    {
                        if (!state.Meshes.IsEmpty && state.MeshSlots.Wait(0))
                        {
                            holdsMeshLock = true;
                            if (!state.Meshes.TryDequeue(out item))
                            {
                                state.MeshSlots.Release();
                                holdsMeshLock = false;
                            }
                        }

                        if (item == null && !state.Others.TryDequeue(out item))
                        {
                            if (state.Meshes.IsEmpty)
                                break;

                            state.MeshSlots.Wait();
                            holdsMeshLock = true;
                            if (!state.Meshes.TryDequeue(out item))
                                break;
                        }

                        // a stop while waiting for the mesh lock leaves the item as not reached
                        if (state.Cancel)
                            break;

                        int number = Interlocked.Increment(ref state.Started);
                        // EBX can go at thousands a second, more than the window needs to show
                        long updateAt = Interlocked.Read(ref state.NextUpdateTicks);
                        if (state.Watch.Elapsed.Ticks >= updateAt && Interlocked.CompareExchange(ref state.NextUpdateTicks, state.Watch.Elapsed.Ticks + TimeSpan.TicksPerMillisecond * 50, updateAt) == updateAt)
                            state.Task.Update($"{number} of {state.Items.Count}: {item.Entry.Filename}", (number - 1) / (double)state.Items.Count * 100.0);

                        if (state.Drive != null && number % 10 == 1 && !EnoughRoom(state))
                            break;

                        BatchExportSettings settings = state.Job.Settings.Copy();
                        Item current = item;
                        // slow storage writes inline so reads and writes don't interleave on one drive
                        settings.WriteFile = (path, data) =>
                        {
                            if (current.Kind == BatchExportKind.Sound || current.Kind == BatchExportKind.Ebx)
                                current.Written.Add(path);
                            Interlocked.Add(ref state.BytesSinceDiskCheck, data.Length);
                            if (state.Job.SlowStorage)
                                File.WriteAllBytes(path, data);
                            else
                                state.Writes.Add(current, path, data, state);
                        };
                        settings.ShouldStop = () => ShouldStop(state);
                        FreeFinishedFiles();
                        item.Result = ExportOne(item, state.Job, settings);
                        InterlockedMax(ref state.DoneTicks[(int)item.Kind], state.Watch.Elapsed.Ticks);
                    }
                    finally
                    {
                        if (holdsMeshLock)
                            state.MeshSlots.Release();
                    }
                }
            }
            catch (Exception e)
            {
                state.Error = e.Message;
                state.Cancel = true;
                App.Logger.LogError("Batch export stopped: {0}", e.Message);
            }
        }

        private static long s_heapAfterCleanUp;
        private static int s_cleaningUp;

        // [Fork] with many threads .NET lets gigabytes of written files pile up before it frees them
        private static void FreeFinishedFiles()
        {
            if (GC.GetTotalMemory(false) - Interlocked.Read(ref s_heapAfterCleanUp) < CleanUpBytes || Interlocked.CompareExchange(ref s_cleaningUp, 1, 0) != 0)
                return;
            CleanUp();
            Volatile.Write(ref s_cleaningUp, 0);
        }

        private static void CleanUp()
        {
            GC.Collect();
            Interlocked.Exchange(ref s_heapAfterCleanUp, GC.GetTotalMemory(false));
        }

        private static void InterlockedMax(ref long target, long value)
        {
            long seen = Interlocked.Read(ref target);
            while (value > seen)
            {
                long previous = Interlocked.CompareExchange(ref target, value, seen);
                if (previous == seen)
                    return;
                seen = previous;
            }
        }

        // one sound can be over a thousand files, so it asks between them
        private static bool ShouldStop(RunState state)
        {
            lock (state.DiskLock)
            {
            }
            if (state.Cancel)
                return true;
            if (state.Drive == null || Interlocked.Read(ref state.BytesSinceDiskCheck) < DiskCheckBytes)
                return false;
            Interlocked.Exchange(ref state.BytesSinceDiskCheck, 0);
            return !EnoughRoom(state);
        }

        private static bool EnoughRoom(RunState state)
        {
            lock (state.DiskLock)
            {
                if (state.StoppedForDisk)
                    return false;
                if (HasRoomToGoOn(state.Drive, state.Writes.PendingBytes))
                    return true;
                state.StoppedForDisk = true;
                state.Cancel = true;
                return false;
            }
        }

        // one thread writes every file but the FBX ones, so the drive sees a single stream; the queue is capped in MB so a slow drive holds the converters back
        private class WriteQueue
        {
            private const long Cap = 512L << 20;

            private readonly Queue<Tuple<Item, string, byte[]>> m_queue = new Queue<Tuple<Item, string, byte[]>>();
            private long m_bytes;
            private bool m_done;

            public long PendingBytes()
            {
                lock (m_queue)
                    return m_bytes;
            }

            public void Add(Item item, string path, byte[] data, RunState state)
            {
                lock (m_queue)
                {
                    while (m_bytes > 0 && m_bytes + data.Length > Cap && !m_done)
                        Monitor.Wait(m_queue);

                    m_queue.Enqueue(Tuple.Create(item, path, data));
                    m_bytes += data.Length;
                    Monitor.PulseAll(m_queue);
                }
            }

            public void Complete()
            {
                lock (m_queue)
                {
                    m_done = true;
                    Monitor.PulseAll(m_queue);
                }
            }

            public void WriteAll(RunState state)
            {
                Stopwatch sinceUpdate = Stopwatch.StartNew();
                while (true)
                {
                    Tuple<Item, string, byte[]> next;
                    int left = 0;
                    lock (m_queue)
                    {
                        while (m_queue.Count == 0 && !m_done)
                            Monitor.Wait(m_queue);
                        if (m_queue.Count == 0)
                            return;
                        next = m_queue.Peek();
                        if (m_done)
                            left = m_queue.Count;
                    }
                    if (left > 0 && sinceUpdate.ElapsedMilliseconds > 100)
                    {
                        state.Task.Update($"Finishing the last files ({left} left)", 100.0);
                        sinceUpdate.Restart();
                    }

                    if (next.Item1.WriteError == null)
                    {
                        try
                        {
                            File.WriteAllBytes(next.Item2, next.Item3);
                        }
                        catch (Exception e)
                        {
                            next.Item1.WriteError = e.Message;
                        }
                    }

                    lock (m_queue)
                    {
                        m_queue.Dequeue();
                        m_bytes -= next.Item3.Length;
                        Monitor.PulseAll(m_queue);
                    }
                }
            }
        }

        private static BatchExportItemResult ExportOne(Item item, BatchExportJob job, BatchExportSettings settings)
        {
            DateTime started = DateTime.MinValue;
            string basePath = null;
            try
            {
                basePath = BasePath(job.Root, item.Entry, job.KeepStructure, item.FlatName);
                // a sound checks the names of its tracks itself
                int longest = basePath.Length + (item.Kind == BatchExportKind.Sound ? 4 : item.Kind == BatchExportKind.Ebx ? settings.EbxFormat.Length + 1 : LongestSuffix);
                if (longest > MaxPath)
                    return BatchExportItemResult.Failed($"path too long for Windows ({longest} of {MaxPath} characters); pick a shorter export folder or turn Keep folder structure off");

                if (job.SkipExisting)
                {
                    string existing = PossibleFiles(basePath, item.Kind, job.Settings).FirstOrDefault(IsFinishedFile);
                    if (existing != null)
                        return BatchExportItemResult.Skipped("already there: " + existing);
                }

                started = DateTime.UtcNow.AddSeconds(-2);
                item.Started = started;

                Directory.CreateDirectory(Path.GetDirectoryName(basePath));

                AssetDefinition definition = App.PluginManager.GetAssetDefinition(item.Entry.Type);
                if (definition == null && item.Kind == BatchExportKind.Ebx)
                    definition = new AssetDefinition();
                if (definition == null)
                    return BatchExportItemResult.NotSupported();

                BatchExportItemResult result = item.Kind == BatchExportKind.Ebx
                    ? definition.BatchExportEbx(item.Entry, basePath, settings)
                    : definition.BatchExport(item.Entry, basePath, settings);
                if (result.Status == BatchExportStatus.Failed)
                    RemovePartialFiles(basePath, item, job.Settings);
                return result;
            }
            catch (Exception e)
            {
                if (started != DateTime.MinValue)
                    RemovePartialFiles(basePath, item, job.Settings);
                return BatchExportItemResult.Failed(e.Message);
            }
        }

        // an empty file is what a failed conversion leaves, so it doesn't count as done
        public static bool IsFinishedFile(string path)
        {
            FileInfo info = new FileInfo(path);
            return info.Exists && info.Length > 0;
        }

        // files this item wrote before it failed, so Skip retries it next time; a texture the converter can't read falls back to DDS
        private static void RemovePartialFiles(string basePath, Item item, BatchExportSettings settings)
        {
            IEnumerable<string> paths = item.Kind == BatchExportKind.Sound || item.Kind == BatchExportKind.Ebx ? item.Written : PossibleFiles(basePath, item.Kind, settings);
            if (item.Kind == BatchExportKind.Texture && settings.TextureFormat != "dds")
                paths = paths.Concat(new[] { basePath + ".dds" });
            foreach (string path in paths)
            {
                try
                {
                    if (File.Exists(path) && File.GetLastWriteTimeUtc(path) >= item.Started)
                        File.Delete(path);
                }
                catch (Exception)
                {
                }
            }
        }

        // pauses when the drive runs low; false means stop
        private static bool HasRoomToGoOn(DriveInfo drive, Func<long> pendingBytes)
        {
            long free;
            try
            {
                free = drive.AvailableFreeSpace - pendingBytes();
            }
            catch (Exception)
            {
                return true;
            }

            while (free < LowDiskFloor)
            {
                MessageBoxResult answer = Application.Current.Dispatcher.Invoke(() => FrostyMessageBox.Show(
                    $"Drive {drive.Name} has only {FormatSize(Math.Max(0, free))} free, so the export is paused.\r\n\r\nFree some space and press OK to go on, or Cancel to stop here. Files already exported stay where they are.",
                    "Batch Export", MessageBoxButton.OKCancel));
                if (answer != MessageBoxResult.OK)
                    return false;

                try
                {
                    free = drive.AvailableFreeSpace - pendingBytes();
                }
                catch (Exception)
                {
                    return true;
                }
            }
            return true;
        }

        public static string FormatSize(long bytes)
        {
            if (bytes >= 1L << 30)
                return (bytes / (double)(1L << 30)).ToString("0.0") + " GB";
            if (bytes >= 1L << 20)
                return (bytes / (double)(1L << 20)).ToString("0") + " MB";
            return Math.Max(1, bytes / 1024) + " KB";
        }

        private static string FormatTime(TimeSpan time)
        {
            if (time.TotalHours >= 1)
                return $"{(int)time.TotalHours} h {time.Minutes} min";
            if (time.TotalMinutes >= 1)
                return $"{time.Minutes} min {time.Seconds} s";
            return $"{Math.Max(1, (int)Math.Round(time.TotalSeconds))} s";
        }

        private static string WriteLog(BatchExportJob job, List<Item> items, TimeSpan time, Stop stop, string error, string threads)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Frosty Editor batch export, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine(job.Title);
            sb.AppendLine("Export folder: " + job.Root);
            sb.AppendLine($"Meshes as {job.Settings.MeshFormat.ToUpper()} ({job.Settings.FbxVersion}, {job.Settings.Scale}, flatten hierarchy {OnOff(job.Settings.FlattenHierarchy)}, single LOD {OnOff(job.Settings.ExportSingleLod)}, faster mesh export {OnOff(job.Settings.FasterMeshes)}), textures as {job.Settings.TextureFormat.ToUpper()}, textures that use alpha as TGA {OnOff(job.Settings.AlphaTexturesAsTga)}");
            if (job.Sounds.Count > 0)
                sb.AppendLine($"Sounds as WAV, one file per track, voices in {job.Settings.VoiceLanguage ?? "every language picked"}");
            if (job.Ebx.Count > 0)
                sb.AppendLine($"EBX as {job.Settings.EbxFormat.ToUpper()}");
            sb.AppendLine($"Keep folder structure {OnOff(job.KeepStructure)}, existing files {(job.SkipExisting ? "skipped" : "overwritten")}, {threads}");
            sb.AppendLine();
            sb.AppendLine(SummaryLine(items, time, stop, error));

            AppendSection(sb, items, BatchExportStatus.Failed, "Failed");
            AppendSection(sb, items, BatchExportStatus.NotSupported, "Not exported (no batch export for this kind)");
            AppendSection(sb, items, BatchExportStatus.Skipped, "Skipped");
            List<Item> shapeOnly = items.Where(i => i.Result != null && i.Result.ShapeOnly).ToList();
            AppendSection(sb, shapeOnly, BatchExportStatus.Exported, "Exported as shape only, no skeleton or weights");
            List<Item> otherBones = items.Where(i => i.Result != null && i.Result.OtherBones).ToList();
            AppendSection(sb, otherBones, BatchExportStatus.Exported, "Exported, but the skeleton may be the wrong one");
            AppendSection(sb, items.Except(shapeOnly).Except(otherBones).ToList(), BatchExportStatus.Exported, "Exported");

            List<Item> notReached = items.Where(i => i.Result == null).ToList();
            if (notReached.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"Not reached before the export stopped ({notReached.Count})");
                foreach (Item item in notReached)
                    sb.AppendLine("  " + LogName(item));
            }

            string logPath = Path.Combine(job.Root, "_batch export " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".txt");
            try
            {
                File.WriteAllText(logPath, sb.ToString());
            }
            catch (Exception e)
            {
                App.Logger.LogError("Couldn't write the batch export log: {0}", e.Message);
                logPath = null;
            }

            List<Item> failed = items.Where(i => i.Result != null && i.Result.Status == BatchExportStatus.Failed).ToList();
            foreach (Item item in failed.Take(MaxLoggedFailures))
                App.Logger.LogWarning("Batch export failed for {0}: {1}", LogName(item), item.Result.Message);
            if (failed.Count > MaxLoggedFailures)
                App.Logger.LogWarning("Batch export: {0} more failed. They're listed in {1}", failed.Count - MaxLoggedFailures, logPath != null ? Path.GetFileName(logPath) : "the export log");

            int fallbacks = items.Count(i => i.Result != null && i.Result.Status == BatchExportStatus.Exported && i.Result.SavedAsFallback);
            if (fallbacks > 0)
                App.Logger.LogWarning("Batch export: {0} texture(s) couldn't be converted to {1} and were saved as DDS instead. They're listed in {2}", fallbacks, job.Settings.TextureFormat.ToUpper(), logPath != null ? Path.GetFileName(logPath) : "the export log");
            if (otherBones.Count > 0)
                App.Logger.LogWarning("Batch export: {0} mesh(es) may have the wrong skeleton. They're listed in {1}", otherBones.Count, logPath != null ? Path.GetFileName(logPath) : "the export log");
            if (shapeOnly.Count > 0)
                App.Logger.Log("Batch export: {0} skinned mesh(es) went out as shape only, without a skeleton or weights. They're listed in {1}", shapeOnly.Count, logPath != null ? Path.GetFileName(logPath) : "the export log");

            return logPath;
        }

        private static void AppendSection(StringBuilder sb, List<Item> items, BatchExportStatus status, string title)
        {
            List<Item> matching = items.Where(i => i.Result != null && i.Result.Status == status).ToList();
            if (matching.Count == 0)
                return;

            sb.AppendLine();
            sb.AppendLine($"{title} ({matching.Count})");
            foreach (Item item in matching)
            {
                string line = "  " + LogName(item);
                if (item.FlatName != null && item.FlatName != item.Entry.Filename)
                    line += " -> " + item.FlatName;
                if (item.Result.Message != "")
                    line += ": " + item.Result.Message;
                sb.AppendLine(line);
            }
        }

        // an asset can be in the log twice, once as its own kind and once as EBX
        private static string LogName(Item item) => item.Kind == BatchExportKind.Ebx ? item.Entry.Name + " (EBX)" : item.Entry.Name;

        private static string OnOff(bool value) => value ? "on" : "off";

        private static int Count(List<Item> items, BatchExportStatus status) => items.Count(i => i.Result != null && i.Result.Status == status);

        private enum Stop
        {
            None,
            Cancelled,
            Disk,
            Error
        }

        private static string SummaryLine(List<Item> items, TimeSpan time, Stop stop, string error)
        {
            int failed = Count(items, BatchExportStatus.Failed) + Count(items, BatchExportStatus.NotSupported);
            string line = $"Exported {Count(items, BatchExportStatus.Exported)}, skipped {Count(items, BatchExportStatus.Skipped)}, failed {failed}, in {FormatTime(time)}.";
            switch (stop)
            {
                case Stop.Disk: line += " Stopped because the drive ran low on space."; break;
                case Stop.Cancelled: line += " Cancelled before the end."; break;
                case Stop.Error: line += " Stopped by an error: " + error; break;
            }
            return line;
        }

        private static void ShowSummary(BatchExportJob job, List<Item> items, TimeSpan time, Stop stop, string error, string logPath)
        {
            string summary = SummaryLine(items, time, stop, error);
            App.Logger.Log("Batch export: " + summary);

            string text = summary;
            if (logPath != null)
            {
                bool leftOut = items.Any(i => i.Result != null && i.Result.Status != BatchExportStatus.Exported);
                text += (leftOut ? "\r\n\r\nThe list of what was skipped or failed, and why," : "\r\n\r\nThe full list") + " is in the log file in the export folder:\r\n" + Path.GetFileName(logPath);
            }
            text += "\r\n\r\nOpen the export folder?";

            if (FrostyMessageBox.Show(text, "Batch Export", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                try
                {
                    Process.Start("explorer.exe", job.Root.EndsWith("\\") ? job.Root : "\"" + job.Root + "\"");
                }
                catch (Exception e)
                {
                    App.Logger.LogError("Couldn't open the export folder: {0}", e.Message);
                }
            }
        }
    }
}
