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
    // [DAI fix] what a batch export writes and where
    public class BatchExportJob
    {
        public string Title { get; set; } = "";
        public List<EbxAssetEntry> Meshes { get; set; } = new List<EbxAssetEntry>();
        public List<EbxAssetEntry> Textures { get; set; } = new List<EbxAssetEntry>();
        public string Root { get; set; } = "";
        public bool KeepStructure { get; set; } = true;
        public bool SkipExisting { get; set; } = true;
        public int Threads { get; set; } = 1;
        public bool SlowStorage { get; set; } = true;
        public BatchExportSettings Settings { get; set; } = new BatchExportSettings();
    }

    // [DAI fix] runs a batch export on one background thread, with Cancel, a log file and a summary
    public static class BatchExporter
    {
        public const long LowDiskFloor = 1L << 30;
        private const int MaxPath = 259;
        private const int LongestSuffix = 8;

        private static readonly HashSet<string> s_meshTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SkinnedMeshAsset", "RigidMeshAsset", "CompositeMeshAsset" };

        public static bool IsMesh(AssetEntry entry) => entry != null && s_meshTypes.Contains(entry.Type ?? "");
        public static bool IsTexture(AssetEntry entry) => entry != null && string.Equals(entry.Type, "TextureAsset", StringComparison.OrdinalIgnoreCase);

        public static bool IsAvailable => FrostySdk.ProfilesLibrary.IsLoaded(FrostySdk.ProfileVersion.DragonAgeInquisition);

        // loads the variation data the mesh to texture links come from; needs a task window the first time
        public static void EnsureVariationsLoaded(Window owner = null)
        {
            if (MeshVariationDb.IsLoaded)
                return;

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
            return sb.ToString().TrimEnd('.', ' ');
        }

        // with the folder structure off, a taken name gets a number; sorted first so a rerun gives the same names
        private static Dictionary<EbxAssetEntry, string> FlatNames(IEnumerable<EbxAssetEntry> entries)
        {
            Dictionary<EbxAssetEntry, string> names = new Dictionary<EbxAssetEntry, string>();
            HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (EbxAssetEntry entry in entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
            {
                string safe = SafeName(entry.Filename);
                string name = safe;
                for (int i = 2; !taken.Add(name); i++)
                    name = safe + " (" + i + ")";
                names[entry] = name;
            }
            return names;
        }

        public static IEnumerable<string> PossibleFiles(string basePath, bool isMesh, BatchExportSettings settings)
        {
            if (isMesh)
            {
                yield return basePath + "." + settings.MeshFormat;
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
            public bool IsMesh;
            public string FlatName;
            public BatchExportItemResult Result;
            public DateTime Started;
            public volatile string WriteError;
        }

        public static void Run(BatchExportJob job)
        {
            List<Item> items = new List<Item>();
            foreach (EbxAssetEntry e in job.Textures.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
                items.Add(new Item { Entry = e, IsMesh = false });
            foreach (EbxAssetEntry e in job.Meshes.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
                items.Add(new Item { Entry = e, IsMesh = true });

            if (!job.KeepStructure)
            {
                Dictionary<EbxAssetEntry, string> textureNames = FlatNames(job.Textures);
                Dictionary<EbxAssetEntry, string> meshNames = FlatNames(job.Meshes);
                foreach (Item item in items)
                    item.FlatName = item.IsMesh ? meshNames[item.Entry] : textureNames[item.Entry];
            }

            Directory.CreateDirectory(job.Root);

            Stopwatch watch = Stopwatch.StartNew();
            RunState state = new RunState { Job = job, Items = items };
            state.Textures = new ConcurrentQueue<Item>(items.Where(i => !i.IsMesh));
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
            App.Logger.Log("Batch export: {0} meshes and {1} textures to {2}, {3}", job.Meshes.Count, job.Textures.Count, job.Root, ThreadsText(job, threads));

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
                    RemovePartialFiles(BasePath(job.Root, item.Entry, job.KeepStructure, item.FlatName), item.IsMesh, job.Settings, item.Started);
                task.Update("Writing the log", 100.0);
                ended = true;
            }, showCancelButton: true, cancelCallback: task => state.Cancel = true);

            // [DAI fix] the window was closed some other way: stop the threads still working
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
            string phases = $"textures converted by {FormatTime(TimeSpan.FromTicks(state.TexturesDoneTicks))}, meshes by {FormatTime(TimeSpan.FromTicks(state.MeshesDoneTicks))}, last file written at {FormatTime(state.WritesDone)}";
            App.Logger.Log("Batch export timing: " + phases);
            if (job.Meshes.Count > 0)
                phases += "; mesh time summed over threads: " + BatchExportTiming.Summary();
            string logPath = WriteLog(job, items, watch.Elapsed, stop, state.Error, ThreadsText(job, threads) + "; " + phases);
            ShowSummary(job, items, watch.Elapsed, stop, state.Error, logPath);
        }

        private static string ThreadsText(BatchExportJob job, int threads)
        {
            return job.SlowStorage ? "slow storage: one file at a time" : $"{threads} threads, up to {MeshesAtOnce(job, threads)} meshes at a time";
        }

        // [DAI fix] only one mesh at a time is inside the FBX library; the others read and decode theirs meanwhile
        private static int MeshesAtOnce(BatchExportJob job, int threads)
        {
            return job.SlowStorage ? 1 : Math.Min(4, threads);
        }

        private class RunState
        {
            public BatchExportJob Job;
            public List<Item> Items;
            public ConcurrentQueue<Item> Textures;
            public ConcurrentQueue<Item> Meshes;
            public DriveInfo Drive;
            public FrostyTaskWindow Task;
            public readonly WriteQueue Writes = new WriteQueue();
            public SemaphoreSlim MeshSlots;
            public Stopwatch Watch;
            public long TexturesDoneTicks;
            public long MeshesDoneTicks;
            public TimeSpan WritesDone;
            public readonly object DiskLock = new object();
            public int Started;
            public volatile bool Cancel;
            public volatile bool StoppedForDisk;
            public volatile string Error;
        }

        // the FBX library writes its own files and isn't safe on several threads, so only a few meshes are worked on beside the textures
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

                        if (item == null && !state.Textures.TryDequeue(out item))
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
                        state.Task.Update($"{number} of {state.Items.Count}: {item.Entry.Filename}", (number - 1) / (double)state.Items.Count * 100.0);

                        if (state.Drive != null && number % 10 == 1 && !EnoughRoom(state))
                            break;

                        BatchExportSettings settings = state.Job.Settings.Copy();
                        Item current = item;
                        // slow storage writes inline so reads and writes don't interleave on one drive
                        if (!state.Job.SlowStorage)
                            settings.WriteFile = (path, data) => state.Writes.Add(current, path, data, state);
                        item.Result = ExportOne(item, state.Job, settings);
                        long now = state.Watch.Elapsed.Ticks;
                        if (item.IsMesh)
                            InterlockedMax(ref state.MeshesDoneTicks, now);
                        else
                            InterlockedMax(ref state.TexturesDoneTicks, now);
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

        // one thread writes every texture file, so the drive sees a single stream; the queue is capped in MB so a slow drive holds the converters back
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
                while (true)
                {
                    Tuple<Item, string, byte[]> next;
                    lock (m_queue)
                    {
                        while (m_queue.Count == 0 && !m_done)
                            Monitor.Wait(m_queue);
                        if (m_queue.Count == 0)
                            return;
                        next = m_queue.Peek();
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
                if (basePath.Length + LongestSuffix > MaxPath)
                    return BatchExportItemResult.Failed($"path too long for Windows ({basePath.Length + LongestSuffix} of {MaxPath} characters); pick a shorter export folder or turn Keep folder structure off");

                if (job.SkipExisting)
                {
                    string existing = PossibleFiles(basePath, item.IsMesh, job.Settings).FirstOrDefault(IsFinishedFile);
                    if (existing != null)
                        return BatchExportItemResult.Skipped("already there: " + existing);
                }

                started = DateTime.UtcNow.AddSeconds(-2);
                item.Started = started;

                Directory.CreateDirectory(Path.GetDirectoryName(basePath));

                AssetDefinition definition = App.PluginManager.GetAssetDefinition(item.Entry.Type);
                if (definition == null)
                    return BatchExportItemResult.NotSupported();

                BatchExportItemResult result = definition.BatchExport(item.Entry, basePath, settings);
                if (result.Status == BatchExportStatus.Failed)
                    RemovePartialFiles(basePath, item.IsMesh, job.Settings, started);
                return result;
            }
            catch (Exception e)
            {
                if (started != DateTime.MinValue)
                    RemovePartialFiles(basePath, item.IsMesh, job.Settings, started);
                return BatchExportItemResult.Failed(e.Message);
            }
        }

        // an empty file is what a failed conversion leaves, so it doesn't count as done
        private static bool IsFinishedFile(string path)
        {
            FileInfo info = new FileInfo(path);
            return info.Exists && info.Length > 0;
        }

        // files this item wrote before it failed, so Skip retries it next time; a texture the converter can't read falls back to DDS
        private static void RemovePartialFiles(string basePath, bool isMesh, BatchExportSettings settings, DateTime started)
        {
            IEnumerable<string> paths = PossibleFiles(basePath, isMesh, settings);
            if (!isMesh && settings.TextureFormat != "dds")
                paths = paths.Concat(new[] { basePath + ".dds" });
            foreach (string path in paths)
            {
                try
                {
                    if (File.Exists(path) && File.GetLastWriteTimeUtc(path) >= started)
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
            sb.AppendLine($"Keep folder structure {OnOff(job.KeepStructure)}, existing files {(job.SkipExisting ? "skipped" : "overwritten")}, {threads}");
            sb.AppendLine();
            sb.AppendLine(SummaryLine(items, time, stop, error));

            AppendSection(sb, items, BatchExportStatus.Failed, "Failed");
            AppendSection(sb, items, BatchExportStatus.NotSupported, "Not exported (no batch export for this kind)");
            AppendSection(sb, items, BatchExportStatus.Skipped, "Skipped");
            AppendSection(sb, items, BatchExportStatus.Exported, "Exported");

            List<Item> notReached = items.Where(i => i.Result == null).ToList();
            if (notReached.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"Not reached before the export stopped ({notReached.Count})");
                foreach (Item item in notReached)
                    sb.AppendLine("  " + item.Entry.Name);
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

            foreach (Item item in items.Where(i => i.Result != null && i.Result.Status == BatchExportStatus.Failed))
                App.Logger.LogWarning("Batch export failed for {0}: {1}", item.Entry.Name, item.Result.Message);

            int fallbacks = items.Count(i => i.Result != null && i.Result.Status == BatchExportStatus.Exported && i.Result.SavedAsFallback);
            if (fallbacks > 0)
                App.Logger.LogWarning("Batch export: {0} texture(s) couldn't be converted to {1} and were saved as DDS instead. They're listed in {2}", fallbacks, job.Settings.TextureFormat.ToUpper(), logPath != null ? Path.GetFileName(logPath) : "the export log");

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
                string line = "  " + item.Entry.Name;
                if (item.FlatName != null && item.FlatName != item.Entry.Filename)
                    line += " -> " + item.FlatName;
                if (item.Result.Message != "")
                    line += ": " + item.Result.Message;
                sb.AppendLine(line);
            }
        }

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
                text += "\r\n\r\nThe list of what was skipped or failed, and why, is in the log file in the export folder:\r\n" + Path.GetFileName(logPath);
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
