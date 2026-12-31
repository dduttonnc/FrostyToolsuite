using Frosty.Core;
using FrostySdk;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace FrostyModManager
{
    // [Fork] Delete Cache in the Advanced menu
    public static class CacheTools
    {
        private const string MainEnding = ".cache";
        private const string DataEnding = "_sbdata.cas";
        private static readonly string[] gameCacheEndings = { MainEnding, DataEnding, "_ebxindex.cache", "_typeinfo.cache", "_mvdb.cache", "_rootinstances.cache" };
        private static readonly string[] allCacheEndings = { MainEnding, DataEnding, ".sbdata" };

        // the cache is read from the working folder, the Editor's mesh cache from the exe folder
        private static List<string> CacheFolders()
        {
            List<string> folders = new List<string> { Path.GetFullPath("Caches") };
            string exeFolder = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Caches"));
            if (!string.Equals(folders[0], exeFolder, StringComparison.OrdinalIgnoreCase))
                folders.Add(exeFolder);
            return folders;
        }

        // where the loaded game's cache is, which can be the shared folder
        private static string CurrentName => Path.GetFullPath(CacheFolder.NameFor(Config.Get<string>("GamePath", null, ConfigScope.Game)));

        public static string MainCacheFile() => CurrentName + MainEnding;

        // the main file goes first: a DAI cache left without its _sbdata.cas breaks mod building
        public static List<string> DeleteGameCache(string cacheName)
        {
            List<string> failed = new List<string>();
            foreach (string folder in CacheFolders().Append(Path.GetDirectoryName(CurrentName)).Distinct(StringComparer.OrdinalIgnoreCase))
                DeleteFiles(folder, cacheName, failed);
            return failed;
        }

        private static void DeleteFiles(string folder, string cacheName, List<string> failed)
        {
            foreach (string ending in gameCacheEndings)
            {
                if (!TryDelete(Path.Combine(folder, cacheName + ending), failed) && ending == MainEnding)
                    return;
            }

            // a shared folder has one for each SDK
            if (Directory.Exists(folder))
            {
                foreach (string path in Directory.GetFiles(folder, cacheName + "_typeinfo_*.cache"))
                    TryDelete(path, failed);
            }
        }

        public static List<string> DeleteAllCaches()
        {
            List<string> failed = new List<string>();
            foreach (string folder in CacheFolders().Where(Directory.Exists))
            {
                string[] files = Directory.GetFiles(folder).Where(f => allCacheEndings.Any(end => f.EndsWith(end, StringComparison.OrdinalIgnoreCase))).ToArray();
                foreach (string path in files.Where(f => f.EndsWith(MainEnding, StringComparison.OrdinalIgnoreCase)))
                    TryDelete(path, failed);

                foreach (string path in files.Where(f => !f.EndsWith(MainEnding, StringComparison.OrdinalIgnoreCase)))
                {
                    if (path.EndsWith(DataEnding, StringComparison.OrdinalIgnoreCase) && failed.Contains(path.Substring(0, path.Length - DataEnding.Length) + MainEnding))
                        failed.Add(path);
                    else
                        TryDelete(path, failed);
                }
            }
            foreach (KeyValuePair<string, string> game in CacheFolder.GameFolders())
                DeleteFiles(game.Key, game.Value, failed);
            return failed;
        }

        private static bool TryDelete(string path, List<string> failed)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                App.Logger.Log("Could not delete {0} ({1})", path, e.Message);
                failed.Add(path);
                return false;
            }
        }

        // an Editor or second Mod Manager running from the same folder uses the same cache
        // sameFolder false: it couldn't be read (another Windows user's), so it only might be
        public static string OtherFrostyRunning(out bool sameFolder)
        {
            // both spellings of a folder: as started, and as Windows resolves it (junctions, subst and mapped drives)
            List<string> folders = CacheFolders();
            string own = ExePath(Process.GetCurrentProcess().Id);
            if (!string.IsNullOrEmpty(own))
                folders.Add(Path.Combine(Path.GetDirectoryName(own), "Caches"));

            sameFolder = CacheFolder.Shared == null;
            string unreadable = null;
            int self = Process.GetCurrentProcess().Id;
            foreach (string name in new[] { "FrostyEditor", "FrostyModManager" })
            {
                string shown = (name == "FrostyEditor") ? "the Editor" : "the other Mod Manager window";
                foreach (Process process in Process.GetProcessesByName(name))
                {
                    using (process)
                    {
                        if (process.Id == self)
                            continue;
                        if (CacheFolder.Shared != null)
                            return shown;

                        string resolved = ExePath(process.Id);
                        string started = null;
                        try
                        {
                            started = process.MainModule.FileName;
                        }
                        catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException)
                        {
                            // elevated or already closed
                        }

                        if (resolved == null && started == null)
                            unreadable = unreadable ?? shown;
                        else if (new[] { resolved, started }.Any(exe => !string.IsNullOrEmpty(exe) && folders.Any(f => string.Equals(f, Path.GetFullPath(Path.Combine(Path.GetDirectoryName(exe), "Caches")), StringComparison.OrdinalIgnoreCase))))
                            return shown;
                    }
                }
            }

            sameFolder = unreadable == null;
            return unreadable;
        }

        // works for an elevated process too, unlike Process.MainModule; "" when it has already closed
        private static string ExePath(int processId)
        {
            IntPtr handle = OpenProcess(QueryLimitedInformation, false, processId);
            if (handle == IntPtr.Zero)
                return (Marshal.GetLastWin32Error() == InvalidParameter) ? "" : null;
            try
            {
                StringBuilder path = new StringBuilder(1024);
                int size = path.Capacity;
                return QueryFullProcessImageName(handle, 0, path, ref size) ? path.ToString() : null;
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        private const uint QueryLimitedInformation = 0x1000;
        private const int InvalidParameter = 87;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder exeName, ref int size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
