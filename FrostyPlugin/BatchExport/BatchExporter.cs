using Frosty.Controls;
using Frosty.Core.Viewport;
using Frosty.Core.Windows;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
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
        public static void EnsureVariationsLoaded()
        {
            if (MeshVariationDb.IsLoaded)
                return;

            FrostyTaskWindow.Show("Loading Variations", "", task =>
            {
                MeshVariationDb.LoadVariations(task);
                MeshVariationDb.LoadModifiedVariations();
            });
        }

        // every texture the mesh's variations list, all variations included
        public static List<EbxAssetEntry> TexturesUsedBy(EbxAssetEntry mesh, bool includePatterns)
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
                        if (!includePatterns && slot.StartsWith("Pattern", StringComparison.OrdinalIgnoreCase))
                            continue;

                        PointerRef value = param.Value;
                        if (value.Type != PointerRefType.External || value.External.FileGuid == Guid.Empty || !seen.Add(value.External.FileGuid))
                            continue;

                        EbxAssetEntry texture = App.AssetManager.GetEbxEntry(value.External.FileGuid);
                        if (IsTexture(texture))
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

        private class CancelFlag
        {
            public volatile bool Set;
        }

        private class Item
        {
            public EbxAssetEntry Entry;
            public bool IsMesh;
            public string FlatName;
            public BatchExportItemResult Result;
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

            CancelFlag cancel = new CancelFlag();
            bool stoppedForDisk = false;
            string stoppedByError = null;
            Stopwatch watch = Stopwatch.StartNew();
            string root = Path.GetPathRoot(Path.GetFullPath(job.Root));
            DriveInfo drive = null;
            try
            {
                if (!root.StartsWith("\\\\"))
                    drive = new DriveInfo(root);
            }
            catch (ArgumentException)
            {
            }

            App.Logger.Log("Batch export: {0} meshes and {1} textures to {2}", job.Meshes.Count, job.Textures.Count, job.Root);

            FrostyTaskWindow.Show("Batch Export", "", task =>
            {
                // single texture export runs on the STA UI thread, so the texture converter gets the same here
                Thread worker = new Thread(() =>
                {
                    try
                    {
                        ExportAll(items, job, drive, cancel, task, ref stoppedForDisk);
                    }
                    catch (Exception e)
                    {
                        stoppedByError = e.Message;
                        App.Logger.LogError("Batch export stopped: {0}", e.Message);
                    }
                });
                worker.SetApartmentState(ApartmentState.STA);
                worker.IsBackground = true;
                worker.Start();
                worker.Join();
                task.Update("Writing the log", 100.0);
            }, showCancelButton: true, cancelCallback: task => cancel.Set = true);

            watch.Stop();
            Stop stop = stoppedByError != null ? Stop.Error : stoppedForDisk ? Stop.Disk : cancel.Set ? Stop.Cancelled : Stop.None;
            string logPath = WriteLog(job, items, watch.Elapsed, stop, stoppedByError);
            ShowSummary(job, items, watch.Elapsed, stop, stoppedByError, logPath);
        }

        private static void ExportAll(List<Item> items, BatchExportJob job, DriveInfo drive, CancelFlag cancel, FrostyTaskWindow task, ref bool stoppedForDisk)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (cancel.Set)
                    break;

                Item item = items[i];
                task.Update($"{i + 1} of {items.Count}: {item.Entry.Filename}", i / (double)items.Count * 100.0);

                if (drive != null && i % 10 == 0 && !HasRoomToGoOn(drive))
                {
                    stoppedForDisk = true;
                    break;
                }

                item.Result = ExportOne(item, job);
            }
        }

        private static BatchExportItemResult ExportOne(Item item, BatchExportJob job)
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

                Directory.CreateDirectory(Path.GetDirectoryName(basePath));

                AssetDefinition definition = App.PluginManager.GetAssetDefinition(item.Entry.Type);
                if (definition == null)
                    return BatchExportItemResult.NotSupported();

                BatchExportItemResult result = definition.BatchExport(item.Entry, basePath, job.Settings);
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

        // files this item wrote before it failed, so Skip retries it next time
        private static void RemovePartialFiles(string basePath, bool isMesh, BatchExportSettings settings, DateTime started)
        {
            foreach (string path in PossibleFiles(basePath, isMesh, settings))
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
        private static bool HasRoomToGoOn(DriveInfo drive)
        {
            long free;
            try
            {
                free = drive.AvailableFreeSpace;
            }
            catch (Exception)
            {
                return true;
            }

            while (free < LowDiskFloor)
            {
                MessageBoxResult answer = Application.Current.Dispatcher.Invoke(() => FrostyMessageBox.Show(
                    $"Drive {drive.Name} has only {FormatSize(free)} free, so the export is paused.\r\n\r\nFree some space and press OK to go on, or Cancel to stop here. Files already exported stay where they are.",
                    "Batch Export", MessageBoxButton.OKCancel));
                if (answer != MessageBoxResult.OK)
                    return false;

                try
                {
                    free = drive.AvailableFreeSpace;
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

        private static string WriteLog(BatchExportJob job, List<Item> items, TimeSpan time, Stop stop, string error)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Frosty Editor batch export, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine(job.Title);
            sb.AppendLine("Export folder: " + job.Root);
            sb.AppendLine($"Meshes as {job.Settings.MeshFormat.ToUpper()} ({job.Settings.FbxVersion}, {job.Settings.Scale}, flatten hierarchy {OnOff(job.Settings.FlattenHierarchy)}, single LOD {OnOff(job.Settings.ExportSingleLod)}), textures as {job.Settings.TextureFormat.ToUpper()}, textures that use alpha as TGA {OnOff(job.Settings.AlphaTexturesAsTga)}");
            sb.AppendLine($"Keep folder structure {OnOff(job.KeepStructure)}, existing files {(job.SkipExisting ? "skipped" : "overwritten")}");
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
