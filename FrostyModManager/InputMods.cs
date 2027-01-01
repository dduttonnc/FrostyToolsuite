using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.IO;
using Newtonsoft.Json;
using SharpSevenZip;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace FrostyModManager
{
    // [Fork] Input Mod Folders: mod files and archives the player hasn't installed yet, read in the background and cached
    internal static class InputMods
    {
        public const string FoldersKey = "InputModFolders";
        public const string Category = "Not Installed";

        public const string DuplicatesKey = "NotInstalledDuplicates";
        public const string DuplicatesUnarchived = "Unarchived";
        public const string DuplicatesArchived = "Archived";
        public const string DuplicatesAll = "All";

        private const string DaiModProfile = "daimod";
        private const int HeaderBytes = 1 << 20;
        private const int MaxHeaderBytes = 16 << 20;

        private static readonly string[] archiveExtensions = { ".zip", ".7z", ".rar" };
        private static string CachePath => Path.Combine(Frosty.Core.App.GlobalSettingsPath, "input_mods_cache.json");

        public sealed class ModFile
        {
            public string Name { get; set; }
            public string Profile { get; set; }
            public string Title { get; set; }
            public string Author { get; set; }
            public string Version { get; set; }
            public string Description { get; set; }
        }

        public sealed class ModSource
        {
            public string Path { get; set; }
            public long Size { get; set; }
            public long Modified { get; set; }
            public List<ModFile> Mods { get; set; } = new List<ModFile>();
        }

        private sealed class CacheFile
        {
            public int Version { get; set; } = 1;
            public List<ModSource> Sources { get; set; } = new List<ModSource>();
        }

        public static List<string> Folders(string setting)
        {
            return (setting ?? "").Split(';').Select(folder => folder.Trim()).Where(folder => folder != "")
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static bool IsModFile(string path)
        {
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            return ext == ".fbmod" || ext == ".daimod" || archiveExtensions.Contains(ext);
        }

        public static bool IsArchive(string path) => archiveExtensions.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

        private static readonly Regex downloadNumber = new Regex(@"(\s*\(\d+\))+$", RegexOptions.CultureInvariant);

        // two copies are the same mod when file name, title and version all match; the " (2)" a browser adds to a repeated download doesn't count
        public static string DuplicateKey(ModFile mod)
        {
            string name = mod.Name ?? "";
            int dot = name.LastIndexOf('.');
            string stem = downloadNumber.Replace(dot < 0 ? name : name.Substring(0, dot), "");
            if (stem != "")
                name = stem + (dot < 0 ? "" : name.Substring(dot));
            return (name + "\n" + (mod.Title ?? "").Trim() + "\n" + (mod.Version ?? "").Trim()).ToLowerInvariant();
        }

        // place of the first listed folder that holds the file; the list is in priority order
        private static int FolderRank(string path, List<string> roots)
        {
            int rank = roots.FindIndex(root => root != null && path.StartsWith(root, StringComparison.OrdinalIgnoreCase));
            return rank < 0 ? int.MaxValue : rank;
        }

        private static string FolderRoot(string folder)
        {
            try
            {
                return System.IO.Path.GetFullPath(folder).TrimEnd('\\', '/') + "\\";
            }
            catch
            {
                return null;
            }
        }

        // drops the copies the Duplicate Mods option hides; of equal copies the one in the highest folder stays
        public static List<NotInstalledMod> WithoutDuplicates(List<NotInstalledMod> rows, string mode, IList<string> folders)
        {
            if (mode == DuplicatesAll)
                return rows;

            bool keepArchives = mode == DuplicatesArchived;
            HashSet<string> preferred = new HashSet<string>(rows.Where(row => row.IsArchive == keepArchives).SelectMany(row => row.Keys));

            List<string> roots = folders.Select(FolderRoot).ToList();
            Dictionary<string, NotInstalledMod> best = new Dictionary<string, NotInstalledMod>();
            Dictionary<NotInstalledMod, int> ranks = new Dictionary<NotInstalledMod, int>();
            foreach (NotInstalledMod row in rows)
            {
                if (row.IsArchive != keepArchives && row.Keys.All(preferred.Contains))
                    continue;

                ranks[row] = FolderRank(row.Path, roots);
                string content = (row.IsArchive ? "a\n" : "f\n") + string.Join("\n", row.Keys.Distinct().OrderBy(key => key, StringComparer.Ordinal));
                if (!best.TryGetValue(content, out NotInstalledMod other) || Better(row, ranks[row], other, ranks[other]))
                    best[content] = row;
            }

            HashSet<NotInstalledMod> kept = new HashSet<NotInstalledMod>(best.Values);
            return rows.Where(kept.Contains).ToList();
        }

        private static bool Better(NotInstalledMod row, int rank, NotInstalledMod other, int otherRank)
        {
            if (rank != otherRank)
                return rank < otherRank;
            if (row.Modified != other.Modified)
                return row.Modified > other.Modified;
            return string.Compare(row.Path, other.Path, StringComparison.OrdinalIgnoreCase) < 0;
        }

        // only files that are new or changed since the last scan are opened
        public static List<ModSource> Scan(IEnumerable<string> folders, string skipFolder, CancellationToken cancel)
        {
            Dictionary<string, ModSource> cache = LoadCache();
            List<ModSource> found = new List<ModSource>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string file in TopFolders(folders).SelectMany(folder => EnumerateFiles(folder, skipFolder)))
            {
                if (cancel.IsCancellationRequested)
                    return null;

                FileInfo fi;
                try
                {
                    fi = new FileInfo(file);
                    if (!fi.Exists || !seen.Add(fi.FullName))
                        continue;
                }
                catch
                {
                    continue;
                }

                long modified = fi.LastWriteTimeUtc.Ticks;
                if (!cache.TryGetValue(fi.FullName, out ModSource source) || source.Size != fi.Length || source.Modified != modified)
                    source = new ModSource { Path = fi.FullName, Size = fi.Length, Modified = modified, Mods = ReadMods(fi) };
                found.Add(source);
            }

            SaveCache(found);
            return found;
        }

        // a folder inside another listed folder is already read with it
        private static List<string> TopFolders(IEnumerable<string> folders)
        {
            List<string> full = new List<string>();
            foreach (string folder in folders)
            {
                try
                {
                    string path = System.IO.Path.GetFullPath(folder);
                    full.Add(path.Length > 3 ? path.TrimEnd('\\', '/') : path);
                }
                catch
                {
                }
            }
            full = full.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return full.Where(folder => !full.Any(other => other != folder && folder.StartsWith(other.EndsWith("\\") ? other : other + "\\", StringComparison.OrdinalIgnoreCase))).ToList();
        }

        // the mods in a source made for this game; a .daimod is always DAI
        public static IEnumerable<ModFile> ForGame(ModSource source)
        {
            bool dai = ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition);
            return source.Mods.Where(mod => mod.Profile == DaiModProfile ? dai : string.Equals(mod.Profile, ProfilesLibrary.ProfileName, StringComparison.OrdinalIgnoreCase));
        }

        // a converted .daimod is installed as an .fbmod of the same name
        public static string InstalledName(ModFile mod)
        {
            return mod.Profile == DaiModProfile ? System.IO.Path.GetFileNameWithoutExtension(mod.Name) + ".fbmod" : mod.Name;
        }

        private static IEnumerable<string> EnumerateFiles(string root, string skipFolder)
        {
            Stack<string> folders = new Stack<string>();
            folders.Push(root);
            while (folders.Count > 0)
            {
                string folder = folders.Pop();
                string[] files;
                string[] subfolders;
                try
                {
                    if (skipFolder != null && string.Equals(System.IO.Path.GetFullPath(folder).TrimEnd('\\', '/'), skipFolder, StringComparison.OrdinalIgnoreCase))
                        continue;
                    files = Directory.GetFiles(folder);
                    subfolders = Directory.GetDirectories(folder);
                }
                catch
                {
                    continue;
                }

                foreach (string file in files.Where(IsModFile))
                    yield return file;
                foreach (string sub in subfolders.Reverse())
                    folders.Push(sub);
            }
        }

        private static List<ModFile> ReadMods(FileInfo fi)
        {
            List<ModFile> mods = new List<ModFile>();
            string ext = fi.Extension.ToLowerInvariant();
            try
            {
                if (ext == ".fbmod" || ext == ".daimod")
                {
                    ModFile mod = ReadWithRetry(fi.Name, fi.Length, max =>
                    {
                        using (FileStream fs = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                            return ReadStart(fs, max);
                    });
                    if (mod != null)
                        mods.Add(mod);
                }
                else if (ext != ".zip" || !ReadZip(fi, mods))
                {
                    ReadSevenZip(fi, mods);
                }
            }
            catch
            {
                // unreadable or still downloading; cached as empty until the file changes
            }
            return mods;
        }

        // false: a zip method System.IO.Compression can't read, so 7-Zip reads it instead
        private static bool ReadZip(FileInfo fi, List<ModFile> mods)
        {
            try
            {
                using (ZipArchive zip = ZipFile.OpenRead(fi.FullName))
                {
                    List<ModFile> read = new List<ModFile>();
                    foreach (ZipArchiveEntry entry in zip.Entries.Where(entry => entry.Name != "" && IsModHeaderFile(entry.Name)))
                    {
                        ModFile mod = ReadWithRetry(entry.Name, entry.Length, max =>
                        {
                            using (Stream stream = entry.Open())
                                return ReadStart(stream, max);
                        });
                        if (mod != null)
                            read.Add(mod);
                    }
                    mods.AddRange(read);
                    return true;
                }
            }
            catch (InvalidDataException)
            {
                return false;
            }
            catch (NotSupportedException)
            {
                return false;
            }
        }

        private static void ReadSevenZip(FileInfo fi, List<ModFile> mods)
        {
            List<ArchiveFileInfo> entries;
            using (SharpSevenZipExtractor extractor = new SharpSevenZipExtractor(fi.FullName))
                entries = extractor.ArchiveFileData.Where(entry => !entry.IsDirectory && IsModHeaderFile(entry.FileName)).ToList();

            foreach (ArchiveFileInfo entry in entries)
            {
                string name = System.IO.Path.GetFileName(entry.FileName.Replace('\\', '/'));
                ModFile mod = ReadWithRetry(name, (long)entry.Size, max =>
                {
                    CappedStream capped = new CappedStream(max);
                    try
                    {
                        // a stopped extraction can leave the extractor unusable, so each read opens the archive again
                        using (SharpSevenZipExtractor extractor = new SharpSevenZipExtractor(fi.FullName))
                            extractor.ExtractFile(entry.Index, capped);
                    }
                    catch
                    {
                        // CappedStream stops the extraction once it has enough
                    }
                    return capped.ToArray();
                });
                if (mod != null)
                    mods.Add(mod);
            }
        }

        private static bool IsModHeaderFile(string name)
        {
            string ext = System.IO.Path.GetExtension(name).ToLowerInvariant();
            return ext == ".fbmod" || ext == ".daimod";
        }

        // most headers fit in the first MB; a legacy mod or a long description can need more
        private static ModFile ReadWithRetry(string name, long length, Func<int, byte[]> read)
        {
            ModFile mod = ParseMod(name, read(HeaderBytes), length <= HeaderBytes);
            if (mod == null && length > HeaderBytes)
                mod = ParseMod(name, read(MaxHeaderBytes), length <= MaxHeaderBytes);
            return mod;
        }

        private static byte[] ReadStart(Stream stream, int max)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buffer = new byte[81920];
                int read;
                while (ms.Length < max && (read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, max - ms.Length))) > 0)
                    ms.Write(buffer, 0, read);
                return ms.ToArray();
            }
        }

        // NativeReader repeats the last byte past the end, so zeros are added after the data and reading into them means it was cut short
        private const int Padding = 64;

        private static ModFile ParseMod(string name, byte[] data, bool complete)
        {
            if (data == null || data.Length < 16)
                return null;

            int length = data.Length;
            Array.Resize(ref data, length + Padding);
            try
            {
                using (NativeReader reader = new NativeReader(new MemoryStream(data)))
                {
                    if (name.EndsWith(".daimod", StringComparison.OrdinalIgnoreCase))
                    {
                        ModFile daiMod = ParseDaiMod(name, reader);
                        return reader.Position > length ? null : daiMod;
                    }

                    if (reader.ReadULong() == FrostyMod.Magic)
                    {
                        reader.ReadUInt();
                        reader.ReadLong();
                        reader.ReadInt();
                        string profile = reader.ReadSizedString(reader.ReadByte());
                        reader.ReadInt();
                        string title = reader.ReadNullTerminatedString();
                        string author = reader.ReadNullTerminatedString();
                        reader.ReadNullTerminatedString();
                        string version = reader.ReadNullTerminatedString();
                        string description = reader.ReadNullTerminatedString();
                        if (reader.Position > length)
                            return null;
                        return new ModFile { Name = name, Profile = profile, Title = title, Author = author, Version = version, Description = description };
                    }
                }

                // older mods are one DbObject, only read whole
                if (!complete)
                    return null;
                using (DbReader db = new DbReader(new MemoryStream(data), null))
                {
                    DbObject obj = db.ReadDbObject();
                    string profile = obj?.GetValue<string>("gameProfile");
                    if (profile == null)
                        return null;
                    return new ModFile
                    {
                        Name = name,
                        Profile = profile,
                        Title = obj.GetValue<string>("title"),
                        Author = obj.GetValue<string>("author"),
                        Version = obj.GetValue<string>("version"),
                        Description = obj.GetValue<string>("description")
                    };
                }
            }
            catch
            {
                return null;
            }
        }

        private static ModFile ParseDaiMod(string name, NativeReader reader)
        {
            if (reader.ReadSizedString(8) != "DAIMODV2")
                return null;
            reader.ReadInt();
            string title = reader.ReadNullTerminatedString();
            ModFile mod = new ModFile { Name = name, Profile = DaiModProfile, Title = title };

            try
            {
                System.Xml.XmlDocument xml = new System.Xml.XmlDocument();
                xml.LoadXml(reader.ReadNullTerminatedString());
                System.Xml.XmlElement details = xml["daimod"]?["details"];
                if (details != null)
                {
                    mod.Title = details["name"]?.InnerText ?? title;
                    mod.Author = details["author"]?.InnerText;
                    mod.Version = details["version"]?.InnerText;
                    mod.Description = details["description"]?.InnerText;
                }
            }
            catch
            {
                // the name before the XML is enough
            }
            return mod;
        }

        private static Dictionary<string, ModSource> LoadCache()
        {
            try
            {
                if (File.Exists(CachePath))
                {
                    CacheFile cache = JsonConvert.DeserializeObject<CacheFile>(File.ReadAllText(CachePath));
                    if (cache?.Version == 1 && cache.Sources != null)
                        return cache.Sources.Where(source => source?.Path != null).GroupBy(source => source.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
                }
            }
            catch
            {
                // a broken cache is rebuilt
            }
            return new Dictionary<string, ModSource>(StringComparer.OrdinalIgnoreCase);
        }

        private static void SaveCache(List<ModSource> sources)
        {
            try
            {
                Directory.CreateDirectory(Frosty.Core.App.GlobalSettingsPath);
                string temp = CachePath + ".tmp";
                File.WriteAllText(temp, JsonConvert.SerializeObject(new CacheFile { Sources = sources }));
                if (File.Exists(CachePath))
                    File.Delete(CachePath);
                File.Move(temp, CachePath);
            }
            catch
            {
                // only costs a slower scan next time
            }
        }

        // keeps the first bytes of an extracted file, then stops 7-Zip by failing the write
        private sealed class CappedStream : Stream
        {
            private readonly MemoryStream data = new MemoryStream();
            private readonly int max;

            public CappedStream(int inMax) => max = inMax;

            public byte[] ToArray() => data.ToArray();

            public override void Write(byte[] buffer, int offset, int count)
            {
                int room = (int)Math.Min(count, max - data.Length);
                if (room > 0)
                    data.Write(buffer, offset, room);
                if (data.Length >= max)
                    throw new IOException("Enough read");
            }

            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => data.Length;
            public override long Position { get => data.Length; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
        }
    }

    // [Fork] a row in the Not Installed category; not an IFrostyMod, so nothing can apply or uninstall it
    public class NotInstalledMod
    {
        public FrostyModDetails ModDetails { get; }
        public string Filename { get; }
        public string Path { get; }
        public bool IsPlaceholder { get; }
        public bool HasWarnings => false;
        public object Mods => null;
        public List<string> ModNames { get; } = new List<string>();
        internal List<string> InstalledNames { get; } = new List<string>();
        internal List<string> Keys { get; } = new List<string>();
        internal bool IsArchive { get; }
        internal long Modified { get; }

        internal NotInstalledMod(InputMods.ModSource source, List<InputMods.ModFile> mods)
        {
            Path = source.Path;
            Filename = System.IO.Path.GetFileName(source.Path);
            ModNames.AddRange(mods.Select(mod => mod.Name));
            InstalledNames.AddRange(mods.Select(InputMods.InstalledName));
            Keys.AddRange(mods.Select(InputMods.DuplicateKey));
            IsArchive = InputMods.IsArchive(source.Path);
            Modified = source.Modified;

            InputMods.ModFile single = mods.Count == 1 ? mods[0] : null;
            string title = single != null && !string.IsNullOrWhiteSpace(single.Title) ? single.Title : System.IO.Path.GetFileNameWithoutExtension(source.Path);
            string description = single?.Description ?? "Holds " + mods.Count + " mods:\r\n" + string.Join("\r\n", mods.Select(mod => (mod.Title ?? mod.Name) + " (" + mod.Name + ")"));
            ModDetails = new FrostyModDetails(title, single?.Author ?? "", InputMods.Category, single?.Version ?? "", description, "", "");
        }

        private NotInstalledMod(string title)
        {
            IsPlaceholder = true;
            ModDetails = new FrostyModDetails(title, "", InputMods.Category, "", "", "", "");
        }

        internal static NotInstalledMod Placeholder(string title) => new NotInstalledMod(title);
    }

    // [Fork] what the Available Mods list shows: the installed mods, then the Not Installed rows; read live so the old code keeps using availableMods
    internal sealed class AvailableModsSource : IList
    {
        private readonly Func<IList> installed;
        private readonly Func<IList> notInstalled;

        public AvailableModsSource(Func<IList> inInstalled, Func<IList> inNotInstalled)
        {
            installed = inInstalled;
            notInstalled = inNotInstalled;
        }

        public object this[int index]
        {
            get
            {
                IList first = installed();
                return index < first.Count ? first[index] : notInstalled()[index - first.Count];
            }
            set => throw new NotSupportedException();
        }

        public int Count => installed().Count + notInstalled().Count;
        public bool IsReadOnly => true;
        public bool IsFixedSize => false;
        public object SyncRoot => this;
        public bool IsSynchronized => false;

        public bool Contains(object value) => IndexOf(value) >= 0;

        public int IndexOf(object value)
        {
            IList first = installed();
            int index = first.IndexOf(value);
            if (index >= 0)
                return index;
            index = notInstalled().IndexOf(value);
            return index >= 0 ? first.Count + index : -1;
        }

        public IEnumerator GetEnumerator()
        {
            foreach (object item in installed())
                yield return item;
            foreach (object item in notInstalled())
                yield return item;
        }

        public void CopyTo(Array array, int index)
        {
            foreach (object item in this)
                array.SetValue(item, index++);
        }

        public int Add(object value) => throw new NotSupportedException();
        public void Clear() => throw new NotSupportedException();
        public void Insert(int index, object value) => throw new NotSupportedException();
        public void Remove(object value) => throw new NotSupportedException();
        public void RemoveAt(int index) => throw new NotSupportedException();
    }
}
