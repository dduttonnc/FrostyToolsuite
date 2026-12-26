using Frosty.Core;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using MeshSetPlugin.Resources;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace MeshSetPlugin
{
    // [DAV fix] before a mod is written or the game is launched, every mesh the project changed gets the depth
    // copies the shaders it is linked to are shipped with, so an older project is put right without a re-import
    public class DepthCopyExportAction : ExecutionAction
    {
        public override Action<ILogger, PluginManagerType, CancellationToken> PreExportAction => DepthCopyMaintenance.BeforeExport;

        public override Func<MeshRepairService.Request, MeshRepairService.Result> MeshRepair => DepthCopyModRepair.Run;
    }

    internal static class DepthCopyMaintenance
    {
        public static void BeforeExport(ILogger logger, PluginManagerType type, CancellationToken cancelToken)
        {
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
            {
                return;
            }

            // the creator's own choice at import holds here too
            if (!Config.Get("MeshSetImportLinkedDepthCopies", true, ConfigScope.Game)
                || Config.Get("MeshSetImportSingleDepthSection", false, ConfigScope.Game))
            {
                return;
            }

            // 'Kill Depth Sections' is the creator's choice to have no depth and no shadow, so copies they
            // emptied stay empty and only copies that hold the wrong thing are rebuilt
            bool restoreEmptied = !Config.Get("MeshSetImportKillDepthSections", false, ConfigScope.Game);

            // the project's own databases are read once, not again for every mesh
            Dictionary<Guid, Dictionary<int, List<Guid>>> links = MaterialShaders.ReadDatabases();

            HashSet<Guid> seen = new HashSet<Guid>();
            foreach (EbxAssetEntry entry in App.AssetManager.EnumerateEbx("SkinnedMeshAsset", modifiedOnly: true, includeLinked: true).ToList())
            {
                cancelToken.ThrowIfCancellationRequested();
                seen.Add(entry.Guid);
                // [Fork] goes out as the mod has it, and its materials can't be read
                if (entry.IsLocked)
                {
                    continue;
                }
                try
                {
                    Check(entry, links, logger, restoreEmptied);
                }
                catch (Exception e)
                {
                    logger.LogWarning("Depth copies: {0} was left as it is ({1})", entry.Filename, e.Message.TrimEnd('.'));
                }
            }

            // a database given other shader links, on a mesh the project does not hold itself
            foreach (Guid mesh in links.Keys)
            {
                cancelToken.ThrowIfCancellationRequested();
                if (seen.Contains(mesh))
                {
                    continue;
                }

                EbxAssetEntry entry = App.AssetManager.GetEbxEntry(mesh);
                if (entry?.Type == null || !TypeLibrary.IsSubClassOf(entry.Type, "SkinnedMeshAsset"))
                {
                    continue;
                }

                try
                {
                    // only worth reading the game's mesh when a database gives a material another shader
                    EbxAsset asset = App.AssetManager.GetEbx(entry);
                    if (MaterialShaders.SwitchesShaders(asset, entry, links))
                    {
                        Check(entry, links, logger, restoreEmptied, asset);
                    }
                }
                catch (Exception e)
                {
                    DiagnosticLog.Log($"Depth copies: {entry.Name} could not be read ({e.Message})");
                }
            }
        }

        private static void Check(EbxAssetEntry entry, Dictionary<Guid, Dictionary<int, List<Guid>>> links, ILogger logger, bool restoreEmptied, EbxAsset asset = null)
        {
            Rebuild rebuild = Build(entry, links, asset, restoreEmptied);
            if (rebuild == null || !rebuild.Changed)
            {
                return;
            }

            // only a mesh the mod already holds is written: the game's own stays as it is
            if (!rebuild.Res.IsModified)
            {
                logger.LogWarning("Depth copies: {0} is linked to other shaders now, but the mod does not hold the mesh itself, so the game keeps its own depth copies and that part can blur. Import the mesh into the project.", entry.Filename);
                return;
            }

            for (int i = 0; i < rebuild.MeshSet.Lods.Count; i++)
            {
                if (rebuild.Now[i].SequenceEqual(rebuild.Was[i]))
                {
                    continue;
                }

                Guid chunkId = rebuild.MeshSet.Lods[i].ChunkId;
                App.AssetManager.ModifyChunk(chunkId, rebuild.Now[i]);
                rebuild.Res.LinkAsset(App.AssetManager.GetChunkEntry(chunkId));
            }

            App.AssetManager.ModifyRes(rebuild.ResRid, rebuild.ResData, rebuild.ResMeta);
            entry.LinkAsset(rebuild.Res);
            logger.Log("Depth copies: repaired {0}, {1} per LOD, {2} of them in a new section.", entry.Filename, rebuild.Plan.CopiesPerLod, rebuild.Plan.SectionsAdded);
        }

        private class Rebuild
        {
            public ResAssetEntry Res;
            public ulong ResRid;
            public MeshSet MeshSet;
            public DepthCopyRepair.MeshPlan Plan;
            public byte[][] Was;
            public byte[][] Now;
            public byte[] ResData;
            public byte[] ResMeta;
            public bool Changed;
        }

        // Works out what the mesh should hold. Nothing in the project is changed, not even the resource meta
        private static Rebuild Build(EbxAssetEntry entry, Dictionary<Guid, Dictionary<int, List<Guid>>> links, EbxAsset asset, bool restoreEmptied)
        {
            if (asset == null)
            {
                asset = App.AssetManager.GetEbx(entry);
            }

            ulong resRid = ((dynamic)asset.RootObject).MeshSetResource;
            ResAssetEntry resEntry = App.AssetManager.GetResEntry(resRid);
            if (resEntry?.ResMeta == null)
            {
                return null;
            }

            MeshSet meshSet = App.AssetManager.GetResAs<MeshSet>(resEntry);
            if (meshSet == null || meshSet.Type != MeshType.MeshType_Skinned)
            {
                return null;
            }

            // the mesh holds the entry's own meta array and writes its offsets into it, so it is put back afterwards
            byte[] metaBefore = (byte[])resEntry.ResMeta.Clone();

            byte[] oldRes;
            using (Stream stream = App.AssetManager.GetRes(resEntry))
            {
                oldRes = ReadAll(stream);
            }

            // a mesh the writer does not hold completely is left alone rather than risk mangling it
            if (!DepthCopyRepair.WritesBackUnchanged(oldRes, metaBefore))
            {
                DiagnosticLog.Log($"Depth copies: {entry.Name} is left as it is, writing it back unchanged does not give the same bytes");
                return null;
            }

            // depth copies a creator emptied are filled again, which brings the mesh's shadow back
            DepthCopyRepair.MeshPlan plan = DepthCopyRepair.Plan(meshSet, MaterialShaders.Gather(asset, entry, links), restoreEmptied);
            if (plan.LeftAlone != null)
            {
                DiagnosticLog.Log($"Depth copies: {entry.Name} keeps the ones it has, {plan.LeftAlone}");
                return null;
            }

            Rebuild rebuild = new Rebuild
            {
                Res = resEntry,
                ResRid = resRid,
                MeshSet = meshSet,
                Plan = plan,
                Was = new byte[meshSet.Lods.Count][],
                Now = new byte[meshSet.Lods.Count][]
            };

            try
            {
                DepthCopyRepair.LodGeometry[] geometry = new DepthCopyRepair.LodGeometry[meshSet.Lods.Count];
                bool fits = true;
                for (int i = 0; i < meshSet.Lods.Count; i++)
                {
                    MeshSetLod lod = meshSet.Lods[i];
                    rebuild.Was[i] = LodData(lod);
                    geometry[i] = DepthCopyRepair.ReadLod(lod, rebuild.Was[i], lod.IndexUnitSize == 32);
                    fits = fits && DepthCopyRepair.AlreadyFits(plan, meshSet, i, geometry[i]);
                }

                // every part already writes depth the way the game does it, so the mesh is left exactly as it is
                if (fits)
                {
                    DiagnosticLog.Log($"Depth copies: {entry.Name} already holds every part");
                    return null;
                }

                for (int i = 0; i < meshSet.Lods.Count; i++)
                {
                    MeshSetLod lod = meshSet.Lods[i];
                    DepthCopyRepair.RebuildLod(plan, meshSet, i, geometry[i]);
                    rebuild.Now[i] = DepthCopyRepair.WriteLod(lod, geometry[i], lod.IndexUnitSize == 32);
                }

                DepthCopyRepair.RenumberSections(meshSet);
                rebuild.ResData = meshSet.SaveBytes();
                rebuild.ResMeta = (byte[])meshSet.ResourceMeta.Clone();
            }
            finally
            {
                resEntry.ResMeta = metaBefore;
            }

            // read our own output back: a mesh the writer cannot reproduce is not one to put in the project
            if (!DepthCopyRepair.WritesBackUnchanged(rebuild.ResData, rebuild.ResMeta))
            {
                DiagnosticLog.Log($"Depth copies: {entry.Name} is left as it is, the rebuilt mesh did not come back the same when it was read again");
                return null;
            }

            rebuild.Changed = !rebuild.ResData.SequenceEqual(oldRes)
                || !rebuild.ResMeta.SequenceEqual(metaBefore)
                || rebuild.Now.Where((data, i) => !data.SequenceEqual(rebuild.Was[i])).Any();
            return rebuild;
        }

        private static byte[] LodData(MeshSetLod lod)
        {
            ChunkAssetEntry chunk = lod.ChunkId == Guid.Empty ? null : App.AssetManager.GetChunkEntry(lod.ChunkId);
            if (chunk == null)
            {
                throw new InvalidDataException("one of its LODs has no data in the project");
            }

            using (Stream stream = App.AssetManager.GetChunk(chunk))
            {
                return ReadAll(stream);
            }
        }

        private static byte[] ReadAll(Stream stream)
        {
            if (stream == null)
            {
                throw new InvalidDataException("one of its parts could not be read");
            }

            using (stream)
            using (MemoryStream copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                return copy.ToArray();
            }
        }
    }

    // [DAV fix] every shader a material is drawn with: the mesh's own and the links in the project's own mesh
    // variation databases, which is where Replace Shaders writes
    internal static class MaterialShaders
    {
        public static Dictionary<int, List<Guid>> Gather(EbxAsset asset, EbxAssetEntry entry, Dictionary<Guid, Dictionary<int, List<Guid>>> links = null)
        {
            Dictionary<int, List<Guid>> shaders = new Dictionary<int, List<Guid>>();

            int material = 0;
            foreach (PointerRef matRef in ((dynamic)asset.RootObject).Materials)
            {
                Guid own = ((dynamic)matRef.Internal).Shader.Shader.External.FileGuid;
                shaders.Add(material++, own == Guid.Empty ? new List<Guid>() : new List<Guid> { own });
            }

            if (links == null)
            {
                links = ReadDatabases();
            }

            if (links.TryGetValue(entry.Guid, out Dictionary<int, List<Guid>> linked))
            {
                foreach (KeyValuePair<int, List<Guid>> pair in linked)
                {
                    if (!shaders.TryGetValue(pair.Key, out List<Guid> list))
                    {
                        continue;
                    }

                    foreach (Guid shader in pair.Value)
                    {
                        if (!list.Contains(shader))
                        {
                            list.Add(shader);
                        }
                    }
                }
            }

            return shaders;
        }

        // true when a database gives one of the mesh's materials a shader the mesh itself is not drawn with
        public static bool SwitchesShaders(EbxAsset asset, EbxAssetEntry entry, Dictionary<Guid, Dictionary<int, List<Guid>>> links)
        {
            if (!links.TryGetValue(entry.Guid, out Dictionary<int, List<Guid>> linked))
            {
                return false;
            }

            Dictionary<int, Guid> own = new Dictionary<int, Guid>();
            int material = 0;
            foreach (PointerRef matRef in ((dynamic)asset.RootObject).Materials)
            {
                own.Add(material++, ((dynamic)matRef.Internal).Shader.Shader.External.FileGuid);
            }

            foreach (KeyValuePair<int, List<Guid>> pair in linked)
            {
                foreach (Guid shader in pair.Value)
                {
                    if (!own.TryGetValue(pair.Key, out Guid mine) || shader != mine)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // every shader the project's own databases link to a mesh's materials, by mesh and material
        public static Dictionary<Guid, Dictionary<int, List<Guid>>> ReadDatabases()
        {
            Dictionary<Guid, Dictionary<int, List<Guid>>> links = new Dictionary<Guid, Dictionary<int, List<Guid>>>();
            foreach (EbxAssetEntry dbEntry in App.AssetManager.EnumerateEbx("MeshVariationDatabase", modifiedOnly: true))
            {
                EbxAsset db = App.AssetManager.GetEbx(dbEntry);
                foreach (dynamic variation in ((dynamic)db.RootObject).Entries)
                {
                    Guid mesh = ((PointerRef)variation.Mesh).External.FileGuid;
                    if (mesh == Guid.Empty)
                    {
                        continue;
                    }

                    if (!links.TryGetValue(mesh, out Dictionary<int, List<Guid>> materials))
                    {
                        links.Add(mesh, materials = new Dictionary<int, List<Guid>>());
                    }

                    // a database lists a mesh's materials in the mesh's own order
                    int position = 0;
                    foreach (dynamic databaseMaterial in variation.Materials)
                    {
                        Guid linked = databaseMaterial.SurfaceShaderGuid;
                        int material = position++;
                        if (linked == Guid.Empty)
                        {
                            continue;
                        }

                        if (!materials.TryGetValue(material, out List<Guid> shaders))
                        {
                            materials.Add(material, shaders = new List<Guid>());
                        }

                        if (!shaders.Contains(linked))
                        {
                            shaders.Add(linked);
                        }
                    }
                }
            }

            return links;
        }
    }
}
