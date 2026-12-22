using Frosty.Core;
using FrostySdk;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using MeshSetPlugin.Fbx;
using MeshSetPlugin.Resources;
using SharpDX;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Frosty.Core.Windows;
using FrostySdk.Ebx;

namespace MeshSetPlugin
{
    #region -- Importer Exceptions --
    public class FBXImportInvalidLodCountException : Exception
    {
        public FBXImportInvalidLodCountException()
            : base("There was a mismatch in the amount of LODs defined in the imported file and existing mesh")
        {
        }
        public FBXImportInvalidLodCountException(int missingLod, int lodCount)
            : base(string.Format("The imported file has no meshes for LOD {0}, and this mesh has {1} LODs. Each object name, or the name of the group it is in, must end in its LOD, like Body_Mat:LOD{0} or Body_Mat:lod.00{0} (a Blender .001 ending after it is fine)", missingLod, lodCount))
        {
        }
    }
    public class FBXImportInvalidSectionCountException : Exception
    {
        public FBXImportInvalidSectionCountException(int lodLevel)
            : base(string.Format("There was a mismatch in the amount of sections defined in the imported file for lod level {0} and existing mesh", lodLevel))
        {
        }
    }
    public class FBXImportInvalidMeshTypeException : Exception
    {
        public FBXImportInvalidMeshTypeException()
            : base(string.Format("Only rigid and skinned meshes are supported at this time"))
        {
        }
    }
    public class FBXImportMissingUvsException : Exception
    {
        public FBXImportMissingUvsException()
            : base(string.Format("Mesh must be exported with at least one UV channel"))
        {
        }
    }
    public class FBXImportMissingBoneException : Exception
    {
        public FBXImportMissingBoneException(string bone, string skeleton, string more = "")
            : base(string.Format("Bone '{0}' of the FBX is not in the skeleton '{1}'. Pick the skeleton the mesh was exported with.{2}", bone, Path.GetFileName(skeleton), more))
        {
        }
    }
    public class FBXImportMissingTangentsException : Exception
    {
        public FBXImportMissingTangentsException()
            : base(string.Format("Mesh must be exported with tangents/binormals"))
        {
        }
    }
    public class FBXImportUnimplementDataTypeException : Exception
    {
        public FBXImportUnimplementDataTypeException(VertexElementUsage usage)
            : base(string.Format("Mesh contains an unimplemented vertex data type '" + usage.ToString() + "'"))
        {
        }
    }
    public class FBXImportNoMeshesFoundException : Exception
    {
        public FBXImportNoMeshesFoundException(int lodLevel)
            : base(string.Format("Import file must contain at least one mesh at lod level " + lodLevel))
        {
        }
    }
    public class FBXImportWeightsThresholdException : Exception
    {
        public FBXImportWeightsThresholdException()
            : base(string.Format("Weights for any given vertex can not be below 0.002"))
        {
        }
    }
    public class FBXImportLodsVertexGroupException : Exception
    {
        public FBXImportLodsVertexGroupException()
            : base(string.Format("(LOD 1 - 5) Vertex groups must be limited to eight for any given vertex. Blender: Object > Clean-Up > Limit Total Vertex Groups > Limit > 8"))
        {
        }
    }
    public class FBXImportVertexGroupException : Exception
    {
        public FBXImportVertexGroupException()
            : base(string.Format("(LOD 0) Vertex groups must be limited to eight for any given vertex. Blender: Object > Clean-Up > Limit Total Vertex Groups > Limit > 8"))
        {
        }
    }
    #endregion

    public class FBXImporter
    {
        public float Scale { get; set; } = 1.0f;
        public int XAxis { get; set; } = 0;
        public int YAxis { get; set; } = 1;
        public int ZAxis { get; set; } = 2;
        public float FlipZ { get; set; } = 1.0f;

        private MeshSet m_meshSet;
        private List<ShaderBlockDepot> m_shaderBlockDepots;
        private ResAssetEntry m_resEntry;
        private ILogger m_logger;
        private FrostyMeshImportSettings m_settings;

        // [Editor fix] chunk and depot edits wait until every LOD imported, so a failed import changes nothing
        private readonly List<Action> m_pendingEdits = new List<Action>();

        // [DAV fix] set while importing a mesh that has a cloth wrapping res
        private ClothWrappingImport m_cloth;

        // [DAV fix] materials on the body skin shader, by their index in the mesh's material list
        private readonly HashSet<int> m_skinMaterials = new HashSet<int>();

        // [DAV fix] what depth copy each material needs, worked out before the mesh is touched
        private DepthCopyRepair.MeshPlan m_depthPlan;

        // [DAI fix] what the import tried to split and couldn't, for the box after the import
        public List<string> DaiUnfixed { get; } = new List<string>();

        // [DAI fix] where bone weights were moved to fit the limit: lod, part, "bone onto bone" list
        public List<string[]> DaiFolded { get; } = new List<string[]>();

        // set when the modder said no to moving bone weights
        public bool DaiKeepBoneWeights { get; set; }

        // [DAV fix] set when the creator ticked Reshape Cloth Simulation
        public bool DavReshapeCloth { get; set; }

        public bool DavLinkedDepthCopies { get; set; } = true;

        // [DAV fix] true when points are weighted to bones the game's skeleton for this mesh doesn't have
        private bool m_strayBones;
        private int m_gameBones;

        public FBXImporter(ILogger inLogger)
        {
            m_logger = inLogger;
        }

        public void ImportFBX(string filename, MeshSet inMeshSet, EbxAsset asset, EbxAssetEntry entry, FrostyMeshImportSettings inSettings, FrostyTaskWindow task)
        {
            ulong resRid = ((dynamic)asset.RootObject).MeshSetResource;
            m_resEntry = App.AssetManager.GetResEntry(resRid);

            m_settings = inSettings;
            m_meshSet = inMeshSet;

            m_shaderBlockDepots = new List<ShaderBlockDepot>();
            if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII))
            {
                // collect every shader block depot that is used by this mesh
                string path = "/" + entry.Filename.ToLower();
                foreach (ResAssetEntry sbeEntry in App.AssetManager.EnumerateRes(resType: (uint)ResourceType.ShaderBlockDepot))
                {
                    if (sbeEntry.Name.Contains(path))
                    {
                        m_shaderBlockDepots.Add(App.AssetManager.GetResAs<ShaderBlockDepot>(sbeEntry));
                    }
                }
            }

            if (m_meshSet.Type != MeshType.MeshType_Rigid && m_meshSet.Type != MeshType.MeshType_Skinned)
            {
                throw new FBXImportInvalidMeshTypeException();
            }

            m_pendingEdits.Clear();

            // [DAV fix] read before the import changes the bone lists
            m_strayBones = false;
            m_gameBones = m_meshSet.Type == MeshType.MeshType_Skinned ? DavSkeletonCheck.GameBones(m_resEntry, m_meshSet) : 0;

            // [DAV fix] a cloth mesh's wrapping res is rebuilt along with the mesh
            m_cloth = ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) ? ClothWrappingImport.Create(entry, m_resEntry, m_logger, DavReshapeCloth) : null;

            using (FbxManager manager = new FbxManager())
            {
                FbxIOSettings fbxSettings = new FbxIOSettings(manager, FbxIOSettings.IOSROOT);
                manager.SetIOSettings(fbxSettings);

                FbxScene scene = new FbxScene(manager, "");
                LoadScene(manager, scene, filename);

                List<FbxNode>[] lodNodes = new List<FbxNode>[m_meshSet.Lods.Count];
                List<string> endingIgnored = new List<string>();
                List<string> noSuchLod = new List<string>();

                // look nodes
                foreach (FbxNode child in scene.RootNode.Children)
                {
                    string nodeName = child.Name.ToLower();
                    if (nodeName.Contains("lod"))
                    {
                        int lodIndex = LodIndexOf(nodeName, out bool endingSkipped);
                        if (lodIndex < 0)
                        {
                            continue;
                        }
                        if (lodIndex >= lodNodes.Length)
                        {
                            noSuchLod.Add(child.Name);
                            continue;
                        }
                        if (endingSkipped)
                        {
                            endingIgnored.Add(child.Name);
                        }

                        if (lodNodes[lodIndex] == null)
                        {
                            lodNodes[lodIndex] = new List<FbxNode>();
                        }

                        if (nodeName.Contains(":"))
                        {
                            // flat hierarchy, contains section:lod names
                            lodNodes[lodIndex].Add(child);
                        }
                        else
                        {
                            // standard hierarchy
                            lodNodes[lodIndex].AddRange(child.Children);
                        }
                    }
                }

                if (endingIgnored.Count > 0)
                {
                    m_logger?.Log("LOD names: the Blender .001 ending was ignored on {0} name(s), each goes in the LOD named before it: {1}", endingIgnored.Count, NameList(endingIgnored));
                }
                if (noSuchLod.Count > 0)
                {
                    m_logger?.LogWarning("LOD names: this mesh has {0} LODs, so {1} object(s) named for a later LOD were not imported: {2}", m_meshSet.Lods.Count, noSuchLod.Count, NameList(noSuchLod));
                }

                for (int i = 0; i < m_meshSet.Lods.Count; i++)
                {
                    if (lodNodes[i] == null)
                    {
                        throw new FBXImportInvalidLodCountException(i, m_meshSet.Lods.Count);
                    }
                }

                // process each lod
                bool hasDepth = m_meshSet.Lods[0].Sections.Any(s => 
                    m_meshSet.Lods[0].IsSectionInCategory(s, MeshSubsetCategory.MeshSubsetCategory_ZOnly) && string.IsNullOrEmpty(s.Name)) && !m_settings.KillDepthSections;
                
                Dictionary<string, Guid> materialShaderMap = new Dictionary<string, Guid>();
                
                if (hasDepth)
                {
                    foreach (PointerRef matRef in ((dynamic)asset.RootObject).Materials)
                    {
                        string id = ((dynamic)matRef.Internal).__Id;
                        Guid matGuid = ((dynamic)matRef.Internal).Shader.Shader.External.FileGuid;
                        
                        materialShaderMap[id] = matGuid;
                    }
                }

                m_skinMaterials.Clear();
                if (hasDepth && ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
                {
                    int matIndex = 0;
                    foreach (PointerRef matRef in ((dynamic)asset.RootObject).Materials)
                    {
                        Guid shaderGuid = ((dynamic)matRef.Internal).Shader.Shader.External.FileGuid;
                        EbxAssetEntry shaderEntry = App.AssetManager.GetEbxEntry(shaderGuid);
                        if (shaderEntry != null && shaderEntry.Filename.Equals("Human_BodySkin_Master", StringComparison.OrdinalIgnoreCase))
                        {
                            m_skinMaterials.Add(matIndex);
                        }
                        matIndex++;
                    }
                }
                
                // [DAV fix] the depth copies follow the shader links; worked out here, built once each LOD is in
                m_depthPlan = null;
                if (hasDepth && ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) && DavLinkedDepthCopies && !m_settings.SingleDepthSection)
                {
                    m_depthPlan = DepthCopyRepair.Plan(m_meshSet, MaterialShaders.Gather(asset, entry), true);
                    foreach (string line in m_depthPlan.Log)
                    {
                        m_logger?.Log("Depth copies: {0}", line);
                    }

                    if (m_depthPlan.LeftAlone != null)
                    {
                        m_logger?.Log("Depth copies: the mesh keeps the ones it has, {0}.", m_depthPlan.LeftAlone);
                    }
                    else
                    {
                        m_logger?.Log("Depth copies: one for each drawn section, {0} per LOD, {1} of them in a new section.", m_depthPlan.CopiesPerLod, m_depthPlan.SectionsAdded);
                    }
                }

                FbxGeometryConverter converter = new FbxGeometryConverter(manager);
                
                int progress = 0;
                
                for (int i = 0; i < m_meshSet.Lods.Count; i++)
                {
                    List<FbxNode[]> depthNodes = new List<FbxNode[]>();
                    
                    // [DAV fix] the depth copies are built from the imported sections afterwards, not from the FBX
                    if (m_depthPlan != null && m_depthPlan.LeftAlone == null)
                    {
                        depthNodes = new List<FbxNode[]>();
                    }
                    // [DAI fix] ProcessLod builds the depth sections from the nodes themselves, as 1.0.6.x did
                    else if (hasDepth && ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
                    {
                        depthNodes = null;
                    }
                    // [DAV fix] ProcessLod gives each depth section the mesh of the visible section with its material
                    else if (hasDepth && ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) && !m_settings.SingleDepthSection)
                    {
                        depthNodes = null;
                    }
                    else if (hasDepth)
                    {
                        task.Update($"Creating depth section for LOD {i}", progress += 10);

                        List<List<FbxNode>> depthGroups = new List<List<FbxNode>>();

                        if (materialShaderMap.Count > 0 && !m_settings.SingleDepthSection)
                        {
                            Dictionary<Guid, List<FbxNode>> shaderGroups = new Dictionary<Guid, List<FbxNode>>();
                            
                            foreach (FbxNode node in lodNodes[i])
                            {
                                string nodeName = node.Name;
                                if (nodeName.Contains(':'))
                                {
                                    nodeName = nodeName.Remove(nodeName.IndexOf(':'));
                                }

                                if (materialShaderMap.TryGetValue(nodeName, out Guid shaderGuid) || materialShaderMap.TryGetValue(WithoutBlenderSuffix(nodeName), out shaderGuid))
                                {
                                    if (!shaderGroups.ContainsKey(shaderGuid))
                                    {
                                        shaderGroups[shaderGuid] = new List<FbxNode>();
                                    }
                                    
                                    shaderGroups[shaderGuid].Add(node);
                                }
                            }
                            
                            depthGroups.AddRange(shaderGroups.Values);
                        }
                        else
                        {
                            depthGroups.Add(lodNodes[i]);
                        }

                        foreach (var group in depthGroups)
                        {
                            FbxNode merged = converter.MergeMeshes(group, scene);

                            // [DAV fix] merging an FBX the Editor exported loses its UVs, so Veilguard then uses the group's own meshes
                            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) && !HasUvs(merged))
                            {
                                FbxNode[] meshNodes = group.Where(n => n.GetNodeAttribute(FbxNodeAttribute.EType.eMesh) != null).ToArray();
                                depthNodes.Add(meshNodes.Length > 0 ? meshNodes : new FbxNode[] { merged });
                                continue;
                            }

                            depthNodes.Add(new FbxNode[] { merged });
                        }
                    }
                    
                    task.Update($"Processing LOD {i}", progress += hasDepth ? 5 : 15);
                    ProcessLod(lodNodes[i], i, depthNodes);
                }
            }

            if (m_gameBones > 0)
            {
                DavSkeletonCheck.WarnImport(m_logger, m_settings.SkeletonAsset, m_gameBones, m_strayBones);
            }

            // [DAV fix] a copy in a new section shifts the numbers the section names are keyed by
            if (m_depthPlan != null && m_depthPlan.LeftAlone == null)
            {
                DepthCopyRepair.RenumberSections(m_meshSet);
            }

            // [DAV fix] the mesh's box is the one around every section's box, as in the game's own meshes
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
            {
                Vector3 meshMin = new Vector3(float.MaxValue);
                Vector3 meshMax = new Vector3(float.MinValue);
                foreach (MeshSetSection section in m_meshSet.Lods.SelectMany(l => l.Sections).Where(s => s.VertexCount > 0))
                {
                    AxisAlignedBox box = section.BoundingBox;
                    meshMin = Vector3.Min(meshMin, new Vector3(box.min.x, box.min.y, box.min.z));
                    meshMax = Vector3.Max(meshMax, new Vector3(box.max.x, box.max.y, box.max.z));
                }

                if (meshMin.X <= meshMax.X)
                {
                    m_meshSet.BoundingBox = ToBox(meshMin, meshMax);
                }
            }

            // written before anything changes, so a failure here also leaves the project as it was
            m_meshSet.FullName = m_resEntry.Name;
            byte[] resData = m_meshSet.SaveBytes();
            byte[] resMeta = m_meshSet.ResourceMeta;

            // @hack
            entry.LinkedAssets.Clear();
            m_resEntry.LinkedAssets.Clear();

            // [DAV fix] the rebuilt cloth wrapping goes in with the mesh's other edits
            if (m_cloth != null)
            {
                m_pendingEdits.Add(() => m_cloth.Apply(m_resEntry));
            }

            foreach (Action edit in m_pendingEdits)
                edit();
            m_pendingEdits.Clear();

            // modify resource
            App.AssetManager.ModifyRes(resRid, resData, resMeta);
            entry.LinkAsset(m_resEntry);
        }

        private float CubeMapFaceID(float inX, float inY, float inZ)
        {
            if (Math.Abs(inZ) >= Math.Abs(inX) && Math.Abs(inZ) >= Math.Abs(inY))
            {
                return (inZ < 0.0f) ? 5.0f : 4.0f; // faceID
            }

            if (Math.Abs(inY) >= Math.Abs(inX))
            {
                return (inY < 0.0f) ? 3.0f : 2.0f; // faceID
            }

            return (inX < 0.0f) ? 1.0f : 0.0f; // faceID
        }

        private int FindGreatestComponent(Quaternion quat)
        {
            int xyzIndex = (int)(CubeMapFaceID(quat.X, quat.Y, quat.Z) * 0.5f);
            const int wIndex = 3;

            bool wBiggest = Math.Abs(quat.W) > Math.Max(Math.Abs(quat.X), Math.Max(Math.Abs(quat.Y), Math.Abs(quat.Z)));
            return (wBiggest) ? wIndex : xyzIndex;
        }

        private void LoadScene(FbxManager manager, FbxScene scene, string filename)
        {
            FbxManager.GetFileFormatVersion(out int major, out int minor, out int revision);

            using (FbxImporter importer = new FbxImporter(manager, ""))
            {
                if (!importer.Initialize(filename, -1, manager.GetIOSettings()))
                {
                    // unable to continue, most likely invalid file version
                    string errorString = importer.Status.ErrorString;
                    m_logger.Log(errorString);
                    return;
                }

                importer.GetFileVersion(out int fileMajor, out int fileMinor, out int fileRevision);

                if (importer.IsFBX())
                {
                    // try to import
                    bool status = importer.Import(scene);
                    if (!status)
                    {
                        // failed
                        m_logger.Log(importer.Status.ErrorString);
                        return;
                    }
                }
            }

            FbxDocumentInfo info = scene.SceneInfo;
        }

        // [DAI fix] the most bones seen working in one section, more can stretch in game
        private const int DaiMaxSectionBones = 63;

        private static HashSet<string> GetUsedBones(FbxNode node)
        {
            HashSet<string> bones = new HashSet<string>();
            FbxNodeAttribute attr = node.GetNodeAttribute(FbxNodeAttribute.EType.eMesh);
            if (attr == null)
            {
                return bones;
            }

            FbxMesh fmesh = new FbxMesh(attr);
            if (fmesh.GetDeformerCount(FbxDeformer.EDeformerType.eSkin) == 0)
            {
                return bones;
            }

            FbxSkin fskin = new FbxSkin(fmesh.GetDeformer(0, FbxDeformer.EDeformerType.eSkin));
            foreach (FbxCluster cluster in fskin.Clusters)
            {
                if (cluster.ControlPointIndicesCount != 0)
                {
                    bones.Add(cluster.GetLink().Name);
                }
            }
            return bones;
        }

        // [DAI fix] spreads a group with too many bones over the spare depth sections of the lod
        private List<List<FbxNode>> SplitDepthGroupsByBones(List<List<FbxNode>> groups, int lodIndex)
        {
            MeshSetLod meshLod = m_meshSet.Lods[lodIndex];
            int slots = meshLod.Sections.Count(s => string.IsNullOrEmpty(s.Name) && meshLod.IsSectionInCategory(s, MeshSubsetCategory.MeshSubsetCategory_ZOnly));

            List<List<FbxNode>> result = new List<List<FbxNode>>();
            foreach (List<FbxNode> group in groups)
            {
                Dictionary<FbxNode, HashSet<string>> nodeBones = group.ToDictionary(n => n, n => GetUsedBones(n));
                if (nodeBones.Values.SelectMany(b => b).Distinct().Count() <= DaiMaxSectionBones)
                {
                    result.Add(group);
                    continue;
                }

                List<List<FbxNode>> bins = new List<List<FbxNode>>();
                List<HashSet<string>> binBones = new List<HashSet<string>>();
                foreach (FbxNode node in group.OrderByDescending(n => nodeBones[n].Count))
                {
                    int bin = binBones.FindIndex(b => b.Union(nodeBones[node]).Count() <= DaiMaxSectionBones);
                    if (bin == -1)
                    {
                        bins.Add(new List<FbxNode>());
                        binBones.Add(new HashSet<string>());
                        bin = bins.Count - 1;
                    }

                    bins[bin].Add(node);
                    binBones[bin].UnionWith(nodeBones[node]);
                }
                result.AddRange(bins);
            }

            // not enough depth sections to split into, SplitDaiSectionsByBones tries again or warns
            return result.Count <= slots ? result : groups;
        }

        // [DAI fix] a section over the bone limit goes into the game's empty section with the same name, or its parts shoot out into spikes in game
        private void SplitDaiSectionsByBones(MeshSetLod meshLod, List<MeshSetSection> processed, List<byte[]> vertices, List<List<uint>> indices)
        {
            int lodIndex = m_meshSet.Lods.IndexOf(meshLod);
            bool split = false;

            for (int p = 0; p < processed.Count; p++)
            {
                MeshSetSection section = processed[p];
                if (section.BoneList.Count <= DaiMaxSectionBones)
                {
                    continue;
                }

                bool depth = string.IsNullOrEmpty(section.Name);
                bool tryFix = depth ? !m_settings.SingleDepthSection : !m_settings.KeepSectionsWhole;
                MeshSetSection spare = null;
                if (tryFix)
                {
                    spare = meshLod.Sections.FirstOrDefault(s => !processed.Contains(s) && s.PrimitiveCount == 0 && s.Name == section.Name
                        && s.MaterialId == section.MaterialId && SameLayout(meshLod, s, section));
                }

                int before = section.BoneList.Count;
                if (spare != null && SplitSectionByBones(section, spare, vertices[p], indices[p], out byte[] spareVertices, out List<uint> spareIndices, out byte[] mainVertices, out List<uint> mainIndices))
                {
                    m_logger.Log("LOD {0}: {1} used {2} bones, split in two ({3} and {4} bones).",
                        lodIndex, depth ? "the shadow section" : "section '" + section.Name + "'", before, section.BoneList.Count, spare.BoneList.Count);

                    vertices[p] = mainVertices;
                    indices[p] = mainIndices;
                    processed.Insert(p + 1, spare);
                    vertices.Insert(p + 1, spareVertices);
                    indices.Insert(p + 1, spareIndices);
                    p++;
                    split = true;
                    continue;
                }

                // no empty section to split into: the least used bones give their weight to the bones next to them
                List<KeyValuePair<ushort, ushort>> moved = tryFix && !DaiKeepBoneWeights ? FoldSectionBones(section, vertices[p]) : null;
                if (moved != null)
                {
                    string detail = string.Join(", ", moved.Take(10).Select(m => BoneName(m.Key) + " onto " + BoneName(m.Value))) + (moved.Count > 10 ? " and " + (moved.Count - 10) + " more" : "");
                    // the mesh editor logs the outcome once the modder has answered
                    if (detail != "")
                    {
                        m_logger.LogWarning("LOD {0}: {1} uses {2} bones and the mesh has no empty section to split it into.",
                            lodIndex, depth ? "the shadow section" : "section '" + section.Name + "'", before);
                        DaiFolded.Add(new[] { "LOD " + lodIndex, depth ? "the shadow" : "part '" + section.Name + "'", detail });
                    }
                    else
                    {
                        m_logger.Log("LOD {0}: {1} used {2} bones, unused ones dropped ({3} now).",
                            lodIndex, depth ? "the shadow section" : "section '" + section.Name + "'", before, section.BoneList.Count);
                    }
                    continue;
                }

                // tell the modder, since nothing else shows it until the mesh is seen in game
                string leastUsed = LeastUsedBones(section, vertices[p]);
                m_logger.LogWarning("LOD {0}: {1} uses {2} bones. More than {3} in one section can stretch {4} in game. Use fewer bones or split it over more materials.{5}",
                    lodIndex, depth ? "the shadow section" : "section '" + section.Name + "'", section.BoneList.Count, DaiMaxSectionBones, depth ? "its shadow" : "it",
                    leastUsed == "" ? "" : " Least used bones: " + leastUsed + ".");
                if (tryFix)
                {
                    DaiUnfixed.Add(string.Format("LOD {0}: {1} ({2} bones)", lodIndex, depth ? "the shadow" : "part '" + section.Name + "'", section.BoneList.Count)
                        + (leastUsed == "" ? "" : "\r\n    Least used: " + leastUsed));
                }
            }

            if (!split)
            {
                return;
            }

            // offsets follow the buffers in the order they are written
            uint vertexOffset = 0, startIndex = 0;
            for (int i = 0; i < processed.Count; i++)
            {
                processed[i].VertexOffset = vertexOffset;
                processed[i].StartIndex = startIndex;
                vertexOffset += (uint)vertices[i].Length;
                startIndex += (uint)indices[i].Count;
            }
        }

        private static bool SameLayout(MeshSetLod meshLod, MeshSetSection a, MeshSetSection b)
        {
            if (a.VertexStride != b.VertexStride || a.PrimitiveType != b.PrimitiveType || a.GeometryDeclDesc.Length == 0 || b.GeometryDeclDesc.Length == 0)
            {
                return false;
            }
            for (int c = 0; c < (int)MeshSubsetCategory.MeshSubsetCategoryCount; c++)
            {
                if (meshLod.IsSectionInCategory(a, (MeshSubsetCategory)c) != meshLod.IsSectionInCategory(b, (MeshSubsetCategory)c))
                {
                    return false;
                }
            }
            GeometryDeclarationDesc.Element[] x = a.GeometryDeclDesc[0].Elements, y = b.GeometryDeclDesc[0].Elements;
            return x.Length == y.Length && x.Zip(y, (e, f) => e.Usage == f.Usage && e.Format == f.Format && e.Offset == f.Offset && e.StreamIndex == f.StreamIndex).All(same => same);
        }

        // byte offsets in a vertex of each bone index and of its weight
        private static bool BoneElementOffsets(MeshSetSection section, int stride, List<int> slots, List<int> weightOf)
        {
            foreach (GeometryDeclarationDesc.Element element in section.GeometryDeclDesc[0].Elements)
            {
                bool isIndex = element.Usage == VertexElementUsage.BoneIndices || element.Usage == VertexElementUsage.BoneIndices2;
                bool isWeight = element.Usage == VertexElementUsage.BoneWeights || element.Usage == VertexElementUsage.BoneWeights2;
                if (!isIndex && !isWeight)
                {
                    continue;
                }
                if (element.StreamIndex != 0 || element.Offset + 4 > stride
                    || (isIndex ? element.Format != VertexElementFormat.UByte4 && element.Format != VertexElementFormat.Byte4 : element.Format != VertexElementFormat.UByte4N && element.Format != VertexElementFormat.Byte4N))
                {
                    return false;
                }
                for (int k = 0; k < 4; k++)
                {
                    (isIndex ? slots : weightOf).Add(element.Offset + k);
                }
            }
            return slots.Count != 0 && slots.Count == weightOf.Count;
        }

        // names the bones with the least weight on them, as many as the section is over the limit
        private string LeastUsedBones(MeshSetSection section, byte[] vertices)
        {
            int stride = (int)section.VertexStride;
            int count = section.BoneList.Count;
            List<int> slots = new List<int>(), weightOf = new List<int>();
            if (stride == 0 || vertices.Length % stride != 0 || m_settings == null || m_settings.SkeletonAsset == "" || !BoneElementOffsets(section, stride, slots, weightOf))
            {
                return "";
            }

            long[] weight = new long[count];
            for (int v = 0; v < vertices.Length / stride; v++)
            {
                for (int k = 0; k < slots.Count; k++)
                {
                    int slot = vertices[v * stride + slots[k]];
                    if (slot < count)
                    {
                        weight[slot] += vertices[v * stride + weightOf[k]];
                    }
                }
            }

            int over = count - DaiMaxSectionBones;
            IEnumerable<string> names = Enumerable.Range(0, count).OrderBy(b => weight[b]).Take(Math.Min(over, 10)).Select(slot => BoneName(section.BoneList[slot]));
            return string.Join(", ", names) + (over > 10 ? " and " + (over - 10) + " more" : "");
        }

        private dynamic m_namesSkeleton;

        private string BoneName(ushort bone)
        {
            try
            {
                if (m_namesSkeleton == null)
                {
                    m_namesSkeleton = App.AssetManager.GetEbx(App.AssetManager.GetEbxEntry(m_settings.SkeletonAsset)).RootObject;
                }
                int skeletonBones = m_namesSkeleton.BoneNames.Count;
                return bone < skeletonBones ? m_namesSkeleton.BoneNames[bone] : "PROC_Bone" + (bone - skeletonBones);
            }
            catch (Exception)
            {
                // the names are only a hint, the import goes on without them
                return "bone " + bone;
            }
        }

        // keeps the most used bones, a dropped bone's weight going to the heaviest kept bone of its vertex or its most frequent partner; returns where each went, null when unreadable
        private static List<KeyValuePair<ushort, ushort>> FoldSectionBones(MeshSetSection section, byte[] vertices)
        {
            int stride = (int)section.VertexStride;
            int count = section.BoneList.Count;
            List<int> slots = new List<int>(), weightOf = new List<int>();
            if (stride == 0 || vertices.Length % stride != 0 || count > 255 || !BoneElementOffsets(section, stride, slots, weightOf))
            {
                return null;
            }

            int vertexCount = vertices.Length / stride;
            long[] total = new long[count];
            for (int v = 0; v < vertexCount; v++)
            {
                for (int k = 0; k < slots.Count; k++)
                {
                    if (vertices[v * stride + weightOf[k]] == 0)
                    {
                        continue;
                    }
                    if (vertices[v * stride + slots[k]] >= count)
                    {
                        return null;
                    }
                    total[vertices[v * stride + slots[k]]] += vertices[v * stride + weightOf[k]];
                }
            }

            List<int> order = Enumerable.Range(0, count).OrderBy(b => total[b]).ThenByDescending(b => b).ToList();
            bool[] dropped = new bool[count];
            foreach (int bone in order.Take(count - DaiMaxSectionBones))
            {
                dropped[bone] = true;
            }

            long[,] paired = new long[count, count];
            for (int v = 0; v < vertexCount; v++)
            {
                for (int a = 0; a < slots.Count; a++)
                {
                    int from = vertices[v * stride + slots[a]];
                    if (vertices[v * stride + weightOf[a]] == 0 || !dropped[from])
                    {
                        continue;
                    }
                    for (int b = 0; b < slots.Count; b++)
                    {
                        int to = vertices[v * stride + slots[b]];
                        if (vertices[v * stride + weightOf[b]] != 0 && !dropped[to])
                        {
                            paired[from, to] += vertices[v * stride + weightOf[b]];
                        }
                    }
                }
            }

            int mostUsed = order[count - 1];
            int[] fallback = new int[count];
            for (int from = 0; from < count; from++)
            {
                fallback[from] = dropped[from] ? mostUsed : from;
                long best = 0;
                for (int to = 0; to < count; to++)
                {
                    if (dropped[from] && paired[from, to] > best)
                    {
                        best = paired[from, to];
                        fallback[from] = to;
                    }
                }
            }

            byte[] map = new byte[256];
            List<ushort> bones = new List<ushort>();
            for (int b = 0; b < count; b++)
            {
                if (!dropped[b])
                {
                    map[b] = (byte)bones.Count;
                    bones.Add(section.BoneList[b]);
                }
            }
            for (int b = 0; b < count; b++)
            {
                if (dropped[b])
                {
                    map[b] = map[fallback[b]];
                }
            }

            long[,] received = new long[count, count];
            for (int v = 0; v < vertexCount; v++)
            {
                int vertex = v * stride;
                int heaviestKept = -1, heaviestDropped = -1, moved = 0;
                for (int k = 0; k < slots.Count; k++)
                {
                    int weight = vertices[vertex + weightOf[k]];
                    if (weight == 0)
                    {
                        continue;
                    }
                    if (dropped[vertices[vertex + slots[k]]])
                    {
                        moved += weight;
                        if (heaviestDropped < 0 || weight > vertices[vertex + weightOf[heaviestDropped]])
                        {
                            heaviestDropped = k;
                        }
                    }
                    else if (heaviestKept < 0 || weight > vertices[vertex + weightOf[heaviestKept]])
                    {
                        heaviestKept = k;
                    }
                }

                if (moved != 0)
                {
                    int receiver = heaviestKept >= 0 ? vertices[vertex + slots[heaviestKept]] : fallback[vertices[vertex + slots[heaviestDropped]]];
                    for (int k = 0; k < slots.Count; k++)
                    {
                        if (vertices[vertex + weightOf[k]] != 0 && dropped[vertices[vertex + slots[k]]])
                        {
                            received[vertices[vertex + slots[k]], receiver] += vertices[vertex + weightOf[k]];
                        }
                    }

                    int target = heaviestKept;
                    if (target < 0)
                    {
                        target = heaviestDropped;
                        vertices[vertex + slots[target]] = (byte)receiver;
                        vertices[vertex + weightOf[target]] = 0;
                    }
                    for (int k = 0; k < slots.Count; k++)
                    {
                        if (k != target && vertices[vertex + weightOf[k]] != 0 && dropped[vertices[vertex + slots[k]]])
                        {
                            vertices[vertex + weightOf[k]] = 0;
                        }
                    }
                    vertices[vertex + weightOf[target]] = (byte)(vertices[vertex + weightOf[target]] + moved);
                }

                for (int k = 0; k < slots.Count; k++)
                {
                    vertices[vertex + slots[k]] = map[vertices[vertex + slots[k]]];
                }
            }

            List<KeyValuePair<ushort, ushort>> result = new List<KeyValuePair<ushort, ushort>>();
            foreach (int from in order.Take(count - DaiMaxSectionBones).Reverse())
            {
                int to = Enumerable.Range(0, count).OrderByDescending(b => received[from, b]).First();
                if (received[from, to] != 0)
                {
                    result.Add(new KeyValuePair<ushort, ushort>(section.BoneList[from], section.BoneList[to]));
                }
            }

            section.SetBones(bones);
            return result;
        }

        // The triangles that touch the bones the main part drops go to the spare section; vertices both parts use are copied into both.
        private static bool SplitSectionByBones(MeshSetSection section, MeshSetSection spare, byte[] vertices, List<uint> indices,
            out byte[] spareVertices, out List<uint> spareIndices, out byte[] mainVertices, out List<uint> mainIndices)
        {
            spareVertices = mainVertices = null;
            spareIndices = mainIndices = null;

            int stride = (int)section.VertexStride;
            int count = section.BoneList.Count;
            if (stride == 0 || vertices.Length % stride != 0 || indices.Count % 3 != 0 || count > 255 || section.PrimitiveType != PrimitiveType.PrimitiveType_TriangleList)
            {
                return false;
            }

            List<int> slots = new List<int>(), weightOf = new List<int>();
            if (!BoneElementOffsets(section, stride, slots, weightOf))
            {
                return false;
            }

            int vertexCount = vertices.Length / stride;
            BitArray[] vertexBones = new BitArray[vertexCount];
            for (int v = 0; v < vertexCount; v++)
            {
                vertexBones[v] = new BitArray(count);
                for (int k = 0; k < slots.Count; k++)
                {
                    if (vertices[v * stride + weightOf[k]] == 0)
                    {
                        continue;
                    }
                    int slot = vertices[v * stride + slots[k]];
                    if (slot >= count)
                    {
                        return false;
                    }
                    vertexBones[v][slot] = true;
                }
            }

            int triangles = indices.Count / 3;
            BitArray[] triangleBones = new BitArray[triangles];
            BitArray[] near = new BitArray[count];
            int[] touching = new int[count];
            for (int b = 0; b < count; b++)
            {
                near[b] = new BitArray(count);
            }
            for (int t = 0; t < triangles; t++)
            {
                BitArray bones = new BitArray(count);
                for (int k = 0; k < 3; k++)
                {
                    if (indices[t * 3 + k] >= vertexCount)
                    {
                        return false;
                    }
                    bones.Or(vertexBones[indices[t * 3 + k]]);
                }
                triangleBones[t] = bones;
                for (int b = 0; b < count; b++)
                {
                    if (bones[b])
                    {
                        touching[b]++;
                        near[b].Or(bones);
                    }
                }
            }

            // drop bones from the main part one at a time, each time the one that adds the fewest bones to the spare part
            BitArray dropped = new BitArray(count), other = new BitArray(count);
            for (int n = 0; n < count - DaiMaxSectionBones; n++)
            {
                int best = -1, bestCount = int.MaxValue;
                for (int b = 0; b < count; b++)
                {
                    if (dropped[b] || touching[b] == 0)
                    {
                        continue;
                    }
                    int c = Bits(new BitArray(other).Or(near[b]));
                    if (c < bestCount || (c == bestCount && touching[b] < touching[best]))
                    {
                        best = b;
                        bestCount = c;
                    }
                }
                if (best < 0 || bestCount > DaiMaxSectionBones)
                {
                    return false;
                }
                dropped[best] = true;
                other.Or(near[best]);
            }

            bool[] toSpare = new bool[triangles];
            int spareTriangles = 0;
            for (int t = 0; t < triangles; t++)
            {
                toSpare[t] = Bits(new BitArray(triangleBones[t]).And(dropped)) != 0;
                if (toSpare[t])
                {
                    spareTriangles++;
                }
            }
            if (spareTriangles == 0 || spareTriangles == triangles)
            {
                return false;
            }

            if (!BuildPart(section, vertices, indices, vertexBones, toSpare, false, stride, slots, weightOf, out mainVertices, out mainIndices, out List<ushort> mainBones)
                || !BuildPart(section, vertices, indices, vertexBones, toSpare, true, stride, slots, weightOf, out spareVertices, out spareIndices, out List<ushort> spareBones))
            {
                return false;
            }

            section.SetBones(mainBones);
            section.VertexCount = (uint)(mainVertices.Length / stride);
            section.PrimitiveCount = (uint)(mainIndices.Count / 3);
            spare.SetBones(spareBones);
            spare.VertexCount = (uint)(spareVertices.Length / stride);
            spare.PrimitiveCount = (uint)(spareIndices.Count / 3);
            return true;
        }

        private static bool BuildPart(MeshSetSection section, byte[] vertices, List<uint> indices, BitArray[] vertexBones, bool[] toSpare, bool spare, int stride,
            List<int> slots, List<int> weightOf, out byte[] partVertices, out List<uint> partIndices, out List<ushort> partBones)
        {
            int count = section.BoneList.Count;
            Dictionary<uint, uint> vertexMap = new Dictionary<uint, uint>();
            partIndices = new List<uint>();
            BitArray used = new BitArray(count);
            for (int t = 0; t < toSpare.Length; t++)
            {
                if (toSpare[t] != spare)
                {
                    continue;
                }
                for (int k = 0; k < 3; k++)
                {
                    uint index = indices[t * 3 + k];
                    if (!vertexMap.TryGetValue(index, out uint mapped))
                    {
                        mapped = (uint)vertexMap.Count;
                        vertexMap.Add(index, mapped);
                        used.Or(vertexBones[index]);
                    }
                    partIndices.Add(mapped);
                }
            }

            byte[] slotMap = new byte[256];
            partBones = new List<ushort>();
            for (int b = 0; b < count; b++)
            {
                if (used[b])
                {
                    slotMap[b] = (byte)partBones.Count;
                    partBones.Add(section.BoneList[b]);
                }
            }

            partVertices = new byte[vertexMap.Count * stride];
            foreach (KeyValuePair<uint, uint> pair in vertexMap)
            {
                int from = (int)pair.Key * stride, to = (int)pair.Value * stride;
                Array.Copy(vertices, from, partVertices, to, stride);
                for (int k = 0; k < slots.Count; k++)
                {
                    partVertices[to + slots[k]] = partVertices[to + weightOf[k]] == 0 ? (byte)0 : slotMap[vertices[from + slots[k]]];
                }
            }
            return partBones.Count <= DaiMaxSectionBones;
        }

        private static int Bits(BitArray bits)
        {
            int c = 0;
            foreach (bool bit in bits)
            {
                if (bit)
                {
                    c++;
                }
            }
            return c;
        }

        private static bool HasUvs(FbxNode node)
        {
            FbxNodeAttribute attr = node?.GetNodeAttribute(FbxNodeAttribute.EType.eMesh);
            return attr != null && new FbxMesh(attr).GetElementUV(0, FbxLayerElement.EType.eUnknown) != null;
        }

        // [Fork] LOD at the end of a name: _lod0, LOD0 or lod.000 (our export), with any Blender .001 ending after it
        private static readonly Regex LodName = new Regex(@"lod[._\- ]?([0-9]+)((\.[0-9]{3,})*)$", RegexOptions.CultureInvariant);
        private static readonly Regex BlenderSuffix = new Regex(@"(\.[0-9]{3,})+$", RegexOptions.CultureInvariant);

        private static int LodIndexOf(string lowerName, out bool endingSkipped)
        {
            Match match = LodName.Match(lowerName);
            endingSkipped = match.Success && match.Groups[2].Length > 0;
            if (match.Success)
            {
                return int.TryParse(match.Groups[1].Value, out int lod) ? lod : -1;
            }

            // older rule: the last character
            char last = lowerName[lowerName.Length - 1];
            return last >= '0' && last <= '9' ? last - '0' : -1;
        }

        private static string WithoutBlenderSuffix(string name)
        {
            return BlenderSuffix.Replace(name, "");
        }

        private static string NameList(List<string> names)
        {
            return string.Join(", ", names.Take(10)) + (names.Count > 10 ? ", ..." : "");
        }

        private static int FreeSection(List<MeshSetSection> sections, List<FbxNode> mapping, string name)
        {
            for (int i = 0; i < sections.Count; i++)
            {
                if (sections[i].Name == name && mapping[i] == null)
                {
                    return i;
                }
            }
            return -1;
        }

        private void ProcessLod(List<FbxNode> nodes, int lodIndex, List<FbxNode[]> depthNodes)
        {
            MeshSetLod meshLod = m_meshSet.Lods[lodIndex];
            List<FbxNode> sectionNodes = new List<FbxNode>();

            foreach (FbxNode child in nodes)
            {
                FbxNodeAttribute attr = child.GetNodeAttribute(FbxNodeAttribute.EType.eMesh);
                if (attr != null)
                {
                    sectionNodes.Add(child);
                }
            }

            if (sectionNodes.Count == 0)
            {
                throw new FBXImportNoMeshesFoundException(lodIndex);
            }

            List<MeshSetSection> meshSections = new List<MeshSetSection>();
            List<MeshSetSection> depthSections = new List<MeshSetSection>();
            List<MeshSetSection> shadowSections = new List<MeshSetSection>();

            foreach (MeshSetSection meshSection in meshLod.Sections)
            {
                if (!string.IsNullOrEmpty(meshSection.Name))
                {
                    meshSections.Add(meshSection);
                }
                else
                {
                    if (meshLod.IsSectionInCategory(meshSection, MeshSubsetCategory.MeshSubsetCategory_ZOnly))
                    {
                        depthSections.Add(meshSection);
                    }
                    else
                    {
                        shadowSections.Add(meshSection);
                    }
                }
            }

            List<FbxNode> sectionNodeMapping = new List<FbxNode>();
            List<FbxNode> unclaimedNodes = new List<FbxNode>();
            List<FbxNode> allNodes = new List<FbxNode>();
            List<KeyValuePair<MeshSetSection, FbxNode>> usedNodes = new List<KeyValuePair<MeshSetSection, FbxNode>>();
            sectionNodeMapping.AddRange(new FbxNode[meshSections.Count]);

            // [Fork] exact names claim their section first, then names with a Blender .001 ending; a name shared by several sections takes the first free one
            List<FbxNode> inexact = new List<FbxNode>();
            foreach (var node in sectionNodes)
            {
                string sectionName = node.Name;
                if (sectionName.Contains(':'))
                {
                    // remove the lod portion of the name
                    sectionName = sectionName.Remove(sectionName.IndexOf(':'));
                }

                int idx = FreeSection(meshSections, sectionNodeMapping, sectionName);
                if (idx != -1)
                {
                    sectionNodeMapping[idx] = node;
                }
                else
                {
                    inexact.Add(node);
                }
            }

            foreach (var node in inexact)
            {
                string sectionName = node.Name.Contains(':') ? node.Name.Remove(node.Name.IndexOf(':')) : node.Name;
                string bare = WithoutBlenderSuffix(sectionName);

                int idx = bare != sectionName ? FreeSection(meshSections, sectionNodeMapping, bare) : -1;
                if (idx != -1)
                {
                    sectionNodeMapping[idx] = node;
                }
                else
                {
                    unclaimedNodes.Add(node);
                }
            }

            List<byte[]> sectionsVertices = new List<byte[]>();
            List<List<uint>> sectionsIndices = new List<List<uint>>();
            List<MeshSetSection> processedSections = new List<MeshSetSection>();
            uint vertexBufferSize = 0;
            uint totalIndices = 0;

            // clear out old bones
            meshLod.ClearBones();

            // process each mesh renderable section first
            for (int i = 0; i < sectionNodeMapping.Count; i++)
            {
                var node = sectionNodeMapping[i];
                int sectionIndex = meshLod.Sections.IndexOf(meshSections[i]);

                if (node == null)
                {
                    if (unclaimedNodes.Count > 0)
                    {
                        node = unclaimedNodes.First();
                        unclaimedNodes.RemoveAt(0);
                    }
                    else
                    {
                        // kill section
                        meshSections[i].VertexCount = 0;
                        meshSections[i].PrimitiveCount = 0;
                        meshSections[i].VertexOffset = 0;
                        meshSections[i].StartIndex = 0;
                        meshSections[i].SetPaddedStartIndex(0);
                        continue;
                    }
                }

                MemoryStream vertices = new MemoryStream();
                List<uint> indices = new List<uint>();

                ProcessSection(new FbxNode[] { node }, meshLod, sectionIndex, vertices, indices, vertexBufferSize, ref totalIndices);

                sectionsVertices.Add(vertices.ToArray());
                sectionsIndices.Add(indices);
                processedSections.Add(meshSections[i]);

                vertexBufferSize += (uint)vertices.Length;
                vertices.Dispose();

                allNodes.Add(node);
                usedNodes.Add(new KeyValuePair<MeshSetSection, FbxNode>(meshSections[i], node));
            }

            if (unclaimedNodes.Count > 0)
            {
                m_logger?.LogWarning("LOD {0}: no section was left for {1} object(s), so they were not imported: {2}", lodIndex, unclaimedNodes.Count, NameList(unclaimedNodes.Select(n => n.Name).ToList()));
            }

            // [DAV fix] the game's own meshes have one depth section per visible section, with the same material. Filling them in order mixed them up
            if (depthNodes == null && ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
            {
                depthNodes = new List<FbxNode[]>();
                foreach (MeshSetSection depth in depthSections)
                {
                    List<MeshSetSection> twins = depthSections.Where(d => d.MaterialId == depth.MaterialId).ToList();
                    List<FbxNode> match = usedNodes.Where(u => u.Key.MaterialId == depth.MaterialId).Select(u => u.Value).ToList();

                    // several depth sections with one material each take one of its meshes, the last takes what is left
                    int place = twins.IndexOf(depth);
                    depthNodes.Add((twins.Count == 1 ? match : place == twins.Count - 1 ? match.Skip(place) : match.Skip(place).Take(1)).ToArray());
                }

                // an opaque material with no depth section of its own shares one, as in the game's meshes: the first shadow depth section without UVs
                List<FbxNode> leftover = usedNodes.Where(u => !depthSections.Any(d => d.MaterialId == u.Key.MaterialId)
                    && meshLod.IsSectionInCategory(u.Key, MeshSubsetCategory.MeshSubsetCategory_Opaque)).Select(u => u.Value).ToList();
                if (leftover.Count > 0 && depthSections.Count > 0)
                {
                    Func<MeshSetSection, bool> noUvs = d => !d.GeometryDeclDesc[0].Elements.Take(d.GeometryDeclDesc[0].ElementCount).Any(e => e.Usage >= VertexElementUsage.TexCoord0 && e.Usage <= VertexElementUsage.TexCoord7);
                    int target = depthSections.FindIndex(d => noUvs(d) && meshLod.IsSectionInCategory(d, MeshSubsetCategory.MeshSubsetCategory_Shadow));
                    if (target < 0)
                    {
                        target = depthSections.FindIndex(d => noUvs(d));
                    }
                    if (target < 0)
                    {
                        target = 0;
                    }
                    depthNodes[target] = depthNodes[target].Concat(leftover).ToArray();
                }

                // [DAV fix] imported skin smears under upscaling when it is drawn in its own depth section (the one with UVs), so it joins the first shadow depth section without UVs
                if (m_skinMaterials.Count > 0)
                {
                    Func<MeshSetSection, bool> hasUvs = d => d.GeometryDeclDesc[0].Elements.Take(d.GeometryDeclDesc[0].ElementCount).Any(e => e.Usage >= VertexElementUsage.TexCoord0 && e.Usage <= VertexElementUsage.TexCoord7);
                    int plain = depthSections.FindIndex(d => !hasUvs(d) && meshLod.IsSectionInCategory(d, MeshSubsetCategory.MeshSubsetCategory_Shadow));
                    for (int d = 0; d < depthSections.Count && plain >= 0; d++)
                    {
                        if (d != plain && m_skinMaterials.Contains(depthSections[d].MaterialId) && hasUvs(depthSections[d]))
                        {
                            depthNodes[plain] = depthNodes[plain].Concat(depthNodes[d]).ToArray();
                            depthNodes[d] = new FbxNode[0];
                            // keep the skin's bone count, up to what the section's vertex layout has room for
                            int boneSlots = 4 * depthSections[plain].GeometryDeclDesc[0].Elements.Take(depthSections[plain].GeometryDeclDesc[0].ElementCount).Count(e => e.Usage == VertexElementUsage.BoneIndices || e.Usage == VertexElementUsage.BoneIndices2);
                            int skinBones = Math.Min((int)depthSections[d].BonesPerVertex, boneSlots);
                            if (skinBones > depthSections[plain].BonesPerVertex)
                            {
                                depthSections[plain].BonesPerVertex = (byte)skinBones;
                            }
                            m_logger?.Log("LOD {0}: the skin's shadow now uses the shadow section without UVs.", lodIndex);
                        }
                    }
                }

                if (depthNodes.All(d => d.Length == 0))
                {
                    depthNodes = new List<FbxNode[]> { allNodes.ToArray() };
                }
            }

            // [DAI fix] merging the nodes first loses the UVs of a mesh the Editor exported, and one section with too many bones stretches the shadow
            if (depthNodes == null)
            {
                List<List<FbxNode>> depthGroups = new List<List<FbxNode>> { allNodes };
                if (!m_settings.SingleDepthSection)
                {
                    depthGroups = SplitDepthGroupsByBones(depthGroups, lodIndex);
                }
                depthNodes = depthGroups.Select(g => g.ToArray()).ToList();
            }

            // depth sections
            for (int i = 0; i < depthSections.Count; i++)
            {
                int sectionIndex = meshLod.Sections.IndexOf(depthSections[i]);

                if (i < depthNodes.Count && (depthNodes[i].Length > 0 || !ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard)))
                {
                    MemoryStream vertices = new MemoryStream();
                    List<uint> indices = new List<uint>();

                    ProcessSection(depthNodes[i], meshLod, sectionIndex, vertices, indices, vertexBufferSize, ref totalIndices);

                    sectionsVertices.Add(vertices.ToArray());
                    sectionsIndices.Add(indices);
                    processedSections.Add(depthSections[i]);

                    vertexBufferSize += (uint)vertices.Length;
                    vertices.Dispose();
                }
                else
                {
                    // kill section
                    depthSections[i].VertexCount = 0;
                    depthSections[i].PrimitiveCount = 0;
                    depthSections[i].VertexOffset = 0;
                    depthSections[i].StartIndex = 0;
                    depthSections[i].SetPaddedStartIndex(0);
                }
            }

            // shadow sections
            for (int i = 0; i < shadowSections.Count; i++)
            {
                int sectionIndex = meshLod.Sections.IndexOf(shadowSections[i]);

                if (i == 0)
                {
                    MemoryStream vertices = new MemoryStream();
                    List<uint> indices = new List<uint>();

                    ProcessSection(allNodes.ToArray(), meshLod, sectionIndex, vertices, indices, vertexBufferSize, ref totalIndices);

                    sectionsVertices.Add(vertices.ToArray());
                    sectionsIndices.Add(indices);
                    processedSections.Add(shadowSections[i]);

                    vertexBufferSize += (uint)vertices.Length;
                    vertices.Dispose();
                }
                else
                {
                    // kill section
                    shadowSections[i].VertexCount = 0;
                    shadowSections[i].PrimitiveCount = 0;
                    shadowSections[i].VertexOffset = 0;
                    shadowSections[i].StartIndex = 0;
                    shadowSections[i].SetPaddedStartIndex(0);
                }
            }

            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
            {
                SplitDaiSectionsByBones(meshLod, processedSections, sectionsVertices, sectionsIndices);
            }

            if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII))
            {
                // update shader block depot mesh parameters (the depot's blocks are the project's own, so this waits too)
                int lod = lodIndex;
                var sections = meshLod.Sections.Select(sec => new { sec.PrimitiveCount, sec.VertexOffset, sec.StartIndex }).ToList();
                foreach (var depot in m_shaderBlockDepots)
                {
                    m_pendingEdits.Add(() =>
                    {
                        var sbe = depot.GetSectionEntry(lod);
                        for (int i = 0; i < sections.Count; i++)
                        {
                            MeshParamDbBlock meshParams = sbe.GetMeshParams(i);
                            if (meshParams != null)
                            {
                                meshParams.SetParameterValue("!primitiveCount", sections[i].PrimitiveCount);
                                meshParams.SetParameterValue("!vertexStreamOffsets0", sections[i].VertexOffset);
                                meshParams.SetParameterValue("!startIndex", sections[i].StartIndex);
                                meshParams.IsModified = true;
                            }
                        }

                        App.AssetManager.ModifyRes(depot.ResourceId, depot);
                        m_resEntry.LinkAsset(App.AssetManager.GetResEntry(depot.ResourceId));
                    });
                }
            }

            // [DAV fix] the cloth wrapping follows the new vertices, and the cloth values the FBX can't carry come back.
            // With the repair it waits until the depth copies are built, because the wrapping has an entry for those too
            if (m_depthPlan == null || m_depthPlan.LeftAlone != null)
            {
                m_cloth?.ProcessLod(lodIndex, processedSections, sectionsVertices);
            }

            bool largeIndexBuffer = false;
            foreach (var section in meshLod.Sections)
            {
                if (section.VertexCount > 65535)
                {
                    largeIndexBuffer = true;
                    break;
                }
            }
            
            // [DAV fix] rebuild the depth copies from the sections themselves, by the shader links
            if (m_depthPlan != null && m_depthPlan.LeftAlone == null)
            {
                DepthCopyRepair.LodGeometry geometry = new DepthCopyRepair.LodGeometry();
                foreach (MeshSetSection section in meshLod.Sections)
                {
                    int index = processedSections.IndexOf(section);
                    geometry.Vertices.Add(index >= 0 ? sectionsVertices[index] : new byte[0]);
                    geometry.Indices.Add(index >= 0 ? sectionsIndices[index] : new List<uint>());
                }

                DepthCopyRepair.RebuildLod(m_depthPlan, m_meshSet, lodIndex, geometry);

                if (m_cloth != null)
                {
                    List<MeshSetSection> filled = new List<MeshSetSection>();
                    List<byte[]> filledVertices = new List<byte[]>();
                    for (int i = 0; i < meshLod.Sections.Count; i++)
                    {
                        if (meshLod.Sections[i].VertexCount > 0)
                        {
                            filled.Add(meshLod.Sections[i]);
                            filledVertices.Add(geometry.Vertices[i]);
                        }
                    }

                    m_cloth.ProcessLod(lodIndex, filled, filledVertices);
                }

                meshLod.SetIndexBufferFormatSize(largeIndexBuffer ? 4 : 2);
                CommitLodData(meshLod, DepthCopyRepair.WriteLod(meshLod, geometry, largeIndexBuffer));
                return;
            }

            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
            {
                // Veilguard stores the aligned start in both fields and expects the padding to exist in the chunk
                uint paddedStartIndex = 0;
                for (int i = 0; i < processedSections.Count; i++)
                {
                    processedSections[i].StartIndex = paddedStartIndex;
                    processedSections[i].SetPaddedStartIndex(paddedStartIndex);
                    paddedStartIndex += (uint)sectionsIndices[i].Count;

                    if (!largeIndexBuffer && (paddedStartIndex & 1) != 0 && i < processedSections.Count - 1)
                    {
                        sectionsIndices[i].Add(0);
                        paddedStartIndex++;
                    }
                }
            }

            // write out new chunk/inline data
            using (NativeWriter writer = new NativeWriter(new MemoryStream()))
            {
                foreach (byte[] buffer in sectionsVertices)
                {
                    writer.Write(buffer);
                }

                writer.WritePadding(0x10);
                meshLod.VertexBufferSize = (uint)writer.Position;
                foreach (List<uint> buffer in sectionsIndices)
                {
                    foreach (uint index in buffer)
                    {
                        if (largeIndexBuffer)
                        {
                            writer.Write(index);
                        }
                        else
                        {
                            writer.Write((ushort)index);
                        }
                    }
                }
                writer.WritePadding(0x10);
                meshLod.IndexBufferSize = (uint)(writer.Position - meshLod.VertexBufferSize);
                meshLod.SetIndexBufferFormatSize((largeIndexBuffer) ? 4 : 2);

                CommitLodData(meshLod, writer.ToByteArray());
            }
        }

        private void CommitLodData(MeshSetLod meshLod, byte[] data)
        {
            if (meshLod.ChunkId != Guid.Empty)
            {
                Guid chunkId = meshLod.ChunkId;
                m_pendingEdits.Add(() =>
                {
                    App.AssetManager.ModifyChunk(chunkId, data);

                    ChunkAssetEntry chunkEntry = App.AssetManager.GetChunkEntry(chunkId);
                    m_resEntry.LinkAsset(chunkEntry);
                });
            }
            else
            {
                meshLod.SetInlineData(data);
            }
        }

        private void ProcessSection(FbxNode[] sectionNodes, MeshSetLod meshLod, int sectionIndex, MemoryStream verticesBuffer, List<uint> indicesBuffer, uint vertexOffset, ref uint startIndex)
        {
            MeshSetSection meshSection = meshLod.Sections[sectionIndex];
            uint indexOffset = 0;

            meshSection.VertexOffset = vertexOffset;
            meshSection.StartIndex = startIndex;

            meshSection.VertexCount = 0;
            meshSection.PrimitiveCount = 0;

            // [Editor fix] the game reads a stream's vertices back to back, so a section built from several meshes collects each stream apart
            int streamCount = meshSection.GeometryDeclDesc[0].Streams.Length;
            MemoryStream[] streamData = new MemoryStream[streamCount];
            long lastStreamPadMissing = 0;

            Vector3 boxMin = new Vector3(float.MaxValue);
            Vector3 boxMax = new Vector3(float.MinValue);

            List<ushort> boneList = new List<ushort>();
            List<string> boneNames = new List<string>();
            List<string> procBones = new List<string>();

            // load in skeleton
            dynamic skeleton = null;
            if (m_settings != null && m_settings.SkeletonAsset != "")
            {
                skeleton = App.AssetManager.GetEbx(App.AssetManager.GetEbxEntry(m_settings.SkeletonAsset)).RootObject;
            }

            // collect bones first
            foreach (FbxNode sectionNode in sectionNodes)
            {
                if (sectionNode == null)
                {
                    continue;
                }

                FbxNodeAttribute attr = sectionNode.GetNodeAttribute(FbxNodeAttribute.EType.eMesh);
                FbxMesh fmesh = new FbxMesh(attr);
                FbxSkin fskin = (fmesh.GetDeformerCount(FbxDeformer.EDeformerType.eSkin) != 0)
                    ? new FbxSkin(fmesh.GetDeformer(0, FbxDeformer.EDeformerType.eSkin))
                    : null;

                if (fskin != null)
                {
                    // collect any procedural bones
                    foreach (FbxCluster cluster in fskin.Clusters)
                    {
                        FbxNode bone = cluster.GetLink();
                        if (bone.Name.StartsWith("PROC"))
                        {
                            if (!procBones.Contains(bone.Name))
                            {
                                procBones.Add(bone.Name);
                            }
                        }
                    }

                    VertexElementFormat boneIndicesFormat = meshSection.GeometryDeclDesc[0].Elements.FirstOrDefault(elem => elem.Usage == VertexElementUsage.BoneIndices).Format;

                    // MEC/BF1/SWBF2/BFV/Anthem/FIFA19/FIFA20/BFN/SWS
                    //if (ProfilesLibrary.IsLoaded(ProfileVersion.MirrorsEdgeCatalyst, ProfileVersion.Fifa17, ProfileVersion.Fifa18,
                    //    ProfileVersion.Battlefield5, ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Madden19,
                    //    ProfileVersion.Fifa19, ProfileVersion.Anthem, ProfileVersion.Madden20,
                    //    ProfileVersion.Fifa20, ProfileVersion.StarWarsSquadrons))
                    if (boneIndicesFormat == VertexElementFormat.UShort4)
                    {
                        // ushort/uint, can handle long lists so just put all bones into sections
                        for (int i = 0; i < skeleton.BoneNames.Count; i++)
                        {
                            if (!boneList.Contains((ushort)i))
                            {
                                boneList.Add((ushort)i);
                                boneNames.Add(skeleton.BoneNames[i]);
                            }
                        }
                    }
                    else
                    {
                        // byte, can only handle sublists, so only obtain bones used
                        foreach (FbxCluster cluster in fskin.Clusters)
                        {
                            if (cluster.ControlPointIndicesCount == 0)
                            {
                                continue;
                            }

                            FbxNode bone = cluster.GetLink();
                            int found = skeleton.BoneNames.IndexOf(bone.Name);
                            if (found == -1)
                            {
                                // the wrong skeleton used to end in 'Index was out of range'
                                throw new FBXImportMissingBoneException(bone.Name, m_settings.SkeletonAsset);
                            }
                            ushort idx = (ushort)found;

                            if (!boneList.Contains(idx))
                            {
                                boneList.Add(idx);
                                boneNames.Add(skeleton.BoneNames[idx]);
                            }
                        }
                    }

                    foreach (string bone in procBones)
                    {
                        ushort boneIdx = ushort.Parse(bone.Replace("PROC_Bone", ""));
                        for (int i = 0; i <= boneIdx; i++)
                        {
                            if (!boneList.Contains((ushort)(skeleton.BoneNames.Count + i)))
                            {
                                boneList.Add((ushort)(skeleton.BoneNames.Count + i));
                                boneNames.Add("PROC_Bone" + i);
                            }
                        }
                    }
                }
            }

            ushort[] boneListArray = boneList.ToArray();
            string[] boneNamesArray = boneNames.ToArray();
            Array.Sort(boneListArray, boneNamesArray);

            meshSection.SetBones(boneListArray);
            meshLod.AddBones(boneListArray, boneNamesArray);

            boneList.Clear();
            boneList.AddRange(boneListArray);

            foreach (FbxNode sectionNode in sectionNodes)
            {
                if (sectionNode == null)
                {
                    continue;
                }

                // obtain the mesh component of the node
                FbxNodeAttribute attr = sectionNode.GetNodeAttribute(FbxNodeAttribute.EType.eMesh);
                FbxMesh fmesh = new FbxMesh(attr);
                FbxSkin fskin = (fmesh.GetDeformerCount(FbxDeformer.EDeformerType.eSkin) != 0)
                    ? new FbxSkin(fmesh.GetDeformer(0, FbxDeformer.EDeformerType.eSkin))
                    : null;

                // [DAV fix] cloth: black blend colours are a part painted out of the cloth, no colours at all are not
                if (m_cloth != null && fmesh.GetElementVertexColor("BlendWeights") == null)
                {
                    m_cloth.NoBlendColours(meshSection);
                }

                // check for mandatory UVs/tangents/binormals
                if (fmesh.GetElementUV(0, FbxLayerElement.EType.eUnknown) == null)
                {
                    throw new FBXImportMissingUvsException();
                }

                if (fmesh.GetElementTangent(0) == null || fmesh.GetElementBinormal(0) == null)
                {
                    throw new FBXImportMissingTangentsException();
                }

                Matrix sectionMatrix = new FbxMatrix(sectionNode.EvaluateGlobalTransform()).ToSharpDX();

                List<List<ushort>> boneIndices = new List<List<ushort>>();
                List<List<byte>> boneWeights = new List<List<byte>>();
                int totalBoneInfluences = 0;

                // grab all the indices/weights from the skin clusters
                if (fskin != null)
                {
                    // collect all indices and weights
                    foreach (FbxCluster cluster in fskin.Clusters)
                    {
                        if (cluster.ControlPointIndicesCount == 0)
                        {
                            continue;
                        }

                        int[] tmpIndices = cluster.GetControlPointIndices();
                        double[] tmpWeights = cluster.GetControlPointWeights();

                        FbxNode bone = cluster.GetLink();
                        ushort boneIdx = 0xFFFF;

                        if (procBones.Contains(bone.Name))
                        {
                            // append 0x8000 to proc bones
                            boneIdx = (ushort)(0x8000 | ushort.Parse(bone.Name.Replace("PROC_Bone", "")));
                        }
                        else
                        {
                            int found = skeleton.BoneNames.IndexOf(bone.Name);
                            // [DAV fix] a bone the skeleton doesn't have used to get an index past every bone, which stretches in game
                            if (found == -1 && ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) && tmpWeights.Any(w => (byte)Math.Round(w * 255.0) > 0))
                            {
                                throw new FBXImportMissingBoneException(bone.Name, m_settings.SkeletonAsset, " If a part came from another mesh, move that part onto this mesh's bones in Blender first.");
                            }
                            boneIdx = (ushort)boneList.IndexOf((ushort)found);
                        }

                        for (int i = 0; i < tmpIndices.Length; i++)
                        {
                            int idx = tmpIndices[i];
                            while (boneIndices.Count <= idx)
                            {
                                boneIndices.Add(new List<ushort>());
                                boneWeights.Add(new List<byte>());
                            }

                            if (((byte)Math.Round(tmpWeights[i] * 255.0)) > 0)
                            {
                                boneIndices[idx].Add(boneIdx);
                                boneWeights[idx].Add((byte)Math.Round(tmpWeights[i] * 255.0));
                                if (m_gameBones > 0 && boneIdx < 0x8000 && boneList[boneIdx] >= m_gameBones)
                                {
                                    m_strayBones = true;
                                }
                            }
                        }
                    }

                    totalBoneInfluences = meshSection.BonesPerVertex;
                }

                // Write vertices into a temp import buffer, checking to see if there is a matching vertex already
                // stored, if so, return existing index,otherwise add new vertex and return the new index, this should reduce the
                // redundant vertices, but also ensure that vertices are duplicated in places where normals or UVs may differ

                List<DbObject> vertices = new List<DbObject>();
                vertices.AddRange(new DbObject[fmesh.ControlPointsCount]);

                List<int>[] indexToVertexMap = new List<int>[fmesh.ControlPointsCount];
                List<int> indices = new List<int>();
                IntPtr buffer = fmesh.GetControlPoints();
                int foundBoneInfluences = 0;

                for (int i = 0; i < fmesh.PolygonCount; i++)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        //int index = (i * 3) + j;
                        int vertexIndex = fmesh.GetPolygonIndex(i, j);
                        DbObject vertex = DbObject.CreateObject();

                        Vector4 position;
                        Vector3 normal;
                        Vector3 tangent;
                        Vector3 binormal;
                        ushort[] finalBoneIndices = null;
                        byte[] finalBoneWeights = null;

                        // position
                        unsafe
                        {
                            double* pointsPtr = (double*)(buffer + (vertexIndex * 32));
                            position = new Vector4((float)pointsPtr[XAxis] * Scale, (float)pointsPtr[YAxis] * Scale, (float)(pointsPtr[ZAxis] * FlipZ) * Scale, 1.0f);
                        }

                        // normal
                        {
                            FbxLayerElementNormal layerElemNormal = fmesh.GetElementNormal(0);
                            int mappingIndex = (layerElemNormal.MappingMode == EMappingMode.eByControlPoint) ? vertexIndex : (i * 3) + j;
                            int actualIndex = mappingIndex;
                            if (layerElemNormal.ReferenceMode != EReferenceMode.eDirect)
                            {
                                layerElemNormal.IndexArray.GetAt(mappingIndex, out actualIndex);
                            }

                            layerElemNormal.DirectArray.GetAt(actualIndex, out Vector4 tmp);
                            normal = new Vector3(tmp[XAxis], tmp[YAxis], tmp[ZAxis] * FlipZ);
                        }

                        // tangent
                        {
                            FbxLayerElementTangent layerElemTangent = fmesh.GetElementTangent(0);
                            int mappingIndex = (layerElemTangent.MappingMode == EMappingMode.eByControlPoint) ? vertexIndex : (i * 3) + j;
                            int actualIndex = mappingIndex;
                            if (layerElemTangent.ReferenceMode != EReferenceMode.eDirect)
                            {
                                layerElemTangent.IndexArray.GetAt(mappingIndex, out actualIndex);
                            }

                            layerElemTangent.DirectArray.GetAt(actualIndex, out Vector4 tmp);
                            tangent = new Vector3(tmp[XAxis], tmp[YAxis], tmp[ZAxis] * FlipZ);
                        }

                        // binormal
                        {
                            FbxLayerElementBinormal layerElemBinormal = fmesh.GetElementBinormal(0);
                            int mappingIndex = (layerElemBinormal.MappingMode == EMappingMode.eByControlPoint) ? vertexIndex : (i * 3) + j;
                            int actualIndex = mappingIndex;
                            if (layerElemBinormal.ReferenceMode != EReferenceMode.eDirect)
                            {
                                layerElemBinormal.IndexArray.GetAt(mappingIndex, out actualIndex);
                            }

                            layerElemBinormal.DirectArray.GetAt(actualIndex, out Vector4 tmp);
                            binormal = new Vector3(tmp[XAxis], tmp[YAxis], tmp[ZAxis] * FlipZ);
                        }

                        // indices/weights
                        if (fskin != null)
                        {
                            List<ushort> localBoneIndices = new List<ushort>();
                            List<byte> localBoneWeights = new List<byte>();

                            // sort indices/weights by biggest influence
                            var boneIndicesAndWeights = boneIndices[vertexIndex].Select((boneIndex, z) => new { boneIndex, boneWeight = boneWeights[vertexIndex][z] });
                            boneIndicesAndWeights = boneIndicesAndWeights.OrderByDescending(a => a.boneWeight);

                            localBoneIndices.AddRange(boneIndicesAndWeights.Select(a => a.boneIndex));
                            localBoneWeights.AddRange(boneIndicesAndWeights.Select(a => a.boneWeight));

                            foundBoneInfluences = (localBoneIndices.Count > foundBoneInfluences) ? localBoneIndices.Count : foundBoneInfluences;

                            while (localBoneIndices.Count > totalBoneInfluences)
                            {
                                // remove the lowest influence bones
                                localBoneIndices.RemoveRange(totalBoneInfluences, localBoneIndices.Count - totalBoneInfluences);
                                localBoneWeights.RemoveRange(totalBoneInfluences, localBoneWeights.Count - totalBoneInfluences);
                            }

                            int totalWeight = 0;
                            for (int k = 0; k < localBoneWeights.Count; k++)
                            {
                                totalWeight += localBoneWeights[k];
                            }

                            if (totalWeight != 255)
                            {
                                // normalize remaining weights across the range
                                for (int k = 0; k < localBoneWeights.Count; k++)
                                {
                                    localBoneWeights[k] = (byte)(Math.Round((localBoneWeights[k] / (double)totalWeight) * 255));
                                    if (localBoneWeights[k] <= 0)
                                    {
                                        localBoneIndices[k] = 0;
                                    }
                                }

                                totalWeight = 0;
                                int maxWeight = 0;
                                int maxIndex = -1;

                                for (int k = 0; k < localBoneWeights.Count; k++)
                                {
                                    totalWeight += localBoneWeights[k];
                                    if (localBoneWeights[k] > maxWeight)
                                    {
                                        maxWeight = localBoneWeights[k];
                                        maxIndex = k;
                                    }
                                }
                                if (totalWeight > 0 && totalWeight != 255)
                                {
                                    localBoneWeights[maxIndex] = (byte)(maxWeight + (255 - totalWeight));
                                }
                                else if (totalWeight == 0 && fmesh.ElementVertexColorCount <= 1)
                                {
                                    //System.ArgumentOutOfRangeException | If Vertex Group per Vertex > 8 (LOD 1 - 5)
                                    throw new FBXImportLodsVertexGroupException();
                                }
                                else if (totalWeight == 0 && fmesh.ElementVertexColorCount > 1)
                                {
                                    //System.ArgumentOutOfRangeException | Weights for any given vertex can not be below 0.002
                                    throw new FBXImportWeightsThresholdException();
                                }
                            }

                            // sort by bone indices
                            finalBoneIndices = localBoneIndices.ToArray();
                            finalBoneWeights = localBoneWeights.ToArray();
                            Array.Sort(finalBoneIndices, finalBoneWeights);

                            localBoneIndices.Clear();
                            localBoneWeights.Clear();

                            // resize arrays to hold exactly 8
                            int origCount = finalBoneIndices.Length;
                            for (int z = 0; z < 8 - origCount; z++)
                            {
                                localBoneIndices.Add(finalBoneIndices[0]);
                            }

                            localBoneIndices.AddRange(finalBoneIndices);

                            if (origCount <= 8)
                            {
                                localBoneWeights.AddRange(new byte[8 - origCount]);
                            }
                            else
                            {
                                //System.OverflowException | If Vertex Group per Vertex > 8 (LOD 0)
                                throw new FBXImportVertexGroupException();
                            }

                            localBoneWeights.AddRange(finalBoneWeights);

                            // finalize
                            finalBoneIndices = localBoneIndices.ToArray();
                            finalBoneWeights = localBoneWeights.ToArray();
                        }

                        vertex.SetValue("Pos", position);
                        vertex.SetValue("Binormal", binormal);
                        vertex.SetValue("Normal", normal);
                        vertex.SetValue("Tangent", tangent);

                        // add mandatory UV channel
                        {
                            FbxLayerElementUV layerUV = fmesh.GetElementUV(0, FbxLayerElement.EType.eUnknown);
                            if (layerUV != null)
                            {
                                int mappingIndex = (layerUV.MappingMode == EMappingMode.eByControlPoint) ? vertexIndex : (i * 3) + j;
                                int actualIndex = mappingIndex;
                                if (layerUV.ReferenceMode != EReferenceMode.eDirect)
                                {
                                    layerUV.IndexArray.GetAt(mappingIndex, out actualIndex);
                                }

                                layerUV.DirectArray.GetAt(actualIndex, out Vector2 uv);
                                vertex.SetValue("TexCoord" + 0, uv);
                            }
                        }

                        foreach (GeometryDeclarationDesc.Element elem in meshSection.GeometryDeclDesc[0].Elements)
                        {
                            switch (elem.Usage)
                            {
                                case VertexElementUsage.BoneIndices: vertex.SetValue("BoneIndices", finalBoneIndices); break;
                                case VertexElementUsage.BoneWeights: vertex.SetValue("BoneWeights", finalBoneWeights); break;

                                case VertexElementUsage.Color0:
                                    {
                                        FbxLayerElementVertexColor vc = fmesh.GetElementVertexColor(0);
                                        if (vc != null)
                                        {
                                            int mappingIndex = (vc.MappingMode == EMappingMode.eByControlPoint) ? vertexIndex : (i * 3) + j;
                                            int actualIndex = mappingIndex;
                                            if (vc.ReferenceMode != EReferenceMode.eDirect)
                                            {
                                                vc.IndexArray.GetAt(mappingIndex, out actualIndex);
                                            }

                                            vc.DirectArray.GetAt(actualIndex, out ColorBGRA color);
                                            vertex.SetValue("Color0", color);
                                        }
                                    }
                                    break;

                                case VertexElementUsage.Color1:
                                    {
                                        FbxLayerElementVertexColor vc = fmesh.GetElementVertexColor(1);
                                        if (vc != null)
                                        {
                                            int mappingIndex = (vc.MappingMode == EMappingMode.eByControlPoint) ? vertexIndex : (i * 3) + j;
                                            int actualIndex = mappingIndex;
                                            if (vc.ReferenceMode != EReferenceMode.eDirect)
                                            {
                                                vc.IndexArray.GetAt(mappingIndex, out actualIndex);
                                            }

                                            vc.DirectArray.GetAt(actualIndex, out ColorBGRA color);
                                            vertex.SetValue("Color1", color);
                                        }
                                    }
                                    break;

                                case VertexElementUsage.MaskUv:
                                    {
                                        FbxLayerElementUV layerUV = fmesh.GetElementUV("MaskUv");
                                        if (layerUV != null)
                                        {
                                            int mappingIndex = (layerUV.MappingMode == EMappingMode.eByControlPoint) ? vertexIndex : (i * 3) + j;
                                            int actualIndex = mappingIndex;
                                            if (layerUV.ReferenceMode != EReferenceMode.eDirect)
                                            {
                                                layerUV.IndexArray.GetAt(mappingIndex, out actualIndex);
                                            }

                                            layerUV.DirectArray.GetAt(actualIndex, out Vector2 uv);
                                            vertex.SetValue("MaskUv", uv);
                                        }
                                    }
                                    break;

                                case VertexElementUsage.Delta:
                                    {
                                        FbxLayerElementVertexColor layerColor = fmesh.GetElementVertexColor("Delta");
                                        if (layerColor != null)
                                        {
                                            int mappingIndex = (layerColor.MappingMode == EMappingMode.eByControlPoint) ? vertexIndex : (i * 3) + j;
                                            int actualIndex = mappingIndex;
                                            if (layerColor.ReferenceMode != EReferenceMode.eDirect)
                                            {
                                                layerColor.IndexArray.GetAt(mappingIndex, out actualIndex);
                                            }

                                            layerColor.DirectArray.GetAt(actualIndex, out ColorBGRA color);
                                            vertex.SetValue("Delta", color);
                                        }
                                    }
                                    break;

                                case VertexElementUsage.BlendWeights:
                                    {
                                        FbxLayerElementVertexColor layerColor = fmesh.GetElementVertexColor("BlendWeights");
                                        if (layerColor != null)
                                        {
                                            int mappingIndex = (layerColor.MappingMode == EMappingMode.eByControlPoint) ? vertexIndex : (i * 3) + j;
                                            int actualIndex = mappingIndex;
                                            if (layerColor.ReferenceMode != EReferenceMode.eDirect)
                                            {
                                                layerColor.IndexArray.GetAt(mappingIndex, out actualIndex);
                                            }

                                            layerColor.DirectArray.GetAt(actualIndex, out ColorBGRA color);
                                            vertex.SetValue("BlendWeights", color.R / 255.0f);
                                        }
                                    }
                                    break;

                                case VertexElementUsage.RegionIds:
                                    {
                                        FbxLayerElementVertexColor layerColor = fmesh.GetElementVertexColor("RegionIds");
                                        if (layerColor != null)
                                        {
                                            int mappingIndex = (layerColor.MappingMode == EMappingMode.eByControlPoint) ? vertexIndex : (i * 3) + j;
                                            int actualIndex = mappingIndex;
                                            if (layerColor.ReferenceMode != EReferenceMode.eDirect)
                                            {
                                                layerColor.IndexArray.GetAt(mappingIndex, out actualIndex);
                                            }

                                            layerColor.DirectArray.GetAt(actualIndex, out ColorBGRA color);
                                            vertex.SetValue("RegionIds", (int)color.R);
                                        }
                                    }
                                    break;

                                case VertexElementUsage.SubMaterialIndex:
                                    {
                                        FbxLayerElementVertexColor layerColor = fmesh.GetElementVertexColor("SubMaterialIndex");
                                        if (layerColor != null)
                                        {
                                            int mappingIndex = (layerColor.MappingMode == EMappingMode.eByControlPoint) ? vertexIndex : (i * 3) + j;
                                            int actualIndex = mappingIndex;
                                            if (layerColor.ReferenceMode != EReferenceMode.eDirect)
                                            {
                                                layerColor.IndexArray.GetAt(mappingIndex, out actualIndex);
                                            }

                                            layerColor.DirectArray.GetAt(actualIndex, out ColorBGRA color);
                                            vertex.SetValue("SubMaterialIndex", color);
                                        }
                                    }
                                    break;

                                case VertexElementUsage.Pos:
                                case VertexElementUsage.BinormalSign:
                                case VertexElementUsage.Binormal:
                                case VertexElementUsage.Normal:
                                case VertexElementUsage.Tangent:
                                case VertexElementUsage.TangentSpace:
                                case VertexElementUsage.TexCoord0:
                                case VertexElementUsage.RadiosityTexCoord:
                                case VertexElementUsage.DisplacementMapTexCoord:
                                case VertexElementUsage.BoneIndices2:
                                case VertexElementUsage.BoneWeights2:
                                case VertexElementUsage.Unknown:
                                    break;

                                default:
                                    {
                                        if (elem.Usage >= VertexElementUsage.TexCoord1 && elem.Usage <= VertexElementUsage.TexCoord7)
                                        {
                                            int uvIndex = (int)(elem.Usage - VertexElementUsage.TexCoord0);
                                            FbxLayerElementUV layerUV = fmesh.GetElementUV(uvIndex, FbxLayerElement.EType.eUnknown);
                                            if (layerUV != null)
                                            {
                                                int mappingIndex = (layerUV.MappingMode == EMappingMode.eByControlPoint) ? vertexIndex : (i * 3) + j;
                                                int actualIndex = mappingIndex;
                                                if (layerUV.ReferenceMode != EReferenceMode.eDirect)
                                                {
                                                    layerUV.IndexArray.GetAt(mappingIndex, out actualIndex);
                                                }

                                                layerUV.DirectArray.GetAt(actualIndex, out Vector2 uv);
                                                vertex.SetValue("TexCoord" + uvIndex, uv);
                                            }
                                        }
                                        else
                                        {
                                            throw new FBXImportUnimplementDataTypeException(elem.Usage);
                                        }
                                    }
                                    break;
                            }
                        }

                        int foundIdx = -1;
                        if (indexToVertexMap[vertexIndex] != null)
                        {
                            foreach (int idx in indexToVertexMap[vertexIndex])
                            {
                                if (vertices[idx].GetValue<Vector4>("Pos") != vertex.GetValue<Vector4>("Pos"))
                                {
                                    continue;
                                }

                                if (vertices[idx].GetValue<Vector3>("Normal") != vertex.GetValue<Vector3>("Normal"))
                                {
                                    continue;
                                }

                                if (vertices[idx].GetValue<Vector3>("Tangent") != vertex.GetValue<Vector3>("Tangent"))
                                {
                                    continue;
                                }

                                if (vertices[idx].GetValue<Vector3>("Binormal") != vertex.GetValue<Vector3>("Binormal"))
                                {
                                    continue;
                                }

                                for (int k = 0; k < 8; k++)
                                {
                                    string channelName = "TexCoord" + k;
                                    if (vertex.HasValue(channelName))
                                    {
                                        if (vertices[idx].GetValue<Vector2>(channelName) != vertex.GetValue<Vector2>(channelName))
                                        {
                                            foundIdx = -2;
                                            break;
                                        }

                                    }
                                }

                                if (foundIdx == -1)
                                {
                                    foundIdx = idx;
                                    break;
                                }
                            }
                        }
                        else
                        {
                            indexToVertexMap[vertexIndex] = new List<int>();
                        }

                        if (foundIdx < 0)
                        {
                            if (vertices[vertexIndex] == null)
                            {
                                vertices[vertexIndex] = vertex;
                                indexToVertexMap[vertexIndex].Add(vertexIndex);
                                indices.Add(vertexIndex);
                            }
                            else
                            {
                                vertices.Add(vertex);
                                indexToVertexMap[vertexIndex].Add(vertices.Count - 1);
                                indices.Add(vertices.Count - 1);
                            }
                        }
                        else
                        {
                            indices.Add(foundIdx);
                        }
                    }
                }

                //if (foundBoneInfluences > totalBoneInfluences)
                //{
                //    // display warning about mismatching bones per vertex
                //    logger.LogWarning("Imported section '" + sectionNode.Name + "' contains " + foundBoneInfluences + " bones per vertex when the maximum for this section is " + totalBoneInfluences + " bones per vertex. Extra bone influences have been removed. This may result in incorrect skinning");
                //}

                // find and remove any redundant vertices
                List<int> indexToIndexMap = new List<int>(new int[vertices.Count]);
                int actualVertexId = 0;

                for (int vertexId = 0; vertexId < vertices.Count; vertexId++, actualVertexId++)
                {
                    if (vertices[vertexId] == null)
                    {
                        vertices.RemoveAt(vertexId);
                        vertexId--;
                    }
                    else
                    {
                        indexToIndexMap[actualVertexId] = vertexId;
                    }
                }

                // write new vertices
                MemoryStream nodeVertices = new MemoryStream();
                long[] streamStart = new long[streamCount];
                long[] streamEnd = new long[streamCount];
                using (NativeWriter chunkWriter = new NativeWriter(nodeVertices, true))
                {
                    for (int i = 0; i < meshSection.GeometryDeclDesc[0].Streams.Length; i++)
                    {
                        GeometryDeclarationDesc.Stream stream = meshSection.GeometryDeclDesc[0].Streams[i];
                        if (stream.VertexStride == 0)
                        {
                            continue;
                        }

                        streamStart[i] = chunkWriter.Position;

                        foreach (DbObject vertex in vertices)
                        {
                            Vector4 tmp = vertex.GetValue<Vector4>("Pos");
                            Vector4 position = Vector3.Transform(new Vector3(tmp.X, tmp.Y, tmp.Z), sectionMatrix);

                            Vector3 normal = Vector3.TransformNormal(vertex.GetValue<Vector3>("Normal"), sectionMatrix);
                            Vector3 tangent = Vector3.TransformNormal(vertex.GetValue<Vector3>("Tangent"), sectionMatrix);
                            Vector3 binormal = Vector3.TransformNormal(vertex.GetValue<Vector3>("Binormal"), sectionMatrix);

                            // for some reason the tangent gets stored inverted
                            tangent *= -1.0f;

                            ushort[] finalBoneIndices = vertex.GetValue<ushort[]>("BoneIndices");
                            byte[] finalBoneWeights = vertex.GetValue<byte[]>("BoneWeights");
                            
                            // for some reason some rigid meshes have bone indices and weights
                            // so we just make them all 0
                            if (finalBoneIndices == null)
                            {
                                finalBoneIndices = new ushort[8];
                            }
                            if (finalBoneWeights == null)
                            {
                                finalBoneWeights = new byte[8];
                            }

                            int currentStride = 0;
                            foreach (GeometryDeclarationDesc.Element elem in meshSection.GeometryDeclDesc[0].Elements)
                            {
                                if (elem.Usage == VertexElementUsage.Unknown)
                                {
                                    continue;
                                }

                                if (elem.StreamIndex == i && currentStride < stream.VertexStride)
                                {
                                    switch (elem.Usage)
                                    {
                                        case VertexElementUsage.Pos:
                                            {
                                                boxMin = Vector3.Min(boxMin, new Vector3(position.X, position.Y, position.Z));
                                                boxMax = Vector3.Max(boxMax, new Vector3(position.X, position.Y, position.Z));

                                                if (elem.Format == VertexElementFormat.Float3 || elem.Format == VertexElementFormat.Float4)
                                                {
                                                    chunkWriter.Write(position.X);
                                                    chunkWriter.Write(position.Y);
                                                    chunkWriter.Write(position.Z);

                                                    if (elem.Format == VertexElementFormat.Float4)
                                                    {
                                                        chunkWriter.Write(1.0f);
                                                    }
                                                }
                                                else if (elem.Format == VertexElementFormat.Half3 || elem.Format == VertexElementFormat.Half4)
                                                {
                                                    chunkWriter.Write(HalfUtils.Pack(position.X));
                                                    chunkWriter.Write(HalfUtils.Pack(position.Y));
                                                    chunkWriter.Write(HalfUtils.Pack(position.Z));

                                                    if (elem.Format == VertexElementFormat.Half4)
                                                    {
                                                        chunkWriter.Write(HalfUtils.Pack(1.0f));
                                                    }
                                                }
                                            }
                                            break;

                                        case VertexElementUsage.BinormalSign:
                                            {
                                                if (elem.Format == VertexElementFormat.Half)
                                                {
                                                    chunkWriter.Write(HalfUtils.Pack((Vector3.Dot(binormal, Vector3.Cross(normal, tangent))) < 0.0f ? 1.0f : -1.0f));
                                                }
                                                else if (elem.Format == VertexElementFormat.Half4 || elem.Format == VertexElementFormat.Float4)
                                                {
                                                    if (elem.Format == VertexElementFormat.Half4)
                                                    {
                                                        chunkWriter.Write(HalfUtils.Pack(tangent.X));
                                                        chunkWriter.Write(HalfUtils.Pack(tangent.Y));
                                                        chunkWriter.Write(HalfUtils.Pack(tangent.Z));
                                                        chunkWriter.Write(HalfUtils.Pack((Vector3.Dot(binormal, Vector3.Cross(normal, tangent))) < 0.0f ? 1.0f : -1.0f));
                                                    }
                                                    else
                                                    {
                                                        chunkWriter.Write(tangent.X);
                                                        chunkWriter.Write(tangent.Y);
                                                        chunkWriter.Write(tangent.Z);
                                                        chunkWriter.Write((Vector3.Dot(binormal, Vector3.Cross(normal, tangent))) < 0.0f ? 1.0f : -1.0f);
                                                    }
                                                }
                                                else
                                                {
                                                    chunkWriter.Write((Vector3.Dot(binormal, Vector3.Cross(normal, tangent))) < 0.0f ? 1.0f : -1.0f);
                                                }
                                            }
                                            break;

                                        case VertexElementUsage.BoneIndices:
                                            {
                                                if (elem.Format == VertexElementFormat.UShort4)
                                                {
                                                    chunkWriter.Write(finalBoneIndices[4]);
                                                    chunkWriter.Write(finalBoneIndices[5]);
                                                    chunkWriter.Write(finalBoneIndices[6]);
                                                    chunkWriter.Write(finalBoneIndices[7]);
                                                }
                                                else
                                                {
                                                    chunkWriter.Write((byte)finalBoneIndices[4]);
                                                    chunkWriter.Write((byte)finalBoneIndices[5]);
                                                    chunkWriter.Write((byte)finalBoneIndices[6]);
                                                    chunkWriter.Write((byte)finalBoneIndices[7]);
                                                }
                                            }
                                            break;

                                        case VertexElementUsage.BoneWeights:
                                            {
                                                chunkWriter.Write(finalBoneWeights[4]);
                                                chunkWriter.Write(finalBoneWeights[5]);
                                                chunkWriter.Write(finalBoneWeights[6]);
                                                chunkWriter.Write(finalBoneWeights[7]);
                                            }
                                            break;

                                        case VertexElementUsage.BoneIndices2:
                                            {
                                                if (elem.Format == VertexElementFormat.UShort4)
                                                {
                                                    chunkWriter.Write(finalBoneIndices[0]);
                                                    chunkWriter.Write(finalBoneIndices[1]);
                                                    chunkWriter.Write(finalBoneIndices[2]);
                                                    chunkWriter.Write(finalBoneIndices[3]);
                                                }
                                                else
                                                {
                                                    chunkWriter.Write((byte)finalBoneIndices[0]);
                                                    chunkWriter.Write((byte)finalBoneIndices[1]);
                                                    chunkWriter.Write((byte)finalBoneIndices[2]);
                                                    chunkWriter.Write((byte)finalBoneIndices[3]);
                                                }
                                            }
                                            break;

                                        case VertexElementUsage.BoneWeights2:
                                            {
                                                chunkWriter.Write(finalBoneWeights[0]);
                                                chunkWriter.Write(finalBoneWeights[1]);
                                                chunkWriter.Write(finalBoneWeights[2]);
                                                chunkWriter.Write(finalBoneWeights[3]);
                                            }
                                            break;

                                        case VertexElementUsage.Binormal:
                                            {
                                                chunkWriter.Write(HalfUtils.Pack(binormal.X));
                                                chunkWriter.Write(HalfUtils.Pack(binormal.Y));
                                                chunkWriter.Write(HalfUtils.Pack(binormal.Z));
                                                chunkWriter.Write(HalfUtils.Pack(1.0f));
                                            }
                                            break;

                                        case VertexElementUsage.Normal:
                                            {
                                                chunkWriter.Write(HalfUtils.Pack(normal.X));
                                                chunkWriter.Write(HalfUtils.Pack(normal.Y));
                                                chunkWriter.Write(HalfUtils.Pack(normal.Z));
                                                chunkWriter.Write(HalfUtils.Pack(1.0f));
                                            }
                                            break;

                                        case VertexElementUsage.Tangent:
                                            {
                                                chunkWriter.Write(HalfUtils.Pack(tangent.X));
                                                chunkWriter.Write(HalfUtils.Pack(tangent.Y));
                                                chunkWriter.Write(HalfUtils.Pack(tangent.Z));
                                                chunkWriter.Write(HalfUtils.Pack(1.0f));
                                            }
                                            break;

                                        case VertexElementUsage.TangentSpace:
                                            {
                                                if (elem.Format == VertexElementFormat.UInt)
                                                {
                                                    // tangent space packed as a quaternion in a uint
                                                    uint ts = TangentSpaceCompression.PackQuaternion(tangent, binormal, normal);

                                                    chunkWriter.Write(ts);
                                                }
                                                else
                                                {
                                                    // axis angle normals (packed as either UByte4N or UShort4N)
                                                    Vector4 axisAngle = TangentSpaceCompression.PackAxisAngle(tangent, binormal, normal);

                                                    // convert to vertex element format
                                                    if (elem.Format == VertexElementFormat.UByte4N)
                                                    {
                                                        axisAngle[0] = MathUtil.Clamp(axisAngle[0], 0f, 1f);
                                                        axisAngle[1] = MathUtil.Clamp(axisAngle[1], 0f, 1f);
                                                        axisAngle[2] = MathUtil.Clamp(axisAngle[2], 0f, 1f);
                                                        axisAngle[3] = MathUtil.Clamp(axisAngle[3], 0f, 1f);

                                                        int iX = (int)(axisAngle.X * 255f + 0.5f);
                                                        int iY = (int)(axisAngle.Y * 255f + 0.5f);
                                                        int iZ = (int)(axisAngle.Z * 255f + 0.5f);
                                                        int iW = (int)(axisAngle.W * 255f + 0.5f);
                                                        chunkWriter.Write((iX & 0xFF) | ((iY & 0xFF) << 8) | ((iZ & 0xFF) << 16) | ((iW & 0xFF) << 24));
                                                    }
                                                    else if (elem.Format == VertexElementFormat.UShort4N)
                                                    {
                                                        chunkWriter.Write((ushort)Math.Round(MathUtil.Clamp(axisAngle.X * 65535f, 0f, 65535f)));
                                                        chunkWriter.Write((ushort)Math.Round(MathUtil.Clamp(axisAngle.Y * 65535f, 0f, 65535f)));
                                                        chunkWriter.Write((ushort)Math.Round(MathUtil.Clamp(axisAngle.Z * 65535f, 0f, 65535f)));
                                                        chunkWriter.Write((ushort)Math.Round(MathUtil.Clamp(axisAngle.W * 65535f, 0f, 65535f)));
                                                    }
                                                }
                                            }
                                            break;

                                        case VertexElementUsage.RadiosityTexCoord:
                                            {
                                                chunkWriter.Write(HalfUtils.Pack(0.0f));
                                                chunkWriter.Write(HalfUtils.Pack(0.0f));
                                            }
                                            break;

                                        case VertexElementUsage.Color0:
                                            {
                                                if (vertex.HasValue("Color0"))
                                                {
                                                    ColorBGRA color = vertex.GetValue<ColorBGRA>("Color0");
                                                    chunkWriter.Write(color.R);
                                                    chunkWriter.Write(color.G);
                                                    chunkWriter.Write(color.B);
                                                    chunkWriter.Write(color.A);
                                                }
                                                else
                                                {
                                                    chunkWriter.Write(0);
                                                }
                                            }
                                            break;

                                        case VertexElementUsage.Color1:
                                            {
                                                if (vertex.HasValue("Color1"))
                                                {
                                                    ColorBGRA color = vertex.GetValue<ColorBGRA>("Color0");
                                                    chunkWriter.Write(color.R);
                                                    chunkWriter.Write(color.G);
                                                    chunkWriter.Write(color.B);
                                                    chunkWriter.Write(color.A);
                                                }
                                                else
                                                {
                                                    chunkWriter.Write(0);
                                                }
                                            }
                                            break;

                                        case VertexElementUsage.MaskUv:
                                            {
                                                if (vertex.HasValue("MaskUv"))
                                                {
                                                    Vector2 uv = vertex.GetValue<Vector2>("MaskUv");
                                                    chunkWriter.Write((short)((uv.X * 2 - 1) * short.MaxValue));
                                                    chunkWriter.Write((short)((uv.Y * 2 - 1) * short.MaxValue));
                                                }
                                                else
                                                {
                                                    chunkWriter.Write((ushort)0);
                                                    chunkWriter.Write((ushort)0);
                                                }
                                            }
                                            break;

                                        case VertexElementUsage.Delta:
                                            {
                                                if (vertex.HasValue("Delta"))
                                                {
                                                    ColorBGRA color = vertex.GetValue<ColorBGRA>("Delta");
                                                    chunkWriter.Write(HalfUtils.Pack(color.R * 255.0f));
                                                    chunkWriter.Write(HalfUtils.Pack(color.G * 255.0f));
                                                    chunkWriter.Write(HalfUtils.Pack(color.B * 255.0f));
                                                    chunkWriter.Write(HalfUtils.Pack(color.A * 255.0f));
                                                }
                                                else
                                                {
                                                    chunkWriter.Write(HalfUtils.Pack(0));
                                                    chunkWriter.Write(HalfUtils.Pack(0));
                                                    chunkWriter.Write(HalfUtils.Pack(0));
                                                    chunkWriter.Write(HalfUtils.Pack(0));
                                                }
                                            }
                                            break;

                                        case VertexElementUsage.BlendWeights:
                                            {
                                                if (vertex.HasValue("BlendWeights"))
                                                {
                                                    float x = vertex.GetValue<float>("BlendWeights");
                                                    chunkWriter.Write(x);
                                                }
                                                else
                                                {
                                                    chunkWriter.Write(0.0f);
                                                }
                                            }
                                            break;

                                        case VertexElementUsage.RegionIds:
                                            {
                                                if (vertex.HasValue("RegionIds"))
                                                {
                                                    int x = vertex.GetValue<int>("RegionIds");
                                                    chunkWriter.Write(x);
                                                }
                                                else
                                                {
                                                    chunkWriter.Write(0);
                                                }
                                            }
                                            break;

                                        case VertexElementUsage.SubMaterialIndex:
                                            {
                                                if (vertex.HasValue("SubMaterialIndex"))
                                                {
                                                    ColorBGRA subMaterialIndex = vertex.GetValue<ColorBGRA>("SubMaterialIndex");
                                                    chunkWriter.Write(subMaterialIndex.R);
                                                    chunkWriter.Write(subMaterialIndex.G);
                                                    chunkWriter.Write(subMaterialIndex.B);
                                                    chunkWriter.Write(subMaterialIndex.A);
                                                }
                                                else
                                                {
                                                    chunkWriter.Write(0);
                                                }
                                            }
                                            break;

                                        case VertexElementUsage.Unknown:
                                            break;

                                        default:
                                            {
                                                if (elem.Usage >= VertexElementUsage.TexCoord0 && elem.Usage <= VertexElementUsage.TexCoord7)
                                                {
                                                    string channelName = "TexCoord" + (int)(elem.Usage - VertexElementUsage.TexCoord0);
                                                    if (vertex.HasValue(channelName))
                                                    {
                                                        Vector2 uv = vertex.GetValue<Vector2>(channelName);
                                                        if (elem.Format == VertexElementFormat.Float2)
                                                        {
                                                            chunkWriter.Write(uv.X);
                                                            chunkWriter.Write(1.0f - uv.Y);
                                                        }
                                                        else
                                                        {
                                                            chunkWriter.Write(HalfUtils.Pack(uv.X));
                                                            chunkWriter.Write(HalfUtils.Pack(1.0f - uv.Y));
                                                        }
                                                    }
                                                    else
                                                    {
                                                        if (elem.Format == VertexElementFormat.Float2)
                                                        {
                                                            chunkWriter.Write((float)0);
                                                            chunkWriter.Write((float)0);
                                                        }
                                                        else
                                                        {
                                                            chunkWriter.Write((ushort)0);
                                                            chunkWriter.Write((ushort)0);
                                                        }
                                                    }
                                                }
                                                else
                                                {
                                                    throw new FBXImportUnimplementDataTypeException(elem.Usage);
                                                }
                                            }
                                            break;
                                    }

                                    currentStride += elem.Size;
                                }
                            }

                            // rivals pads the vertex stride
                            if (currentStride != stream.VertexStride)
                            {
                                chunkWriter.Position += stream.VertexStride - currentStride;
                            }
                        }

                        streamEnd[i] = chunkWriter.Position;
                    }

                    meshSection.VertexCount += (uint)vertices.Count;
                }

                byte[] nodeBytes = nodeVertices.GetBuffer();
                for (int i = 0; i < streamCount; i++)
                {
                    if (streamEnd[i] <= streamStart[i])
                    {
                        continue;
                    }

                    if (streamData[i] == null)
                    {
                        streamData[i] = new MemoryStream();
                    }

                    // padding after the stream's last vertex was never written, so it's zeros
                    long written = Math.Min(streamEnd[i], nodeVertices.Length);
                    streamData[i].Write(nodeBytes, (int)streamStart[i], (int)(written - streamStart[i]));
                    streamData[i].SetLength(streamData[i].Length + (streamEnd[i] - written));
                    streamData[i].Position = streamData[i].Length;
                    lastStreamPadMissing = streamEnd[i] - written;
                }
                nodeVertices.Dispose();

                // write indices
                int numIndices = 0;
                for (int i = 0; i < indices.Count; i++)
                {
                    indicesBuffer.Add((uint)(indexOffset + indexToIndexMap[indices[i]]));
                    numIndices++;
                }

                meshSection.PrimitiveCount += (uint)(numIndices / 3);

                startIndex += (uint)numIndices;
                indexOffset += (uint)vertices.Count;
            }

            int lastStream = Array.FindLastIndex(streamData, d => d != null);
            verticesBuffer.Position = verticesBuffer.Length;
            for (int i = 0; i <= lastStream; i++)
            {
                if (streamData[i] == null)
                {
                    continue;
                }

                // as before, the section ends at the last vertex's data, without its padding
                long length = (i == lastStream) ? streamData[i].Length - lastStreamPadMissing : streamData[i].Length;
                verticesBuffer.Write(streamData[i].GetBuffer(), 0, (int)length);
                streamData[i].Dispose();
            }

            // [DAV fix] the section kept the box of the game's own mesh, which no longer fits an edited one
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) && boxMin.X <= boxMax.X)
            {
                meshSection.BoundingBox = ToBox(boxMin, boxMax);
            }
        }

        private static AxisAlignedBox ToBox(Vector3 min, Vector3 max)
        {
            return new AxisAlignedBox
            {
                min = new Vec3 { x = min.X, y = min.Y, z = min.Z },
                max = new Vec3 { x = max.X, y = max.Y, z = max.Z }
            };
        }
    }
}
