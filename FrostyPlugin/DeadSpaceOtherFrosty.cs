using Frosty.Controls;
using FrostySdk;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;

namespace Frosty.Core
{
    // [DS fix] other Frosty versions for Dead Space leave files in the game folder that load mods in a normal launch, or put mods into the game's own Data folder
    public static class DeadSpaceOtherFrosty
    {
        public const string CheckKey = "DeadSpaceCheckOtherFrosty";
        public const string FilesNoAskKey = "DeadSpaceOtherFrostyFilesNoAsk";
        public const string DataNoAskKey = "DeadSpaceOtherFrostyDataNoAsk";
        private const string RebuildKey = "DeadSpaceRebuildAfterRepair";

        private const string Title = "Dead Space: Other Frosty Version";
        private const string BackupFolderName = "DSBackup";
        private const string BackupManifestName = "frosty_hashes.txt";
        private const uint TocMagic = 0x01CED100;
        private const int TocHeaderSize = 0x22C;
        private const long AsiLoaderSize = 7478072;
        private const string AsiLoaderMd5 = "ee7e009ffcd5a7a89376341711958fb6";

        public enum Result { Continue, CloseFrosty, RebuildCache }

        private class Leftover
        {
            public string Name;
            public string NewText; // null = move the whole file
        }

        public static bool Enabled => Config.Get<bool>(CheckKey, true, ConfigScope.Game);

        // runs before the cache loads, so a cache built from modded game files can still be rebuilt
        public static Result CheckOnLoad(string gamePath)
        {
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace) || !Enabled || string.IsNullOrEmpty(gamePath) || !Directory.Exists(gamePath))
                return Result.Continue;

            try
            {
                CheckFiles(gamePath);

                if (HasModdedData(gamePath, out string backup))
                    return WarnModdedData(gamePath, backup);

                if (Config.Get<bool>(RebuildKey, false, ConfigScope.Game))
                {
                    ForceModDataRebuild(gamePath);
                    Config.Add(RebuildKey, false, ConfigScope.Game);
                    Config.Save();
                    App.Logger.Log("Dead Space's game files no longer have mods in them, rebuilding the cache and ModData");
                    return Result.RebuildCache;
                }
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Could not check Dead Space's game folder for other Frosty versions: " + e.Message);
            }
            return Result.Continue;
        }

        // files that must never be linked into ModData, with paths relative to the game folder
        public static bool SkipFile(string gamePath, string relative)
        {
            if (!Enabled || relative.IndexOfAny(new[] { '\\', '/' }) >= 0)
                return false;

            string path = Path.Combine(gamePath, relative);
            try
            {
                switch (relative.ToLowerInvariant())
                {
                    case "dpapi.dll": return IsProxyDpapi(path);
                    case "datapath":
                    case "datapath.old": return IsDataPathFile(path);
                    case "global.ini": return ReadOverloadIni(path, out string rest) && rest == null;
                    default: return false;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                DiagnosticLog.Log($"Dead Space: could not read {path}: {e.Message}");
                return false;
            }
        }

        public static bool SkipFolder(string name) => Enabled && name.Equals(BackupFolderName, StringComparison.OrdinalIgnoreCase);

        // left in ModData by a fork that linked them there, or linked by an older build of this one
        public static void RemoveFromModData(string modDataPath)
        {
            if (!Enabled || !Directory.Exists(modDataPath))
                return;

            foreach (string name in new[] { "dpapi.dll", "datapath", "datapath.old", "global.ini" })
            {
                string path = Path.Combine(modDataPath, name);
                try
                {
                    if (!File.Exists(path) || !SkipFile(modDataPath, name))
                        continue;
                    FileInfo fi = new FileInfo(path);
                    if (fi.Attributes.HasFlag(FileAttributes.ReadOnly))
                        fi.Attributes &= ~FileAttributes.ReadOnly;
                    fi.Delete();
                    App.Logger.Log($"Removed {name} from ModData, it came from another Frosty version");
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    App.Logger.LogWarning($"Could not remove {name} from ModData: {e.Message}");
                }
            }
        }

        private static void CheckFiles(string gamePath)
        {
            List<Leftover> found = FindLeftovers(gamePath);
            if (found.Count == 0)
                return;

            App.Logger.Log("Files from another Frosty version in Dead Space's game folder: " + string.Join(", ", found.Select(f => f.Name)));
            if (Config.Get<bool>(FilesNoAskKey, false, ConfigScope.Game))
                return;

            string list = string.Join("\r\n", found.Select(f => f.NewText == null ? "  " + f.Name : $"  {f.Name} (only its OverloadFromFolder line is removed)"));
            bool dontAsk = false;
            MessageBoxResult answer = FrostyMessageBox.Show(
                $"Files from another Frosty version for Dead Space were found in the game folder:\r\n\r\n{list}\r\n\r\n" +
                "They make a normal Steam or EA app launch load mods from ModData, and that launch can crash after a game update. This Frosty doesn't use them and never loads them.\r\n\r\n" +
                "Move them to a backup folder in Frosty's folder? You can put them back from there.",
                Title, MessageBoxButton.YesNo, ref dontAsk);

            if (dontAsk)
            {
                Config.Add(FilesNoAskKey, true, ConfigScope.Game);
                Config.Save();
            }
            if (answer == MessageBoxResult.Yes)
                MoveToBackup(gamePath, found);
        }

        private static List<Leftover> FindLeftovers(string gamePath)
        {
            List<Leftover> found = new List<Leftover>();
            if (IsProxyDpapi(Path.Combine(gamePath, "dpapi.dll")))
                found.Add(new Leftover { Name = "dpapi.dll" });
            foreach (string name in new[] { "datapath", "datapath.old" })
            {
                if (IsDataPathFile(Path.Combine(gamePath, name)))
                    found.Add(new Leftover { Name = name });
            }

            if (ReadOverloadIni(Path.Combine(gamePath, "global.ini"), out string rest))
            {
                found.Add(new Leftover { Name = "global.ini", NewText = rest });

                // the ASI loader that fork installed, unless ASI plugins of the user's own still need it
                string winmm = Path.Combine(gamePath, "winmm.dll");
                if (IsForkAsiLoader(winmm) && !HasAsiPlugins(gamePath))
                    found.Add(new Leftover { Name = "winmm.dll" });
            }
            return found;
        }

        private static void MoveToBackup(string gamePath, List<Leftover> found)
        {
            string backup = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Backups", "Dead Space", DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
            List<string> failed = new List<string>();
            foreach (Leftover file in found)
            {
                string source = Path.Combine(gamePath, file.Name);
                try
                {
                    Directory.CreateDirectory(backup);
                    if (file.NewText == null)
                    {
                        File.Move(source, Path.Combine(backup, file.Name));
                    }
                    else
                    {
                        File.Copy(source, Path.Combine(backup, file.Name), true);
                        File.WriteAllText(source, file.NewText);
                    }
                    App.Logger.Log($"Moved {file.Name} from Dead Space's game folder to {backup}");
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    App.Logger.LogWarning($"Could not move {file.Name}: {e.Message}");
                    failed.Add($"  {file.Name}: {e.Message}");
                }
            }

            if (failed.Count == 0)
                FrostyMessageBox.Show($"The files were moved to:\r\n\r\n{backup}\r\n\r\nTo put them back, copy them into the game folder again.", Title);
            else
                FrostyMessageBox.Show($"Some files couldn't be moved. Close the game if it's running and try again, or move them yourself.\r\n\r\n{string.Join("\r\n", failed)}" +
                    (failed.Count < found.Count ? $"\r\n\r\nThe others were moved to:\r\n{backup}" : ""), Title);
        }

        // another Frosty version copies its mods into the game's Data folder
        private static bool HasModdedData(string gamePath, out string backup)
        {
            backup = null;
            string unsigned = FindUnsignedToc(gamePath);
            if (unsigned == null)
                return false;

            // only named in the message, an old backup differs from a clean game too
            backup = FindBackup(gamePath);
            App.Logger.Log($"Dead Space's game files have mods in them, most likely from another Frosty version ({unsigned} isn't the game's original)");
            return true;
        }

        // the other version uses the configured folder when there is one
        private static string FindBackup(string gamePath)
        {
            string gameFolder = Path.GetFullPath(gamePath);
            foreach (string key in new[] { "DS_MM_BackupPath", "DS_BackupPath" })
            {
                string configured = Config.Get<string>(key, "", ConfigScope.Game);
                if (string.IsNullOrWhiteSpace(configured))
                    continue;

                try
                {
                    // players also pick the game folder or Program Files here, so only a folder with the backup's own file list counts
                    string folder = Path.GetFullPath(configured);
                    if (!folder.TrimEnd('\\', '/').Equals(gameFolder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)
                        && File.Exists(Path.Combine(folder, BackupManifestName)) && Directory.Exists(Path.Combine(folder, "Data")))
                        return folder;
                }
                catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException)
                {
                    DiagnosticLog.Log($"Dead Space: could not check the backup path '{configured}': {e.Message}");
                }
            }

            string defaultBackup = Path.Combine(gameFolder, BackupFolderName);
            return Directory.Exists(Path.Combine(defaultBackup, "Data")) ? defaultBackup : null;
        }

        // the game's toc files are signed, Frosty writes them with a blank signature
        private static string FindUnsignedToc(string gamePath)
        {
            string data = Path.Combine(gamePath, "Data");
            if (IsUnsignedToc(Path.Combine(data, "layout.toc")))
                return "layout.toc";

            string win32 = Path.Combine(data, "Win32");
            if (!Directory.Exists(win32))
                return null;

            // streaminginstall can keep a toc for a language that isn't installed, which a repair leaves alone
            IEnumerable<string> tocs = Directory.EnumerateFiles(win32, "*.toc");
            foreach (string folder in Directory.EnumerateDirectories(win32).Where(d => !Path.GetFileName(d).Equals("streaminginstall", StringComparison.OrdinalIgnoreCase)))
                tocs = tocs.Concat(Directory.EnumerateFiles(folder, "*.toc", SearchOption.AllDirectories));

            string unsigned = tocs.FirstOrDefault(IsUnsignedToc);
            return unsigned?.Substring(data.Length).TrimStart('\\', '/');
        }

        // a read error ends the whole check, so a pending rebuild isn't cleared by files nobody could read
        private static bool IsUnsignedToc(string path)
        {
            if (!File.Exists(path))
                return false;

            using (BinaryReader reader = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
            {
                byte[] header = reader.ReadBytes(TocHeaderSize);
                return header.Length == TocHeaderSize && BitConverter.ToUInt32(header, 0) == TocMagic && header.Skip(4).All(b => b == 0);
            }
        }

        private static Result WarnModdedData(string gamePath, string backup)
        {
            // stays set until the game files are clean, then the cache and ModData are rebuilt once
            Config.Add(RebuildKey, true, ConfigScope.Game);
            Config.Save();
            if (Config.Get<bool>(DataNoAskKey, false, ConfigScope.Game))
                return Result.Continue;

            string intro = "Dead Space's game files have mods in them, most likely from another Frosty version.";
            string deleteBackup = "";
            string lastStep = "3";
            if (backup != null)
            {
                bool ownFolder = backup.Equals(Path.Combine(Path.GetFullPath(gamePath), BackupFolderName), StringComparison.OrdinalIgnoreCase);
                intro += $" The other version keeps its backup in:\r\n\r\n{backup}";
                deleteBackup = (ownFolder ? "3. Delete that backup folder." : $"3. Delete the old backup:\r\n    {Path.Combine(backup, "Data")}\r\n    {Path.Combine(backup, BackupManifestName)}\r\n   ") + " Only the other Frosty version uses it.\r\n";
                lastStep = "4";
            }

            bool dontAsk = false;
            MessageBoxResult answer = FrostyMessageBox.Show(
                intro + "\r\n\r\n" +
                "This Frosty builds its cache and ModData from the game files, so those mods would always be on and couldn't be removed here. A normal Steam or EA app launch also stays modded.\r\n\r\n" +
                "To fix it:\r\n" +
                "1. Close Frosty.\r\n" +
                "2. Repair the game. In Steam, right-click Dead Space and choose Properties > Installed Files > Verify integrity of game files. In the EA app, click the three dots on Dead Space and choose Repair.\r\n" +
                deleteBackup +
                lastStep + ". Start Frosty again. It rebuilds its cache and ModData by itself.\r\n\r\n" +
                "Close Frosty now?",
                Title, MessageBoxButton.YesNo, ref dontAsk);

            if (dontAsk)
            {
                Config.Add(DataNoAskKey, true, ConfigScope.Game);
                Config.Save();
            }
            return answer == MessageBoxResult.Yes ? Result.CloseFrosty : Result.Continue;
        }

        // ModData built on modded game files is rebuilt on the next launch
        private static void ForceModDataRebuild(string gamePath)
        {
            string modData = Path.Combine(gamePath, "ModData");
            if (!Directory.Exists(modData))
                return;

            foreach (string pack in Directory.GetDirectories(modData))
            {
                string marker = Path.Combine(pack, "Data", "moddata_version.txt");
                try
                {
                    if (File.Exists(marker))
                        File.Delete(marker);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    App.Logger.LogWarning($"Could not mark {pack} for rebuilding: {e.Message}");
                }
            }
        }

        private static bool IsProxyDpapi(string path)
        {
            FileInfo fi = new FileInfo(path);
            if (!fi.Exists || fi.Length > 4 * 1024 * 1024)
                return false;

            string text = Encoding.ASCII.GetString(File.ReadAllBytes(path));
            return text.IndexOf("system32\\dpapi.", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("datapath", StringComparison.Ordinal) >= 0;
        }

        private static bool IsDataPathFile(string path)
        {
            FileInfo fi = new FileInfo(path);
            return fi.Exists && fi.Length < 4096 && File.ReadAllText(path).IndexOf("ModData", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // true when the ini points the ASI loader's file overload at ModData; rest is the ini without that line, or null if nothing else is in it
        private static bool ReadOverloadIni(string path, out string rest)
        {
            rest = null;
            if (!File.Exists(path) || new FileInfo(path).Length > 64 * 1024)
                return false;

            string[] lines = File.ReadAllLines(path);
            bool found = false;
            List<string> kept = new List<string>();
            foreach (string line in lines)
            {
                string trimmed = line.Trim();
                int equals = trimmed.IndexOf('=');
                if (equals > 0 && trimmed.Substring(0, equals).Trim().Equals("OverloadFromFolder", StringComparison.OrdinalIgnoreCase)
                    && trimmed.Substring(equals + 1).IndexOf("ModData", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    found = true;
                    continue;
                }
                kept.Add(line);
            }

            if (found && kept.Any(l => l.Trim().Length > 0 && !l.Trim().Equals("[FileLoader]", StringComparison.OrdinalIgnoreCase) && !l.Trim().StartsWith(";")))
                rest = string.Join("\r\n", kept) + "\r\n";
            return found;
        }

        private static bool IsForkAsiLoader(string path)
        {
            FileInfo fi = new FileInfo(path);
            if (!fi.Exists || fi.Length != AsiLoaderSize)
                return false;

            using (MD5 md5 = MD5.Create())
            using (FileStream stream = File.OpenRead(path))
                return BitConverter.ToString(md5.ComputeHash(stream)).Replace("-", "").Equals(AsiLoaderMd5, StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasAsiPlugins(string gamePath)
        {
            if (Directory.EnumerateFiles(gamePath, "*.asi").Any() || File.Exists(Path.Combine(gamePath, "winmm.ini")))
                return true;
            foreach (string folder in new[] { "scripts", "plugins" })
            {
                string path = Path.Combine(gamePath, folder);
                if (Directory.Exists(path) && Directory.EnumerateFiles(path, "*.asi", SearchOption.AllDirectories).Any())
                    return true;
            }
            return false;
        }
    }
}
