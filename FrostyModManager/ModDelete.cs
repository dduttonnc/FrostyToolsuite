using Frosty.Core.Mod;
using SharpSevenZip;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace FrostyModManager
{
    // [Fork] Delete Everywhere: finds every copy of a mod and deletes only what is certain to be that mod alone
    internal static class ModDelete
    {
        // a file that goes to the Recycle Bin; size and date are checked again right before
        public sealed class PlannedFile
        {
            public string Path;
            public long Size;
            public DateTime Modified;
            public bool InModsFolder;
            // an .archive file stays when its .fbmod does
            public string Owner;
            public string Note;
            // true when it's gone but can't be taken out of the Recycle Bin again
            public bool NotInBin;
        }

        public sealed class KeptFile
        {
            public string Path;
            public string Reason;
        }

        public sealed class Target
        {
            public string Title;
            // the name packs know it by
            public string FileName;
            // null for a Not Installed mod
            public IFrostyMod Mod;
            // an installed mod's own file: when it can't go, nothing of the mod does
            public string MainFile;
            // taken out of the packs and the mod list for good
            public bool Removed;
            // the same for copies with another file name, like Mod (2).fbmod
            public readonly HashSet<string> CopyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<IFrostyMod> PackMods = new List<IFrostyMod>();
            public readonly List<PlannedFile> Files = new List<PlannedFile>();
            public readonly List<KeptFile> Kept = new List<KeptFile>();
            public readonly List<PlannedFile> Deleted = new List<PlannedFile>();

            public void Keep(string path, string reason)
            {
                if (!Kept.Any(file => SamePath(file.Path, path)))
                    Kept.Add(new KeptFile { Path = path, Reason = reason });
            }
        }

        private sealed class Copy
        {
            public string Path;
            public InputMods.ModFile Mod;
            public bool IsArchive => InputMods.IsArchive(Path);
            public bool IsDaiMod => Mod.Name.EndsWith(".daimod", StringComparison.OrdinalIgnoreCase);
        }

        private sealed class ArchiveContents
        {
            public readonly List<ArchiveFileInfo> Mods = new List<ArchiveFileInfo>();
            public string OtherPackage;
            public int OtherFiles;
            public string Error;
        }

        private sealed class Content
        {
            public long Length;
            public Lazy<string> Hash;
        }

        // these can hold more mods
        private static readonly string[] packageExtensions = { ".zip", ".7z", ".rar", ".fbpack", ".fbcollection", ".tar", ".gz" };
        private static readonly Regex rarPart = new Regex(@"\.part\d+\.rar$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static bool IsInside(string path, string folder) => path.StartsWith(Path.GetFullPath(folder).TrimEnd('\\', '/') + "\\", StringComparison.OrdinalIgnoreCase);

        public sealed class Planner
        {
            private readonly List<IFrostyMod> available;
            private readonly List<InputMods.ModSource> sources;
            private readonly List<string> modsFolders;
            private readonly string originalsDir;
            private readonly bool withCollectionMods;
            private readonly HashSet<string> ownMods;
            private readonly CancellationToken cancel;
            private List<FrostyModCollection> collectionsLeft;
            private readonly List<FrostyMod> sharedMods = new List<FrostyMod>();
            private readonly HashSet<string> planned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, ArchiveContents> archives = new Dictionary<string, ArchiveContents>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, Content> contents = new Dictionary<string, Content>(StringComparer.OrdinalIgnoreCase);

            // modsFolders: every game's own Mods folder, where input copies are never deleted; originalsDir: the .daimod copies kept for Reconfigure
            public Planner(List<IFrostyMod> inAvailable, List<InputMods.ModSource> inSources, List<string> inModsFolders, string inOriginalsDir, bool inWithCollectionMods, HashSet<string> inOwnMods, CancellationToken inCancel)
            {
                available = inAvailable;
                modsFolders = inModsFolders;
                originalsDir = inOriginalsDir;
                withCollectionMods = inWithCollectionMods;
                ownMods = inOwnMods;
                cancel = inCancel;
                sources = inSources.Where(source => !InModsFolder(source.Path)).ToList();
            }

            private bool InModsFolder(string path) => modsFolders.Any(folder => IsInside(path, folder));

            public List<Target> Plan(List<IFrostyMod> installed, List<NotInstalledMod> notInstalled)
            {
                List<Target> targets = new List<Target>();
                HashSet<string> inUse = MainWindow.ModFilesInUse(available.Except(installed));
                // collections first: one needs its mods until it's gone itself
                collectionsLeft = installed.OfType<FrostyModCollection>().ToList();
                foreach (IFrostyMod mod in installed.OrderBy(mod => mod is FrostyModCollection ? 0 : 1))
                {
                    cancel.ThrowIfCancellationRequested();
                    collectionsLeft.Remove(mod as FrostyModCollection);
                    targets.Add(PlanInstalled(mod, inUse));
                }
                foreach (NotInstalledMod row in notInstalled)
                {
                    cancel.ThrowIfCancellationRequested();
                    // already covered by another selected row or mod
                    if (!planned.Contains(row.Path))
                        targets.Add(PlanNotInstalled(row));
                }

                // left alone for one selected mod, but deleted as another
                foreach (Target target in targets)
                    target.Kept.RemoveAll(file => planned.Contains(file.Path));
                return targets;
            }

            private Target PlanInstalled(IFrostyMod mod, HashSet<string> inUse)
            {
                string path = Path.GetFullPath(mod.Path);
                Target target = new Target { Title = mod.ModDetails.Title, FileName = mod.Filename, Mod = mod, MainFile = path };
                if (inUse.Contains(path))
                {
                    IFrostyMod user = available.OfType<FrostyModCollection>().FirstOrDefault(collection => Lists(collection, path));
                    target.Keep(path, user == null ? "another installed mod uses it" : $"it belongs to the collection '{user.ModDetails.Title}', which is installed. Delete the collection instead");
                    return target;
                }

                target.PackMods.Add(mod);
                AddFile(target, path, true);
                AddInstalledParts(target, path);

                if (mod is FrostyModCollection own)
                {
                    PlanCollection(target, own, inUse);
                    return target;
                }

                string original = Path.Combine(originalsDir, Path.GetFileNameWithoutExtension(mod.Filename) + ".daimod");
                string settings = Path.Combine(originalsDir, Path.GetFileNameWithoutExtension(mod.Filename) + ".settings.json");
                foreach (string kept in new[] { original, settings }.Where(File.Exists))
                    AddFile(target, kept, true);

                AddCopies(target, CopiesOf(KeyOf(mod)), LooseContent(path), File.Exists(original) ? LooseContent(original) : null);
                return target;
            }

            private static bool Lists(FrostyModCollection collection, string path) => collection.ListedModPaths.Any(listed => SamePath(Path.GetFullPath(listed), path));

            private void PlanCollection(Target target, FrostyModCollection collection, HashSet<string> inUse)
            {
                HashSet<string> keys = new HashSet<string>();
                foreach (FrostyMod mod in collection.Mods)
                {
                    string path = Path.GetFullPath(mod.Path);
                    keys.Add(KeyOf(mod));
                    if (!withCollectionMods)
                    {
                        target.Keep(path, "Frosty is set to keep a collection's mods");
                        continue;
                    }
                    if (inUse.Contains(path))
                    {
                        target.Keep(path, "another installed collection needs it");
                        continue;
                    }
                    if (!SamePath(Path.GetDirectoryName(path), Path.GetDirectoryName(target.MainFile)))
                    {
                        target.Keep(path, "it's in another folder than the collection");
                        continue;
                    }
                    if (ownMods.Contains(mod.Filename))
                    {
                        target.Keep(path, "it was installed before the collection, or a pack lists it");
                        continue;
                    }
                    sharedMods.Add(mod);
                }

                // a mod other selected collections list too goes with the last of them
                foreach (FrostyMod mod in sharedMods.Where(mod => !collectionsLeft.Any(other => Lists(other, Path.GetFullPath(mod.Path)))).ToList())
                {
                    string path = Path.GetFullPath(mod.Path);
                    sharedMods.Remove(mod);
                    target.PackMods.Add(mod);
                    AddFile(target, path, true);
                    AddInstalledParts(target, path);
                }

                foreach (InputMods.ModSource source in sources)
                {
                    if (InputMods.ForGame(source).Any(mod => keys.Contains(KeyOf(mod))))
                        target.Keep(source.Path, source.Mods.Count > 1 ? SharedReason(source.Mods.Count) : "it's a download of one of the collection's mods, not of the collection");
                }
            }

            private Target PlanNotInstalled(NotInstalledMod row)
            {
                Target target = new Target { Title = row.ModDetails.Title };
                if (InModsFolder(row.Path))
                {
                    target.Keep(row.Path, "it's in another game's Mods folder");
                    return target;
                }

                InputMods.ModSource source = sources.FirstOrDefault(other => SamePath(other.Path, row.Path));
                List<InputMods.ModFile> mods = source == null ? new List<InputMods.ModFile>() : InputMods.ForGame(source).Where(mod => row.ModNames.Contains(mod.Name)).ToList();
                if (mods.Count != 1)
                {
                    target.Keep(row.Path, mods.Count > 1 ? SharedReason(source.Mods.Count) : File.Exists(row.Path) ? "it changed since the list was read. Read the input folders again" : "it's no longer there");
                    return target;
                }

                target.FileName = InputMods.InstalledName(mods[0]);
                Copy own = new Copy { Path = row.Path, Mod = mods[0] };
                Content content = ContentOf(own);
                List<Copy> copies = CopiesOf(KeyOf(mods[0]));
                // the selected one first
                copies = copies.Where(copy => SamePath(copy.Path, row.Path)).Concat(copies.Where(copy => !SamePath(copy.Path, row.Path))).ToList();
                AddCopies(target, copies, own.IsDaiMod ? null : content, own.IsDaiMod ? content : null);
                return target;
            }

            private List<Copy> CopiesOf(string key)
            {
                return sources.SelectMany(source => InputMods.ForGame(source).Select(mod => new Copy { Path = source.Path, Mod = mod }))
                    .Where(copy => KeyOf(copy.Mod) == key).ToList();
            }

            // a .daimod and the .fbmod made from it have the same key
            private static string KeyOf(InputMods.ModFile mod) => InputMods.DuplicateKey(new InputMods.ModFile { Name = InputMods.InstalledName(mod), Title = mod.Title, Version = mod.Version });

            private static string KeyOf(IFrostyMod mod) => InputMods.DuplicateKey(new InputMods.ModFile { Name = mod.Filename, Title = mod.ModDetails.Title, Version = mod.ModDetails.Version });

            // name, title and version only suggest a copy; the content has to match too, so a variant of the mod is never taken for it
            private void AddCopies(Target target, List<Copy> copies, Content fbmod, Content daiMod)
            {
                foreach (IGrouping<bool, Copy> kind in copies.GroupBy(copy => copy.IsDaiMod))
                {
                    Content wanted = kind.Key ? daiMod : fbmod;
                    bool nameOnly = wanted == null;
                    // an .fbmod and a .daimod can't be compared: accepted only when all of them with the mod's exact name are one and the same
                    if (wanted == null)
                    {
                        List<Content> exact = kind.Where(copy => SamePath(InputMods.InstalledName(copy.Mod), target.FileName)).Select(ContentOf).ToList();
                        if (exact.Count > 0 && exact.All(content => Same(content, exact[0])))
                            wanted = exact[0];
                    }

                    foreach (Copy copy in kind)
                    {
                        cancel.ThrowIfCancellationRequested();
                        string problem = copy.IsArchive ? ArchiveProblem(copy.Path) : null;
                        if (problem == null)
                        {
                            Content content = ContentOf(copy);
                            if (content == null)
                                problem = "it couldn't be read";
                            else if (wanted == null)
                                problem = "its name and version match, but Frosty can't tell if it's the same mod";
                            else if (!Same(content, wanted))
                                problem = content.Length == wanted.Length && content.Hash.Value == null ? "it couldn't be read" : "its name and version match, but its content is different, so it may be another variant of the mod";
                        }

                        if (problem != null)
                            target.Keep(copy.Path, problem);
                        else
                        {
                            target.CopyNames.Add(InputMods.InstalledName(copy.Mod));
                            AddFile(target, copy.Path, false, null, nameOnly ? "matched by name, title and version" : null);
                            if (!copy.IsArchive)
                            {
                                foreach (string part in MainWindow.ModArchives(copy.Path))
                                    AddFile(target, part, false, copy.Path);
                            }
                        }
                    }
                }
            }

            private void AddInstalledParts(Target target, string path)
            {
                foreach (string part in MainWindow.ModArchives(path))
                    AddFile(target, part, true, path);
            }

            private void AddFile(Target target, string path, bool inModsFolder, string owner = null, string note = null)
            {
                if (!planned.Add(path))
                    return;

                FileInfo fi = new FileInfo(path);
                int others = !inModsFolder && InputMods.IsArchive(path) ? Inspect(path).OtherFiles : 0;
                string extra = others == 0 ? null : others == 1 ? "also has 1 file that isn't a mod" : $"also has {others} files that aren't mods";
                target.Files.Add(new PlannedFile
                {
                    Path = path,
                    Size = fi.Exists ? fi.Length : 0,
                    Modified = fi.Exists ? fi.LastWriteTimeUtc : DateTime.MinValue,
                    InModsFolder = inModsFolder,
                    Owner = owner,
                    Note = note != null && extra != null ? note + ", " + extra : note ?? extra
                });
            }

            private static string SharedReason(int mods) => mods > 1 ? $"it holds {mods} mods. Delete it by hand if you want all of them gone" : "its contents changed since it was read";

            private string ArchiveProblem(string path)
            {
                if (IsMultiPart(path))
                    return "it's one part of a split archive";
                ArchiveContents found = Inspect(path);
                if (found.Error != null)
                    return "it couldn't be read: " + found.Error;
                if (found.Mods.Count != 1)
                    return SharedReason(found.Mods.Count);
                if (found.OtherPackage != null)
                    return $"it also holds {found.OtherPackage}, which can have other mods in it";
                return null;
            }

            private static bool IsMultiPart(string path)
            {
                return rarPart.IsMatch(path) || File.Exists(Path.ChangeExtension(path, ".r00")) || File.Exists(Path.ChangeExtension(path, ".z01"));
            }

            private ArchiveContents Inspect(string path)
            {
                if (archives.TryGetValue(path, out ArchiveContents found))
                    return found;

                found = new ArchiveContents();
                try
                {
                    using (SharpSevenZipExtractor extractor = new SharpSevenZipExtractor(path))
                    {
                        foreach (ArchiveFileInfo entry in extractor.ArchiveFileData.Where(entry => !entry.IsDirectory))
                        {
                            string ext = ExtensionOf(entry.FileName);
                            if (ext == ".fbmod" || ext == ".daimod")
                                found.Mods.Add(entry);
                            else if (packageExtensions.Contains(ext))
                                found.OtherPackage = found.OtherPackage ?? NameOf(entry.FileName);
                            else if (ext != ".archive")
                                found.OtherFiles++;
                        }
                    }
                }
                catch (Exception e)
                {
                    found.Error = e.Message;
                }
                archives[path] = found;
                return found;
            }

            private static string NameOf(string entry) => entry.Substring(entry.LastIndexOfAny(new[] { '\\', '/' }) + 1);

            private static string ExtensionOf(string entry)
            {
                string name = NameOf(entry);
                int dot = name.LastIndexOf('.');
                return dot < 0 ? "" : name.Substring(dot).ToLowerInvariant();
            }

            private static bool Same(Content a, Content b)
            {
                return a != null && b != null && (ReferenceEquals(a, b) || (a.Length == b.Length && a.Hash.Value != null && a.Hash.Value == b.Hash.Value));
            }

            private Content ContentOf(Copy copy)
            {
                if (!copy.IsArchive)
                    return LooseContent(copy.Path);
                string key = copy.Path + "|" + copy.Mod.Name;
                if (contents.TryGetValue(key, out Content content))
                    return content;

                List<ArchiveFileInfo> entries = Inspect(copy.Path).Mods;
                if (entries.Count > 1)
                    entries = entries.Where(entry => SamePath(NameOf(entry.FileName), copy.Mod.Name)).ToList();
                content = entries.Count != 1 ? null : new Content
                {
                    Length = (long)entries[0].Size,
                    Hash = new Lazy<string>(() => HashOf(stream =>
                    {
                        using (SharpSevenZipExtractor extractor = new SharpSevenZipExtractor(copy.Path))
                            extractor.ExtractFile(entries[0].Index, stream);
                    }))
                };
                contents[key] = content;
                return content;
            }

            private Content LooseContent(string path)
            {
                if (contents.TryGetValue(path, out Content content))
                    return content;

                FileInfo fi = new FileInfo(path);
                content = !fi.Exists ? null : new Content
                {
                    Length = fi.Length,
                    Hash = new Lazy<string>(() => HashOf(stream =>
                    {
                        using (FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                            file.CopyTo(stream, 1 << 20);
                    }))
                };
                contents[path] = content;
                return content;
            }

            // null when it can't be read, which never counts as the same
            private static string HashOf(Action<Stream> write)
            {
                try
                {
                    using (SHA256 sha = SHA256.Create())
                    {
                        using (CryptoStream stream = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write))
                            write(stream);
                        return Convert.ToBase64String(sha.Hash);
                    }
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }

        // takeOut empties it out of the packs before any file goes; putBack undoes that when the mod's own file couldn't be deleted
        // stillUsed: another mod that is still installed needs the file
        public static void Run(Target target, Func<string, string> send, Func<string, bool> stillUsed, Action takeOut, Action putBack, Action gone)
        {
            if (target.Files.Count == 0 && target.PackMods.Count == 0)
                return;

            // its own file was planned with a selected collection, which couldn't be deleted
            if (target.MainFile != null && File.Exists(target.MainFile) && !target.Files.Any(file => SamePath(file.Path, target.MainFile)))
            {
                target.Keep(target.MainFile, "it belongs to a collection that couldn't be deleted");
                return;
            }

            // a collection's mod stays in the packs when another installed mod still needs it
            target.PackMods.RemoveAll(mod => mod != target.Mod && stillUsed(Path.GetFullPath(mod.Path)));
            takeOut();
            foreach (PlannedFile file in target.Files.OrderBy(file => SamePath(file.Path, target.MainFile) ? 0 : 1))
            {
                string problem = file.Owner != null && target.Kept.Any(kept => SamePath(kept.Path, file.Owner)) ? "its mod file stayed"
                    : file.InModsFolder && stillUsed(file.Path) ? "another installed mod needs it"
                    : Changed(file) ?? send(file.Path);
                if (problem == null || !File.Exists(file.Path))
                {
                    file.NotInBin = problem != null;
                    file.Note = problem ?? file.Note;
                    target.Deleted.Add(file);
                    continue;
                }

                target.Keep(file.Path, problem);
                if (SamePath(file.Path, target.MainFile))
                {
                    putBack();
                    return;
                }
            }

            if (target.Deleted.Count == 0 && target.Files.Count > 0)
                putBack();
            else
                gone();
        }

        private static string Changed(PlannedFile file)
        {
            FileInfo fi = new FileInfo(file.Path);
            if (!fi.Exists)
                return "it was already gone";
            return fi.Length != file.Size || fi.LastWriteTimeUtc != file.Modified ? "it changed while the question was open" : null;
        }
    }
}
