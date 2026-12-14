using Frosty.Core;
using Frosty.Core.Screens;
using Frosty.Core.Viewport;
using Frosty.Core.Windows;
using FrostySdk;
using FrostySdk.IO;
using MeshSetPlugin.Fbx;
using MeshSetPlugin.Resources;
using SharpDX;
using SharpDX.Direct3D11;
using Buffer = SharpDX.Direct3D11.Buffer;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Linq;

namespace MeshSetPlugin
{
    public class FBXExporter
    {
        private int m_totalExportCount = 0;
        private int m_currentProgress = 0;
        private int m_boneCount;
        private FbxGeometryConverter m_geomConverter;
        private bool m_flattenHierarchy = true;
        private bool m_exportSingleLod = false;
        private bool m_exportNonRenderable = false;
        // [DAI fix] null for batch export, which has its own progress
        private FrostyTaskWindow m_task;

        // experiment: chunks read before the FBX lock, and phase timing for batch export
        public Dictionary<Guid, byte[]> PreloadedChunks { get; set; }
        public System.Diagnostics.Stopwatch Timing { get; set; }
        public dynamic PreloadedSkeleton { get; set; }
        private Dictionary<MeshSetSection, SectionData> m_prepared;

        // experiment: one FBX manager kept between batch export meshes. Only touched inside the FBX lock.
        private const int SharedManagerMeshes = 256;
        private static FbxManager s_sharedManager;
        private static FbxIOSettings s_sharedSettings;
        private static int s_sharedUses;

        // experiment: with the manager kept, a scene and its skeleton are kept too, one per skeleton.
        // Only the mesh's own objects are made and destroyed per mesh. Destroying the manager destroys the scenes.
        private class KeptScene
        {
            public FbxScene Scene;
            public List<FbxNode> BoneNodes;
            public int BoneCount;
        }
        private static readonly Dictionary<string, KeptScene> s_keptScenes = new Dictionary<string, KeptScene>();
        private List<FbxObject> m_meshObjects;

        public static void ReleaseShared()
        {
            FbxManager manager = s_sharedManager;
            s_sharedManager = null;
            s_sharedSettings = null;
            s_sharedUses = 0;
            s_keptScenes.Clear();
            manager?.Dispose();
        }

        public FBXExporter(FrostyTaskWindow inTask)
        {
            m_task = inTask;
        }

        /// <summary>
        /// Exports the specified mesh to a FBX file
        /// </summary>
        public void ExportFBX(dynamic meshAsset, string filename, string fbxVersion, string units, bool inFlattenHierarchy, bool inExportSingleLod, bool inExportNonRenderable, string skeleton, string fileType, params MeshSet[] meshSets)
        {
            m_flattenHierarchy = inFlattenHierarchy;
            m_exportSingleLod = inExportSingleLod;
            m_exportNonRenderable = inExportNonRenderable;
            System.Diagnostics.Stopwatch cleanupPart = null;
            bool reuse = Timing != null && BatchExportTiming.ReuseManager;
            FbxManager manager = null;
            FbxScene scene = null;
            bool finished = false;
            KeptScene kept = null;
            m_meshObjects = null;
            try
            {
                FbxIOSettings settings;
                if (reuse && s_sharedManager != null && s_sharedUses < SharedManagerMeshes)
                {
                    manager = s_sharedManager;
                    settings = s_sharedSettings;
                    s_sharedUses++;
                }
                else
                {
                    if (reuse)
                    {
                        ReleaseShared();
                    }
                    manager = new FbxManager();
                    settings = new FbxIOSettings(manager, FbxIOSettings.IOSROOT);
                    if (Timing != null) BatchExportTiming.CountManager();
                    if (reuse)
                    {
                        s_sharedManager = manager;
                        s_sharedSettings = settings;
                        s_sharedUses = 1;
                    }
                }

                {
                    settings.SetBoolProp(FbxIOSettings.EXP_FBX_MATERIAL, false);
                    settings.SetBoolProp(FbxIOSettings.EXP_FBX_TEXTURE, false);
                    settings.SetBoolProp(FbxIOSettings.EXP_FBX_GLOBAL_SETTINGS, true);
                    settings.SetBoolProp(FbxIOSettings.EXP_FBX_SHAPE, true);
                    if (Timing != null)
                    {
                        const string arrays = FbxIOSettings.EXP_FBX + "|Compress_Arrays", level = FbxIOSettings.EXP_FBX + "|Compress_Level", deterministic = FbxIOSettings.EXP_FBX + "|DeterministicFbx";
                        string before = $"library: arrays {settings.GetIntProp(arrays, -99)}, level {settings.GetIntProp(level, -99)}, deterministic {settings.GetIntProp(deterministic, -99)}";
                        int wanted = BatchExportTiming.FbxCompressLevel;
                        if (wanted == 0)
                        {
                            settings.SetBoolProp(arrays, false);
                        }
                        else if (wanted > 0)
                        {
                            settings.SetBoolProp(arrays, true);
                            settings.SetIntProp(level, wanted);
                        }
                        settings.SetBoolProp(deterministic, true);
                        FbxLayerElementArray.BufferAdds = BatchExportTiming.BulkArrays;
                        if (BatchExportTiming.FbxSettingsSeen == null)
                            BatchExportTiming.FbxSettingsSeen = before + $"; used: arrays {settings.GetIntProp(arrays, -99)}, level {settings.GetIntProp(level, -99)}, deterministic {settings.GetIntProp(deterministic, -99)}, bulk arrays {(BatchExportTiming.BulkArrays ? "on" : "off")}, decode first {(BatchExportTiming.DecodeFirst ? "on" : "off")}, bulk skin weights {(BatchExportTiming.BulkArrays ? "on" : "off")}";
                    }
                    manager.SetIOSettings(settings);

                    // a composite mesh's skeleton is its own, so its scene isn't kept
                    bool withSkeleton = meshSets[0].Lods[0].Type == MeshType.MeshType_Skinned && skeleton != "";
                    string keptKey = null;
                    if (reuse && BatchExportTiming.KeepScenes && ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition)
                        && meshSets[0].Lods[0].Type != MeshType.MeshType_Composite && meshSets[0].Type != MeshType.MeshType_Composite)
                    {
                        keptKey = units + "|" + (withSkeleton ? skeleton : "");
                        s_keptScenes.TryGetValue(keptKey, out kept);
                        m_meshObjects = new List<FbxObject>();
                    }

                    List<FbxNode> boneNodes = new List<FbxNode>();
                    if (kept != null)
                    {
                        scene = kept.Scene;
                        boneNodes = kept.BoneNodes;
                        m_boneCount = kept.BoneCount;
                        m_geomConverter = new FbxGeometryConverter(manager);
                        BatchExportTiming.CountKeptScene();
                    }
                    else
                    {
                    scene = new FbxScene(manager, "");
                    FbxDocumentInfo sceneInfo = new FbxDocumentInfo(manager, "SceneInfo")
                    {
                        Title = "Frosty FBX Exporter",
                        Subject = "Export FBX meshes from Frosty Editor",
                        OriginalApplicationVendor = "Frosty Editor",
                        OriginalApplicationName = "Frosty Editor",
                        OriginalApplicationVersion = Assembly.GetEntryAssembly().GetName().Version.ToString(),
                        LastSavedApplicationVendor = "Frosty Editor",
                        LastSavedApplicationName = "Frosty Editor",
                        LastSavedApplicationVersion = Assembly.GetEntryAssembly().GetName().Version.ToString()
                    };
                    scene.SceneInfo = sceneInfo;

                    m_geomConverter = new FbxGeometryConverter(manager);

                    switch (units)
                    {
                        case "Millimeters": scene.GlobalSettings.SetSystemUnit(FbxSystemUnit.Millimeters); break;
                        case "Centimeters": scene.GlobalSettings.SetSystemUnit(FbxSystemUnit.Centimeters); break;
                        case "Meters": scene.GlobalSettings.SetSystemUnit(FbxSystemUnit.Meters); break;
                        case "Kilometers": scene.GlobalSettings.SetSystemUnit(FbxSystemUnit.Kilometers); break;
                    }
                    }

                    if (Timing != null) BatchExportTiming.Add(BatchExportTiming.Setup, Timing);

                    m_totalExportCount++;
                    foreach (MeshSet meshSet in meshSets)
                    {
                        foreach (MeshSetLod lod in meshSet.Lods)
                        {
                            foreach (MeshSetSection section in lod.Sections)
                            {
                                m_totalExportCount += (section.Name != "") ? 1 : 0;
                            }
                        }
                    }

                    // only use the primary mesh asset to export skeleton
                    if (kept != null)
                    {
                        // the kept scene already has this skeleton
                    }
                    else if (withSkeleton)
                    {
                        // skinned mesh requires external skeleton
                        m_task?.Update("Writing skeleton");
                        FbxNode rootNode = FBXCreateSkeleton(scene, meshAsset, skeleton, ref boneNodes);
                        scene.RootNode.AddChild(rootNode);
                    }
                    else if (meshSets[0].Lods[0].Type == MeshType.MeshType_Composite)
                    {
                        // composite skeleton has parts defined in mesh
                        m_task?.Update("Writing composite skeleton");
                        FbxNode rootNode = FBXCreateCompositeSkeleton(scene, meshSets[0].Lods[0].PartTransforms, ref boneNodes);
                        scene.RootNode.AddChild(rootNode);
                    }

                    if (keptKey != null && kept == null)
                    {
                        kept = new KeptScene { Scene = scene, BoneNodes = boneNodes, BoneCount = m_boneCount };
                        s_keptScenes[keptKey] = kept;
                    }

                    m_currentProgress++;
                    foreach (MeshSet meshSet in meshSets)
                    {
                        foreach (MeshSetLod lod in meshSet.Lods)
                        {
                            m_task?.Update("Writing " + lod.ShortName);
                            FBXCreateMesh(scene, lod, boneNodes);
                            if (m_exportSingleLod)
                            {
                                break;
                            }
                        }
                    }

                    // move composite parts
                    if (meshSets[0].Type == MeshType.MeshType_Composite)
                    {
                        MeshSetLod lod = meshSets[0].Lods[0];
                        for (int i = 0; i < lod.PartTransforms.Count; i++)
                        {
                            LinearTransform lt = lod.PartTransforms[i];
                            FbxNode node = boneNodes[i];

                            Matrix boneMatrix = SharpDXUtils.FromLinearTransform(lt);

                            Vector3 scale = boneMatrix.ScaleVector;
                            Vector3 translation = boneMatrix.TranslationVector;
                            Vector3 euler = SharpDXUtils.ExtractEulerAngles(boneMatrix);

                            node.LclTranslation = new Vector3(translation.X, translation.Y, translation.Z);
                            node.LclRotation = new Vector3(euler.X, euler.Y, euler.Z);
                        }
                    }

                    FbxLayerElementArray.FlushAll();
                    if (Timing != null) BatchExportTiming.Add(BatchExportTiming.Build, Timing);

                    System.Diagnostics.Stopwatch writePart = Timing != null ? System.Diagnostics.Stopwatch.StartNew() : null;
                    using (FbxExporter exporter = new FbxExporter(manager, ""))
                    {
                        exporter.SetFileExportVersion("FBX" + fbxVersion + "00");

                        int count = manager.IOPluginRegistry.WriterFormatCount;
                        for (int i = 0; i < count; i++)
                        {
                            //if (Manager.IOPluginRegistry.WriterIsFBX(i))
                            {
                                string desc = manager.IOPluginRegistry.GetWriterFormatDescription(i);
                                if (desc.Contains(fileType))
                                {
                                    if (exporter.Initialize(filename, i, settings))
                                    {
                                        if (writePart != null) BatchExportTiming.AddPart(BatchExportTiming.WriteOpen, writePart);
                                        exporter.Export(scene);
                                        if (writePart != null) BatchExportTiming.AddPart(BatchExportTiming.WriteExport, writePart);
                                    }

                                    break;
                                }
                            }
                        }
                    }

                    if (writePart != null) BatchExportTiming.AddPart(BatchExportTiming.WriteClose, writePart);
                    m_geomConverter.Dispose();
                    cleanupPart = writePart;
                    finished = true;
                }
            }
            finally
            {
                if (reuse && finished && kept != null)
                {
                    // the scene and its skeleton stay; the mesh's own objects go, newest first, one by one
                    // (a recursive destroy of a cluster would take the bone it links to with it)
                    for (int i = m_meshObjects.Count - 1; i >= 0; i--)
                    {
                        m_meshObjects[i].Destroy(false);
                    }
                }
                else if (reuse && finished)
                {
                    // the manager stays for the next mesh; the scene and what it owns go
                    scene.Destroy(true);
                }
                else if (manager != null)
                {
                    if (reuse)
                    {
                        s_sharedManager = null;
                        s_sharedSettings = null;
                        s_sharedUses = 0;
                        s_keptScenes.Clear();
                    }
                    manager.Dispose();
                }
                m_meshObjects = null;
                m_prepared = null;
                if (Timing != null) FbxLayerElementArray.ResetBuffering();
            }
            // the block above destroyed the FBX manager, or just the scene when the manager is kept
            if (cleanupPart != null) BatchExportTiming.AddPart(BatchExportTiming.WriteCleanup, cleanupPart);
            if (Timing != null) BatchExportTiming.Add(BatchExportTiming.Write, Timing);
        }

#if FROSTY_DEVELOPER
        public void ExportFacePoseFBX(string inname, string filename, string skeleton, string fbxVersion, string fileType)
        {
            using (FbxManager manager = new FbxManager())
            {
                FbxIOSettings settings = new FbxIOSettings(manager, FbxIOSettings.IOSROOT);
                settings.SetBoolProp(FbxIOSettings.EXP_FBX_MATERIAL, false);
                settings.SetBoolProp(FbxIOSettings.EXP_FBX_TEXTURE, false);
                settings.SetBoolProp(FbxIOSettings.EXP_FBX_GLOBAL_SETTINGS, true);
                settings.SetBoolProp(FbxIOSettings.EXP_FBX_SHAPE, true);
                manager.SetIOSettings(settings);

                FbxScene scene = new FbxScene(manager, "");
                FbxDocumentInfo sceneInfo = new FbxDocumentInfo(manager, "SceneInfo")
                {
                    Title = "Frosty FBX Exporter",
                    Subject = "Export FBX meshes from Frosty Editor",
                    OriginalApplicationVendor = "Frosty Editor",
                    OriginalApplicationName = "Frosty Editor",
                    OriginalApplicationVersion = Assembly.GetEntryAssembly().GetName().Version.ToString(),
                    LastSavedApplicationVendor = "Frosty Editor",
                    LastSavedApplicationName = "Frosty Editor",
                    LastSavedApplicationVersion = Assembly.GetEntryAssembly().GetName().Version.ToString()
                };
                scene.SceneInfo = sceneInfo;

                scene.GlobalSettings.SetSystemUnit(FbxSystemUnit.Centimeters);

                List<FbxNode> boneNodes = new List<FbxNode>();
                FbxNode rootNode = FBXCreateSkeleton(scene, null, skeleton, ref boneNodes);
                scene.RootNode.AddChild(rootNode);

                foreach (FbxNode node in boneNodes)
                {
                    if (node.Name.Contains("FacialRoot"))
                    {
                        continue;
                    }

                    using (NativeReader poseReader = new NativeReader(new FileStream(inname, FileMode.Open, FileAccess.Read)))
                    {
                        while (poseReader.Position < poseReader.Length)
                        {
                            string str = poseReader.ReadNullTerminatedString();
                            uint type = poseReader.ReadUInt();

                            Quaternion q = new Quaternion();
                            Vector3 v = new Vector3();
                            Vector3 s = new Vector3();

                            if (type == 0xE)
                            {
                                q.X = poseReader.ReadFloat();
                                q.Y = poseReader.ReadFloat();
                                q.Z = poseReader.ReadFloat();
                                q.W = poseReader.ReadFloat();
                            }
                            else if (type == 0x7a2e5497)
                            {
                                v.X = poseReader.ReadFloat();
                                v.Y = poseReader.ReadFloat();
                                v.Z = poseReader.ReadFloat();
                            }
                            else
                            {
                                s.X = poseReader.ReadFloat();
                                s.Y = poseReader.ReadFloat();
                                s.Z = poseReader.ReadFloat();
                            }

                            if (str.ToLower() == node.Name.ToLower())
                            {
                                if (type == 0x7a2e5497)
                                {
                                    node.LclTranslation = v;
                                }
                                else if (type == 0xE)
                                {
                                    Vector3 euler = SharpDXUtils.ExtractEulerAngles(Matrix.RotationQuaternion(q));
                                    node.LclRotation = euler;
                                }
                                else
                                {
                                    node.LclScaling = s;
                                }
                            }
                        }
                    }
                }

                using (FbxExporter exporter = new FbxExporter(manager, ""))
                {
                    exporter.SetFileExportVersion("FBX" + fbxVersion + "00");

                    int count = manager.IOPluginRegistry.WriterFormatCount;
                    for (int i = 0; i < count; i++)
                    {
                        //if (Manager.IOPluginRegistry.WriterIsFBX(i))
                        {
                            string desc = manager.IOPluginRegistry.GetWriterFormatDescription(i);
                            if (desc.Contains(fileType))
                            {
                                if (exporter.Initialize(filename, i, settings))
                                {
                                    exporter.Export(scene);
                                }

                                break;
                            }
                        }
                    }
                }
            }
        }
#endif

        /// <summary>
        /// Creates a skeleton from a list of composite part transforms
        /// </summary>
        private FbxNode FBXCreateCompositeSkeleton(FbxScene scene, List<LinearTransform> partTransforms, ref List<FbxNode> boneNodes)
        {
            System.Diagnostics.Stopwatch part = Timing != null ? System.Diagnostics.Stopwatch.StartNew() : null;
            int partCount = 0;

            // root part (not used in skinning)
            FbxSkeleton skeletonAttribute = new FbxSkeleton(scene, "ROOT");
            skeletonAttribute.SetSkeletonType(FbxSkeleton.EType.eRoot);
            skeletonAttribute.Size = 1.0;

            FbxNode rootNode = new FbxNode(scene, "ROOT");
            rootNode.SetNodeAttribute(skeletonAttribute);

            Matrix boneMatrix = Matrix.Identity;

            Vector3 scale = boneMatrix.ScaleVector;
            Vector3 translation = boneMatrix.TranslationVector;
            Vector3 euler = SharpDXUtils.ExtractEulerAngles(boneMatrix);

            rootNode.LclTranslation = new Vector3(translation.X, translation.Y, translation.Z);
            rootNode.LclRotation = new Vector3(euler.X, euler.Y, euler.Z);

            foreach (LinearTransform lt in partTransforms)
            {
                string name = "PART_" + partCount;

                skeletonAttribute = new FbxSkeleton(scene, name);
                skeletonAttribute.SetSkeletonType(FbxSkeleton.EType.eLimbNode);
                skeletonAttribute.Size = 1.0;

                FbxNode boneNode = new FbxNode(scene, name);
                boneNode.SetNodeAttribute(skeletonAttribute);

                // parts are skinned to identity then moved
                boneMatrix = Matrix.Identity;

                scale = boneMatrix.ScaleVector;
                translation = boneMatrix.TranslationVector;
                euler = SharpDXUtils.ExtractEulerAngles(boneMatrix);

                boneNode.LclTranslation = new Vector3(translation.X, translation.Y, translation.Z);
                boneNode.LclRotation = new Vector3(euler.X, euler.Y, euler.Z);

                boneNodes.Add(boneNode);
                rootNode.AddChild(boneNode);

                partCount++;
            }

            if (part != null) BatchExportTiming.AddPart(BatchExportTiming.BoneNodes, part);
            return rootNode;
        }

        /// <summary>
        /// Creates a skeleton from a mesh and skeleton resource
        /// </summary>
        private FbxNode FBXCreateSkeleton(FbxScene scene, dynamic meshAsset, string skeleton, ref List<FbxNode> boneNodes)
        {
            if (Timing != null) BatchExportTiming.Add(BatchExportTiming.Build, Timing);
            dynamic skeletonAsset = PreloadedSkeleton ?? App.AssetManager.GetEbx(App.AssetManager.GetEbxEntry(skeleton)).RootObject;
            if (Timing != null) BatchExportTiming.Add(BatchExportTiming.Skeleton, Timing);
            System.Diagnostics.Stopwatch part = Timing != null ? System.Diagnostics.Stopwatch.StartNew() : null;
            m_boneCount = skeletonAsset.BoneNames.Count;

            for (int boneIdx = 0; boneIdx < m_boneCount; boneIdx++)
            {
                dynamic pose = skeletonAsset.LocalPose;
                Matrix boneMatrix = new Matrix(
                    pose[boneIdx].right.x, pose[boneIdx].right.y, pose[boneIdx].right.z, 0.0f,
                    pose[boneIdx].up.x, pose[boneIdx].up.y, pose[boneIdx].up.z, 0.0f,
                    pose[boneIdx].forward.x, pose[boneIdx].forward.y, pose[boneIdx].forward.z, 0.0f,
                    pose[boneIdx].trans.x, pose[boneIdx].trans.y, pose[boneIdx].trans.z, 1.0f
                    );

                Vector3 scale = boneMatrix.ScaleVector;
                Vector3 translation = boneMatrix.TranslationVector;
                Vector3 euler = SharpDXUtils.ExtractEulerAngles(boneMatrix);

                FbxSkeleton skeletonAttribute = new FbxSkeleton(scene, skeletonAsset.BoneNames[boneIdx]);
                skeletonAttribute.SetSkeletonType((boneIdx == 0) ? FbxSkeleton.EType.eRoot : FbxSkeleton.EType.eLimbNode);
                skeletonAttribute.Size = 1.0;

                FbxNode boneNode = new FbxNode(scene, skeletonAsset.BoneNames[boneIdx]);
                boneNode.SetNodeAttribute(skeletonAttribute);

                boneNode.LclTranslation = new Vector3(translation.X, translation.Y, translation.Z);
                boneNode.LclRotation = new Vector3(euler.X, euler.Y, euler.Z);


                if (boneIdx != 0)
                {
                    int parentIdx = skeletonAsset.Hierarchy[boneIdx];
                    boneNodes[parentIdx].AddChild(boneNode);
                }

                boneNodes.Add(boneNode);
            }

            if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.Battlefield5,
                ProfileVersion.PlantsVsZombiesBattleforNeighborville, ProfileVersion.StarWarsSquadrons,
                ProfileVersion.Madden22, ProfileVersion.Fifa22,
                ProfileVersion.Battlefield2042, ProfileVersion.Madden23,
                ProfileVersion.NeedForSpeedUnbound, ProfileVersion.DeadSpace, ProfileVersion.DragonAgeTheVeilguard) && meshAsset != null)
            {
                int procIndex = 0;
                dynamic skinnedProcAnim = meshAsset.SkinnedProceduralAnimation;

                foreach (dynamic bone in skinnedProcAnim.Bones)
                {
                    string boneName = "PROC_Bone" + (procIndex++).ToString();

                    FbxNode parentBone = boneNodes[bone.ParentIndex];
                    Matrix boneMatrix = new Matrix(
                        bone.Pose.right.x, bone.Pose.right.y, bone.Pose.right.z, 0.0f,
                        bone.Pose.up.x, bone.Pose.up.y, bone.Pose.up.z, 0.0f,
                        bone.Pose.forward.x, bone.Pose.forward.y, bone.Pose.forward.z, 0.0f,
                        bone.Pose.trans.x, bone.Pose.trans.y, bone.Pose.trans.z, 1.0f
                    );

                    Vector3 scale = boneMatrix.ScaleVector;
                    Vector3 translation = boneMatrix.TranslationVector;
                    Vector3 euler = SharpDXUtils.ExtractEulerAngles(boneMatrix);

                    FbxSkeleton skeletonAttribute = new FbxSkeleton(scene, boneName);
                    skeletonAttribute.SetSkeletonType(FbxSkeleton.EType.eLimbNode);
                    skeletonAttribute.Size = 1.0;

                    FbxNode procBoneNode = new FbxNode(scene, boneName);
                    procBoneNode.SetNodeAttribute(skeletonAttribute);

                    procBoneNode.LclTranslation = new Vector3(translation.X, translation.Y, translation.Z);
                    procBoneNode.LclRotation = new Vector3(euler.X, euler.Y, euler.Z);

                    parentBone.AddChild(procBoneNode);
                    boneNodes.Add(procBoneNode);
                }
            }

            if (part != null) BatchExportTiming.AddPart(BatchExportTiming.BoneNodes, part);
            return boneNodes[0];
        }

        private Stream OpenLodStream(MeshSetLod lod)
        {
            return (lod.ChunkId != Guid.Empty)
                ? (PreloadedChunks != null && PreloadedChunks.TryGetValue(lod.ChunkId, out byte[] preloaded)
                    ? new MemoryStream(preloaded)
                    : App.AssetManager.GetChunk(App.AssetManager.GetChunkEntry(lod.ChunkId)))
                : new MemoryStream(lod.InlineData);
        }

        // [DAI fix] batch export calls this before it takes the FBX lock: every section ExportFBX is going to
        // write gets decoded here, so the locked part is left with the FBX calls only
        public void Prepare(bool exportSingleLod, bool exportNonRenderable, bool withSkin, params MeshSet[] meshSets)
        {
            Dictionary<MeshSetSection, SectionData> prepared = new Dictionary<MeshSetSection, SectionData>(new SectionComparer());
            foreach (MeshSet meshSet in meshSets)
            {
                foreach (MeshSetLod lod in meshSet.Lods)
                {
                    int indexSize = (lod.IndexUnitSize / 8);
                    using (NativeReader reader = new NativeReader(OpenLodStream(lod)))
                    {
                        foreach (MeshSetSection section in lod.Sections)
                        {
                            if (!lod.IsSectionRenderable(section) && !exportNonRenderable)
                            {
                                continue;
                            }

                            SectionData data = DecodeSection(section, lod.VertexBufferSize, indexSize, reader);
                            if (withSkin && (lod.Type == MeshType.MeshType_Skinned || lod.Type == MeshType.MeshType_Composite))
                            {
                                DecodeSkin(section, lod.Type, reader, data);
                            }
                            prepared[section] = data;
                        }
                    }

                    if (exportSingleLod)
                    {
                        break;
                    }
                }
            }
            m_prepared = prepared;
        }

        private class SectionComparer : IEqualityComparer<MeshSetSection>
        {
            public bool Equals(MeshSetSection a, MeshSetSection b) => ReferenceEquals(a, b);
            public int GetHashCode(MeshSetSection section) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(section);
        }

        /// <summary>
        /// Creates the FBX mesh
        /// </summary>
        private void FBXCreateMesh(FbxScene scene, MeshSetLod lod, List<FbxNode> boneNodes)
        {
            int indexSize = (lod.IndexUnitSize / 8);

            FbxNode meshNode = (m_flattenHierarchy)
                ? scene.RootNode
                : new FbxNode(scene, lod.ShortName);
            if (!m_flattenHierarchy)
            {
                m_meshObjects?.Add(meshNode);
            }

            using (NativeReader reader = new NativeReader(OpenLodStream(lod)))
            {
                foreach (MeshSetSection section in lod.Sections)
                {
                    if (!lod.IsSectionRenderable(section) && !m_exportNonRenderable)
                    {
                        continue;
                    }

                    m_task?.Update(progress: (m_currentProgress++ / (double)m_totalExportCount) * 100.0);

                    // batch export decoded this section before it took the FBX lock; single export decodes it here
                    System.Diagnostics.Stopwatch part = Timing != null ? System.Diagnostics.Stopwatch.StartNew() : null;
                    SectionData data = null;
                    if (m_prepared == null || !m_prepared.TryGetValue(section, out data))
                    {
                        data = DecodeSection(section, lod.VertexBufferSize, indexSize, reader);
                    }
                    m_prepared?.Remove(section);

                    FbxNode actor = EmitSection(scene, section, data, part);
                    if (m_flattenHierarchy)
                    {
                        actor.Name = $"{section.Name}:lod.00{lod.ShortName.Last()}";
                    }

                    meshNode.AddChild(actor);

                    if ((lod.Type == MeshType.MeshType_Skinned || lod.Type == MeshType.MeshType_Composite) && boneNodes.Count > 0)
                    {
                        List<ushort> boneList = section.BoneList;
                        if (lod.Type == MeshType.MeshType_Composite)
                        {
                            if (lod.PartTransforms.Count != 0)
                            {
                                boneList = new List<ushort>();
                                for (ushort i = 0; i < lod.PartTransforms.Count; i++)
                                {
                                    boneList.Add(i);
                                }
                            }
                        }

                        // fifa doesnt appear to use the sub bone list in mesh sections (directly maps to indices)
                        if (ProfilesLibrary.IsLoaded(ProfileVersion.Fifa17, ProfileVersion.Fifa18,
                            ProfileVersion.Madden19, ProfileVersion.Fifa19,
                            ProfileVersion.Battlefield5, ProfileVersion.Fifa20))
                        {
                            boneList.Clear();
                            for (ushort i = 0; i < boneNodes.Count; i++)
                            {
                                boneList.Add(i);
                            }
                        }

                        part?.Restart();
                        if (data.BoneIndices == null)
                        {
                            DecodeSkin(section, lod.Type, reader, data);
                        }
                        FBXCreateSkin(scene, section, actor, boneNodes, boneList, data);
                        FBXCreateBindPose(scene, section, actor);
                        if (part != null) BatchExportTiming.AddPart(BatchExportTiming.BuildSkin, part);
                    }
                }
            }

            if (!m_flattenHierarchy)
            {
                scene.RootNode.AddChild(meshNode);
            }
        }

        // [DAI fix] reads a section's bone indices and weights, 8 per vertex. No FBX calls.
        private void DecodeSkin(MeshSetSection section, MeshType meshType, NativeReader reader, SectionData data)
        {
            ushort[] allIndices = new ushort[section.VertexCount * 8];
            float[] allWeights = new float[section.VertexCount * 8];
            for (int i = 0; i < section.VertexCount; i++)
            {
                ushort[] boneIndices = new ushort[8];
                float[] boneWeights = new float[8];

                int totalStride = 0;
                foreach (GeometryDeclarationDesc.Stream stream in section.GeometryDeclDesc[0].Streams)
                {
                    if (stream.VertexStride == 0)
                    {
                        continue;
                    }

                    int currentStride = 0;
                    foreach (GeometryDeclarationDesc.Element elem in section.GeometryDeclDesc[0].Elements)
                    {
                        if (currentStride >= totalStride && currentStride < (totalStride + stream.VertexStride))
                        {
                            if (elem.Usage == VertexElementUsage.BoneIndices || elem.Usage == VertexElementUsage.BoneIndices2 || elem.Usage == VertexElementUsage.BoneWeights || elem.Usage == VertexElementUsage.BoneWeights2)
                            {
                                reader.Position = section.VertexOffset + (totalStride * section.VertexCount) + (i * stream.VertexStride) + (currentStride - totalStride);
                                if (elem.Usage == VertexElementUsage.BoneIndices)
                                {
                                    if (elem.Format == VertexElementFormat.Byte4 || elem.Format == VertexElementFormat.Byte4N || elem.Format == VertexElementFormat.UByte4 || elem.Format == VertexElementFormat.UByte4N)
                                    {
                                        boneIndices[3] = reader.ReadByte();
                                        boneIndices[2] = reader.ReadByte();
                                        boneIndices[1] = reader.ReadByte();
                                        boneIndices[0] = reader.ReadByte();
                                    }
                                    else if (elem.Format == VertexElementFormat.UShort4 || elem.Format == VertexElementFormat.UShort4N)
                                    {
                                        boneIndices[3] = reader.ReadUShort();
                                        boneIndices[2] = reader.ReadUShort();
                                        boneIndices[1] = reader.ReadUShort();
                                        boneIndices[0] = reader.ReadUShort();
                                    }
                                }
                                else if (elem.Usage == VertexElementUsage.BoneIndices2)
                                {
                                    if (elem.Format == VertexElementFormat.Byte4 || elem.Format == VertexElementFormat.Byte4N || elem.Format == VertexElementFormat.UByte4 || elem.Format == VertexElementFormat.UByte4N)
                                    {
                                        boneIndices[7] = reader.ReadByte();
                                        boneIndices[6] = reader.ReadByte();
                                        boneIndices[5] = reader.ReadByte();
                                        boneIndices[4] = reader.ReadByte();
                                    }
                                    else if (elem.Format == VertexElementFormat.UShort4 || elem.Format == VertexElementFormat.UShort4N)
                                    {
                                        boneIndices[7] = reader.ReadUShort();
                                        boneIndices[6] = reader.ReadUShort();
                                        boneIndices[5] = reader.ReadUShort();
                                        boneIndices[4] = reader.ReadUShort();
                                    }
                                }
                                else if (elem.Usage == VertexElementUsage.BoneWeights)
                                {
                                    boneWeights[3] = reader.ReadByte() / 255.0f;
                                    boneWeights[2] = reader.ReadByte() / 255.0f;
                                    boneWeights[1] = reader.ReadByte() / 255.0f;
                                    boneWeights[0] = reader.ReadByte() / 255.0f;
                                }
                                else if (elem.Usage == VertexElementUsage.BoneWeights2)
                                {
                                    boneWeights[7] = reader.ReadByte() / 255.0f;
                                    boneWeights[6] = reader.ReadByte() / 255.0f;
                                    boneWeights[5] = reader.ReadByte() / 255.0f;
                                    boneWeights[4] = reader.ReadByte() / 255.0f;
                                }
                            }
                        }

                        currentStride += elem.Size;
                    }

                    totalStride += stream.VertexStride;
                }

                if (meshType == MeshType.MeshType_Composite)
                {
                    boneWeights[0] = 1.0f;
                }

                Array.Copy(boneIndices, 0, allIndices, i * 8, 8);
                Array.Copy(boneWeights, 0, allWeights, i * 8, 8);
            }

            data.BoneIndices = allIndices;
            data.BoneWeights = allWeights;
        }

        /// <summary>
        /// Creates the skin modifier for the specified section
        /// </summary>
        private void FBXCreateSkin(FbxScene scene, MeshSetSection section, FbxNode actor, List<FbxNode> boneNodes, List<ushort> boneList, SectionData data)
        {
            FbxMesh meshAttribute = new FbxMesh(actor.GetNodeAttribute(FbxNodeAttribute.EType.eMesh));
            FbxSkin skin = new FbxSkin(scene, "");
            m_meshObjects?.Add(skin);

            ushort[] boneIndices = data.BoneIndices;
            float[] boneWeights = data.BoneWeights;

            if (FbxLayerElementArray.BufferAdds)
            {
                FBXCreateSkinBulk(scene, section, skin, boneNodes, boneList, data);
                meshAttribute.AddDeformer(skin);
                return;
            }

            List<FbxCluster> boneClusters = new List<FbxCluster>();
            for (int i = 0; i < section.VertexCount; i++)
            {
                for (int j = 0; j < 8; j++)
                {
                    if (boneWeights[(i * 8) + j] > 0.0f)
                    {
                        int subIndex = boneIndices[(i * 8) + j];
                        //if (!ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII,
                        //    ProfileVersion.Battlefield5,
                        //    ProfileVersion.PlantsVsZombiesBattleforNeighborville,
                        //    ProfileVersion.StarWarsSquadrons, ProfileVersion.Fifa22,
                        //    ProfileVersion.Battlefield2042, ProfileVersion.NeedForSpeedUnbound))
                        //{
                        //    subIndex = boneList[subIndex];
                        //}

                        // account for proc bones
                        if ((subIndex & 0x8000) != 0)
                        {
                            subIndex = (subIndex - 0x8000) + m_boneCount;
                        }
                        else
                        {
                            subIndex = boneList[subIndex];
                        }

                        while (subIndex >= boneClusters.Count)
                        {
                            boneClusters.Add(null);
                        }

                        if (boneClusters[subIndex] == null)
                        {
                            // add new cluster
                            boneClusters[subIndex] = new FbxCluster(scene, "");
                            m_meshObjects?.Add(boneClusters[subIndex]);
                            boneClusters[subIndex].SetLink(boneNodes[subIndex]);
                            boneClusters[subIndex].SetLinkMode(FbxCluster.ELinkMode.eTotalOne);

                            FbxAMatrix linkMatrix = boneNodes[subIndex].EvaluateGlobalTransform();
                            boneClusters[subIndex].SetTransformLinkMatrix(linkMatrix);

                            skin.AddCluster(boneClusters[subIndex]);
                        }

                        boneClusters[subIndex].AddControlPointIndex(i, boneWeights[(i * 8) + j]);
                    }
                }
            }

            meshAttribute.AddDeformer(skin);
        }

        private class ClusterBuf
        {
            public int[] Indices = new int[64];
            public double[] Weights = new double[64];
            public int Count;
        }

        // [DAI fix] same clusters, in the same order, with the same indices and weights as the loop in
        // FBXCreateSkin, but each cluster's two arrays reach the library in one copy
        private void FBXCreateSkinBulk(FbxScene scene, MeshSetSection section, FbxSkin skin, List<FbxNode> boneNodes, List<ushort> boneList, SectionData data)
        {
            ushort[] boneIndices = data.BoneIndices;
            float[] boneWeights = data.BoneWeights;

            List<ClusterBuf> buffers = new List<ClusterBuf>();
            List<int> order = new List<int>();
            for (int i = 0; i < section.VertexCount; i++)
            {
                for (int j = 0; j < 8; j++)
                {
                    float weight = boneWeights[(i * 8) + j];
                    if (weight > 0.0f)
                    {
                        int subIndex = boneIndices[(i * 8) + j];

                        // account for proc bones
                        if ((subIndex & 0x8000) != 0)
                        {
                            subIndex = (subIndex - 0x8000) + m_boneCount;
                        }
                        else
                        {
                            subIndex = boneList[subIndex];
                        }

                        while (subIndex >= buffers.Count)
                        {
                            buffers.Add(null);
                        }

                        ClusterBuf buf = buffers[subIndex];
                        if (buf == null)
                        {
                            buf = buffers[subIndex] = new ClusterBuf();
                            order.Add(subIndex);
                        }
                        if (buf.Count == buf.Indices.Length)
                        {
                            Array.Resize(ref buf.Indices, buf.Count * 2);
                            Array.Resize(ref buf.Weights, buf.Count * 2);
                        }
                        buf.Indices[buf.Count] = i;
                        buf.Weights[buf.Count] = weight;
                        buf.Count++;
                    }
                }
            }

            foreach (int subIndex in order)
            {
                FbxCluster cluster = new FbxCluster(scene, "");
                m_meshObjects?.Add(cluster);
                cluster.SetLink(boneNodes[subIndex]);
                cluster.SetLinkMode(FbxCluster.ELinkMode.eTotalOne);

                FbxAMatrix linkMatrix = boneNodes[subIndex].EvaluateGlobalTransform();
                cluster.SetTransformLinkMatrix(linkMatrix);

                skin.AddCluster(cluster);

                ClusterBuf buf = buffers[subIndex];
                cluster.SetControlPoints(buf.Indices, buf.Weights, buf.Count);
            }
        }

        /// <summary>
        /// Creates the bind pose for the specified section
        /// </summary>
        private void FBXCreateBindPose(FbxScene scene, MeshSetSection section, FbxNode actor)
        {
            List<FbxNode> totalNodes = new List<FbxNode>();
            HashSet<IntPtr> seenNodes = new HashSet<IntPtr>();
            FbxMesh geomAttribute = new FbxMesh(actor.GetNodeAttribute(FbxNodeAttribute.EType.eMesh));

            int skinCount = geomAttribute.GetDeformerCount(FbxDeformer.EDeformerType.eSkin);
            int clusterCount = 0;

            for (int i = 0; i < skinCount; i++)
            {
                FbxSkin skin = new FbxSkin(geomAttribute.GetDeformer(i, FbxDeformer.EDeformerType.eSkin));
                clusterCount += skin.ClusterCount;
            }

            if (clusterCount > 0)
            {
                for (int i = 0; i < skinCount; i++)
                {
                    FbxSkin skin = new FbxSkin(geomAttribute.GetDeformer(i, FbxDeformer.EDeformerType.eSkin));
                    for (int j = 0; j < skin.ClusterCount; j++)
                    {
                        FbxNode link = skin.GetCluster(j).GetLink();
                        FBXAddNodeRecursively(totalNodes, seenNodes, link);
                    }
                }

                totalNodes.Add(actor);
            }

            if (totalNodes.Count > 0)
            {
                FbxPose fbxPose = new FbxPose(scene, section.Name) { IsBindPose = true };
                m_meshObjects?.Add(fbxPose);

                for (int i = 0; i < totalNodes.Count; i++)
                {
                    FbxNode node = totalNodes[i];
                    FbxMatrix linkMatrix = new FbxMatrix(node.EvaluateGlobalTransform());

                    fbxPose.Add(node, linkMatrix);
                }

                scene.AddPose(fbxPose);
            }
        }

        // [DAI fix] a section's vertex data as plain arrays, so decoding needs no FBX calls
        private enum LayerKind { Normal, Tangent, Binormal, UV, VertexColor }

        private class LayerBuf
        {
            public LayerKind Kind;
            public string Name;
            public double[] Data;
            public int Count;

            // same member names as the FBX layer elements, so the decode loop reads as it always did
            public LayerBuf DirectArray => this;
            public int Stride => Kind == LayerKind.UV ? 2 : 4;

            private void Grow(int extra)
            {
                if (Count + extra > Data.Length)
                {
                    Array.Resize(ref Data, Math.Max(Data.Length * 2, Count + extra));
                }
            }

            public void Add(double x, double y, double z, double w = 0.0)
            {
                Grow(4);
                Data[Count++] = x;
                Data[Count++] = y;
                Data[Count++] = z;
                Data[Count++] = w;
            }

            public void Add(double x, double y)
            {
                Grow(2);
                Data[Count++] = x;
                Data[Count++] = y;
            }

            public void GetAt(int index, out Vector4 outValue)
            {
                int at = index * 4;
                outValue = new Vector4((float)Data[at], (float)Data[at + 1], (float)Data[at + 2], (float)Data[at + 3]);
            }
        }

        private class SectionData
        {
            public readonly int VertexCount;
            public readonly double[] Positions;
            public bool HasPositions;
            // every layer in the order it was made, also ones a later layer replaced
            public readonly List<LayerBuf> Created = new List<LayerBuf>();
            public LayerBuf Normal;
            public LayerBuf Tangent;
            public LayerBuf Binormal;
            public LayerBuf[] VertexColor;
            public LayerBuf[] UV;
            public int[] Indices;
            // 8 per vertex, null until the skin is decoded
            public ushort[] BoneIndices;
            public float[] BoneWeights;

            public SectionData(int vertexCount)
            {
                VertexCount = vertexCount;
                Positions = new double[vertexCount * 4];
            }

            public LayerBuf NewLayer(LayerKind kind, string name)
            {
                LayerBuf buf = new LayerBuf { Kind = kind, Name = name };
                buf.Data = new double[Math.Max(16, VertexCount * buf.Stride)];
                Created.Add(buf);
                return buf;
            }
        }

        private static readonly object s_gpuLock = new object();

        // [DAI fix] reads a section's vertices and triangles into plain arrays. It makes no FBX calls, so batch
        // export can run it before it takes the FBX lock.
        private SectionData DecodeSection(MeshSetSection section, long indicesOffset, int indexSize, NativeReader reader)
        {
            const int MAX_CHANNELS = 15;

            SectionData data = new SectionData((int)section.VertexCount);

            LayerBuf layerElemNormal = null;
            LayerBuf layerElemTangent = null;
            LayerBuf layerElemBinormal = null;
            LayerBuf[] layerElemVertexColor = new LayerBuf[MAX_CHANNELS];
            LayerBuf[] layerElemUV = new LayerBuf[MAX_CHANNELS];

            Dictionary<VertexElementUsage, int> uvMapping = new Dictionary<VertexElementUsage, int>();
            Dictionary<VertexElementUsage, int> colorMapping = new Dictionary<VertexElementUsage, int>();

            reader.Position = section.VertexOffset;
            int uvChannelIndex = 0;
            int colorChannelIndex = 0;

            bool packedBinormal = false;
            bool tangentSpaceUnpack = false;

            Vector3 normal = new Vector3();
            Vector3 tangent = new Vector3();
            Vector3 binormal = new Vector3();

            List<float> binormalSigns = new List<float>();
            List<object> tangentSpace = new List<object>();

            for (int j = 0; j < section.GeometryDeclDesc[0].Streams.Length; j++)
            {
                GeometryDeclarationDesc.Stream stream = section.GeometryDeclDesc[0].Streams[j];
                if (stream.VertexStride == 0)
                {
                    continue;
                }

                for (int i = 0; i < section.VertexCount; i++)
                {
                    int currentStride = 0;
                    foreach (GeometryDeclarationDesc.Element elem in section.GeometryDeclDesc[0].Elements)
                    {
                        if (elem.Usage == VertexElementUsage.Unknown)
                        {
                            continue;
                        }

                        if (elem.StreamIndex == j && currentStride < stream.VertexStride)
                        {
                            if (elem.Usage == VertexElementUsage.Pos)
                            {
                                unsafe
                                {
                                    double[] ptr = data.Positions;
                                    if (elem.Format == VertexElementFormat.Float3)
                                    {
                                        data.HasPositions = true;
                                        ptr[(i * 4) + 0] = reader.ReadFloat();
                                        ptr[(i * 4) + 1] = reader.ReadFloat();
                                        ptr[(i * 4) + 2] = reader.ReadFloat();
                                    }
                                    else if (elem.Format == VertexElementFormat.Half3 || elem.Format == VertexElementFormat.Half4)
                                    {
                                        data.HasPositions = true;
                                        ptr[(i * 4) + 0] = HalfUtils.Unpack(reader.ReadUShort());
                                        ptr[(i * 4) + 1] = HalfUtils.Unpack(reader.ReadUShort());
                                        ptr[(i * 4) + 2] = HalfUtils.Unpack(reader.ReadUShort());

                                        if (elem.Format == VertexElementFormat.Half4)
                                        {
                                            reader.ReadUShort(); // most likely packed TBN
                                        }
                                    }
                                }
                            }
                            else if (elem.Usage == VertexElementUsage.BinormalSign)
                            {
                                if (elem.Format == VertexElementFormat.Half4 || elem.Format == VertexElementFormat.Float4)
                                {
                                    if (layerElemTangent == null)
                                    {
                                        layerElemTangent = data.NewLayer(LayerKind.Tangent, "");
                                    }

                                    if (elem.Format == VertexElementFormat.Half4)
                                    {
                                        tangent.X = -HalfUtils.Unpack(reader.ReadUShort());
                                        tangent.Y = -HalfUtils.Unpack(reader.ReadUShort());
                                        tangent.Z = -HalfUtils.Unpack(reader.ReadUShort());
                                        binormalSigns.Add(HalfUtils.Unpack(reader.ReadUShort()));
                                    }
                                    else
                                    {
                                        tangent.X = -reader.ReadFloat();
                                        tangent.Y = -reader.ReadFloat();
                                        tangent.Z = -reader.ReadFloat();
                                        binormalSigns.Add(reader.ReadFloat());
                                    }
                                }
                                else if (elem.Format == VertexElementFormat.Float)
                                {
                                    binormalSigns.Add(reader.ReadFloat());
                                }
                                else
                                {
                                    binormalSigns.Add(HalfUtils.Unpack(reader.ReadUShort()));
                                }
                                packedBinormal = true;
                            }
                            else if (elem.Usage == VertexElementUsage.Normal)
                            {
                                if (layerElemNormal == null)
                                {
                                    layerElemNormal = data.NewLayer(LayerKind.Normal, "");
                                }

                                normal.X = HalfUtils.Unpack(reader.ReadUShort());
                                normal.Y = HalfUtils.Unpack(reader.ReadUShort());
                                normal.Z = HalfUtils.Unpack(reader.ReadUShort());

                                layerElemNormal.DirectArray.Add(normal.X, normal.Y, normal.Z);
                                reader.ReadUShort();
                            }
                            else if (elem.Usage == VertexElementUsage.Binormal)
                            {
                                if (layerElemBinormal == null)
                                {
                                    layerElemBinormal = data.NewLayer(LayerKind.Binormal, "");
                                }

                                binormal.X = HalfUtils.Unpack(reader.ReadUShort());
                                binormal.Y = HalfUtils.Unpack(reader.ReadUShort());
                                binormal.Z = HalfUtils.Unpack(reader.ReadUShort());

                                layerElemBinormal.DirectArray.Add(binormal.X, binormal.Y, binormal.Z);
                                reader.ReadUShort();
                            }
                            else if (elem.Usage == VertexElementUsage.Tangent)
                            {
                                if (layerElemTangent == null)
                                {
                                    layerElemTangent = data.NewLayer(LayerKind.Tangent, "");
                                }

                                tangent.X = -HalfUtils.Unpack(reader.ReadUShort());
                                tangent.Y = -HalfUtils.Unpack(reader.ReadUShort());
                                tangent.Z = -HalfUtils.Unpack(reader.ReadUShort());

                                layerElemTangent.DirectArray.Add(tangent.X, tangent.Y, tangent.Z);
                                reader.ReadUShort();
                            }
                            else if (elem.Usage == VertexElementUsage.TangentSpace)
                            {
                                if (layerElemTangent == null)
                                {
                                    layerElemNormal = data.NewLayer(LayerKind.Normal, "");

                                    layerElemTangent = data.NewLayer(LayerKind.Tangent, "");

                                    layerElemBinormal = data.NewLayer(LayerKind.Binormal, "");
                                }

                                if (elem.Format == VertexElementFormat.UByte4N)
                                {
                                    // axis angle compact
                                    tangentSpace.Add(new Vector4(reader.ReadByte() / 255.0f, reader.ReadByte() / 255.0f, reader.ReadByte() / 255.0f, reader.ReadByte() / 255.0f));
                                }
                                else if (elem.Format == VertexElementFormat.UShort4N)
                                {
                                    // axis angle precise
                                    tangentSpace.Add(new Vector4(reader.ReadUShort() / 65535.0f, reader.ReadUShort() / 65535.0f, reader.ReadUShort() / 65535.0f, reader.ReadUShort() / 65535.0f));
                                }
                                else if (elem.Format == VertexElementFormat.UInt)
                                {
                                    // quaternion
                                    tangentSpace.Add(reader.ReadUInt());
                                }
                                tangentSpaceUnpack = true;
                            }
                            else if (elem.Usage >= VertexElementUsage.TexCoord0 && elem.Usage <= VertexElementUsage.TexCoord7)
                            {
                                if (!uvMapping.ContainsKey(elem.Usage))
                                {
                                    layerElemUV[uvChannelIndex] = data.NewLayer(LayerKind.UV, "UVChannel" + uvChannelIndex);

                                    uvMapping.Add(elem.Usage, uvChannelIndex);
                                    uvChannelIndex++;
                                }

                                float x, y;
                                if (elem.Format == VertexElementFormat.Float2)
                                {
                                    x = reader.ReadFloat();
                                    y = 1.0f - reader.ReadFloat();
                                }
                                else
                                {
                                    x = HalfUtils.Unpack(reader.ReadUShort());
                                    y = 1.0f - HalfUtils.Unpack(reader.ReadUShort());
                                }

                                layerElemUV[uvMapping[elem.Usage]].DirectArray.Add(x, y);
                            }
                            else if (elem.Usage >= VertexElementUsage.Color0 && elem.Usage <= VertexElementUsage.Color1)
                            {
                                if (!colorMapping.ContainsKey(elem.Usage))
                                {
                                    layerElemVertexColor[colorChannelIndex] = data.NewLayer(LayerKind.VertexColor, "VColor" + (colorChannelIndex + 1));

                                    colorMapping.Add(elem.Usage, colorChannelIndex);
                                    colorChannelIndex++;
                                }

                                layerElemVertexColor[colorMapping[elem.Usage]].DirectArray.Add(
                                    reader.ReadByte() / 255.0,
                                    reader.ReadByte() / 255.0,
                                    reader.ReadByte() / 255.0,
                                    reader.ReadByte() / 255.0
                                    );
                            }
                            else if (elem.Usage == VertexElementUsage.RadiosityTexCoord)
                            {
                                // ignore (unused)
                                reader.Position += elem.Size;
                            }
                            else if (elem.Usage == VertexElementUsage.DisplacementMapTexCoord)
                            {
                                // ignore (generated in editor)
                                reader.Position += elem.Size;
                            }
                            else
                            {
                                string channelName = elem.Usage.ToString();

                                // handle all other UV cases
                                if (elem.Format == VertexElementFormat.Half2 || elem.Format == VertexElementFormat.Float2 || elem.Format == VertexElementFormat.Short2N)
                                {
                                    if (!uvMapping.ContainsKey(elem.Usage))
                                    {
                                        layerElemUV[uvChannelIndex] = data.NewLayer(LayerKind.UV, channelName);

                                        uvMapping.Add(elem.Usage, uvChannelIndex);
                                        uvChannelIndex++;
                                    }

                                    float x = 0.0f;
                                    float y = 0.0f;

                                    if (elem.Format == VertexElementFormat.Half2)
                                    {
                                        x = HalfUtils.Unpack(reader.ReadUShort());
                                        y = HalfUtils.Unpack(reader.ReadUShort());
                                    }
                                    else if (elem.Format == VertexElementFormat.Float2)
                                    {
                                        x = reader.ReadFloat();
                                        y = reader.ReadFloat();
                                    }
                                    else
                                    {
                                        x = (reader.ReadShort() / (float)short.MaxValue) * 0.5f + 0.5f;
                                        y = (reader.ReadShort() / (float)short.MaxValue) * 0.5f + 0.5f;
                                    }

                                    layerElemUV[uvMapping[elem.Usage]].DirectArray.Add(x, y);
                                }

                                // handle all other vcolor cases
                                else if (elem.Format == VertexElementFormat.Half4 || elem.Format == VertexElementFormat.Float4)
                                {
                                    if (!colorMapping.ContainsKey(elem.Usage))
                                    {
                                        layerElemVertexColor[colorChannelIndex] = data.NewLayer(LayerKind.VertexColor, channelName);

                                        colorMapping.Add(elem.Usage, colorChannelIndex);
                                        colorChannelIndex++;
                                    }

                                    float x = 0.0f;
                                    float y = 0.0f;
                                    float z = 0.0f;
                                    float w = 0.0f;

                                    if (elem.Format == VertexElementFormat.Half4)
                                    {
                                        x = HalfUtils.Unpack(reader.ReadUShort());
                                        y = HalfUtils.Unpack(reader.ReadUShort());
                                        z = HalfUtils.Unpack(reader.ReadUShort());
                                        w = HalfUtils.Unpack(reader.ReadUShort());
                                    }
                                    else
                                    {
                                        x = reader.ReadFloat();
                                        y = reader.ReadFloat();
                                        z = reader.ReadFloat();
                                        w = reader.ReadFloat();
                                    }

                                    layerElemVertexColor[colorMapping[elem.Usage]].DirectArray.Add(x, y, z, w);
                                }

                                // BlendWeights
                                else if (elem.Format == VertexElementFormat.Float)
                                {
                                    if (!colorMapping.ContainsKey(elem.Usage))
                                    {
                                        layerElemVertexColor[colorChannelIndex] = data.NewLayer(LayerKind.VertexColor, channelName);

                                        colorMapping.Add(elem.Usage, colorChannelIndex);
                                        colorChannelIndex++;
                                    }

                                    float x = reader.ReadFloat();
                                    layerElemVertexColor[colorMapping[elem.Usage]].DirectArray.Add(x, 0, 0, 0);
                                }

                                // RegionIds
                                else if (elem.Format == VertexElementFormat.Int)
                                {
                                    if (!colorMapping.ContainsKey(elem.Usage))
                                    {
                                        layerElemVertexColor[colorChannelIndex] = data.NewLayer(LayerKind.VertexColor, channelName);

                                        colorMapping.Add(elem.Usage, colorChannelIndex);
                                        colorChannelIndex++;
                                    }

                                    int x = reader.ReadInt();
                                    layerElemVertexColor[colorMapping[elem.Usage]].DirectArray.Add(x / 255.0f, 0, 0, 0);
                                }

                                // SubMaterialIndex
                                // if no shader specified in ebx its used as color
                                // else its used as an index for the material
                                else if (elem.Format == VertexElementFormat.UByte4)
                                {
                                    if (!colorMapping.ContainsKey(elem.Usage))
                                    {
                                        layerElemVertexColor[colorChannelIndex] = data.NewLayer(LayerKind.VertexColor, channelName);

                                        colorMapping.Add(elem.Usage, colorChannelIndex);
                                        colorChannelIndex++;
                                    }

                                    byte r = reader.ReadByte();
                                    byte g = reader.ReadByte();
                                    byte b = reader.ReadByte();
                                    byte a = reader.ReadByte();

                                    layerElemVertexColor[colorMapping[elem.Usage]].DirectArray.Add(r / 255.0f, g / 255.0f, b / 255.0f, a / 255.0f);
                                }
                                else
                                {
                                    reader.Position += elem.Size;
                                }
                            }

                            currentStride += elem.Size;
                        }
                    }

                    // rivals pads the vertex stride
                    if (currentStride != stream.VertexStride)
                    {
                        reader.Position += stream.VertexStride - currentStride;
                    }
                }
            }

            if (packedBinormal)
            {
                // calculate binormal using the normal/tangent and binormal sign
                layerElemBinormal = data.NewLayer(LayerKind.Binormal, "");

                Vector4 n;
                Vector4 t;
                for (int i = 0; i < section.VertexCount; i++)
                {
                    layerElemNormal.DirectArray.GetAt(i, out n);
                    layerElemTangent.DirectArray.GetAt(i, out t);

                    normal = new Vector3(n.X, n.Y, n.Z);
                    tangent = new Vector3(t.X, t.Y, t.Z);

                    binormal = Vector3.Cross(normal, tangent) * binormalSigns[i];
                    layerElemBinormal.DirectArray.Add(binormal.X, binormal.Y, binormal.Z);
                }
            }

            // the unpack runs on the graphics card, one at a time
            if (tangentSpaceUnpack) lock (s_gpuLock)
            {
                string shaderName = "UnpackAxisAngle";
                int inputSize = tangentSpace.Count * 4 * 4;

                if (tangentSpace[0] is uint)
                {
                    // quaternion packed
                    shaderName = "UnpackQuaternion";
                    inputSize = tangentSpace.Count * 4;
                }

                // use compute shader to unpack tangent space to TBN
                Device device = FrostyDeviceManager.Current.GetDevice();
                ComputeShader cs = FrostyShaderDb.GetShader<ComputeShader>(device, shaderName);
                Buffer inputBuffer = new Buffer(device, new BufferDescription()
                {
                    BindFlags = BindFlags.ShaderResource,
                    CpuAccessFlags = CpuAccessFlags.Write,
                    OptionFlags = ResourceOptionFlags.BufferStructured,
                    SizeInBytes = inputSize,
                    StructureByteStride = 4,
                    Usage = ResourceUsage.Default
                });
                Buffer outputBuffer = new Buffer(device, new BufferDescription()
                {
                    BindFlags = BindFlags.UnorderedAccess,
                    CpuAccessFlags = CpuAccessFlags.None,
                    OptionFlags = ResourceOptionFlags.BufferStructured,
                    SizeInBytes = tangentSpace.Count * 3 * 4 * 4,
                    StructureByteStride = 4 * 4,
                    Usage = ResourceUsage.Default
                });
                Buffer stagingBuffer = new Buffer(device, new BufferDescription()
                {
                    BindFlags = BindFlags.None,
                    CpuAccessFlags = CpuAccessFlags.Read,
                    OptionFlags = ResourceOptionFlags.BufferStructured,
                    Usage = ResourceUsage.Staging,
                    SizeInBytes = tangentSpace.Count * 3 * 4 * 4,
                    StructureByteStride = 4 * 4
                });
                ShaderResourceView u0 = new ShaderResourceView(device, inputBuffer, new ShaderResourceViewDescription()
                {
                    Dimension = SharpDX.Direct3D.ShaderResourceViewDimension.ExtendedBuffer,
                    BufferEx = new ShaderResourceViewDescription.ExtendedBufferResource()
                    {
                        ElementCount = inputSize / 4,
                        FirstElement = 0
                    }
                });
                UnorderedAccessView u1 = new UnorderedAccessView(device, outputBuffer);

                // populate input buffer
                device.ImmediateContext.MapSubresource(inputBuffer, MapMode.Write, MapFlags.None, out DataStream ds);
                {
                    for (int i = 0; i < tangentSpace.Count; i++)
                    {
                        if (tangentSpace[i] is uint)
                        {
                            // write it straight out as a uint
                            ds.Write((uint)tangentSpace[i]);
                        }
                        else
                        {
                            // write out as a float4
                            ds.Write((Vector4)tangentSpace[i]);
                        }
                    }
                    ds.Position = 0;
                }
                device.ImmediateContext.UnmapSubresource(inputBuffer, 0);

                // run compute shader
                device.ImmediateContext.ComputeShader.Set(cs);
                device.ImmediateContext.ComputeShader.SetShaderResource(0, u0);
                device.ImmediateContext.ComputeShader.SetUnorderedAccessViews(0, u1);
                device.ImmediateContext.Dispatch(tangentSpace.Count, 1, 1);
                device.ImmediateContext.ComputeShader.Set(null);
                device.ImmediateContext.ComputeShader.SetUnorderedAccessViews(0, new UnorderedAccessView[] { null, null });
                device.ImmediateContext.CopyResource(outputBuffer, stagingBuffer);

                // read output buffer
                device.ImmediateContext.MapSubresource(stagingBuffer, MapMode.Read, MapFlags.None, out ds);
                {
                    for (int i = 0; i < tangentSpace.Count; i++)
                    {
                        Matrix4x3 m = ds.Read<Matrix4x3>();
                        layerElemTangent.DirectArray.Add(m.M11, m.M21, m.M31, 1.0f);
                        layerElemBinormal.DirectArray.Add(m.M12, m.M22, m.M32, 1.0f);
                        layerElemNormal.DirectArray.Add(m.M13, m.M23, m.M33, 1.0f);
                    }
                }
                device.ImmediateContext.UnmapSubresource(stagingBuffer, 0);

                // dispose
                u0.Dispose();
                u1.Dispose();
                outputBuffer.Dispose();
                inputBuffer.Dispose();
                stagingBuffer.Dispose();
                cs.Dispose();
            }

            data.Normal = layerElemNormal;
            data.Tangent = layerElemTangent;
            data.Binormal = layerElemBinormal;
            data.VertexColor = layerElemVertexColor;
            data.UV = layerElemUV;

            reader.Position = indicesOffset + (section.StartIndex * indexSize);
            data.Indices = new int[section.PrimitiveCount * 3];
            for (int i = 0; i < data.Indices.Length; i++)
            {
                data.Indices[i] = (int)((indexSize == 2)
                    ? reader.ReadUShort()
                    : reader.ReadUInt()
                    );
            }

            return data;
        }

        // the FBX half: builds the mesh from decoded data, in the order the old single function made its FBX objects
        private FbxNode EmitSection(FbxScene scene, MeshSetSection section, SectionData data, System.Diagnostics.Stopwatch part)
        {
            const int MAX_CHANNELS = 15;

            FbxNode actor = new FbxNode(scene, section.Name);
            FbxMesh fmesh = new FbxMesh(scene, section.Name);
            m_meshObjects?.Add(actor);
            m_meshObjects?.Add(fmesh);

            FbxLayerElementNormal layerElemNormal = null;
            FbxLayerElementTangent layerElemTangent = null;
            FbxLayerElementBinormal layerElemBinormal = null;
            FbxLayerElementVertexColor[] layerElemVertexColor = new FbxLayerElementVertexColor[MAX_CHANNELS];
            FbxLayerElementUV[] layerElemUV = new FbxLayerElementUV[MAX_CHANNELS];

            fmesh.InitControlPoints((int)section.VertexCount);
            if (data.HasPositions)
            {
                IntPtr buffer = fmesh.GetControlPoints();
                unsafe
                {
                    // x, y and z only: the fourth value stays as the library set it
                    double* ptr = (double*)(buffer);
                    double[] positions = data.Positions;
                    for (int i = 0; i < positions.Length; i += 4)
                    {
                        ptr[i + 0] = positions[i + 0];
                        ptr[i + 1] = positions[i + 1];
                        ptr[i + 2] = positions[i + 2];
                    }
                }
            }

            foreach (LayerBuf buf in data.Created)
            {
                FbxLayerElementArray array;
                switch (buf.Kind)
                {
                    case LayerKind.Normal:
                        {
                            FbxLayerElementNormal elem = new FbxLayerElementNormal(fmesh, buf.Name)
                            {
                                MappingMode = EMappingMode.eByControlPoint,
                                ReferenceMode = EReferenceMode.eDirect
                            };
                            if (buf == data.Normal) layerElemNormal = elem;
                            array = elem.DirectArray;
                            break;
                        }
                    case LayerKind.Tangent:
                        {
                            FbxLayerElementTangent elem = new FbxLayerElementTangent(fmesh, buf.Name)
                            {
                                MappingMode = EMappingMode.eByControlPoint,
                                ReferenceMode = EReferenceMode.eDirect
                            };
                            if (buf == data.Tangent) layerElemTangent = elem;
                            array = elem.DirectArray;
                            break;
                        }
                    case LayerKind.Binormal:
                        {
                            FbxLayerElementBinormal elem = new FbxLayerElementBinormal(fmesh, buf.Name)
                            {
                                MappingMode = EMappingMode.eByControlPoint,
                                ReferenceMode = EReferenceMode.eDirect
                            };
                            if (buf == data.Binormal) layerElemBinormal = elem;
                            array = elem.DirectArray;
                            break;
                        }
                    case LayerKind.UV:
                        {
                            FbxLayerElementUV elem = new FbxLayerElementUV(fmesh, buf.Name)
                            {
                                MappingMode = EMappingMode.eByControlPoint,
                                ReferenceMode = EReferenceMode.eDirect
                            };
                            int channel = Array.IndexOf(data.UV, buf);
                            if (channel >= 0) layerElemUV[channel] = elem;
                            array = elem.DirectArray;
                            break;
                        }
                    default:
                        {
                            FbxLayerElementVertexColor elem = new FbxLayerElementVertexColor(fmesh, buf.Name)
                            {
                                MappingMode = EMappingMode.eByControlPoint,
                                ReferenceMode = EReferenceMode.eDirect
                            };
                            int channel = Array.IndexOf(data.VertexColor, buf);
                            if (channel >= 0) layerElemVertexColor[channel] = elem;
                            array = elem.DirectArray;
                            break;
                        }
                }
                array.AddRange(buf.Data, buf.Count, buf.Stride);
            }

            if (part != null) BatchExportTiming.AddPart(BatchExportTiming.BuildVertices, part);
            for (int i = 0; i < data.Indices.Length; i += 3)
            {
                fmesh.BeginPolygon(0);
                for (int j = 0; j < 3; j++)
                {
                    fmesh.AddPolygon(data.Indices[i + j]);
                }
                fmesh.EndPolygon();
            }

            for (int i = 0; i < MAX_CHANNELS; i++)
            {
                FbxLayer layer = fmesh.GetLayer(i);
                if (layer == null)
                {
                    fmesh.CreateLayer();
                    layer = fmesh.GetLayer(i);
                }

                if (i == 0)
                {
                    if (layerElemNormal != null)
                    {
                        layer.SetNormals(layerElemNormal);
                    }

                    if (layerElemTangent != null)
                    {
                        layer.SetTangents(layerElemTangent);
                    }

                    if (layerElemBinormal != null)
                    {
                        layer.SetBinormals(layerElemBinormal);
                    }
                }

                if (layerElemVertexColor[i] != null)
                {
                    layer.SetVertexColors(layerElemVertexColor[i]);
                }

                if (layerElemUV[i] != null)
                {
                    layer.SetUVs(layerElemUV[i]);
                }
            }

            if (part != null) BatchExportTiming.AddPart(BatchExportTiming.BuildTriangles, part);
            fmesh.BuildMeshEdgeArray();
            m_geomConverter.ComputeEdgeSmoothingFromNormals(fmesh);
            if (part != null) BatchExportTiming.AddPart(BatchExportTiming.BuildEdges, part);
            actor.SetNodeAttribute(fmesh);

            return actor;
        }

        // [DAI fix] the set answers "already added?" without scanning the list; the list keeps its order
        private void FBXAddNodeRecursively(List<FbxNode> nodes, HashSet<IntPtr> seen, FbxNode node)
        {
            if (node != null)
            {
                FBXAddNodeRecursively(nodes, seen, node.GetParent());

                if (seen.Add(node.Handle))
                {
                    nodes.Add(node);
                }
            }
        }
    }
}
