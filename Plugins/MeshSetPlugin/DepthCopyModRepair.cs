using Frosty.Core;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using MeshSetPlugin.Resources;
using System;
using System.Collections.Generic;
using System.IO;

namespace MeshSetPlugin
{
    // [DAV fix] the Mod Manager hands a mod's mesh over here when the outfit repair is turned on
    internal static class DepthCopyModRepair
    {
        public static MeshRepairService.Result Run(MeshRepairService.Request request)
        {
            MeshRepairService.Result result = new MeshRepairService.Result();
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
            {
                result.LeftAlone = "only Veilguard meshes are built this way";
                return result;
            }

            ResAssetEntry entry = new ResAssetEntry { Name = request.Name, ResMeta = (byte[])request.Meta.Clone() };
            MeshSet meshSet = new MeshSet();
            using (NativeReader reader = new NativeReader(new MemoryStream(request.Res)))
            {
                meshSet.Read(reader, null, entry, null);
            }

            if (meshSet.Type != MeshType.MeshType_Skinned)
            {
                result.LeftAlone = "it is not a skinned mesh";
                return result;
            }

            if (!DepthCopyRepair.WritesBackUnchanged(request.Res, request.Meta))
            {
                result.LeftAlone = "writing it back unchanged does not give the same bytes";
                return result;
            }

            Dictionary<int, List<Guid>> shaders = Shaders(request, out string problem);
            if (shaders == null)
            {
                result.LeftAlone = problem;
                return result;
            }

            DepthCopyRepair.MeshPlan plan = DepthCopyRepair.Plan(meshSet, shaders, request.RestoreEmptied);
            if (plan.LeftAlone != null)
            {
                result.LeftAlone = plan.LeftAlone;
                return result;
            }

            DepthCopyRepair.LodGeometry[] geometry = new DepthCopyRepair.LodGeometry[meshSet.Lods.Count];
            byte[][] was = new byte[meshSet.Lods.Count][];
            bool fits = true;
            for (int i = 0; i < meshSet.Lods.Count; i++)
            {
                MeshSetLod lod = meshSet.Lods[i];
                was[i] = lod.ChunkId == Guid.Empty ? null : request.Chunk?.Invoke(lod.ChunkId);
                if (was[i] == null)
                {
                    result.LeftAlone = "the mod does not hold all of the mesh's data";
                    return result;
                }

                geometry[i] = DepthCopyRepair.ReadLod(lod, was[i], lod.IndexUnitSize == 32);
                fits = fits && DepthCopyRepair.AlreadyFits(plan, meshSet, i, geometry[i]);
            }

            if (fits)
            {
                result.LeftAlone = "every part of it already writes depth the way the game does";
                return result;
            }

            for (int i = 0; i < meshSet.Lods.Count; i++)
            {
                MeshSetLod lod = meshSet.Lods[i];
                DepthCopyRepair.RebuildLod(plan, meshSet, i, geometry[i]);
                byte[] data = DepthCopyRepair.WriteLod(lod, geometry[i], lod.IndexUnitSize == 32);
                if (!Same(data, was[i]))
                {
                    result.Chunks[lod.ChunkId] = data;
                }
            }

            DepthCopyRepair.RenumberSections(meshSet);
            byte[] res = meshSet.SaveBytes();
            byte[] meta = meshSet.ResourceMeta;

            // read our own output back: a mesh the writer cannot reproduce is not one to hand to the game
            if (!DepthCopyRepair.WritesBackUnchanged(res, meta))
            {
                result.Chunks.Clear();
                result.LeftAlone = "the rebuilt mesh did not come back the same when it was read again";
                return result;
            }

            result.Res = res;
            result.Meta = meta;
            result.CopiesPerLod = plan.CopiesPerLod;
            result.SectionsAdded = plan.SectionsAdded;
            return result;
        }

        // the mesh's own shader per material, plus every shader the mod's databases link to it
        private static Dictionary<int, List<Guid>> Shaders(MeshRepairService.Request request, out string problem)
        {
            problem = null;

            // a mesh's res and its asset carry the same name
            Guid meshGuid = Guid.Empty;
            EbxAsset mesh = FromMod(request, request.Name, ref meshGuid);
            if (mesh == null)
            {
                EbxAssetEntry gameEntry = request.Game?.GetEbxEntry(request.Name);
                if (gameEntry != null)
                {
                    mesh = request.Game.GetEbx(gameEntry);
                    meshGuid = gameEntry.Guid;
                }
            }

            if (mesh == null)
            {
                problem = "its mesh asset could not be read";
                return null;
            }

            Dictionary<int, List<Guid>> shaders = new Dictionary<int, List<Guid>>();
            int material = 0;
            foreach (PointerRef matRef in ((dynamic)mesh.RootObject).Materials)
            {
                Guid own = ((dynamic)matRef.Internal).Shader.Shader.External.FileGuid;
                shaders.Add(material++, own == Guid.Empty ? new List<Guid>() : new List<Guid> { own });
            }

            if (Links(request).TryGetValue(meshGuid, out Dictionary<int, List<Guid>> linked))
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

        private static readonly object s_cacheLock = new object();
        private static object s_session;
        private static Dictionary<Guid, Dictionary<int, List<Guid>>> s_links;

        // what the mod's databases link to each mesh; the meshes of one run are repaired one after another, so the
        // databases are read for the first of them and kept for the rest
        private static Dictionary<Guid, Dictionary<int, List<Guid>>> Links(MeshRepairService.Request request)
        {
            lock (s_cacheLock)
            {
                if (request.Session != null && ReferenceEquals(s_session, request.Session))
                {
                    return s_links;
                }
            }

            Dictionary<Guid, Dictionary<int, List<Guid>>> links = new Dictionary<Guid, Dictionary<int, List<Guid>>>();
            foreach (string dbName in request.Databases ?? new string[0])
            {
                // a database that cannot be read is skipped, the rest of the mod's links still count
                try
                {
                    Guid ignored = Guid.Empty;
                    EbxAsset db = FromMod(request, dbName, ref ignored);
                    if (db == null)
                    {
                        continue;
                    }

                    foreach (dynamic variation in ((dynamic)db.RootObject).Entries)
                    {
                        Guid meshGuid = ((PointerRef)variation.Mesh).External.FileGuid;
                        if (meshGuid == Guid.Empty)
                        {
                            continue;
                        }

                        if (!links.TryGetValue(meshGuid, out Dictionary<int, List<Guid>> materials))
                        {
                            links.Add(meshGuid, materials = new Dictionary<int, List<Guid>>());
                        }

                        // a database lists a mesh's materials in the mesh's own order
                        int position = 0;
                        foreach (dynamic databaseMaterial in variation.Materials)
                        {
                            Guid linked = databaseMaterial.SurfaceShaderGuid;
                            int at = position++;
                            if (linked == Guid.Empty)
                            {
                                continue;
                            }

                            if (!materials.TryGetValue(at, out List<Guid> list))
                            {
                                materials.Add(at, list = new List<Guid>());
                            }

                            if (!list.Contains(linked))
                            {
                                list.Add(linked);
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    DiagnosticLog.Log($"Depth copies: {dbName} could not be read ({e.Message})");
                }
            }

            lock (s_cacheLock)
            {
                s_links = links;
                s_session = request.Session;
            }

            return links;
        }

        internal static EbxAsset FromMod(MeshRepairService.Request request, string name, ref Guid fileGuid)
        {
            byte[] data = request.Ebx?.Invoke(name);
            if (data == null)
            {
                return null;
            }

            using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), request.FileSystem))
            {
                EbxAsset asset = reader.ReadAsset<EbxAsset>();
                fileGuid = reader.FileGuid;
                return asset;
            }
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
