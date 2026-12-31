using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using FrostySdk.Ebx;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers;
using Frosty.Core.Windows;
using System.IO;
using System.Linq;
using System.Threading;
using FrostySdk.Managers.Entries;

namespace Frosty.Core.Viewport
{
    public class MeshVariationMaterial
    {
        public Guid MaterialGuid { get; private set; }
        public Guid MaterialVariationAssetGuid { get; private set; }
        public Guid MaterialVariationClassGuid { get; private set; }
        public object TextureParameters;

        public MeshVariationMaterial(dynamic ebxEntry)
        {
            MaterialGuid = ((PointerRef)ebxEntry.Material).External.ClassGuid;
            PointerRef MaterialVariation = (PointerRef)ebxEntry.MaterialVariation;
            MaterialVariationAssetGuid = MaterialVariation.External.FileGuid;
            MaterialVariationClassGuid = MaterialVariation.External.ClassGuid;

            // @hack
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.Battlefield1, ProfileVersion.Anthem,
                ProfileVersion.Battlefield5, ProfileVersion.Fifa20,
                ProfileVersion.PlantsVsZombiesBattleforNeighborville, ProfileVersion.NeedForSpeedHeat,
                ProfileVersion.Fifa21, ProfileVersion.Madden22,
                ProfileVersion.Fifa22, ProfileVersion.Battlefield2042,
                ProfileVersion.Madden23, ProfileVersion.NeedForSpeedUnbound, ProfileVersion.DeadSpace, ProfileVersion.DragonAgeTheVeilguard))
            {
                TextureParameters = ebxEntry.TextureParameters;
            }
        }
        public MeshVariationMaterial(Guid input1, Guid input2, Guid input3, List<dynamic> input4)
        {
            MaterialGuid = input1;
            MaterialVariationAssetGuid = input2;
            MaterialVariationClassGuid = input3;
            TextureParameters = input4;
        }
    }

    public class MeshVariation
    {
        public Guid MeshGuid { get; private set; }
        public uint AssetNameHash { get; private set; }
        public List<MeshVariationMaterial> Materials { get; } = new List<MeshVariationMaterial>();
        public List<Tuple<EbxImportReference, int>> DbLocations { get; private set; } = new List<Tuple<EbxImportReference, int>>();

        public MeshVariation(dynamic ebxEntry)
        {
            MeshGuid = ((PointerRef)ebxEntry.Mesh).External.FileGuid;

            try
            {
                AssetNameHash = ebxEntry.VariationAssetNameHash;
            }
            catch (Exception)
            {
                AssetNameHash = 1;
            }
            foreach (dynamic material in ebxEntry.Materials)
            {
                Materials.Add(new MeshVariationMaterial(material));
            }
        }
        public MeshVariation(uint hash, Guid guid, List<Tuple<EbxImportReference, int>> tups, List<MeshVariationMaterial> materials)
        {
            AssetNameHash = hash;
            MeshGuid = guid;
            DbLocations = tups;
            Materials = materials;
        }

        public MeshVariationMaterial GetMaterial(Guid materialGuid)
        {
            foreach (MeshVariationMaterial material in Materials)
            {
                if (material.MaterialGuid == materialGuid)
                    return material;
            }
            return null;
        }

        public void AddVariationDb(Guid fileGuid, Guid classGuid, int idx)
        {
            DbLocations.Add(new Tuple<EbxImportReference, int>(new EbxImportReference() { FileGuid = fileGuid, ClassGuid = classGuid }, idx));
        }
    }

    public class MeshVariationDbEntry
    {
        public const int ROOT_VARIATION = 0;

        public Guid Guid { get; private set; }
        public Dictionary<uint, MeshVariation> Variations { get; private set; } = new Dictionary<uint, MeshVariation>();

        public MeshVariationDbEntry(Guid inGuid)
        {
            Guid = inGuid;
        }

        public void Add(Guid fileGuid, Guid classGuid, int idx, dynamic obj)
        {
            uint assetNameHash = obj.VariationAssetNameHash;
            if (!Variations.ContainsKey(assetNameHash))
                Variations.Add(assetNameHash, new MeshVariation(obj));
            Variations[assetNameHash].AddVariationDb(fileGuid, classGuid, idx);
        }

        public MeshVariation GetVariation(uint hash) => !Variations.ContainsKey(hash) ? null : Variations[hash];

        public bool ContainsVariation(uint hash) => Variations.ContainsKey(hash);

        internal MeshVariationDbEntry Copy()
        {
            MeshVariationDbEntry copy = new MeshVariationDbEntry(Guid);
            foreach (KeyValuePair<uint, MeshVariation> variation in Variations)
                copy.Variations.Add(variation.Key, new MeshVariation(variation.Value.AssetNameHash, variation.Value.MeshGuid, variation.Value.DbLocations, variation.Value.Materials.Select(Copy).ToList()));
            return copy;
        }

        private static MeshVariationMaterial Copy(MeshVariationMaterial material)
        {
            List<dynamic> parameters = new List<dynamic>();
            foreach (dynamic parameter in (dynamic)material.TextureParameters ?? new object[0])
            {
                dynamic copy = TypeLibrary.CreateObject("TextureShaderParameter");
                copy.ParameterName = parameter.ParameterName;
                copy.Value = parameter.Value;
                parameters.Add(copy);
            }
            return new MeshVariationMaterial(material.MaterialGuid, material.MaterialVariationAssetGuid, material.MaterialVariationClassGuid, parameters);
        }
    }

    public static class MeshVariationDb
    {
        public static bool IsLoaded { get; set; }
        public static Dictionary<Guid, MeshVariationDbEntry> Entries { get => entries; set { entries = value; } }

        private static Dictionary<Guid, MeshVariationDbEntry> entries = new Dictionary<Guid, MeshVariationDbEntry>();
        public static Dictionary<Guid, MeshVariationDbEntry> ModifiedEntries { get => modifiedentries; set { modifiedentries = value; } }

        private static Dictionary<Guid, MeshVariationDbEntry> modifiedentries = new Dictionary<Guid, MeshVariationDbEntry>();

        // [Fork] the pictures on the tiles load them on a thread of their own. New lists are swapped in when they're complete
        private static readonly object sync = new object(), changeSync = new object();
        private static Dictionary<Guid, int> changes = new Dictionary<Guid, int>();
        private static readonly ConcurrentDictionary<Guid, MeshVariationDbEntry> originals = new ConcurrentDictionary<Guid, MeshVariationDbEntry>();
        private static int changedState;
        private static DateTime nextLook;
        private static uint progressNow;

        // a file that was cut off would be read on and on
        private class WholeReader : NativeReader
        {
            public WholeReader(Stream inStream) : base(inStream) { }

            protected override void FillBuffer(int numBytes)
            {
                if (stream.Read(buffer, 0, numBytes) < numBytes)
                    throw new EndOfStreamException();
            }
        }

        public static string CachePath => Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, App.FileSystemManager.CacheName + "_mvdb.cache");

        // no task when nothing shows the progress
        public static void LoadVariations(FrostyTaskWindow task)
        {
            bool wasLoaded = IsLoaded;
            // the other thread shows its progress here meanwhile
            while (!Monitor.TryEnter(sync, 200))
                task?.Update("Loading variation databases", progressNow);
            try
            {
                if (!wasLoaded && IsLoaded)
                    return;
                try
                {
                    ReadVariations(task);
                }
                // a damaged cache file is made again
                catch (Exception e) when (File.Exists(CachePath))
                {
                    DiagnosticLog.Detail($"The variations are read again: {e.Message}");
                    File.Delete(CachePath);
                    ReadVariations(task);
                }
            }
            finally
            {
                Monitor.Exit(sync);
            }
        }

        private static void ReadVariations(FrostyTaskWindow task)
        {
            int mvdbVersion = 1;


            if (ProfilesLibrary.IsLoaded(ProfileVersion.Fifa19 , ProfileVersion.Madden20,
                ProfileVersion.Fifa20, ProfileVersion.PlantsVsZombiesBattleforNeighborville,
                ProfileVersion.NeedForSpeedHeat,
                ProfileVersion.Fifa21, ProfileVersion.Madden22,
                ProfileVersion.Fifa22, ProfileVersion.Battlefield2042,
                ProfileVersion.Madden23, ProfileVersion.NeedForSpeedUnbound, ProfileVersion.DeadSpace, ProfileVersion.DragonAgeTheVeilguard))
            {
                IsLoaded = true;
                return;
            }

            uint totalCount = App.AssetManager.GetEbxCount("MeshVariationDatabase");
            uint index = 0;

            Dictionary<Guid, MeshVariationDbEntry> entries = new Dictionary<Guid, MeshVariationDbEntry>();
            task?.Update("Loading variation databases");

            string cache = CachePath;
            bool generateMVDB = true;

            if (File.Exists(cache))
            {
                using (NativeReader reader = new WholeReader(new FileStream(cache, FileMode.Open, FileAccess.Read, FileShare.Read)))
                {
                    if (reader.ReadInt() == mvdbVersion)
                    {
                        generateMVDB = false;
                        int count = reader.ReadInt();
                        for (int i = 0; i < count; i++)
                        {
                            Guid guid = reader.ReadGuid();
                            MeshVariationDbEntry mvEntry = new MeshVariationDbEntry(guid);
                            int varCount = reader.ReadInt();
                            for (int j = 0; j < varCount; j++)
                            {
                                uint var = reader.ReadUInt();
                                uint nameHash = reader.ReadUInt();
                                Guid meshGuid = reader.ReadGuid();

                                List<Tuple<EbxImportReference, int>> tuples = new List<Tuple<EbxImportReference, int>>();
                                int dbCount = reader.ReadInt();
                                for (int i2 = 0; i2 < dbCount; i2++)
                                {
                                    EbxImportReference ebxRef = new EbxImportReference() { FileGuid = reader.ReadGuid(), ClassGuid = reader.ReadGuid() };
                                    int tup2 = reader.ReadInt();
                                    tuples.Add(new Tuple<EbxImportReference, int>(ebxRef, tup2));
                                }
                                List<MeshVariationMaterial> materials = new List<MeshVariationMaterial>();
                                int matCount = reader.ReadInt();
                                for (int i2 = 0; i2 < matCount; i2++)
                                {
                                    Guid MaterialGuid = reader.ReadGuid();
                                    Guid MaterialVariationAssetGuid = reader.ReadGuid();
                                    Guid MaterialVariationClassGuid = reader.ReadGuid();

                                    int texParamCount = reader.ReadInt();
                                    List<dynamic> texParams = new List<dynamic>();
                                    for (int i3 = 0; i3 < texParamCount; i3++)
                                    {
                                        PointerRef pr = new PointerRef(new EbxImportReference() { FileGuid = reader.ReadGuid(), ClassGuid = reader.ReadGuid() });
                                        CString cst = reader.ReadNullTerminatedString();
                                        dynamic texParam = TypeLibrary.CreateObject("TextureShaderParameter");
                                        texParam.Value = pr;
                                        texParam.ParameterName = cst;
                                        texParams.Add(texParam);
                                    }

                                    materials.Add(new MeshVariationMaterial(MaterialGuid, MaterialVariationAssetGuid, MaterialVariationClassGuid, texParams));
                                }
                                mvEntry.Variations.Add(var, new MeshVariation(nameHash, meshGuid, tuples, materials));
                            }
                            entries.Add(guid, mvEntry);
                        }
                    }
                    
                }
            }
            if (generateMVDB)
            {
                foreach (EbxAssetEntry ebx in App.AssetManager.EnumerateEbx("MeshVariationDatabase"))
                {
                    progressNow = (uint)((index / (float)totalCount) * 100);
                    task?.Update(progress: progressNow);
                    if (ebx.IsAdded)
                        continue;
                    EbxAsset asset = App.AssetManager.GetEbx(ebx, true);
                    {
                        dynamic db = asset.RootObject;
                        int j = 0;

                        foreach (dynamic v in db.Entries)
                        {
                            try
                            {
                                Guid meshGuid = ((PointerRef)v.Mesh).External.FileGuid;
                                if (!entries.ContainsKey(meshGuid))
                                    entries.Add(meshGuid, new MeshVariationDbEntry(meshGuid));
                                entries[meshGuid].Add(ebx.Guid, asset.RootInstanceGuid, j, v);
                            }
                            catch (Exception ex)
                            {
                                DiagnosticLog.Detail($"A variation in {ebx.Name} can't be read: {ex.Message}");
                            }

                            j++;
                        }
                    }
                    index++;
                }

                Entries = entries;
                IsLoaded = true;
                try
                {
                    WriteCache(cache, mvdbVersion, entries);
                }
                // then it takes as long again at the next start
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    DiagnosticLog.Detail($"The variations can't be kept: {e.Message}");
                }
            }
            Entries = entries;
            IsLoaded = true;
        }

        private static void WriteCache(string cache, int mvdbVersion, Dictionary<Guid, MeshVariationDbEntry> entries)
        {
            using (NativeWriter writer = new NativeWriter(new FileStream(cache + ".new", FileMode.Create)))
            {
                writer.Write(mvdbVersion);
                writer.Write(entries.Count);
                foreach (MeshVariationDbEntry mvdbEntry in entries.Values)
                {
                    writer.Write(mvdbEntry.Guid);
                    writer.Write(mvdbEntry.Variations.Count);
                    foreach (uint var in mvdbEntry.Variations.Keys)
                    {
                        writer.Write(var);
                        writer.Write(mvdbEntry.Variations[var].AssetNameHash);
                        writer.Write(mvdbEntry.Variations[var].MeshGuid);
                        writer.Write(mvdbEntry.Variations[var].DbLocations.Count);
                        foreach (Tuple<EbxImportReference, int> tup in mvdbEntry.Variations[var].DbLocations)
                        {
                            writer.Write(tup.Item1.FileGuid);
                            writer.Write(tup.Item1.ClassGuid);
                            writer.Write(tup.Item2);
                        }
                        writer.Write(mvdbEntry.Variations[var].Materials.Count);
                        foreach (MeshVariationMaterial mvMat in mvdbEntry.Variations[var].Materials)
                        {
                            writer.Write(mvMat.MaterialGuid);
                            writer.Write(mvMat.MaterialVariationAssetGuid);
                            writer.Write(mvMat.MaterialVariationClassGuid);
                            dynamic texParams = mvMat.TextureParameters;
                            if (texParams == null)
                            {
                                writer.Write(0);
                                continue;
                            }
                            writer.Write(texParams.Count);
                            foreach (dynamic texParam in texParams)
                            {
                                writer.Write(texParam.Value.External.FileGuid);
                                writer.Write(texParam.Value.External.ClassGuid);
                                writer.WriteNullTerminatedString(texParam.ParameterName);
                            }
                        }
                    }

                }
            }
            // half a file would be taken for a whole one
            File.Delete(cache);
            File.Move(cache + ".new", cache);
        }

        // [Fork] call it before an asset takes the parameters of an entry over. An edit of them there changes them here too, and Compare needs the game's
        public static void KeepOriginal(Guid meshGuid)
        {
            if (Entries.TryGetValue(meshGuid, out MeshVariationDbEntry entry))
                originals.GetOrAdd(meshGuid, guid => entry.Copy());
        }

        // [Fork] reads the changed databases again when the project has other ones than the last time. It looks every few seconds at most
        public static void FollowProject(bool now = false)
        {
            lock (changeSync)
            {
                if (!now && DateTime.UtcNow < nextLook)
                    return;
                nextLook = DateTime.UtcNow.AddSeconds(5);
                int state = ChangedState();
                if (state == changedState)
                    return;
                nextLook = DateTime.MinValue;
                ReadModifiedVariations(false);
                changedState = state;
                nextLook = DateTime.UtcNow.AddSeconds(5);
            }
        }

        // [Fork] 0 for a mesh that isn't in a changed database, else a number for what these say about it
        public static int ChangeOf(Guid meshGuid) => ChangeIn(changes, meshGuid);

        private static int ChangeIn(Dictionary<Guid, int> changes, Guid meshGuid) => changes.TryGetValue(meshGuid, out int change) ? change : 0;

        private static int ChangedState() => Controls.PictureOrder.StateOf(App.AssetManager.EnumerateEbx("MeshVariationDatabase", modifiedOnly: true).ToList());

        public static void LoadModifiedVariations()
        {
            lock (changeSync)
            {
                int state = ChangedState();
                ReadModifiedVariations(true);
                changedState = state;
            }
        }

        private static void ReadModifiedVariations(bool log)
        {
            // [Fork] DeadSpaceMaterials reads these databases itself, only the pictures on the tiles need to know about a change
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
            {
                Dictionary<Guid, int> found = new Dictionary<Guid, int>();
                foreach (EbxAssetEntry ebx in App.AssetManager.EnumerateEbx("MeshVariationDatabase", modifiedOnly: true).Where(e => e.HasModifiedData).ToList())
                {
                    int state = Controls.PictureOrder.StateOf(ebx);
                    foreach (dynamic v in ((dynamic)App.AssetManager.GetEbx(ebx).RootObject).Entries)
                    {
                        Guid meshGuid = ((PointerRef)v.Mesh).External.FileGuid;
                        found[meshGuid] = ChangeIn(found, meshGuid) * 31 + state | 1;
                    }
                }
                changes = found;
            }
            if (ProfilesLibrary.IsLoaded(ProfileVersion.Fifa19, ProfileVersion.Madden20,
                ProfileVersion.Fifa20, ProfileVersion.PlantsVsZombiesBattleforNeighborville,
                ProfileVersion.NeedForSpeedHeat,
                ProfileVersion.Fifa21, ProfileVersion.Madden22,
                ProfileVersion.Fifa22, ProfileVersion.Battlefield2042,
                ProfileVersion.Madden23, ProfileVersion.NeedForSpeedUnbound, ProfileVersion.DeadSpace, ProfileVersion.DragonAgeTheVeilguard))
            {
                IsLoaded = true;
                return;
            }

            Dictionary<Guid, MeshVariationDbEntry> modifiedentries = new Dictionary<Guid, MeshVariationDbEntry>();

            foreach (EbxAssetEntry ebx in App.AssetManager.EnumerateEbx("MeshVariationDatabase").ToList().Where(o => o.IsModified == true))
            {
                if (log)
                    App.Logger.Log(ebx.Name);
                EbxAsset asset = App.AssetManager.GetEbx(ebx);
                {
                    dynamic db = asset.RootObject;
                    int j = 0;

                    foreach (dynamic v in db.Entries)
                    {
                        try
                        {
                            Guid meshGuid = ((PointerRef)v.Mesh).External.FileGuid;
                            if (!modifiedentries.ContainsKey(meshGuid))
                                modifiedentries.Add(meshGuid, new MeshVariationDbEntry(meshGuid));
                            modifiedentries[meshGuid].Add(ebx.Guid, asset.RootInstanceGuid, j, v);
                        }
                        catch (Exception ex)
                        {
                            DiagnosticLog.Detail($"A variation in {ebx.Name} can't be read: {ex.Message}");
                        }

                        j++;
                    }
                }
            }
            changes = modifiedentries.Values.ToDictionary(m => m.Guid, StateOf);
            ModifiedEntries = modifiedentries;
        }

        private static int StateOf(MeshVariationDbEntry entry)
        {
            int state = 0;
            Entries.TryGetValue(entry.Guid, out MeshVariationDbEntry game);
            foreach (KeyValuePair<uint, MeshVariation> variation in entry.Variations)
            {
                // a changed database has all its other meshes as they were
                int own = StateOf(variation.Value);
                if (game?.GetVariation(variation.Key) is MeshVariation same && StateOf(same) == own)
                    continue;
                state = state * 31 + own | 1;
            }
            return state;
        }

        private static int StateOf(MeshVariation variation)
        {
            int state = 0;
            foreach (MeshVariationMaterial material in variation.Materials)
            {
                state = ((state * 31 + material.MaterialGuid.GetHashCode()) * 31 + material.MaterialVariationAssetGuid.GetHashCode()) * 31 + material.MaterialVariationClassGuid.GetHashCode();
                foreach (dynamic parameter in (dynamic)material.TextureParameters ?? new object[0])
                    state = (state * 31 + (((string)parameter.ParameterName)?.GetHashCode() ?? 0)) * 31 + ((PointerRef)parameter.Value).External.FileGuid.GetHashCode();
            }
            return state;
        }

        public static MeshVariationDbEntry GetVariations(Guid meshGuid)
        {
            Dictionary<Guid, MeshVariationDbEntry> entries = Entries, modifiedentries = ModifiedEntries;
            if (App.AssetManager.IsReadingOriginals)
                return originals.TryGetValue(meshGuid, out MeshVariationDbEntry original) || entries.TryGetValue(meshGuid, out original) ? original : null;
            if ((entries.Count == 0 & modifiedentries.Count == 0) || (!entries.ContainsKey(meshGuid) & !modifiedentries.ContainsKey(meshGuid)))
                return null;
            if (!modifiedentries.ContainsKey(meshGuid))
                return entries[meshGuid];
            else
            {
                MeshVariationDbEntry modifiedDBEntry = modifiedentries[meshGuid];
                if (!entries.ContainsKey(meshGuid))
                    return modifiedDBEntry;

                MeshVariationDbEntry originalDBEntry = entries[meshGuid];
                lock (modifiedDBEntry)
                {
                    foreach(uint key in originalDBEntry.Variations.Keys)
                    {
                        if (!modifiedDBEntry.Variations.ContainsKey(key))
                            modifiedDBEntry.Variations.Add(key, originalDBEntry.Variations[key]);
                    }
                }
                return modifiedDBEntry;
            }
        }

        public static MeshVariationDbEntry GetVariations(string name)
        {
            EbxAssetEntry entry = App.AssetManager.GetEbxEntry(name);
            return entry == null ? null : GetVariations(entry.Guid);
        }

        public static IEnumerable<MeshVariation> FindVariations(uint hash)
        {
            foreach (MeshVariationDbEntry entry in entries.Values)
            {
                if (entry.ContainsVariation(hash))
                    yield return entry.GetVariation(hash);
            }
        }
    }
}
