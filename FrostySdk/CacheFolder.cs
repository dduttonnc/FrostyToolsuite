using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace FrostySdk
{
    // where the caches are kept: each program's own Caches folder, or one folder for all of them that is set in the options
    public static class CacheFolder
    {
        private const string Own = "Caches";
        private static string shared;

        // null when every program uses its own
        public static string Shared => shared;

        // false when the folder can't be written to, the program's own is used then
        public static bool Use(string folder, out string problem)
        {
            problem = null;
            shared = null;
            if (string.IsNullOrWhiteSpace(folder))
                return true;

            try
            {
                if (!Path.IsPathRooted(folder))
                    throw new IOException("it isn't a full path");

                string full = Path.GetFullPath(folder);
                Directory.CreateDirectory(full);
                string test = Path.Combine(full, "frosty_" + Guid.NewGuid().ToString("N") + ".tmp");
                using (new FileStream(test, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
                {
                }
                shared = full;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException || e is System.Security.SecurityException)
            {
                problem = e.Message;
                return false;
            }
        }

        // the start of the names of a game's cache files
        public static string NameFor(string gamePath)
        {
            return (shared == null || string.IsNullOrEmpty(gamePath)) ? Own + "/" + ProfilesLibrary.CacheName : Path.Combine(FolderFor(gamePath), ProfilesLibrary.CacheName);
        }

        // the folders made here for the games, with the start of the names of their files
        public static List<KeyValuePair<string, string>> GameFolders()
        {
            List<KeyValuePair<string, string>> folders = new List<KeyValuePair<string, string>>();
            if (shared == null || !Directory.Exists(shared))
                return folders;

            foreach (string folder in Directory.GetDirectories(shared))
            {
                Match match = Regex.Match(Path.GetFileName(folder), "^(.+) [0-9a-f]{8}$");
                if (match.Success)
                    folders.Add(new KeyValuePair<string, string>(folder, match.Groups[1].Value));
            }
            return folders;
        }

        // two installs of a game, and Frosty versions with another cache format, would keep replacing each other's files
        private static string FolderFor(string gamePath)
        {
            string install = Path.GetFullPath(gamePath).TrimEnd('\\', '/').ToLowerInvariant();
            return Path.Combine(shared, ProfilesLibrary.CacheName + " " + ShortHash(install + "\n" + Managers.AssetManager.CacheFormat));
        }

        private static string ShortHash(string text)
        {
            using (SHA1 sha1 = SHA1.Create())
                return BitConverter.ToString(sha1.ComputeHash(Encoding.UTF8.GetBytes(text)), 0, 4).Replace("-", "").ToLowerInvariant();
        }

        // written beside the old file first, so nothing ever reads half a cache
        internal static void Write(string path, Action<FileStream> write)
        {
            path = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));

            // left by a Frosty that was ended while it wrote; one still being written can't be deleted
            foreach (string old in Directory.GetFiles(Path.GetDirectoryName(path), Path.GetFileName(path) + ".*.new"))
                TryDelete(old);

            string part = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".new";
            try
            {
                using (FileStream stream = new FileStream(part, FileMode.Create, FileAccess.ReadWrite, FileShare.Read, 1 << 20))
                    write(stream);
            }
            catch
            {
                TryDelete(part);
                throw;
            }

            for (int tries = 0; ; tries++)
            {
                try
                {
                    File.Delete(path);
                    File.Move(part, path);
                    return;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    // another Frosty reads from it for a moment
                    if (tries < 50)
                    {
                        Thread.Sleep(100);
                        continue;
                    }
                    TryDelete(part);
                    throw;
                }
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
        }

        // held while a cache is read or built, so a second Frosty waits and reads the finished one.
        // A file, since a mutex doesn't reach a Frosty run as administrator or one on another PC
        internal sealed class Lock : IDisposable
        {
            private readonly FileStream file;

            public Lock(string cacheName, Action waiting)
            {
                string path = Path.GetFullPath(cacheName) + ".lock";
                for (bool told = false; file == null; Thread.Sleep(file == null ? 200 : 0))
                {
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1);
                    }
                    catch (IOException) when (File.Exists(path))
                    {
                        if (!told)
                            waiting();
                        told = true;
                    }
                    // nothing can be written there, so there is nothing to wait for
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        return;
                    }
                }
            }

            public void Dispose() => file?.Dispose();
        }
    }
}
