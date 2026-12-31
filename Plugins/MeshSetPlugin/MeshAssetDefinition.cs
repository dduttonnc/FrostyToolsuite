using FrostySdk;
using FrostySdk.Attributes;
using FrostySdk.IO;
using FrostySdk.Managers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using Frosty.Core;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Frosty.Core.Windows;
using Frosty.Core.Controls;
using Frosty.Core.Viewport;
using FrostySdk.Interfaces;
using FrostySdk.Managers.Entries;
using MeshSetPlugin.Resources;
using MeshSetPlugin.Editors;

namespace MeshSetPlugin
{
    public enum MeshExportVersion
    {
        FBX_2012,
        FBX_2013,
        FBX_2014,
        FBX_2015,
        FBX_2016,
        FBX_2017
    }

    public enum MeshExportScale
    {
        Millimeters,
        Centimeters,
        Meters,
        Kilometers
    }

    public class MeshExportSettings
    {
        public MeshExportVersion Version { get; set; }

        public MeshExportScale Scale { get; set; }

        [DisplayName("Flatten Hierarchy (Blender)")]
        public bool FlattenHierarchy { get; set; }

        [DisplayName("Export Single LOD")]
        public bool ExportSingleLod { get; set; }

        [DisplayName("Export Additional Meshes")]
        public bool ExportAdditionalMeshes { get; set; }
        
        [DisplayName("Export Depth/Shadow Meshes")]
        public bool ExportNonRenderable { get; set; }
    }

    public class SkinnedMeshExportSettings : MeshExportSettings
    {
        [DisplayName("Skeleton")]
        [Editor(typeof(FrostySkeletonEditor))]
        public string SkeletonAsset { get => skeletonAsset; set => skeletonAsset = value; }
        private string skeletonAsset = "";
    }

    public class MeshAssetDefinition : AssetDefinition
    {
        protected static ImageSource rigidMeshSource = new ImageSourceConverter().ConvertFromString("pack://application:,,,/MeshSetPlugin;component/Images/RigidMeshFileType.png") as ImageSource;
        protected static ImageSource skinnedMeshSource = new ImageSourceConverter().ConvertFromString("pack://application:,,,/MeshSetPlugin;component/Images/SkinnedMeshFileType.png") as ImageSource;
        protected static ImageSource compositeMeshSource = new ImageSourceConverter().ConvertFromString("pack://application:,,,/MeshSetPlugin;component/Images/CompositeMeshFileType.png") as ImageSource;

        public MeshAssetDefinition()
        {
        }

        public override void GetSupportedExportTypes(List<AssetExportType> exportTypes)
        {
            exportTypes.Add(new AssetExportType("fbx", "Autodesk FBX"));
            //exportTypes.Add(new AssetExportType("fbx", "Autodesk FBX (ASCII)"));
            exportTypes.Add(new AssetExportType("obj", "Wavefront OBJ"));

            base.GetSupportedExportTypes(exportTypes);
        }

        public override string[] EditorImports => new[] { "fbx" };

        public override FrostyAssetEditor GetEditor(ILogger logger)
        {
            return new FrostyMeshSetEditor(logger);
        }

        public override int PictureVersion => 2;

        public override int GetPictureState(AssetEntry entry) => MeshVariationDb.ChangeOf(((EbxAssetEntry)entry).Guid);

        public override BitmapSource GetPicture(AssetEntry entry, PictureOrder order) => MeshPicture.Make((EbxAssetEntry)entry, order);

        public override bool CanCompare(AssetEntry entry) => !entry.IsAdded && !entry.IsLocked && (entry.IsDataChanged || App.AssetManager.GetResEntry(entry.Name)?.IsDataChanged == true);

        public override bool Export(EbxAssetEntry entry, string path, string filterType)
        {
            if (!base.Export(entry, path, filterType))
            {
                if (filterType == "fbx" || filterType == "obj")
                {
                    if (PreExport(entry, out MeshExportSettings settings))
                    {
                        // export
                        ExportInternal(entry, path, settings, filterType);
                        if (FrostyTaskWindow.LastTaskFailed)
                            return false;

                        // save out settings to config
                        PostExport(settings);
                        return true;
                    }
                }
            }
            return false;
        }

        // the FBX library crashes when two meshes are written at once
        private static readonly object s_fbxLock = new object();
        private static int s_endHooked;

        // [Fork] batch export: settings from the batch window, skeleton from the mesh name
        public override BatchExportItemResult BatchExport(EbxAssetEntry entry, string basePath, BatchExportSettings settings)
        {
            if (settings.MeshFormat != "fbx" && settings.MeshFormat != "obj")
            {
                return BatchExportItemResult.NotSupported();
            }

            System.Diagnostics.Stopwatch timing = System.Diagnostics.Stopwatch.StartNew();
            EbxAsset asset = App.AssetManager.GetEbx(entry);
            dynamic meshAsset = (dynamic)asset.RootObject;
            ResAssetEntry rEntry = App.AssetManager.GetResEntry((ulong)meshAsset.MeshSetResource);
            if (rEntry == null)
            {
                return BatchExportItemResult.Failed("its mesh data wasn't found");
            }
            MeshSet meshSet = App.AssetManager.GetResAs<MeshSet>(rEntry);
            if (meshSet == null)
            {
                return BatchExportItemResult.Failed("its mesh data couldn't be read");
            }

            string skeleton = "";
            string note = "";
            bool shapeOnly = false;
            bool otherBones = false;
            string doubt = "";
            bool dav = ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard);
            // an OBJ file never has a skeleton
            if (meshSet.Type == MeshType.MeshType_Skinned && settings.MeshFormat == "fbx")
            {
                string why = "no skeleton is known for its name";
                if (dav)
                {
                    skeleton = DavSkeletonPicker.Pick(entry.Name, rEntry, meshSet, out why, out doubt);
                }
                else
                {
                    skeleton = DaiSkeletonPicker.FromName(entry.Name);
                    if (skeleton == null && DaiSkeletonPicker.HasRule(entry.Name))
                    {
                        return BatchExportItemResult.Failed("the skeleton its name asks for wasn't found");
                    }
                    skeleton = skeleton ?? "";
                }
                shapeOnly = skeleton == "";
                note = shapeOnly ? why : "skeleton " + skeleton.Substring(skeleton.LastIndexOf('/') + 1);
            }

            string path = basePath + "." + settings.MeshFormat;
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            BatchExportTiming.Add(BatchExportTiming.Load, timing);

            // [Fork] everything that isn't an FBX call happens here, so only the FBX part waits for the lock
            Dictionary<Guid, byte[]> chunks = new Dictionary<Guid, byte[]>();
            foreach (MeshSetLod lod in meshSet.Lods)
            {
                if (lod.ChunkId != Guid.Empty && !chunks.ContainsKey(lod.ChunkId))
                {
                    using (Stream stream = App.AssetManager.GetChunk(App.AssetManager.GetChunkEntry(lod.ChunkId)))
                    using (MemoryStream copy = new MemoryStream())
                    {
                        stream.CopyTo(copy);
                        chunks[lod.ChunkId] = copy.ToArray();
                    }
                }
                if (settings.ExportSingleLod)
                {
                    break;
                }
            }
            BatchExportTiming.Add(BatchExportTiming.Chunks, timing);

            dynamic skeletonAsset = skeleton != "" ? App.AssetManager.GetEbx(App.AssetManager.GetEbxEntry(skeleton))?.RootObject : null;
            BatchExportTiming.Add(BatchExportTiming.Load, timing);

            FBXExporter exporter = new FBXExporter(null) { PreloadedChunks = chunks, Timing = timing, PreloadedSkeleton = skeletonAsset, UncompressedArrays = settings.FasterMeshes };
            bool davSkin = dav && meshSet.Type == MeshType.MeshType_Skinned;
            exporter.Prepare(settings.ExportSingleLod, false, skeleton != "" || davSkin || meshSet.Type == MeshType.MeshType_Composite, meshSet);
            // [DAV fix] the swarm meshes are stored in a way the exporter misreads, they come out as scrambled triangles
            if (dav && exporter.HasBrokenTriangles() || davSkin && !rEntry.HasModifiedData && !exporter.FitsSkeleton(int.MaxValue, false))
            {
                return BatchExportItemResult.Skipped("its data is stored in a way that can't be read yet");
            }
            // a skeleton with too few bones is the wrong one
            if (skeletonAsset != null && !exporter.FitsSkeleton(skeletonAsset.BoneNames.Count, !dav))
            {
                shapeOnly = true;
                note = dav ? "its weights use bones its skeleton in the game doesn't have" : "its bones aren't all in " + skeleton.Substring(skeleton.LastIndexOf('/') + 1);
                skeleton = "";
            }
            else if (skeletonAsset != null)
            {
                int differ = CountOtherBones(meshSet.Lods[0], skeletonAsset.BoneNames);
                otherBones = differ > 0;
                note += otherBones ? $", but {differ} of the mesh's {meshSet.Lods[0].BoneIndexArray.Count} bones have another name there" : "";
                if (doubt != "")
                {
                    otherBones = true;
                    note += ", " + doubt;
                }
            }
            BatchExportTiming.Add(BatchExportTiming.Decode, timing);
            if (System.Threading.Interlocked.Exchange(ref s_endHooked, 1) == 0)
            {
                // [Fork] the FBX manager kept between meshes is destroyed when the batch ends
                BatchExportTiming.AtEnd(() => { lock (s_fbxLock) FBXExporter.ReleaseShared(); });
            }
            lock (s_fbxLock)
            {
                BatchExportTiming.Add(BatchExportTiming.Wait, timing);
                exporter.ExportFBX(meshAsset, path, settings.FbxVersion.Replace("FBX_", ""), settings.Scale, settings.FlattenHierarchy, settings.ExportSingleLod, false, skeleton, (settings.MeshFormat == "fbx") ? "binary" : "obj", meshSet);
            }
            BatchExportTiming.SampleMemory();

            if (!File.Exists(path))
            {
                return BatchExportItemResult.Failed("the FBX library didn't write the file");
            }
            return shapeOnly ? BatchExportItemResult.ExportedShapeOnly(new[] { path }, note)
                : otherBones ? BatchExportItemResult.ExportedOtherBones(new[] { path }, note)
                : BatchExportItemResult.Exported(new[] { path }, note);
        }

        // a mesh stores the hashed name of each bone it uses, so a wrong skeleton shows
        private static int CountOtherBones(MeshSetLod lod, dynamic boneNames)
        {
            int count = 0;
            for (int i = 0; lod.BoneShortNameArray.Count == lod.BoneIndexArray.Count && i < lod.BoneIndexArray.Count; i++)
            {
                int bone = (int)lod.BoneIndexArray[i];
                if (bone >= boneNames.Count || (uint)Frosty.Hash.Fnv1.HashString(((string)boneNames[bone]).ToLower()) != lod.BoneShortNameArray[i])
                {
                    count++;
                }
            }
            return count;
        }

        public override BatchExportMeasure MeasureForBatchExport(EbxAssetEntry entry)
        {
            dynamic meshAsset = App.AssetManager.GetEbx(entry).RootObject;
            ResAssetEntry rEntry = App.AssetManager.GetResEntry((ulong)meshAsset.MeshSetResource);
            MeshSet meshSet = rEntry != null ? App.AssetManager.GetResAs<MeshSet>(rEntry) : null;
            if (meshSet == null || meshSet.Lods.Count == 0)
            {
                return null;
            }

            BatchExportMeasure measure = new BatchExportMeasure();
            foreach (MeshSetLod lod in meshSet.Lods)
            {
                long bytes = (long)lod.VertexBufferSize + lod.IndexBufferSize;
                if (measure.FirstLodBytes == 0)
                {
                    measure.FirstLodBytes = bytes;
                }
                measure.AllLodBytes += bytes;
            }
            return measure;
        }

        private bool PreExport(EbxAssetEntry entry, out MeshExportSettings outSettings)
        {
            MeshExportSettings settings = (entry.Type == "SkinnedMeshAsset")
                ? new SkinnedMeshExportSettings()
                : new MeshExportSettings();

            string Version = Config.Get<string>("MeshSetExportVersion", "FBX_2012", ConfigScope.Game);
            string Scale = Config.Get<string>("MeshSetExportScale", "Meters", ConfigScope.Game); // [Fork] Meters suits Blender; a saved choice still wins
            bool flattenHierarchy = Config.Get<bool>("MeshSetExportFlattenHierarchy", false, ConfigScope.Game);
            bool exportSingleLod = Config.Get<bool>("MeshSetExportExportSingleLod", false, ConfigScope.Game);
            bool exportAdditionalMeshes = Config.Get<bool>("MeshSetExportExportAdditionalMeshes", false, ConfigScope.Game);
            bool exportNonRenderable = Config.Get<bool>("MeshSetExportExportNonRenderable", false, ConfigScope.Game);
            string skeleton = Config.Get<string>("MeshSetExportSkeleton", "", ConfigScope.Game);

            settings.Version = (MeshExportVersion)Enum.Parse(typeof(MeshExportVersion), Version);
            settings.Scale = (MeshExportScale)Enum.Parse(typeof(MeshExportScale), Scale);
            settings.FlattenHierarchy = flattenHierarchy;
            settings.ExportSingleLod = exportSingleLod;
            settings.ExportAdditionalMeshes = exportAdditionalMeshes;
            settings.ExportNonRenderable = exportNonRenderable;

            if (settings is SkinnedMeshExportSettings exportSettings)
            {
                exportSettings.SkeletonAsset = DaiSkeletonPicker.Pick(entry.Name, skeleton);
            }

            outSettings = settings;
            return FrostyImportExportBox.Show<MeshExportSettings>("Mesh Export Settings", FrostyImportExportType.Export, settings) == MessageBoxResult.OK;
        }

        private void ExportInternal(EbxAssetEntry entry, string path, MeshExportSettings settings, string filterType)
        {
            // get ebx
            EbxAsset asset = App.AssetManager.GetEbx(entry);
            dynamic meshAsset = (dynamic)asset.RootObject;

            // get mesh res
            ulong resRid = meshAsset.MeshSetResource;
            ResAssetEntry rEntry = App.AssetManager.GetResEntry(resRid);
            MeshSet meshSet = App.AssetManager.GetResAs<MeshSet>(rEntry);

            // get skeleton (if required)
            string skeleton = "";
            if (meshSet.Type == MeshType.MeshType_Skinned)
            {
                skeleton = ((SkinnedMeshExportSettings)settings).SkeletonAsset;
            }

            FrostyTaskWindow.Show("Exporting MeshSet", "", (task) =>
            {
                FBXExporter exporter = new FBXExporter(task);
                exporter.ExportFBX(meshAsset, path, settings.Version.ToString().Replace("FBX_", ""), settings.Scale.ToString(), settings.FlattenHierarchy, settings.ExportSingleLod, settings.ExportNonRenderable, skeleton, (filterType == "fbx") ? "binary" : "obj", meshSet);
            });

            // an OBJ has no bones
            if (skeleton != "" && filterType == "fbx" && !FrostyTaskWindow.LastTaskFailed)
            {
                DavSkeletonCheck.WarnExport(App.Logger, skeleton, DavSkeletonCheck.GameBones(rEntry, meshSet), rEntry.HasModifiedData);
            }
        }

        private void PostExport(MeshExportSettings settings)
        {
            Config.Add("MeshSetExportVersion", settings.Version.ToString(), ConfigScope.Game);
            Config.Add("MeshSetExportScale", settings.Scale.ToString(), ConfigScope.Game);
            Config.Add("MeshSetExportFlattenHierarchy", settings.FlattenHierarchy, ConfigScope.Game);
            Config.Add("MeshSetExportExportSingleLod", settings.ExportSingleLod, ConfigScope.Game);
            Config.Add("MeshSetExportExportAdditionalMeshes", settings.ExportAdditionalMeshes, ConfigScope.Game);
            Config.Add("MeshSetExportExportNonRenderable", settings.ExportNonRenderable, ConfigScope.Game);

            if (settings is SkinnedMeshExportSettings exportSettings)
            {
                Config.Add("MeshSetExportSkeleton", exportSettings.SkeletonAsset, ConfigScope.Game);
            }

            Config.Save();
        }
    }

    public class RigidMeshAssetDefinition : MeshAssetDefinition
    {
        public override ImageSource GetIcon()
        {
            return rigidMeshSource;
        }
    }
    public class SkinnedMeshAssetDefinition : MeshAssetDefinition
    {
        public override ImageSource GetIcon()
        {
            return skinnedMeshSource;
        }
    }
    public class CompositeMeshAssetDefinition : MeshAssetDefinition
    {
        public override ImageSource GetIcon()
        {
            return compositeMeshSource;
        }
    }
}
