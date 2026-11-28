using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Frosty.ModSupport
{
    // [DAI fix] Diagnostic Logging: checks run on every launch that ModData's links open and the files Frosty rewrote read back
    public static class ModDataDiagnostics
    {
        public static void CheckLinks(string modDataPath)
        {
            List<FileInfo> fileLinks = new List<FileInfo>();
            List<DirectoryInfo> folderLinks = new List<DirectoryInfo>();

            Stack<DirectoryInfo> folders = new Stack<DirectoryInfo>();
            folders.Push(new DirectoryInfo(modDataPath));
            while (folders.Count > 0)
            {
                foreach (FileSystemInfo item in folders.Pop().EnumerateFileSystemInfos())
                {
                    bool link = item.Attributes.HasFlag(FileAttributes.ReparsePoint);
                    if (item is DirectoryInfo folder)
                    {
                        if (link)
                            folderLinks.Add(folder);
                        else
                            folders.Push(folder);
                    }
                    else if (link)
                        fileLinks.Add((FileInfo)item);
                }
            }

            DiagnosticLog.Log($"Link check: {fileLinks.Count} file link(s) and {folderLinks.Count} folder link(s) in {modDataPath}; {DescribeSymlinkEvaluation()}");
            if (fileLinks.Count + folderLinks.Count == 0)
                return;

            Stopwatch timer = Stopwatch.StartNew();
            List<string> failed = new List<string>();
            int opened = 0;
            int checkedCount = 0;

            foreach (DirectoryInfo folder in folderLinks)
            {
                checkedCount++;
                try
                {
                    Directory.EnumerateFileSystemEntries(folder.FullName).Any();
                    opened++;
                }
                catch (Exception e)
                {
                    failed.Add($"{folder.FullName} -> {ReadLinkTarget(folder.FullName)}: {Describe(e)}");
                }
            }

            // the samples show where the links really lead, which also proves they can be read
            HashSet<int> samples = new HashSet<int> { 0, fileLinks.Count / 2, fileLinks.Count - 1 };
            for (int i = 0; i < fileLinks.Count; i++)
            {
                if (timer.Elapsed.TotalSeconds > 15)
                    break;

                string path = fileLinks[i].FullName;
                checkedCount++;
                try
                {
                    using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.None))
                    {
                        byte[] buffer = new byte[16];
                        int read = stream.Read(buffer, 0, buffer.Length);
                        opened++;
                        if (samples.Contains(i))
                            DiagnosticLog.Log($"  link {path} -> {GetFinalPath(stream.SafeFileHandle) ?? ReadLinkTarget(path)} opens ({DiagnosticLog.Size(stream.Length)}, read {read} bytes)");
                    }
                }
                catch (Exception e)
                {
                    failed.Add($"{path} -> {ReadLinkTarget(path)}: {Describe(e)}");
                }
            }

            int total = fileLinks.Count + folderLinks.Count;
            string partial = (checkedCount < total) ? $" (stopped after {checkedCount} of {total}, time limit)" : "";
            DiagnosticLog.Log($"Link check: {opened} of {checkedCount} links opened in {timer.Elapsed.TotalSeconds:0.0}s{partial}{(failed.Count == 0 ? ", no errors" : $", {failed.Count} FAILED")}");
            for (int i = 0; i < failed.Count; i++)
            {
                if (i < 10)
                    DiagnosticLog.Log("  could not open " + failed[i]);
                else
                    DiagnosticLog.Detail("  could not open " + failed[i]);
            }
        }

        // layout.toc and initfs_win32 are rewritten from the game's own copies, so both are read back and compared
        public static void CheckRewrittenFiles(FileSystemManager fs, string modDataPath)
        {
            string root = Path.GetFullPath(modDataPath).TrimEnd('\\', '/') + "\\";
            List<FileInfo> files = new List<FileInfo>();

            Stack<DirectoryInfo> folders = new Stack<DirectoryInfo>();
            folders.Push(new DirectoryInfo(root));
            while (folders.Count > 0)
            {
                foreach (FileSystemInfo item in folders.Pop().EnumerateFileSystemInfos())
                {
                    if (item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        continue;
                    if (item is DirectoryInfo folder)
                        folders.Push(folder);
                    else if (item.Name.Equals("layout.toc", StringComparison.OrdinalIgnoreCase) || item.Name.Equals("initfs_win32", StringComparison.OrdinalIgnoreCase))
                        files.Add((FileInfo)item);
                }
            }

            if (files.Count == 0)
            {
                DiagnosticLog.Log("Rewritten files: no layout.toc or initfs_win32 in ModData");
                return;
            }

            foreach (FileInfo modded in files)
            {
                string relative = modded.FullName.Substring(root.Length);
                string original = Path.Combine(fs.BasePath, relative);
                if (!File.Exists(original))
                    original = fs.ResolvePath(modded.Name);

                try
                {
                    CompareRewrittenFile(fs, modded.FullName, relative, original);
                }
                catch (Exception e)
                {
                    DiagnosticLog.Log($"Rewritten file {relative}: check failed: {e.Message}");
                }
            }
        }

        private static void CompareRewrittenFile(FileSystemManager fs, string modded, string relative, string original)
        {
            if (string.IsNullOrEmpty(original) || !File.Exists(original))
            {
                DiagnosticLog.Log($"Rewritten file {relative}: {DiagnosticLog.Size(new FileInfo(modded).Length)}, the game's own copy wasn't found to compare with");
                return;
            }

            byte[] moddedBytes = File.ReadAllBytes(modded);
            byte[] originalBytes = File.ReadAllBytes(original);
            string sizes = $"Frosty's {DiagnosticLog.Size(moddedBytes.Length)}, game's {DiagnosticLog.Size(originalBytes.Length)} ({original})";
            if (Hash(moddedBytes) == Hash(originalBytes))
            {
                DiagnosticLog.Log($"Rewritten file {relative}: identical to the game's ({sizes})");
                return;
            }

            DiagnosticLog.Log($"Rewritten file {relative}: {sizes}; header: Frosty's is {DescribeHeader(moddedBytes)}; the game's is {DescribeHeader(originalBytes)}");

            DbObject moddedDb = Read(fs, moddedBytes, out string moddedError);
            DbObject originalDb = Read(fs, originalBytes, out string originalError);
            if (moddedDb == null || originalDb == null)
            {
                DiagnosticLog.Log($"  read back: Frosty's {moddedError ?? "OK"}, game's {originalError ?? "OK"}");
                return;
            }

            if (Path.GetFileName(relative).Equals("initfs_win32", StringComparison.OrdinalIgnoreCase))
                CompareInitFs(fs, moddedDb, originalDb);
            else
                CompareLayout(moddedDb, originalDb);
        }

        private static void CompareLayout(DbObject modded, DbObject original)
        {
            DiagnosticLog.Log($"  read back OK; head: Frosty's {modded.GetValue<int>("head")}, game's {original.GetValue<int>("head")}; superBundles: Frosty's {modded.GetValue<DbObject>("superBundles")?.Count}, game's {original.GetValue<DbObject>("superBundles")?.Count}");
            DiagnosticLog.Log("  " + CompareKeys(modded, original));
        }

        private static void CompareInitFs(FileSystemManager fs, DbObject modded, DbObject original)
        {
            DiagnosticLog.Log($"  read back OK; outer {CompareKeys(modded, original)}");

            Dictionary<string, byte[]> moddedFiles = ReadInitFsFiles(fs, modded, out string moddedError);
            Dictionary<string, byte[]> originalFiles = ReadInitFsFiles(fs, original, out string originalError);
            if (moddedFiles == null || originalFiles == null)
            {
                DiagnosticLog.Log($"  file list: Frosty's {moddedError ?? "OK"}, game's {originalError ?? "OK"}");
                return;
            }

            List<string> onlyModded = moddedFiles.Keys.Except(originalFiles.Keys).ToList();
            List<string> onlyOriginal = originalFiles.Keys.Except(moddedFiles.Keys).ToList();
            List<string> changed = moddedFiles.Keys.Intersect(originalFiles.Keys).Where(k => Hash(moddedFiles[k]) != Hash(originalFiles[k])).ToList();
            DiagnosticLog.Log($"  files inside: Frosty's {moddedFiles.Count}, game's {originalFiles.Count}; changed {changed.Count}{List(changed)}; only in Frosty's {onlyModded.Count}{List(onlyModded)}; only in the game's {onlyOriginal.Count}{List(onlyOriginal)}");
        }

        private static Dictionary<string, byte[]> ReadInitFsFiles(FileSystemManager fs, DbObject initfs, out string error)
        {
            error = null;
            try
            {
                byte[] buffer = initfs.GetValue<byte[]>("encrypted");
                if (buffer != null)
                {
                    byte[] key = KeyManager.Instance.GetKey("Key1");
                    if (key == null)
                    {
                        error = "encrypted, and no key is loaded";
                        return null;
                    }

                    // decrypted the same way FileSystemManager does
                    buffer = (byte[])buffer.Clone();
                    using (Aes aes = Aes.Create())
                    using (ICryptoTransform decryptor = aes.CreateDecryptor(key, key))
                    using (CryptoStream cryptoStream = new CryptoStream(new MemoryStream(buffer), decryptor, CryptoStreamMode.Read))
                        cryptoStream.Read(buffer, 0, buffer.Length);

                    using (DbReader reader = new DbReader(new MemoryStream(buffer), fs.CreateDeobfuscator()))
                        initfs = reader.ReadDbObject();
                }

                Dictionary<string, byte[]> files = new Dictionary<string, byte[]>();
                foreach (DbObject stub in initfs)
                {
                    DbObject file = stub.GetValue<DbObject>("$file");
                    string name = file?.GetValue<string>("name");
                    if (name != null && !files.ContainsKey(name))
                        files.Add(name, file.GetValue<byte[]>("payload") ?? new byte[0]);
                }
                return files;
            }
            catch (Exception e)
            {
                error = "could not be decrypted or read: " + e.Message;
                return null;
            }
        }

        private static DbObject Read(FileSystemManager fs, byte[] data, out string error)
        {
            error = null;
            try
            {
                using (DbReader reader = new DbReader(new MemoryStream(data), fs.CreateDeobfuscator()))
                {
                    DbObject obj = reader.ReadDbObject();
                    if (obj == null)
                        error = "empty or not a Frostbite database file";
                    return obj;
                }
            }
            catch (Exception e)
            {
                error = "could not be read: " + e.Message;
                return null;
            }
        }

        private static string CompareKeys(DbObject modded, DbObject original)
        {
            List<string> moddedKeys = modded.EnumerateKeys().ToList();
            List<string> originalKeys = original.EnumerateKeys().ToList();
            if (moddedKeys.Count == 0 && originalKeys.Count == 0)
                return $"list: Frosty's {modded.Count} entries, game's {original.Count}";

            List<string> different = new List<string>();

            using (DbWriter writer = new DbWriter(new MemoryStream()))
            {
                foreach (string key in moddedKeys.Intersect(originalKeys))
                {
                    if (Hash(writer.WriteDbObject(key, modded.GetRawValue(key))) != Hash(writer.WriteDbObject(key, original.GetRawValue(key))))
                        different.Add(key);
                }
            }

            List<string> onlyModded = moddedKeys.Except(originalKeys).ToList();
            List<string> onlyOriginal = originalKeys.Except(moddedKeys).ToList();
            return $"keys: {string.Join(", ", originalKeys)}; different in Frosty's: {(different.Count > 0 ? string.Join(", ", different) : "none")}; only in Frosty's: {(onlyModded.Count > 0 ? string.Join(", ", onlyModded) : "none")}; only in the game's: {(onlyOriginal.Count > 0 ? string.Join(", ", onlyOriginal) : "none")}";
        }

        // 0x22C byte header: magic, then a signature, then (DAI and other old games) an obfuscation key
        private static string DescribeHeader(byte[] data)
        {
            if (data.Length < 0x22C)
                return "none";

            uint magic = BitConverter.ToUInt32(data, 0);
            if (magic != 0x01CED100 && magic != 0x03CED100)
                return "none";

            bool blank = true;
            for (int i = 4; i < 0x22C && blank; i++)
                blank = data[i] == 0;
            return $"0x{magic:X8} {(blank ? "with a blank signature" : "with a signature")}";
        }

        private static string List(List<string> names)
        {
            if (names.Count == 0)
                return "";
            return " (" + string.Join(", ", names.Take(10)) + (names.Count > 10 ? ", ..." : "") + ")";
        }

        private static string Hash(byte[] data)
        {
            using (SHA1 sha1 = SHA1.Create())
                return Convert.ToBase64String(sha1.ComputeHash(data));
        }

        private static string Describe(Exception e) => $"{e.Message.Trim()} (0x{e.HResult:X8})";

        // the fsutil "SymlinkEvaluation" settings; remote links are off by default in Windows
        private static string DescribeSymlinkEvaluation()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\FileSystem"))
                {
                    string[] names = { "SymlinkLocalToLocalEvaluation", "SymlinkLocalToRemoteEvaluation", "SymlinkRemoteToLocalEvaluation", "SymlinkRemoteToRemoteEvaluation" };
                    return "Windows link settings: " + string.Join(", ", names.Select(n => $"{n.Replace("Symlink", "").Replace("Evaluation", "")}={key?.GetValue(n) ?? "default"}"));
                }
            }
            catch (Exception e)
            {
                return "Windows link settings unknown: " + e.Message;
            }
        }

        private const uint OpenReparsePoint = 0x00200000;
        private const uint BackupSemantics = 0x02000000;
        private const uint FsctlGetReparsePoint = 0x000900A8;
        private const uint SymlinkTag = 0xA000000C;
        private const uint MountPointTag = 0xA0000003;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle handle, uint code, IntPtr inBuffer, int inSize, byte[] outBuffer, int outSize, out int returned, IntPtr overlapped);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder path, int size, int flags);

        private static string GetFinalPath(SafeFileHandle handle)
        {
            StringBuilder path = new StringBuilder(1024);
            int length = GetFinalPathNameByHandle(handle, path, path.Capacity, 0);
            if (length <= 0 || length >= path.Capacity)
                return null;
            string result = path.ToString();
            return result.StartsWith(@"\\?\UNC\") ? @"\\" + result.Substring(8) : result.StartsWith(@"\\?\") ? result.Substring(4) : result;
        }

        // where the link points, read from the link itself, so it works even when the target can't be opened
        private static string ReadLinkTarget(string path)
        {
            try
            {
                using (SafeFileHandle handle = CreateFile(path, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, OpenReparsePoint | BackupSemantics, IntPtr.Zero))
                {
                    if (handle.IsInvalid)
                        return $"(link target unreadable, error {Marshal.GetLastWin32Error()})";

                    byte[] buffer = new byte[16 * 1024];
                    if (!DeviceIoControl(handle, FsctlGetReparsePoint, IntPtr.Zero, 0, buffer, buffer.Length, out int _, IntPtr.Zero))
                        return $"(link target unreadable, error {Marshal.GetLastWin32Error()})";

                    uint tag = BitConverter.ToUInt32(buffer, 0);
                    if (tag != SymlinkTag && tag != MountPointTag)
                        return $"(not a symbolic link, reparse tag 0x{tag:X8})";

                    int printOffset = BitConverter.ToUInt16(buffer, 12);
                    int printLength = BitConverter.ToUInt16(buffer, 14);
                    int pathStart = (tag == SymlinkTag) ? 20 : 16;
                    bool relative = tag == SymlinkTag && (BitConverter.ToUInt32(buffer, 16) & 1) != 0;
                    string target = Encoding.Unicode.GetString(buffer, pathStart + printOffset, printLength);
                    if (target.Length == 0)
                    {
                        int substituteOffset = BitConverter.ToUInt16(buffer, 8);
                        int substituteLength = BitConverter.ToUInt16(buffer, 10);
                        target = Encoding.Unicode.GetString(buffer, pathStart + substituteOffset, substituteLength);
                    }
                    return target + (relative ? " (relative)" : "");
                }
            }
            catch (Exception e)
            {
                return "(link target unreadable: " + e.Message + ")";
            }
        }
    }
}
