using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Linq;
using Frosty.Hash;
using FrostySdk.Resources;
using Frosty.Core.Handlers;
using Frosty.Core.Mod;
using Frosty.Core.IO;
using Frosty.Controls;
using Frosty.Core.Windows;
using System.Windows;
using FrostySdk.Managers.Entries;
using System.Security.Cryptography;

namespace Frosty.Core
{
    public sealed class FrostyProject
    {
        /*
          Project Versions:
            1 - Initial Version
            2 - (Unknown)
            3 - Assets can store multiple linked assets of CHUNK and RES type
            4 - (Unknown)
            5 - (Unknown)
            6 - New texture streaming changes (retroactively fixes old textures)
              - Stores mod details
            7 - Ebx now stored as objects rather than compressed byte streams
            8 - Chunk H32 now stored (retroactively calculate h32 for old projects)
            9 - Changed to a binary format, and added custom action handlers
            10 - TODO
            11 - Merging of defined res files (eg. ShaderBlockDepot)
            12 - Legacy files now use determinstic guids and added user data (retroactively fix old legacy files)
            13 - Merging of defined ebx files
            14 - Can duplicate blueprint bundles
            15 - Adds superbundle ids for toc chunks
            16 - H32 and FirstMip are now stored even if chunk was only added to bundles
            17 - Added link for the modpage
            18 - Added support for DAVExtender(Dex) Mods
            19 - Modified EBX now stored using the RIFF format
        */

        private const uint FormatVersion = ProjectFormat.Newest;

        private const ulong Magic = ProjectFile.Magic;

        public string DisplayName
        {
            get
            {
                if (filename == "")
                    return "New Project.fbproject";

                FileInfo fi = new FileInfo(filename);
                return fi.Name;
            }
        }
        public string Filename 
        { 
            get => filename;
            set => filename = value;
        }
        public string Profile
        {
            get => gameProfile;
            set => gameProfile = value;
        }
        public bool RequiresNewProfile
        {
            get => requiresNewProfile;
            set => requiresNewProfile = value;
        }
        public bool IsDirty => App.AssetManager != null ? App.AssetManager.GetDirtyCount() != 0 || modSettings.IsDirty || (App.AssetManager.HasUnsavedRevert && filename != "") : false;

        public ModSettings ModSettings => modSettings;

        private string filename;
        private DateTime creationDate;
        private DateTime modifiedDate;
        public uint gameVersion;

        private string gameProfile;
        private bool requiresNewProfile;

        // mod export settings
        private ModSettings modSettings;

        public FrostyProject()
        {
            filename = "";
            creationDate = DateTime.Now;
            modifiedDate = DateTime.Now;
            gameVersion = 0;
            modSettings = new ModSettings { Author = Config.Get("ModAuthor", "") };
            modSettings.ClearDirtyFlag();
        }

        public bool Load(string inFilename)
        {
            filename = inFilename;

            bool binary;
            using (FileStream stream = new FileStream(inFilename, FileMode.Open, FileAccess.Read))
            {
                binary = ProjectFile.IsBinaryProject(stream);
                if (binary && !InternalLoad(stream))
                    return false;
                if (!binary && !IsEarlyProject(stream))
                {
                    LoadError = "it is not a Frosty project, or it is damaged";
                    return false;
                }
            }
            if (!binary && !LegacyLoad(inFilename))
                return false;

            // [DAI fix]
            int moved = DaiTextureChunks.MoveToGameChunks();
            if (moved > 0)
                App.Logger.Log("Moved {0} textures from older Editors onto the game's own chunks so they work on Low and Very Low. Save the project to keep this.", moved);
            return true;
        }

        // [Editor fix] any other file could be read forever: an early project starts with an unnamed object whose size fits the file
        private static bool IsEarlyProject(Stream stream)
        {
            stream.Position = 0;
            NativeReader check = new NativeReader(stream);
            return stream.Length >= 16 && check.ReadByte() == 0x82 && check.Read7BitEncodedLong() <= stream.Length;
        }

        // [Fork] set when a project could not be read
        public string LoadError { get; private set; }

        // true when a failed load had already reverted the edits that were open
        public bool EditsReverted { get; private set; }

        // [Fork] NativeReader hands back stale bytes past the end of the file, which made a bad project load forever
        internal class ProjectReader : NativeReader
        {
            public ProjectReader(Stream inStream)
                : base(inStream)
            {
            }

            protected override void FillBuffer(int numBytes)
            {
                if (stream.Position + numBytes > streamLength)
                    throw new EndOfStreamException("the file ends too early");
                base.FillBuffer(numBytes);
            }
        }

        public bool saveFailed = false;
        public string backupFilename = "";

        public void Save(string overrideFilename = "", bool updateDirtyState = true)
        {
            string actualFilename = filename;
            if (!string.IsNullOrEmpty(overrideFilename))
                actualFilename = overrideFilename;

            modifiedDate = DateTime.Now;
            gameVersion = App.FileSystemManager.Head;

            FileInfo fi = new FileInfo(actualFilename);
            if (!fi.Directory.Exists)
            {
                // create output directory
                Directory.CreateDirectory(fi.DirectoryName);
            }

            // save to temporary file first
            string tempFilename = fi.FullName + ".tmp";

            // [Editor fix] a .tmp left by a failed swap may be the only copy, so it is kept
            for (int i = 2; File.Exists(tempFilename) && !File.Exists(fi.FullName); i++)
                tempFilename = fi.FullName + "." + i + ".tmp";

            SaveFormat saveFormat = SaveFormat.Current;
            ProjectFormat format = saveFormat.Project;

            // [Editor fix] unsaved flags are cleared only once the new file is in place
            List<AssetEntry> saved = new List<AssetEntry>();
            string current = null;

            try
            {
                using (NativeWriter writer = new NativeWriter(new FileStream(tempFilename, FileMode.Create)))
                {
                    ProjectFileWriter file = new ProjectFileWriter(writer, format);
                    file.WriteHeader(ProfilesLibrary.ProfileName, creationDate.Ticks, modifiedDate.Ticks, gameVersion);
                    file.WriteModSettings(modSettings.Title, modSettings.Author, modSettings.Category, modSettings.Version, modSettings.Description,
                        modSettings.Link, modSettings.DexResourceName, modSettings.Icon,
                        new[] { modSettings.GetScreenshot(0), modSettings.GetScreenshot(1), modSettings.GetScreenshot(2), modSettings.GetScreenshot(3) },
                        modSettings.DEXResource);

                    // -----------------------------------------------------------------------------
                    // added data
                    // -----------------------------------------------------------------------------

                    // @todo: superbundles
                    file.WriteAddedSuperBundleCount(0);

                    // bundles
                    file.BeginList();
                    foreach (BundleEntry entry in App.AssetManager.EnumerateBundles(modifiedOnly: true))
                    {
                        if (entry.Added)
                            file.WriteAddedBundle(entry.Name, App.AssetManager.GetSuperBundle(entry.SuperBundleId).Name, (int)entry.Type);
                    }
                    file.EndList();

                    // ebx
                    file.BeginList();
                    foreach (EbxAssetEntry entry in App.AssetManager.EnumerateEbx(modifiedOnly: true))
                    {
                        if (entry.IsAdded && !entry.IsLocked)
                            file.WriteAddedEbx(entry.Name, entry.Guid);
                    }
                    file.EndList();

                    // res
                    file.BeginList();
                    foreach (ResAssetEntry entry in App.AssetManager.EnumerateRes(modifiedOnly: true))
                    {
                        if (entry.IsAdded && !entry.IsLocked)
                            file.WriteAddedRes(entry.Name, entry.ResRid, entry.ResType, entry.ResMeta);
                    }
                    file.EndList();

                    // chunks
                    file.BeginList();
                    foreach (ChunkAssetEntry entry in App.AssetManager.EnumerateChunks(modifiedOnly: true))
                    {
                        if (entry.IsAdded)
                            file.WriteAddedChunk(entry.Id, entry.H32);
                    }
                    file.EndList();

                    // -----------------------------------------------------------------------------
                    // modified data
                    // -----------------------------------------------------------------------------

                    // [Fork] saved at the end of the file, where other Editors don't look
                    List<EbxAssetEntry> lockedEbx = new List<EbxAssetEntry>();
                    List<ResAssetEntry> lockedRes = new List<ResAssetEntry>();

                    // ebx
                    file.BeginList();
                    foreach (EbxAssetEntry entry in App.AssetManager.EnumerateEbx(modifiedOnly: true, includeLinked: true))
                    {
                        if (entry.IsLocked)
                        {
                            lockedEbx.Add(entry);
                            continue;
                        }

                        current = entry.Name;
                        ProjectFile.EbxRecord record = new ProjectFile.EbxRecord
                        {
                            Name = entry.Name,
                            Linked = GetLinkedAssets(entry),
                            Bundles = GetBundleNames(entry.AddedBundles),
                            IsModified = entry.HasModifiedData
                        };

                        byte[] buf = null;
                        if (entry.HasModifiedData)
                        {
                            // mark asset as only transient modified
                            record.IsTransientModified = entry.ModifiedEntry.IsTransientModified;
                            record.UserData = entry.ModifiedEntry.UserData;

                            ModifiedResource modifiedResource = entry.ModifiedEntry.DataObject as ModifiedResource;
                            record.IsCustomHandler = modifiedResource != null;

                            if (record.IsCustomHandler)
                            {
                                // asset is using a custom handler
                                buf = modifiedResource.Save();
                            }
                            else
                            {
                                // asset is using just regular data
                                EbxAsset asset = entry.ModifiedEntry.DataObject as EbxAsset;
                                if (asset != null && asset.HasReadErrors && asset.KeptProjectData == null)
                                {
                                    App.Logger.LogError("{0} was left out of the project: it was not read completely, so its changes can't be saved", entry.Name);
                                    continue;
                                }

                                if (asset != null && asset.HasReadErrors)
                                {
                                    buf = asset.KeptProjectData;
                                }
                                else
                                {
                                    EbxWriteFlags writeFlags = EbxWriteFlags.IncludeTransient;
                                    if (ProfilesLibrary.EbxVersion == 6)
                                    {
                                        // Preserve the original RIFF instance order in project saves
                                        writeFlags |= EbxWriteFlags.DoNotSort;
                                    }

                                    using (EbxBaseWriter ebxWriter = EbxBaseWriter.CreateProjectWriter(new MemoryStream(), writeFlags))
                                    {
                                        ebxWriter.WriteAsset(asset, App.AssetManager.GetAsset(entry));
                                        buf = ebxWriter.ToByteArray();
                                    }
                                }
                            }
                        }

                        file.WriteEbx(record, buf);

                        if (updateDirtyState)
                            saved.Add(entry);
                    }
                    file.EndList();

                    // res
                    file.BeginList();
                    foreach (ResAssetEntry entry in App.AssetManager.EnumerateRes(modifiedOnly: true))
                    {
                        if (entry.IsLocked)
                        {
                            lockedRes.Add(entry);
                            continue;
                        }

                        current = entry.Name;
                        ProjectFile.ResRecord record = new ProjectFile.ResRecord
                        {
                            Name = entry.Name,
                            Linked = GetLinkedAssets(entry),
                            Bundles = GetBundleNames(entry.AddedBundles),
                            IsModified = entry.HasModifiedData
                        };

                        byte[] buffer = null;
                        if (entry.HasModifiedData)
                        {
                            record.Sha1 = entry.ModifiedEntry.Sha1;
                            record.OriginalSize = entry.ModifiedEntry.OriginalSize;
                            record.ResMeta = entry.ModifiedEntry.ResMeta;
                            record.UserData = entry.ModifiedEntry.UserData;

                            buffer = entry.ModifiedEntry.Data;
                            if (entry.ModifiedEntry.DataObject != null)
                            {
                                ModifiedResource md = entry.ModifiedEntry.DataObject as ModifiedResource;
                                buffer = md.Save();
                            }
                        }

                        file.WriteRes(record, buffer);

                        if (updateDirtyState)
                            saved.Add(entry);
                    }
                    file.EndList();

                    // chunks
                    List<ProjectFile.ChunkRecord> chunkRecords = new List<ProjectFile.ChunkRecord>();

                    file.BeginList();
                    foreach (ChunkAssetEntry entry in App.AssetManager.EnumerateChunks(modifiedOnly: true))
                    {
                        current = "chunk " + entry.Id;
                        ProjectFile.ChunkRecord record = new ProjectFile.ChunkRecord
                        {
                            Id = entry.Id,
                            Bundles = GetBundleNames(entry.AddedBundles),
                            FirstMip = entry.HasModifiedData ? entry.ModifiedEntry.FirstMip : entry.FirstMip,
                            H32 = entry.HasModifiedData ? entry.ModifiedEntry.H32 : entry.H32,
                            IsModified = entry.HasModifiedData
                        };

                        // superbundles the asset has been added to
                        foreach (int sbid in entry.AddedSuperBundles)
                            record.SuperBundles.Add(App.AssetManager.GetSuperBundle(sbid).Name);
                        chunkRecords.Add(record);

                        byte[] data = null;
                        if (entry.HasModifiedData)
                        {
                            record.Sha1 = entry.ModifiedEntry.Sha1;
                            record.LogicalOffset = entry.ModifiedEntry.LogicalOffset;
                            record.LogicalSize = entry.ModifiedEntry.LogicalSize;
                            record.RangeStart = entry.ModifiedEntry.RangeStart;
                            record.RangeEnd = entry.ModifiedEntry.RangeEnd;
                            record.AddToChunkBundle = entry.ModifiedEntry.AddToChunkBundle;
                            record.UserData = entry.ModifiedEntry.UserData;
                            data = entry.ModifiedEntry.Data;
                        }

                        file.WriteChunk(record, data);

                        if (updateDirtyState)
                            saved.Add(entry);
                    }
                    file.EndList();
                    current = null;

                    // custom actions. Frosty 1.0.6 reads one entry only, the plugins' entries go in the extra block
                    List<ICustomAssetCustomActionHandler> pluginHandlers = new List<ICustomAssetCustomActionHandler>();
                    foreach (string type in App.PluginManager.CustomAssetHandlers)
                    {
                        if (!saveFormat.IsFrosty106 || App.AssetManager.EnumerateCustomAssets(type, modifiedOnly: true).Any())
                            pluginHandlers.Add(App.PluginManager.GetCustomAssetHandler(type));
                    }

                    file.BeginList();
                    ICustomAssetCustomActionHandler legacyHandler = new LegacyCustomActionHandler();
                    current = "the legacy file edits";
                    legacyHandler.SaveToProject(writer);
                    current = null;
                    file.CountItem();

                    if (!saveFormat.IsFrosty106)
                    {
                        foreach (ICustomAssetCustomActionHandler customHandler in pluginHandlers)
                        {
                            current = "the edits of " + customHandler.GetType().Name;
                            customHandler.SaveToProject(writer);
                            current = null;
                            file.CountItem();
                        }
                        pluginHandlers.Clear();
                    }
                    file.EndList();

                    // what this layout cannot hold
                    if (file.WriteExtra(modSettings.Link, chunkRecords, pluginHandlers.Count))
                    {
                        foreach (ICustomAssetCustomActionHandler customHandler in pluginHandlers)
                        {
                            current = "the edits of " + customHandler.GetType().Name;
                            customHandler.SaveToProject(writer);
                            current = null;
                        }
                    }

                    if (lockedEbx.Count + lockedRes.Count > 0)
                    {
                        WriteLockedAssets(file, lockedEbx, lockedRes);
                        if (updateDirtyState)
                        {
                            saved.AddRange(lockedEbx);
                            saved.AddRange(lockedRes);
                        }
                    }
                }

                if (new FileInfo(tempFilename).Length == 0)
                    throw new IOException("the saved file came out empty");
            }
            catch (Exception e)
            {
                TryDelete(tempFilename);
                if (current != null)
                    throw new IOException(string.Format("{0} could not be saved: {1}", current, e.Message.TrimEnd('.')), e);
                throw;
            }

            try
            {
                // replace existing project
                File.Delete(fi.FullName);
                File.Move(tempFilename, fi.FullName);
                saveFailed = false;

                if (updateDirtyState)
                    App.Logger.Log("{0} saved in project format {1}, the one {2} opens", fi.Name, format.Version, format.Editor);
            }
            catch(IOException e) when ((e.HResult & 0x0000FFFF ) == 32)
            {
                Random r = new Random();

                backupFilename = fi.FullName.Replace(".fbproject", "_" + r.Next(1000, 9999).ToString("D4") + ".fbproject");

                try
                {
                    File.Move(tempFilename, backupFilename);
                }
                catch (Exception e2)
                {
                    throw new IOException(string.Format("{0} is being used by another process: {1}. The saved copy is {2}", fi.Name, e2.Message.TrimEnd('.'), tempFilename), e2);
                }

                FrostyMessageBox.Show(fi.Name + " is being used by another process and has failed to save.\n\nYour project has been saved and will now be loaded.", "Universal Frosty Editor");
                saveFailed = true;
            }
            catch (Exception e)
            {
                if (File.Exists(fi.FullName))
                {
                    TryDelete(tempFilename);
                    throw;
                }
                throw new IOException(string.Format("{0} could not be put in place: {1}. The saved copy is {2}", fi.Name, e.Message.TrimEnd('.'), tempFilename), e);
            }

            foreach (AssetEntry entry in saved)
                entry.IsDirty = false;
            if (updateDirtyState)
            {
                modSettings.ClearDirtyFlag();
                App.AssetManager.HasUnsavedRevert = false;
            }
        }

        private static void WriteLockedAssets(ProjectFileWriter file, List<EbxAssetEntry> lockedEbx, List<ResAssetEntry> lockedRes)
        {
            file.BeginKept();

            file.BeginList();
            foreach (EbxAssetEntry entry in lockedEbx)
            {
                file.WriteKeptEbx(new ProjectFile.EbxRecord
                {
                    Name = entry.Name,
                    Linked = GetLinkedAssets(entry),
                    Bundles = GetBundleNames(entry.AddedBundles),
                    UserData = entry.ModifiedEntry.UserData,
                    Kept = entry.ModifiedEntry.Kept
                }, entry.IsAdded, entry.Guid);
            }
            file.EndList();

            file.BeginList();
            foreach (ResAssetEntry entry in lockedRes)
            {
                ProjectFile.AddedRes added = null;
                if (entry.IsAdded)
                    added = new ProjectFile.AddedRes { ResRid = entry.ResRid, ResType = entry.ResType, ResMeta = entry.ResMeta };

                file.WriteKeptRes(new ProjectFile.ResRecord
                {
                    Name = entry.Name,
                    Linked = GetLinkedAssets(entry),
                    Bundles = GetBundleNames(entry.AddedBundles),
                    ResMeta = entry.ModifiedEntry.ResMeta,
                    UserData = entry.ModifiedEntry.UserData,
                    Kept = entry.ModifiedEntry.Kept
                }, added);
            }
            file.EndList();

            file.EndKept();
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception)
            {
            }
        }

        public ModSettings GetModSettings()
        {
            return modSettings;
        }

        public void WriteToMod(string filename, ModSettings overrideSettings)
        {
            WriteToMod(filename, overrideSettings, CancellationToken.None);
        }

        public void WriteToMod(string filename, ModSettings overrideSettings, CancellationToken cancelToken)
        {
            WriteToMod(filename, overrideSettings, false, cancelToken);
        }

        public void WriteToMod(string filename, ModSettings overrideSettings, bool editorLaunch, CancellationToken cancelToken)
        {
            using (FrostyModWriter writer = new FrostyModWriter(new FileStream(filename, FileMode.Create), overrideSettings))
                writer.WriteProject(this, editorLaunch, cancelToken);
        }

        private static List<ProjectFile.LinkedAsset> GetLinkedAssets(AssetEntry entry)
        {
            List<ProjectFile.LinkedAsset> linked = new List<ProjectFile.LinkedAsset>();
            foreach (AssetEntry linkedEntry in entry.LinkedAssets)
            {
                if (linkedEntry is ChunkAssetEntry chunkEntry)
                    linked.Add(new ProjectFile.LinkedAsset { Type = "chunk", Id = chunkEntry.Id });
                else
                    linked.Add(new ProjectFile.LinkedAsset { Type = linkedEntry.AssetType, Name = linkedEntry.Name });
            }
            return linked;
        }

        private static List<string> GetBundleNames(List<int> bundleIds)
        {
            List<string> names = new List<string>();
            foreach (int bid in bundleIds)
                names.Add(App.AssetManager.GetBundleEntry(bid).Name);
            return names;
        }

        public static void SaveLinkedAssets(AssetEntry entry, NativeWriter writer)
        {
            writer.Write(entry.LinkedAssets.Count);
            foreach (AssetEntry linkedEntry in entry.LinkedAssets)
            {
                writer.WriteNullTerminatedString(linkedEntry.AssetType);
                if (linkedEntry is ChunkAssetEntry assetEntry)
                    writer.Write(assetEntry.Id);
                else
                    writer.WriteNullTerminatedString(linkedEntry.Name);
            }
        }

        public static List<AssetEntry> LoadLinkedAssets(NativeReader reader)
        {
            int numItems = reader.ReadInt();
            List<AssetEntry> linkedEntries = new List<AssetEntry>();

            for (int i = 0; i < numItems; i++)
            {
                string type = reader.ReadNullTerminatedString();
                if (type == "ebx")
                {
                    string name = reader.ReadNullTerminatedString();
                    EbxAssetEntry ebxEntry = App.AssetManager.GetEbxEntry(name);
                    if (ebxEntry != null)
                        linkedEntries.Add(ebxEntry);
                }
                else if (type == "res")
                {
                    string name = reader.ReadNullTerminatedString();
                    ResAssetEntry resEntry = App.AssetManager.GetResEntry(name);
                    if (resEntry != null)
                        linkedEntries.Add(resEntry);
                }
                else if (type == "chunk")
                {
                    Guid id = reader.ReadGuid();
                    ChunkAssetEntry chunkEntry = App.AssetManager.GetChunkEntry(id);
                    if (chunkEntry != null)
                        linkedEntries.Add(chunkEntry);
                }
                else
                {
                    string name = reader.ReadNullTerminatedString();
                    AssetEntry customEntry = App.AssetManager.GetCustomAssetEntry(type, name);
                    if (customEntry != null)
                        linkedEntries.Add(customEntry);
                }
            }

            return linkedEntries;
        }

        public static void LoadLinkedAssets(DbObject asset, AssetEntry entry, uint version)
        {
            if (version == 2)
            {
                // old projects can only store one linked asset
                string linkedAssetType = asset.GetValue<string>("linkedAssetType");
                if (linkedAssetType == "res")
                {
                    string name = asset.GetValue<string>("linkedAssetId");
                    entry.LinkedAssets.Add(App.AssetManager.GetResEntry(name));
                }
                else if (linkedAssetType == "chunk")
                {
                    Guid id = asset.GetValue<Guid>("linkedAssetId");
                    entry.LinkedAssets.Add(App.AssetManager.GetChunkEntry(id));
                }
            }
            else
            {
                foreach (DbObject linkedAsset in asset.GetValue<DbObject>("linkedAssets"))
                {
                    string type = linkedAsset.GetValue<string>("type");
                    if (type == "ebx")
                    {
                        string name = linkedAsset.GetValue<string>("id");
                        EbxAssetEntry ebxEntry = App.AssetManager.GetEbxEntry(name);
                        if (ebxEntry != null)
                            entry.LinkedAssets.Add(ebxEntry);
                    }
                    else if (type == "res")
                    {
                        string name = linkedAsset.GetValue<string>("id");
                        ResAssetEntry resEntry = App.AssetManager.GetResEntry(name);
                        if (resEntry != null)
                            entry.LinkedAssets.Add(resEntry);
                    }
                    else if (type == "chunk")
                    {
                        Guid id = linkedAsset.GetValue<Guid>("id");
                        ChunkAssetEntry chunkEntry = App.AssetManager.GetChunkEntry(id);
                        if (chunkEntry != null)
                            entry.LinkedAssets.Add(chunkEntry);
                    }
                    else
                    {
                        string name = linkedAsset.GetValue<string>("id");
                        AssetEntry customEntry = App.AssetManager.GetCustomAssetEntry(type, name);
                        if (customEntry != null)
                            entry.LinkedAssets.Add(customEntry);
                    }
                }
            }
        }

        private static string ListNames(List<string> names)
        {
            string text = string.Join(", ", names.Take(10));
            return names.Count > 10 ? string.Format("{0} and {1} more", text, names.Count - 10) : text;
        }

        private bool InternalLoad(Stream stream)
        {
            // [Editor fix] the whole file is checked first, so a project that can't be read leaves the open one alone
            ProjectFile file;
            try
            {
                file = ProjectFile.Read(stream);
            }
            catch (InvalidDataException e)
            {
                LoadError = e.Message;
                return false;
            }

            uint version = file.Version;
            gameProfile = file.Profile;
            gameVersion = file.GameVersion;

            // load profile if one isn't already loaded
            if (!ProfilesLibrary.HasLoadedProfile)
            {
                App.ClearProfileData();

                requiresNewProfile = true;
                App.LoadProfile(gameProfile);
            }
            else
            {
                // only load project if it's using the same profile as the one loaded
                if (gameProfile.ToLower() != ProfilesLibrary.ProfileName.ToLower())
                {
                    LoadError = string.Format("it is a {0} project, and {1} is loaded", ProfilesLibrary.FindDisplayName(gameProfile), ProfilesLibrary.DisplayName);
                    return false;
                }

                // if it is the same project, reset and revert all of the current assets
                App.AssetManager.Reset();
                App.WhitelistedBundles.Clear();
            }
            EditsReverted = true;

            bool assetsLoaded = false;
            FrostyTaskCallback load = (task) =>
            {
                task.Update(filename);

                Dictionary<int, AssetEntry> h32map = new Dictionary<int, AssetEntry>();

                creationDate = new DateTime(file.CreationTicks);
                modifiedDate = new DateTime(file.ModifiedTicks);

                modSettings.Title = file.Title;
                modSettings.Author = file.Author;
                modSettings.Category = file.Category;
                modSettings.Version = file.ModVersion;
                modSettings.Description = file.Description;
                modSettings.Link = file.Link;
                modSettings.DexResourceName = file.DexResourceName;

                if (file.Icon.Length > 0)
                    modSettings.Icon = file.ReadData(stream, file.Icon);

                for (int i = 0; i < 4; i++)
                {
                    if (file.Screenshots[i].Length > 0)
                        modSettings.SetScreenshot(i, file.ReadData(stream, file.Screenshots[i]));
                }

                if (file.DexResource.Length > 0)
                    modSettings.DEXResource = file.ReadData(stream, file.DexResource);

                modSettings.ClearDirtyFlag();

                // -----------------------------------------------------------------------------
                // added data
                // -----------------------------------------------------------------------------

                foreach (ProjectFile.AddedBundle bundle in file.AddedBundles)
                    App.AssetManager.AddBundle(bundle.Name, (BundleType)bundle.Type, App.AssetManager.GetSuperBundleId(bundle.SuperBundle));

                foreach (ProjectFile.AddedEbx ebx in file.AddedEbxAssets)
                {
                    EbxAssetEntry entry = new EbxAssetEntry
                    {
                        Name = ebx.Name,
                        Guid = ebx.Guid
                    };
                    App.AssetManager.AddEbx(entry);
                }

                foreach (ProjectFile.AddedRes res in file.AddedResAssets)
                {
                    ResAssetEntry entry = new ResAssetEntry
                    {
                        Name = res.Name,
                        ResRid = res.ResRid,
                        ResType = res.ResType,
                        ResMeta = res.ResMeta
                    };
                    App.AssetManager.AddRes(entry);
                }

                foreach (ProjectFile.AddedChunk chunk in file.AddedChunks)
                {
                    ChunkAssetEntry newEntry = new ChunkAssetEntry
                    {
                        Id = chunk.Id,
                        H32 = chunk.H32
                    };
                    App.AssetManager.AddChunk(newEntry);
                }

                // -----------------------------------------------------------------------------
                // modified data
                // -----------------------------------------------------------------------------

                List<string> missing = new List<string>();
                List<string> locked = new List<string>();

                // ebx
                foreach (ProjectFile.EbxRecord record in file.Ebx)
                {
                    List<AssetEntry> linkedEntries = ResolveLinkedAssets(record.Linked);
                    List<int> bundles = ResolveBundles(record.Bundles);

                    EbxAssetEntry entry = App.AssetManager.GetEbxEntry(record.Name);
                    if (entry != null)
                    {
                        entry.LinkedAssets.AddRange(linkedEntries);
                        entry.AddedBundles.AddRange(bundles);

                        if (record.IsModified)
                        {
                            byte[] data = file.ReadData(stream, record.Data);

                            entry.ModifiedEntry = new ModifiedAssetEntry
                            {
                                IsTransientModified = record.IsTransientModified,
                                UserData = record.UserData
                            };

                            if (record.Kept != null)
                            {
                                record.Kept.Data = data;
                                entry.Lock(record.Kept);
                                locked.Add(entry.Name);
                            }
                            else if (record.IsCustomHandler)
                            {
                                // store as modified resource data object
                                entry.ModifiedEntry.DataObject = ReadPluginEdits(record.Name, data);
                            }
                            else
                            {
                                if (!entry.IsAdded && App.PluginManager.GetCustomHandler(entry.Type) != null)
                                {
                                    // @todo: throw some kind of error
                                }

                                // store as a regular ebx
                                try
                                {
                                    using (EbxReader ebxReader = EbxReader.CreateProjectReader(new MemoryStream(data), App.FileSystemManager, version))
                                    {
                                        EbxAsset asset = ebxReader.ReadAsset<EbxAsset>();
                                        entry.ModifiedEntry.DataObject = asset;
                                        if (asset.HasReadErrors)
                                        {
                                            asset.KeptProjectData = data;
                                            App.Logger.LogWarning("{0} was not read completely, so the project keeps it as it was saved and it can't be exported: {1}", record.Name, string.Join("; ", asset.ReadErrors));
                                        }

                                        if (entry.IsAdded)
                                            entry.Type = asset.RootObject.GetType().Name;
                                        entry.ModifiedEntry.DependentAssets.AddRange(asset.Dependencies);
                                    }
                                }
                                catch (Exception e)
                                {
                                    throw new InvalidDataException(string.Format("the edits to {0} could not be read: {1}", record.Name, e.Message), e);
                                }
                            }

                            entry.OnModified();
                        }

                        int hash = Fnv1.HashString(entry.Name);
                        if (!h32map.ContainsKey(hash))
                            h32map.Add(hash, entry);
                    }
                    else if (record.IsModified)
                        missing.Add(record.Name);
                }

                // res
                foreach (ProjectFile.ResRecord record in file.Res)
                {
                    List<AssetEntry> linkedEntries = ResolveLinkedAssets(record.Linked);
                    List<int> bundles = ResolveBundles(record.Bundles);

                    ResAssetEntry entry = App.AssetManager.GetResEntry(record.Name);
                    if (entry != null)
                    {
                        entry.LinkedAssets.AddRange(linkedEntries);
                        entry.AddedBundles.AddRange(bundles);

                        if (record.IsModified)
                        {
                            byte[] data = file.ReadData(stream, record.Data);

                            entry.ModifiedEntry = new ModifiedAssetEntry
                            {
                                Sha1 = record.Sha1,
                                OriginalSize = record.OriginalSize,
                                ResMeta = record.ResMeta,
                                UserData = record.UserData
                            };

                            if (record.Kept != null)
                            {
                                record.Kept.Data = data;
                                entry.Lock(record.Kept);
                                locked.Add(entry.Name);
                            }
                            else if (record.Sha1 == Sha1.Zero)
                            {
                                // store as modified resource data object
                                entry.ModifiedEntry.DataObject = ReadPluginEdits(record.Name, data);
                            }
                            else
                            {
                                if (!entry.IsAdded && App.PluginManager.GetCustomHandler((ResourceType)entry.ResType) != null)
                                {
                                    // @todo: throw some kind of error here
                                }

                                // store as normal data
                                entry.ModifiedEntry.Data = data;
                            }

                            entry.OnModified();
                        }

                        int hash = Fnv1.HashString(entry.Name);
                        if (!h32map.ContainsKey(hash))
                            h32map.Add(hash, entry);
                    }
                    else if (record.IsModified)
                        missing.Add(record.Name);
                }

                // chunks
                foreach (ProjectFile.ChunkRecord record in file.Chunks)
                {
                    List<int> bundles = ResolveBundles(record.Bundles);
                    List<int> superBundles = new List<int>();
                    foreach (string superBundleName in record.SuperBundles)
                    {
                        int sbid = App.AssetManager.GetSuperBundleId(superBundleName);
                        if (sbid != -1)
                            superBundles.Add(sbid);
                    }

                    ChunkAssetEntry entry = App.AssetManager.GetChunkEntry(record.Id);

                    if (entry == null && record.IsModified)
                    {
                        // hack: since chunks are not modified by FrostEd patches, instead a new one
                        // is added when something that uses a chunk is modified. If an existing chunk
                        // from a project is missing, a new one is created, and its linked resource
                        // is used to fill in the bundles (this may fail if a chunk is not meant to be
                        // in any bundles)

                        ChunkAssetEntry newEntry = new ChunkAssetEntry
                        {
                            Id = record.Id,
                            H32 = record.H32
                        };
                        App.AssetManager.AddChunk(newEntry);

                        if (h32map.ContainsKey(newEntry.H32))
                        {
                            foreach (int bundleId in h32map[newEntry.H32].Bundles)
                                newEntry.AddToBundle(bundleId);
                        }
                        entry = newEntry;
                    }

                    if (entry != null)
                    {
                        entry.AddedBundles.AddRange(bundles);
                        entry.AddedSuperBundles.AddRange(superBundles);
                        if (record.IsModified)
                        {
                            entry.ModifiedEntry = new ModifiedAssetEntry
                            {
                                Sha1 = record.Sha1,
                                LogicalOffset = record.LogicalOffset,
                                LogicalSize = record.LogicalSize,
                                RangeStart = record.RangeStart,
                                RangeEnd = record.RangeEnd,
                                FirstMip = record.FirstMip,
                                H32 = record.H32,
                                AddToChunkBundle = record.AddToChunkBundle,
                                UserData = record.UserData,
                                Data = file.ReadData(stream, record.Data)
                            };
                            entry.OnModified();
                        }
                        else
                        {
                            entry.H32 = record.H32;
                            entry.FirstMip = record.FirstMip;
                        }
                    }
                }

                if (missing.Count > 0)
                    App.Logger.LogWarning("{0} has edits to assets that {1} does not have. They were left out: {2}", DisplayName, ProfilesLibrary.DisplayName, ListNames(missing));
                if (locked.Count > 0)
                    App.Logger.Log("{0} has locked assets this Editor can't read. They go into your mod unchanged: {1}", DisplayName, ListNames(locked));
                if (file.HasNewerKept)
                    App.Logger.LogWarning("{0} has locked assets saved by a newer Editor. They were left out, and saving the project drops them.", DisplayName);

                // custom actions
                assetsLoaded = true;
                if (file.CustomActionOffset < 0)
                    return;

                NativeReader reader = new ProjectReader(stream);
                reader.Position = file.CustomActionOffset;

                if (!LoadCustomActions(reader, version))
                    return;

                // what the project's layout could not hold, saved by this Editor after the custom actions
                ProjectFile.Extra extra = ProjectFile.ReadExtra(reader, out bool isNewer);
                if (isNewer)
                    App.Logger.LogWarning("{0} has extra data from a newer Editor. It was left out.", DisplayName);
                if (extra == null)
                    return;

                if (extra.Link != "")
                {
                    modSettings.Link = extra.Link;
                    modSettings.ClearDirtyFlag();
                }

                foreach (ProjectFile.ChunkRecord chunk in extra.Chunks)
                {
                    ChunkAssetEntry entry = App.AssetManager.GetChunkEntry(chunk.Id);
                    foreach (string superBundle in chunk.SuperBundles)
                    {
                        int sbid = App.AssetManager.GetSuperBundleId(superBundle);
                        if (entry != null && sbid != -1 && !entry.AddedSuperBundles.Contains(sbid))
                            entry.AddedSuperBundles.Add(sbid);
                    }
                }

                LoadCustomActions(reader, version);
            };

            FrostyTaskWindow.Show("Loading Project", "", (task) =>
            {
                try
                {
                    load(task);
                }
                catch (Exception e)
                {
                    // a custom action list that ends early keeps the assets, as before
                    if (!(assetsLoaded && e is EndOfStreamException))
                        LoadError = e.Message;
                }
            });

            if (LoadError != null)
            {
                // [Fork] drop what was read so far
                App.AssetManager.Reset();
                return false;
            }

            App.Logger.Log("{0} uses project format {1}, the one {2} saves", DisplayName, version, file.Format.Editor);
            return true;
        }

        private static ModifiedResource ReadPluginEdits(string name, byte[] data)
        {
            try
            {
                return ModifiedResource.Read(data);
            }
            catch (Exception e)
            {
                throw new InvalidDataException(string.Format("the edits to {0} could not be read: {1}", name, e.Message), e);
            }
        }

        // false when the list had to be left early
        private bool LoadCustomActions(NativeReader reader, uint version)
        {
            int numItems = reader.ReadInt();
            for (int i = 0; i < numItems; i++)
            {
                string typeString = reader.ReadNullTerminatedString();
                long position = reader.Position;

                ICustomAssetCustomActionHandler actionHandler = new LegacyCustomActionHandler();
                actionHandler.LoadFromProject(version, reader, typeString);

                foreach (var test in App.PluginManager.CustomAssetHandlers)
                {
                    actionHandler = App.PluginManager.GetCustomAssetHandler(test);
                    actionHandler.LoadFromProject(version, reader, typeString);
                }
                // [Editor fix] a project that was only opened said it had changes to save
                foreach (AssetEntry entry in App.AssetManager.EnumerateCustomAssets(typeString, true))
                    entry.IsDirty = false;

                // @hack: fixes an issue where v11 projects incorrectly wrote a null custom handler
                if (version < 12)
                    return false;

                // [Editor fix] data for a plugin that isn't installed can't be skipped over, so stop here
                if (reader.Position == position)
                {
                    App.Logger.LogWarning("{0} has '{1}' edits made with a plugin this Editor does not have. They were left out.", DisplayName, typeString);
                    return false;
                }
            }
            return true;
        }

        internal static List<AssetEntry> ResolveLinkedAssets(List<ProjectFile.LinkedAsset> linkedAssets)
        {
            List<AssetEntry> linkedEntries = new List<AssetEntry>();
            foreach (ProjectFile.LinkedAsset linkedAsset in linkedAssets)
            {
                AssetEntry linkedEntry;
                if (linkedAsset.Type == "ebx")
                    linkedEntry = App.AssetManager.GetEbxEntry(linkedAsset.Name);
                else if (linkedAsset.Type == "res")
                    linkedEntry = App.AssetManager.GetResEntry(linkedAsset.Name);
                else if (linkedAsset.Type == "chunk")
                    linkedEntry = App.AssetManager.GetChunkEntry(linkedAsset.Id);
                else
                    linkedEntry = App.AssetManager.GetCustomAssetEntry(linkedAsset.Type, linkedAsset.Name);

                if (linkedEntry != null)
                    linkedEntries.Add(linkedEntry);
            }
            return linkedEntries;
        }

        internal static List<int> ResolveBundles(List<string> bundleNames)
        {
            List<int> bundles = new List<int>();
            foreach (string bundleName in bundleNames)
            {
                int bid = App.AssetManager.GetBundleId(bundleName);
                if (bid != -1)
                    bundles.Add(bid);
            }
            return bundles;
        }

        private bool LegacyLoad(string inFilename)
        {
            Dictionary<int, AssetEntry> h32map = new Dictionary<int, AssetEntry>();

            DbObject project = null;
            using (DbReader reader = new DbReader(new FileStream(inFilename, FileMode.Open, FileAccess.Read), null))
                project = reader.ReadDbObject();

            uint version = project.GetValue<uint>("version");
            if (version > FormatVersion)
                return false;

            string gameProfile = project.GetValue<string>("gameProfile", ProfilesLibrary.ProfileName);
            if (gameProfile.ToLower() != ProfilesLibrary.ProfileName.ToLower())
                return false;

            creationDate = new DateTime(project.GetValue<long>("creationDate"));
            modifiedDate = new DateTime(project.GetValue<long>("modifiedDate"));
            gameVersion = project.GetValue<uint>("gameVersion");

            DbObject modObj = project.GetValue<DbObject>("modSettings");
            if (modObj != null)
            {
                modSettings.Title = modObj.GetValue("title", "");
                modSettings.Author = modObj.GetValue("author", "");
                modSettings.Category = modObj.GetValue("category", "");
                modSettings.Version = modObj.GetValue("version", "");
                modSettings.Description = modObj.GetValue("description", "");
                modSettings.Icon = modObj.GetValue<byte[]>("icon");
                modSettings.SetScreenshot(0, modObj.GetValue<byte[]>("screenshot1"));
                modSettings.SetScreenshot(1, modObj.GetValue<byte[]>("screenshot2"));
                modSettings.SetScreenshot(2, modObj.GetValue<byte[]>("screenshot3"));
                modSettings.SetScreenshot(3, modObj.GetValue<byte[]>("screenshot4"));
                modSettings.ClearDirtyFlag();
            }

            // load added assets first
            DbObject addedObjs = project.GetValue<DbObject>("added");
            if (addedObjs != null)
            {
                foreach (DbObject sbObj in addedObjs.GetValue<DbObject>("superbundles"))
                    App.AssetManager.AddSuperBundle(sbObj.GetValue<string>("name"));

                foreach (DbObject bObj in addedObjs.GetValue<DbObject>("bundles"))
                {
                    App.AssetManager.AddBundle(
                        bObj.GetValue<string>("name"),
                        (BundleType)bObj.GetValue<int>("type"),
                        App.AssetManager.GetSuperBundleId(bObj.GetValue<string>("superbundle"))
                        );
                }

                foreach (DbObject ebx in addedObjs.GetValue<DbObject>("ebx"))
                {
                    EbxAssetEntry newEntry = new EbxAssetEntry
                    {
                        Name = ebx.GetValue<string>("name"),
                        Guid = ebx.GetValue<Guid>("guid"),
                        Type = ebx.GetValue<string>("type", "UnknownAsset")
                    };
                    App.AssetManager.AddEbx(newEntry);
                }

                foreach (DbObject res in addedObjs.GetValue<DbObject>("res"))
                {
                    ResAssetEntry newEntry = new ResAssetEntry
                    {
                        Name = res.GetValue<string>("name"),
                        ResRid = (ulong)res.GetValue<long>("resRid"),
                        ResType = (uint)res.GetValue<int>("resType")
                    };
                    App.AssetManager.AddRes(newEntry);
                }

                foreach (DbObject chunk in addedObjs.GetValue<DbObject>("chunks"))
                {
                    ChunkAssetEntry newEntry = new ChunkAssetEntry
                    {
                        Id = chunk.GetValue<Guid>("id"),
                        H32 = chunk.GetValue<int>("H32")
                    };
                    App.AssetManager.AddChunk(newEntry);
                }
            }

            if (version < 6)
            {
                // prior to v6. Only chunks could be added
                foreach (DbObject chunk in project.GetValue<DbObject>("chunks"))
                {
                    if (chunk.GetValue<bool>("added"))
                    {
                        ChunkAssetEntry newEntry = new ChunkAssetEntry {Id = chunk.GetValue<Guid>("id")};
                        App.AssetManager.AddChunk(newEntry);
                    }
                }
            }

            DbObject modifiedObjs = project.GetValue<DbObject>("modified") ?? project;

            foreach (DbObject res in modifiedObjs.GetValue<DbObject>("res"))
            {
                ResAssetEntry entry = App.AssetManager.GetResEntry(res.GetValue<string>("name"));
                if (entry == null)
                {
                    // not sure what to do in this scenario
                }

                if (entry != null)
                {
                    LoadLinkedAssets(res, entry, version);
                    if (res.HasValue("data"))
                    {
                        entry.ModifiedEntry = new ModifiedAssetEntry
                        {
                            Sha1 = res.GetValue<Sha1>("sha1"),
                            OriginalSize = res.GetValue<long>("originalSize"),
                            Data = res.GetValue<byte[]>("data"),
                            ResMeta = res.GetValue<byte[]>("meta")
                        };
                    }

                    if (res.HasValue("bundles"))
                    {
                        DbObject bundles = res.GetValue<DbObject>("bundles");
                        foreach (string bundle in bundles)
                            entry.AddedBundles.Add(App.AssetManager.GetBundleId(bundle));
                    }

                    int hash = Fnv1.HashString(entry.Name);
                    if (!h32map.ContainsKey(hash))
                        h32map.Add(hash, entry);
                }
            }
            foreach (DbObject ebx in modifiedObjs.GetValue<DbObject>("ebx"))
            {
                EbxAssetEntry entry = App.AssetManager.GetEbxEntry(ebx.GetValue<string>("name"));
                if (entry == null)
                {
                    // not sure what to do in this scenario
                }

                if (entry != null)
                {
                    LoadLinkedAssets(ebx, entry, version);
                    if (ebx.HasValue("data"))
                    {
                        entry.ModifiedEntry = new ModifiedAssetEntry();
                        byte[] data = ebx.GetValue<byte[]>("data");

                        if (version < 7)
                        {
                            // old ebx stored as compressed byte stream
                            using (CasReader reader = new CasReader(new MemoryStream(data)))
                                data = reader.Read();
                        }

                        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystemManager))
                        {
                            EbxAsset asset = reader.ReadAsset<EbxAsset>();
                            entry.ModifiedEntry.DataObject = asset;
                        }

                        if (ebx.HasValue("transient"))
                            entry.ModifiedEntry.IsTransientModified = true;
                    }

                    if (ebx.HasValue("bundles"))
                    {
                        DbObject bundles = ebx.GetValue<DbObject>("bundles");
                        foreach (string bundle in bundles)
                            entry.AddedBundles.Add(App.AssetManager.GetBundleId(bundle));
                    }

                    int hash = Fnv1.HashString(entry.Name);
                    if (!h32map.ContainsKey(hash))
                        h32map.Add(hash, entry);
                }
            }
            foreach (DbObject chunk in modifiedObjs.GetValue<DbObject>("chunks"))
            {
                Guid id = chunk.GetValue<Guid>("id");
                ChunkAssetEntry entry = App.AssetManager.GetChunkEntry(id);

                if (entry == null)
                {
                    // hack: since chunks are not modified by FrostEd patches, instead a new one
                    // is added when something that uses a chunk is modified. If an existing chunk
                    // from a project is missing, a new one is created, and its linked resource
                    // is used to fill in the bundles (this may fail if a chunk is not meant to be
                    // in any bundles)

                    ChunkAssetEntry newEntry = new ChunkAssetEntry
                    {
                        Id = chunk.GetValue<Guid>("id"),
                        H32 = chunk.GetValue<int>("H32")
                    };
                    App.AssetManager.AddChunk(newEntry);

                    if (h32map.ContainsKey(newEntry.H32))
                    {
                        foreach (int bundleId in h32map[newEntry.H32].Bundles)
                            newEntry.AddToBundle(bundleId);
                    }
                    entry = newEntry;
                }

                if (chunk.HasValue("data"))
                {
                    entry.ModifiedEntry = new ModifiedAssetEntry
                    {
                        Sha1 = chunk.GetValue<Sha1>("sha1"),
                        Data = chunk.GetValue<byte[]>("data"),
                        LogicalOffset = chunk.GetValue<uint>("logicalOffset"),
                        LogicalSize = chunk.GetValue<uint>("logicalSize"),
                        RangeStart = chunk.GetValue<uint>("rangeStart"),
                        RangeEnd = chunk.GetValue<uint>("rangeEnd"),
                        FirstMip = chunk.GetValue<int>("firstMip", -1),
                        H32 = chunk.GetValue<int>("h32", 0),
                        AddToChunkBundle = chunk.GetValue<bool>("addToChunkBundle", true)
                    };
                }
                else
                {
                    entry.FirstMip = chunk.GetValue<int>("firstMip", -1);
                    entry.H32 = chunk.GetValue<int>("h32", 0);
                }

                if (chunk.HasValue("bundles"))
                {
                    DbObject bundles = chunk.GetValue<DbObject>("bundles");
                    foreach (string bundle in bundles)
                        entry.AddedBundles.Add(App.AssetManager.GetBundleId(bundle));
                }
            }

            if (version < 8)
            {
                foreach (EbxAssetEntry entry in App.AssetManager.EnumerateEbx(modifiedOnly: true))
                {
                    foreach (AssetEntry linkedEntry in entry.LinkedAssets)
                    {
                        if (linkedEntry is ChunkAssetEntry)
                            linkedEntry.ModifiedEntry.H32 = Fnv1.HashString(entry.Name.ToLower());
                    }
                }
                foreach (ResAssetEntry entry in App.AssetManager.EnumerateRes(modifiedOnly: true))
                {
                    foreach (AssetEntry linkedEntry in entry.LinkedAssets)
                    {
                        if (linkedEntry is ChunkAssetEntry)
                            linkedEntry.ModifiedEntry.H32 = Fnv1.HashString(entry.Name.ToLower());
                    }
                }
            }

            App.Logger.Log("{0} uses project format {1}, the one early Frosty Editor versions saved", DisplayName, version);
            return true;
        }
    }
}
