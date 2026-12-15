using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Windows;
using FrostySdk;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;

namespace FrostyModManager
{
    // [DAI fix] Backup and Restore in the Advanced tools
    public static class BackupTools
    {
        public const string Extension = ".frostybackup";

        private const string ManifestName = "frosty_backup.json";
        private const string BackupType = "FrostyBackup";
        private const int FormatVersion = 1;
        private const string SettingsFolder = "Settings/";
        private const string ModsFolder = "Mods/";
        // for Delete Everywhere; Restore leaves these in the backup
        private const string InputModsFolder = "Input Folder Mods/";
        private const string ManagerConfig = "manager_config.json";
        private const string SharedConfigFile = "shared_config.json";
        private const string PartEnding = ".part";
        private const string Filter = "Frosty backup (*" + Extension + ")|*" + Extension;
        private const string RestoreTitle = "Restore From Backup";
        private const string KeyWarning = "Decryption keys are NOT included. If a game needed a key file (like DragonAgeTheVeilguard.key), back it up separately with Back Up Keys.";
        private const string SaveTip = "Next you pick where to save it. Another drive, a USB stick or a cloud folder (like OneDrive) is safest.";
        // [Linux fix]
        private const string LinuxSaveTip = "Next you pick where to save it. Another drive or a USB stick is safest. On Linux, don't save it inside the Wine or Proton prefix Frosty runs in: it is lost if that prefix is deleted.";
        private const string SafetyFolder = "Frosty Backups";
        private const long Fat32Limit = 4L * 1024 * 1024 * 1024 - 1;
        private const int SafetyCopiesKept = 10;
        private const int SafetyDaysKept = 30;
        private const string SafetyName = "Settings before restore ";

        private static readonly string[] settingsFiles = { ManagerConfig, SharedConfigFile, "editor_config.json" };
        // never backed up or restored: key files, and backups saved inside a Mods folder
        private static readonly string[] skippedEndings = { ".key", Extension, KeyExtension, PartEnding };
        // already compressed, so they are stored as they are
        private static readonly string[] storedEndings = { ".fbmod", ".archive", ".daimod", ".zip", ".7z", ".rar" };

        private class Manifest
        {
            public string Type { get; set; }
            public int Format { get; set; }
            public bool Mods { get; set; }
            public DateTime Created { get; set; }
            public string Frosty { get; set; }
            public int ModFiles { get; set; }
            public long ModBytes { get; set; }
        }

        private class ModFile
        {
            public string Path;
            public string Entry;
            public long Size;
        }

        private static string SettingsPath => Path.GetFullPath(Frosty.Core.App.GlobalSettingsPath);
        private static string DefaultModsRoot => Path.GetFullPath("Mods");

        private static string ModsRoot()
        {
            string custom = Config.Get<string>("CustomModsDirectory", "");
            return (Config.Get<bool>("UseCustomModsDirectory", false) && Directory.Exists(custom)) ? Path.GetFullPath(custom) : DefaultModsRoot;
        }

        #region -- Backup --

        // returns only once the task has ended: its window can be closed early with Alt+F4, which counts as Cancel
        internal static void ShowTask(string title, string status, FrostyTaskCallback callback, Action cancel = null)
        {
            ManualResetEvent done = new ManualResetEvent(false);
            FrostyTaskWindow.Show(title, status, (task) =>
            {
                try
                {
                    callback(task);
                }
                finally
                {
                    done.Set();
                }
            }, cancel != null, (task) => cancel?.Invoke());

            if (!done.WaitOne(0))
                cancel?.Invoke();
            while (!done.WaitOne(0))
                FrostyTaskWindow.Show(title, "Finishing", (task) => done.WaitOne());
        }

        // the caller saves the settings first; alsoHold: files added when they aren't in the Mods folder it backs up
        // null when no backup was saved, otherwise the files that had to be left out
        public static List<string> BackUp(bool withMods, List<string> alsoHold = null)
        {
            string title = withMods ? "Back Up Settings and Mods" : "Back Up Settings";
            string root = ModsRoot();
            List<ModFile> mods = new List<ModFile>();
            List<string> skipped = new List<string>();
            List<string> blocked = new List<string>();

            string intro;
            int inputCount = 0;
            if (withMods)
            {
                ShowTask(title, "Looking for mods", (task) => mods = FindMods(root, skipped, blocked));
                inputCount = AddInputFiles(mods, alsoHold, skipped);
                List<ModFile> own = mods.Where(m => m.Entry.StartsWith(ModsFolder, StringComparison.Ordinal)).ToList();
                intro = (own.Count > 0)
                    ? $"A full backup holds all your settings plus every mod for every game: {Count(own.Count, "file")}, {SizeText(own.Sum(m => m.Size))}, from\r\n{root}"
                    : $"No mods were found in\r\n{root}\r\nso this backup will only hold your settings" + (inputCount > 0 ? " and the files about to be deleted." : ".");
                if (inputCount > 0)
                    intro += $"\r\n\r\nIt also holds the {Count(inputCount, "file")} about to be deleted from outside that folder.";
            }
            else
            {
                intro = "A settings backup holds everything the Mod Manager remembers, for all games: options, the game list, packs, load orders, categories and window layout.\r\n\r\nMods are not included. Use Back Up Settings and Mods for those.";
            }

            if (FrostyMessageBox.Show($"{intro}\r\n\r\n{KeyWarning}\r\n\r\n{(WineSupport.IsWine ? LinuxSaveTip : SaveTip)}\r\n\r\nContinue?", title, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return null;

            SaveFileDialog dialog = new SaveFileDialog
            {
                Title = title,
                Filter = Filter,
                DefaultExt = Extension,
                AddExtension = true,
                // the time too, so a second backup on one day doesn't land on the first one's name
                FileName = $"Frosty {(withMods ? "Full" : "Settings")} Backup {DateTime.Now:yyyy-MM-dd HH.mm}{Extension}"
            };
            if (!Show(dialog))
                return null;

            string path = dialog.FileName;
            if (IsInside(path, root))
            {
                FrostyMessageBox.Show($"Pick a folder outside the Mods folder:\r\n{root}", title);
                return null;
            }
            if (!OutsidePrefix(path, title))
                return null;
            if (!HasRoom(path, mods.Sum(m => m.Size), true, title))
                return null;

            Exception error = null;
            bool cancelled = false;
            using (CancellationTokenSource cancel = new CancellationTokenSource())
            {
                ShowTask(title, "", (task) =>
                {
                    try
                    {
                        Write(path, withMods, mods, skipped, task, cancel.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        cancelled = true;
                    }
                    catch (Exception e) when (IsFileError(e))
                    {
                        error = e;
                    }
                }, cancel.Cancel);
            }

            if (cancelled)
            {
                FrostyMessageBox.Show("Backup cancelled. No file was saved.", title);
                return null;
            }
            if (error != null)
            {
                App.Logger.Log("Backup failed: {0}", error.Message);
                FrostyMessageBox.Show($"The backup couldn't be saved:\r\n{error.Message}\r\n\r\nNo file was saved.", title);
                return null;
            }

            App.Logger.Log("{0} saved to {1}", withMods ? "Full backup" : "Settings backup", path);
            string text = $"Backup saved ({SizeText(new FileInfo(path).Length)}):\r\n{path}\r\n\r\nRemember: decryption keys are not in it.";
            if (inputCount > 0)
                text += $"\r\n\r\nThe files from outside the Mods folder are in its {InputModsFolder.TrimEnd('/')} folder. Restore From Backup doesn't put those back: open the backup with 7-Zip, or rename a copy of it to .zip, to get them out.";
            if (skipped.Count > 0)
                text += $"\r\n\r\nThese couldn't be read and were left out:\r\n{Shown(skipped)}";
            if (blocked.Any(file => !mods.Any(m => string.Equals(m.Path, file, StringComparison.OrdinalIgnoreCase))))
                text += $"\r\n\r\n{OfficialPatchName} was left out: it's DAI Mod Manager's copy of the official game patch, not a mod.";
            FrostyMessageBox.Show(text, title);
            return skipped;
        }

        private static int AddInputFiles(List<ModFile> mods, List<string> files, List<string> skipped)
        {
            int added = 0;
            HashSet<string> held = new HashSet<string>(mods.Select(m => Path.GetFullPath(m.Path)), StringComparer.OrdinalIgnoreCase);
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in files ?? new List<string>())
            {
                try
                {
                    if (!held.Add(Path.GetFullPath(file)))
                        continue;
                    string name = Path.GetFileName(file);
                    string entry = name;
                    for (int i = 2; !used.Add(entry); i++)
                        entry = i + "/" + name;
                    mods.Add(new ModFile { Path = file, Entry = InputModsFolder + entry, Size = new FileInfo(file).Length });
                    added++;
                }
                catch (Exception e) when (IsFileError(e))
                {
                    skipped.Add(file);
                }
            }
            return added;
        }

        // only folders named after a game: a custom mods folder can hold anything else
        private static List<ModFile> FindMods(string root, List<string> skipped, List<string> blocked)
        {
            List<ModFile> files = new List<ModFile>();
            if (!Directory.Exists(root))
                return files;

            foreach (string folder in Directory.GetDirectories(root))
            {
                string game = Path.GetFileName(folder);
                if (!ProfilesLibrary.HasProfile(game) && !Config.GameProfiles.Contains(game, StringComparer.OrdinalIgnoreCase))
                    continue;

                try
                {
                    List<string> patchMods = DaiOfficialPatches(game, folder);
                    blocked.AddRange(patchMods);
                    string blockedFolder = DaiOfficialPatch.Folder(folder) + Path.DirectorySeparatorChar;
                    foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                    {
                        if (IsSkipped(file))
                            continue;
                        if (patchMods.Count > 0 && Path.GetDirectoryName(file) == folder && patchMods.Any(m => DaiOfficialPatch.IsPartOf(Path.GetFileName(file), m)))
                            continue;
                        if (DaiOfficialPatch.IsGameFolder(game) && file.StartsWith(blockedFolder, StringComparison.OrdinalIgnoreCase))
                            continue;
                        string entry = ModsFolder + game + "/" + file.Substring(folder.Length + 1).Replace('\\', '/');
                        files.Add(new ModFile { Path = file, Entry = entry, Size = new FileInfo(file).Length });
                    }
                }
                catch (Exception e) when (IsFileError(e))
                {
                    skipped.Add($"{folder} ({e.Message})");
                }
            }
            return files;
        }

        private const string OfficialPatchName = DaiOfficialPatch.Title + " by " + DaiOfficialPatch.Author + " (Dragon Age Inquisition)";

        // [DAI fix] a converted Official Patch is never backed up or restored as a mod
        private static List<string> DaiOfficialPatches(string game, string folder)
        {
            List<string> found = new List<string>();
            if (!DaiOfficialPatch.IsGameFolder(game))
                return found;

            foreach (string file in Directory.GetFiles(folder, "*.fbmod"))
            {
                try
                {
                    if (DaiOfficialPatch.IsFile(file))
                        found.Add(Path.GetFileName(file));
                }
                catch (Exception e) when (IsFileError(e))
                {
                }
            }
            return found;
        }

        private static HashSet<string> DaiOfficialPatches(List<ZipArchiveEntry> mods)
        {
            HashSet<string> found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ZipArchiveEntry entry in mods)
            {
                string[] parts = entry.FullName.Substring(ModsFolder.Length).Split('/');
                if (parts.Length != 2 || !DaiOfficialPatch.IsGameFolder(parts[0]) || !parts[1].EndsWith(".fbmod", StringComparison.OrdinalIgnoreCase))
                    continue;
                try
                {
                    using (Stream stream = entry.Open())
                    {
                        if (!DaiOfficialPatch.IsFile(stream))
                            continue;
                    }
                }
                catch (Exception e) when (IsFileError(e))
                {
                    continue;
                }

                string folder = ModsFolder + parts[0] + "/";
                foreach (ZipArchiveEntry part in mods)
                {
                    string name = part.FullName.Substring(folder.Length);
                    if (part.FullName.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && name.IndexOf('/') < 0 && DaiOfficialPatch.IsPartOf(name, parts[1]))
                        found.Add(part.FullName);
                }
            }
            return found;
        }

        private static void Write(string path, bool withMods, List<ModFile> mods, List<string> skipped, FrostyTaskWindow task, CancellationToken cancel)
        {
            string part = path + PartEnding;
            try
            {
                using (FileStream file = new FileStream(part, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                using (ZipArchive zip = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    task?.Update("Settings", 0);
                    bool any = false;
                    foreach (string name in settingsFiles)
                    {
                        string source = Path.Combine(SettingsPath, name);
                        if (!File.Exists(source))
                            continue;
                        using (FileStream stream = OpenShared(source))
                            Add(zip, SettingsFolder + name, stream, File.GetLastWriteTime(source), null, cancel);
                        any |= name == ManagerConfig;
                    }
                    if (!any)
                        throw new IOException("The Mod Manager's settings file is missing.");

                    Manifest manifest = new Manifest { Type = BackupType, Format = FormatVersion, Mods = withMods, Created = DateTime.Now, Frosty = Frosty.Core.App.Version };
                    long total = Math.Max(1, mods.Sum(m => m.Size));
                    long done = 0;
                    foreach (ModFile mod in mods)
                    {
                        cancel.ThrowIfCancellationRequested();
                        task?.Update(mod.Entry.Substring(mod.Entry.IndexOf('/') + 1), done * 100.0 / total);

                        FileStream stream;
                        try
                        {
                            stream = OpenShared(mod.Path);
                        }
                        catch (Exception e) when (IsFileError(e))
                        {
                            skipped.Add(mod.Path);
                            done += mod.Size;
                            continue;
                        }

                        using (stream)
                        {
                            long start = done;
                            long copied = Add(zip, mod.Entry, stream, File.GetLastWriteTime(mod.Path), (bytes) => task?.Update(null, (start + bytes) * 100.0 / total), cancel);
                            done = start + Math.Max(copied, mod.Size);
                            manifest.ModFiles++;
                            manifest.ModBytes += copied;
                        }
                    }

                    using (Stream stream = zip.CreateEntry(ManifestName, CompressionLevel.Optimal).Open())
                    {
                        byte[] json = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(manifest, Formatting.Indented));
                        stream.Write(json, 0, json.Length);
                    }
                }

                if (File.Exists(path))
                    File.Delete(path);
                File.Move(part, path);
            }
            catch
            {
                TryDelete(part);
                throw;
            }
        }

        private static long Add(ZipArchive zip, string name, Stream source, DateTime written, Action<long> progress, CancellationToken cancel)
        {
            bool stored = storedEndings.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));
            ZipArchiveEntry entry = zip.CreateEntry(name, stored ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
            // zip dates only go from 1980 to 2107
            if (written.Year >= 1980 && written.Year <= 2107)
                entry.LastWriteTime = written;
            using (Stream target = entry.Open())
                return Copy(source, target, progress, cancel);
        }

        private static long Copy(Stream source, Stream target, Action<long> progress, CancellationToken cancel)
        {
            byte[] buffer = new byte[1024 * 1024];
            long copied = 0;
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancel.ThrowIfCancellationRequested();
                target.Write(buffer, 0, read);
                copied += read;
                progress?.Invoke(copied);
            }
            return copied;
        }

        #endregion

        #region -- Restore --

        public enum RestoreChoice { Cancel, Everything, ModsOnly }

        // what the restore window shows before anything is changed
        public class RestoreInfo
        {
            public string Backup;
            public List<string> NotInBackup = new List<string>();
            public string OtherSettings;
            public string Everything;
            public string ModsOnly;
            public string Notes;
        }

        // the game profiles in the restored settings; null when nothing was restored
        // afterwards the caller restarts Frosty without saving anything, unless modsOnly: then no setting was touched
        // fromLoadProfile: a key backup can be picked as well (restored by RestoreKeys), and no game is loaded yet
        public static List<string> Restore(out bool modsOnly, bool fromLoadProfile = false)
        {
            modsOnly = false;
            bool keysToo = fromLoadProfile;
            string other = OtherFrostyRunning();
            if (other != null)
            {
                FrostyMessageBox.Show($"Close {other} first. It would save its own settings over the restored ones.", RestoreTitle);
                return null;
            }

            string filter = keysToo ? $"Frosty backups (*{Extension}, *{KeyExtension})|*{Extension};*{KeyExtension}" : Filter;
            OpenFileDialog dialog = new OpenFileDialog { Title = RestoreTitle, Filter = filter + "|All files (*.*)|*.*" };
            if (!Show(dialog))
                return null;

            string path = dialog.FileName;
            string fileName = Path.GetFileName(path);
            ZipArchive zip;
            FileStream backup = null;
            try
            {
                backup = OpenShared(path);
                zip = new ZipArchive(backup, ZipArchiveMode.Read);
            }
            catch (Exception e) when (IsFileError(e))
            {
                backup?.Dispose();
                FrostyMessageBox.Show($"{fileName} is not a Frosty backup, or the file is damaged.\r\n\r\nNothing was changed.", RestoreTitle);
                return null;
            }

            if (zip.GetEntry(KeyManifestName) != null && zip.GetEntry(ManifestName) == null)
            {
                zip.Dispose();
                if (keysToo)
                    RestoreKeys(path);
                else
                    FrostyMessageBox.Show($"{fileName} is a key backup. Use Restore Keys for it.\r\n\r\nNothing was changed.", RestoreTitle);
                return null;
            }

            using (zip)
            {
                Manifest manifest = null;
                JObject settings = null;
                try
                {
                    string json = ReadText(zip.GetEntry(ManifestName));
                    if (json != null)
                        manifest = JsonConvert.DeserializeObject<Manifest>(json);
                    if (manifest != null && manifest.Type == BackupType && manifest.Format <= FormatVersion)
                        settings = JObject.Parse(ReadText(zip.GetEntry(SettingsFolder + ManagerConfig)) ?? "");
                }
                catch (Exception e) when (IsFileError(e) || e is JsonException)
                {
                    settings = null;
                }

                if (manifest == null || manifest.Type != BackupType)
                {
                    FrostyMessageBox.Show($"{fileName} is not a Frosty backup.\r\n\r\nNothing was changed.", RestoreTitle);
                    return null;
                }
                if (manifest.Format > FormatVersion)
                {
                    FrostyMessageBox.Show($"{fileName} was made by a newer Frosty ({manifest.Frosty}). Update Frosty to restore it.\r\n\r\nNothing was changed.", RestoreTitle);
                    return null;
                }
                if (settings == null || !(settings["Games"] is JObject))
                {
                    FrostyMessageBox.Show($"{fileName} is damaged: the settings in it can't be read.\r\n\r\nNothing was changed.", RestoreTitle);
                    return null;
                }

                List<string> games = ((JObject)settings["Games"]).Properties().Select(p => p.Name).ToList();
                string settingsRoot = RestoreModsRoot(settings);
                string currentRoot = ModsRoot();
                List<ZipArchiveEntry> mods = zip.Entries.Where(e => e.FullName.StartsWith(ModsFolder, StringComparison.OrdinalIgnoreCase) && ModTarget(settingsRoot, e.FullName) != null).ToList();
                HashSet<string> patchEntries = DaiOfficialPatches(mods);
                long modBytes = mods.Sum(e => e.Length);

                string safetyName = $"{SafetyName}{DateTime.Now:yyyy-MM-dd HH.mm.ss}{Extension}";
                string safety = Path.Combine(SafetyFolders()[0], safetyName);
                bool hasSettings = File.Exists(Path.Combine(SettingsPath, ManagerConfig));

                RestoreInfo info = new RestoreInfo();
                info.Backup = $"{(manifest.Mods ? "Settings and mods" : "Settings")} backup from {manifest.Created:f}{Age(manifest.Created)}, made with Frosty {manifest.Frosty}.\r\n"
                    + $"Games: {((games.Count > 0) ? string.Join(", ", games.Select(g => ProfilesLibrary.FindDisplayName(g))) : "none")}";
                if (mods.Count > 0)
                    info.Backup += $"\r\nMods: {Count(mods.Count, "file")}, {SizeText(modBytes)}";
                string changedPacks = null;
                if (hasSettings)
                    info.NotInBackup = NotInBackup(settings, out changedPacks, out info.OtherSettings);

                StringBuilder text = new StringBuilder(((mods.Count > 0) ? "Restore Everything" : "Restoring it") + " replaces ALL current Mod Manager settings, for every game: options, the game list, packs, load orders, categories and window layout.");
                if (zip.GetEntry(SettingsFolder + "editor_config.json") != null)
                    text.Append(" The Editor's settings are replaced too.");
                text.Append((mods.Count > 0)
                    ? $" The mods are copied back into:\r\n{settingsRoot}\r\nMods there with the same file name are replaced. Other mods you have now stay."
                    : " There are no mods in this backup, so your Mods folder is not touched.");
                if (changedPacks != null)
                    text.Append($"\r\n\r\nPacks that go back to the mods and load order in the backup: {changedPacks}");
                if (hasSettings)
                    text.Append($"\r\n\r\nYour current settings are saved first, so you can undo it by restoring:\r\n{safety}");
                info.Everything = text.ToString();
                if (mods.Count > 0)
                {
                    info.ModsOnly = "Mods Only copies the mods back and leaves every setting as it is now: the game list, packs, load orders and categories don't change.";
                    if (!string.Equals(currentRoot, settingsRoot, StringComparison.OrdinalIgnoreCase))
                        info.ModsOnly += $" The mods go into:\r\n{currentRoot}";
                }
                info.Notes = "Decryption keys are not part of a backup, so none are restored. Key files you already have are left alone."
                    + ((fromLoadProfile && mods.Count > 0) ? "\r\n\r\nFrosty restarts after Restore Everything." : "\r\n\r\nFrosty restarts when it's done.");

                RestoreChoice choice = RestoreBackupWindow.Ask(info);
                if (choice == RestoreChoice.Cancel)
                    return null;

                bool onlyMods = choice == RestoreChoice.ModsOnly;
                string root = onlyMods ? currentRoot : settingsRoot;
                if (mods.Count > 0 && !HasRoom(Path.Combine(root, "x"), modBytes, false, RestoreTitle))
                    return null;

                bool replaceSame = false;
                int inPlace = mods.Count(e => IsInPlace(e, RestoreTarget(root, e.FullName, patchEntries)));
                if (inPlace > 0)
                {
                    string these = (inPlace == 1) ? "1 mod file in this backup is" : $"{inPlace:N0} of the {mods.Count:N0} mod files in this backup are";
                    replaceSame = FrostyMessageBox.Show($"{these} already in your Mods folder, with the same size and date.\r\n\r\nRestore {((inPlace == 1) ? "it" : "them")} anyway?\r\n\r\nYes copies every mod from the backup again. No leaves the ones already there alone and only copies the rest.", RestoreTitle, MessageBoxButton.YesNo) == MessageBoxResult.Yes;
                }

                if (hasSettings && !onlyMods)
                {
                    safety = SaveSafetyCopy(safetyName, out string problem);
                    if (safety == null && FrostyMessageBox.Show($"Your current settings couldn't be saved first:\r\n{problem}\r\n\r\nRestore anyway? There will be no way to undo it.", RestoreTitle, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                        return null;
                }
                else
                {
                    safety = null;
                }

                Exception error = null;
                bool cancelled = false;
                int copied = 0;
                int same = 0;
                List<string> failed = new List<string>();
                using (CancellationTokenSource cancel = new CancellationTokenSource())
                {
                    ShowTask(RestoreTitle, "", (task) =>
                    {
                        try
                        {
                            if (mods.Count > 0)
                                ExtractMods(mods, patchEntries, ref root, modBytes, replaceSame, failed, ref copied, ref same, task, cancel.Token);

                            if (onlyMods)
                                return;

                            // from here the settings on disk are the restored ones
                            task.Update("Settings", 100);
                            SharedConfig.Stop();
                            Config.SkipSaves = true;
                            ExtractSettings(zip);
                        }
                        catch (OperationCanceledException)
                        {
                            cancelled = true;
                        }
                        catch (Exception e) when (IsFileError(e))
                        {
                            error = e;
                        }
                    }, cancel.Cancel);
                }

                if (cancelled)
                {
                    FrostyMessageBox.Show("Restore cancelled. Your settings were not changed." + ((copied > 0) ? $"\r\n\r\n{Count(copied, "mod file")} copied so far, left in:\r\n{root}" : ""), RestoreTitle);
                    return null;
                }
                if (error != null)
                {
                    App.Logger.Log("Restore failed: {0}", error.Message);
                    if (!Config.SkipSaves)
                    {
                        FrostyMessageBox.Show($"The backup couldn't be restored:\r\n{error.Message}\r\n\r\nYour settings were not changed.", RestoreTitle);
                        return null;
                    }
                    FrostyMessageBox.Show($"The settings couldn't all be restored:\r\n{error.Message}\r\n\r\nFrosty restarts now." + ((safety != null) ? $" To go back to the settings you had, restore:\r\n{safety}" : ""), RestoreTitle);
                    return games;
                }

                modsOnly = onlyMods;
                App.Logger.Log(onlyMods ? "Mods from backup {0} restored, settings left alone" : "Backup {0} restored", path);
                StringBuilder result = new StringBuilder(onlyMods ? "Mods restored. Your settings were not changed." : "Backup restored.");
                if (mods.Count > 0)
                    result.Append($"\r\n\r\n{Count(copied, "mod file")} copied" + ((same > 0) ? $", {same:N0} already there." : ".") + $"\r\n{root}");
                if (patchEntries.Count > 0)
                    result.Append($"\r\n\r\n{OfficialPatchName} wasn't restored as a mod. It's DAI Mod Manager's copy of the official game patch, not a mod. Its files were put in the {DaiOfficialPatch.FolderName} folder next to your Dragon Age Inquisition mods.");
                if (failed.Count > 0)
                    result.Append($"\r\n\r\nThese mods couldn't be copied. Close anything using them and restore again:\r\n{Shown(failed)}");
                if (safety != null)
                    result.Append($"\r\n\r\nThe settings you had are saved in:\r\n{safety}");

                List<string> moved = onlyMods ? new List<string>() : MissingGames(settings);
                if (moved.Count > 0)
                    result.Append((moved.Count == 1)
                        ? $"\r\n\r\n{moved[0]} isn't in the folder the backup remembers. Frosty asks about it when it starts. Pick No there to choose its new folder."
                        : $"\r\n\r\nThese games aren't in the folders the backup remembers: {string.Join(", ", moved)}. Frosty asks about each one when it starts. Pick No there to choose its new folder.");
                if (!onlyMods || !fromLoadProfile)
                    result.Append("\r\n\r\nFrosty restarts now.");
                FrostyMessageBox.Show(result.ToString(), RestoreTitle);
                return games;
            }
        }

        public static void Restart(string profile)
        {
            string args = (profile != null) ? $"-profile \"{profile}\"" : "";
            Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, args) { WorkingDirectory = Environment.CurrentDirectory });
        }

        private static void ExtractMods(List<ZipArchiveEntry> mods, HashSet<string> patchEntries, ref string root, long total, bool replaceSame, List<string> failed, ref int copied, ref int same, FrostyTaskWindow task, CancellationToken cancel)
        {
            // a custom mods folder that can't be made again (its drive is gone): Frosty falls back to its own Mods folder too
            try
            {
                Directory.CreateDirectory(root);
            }
            catch (Exception e) when (IsFileError(e))
            {
                root = DefaultModsRoot;
                Directory.CreateDirectory(root);
            }

            total = Math.Max(1, total);
            long done = 0;
            foreach (ZipArchiveEntry entry in mods)
            {
                cancel.ThrowIfCancellationRequested();
                string target = RestoreTarget(root, entry.FullName, patchEntries);
                task?.Update(entry.FullName.Substring(ModsFolder.Length), done * 100.0 / total);

                string temp = target + ".restoring";
                try
                {
                    DateTime written = entry.LastWriteTime.LocalDateTime;
                    FileInfo existing = new FileInfo(target);
                    if (!replaceSame && IsInPlace(entry, target))
                    {
                        same++;
                    }
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        long start = done;
                        using (Stream source = entry.Open())
                        using (FileStream file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                            Copy(source, file, (bytes) => task?.Update(null, (start + bytes) * 100.0 / total), cancel);
                        File.SetLastWriteTime(temp, written);
                        if (existing.Exists)
                        {
                            existing.IsReadOnly = false;
                            existing.Delete();
                        }
                        File.Move(temp, target);
                        copied++;
                    }
                }
                catch (OperationCanceledException)
                {
                    TryDelete(temp);
                    throw;
                }
                catch (Exception e) when (IsFileError(e))
                {
                    TryDelete(temp);
                    failed.Add(target);
                }
                done += entry.Length;
            }
        }

        private static void ExtractSettings(ZipArchive zip)
        {
            Directory.CreateDirectory(SettingsPath);
            foreach (string name in settingsFiles)
            {
                string target = Path.Combine(SettingsPath, name);
                ZipArchiveEntry entry = zip.GetEntry(SettingsFolder + name);
                if (entry == null)
                {
                    // made again from the restored settings
                    if (name == SharedConfigFile)
                        File.Delete(target);
                    continue;
                }

                string temp = target + ".restoring";
                using (Stream source = entry.Open())
                using (FileStream file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                    source.CopyTo(file);
                File.Delete(target);
                File.Move(temp, target);
            }
        }

        private static string Age(DateTime created)
        {
            int days = (DateTime.Now.Date - created.Date).Days;
            return (days < 0) ? "" : (days == 0) ? " (today)" : (days == 1) ? " (yesterday)" : $" ({days:N0} days ago)";
        }

        // what the player has now and the backup doesn't: a restore of everything takes it away
        // changedPacks: packs in both that differ, or null; otherSettings: the rest, which is mostly window sizes
        private static List<string> NotInBackup(JObject backup, out string changedPacks, out string otherSettings)
        {
            changedPacks = null;
            otherSettings = null;
            List<string> lines = new List<string>();
            JObject now;
            try
            {
                now = JObject.Parse(File.ReadAllText(Path.Combine(SettingsPath, ManagerConfig)));
            }
            catch (Exception e) when (IsFileError(e) || e is JsonException)
            {
                return lines;
            }

            JObject nowGames = now["Games"] as JObject ?? new JObject();
            JObject oldGames = backup["Games"] as JObject ?? new JObject();
            JObject nowGlobal = now["GlobalOptions"] as JObject ?? new JObject();
            JObject oldGlobal = backup["GlobalOptions"] as JObject ?? new JObject();

            List<string> gone = nowGames.Properties().Where(g => oldGames[g.Name] == null).Select(g => ProfilesLibrary.FindDisplayName(g.Name)).ToList();
            if (gone.Count > 0)
                lines.Add($"{((gone.Count == 1) ? "This game leaves" : "These games leave")} the game list, with {((gone.Count == 1) ? "its" : "their")} packs and options: {string.Join(", ", gone)}");

            List<string> packsGone = new List<string>();
            List<string> packsChanged = new List<string>();
            int others = nowGlobal.Properties().Count(o => o.Name != "SharedSettingsCheck" && o.Name != Windows.PrelaunchWindow2.CategoryNamesKey && oldGlobal[o.Name] == null);
            foreach (JProperty game in nowGames.Properties())
            {
                if (!(game.Value is JObject nowGame) || !(oldGames[game.Name] is JObject oldGame))
                    continue;

                string name = ProfilesLibrary.FindDisplayName(game.Name);
                JObject nowPacks = nowGame["Packs"] as JObject ?? new JObject();
                JObject oldPacks = oldGame["Packs"] as JObject ?? new JObject();
                List<string> missing = nowPacks.Properties().Where(p => oldPacks[p.Name] == null).Select(p => p.Name).ToList();
                List<string> changed = nowPacks.Properties().Where(p => oldPacks[p.Name] != null && !JToken.DeepEquals(p.Value, oldPacks[p.Name])).Select(p => p.Name).ToList();
                if (missing.Count > 0)
                    packsGone.Add($"{name}: {string.Join(", ", missing)}");
                if (changed.Count > 0)
                    packsChanged.Add($"{name}: {string.Join(", ", changed)}");

                JObject nowOptions = nowGame["Options"] as JObject ?? new JObject();
                JObject oldOptions = oldGame["Options"] as JObject ?? new JObject();
                others += nowOptions.Properties().Count(o => oldOptions[o.Name] == null);
            }
            if (packsGone.Count > 0)
                lines.Add($"Packs that are deleted: {string.Join("; ", packsGone)}");
            if (packsChanged.Count > 0)
                changedPacks = string.Join("; ", packsChanged);

            string[] oldCategories = (oldGlobal[Windows.PrelaunchWindow2.CategoryNamesKey]?.ToString() ?? "").Split('|');
            List<string> categories = (nowGlobal[Windows.PrelaunchWindow2.CategoryNamesKey]?.ToString() ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(c => !oldCategories.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
            if (categories.Count > 0)
                lines.Add($"Load Profile categories that are removed: {string.Join(", ", categories)}");

            if (others > 0)
                otherSettings = $"{Count(others, "setting")} you have now {((others == 1) ? "has" : "have")} no value in this backup and {((others == 1) ? "goes" : "go")} back to the default, like window sizes or the Load Profile layout. The backup was made before you set {((others == 1) ? "it" : "them")}, or by an older Frosty.";
            return lines;
        }

        // where the restored settings will look for mods
        private static string RestoreModsRoot(JObject settings)
        {
            try
            {
                JToken options = settings["GlobalOptions"];
                string custom = (string)options?["CustomModsDirectory"];
                if ((bool?)options?["UseCustomModsDirectory"] == true && !string.IsNullOrWhiteSpace(custom) && Path.IsPathRooted(custom) && Directory.Exists(Path.GetPathRoot(custom)))
                    return Path.GetFullPath(custom);
            }
            catch (Exception e) when (IsFileError(e) || e is FormatException || e is InvalidCastException || e is InvalidOperationException)
            {
                // an unreadable setting means the default folder
            }
            return DefaultModsRoot;
        }

        // a converted Official Patch goes to the Blocked folder, so it is kept but never loaded as a mod
        private static string RestoreTarget(string root, string entryName, HashSet<string> patchEntries)
        {
            string target = ModTarget(root, entryName);
            return patchEntries.Contains(entryName) ? Path.Combine(DaiOfficialPatch.Folder(Path.GetDirectoryName(target)), Path.GetFileName(target)) : target;
        }

        // null for anything that is not a plain file below a game's folder, so nothing can be written outside the Mods folder
        private static string ModTarget(string root, string entryName)
        {
            string[] parts = entryName.Substring(ModsFolder.Length).Split('/');
            char[] invalid = Path.GetInvalidFileNameChars();
            if (parts.Length < 2 || IsSkipped(entryName) || parts.Any(p => p.Trim(' ', '.').Length == 0 || p.IndexOfAny(invalid) >= 0))
                return null;
            return Path.Combine(root, Path.Combine(parts));
        }

        private static List<string> MissingGames(JObject settings)
        {
            List<string> missing = new List<string>();
            foreach (JProperty game in ((JObject)settings["Games"]).Properties())
            {
                string folder = (game.Value as JObject)?["GamePath"]?.ToString();
                bool found = false;
                try
                {
                    found = !string.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder, game.Name + ".exe"));
                }
                catch (ArgumentException)
                {
                }
                if (!found)
                    missing.Add(ProfilesLibrary.FindDisplayName(game.Name));
            }
            return missing;
        }

        // zip dates are kept to 2 seconds
        private static bool IsInPlace(ZipArchiveEntry entry, string target)
        {
            try
            {
                FileInfo existing = new FileInfo(target);
                return existing.Exists && existing.Length == entry.Length && Math.Abs((existing.LastWriteTime - entry.LastWriteTime.LocalDateTime).TotalSeconds) <= 2;
            }
            catch (Exception e) when (IsFileError(e))
            {
                return false;
            }
        }

        // Documents is easy to find and follows a moved or OneDrive Documents folder; the settings folder is the fallback
        private static List<string> SafetyFolders()
        {
            List<string> folders = new List<string>();
            // [Linux fix] Proton's Documents is inside the prefix and is lost with it
            string linux = WineSupport.HostDocuments;
            if (linux != null)
                folders.Add(Path.Combine(linux, SafetyFolder));
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrEmpty(documents))
                folders.Add(Path.Combine(documents, SafetyFolder));
            folders.Add(Path.Combine(SettingsPath, "Backups"));
            return folders;
        }

        // [Linux fix] moves safety copies saved inside the prefix to the Linux user's own Documents, returns how many
        public static int MoveLinuxSafetyCopies(out string target)
        {
            target = null;
            int moved = 0;
            bool failed = false;
            if (WineSupport.HostDocuments == null)
                return 0;

            try
            {
                List<string> folders = SafetyFolders();
                target = folders[0];
                foreach (string old in folders.Skip(1))
                {
                    if (!Directory.Exists(old))
                        continue;
                    foreach (string file in Directory.GetFiles(old, SafetyName + "*" + Extension))
                    {
                        // also true when both are one folder, as with plain Wine's linked Documents
                        string copy = Path.Combine(target, Path.GetFileName(file));
                        if (File.Exists(copy))
                            continue;

                        string part = copy + PartEnding;
                        try
                        {
                            Directory.CreateDirectory(target);
                            DeletePart(part);
                            DateTime written = File.GetLastWriteTimeUtc(file);
                            File.Copy(file, part, false);
                            // a read-only source would make a read-only copy
                            File.SetAttributes(part, FileAttributes.Normal);
                            File.SetLastWriteTimeUtc(part, written);
                            if (new FileInfo(part).Length != new FileInfo(file).Length)
                                throw new IOException("the copy is not complete");
                            File.Move(part, copy);
                        }
                        catch (Exception e) when (IsFileError(e))
                        {
                            DeletePart(part);
                            if (!failed)
                                App.Logger.Log("Linux: could not move {0} to {1} ({2}), so it stays where it is", file, target, e.Message);
                            failed = true;
                            continue;
                        }
                        TryDelete(file);
                        if (!File.Exists(file))
                            moved++;
                    }
                }
            }
            catch (Exception e) when (IsFileError(e))
            {
                App.Logger.Log("Linux: could not look for older safety copies ({0})", e.Message);
            }
            return moved;
        }

        private static void DeletePart(string part)
        {
            try
            {
                if (File.Exists(part))
                {
                    File.SetAttributes(part, FileAttributes.Normal);
                    File.Delete(part);
                }
            }
            catch (Exception e) when (IsFileError(e))
            {
            }
        }

        private static string linuxFolder;

        // [Linux fix] under Wine the dialog starts in the Linux user's own Documents, then where the last one ended
        private static bool Show(FileDialog dialog)
        {
            if (!WineSupport.IsWine)
                return dialog.ShowDialog() == true;

            string start = linuxFolder ?? WineSupport.HostDocuments;
            if (start != null && Directory.Exists(start))
                dialog.InitialDirectory = start;
            if (dialog.ShowDialog() != true)
                return false;
            linuxFolder = Path.GetDirectoryName(dialog.FileName);
            return true;
        }

        // [Linux fix] false when the player would rather not save inside the prefix
        private static bool OutsidePrefix(string path, string title)
        {
            if (!WineSupport.IsWine || !WineSupport.IsInPrefix(Path.GetDirectoryName(path)))
                return true;

            string documents = WineSupport.HostDocuments;
            string text = "That folder is inside the Wine or Proton prefix Frosty runs in. If that prefix is ever deleted or replaced, this file is gone with it.\r\n\r\n"
                + ((documents != null && Directory.Exists(documents)) ? $"A safer place among your own Linux files is:\r\n{documents}" : "Your own Linux files are usually on the Z: drive.")
                + "\r\n\r\nSave it here anyway?\r\n\r\nNo saves nothing, so you can start again and pick another folder.";
            return FrostyMessageBox.Show(text, title, MessageBoxButton.YesNo) == MessageBoxResult.Yes;
        }

        // the file it was saved as, or null with the reason
        private static string SaveSafetyCopy(string name, out string problem)
        {
            problem = null;
            foreach (string folder in SafetyFolders())
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    string path = Path.Combine(folder, name);
                    Write(path, false, new List<ModFile>(), new List<string>(), null, CancellationToken.None);

                    // only its own copies: the player may keep backups in this folder too
                    // recent ones all stay, so a run of restores can't push out the copy from before the first one
                    DateTime recent = DateTime.UtcNow.AddDays(-SafetyDaysKept);
                    foreach (FileInfo old in new DirectoryInfo(folder).GetFiles(SafetyName + "*" + Extension).OrderByDescending(f => f.LastWriteTimeUtc).Skip(SafetyCopiesKept).Where(f => f.LastWriteTimeUtc < recent))
                        TryDelete(old.FullName);
                    return path;
                }
                catch (Exception e) when (IsFileError(e))
                {
                    problem = problem ?? e.Message;
                }
            }
            return null;
        }

        // any other Mod Manager or Editor shares the settings folder, whichever folder it runs from
        private static string OtherFrostyRunning()
        {
            int self = Process.GetCurrentProcess().Id;
            foreach (string name in new[] { "FrostyEditor", "FrostyModManager" })
            {
                foreach (Process process in Process.GetProcessesByName(name))
                {
                    using (process)
                    {
                        if (process.Id != self)
                            return (name == "FrostyEditor") ? "the Editor" : "the other Universal Frosty Mod Manager (it may be waiting in the background for a game to close)";
                    }
                }
            }
            return null;
        }

        #endregion

        #region -- Keys --

        public const string KeyExtension = ".frostykeys";

        private const string KeyManifestName = "frosty_keys.json";
        private const string KeyBackupType = "FrostyKeyBackup";
        private const string KeysFolder = "Keys/";
        private const string KeyEnding = ".key";
        private const string KeyFilter = "Frosty key backup (*" + KeyExtension + ")|*" + KeyExtension;
        private const string KeyBackupTitle = "Back Up Keys";
        private const string KeyRestoreTitle = "Restore Keys";
        private const int MaxKeySize = 1024 * 1024;

        private class KeyManifest
        {
            public string Type { get; set; }
            public int Format { get; set; }
            public DateTime Created { get; set; }
            public string Frosty { get; set; }
            public List<string> Keys { get; set; } = new List<string>();
        }

        // a game's key is read from the folder Frosty runs in
        private static string KeyFolder => Path.GetFullPath(".");

        public static void BackUpKeys()
        {
            string folder = KeyFolder;
            List<string> keys;
            try
            {
                keys = Directory.GetFiles(folder, "*" + KeyEnding).Where(f => f.EndsWith(KeyEnding, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch (Exception e) when (IsFileError(e))
            {
                FrostyMessageBox.Show($"The Frosty folder couldn't be read:\r\n{e.Message}", KeyBackupTitle);
                return;
            }

            if (keys.Count == 0)
            {
                FrostyMessageBox.Show($"There are no key files to back up in\r\n{folder}\r\n\r\nOnly some games need one, like Dragon Age: The Veilguard.", KeyBackupTitle);
                return;
            }

            string text = $"A key backup holds the decryption key files from your Frosty folder:\r\n{string.Join("\r\n", keys.Select(Path.GetFileName))}\r\n\r\n"
                + "Read this first:\r\n"
                + "- Never share this file or upload it anywhere. Anyone who gets it has your keys.\r\n"
                + "- Keeping a copy of these keys is your own responsibility, and so is whether it's legal where you live.\r\n"
                + "- Keep it somewhere private that only you can get to, like a USB stick.\r\n\r\n"
                + "Next you pick its name and where to save it.\r\n\r\nContinue?";
            if (FrostyMessageBox.Show(text, KeyBackupTitle, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;

            SaveFileDialog dialog = new SaveFileDialog
            {
                Title = KeyBackupTitle,
                Filter = KeyFilter,
                DefaultExt = KeyExtension,
                AddExtension = true,
                FileName = $"Frosty Key Backup {DateTime.Now:yyyy-MM-dd}"
            };
            if (!Show(dialog))
                return;

            string path = dialog.FileName;
            if (!OutsidePrefix(path, KeyBackupTitle))
                return;
            string part = path + PartEnding;
            try
            {
                using (FileStream file = new FileStream(part, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                using (ZipArchive zip = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    KeyManifest manifest = new KeyManifest { Type = KeyBackupType, Format = FormatVersion, Created = DateTime.Now, Frosty = Frosty.Core.App.Version };
                    foreach (string key in keys)
                    {
                        using (FileStream stream = OpenShared(key))
                            Add(zip, KeysFolder + Path.GetFileName(key), stream, File.GetLastWriteTime(key), null, CancellationToken.None);
                        manifest.Keys.Add(Path.GetFileName(key));
                    }

                    using (Stream stream = zip.CreateEntry(KeyManifestName, CompressionLevel.Optimal).Open())
                    {
                        byte[] json = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(manifest, Formatting.Indented));
                        stream.Write(json, 0, json.Length);
                    }
                }

                if (File.Exists(path))
                    File.Delete(path);
                File.Move(part, path);
            }
            catch (Exception e) when (IsFileError(e))
            {
                TryDelete(part);
                FrostyMessageBox.Show($"The key backup couldn't be saved:\r\n{e.Message}\r\n\r\nNo file was saved.", KeyBackupTitle);
                return;
            }

            // the path and the key names stay out of the log, which people post when asking for help
            App.Logger.Log("Key backup saved");
            FrostyMessageBox.Show($"Key backup saved, {Count(keys.Count, "key")}:\r\n{path}\r\n\r\nDon't share this file with anyone.", KeyBackupTitle);
        }

        public static void RestoreKeys()
        {
            OpenFileDialog dialog = new OpenFileDialog { Title = KeyRestoreTitle, Filter = KeyFilter + "|All files (*.*)|*.*" };
            if (Show(dialog))
                RestoreKeys(dialog.FileName);
        }

        private static void RestoreKeys(string path)
        {
            string fileName = Path.GetFileName(path);
            string folder = KeyFolder;
            Dictionary<string, byte[]> keys = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            KeyManifest manifest = null;
            bool otherBackup = false;
            try
            {
                using (FileStream file = OpenShared(path))
                using (ZipArchive zip = new ZipArchive(file, ZipArchiveMode.Read))
                {
                    string json = ReadText(zip.GetEntry(KeyManifestName));
                    otherBackup = json == null && zip.GetEntry(ManifestName) != null;
                    if (json != null)
                        manifest = JsonConvert.DeserializeObject<KeyManifest>(json);

                    if (manifest != null && manifest.Type == KeyBackupType && manifest.Format <= FormatVersion)
                    {
                        foreach (ZipArchiveEntry entry in zip.Entries)
                        {
                            string name = KeyName(entry);
                            if (name == null)
                                continue;
                            using (MemoryStream bytes = new MemoryStream())
                            using (Stream source = entry.Open())
                            {
                                source.CopyTo(bytes);
                                keys[name] = bytes.ToArray();
                            }
                        }
                    }
                }
            }
            catch (Exception e) when (IsFileError(e) || e is JsonException)
            {
                FrostyMessageBox.Show($"{fileName} is not a Frosty key backup, or the file is damaged.\r\n\r\nNothing was changed.", KeyRestoreTitle);
                return;
            }

            if (otherBackup)
            {
                FrostyMessageBox.Show($"{fileName} is a settings backup, with no keys in it. Use Restore From Backup for it.\r\n\r\nNothing was changed.", KeyRestoreTitle);
                return;
            }
            if (manifest == null || manifest.Type != KeyBackupType)
            {
                FrostyMessageBox.Show($"{fileName} is not a Frosty key backup.\r\n\r\nNothing was changed.", KeyRestoreTitle);
                return;
            }
            if (manifest.Format > FormatVersion)
            {
                FrostyMessageBox.Show($"{fileName} was made by a newer Frosty ({manifest.Frosty}). Update Frosty to restore it.\r\n\r\nNothing was changed.", KeyRestoreTitle);
                return;
            }
            if (keys.Count == 0)
            {
                FrostyMessageBox.Show($"{fileName} has no keys in it.\r\n\r\nNothing was changed.", KeyRestoreTitle);
                return;
            }

            List<string> added = new List<string>();
            List<string> replaced = new List<string>();
            List<string> same = new List<string>();
            foreach (string name in keys.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            {
                byte[] current = null;
                try
                {
                    string target = Path.Combine(folder, name);
                    if (File.Exists(target))
                        current = File.ReadAllBytes(target);
                }
                catch (Exception e) when (IsFileError(e))
                {
                    current = new byte[0];
                }

                if (current == null)
                    added.Add(name);
                else if (current.SequenceEqual(keys[name]))
                    same.Add(name);
                else
                    replaced.Add(name);
            }

            if (added.Count == 0 && replaced.Count == 0)
            {
                FrostyMessageBox.Show($"You already have the same {((same.Count == 1) ? "key" : "keys")} as this backup:\r\n{string.Join("\r\n", same)}\r\n\r\nNothing was changed.", KeyRestoreTitle);
                return;
            }

            StringBuilder text = new StringBuilder($"Restore the keys from this backup?\r\n\r\nKey backup from {manifest.Created:f}, made with Frosty {manifest.Frosty}.\r\n\r\nThey go into your Frosty folder:\r\n{folder}\r\n");
            foreach (string name in added)
                text.Append($"\r\n{name}");
            foreach (string name in replaced)
                text.Append($"\r\n{name} (REPLACES the key you have now)");
            foreach (string name in same)
                text.Append($"\r\n{name} (you have the same one, left alone)");
            if (replaced.Count > 0)
                text.Append("\r\n\r\nA key that is replaced is kept next to it with .old added to its name, so you can put it back by hand. If a game stops loading after this, the key in the backup was wrong for it.");
            if (FrostyMessageBox.Show(text.ToString(), KeyRestoreTitle, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;

            int restored = 0;
            List<string> failed = new List<string>();
            foreach (string name in added.Concat(replaced))
            {
                string target = Path.Combine(folder, name);
                string temp = target + ".restoring";
                try
                {
                    File.WriteAllBytes(temp, keys[name]);
                    if (File.Exists(target))
                    {
                        File.Copy(target, target + ".old", true);
                        File.Delete(target);
                    }
                    File.Move(temp, target);
                    restored++;
                }
                catch (Exception e) when (IsFileError(e))
                {
                    TryDelete(temp);
                    failed.Add($"{name} ({e.Message})");
                }
            }

            App.Logger.Log("Keys restored from a key backup: {0}", restored);
            string result = (restored > 0) ? $"{Count(restored, "key")} restored. Frosty uses {((restored == 1) ? "it" : "them")} the next time the game is loaded." : "No keys were restored.";
            if (failed.Count > 0)
                result += $"\r\n\r\nThese couldn't be written:\r\n{Shown(failed)}";
            FrostyMessageBox.Show(result, KeyRestoreTitle);
        }

        // null for anything that is not a plain .key file in the Keys folder
        private static string KeyName(ZipArchiveEntry entry)
        {
            if (!entry.FullName.StartsWith(KeysFolder, StringComparison.OrdinalIgnoreCase) || entry.Length == 0 || entry.Length > MaxKeySize)
                return null;

            string name = entry.FullName.Substring(KeysFolder.Length);
            bool plain = name.Length > KeyEnding.Length && name.EndsWith(KeyEnding, StringComparison.OrdinalIgnoreCase) && name.IndexOf('/') < 0 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.Trim(' ', '.').Length > 0;
            return plain ? name : null;
        }

        #endregion

        private static bool IsSkipped(string name) => skippedEndings.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));

        private static bool IsFileError(Exception e) => e is IOException || e is UnauthorizedAccessException || e is NotSupportedException || e is InvalidDataException || e is ArgumentException || e is System.Security.SecurityException;

        private static FileStream OpenShared(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        private static string ReadText(ZipArchiveEntry entry)
        {
            if (entry == null)
                return null;
            using (StreamReader reader = new StreamReader(entry.Open(), Encoding.UTF8))
                return reader.ReadToEnd();
        }

        private static bool IsInside(string path, string folder)
        {
            string full = Path.GetFullPath(path);
            string start = folder.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            return full.StartsWith(start, StringComparison.OrdinalIgnoreCase);
        }

        // false after telling the player the drive can't take it; network paths aren't checked
        private static bool HasRoom(string path, long bytes, bool oneFile, string title)
        {
            try
            {
                DriveInfo drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path)));
                if (oneFile && bytes > Fat32Limit && string.Equals(drive.DriveFormat, "FAT32", StringComparison.OrdinalIgnoreCase))
                {
                    FrostyMessageBox.Show($"Drive {drive.Name} is formatted as FAT32, which can't hold a file over 4 GB, and this backup is about {SizeText(bytes)}.\r\n\r\nPick another drive, or reformat that one as exFAT or NTFS (reformatting erases it).", title);
                    return false;
                }
                if (drive.AvailableFreeSpace < bytes + 16 * 1024 * 1024)
                {
                    FrostyMessageBox.Show($"Drive {drive.Name} has {SizeText(drive.AvailableFreeSpace)} free, and this needs about {SizeText(bytes)}.\r\n\r\nFree up some space or pick another drive.", title);
                    return false;
                }
            }
            catch (Exception e) when (IsFileError(e))
            {
            }
            return true;
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception e) when (IsFileError(e))
            {
            }
        }

        private static string Shown(List<string> files) => string.Join("\r\n", files.Take(5)) + ((files.Count > 5) ? $"\r\n...and {files.Count - 5} more" : "");

        private static string Count(int number, string what) => $"{number:N0} {what}{((number == 1) ? "" : "s")}";

        private static string SizeText(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024)
                return $"{bytes / (1024.0 * 1024 * 1024):0.0} GB";
            if (bytes >= 1024 * 1024)
                return $"{bytes / (1024.0 * 1024):0.0} MB";
            return $"{Math.Max(1, bytes / 1024)} KB";
        }
    }
}
