using FrostySdk.Interfaces;
using FrostySdk.IO;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Frosty.Core.Viewport;
using FrostySdk;
using System.Windows.Data;
using System.Globalization;
using FrostySdk.Ebx;
using FrostySdk.Attributes;
using Frosty.Hash;
using Frosty.Core.Controls;
using Frosty.Core;
using Frosty.Core.Managers;
using Frosty.Core.Controls.Editors;
using Frosty.Core.Windows;
using SharpDX;
using Frosty.Core.Screens;
using MeshSetPlugin.Screens;
using MeshSetPlugin.Render;
using MeshSetPlugin.Resources;
using MeshSetPlugin.Editors;
using Frosty.Controls;
using FrostySdk.Managers.Entries;

namespace MeshSetPlugin
{
    #region -- EbxData --
    public class MeshSetMaterialDetails
    {
        public object TextureParameters { get; set; } = new List<dynamic>();
    }

    [EbxClassMeta(EbxFieldType.Struct)]
    public class MeshSetVariationEntryDetails
    {
        [EbxFieldMeta(EbxFieldType.Pointer, "MeshVariationDatabase")]
        public PointerRef VariationDb { get; set; }
        public int Index { get; set; }
    }

    [DisplayName("Material Variation")]
    [Description("This class shows all the resources that are present on a single variation of the current mesh. This includes the materials, material parameters, textures from both the material itself and any mesh variation databases. It also shows in which mesh variation databases this variation can be found.")]
    [EbxClassMeta(EbxFieldType.Struct)]
    public class MeshSetVariationDetails
    {
        [IsHidden]
        public string Name { get; set; }
        [Editor(typeof(FrostyAutoDisableBooleanEditor))]
        [EbxFieldMeta(0x0, 0, typeof(object), false, 0)]
        public bool Preview { get; set; }
        [EbxFieldMeta(EbxFieldType.Pointer, "ObjectVariation")]
        public PointerRef Variation { get; set; }
        [EbxFieldMeta(0x02, 0, typeof(object), false, 0)]
        public MeshMaterialCollection.Container MaterialCollection { get; set; }
        [EbxFieldMeta(0x02, 0, typeof(object), true, 0)]
        public List<MeshSetVariationEntryDetails> MeshVariationDbs { get; set; } = new List<MeshSetVariationEntryDetails>();
    }

    [EbxClassMeta(EbxFieldType.Struct)]
    public class PreviewMeshData
    {
        [EbxFieldMeta(EbxFieldType.Pointer, "MeshAsset")]
        public PointerRef Mesh { get; set; }
        [EbxFieldMeta(EbxFieldType.Pointer, "ObjectVariation")]
        public PointerRef Variation { get; set; }
        [EbxFieldMeta(EbxFieldType.Struct)]
        public dynamic Transform { get; set; }
        public int MeshId = -1;
        public EbxAsset Asset;

        public PreviewMeshData()
        {
            Transform = TypeLibrary.CreateObject("LinearTransform");
        }
    }

    [EbxClassMeta(EbxFieldType.Struct)]
    public class PreviewLightData
    {
        [EbxFieldMeta(EbxFieldType.Struct)]
        public /* Vec3 */ dynamic Color { get; set; }

        [Editor(typeof(FrostySliderEditor))]
        [SliderMinMax(0, 200000.0f, 10.0f, 100.0f, true)]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float Intensity { get; set; } = 1000.0f;

        [EbxFieldMeta(EbxFieldType.Struct)]
        public /* LinearTransform */ dynamic Transform { get; set; }

        [Editor(typeof(FrostySliderEditor))]
        [SliderMinMax(0, 1000.0f, 1.0f, 10.0f, true)]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float AttenuationRadius { get; set; } = 1.0f;

        [Editor(typeof(FrostySliderEditor))]
        [SliderMinMax(0, 100.0f, 0.1f, 1.0f, true)]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float SphereRadius { get; set; } = 0.0f;

        public int LightId = -1;

        public PreviewLightData()
        {
            Color = TypeLibrary.CreateObject("Vec3");
            Color.x = 1.0f;
            Color.y = 1.0f;
            Color.z = 1.0f;
            Transform = TypeLibrary.CreateObject("LinearTransform");
        }
    }

    [DisplayName("SectionData")]
    [EbxClassMeta(EbxFieldType.Struct)]
    public class PreviewMeshSectionData
    {
        [IsReadOnly]
        [EbxFieldMeta(EbxFieldType.Pointer, "MeshMaterial")]
        public PointerRef MaterialId { get; set; }
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool Highlight { get; set; }
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool Visible { get; set; }
        [IsReadOnly]
        [EbxFieldMeta(EbxFieldType.Int32)]
        public int MaxBonesPerVertex { get; set; }
        [IsReadOnly]
        [EbxFieldMeta(EbxFieldType.Int32)]
        public int NumUVChannels { get; set; }
        [IsReadOnly]
        [EbxFieldMeta(EbxFieldType.Int32)]
        public int NumColorChannels { get; set; }
        [EbxFieldMeta(EbxFieldType.Array, arrayType: EbxFieldType.CString)]
        public List<CString> AdditionalChannels { get; set; } = new List<CString>();
    }

    [DisplayName("LodData")]
    [EbxClassMeta(EbxFieldType.Struct)]
    public class PreviewMeshLodData
    {
        //[EbxFieldMeta(EbxFieldType.Boolean)]
        //[Editor("FrostyAutoDisableBooleanEditor")]
        //public bool Preview { get; set; }
        [IsReadOnly]
        [EbxFieldMeta(EbxFieldType.CString)]
        public CString Name { get; set; }
        [EbxFieldMeta(EbxFieldType.Struct)]
        public List<PreviewMeshSectionData> Sections { get; set; } = new List<PreviewMeshSectionData>();
    }

    [DisplayName("Mesh Settings")]
    [EbxClassMeta(EbxFieldType.Struct)]
    public class MeshSetMeshSettings
    {
        [Category("Mesh")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        public List<PreviewMeshLodData> Lods { get; set; } = new List<PreviewMeshLodData>();
    }

    [DisplayName("Preview Settings")]
    [EbxClassMeta(EbxFieldType.Struct)]
    public class MeshSetPreviewSettings
    {
        // Lights

        [Category("Lights")]
        [DisplayName("Sun Position")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        public dynamic SunPosition { get; set; }

        [Category("Lights")]
        [DisplayName("Sun Intensity")]
        [Editor(typeof(FrostySliderEditor))]
        [SliderMinMax(0, 2000000.0f, 100.0f, 1000.0f, true)]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float SunIntensity { get; set; } = 1000.0f;

        [Category("Lights")]
        [DisplayName("Sun Angular Radius")]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float SunAngularRadius { get; set; } = 0.029f;

        [Category("Lights")]
        [DisplayName("Additional Lights")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        public List<PreviewLightData> PreviewLights { get; set; } = new List<PreviewLightData>();

        // Meshes

        [Category("Meshes")]
        [DisplayName("Additional Meshes")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        public List<PreviewMeshData> PreviewMeshes { get; set; } = new List<PreviewMeshData>();

        // Scene

        [Category("Scene")]
        [DisplayName("Light Probe Texture")]
        [EbxFieldMeta(EbxFieldType.Pointer, "TextureAsset")]
        public PointerRef LightProbeTexture { get; set; }

        [Category("Scene")]
        [DisplayName("Light Probe Intensity")]
        [Editor(typeof(FrostySliderEditor))]
        [SliderMinMax(0, 1000.0f, 0.01f, 0.1f, true)]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float LightProbeIntensity { get; set; } = 1.0f;

        [Category("Scene")]
        [DisplayName("Color Lookup Table")]
        [EbxFieldMeta(EbxFieldType.Pointer, "TextureAsset")]
        public PointerRef ColorLookupTable { get; set; }

        // Camera

        [Category("Camera")]
        [DisplayName("Speed Multiplier")]
        [Editor(typeof(FrostySliderEditor))]
        [SliderMinMax(0.25f, 4.0f, 0.25f, 0.25f, true)]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float CameraSpeedMultiplier { get; set; } = 1.0f;

#if FROSTY_DEVELOPER
        // Camera
        [Category("Camera (Developer)")]
        [Editor(typeof(FrostySliderEditor))]
        [SliderMinMax(-10.0f, 20.0f, 1.0f, 2.0f, true)]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float MinEV100 { get; set; } = 8.0f;

        [Category("Camera")]
        [Editor(typeof(FrostySliderEditor))]
        [SliderMinMax(-10.0f, 20.0f, 1.0f, 2.0f, true)]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float MaxEV100 { get; set; } = 20.0f;
#endif

#if FROSTY_DEVELOPER
        [Category("Meshes (Developer)")]
        [Editor(typeof(FrostyImagePathEditor))]
        [Extension("dat", "Anim Files")]
        public string Animation { get; set; } = "";
#endif

#if FROSTY_DEVELOPER
        [Category("Shadows (Developer)")]
        public int iDepthBias { get; set; } = 100;

        [Category("Shadows")]
        public float fSlopeScaledDepthBias { get; set; } = 5;

        [Category("Shadows")]
        [Editor(typeof(FrostySliderEditor))]
        [SliderMinMax(0, 1.0f, 0.0000001f, 0.000001f, false)]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float fDistanceBiasMin { get; set; } = 0.00000001f;

        [Category("Shadows")]
        [Editor(typeof(FrostySliderEditor))]
        [SliderMinMax(0, 1.0f, 0.0000001f, 0.000001f, false)]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float fDistanceBiasFactor { get; set; } = 0.00000001f;

        [Category("Shadows")]
        [Editor(typeof(FrostySliderEditor))]
        [SliderMinMax(0, 1000000.0f, 1.0f, 10.0f, false)]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float fDistanceBiasThreshold { get; set; } = 700.0f;

        [Category("Shadows")]
        [Editor(typeof(FrostySliderEditor))]
        [SliderMinMax(0, 30000.0f, 0.1f, 1.0f, false)]
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float fDistanceBiasPower { get; set; } = 0.3f;
#endif

        public MeshSetPreviewSettings()
        {
            SunPosition = TypeLibrary.CreateObject("Vec3");
            SunPosition.x = 10.0f;
            SunPosition.y = 20.0f;
            SunPosition.z = 20.0f;
        }
    }
    #endregion

    class VariationToStringConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            uint variation = (uint)value;
            return variation.ToString("X8");
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return uint.TryParse((string)value, NumberStyles.HexNumber, null, out uint variation) ? variation : 0;
        }
    }

    class MeshSetElementItemToStringConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            FrostyMeshSetEditor.MeshSetElementItem item = (FrostyMeshSetEditor.MeshSetElementItem)value;
            return (item.Name != "") ? item.Name : "<<unnamed>>";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return null;
        }
    }

    // [DAV fix] every section of a Veilguard mesh lists its whole skeleton, so the length of that list tells which skeleton the mesh is on
    public static class DavSkeletonCheck
    {
        private static readonly Dictionary<string, int> s_boneCounts = new Dictionary<string, int>();

        // bones in the skeleton the game has this mesh on, 0 when that isn't known
        public static int GameBones(ResAssetEntry meshRes, MeshSet current)
        {
            // a mesh the project added has no game original to ask
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) || meshRes == null || meshRes.IsAdded)
            {
                return 0;
            }

            MeshSet mesh = current;
            try
            {
                // an import with another skeleton leaves that one's bones in the project's mesh
                if (meshRes.HasModifiedData)
                {
                    using (NativeReader reader = new NativeReader(App.AssetManager.GetOriginalAsset(meshRes)))
                    {
                        mesh = new MeshSet();
                        mesh.Read(reader, App.AssetManager, meshRes, null);
                    }
                }
                return mesh.Lods.SelectMany(l => l.Sections).Select(s => s.BoneList.Count).DefaultIfEmpty(0).Max();
            }
            catch (Exception)
            {
                return 0;
            }
        }

        public static int BoneCount(string skeletonName)
        {
            int count;
            if (!s_boneCounts.TryGetValue(skeletonName, out count))
            {
                count = 0;
                try
                {
                    EbxAssetEntry entry = App.AssetManager.GetEbxEntry(skeletonName);
                    count = entry == null ? 0 : ((dynamic)App.AssetManager.GetEbx(entry).RootObject).BoneNames.Count;
                }
                catch (Exception)
                {
                    // a skeleton that can't be read fits nothing
                }
                s_boneCounts[skeletonName] = count;
            }
            return count;
        }

        // names of the skeletons with that many bones when the picked one isn't among them, else null
        private static string Fitting(string picked, int bones)
        {
            if (string.IsNullOrEmpty(picked) || bones == 0 || BoneCount(picked) == 0 || BoneCount(picked) == bones)
            {
                return null;
            }

            List<string> names = App.AssetManager.EnumerateEbx("SkeletonAsset").Where(e => !e.IsAdded && BoneCount(e.Name) == bones).Select(e => e.Filename).ToList();
            return names.Count == 0 || names.Count > 5 ? null : string.Join(" or ", names);
        }

        public static void WarnExport(ILogger logger, string picked, int bones, bool changed)
        {
            try
            {
                string fitting = Fitting(picked, bones);
                if (fitting != null)
                {
                    MeshImportReport report = new MeshImportReport(logger);
                    report.LogWarning("Skeleton: the game has this mesh on {0} ({1} bones), but it was exported with {2} ({3} bones), so the bones in the FBX can have the wrong names. {4} with {0}, above all before joining it with another mesh.", fitting, bones, Path.GetFileName(picked), BoneCount(picked), changed ? "Revert the mesh (keep your FBX), then export it" : "Export it again");
                    report.ShowExport();
                }
            }
            catch (Exception)
            {
                // only the hint is lost
            }
        }

        public static void WarnImport(ILogger logger, string picked, int bones, bool stray)
        {
            try
            {
                string fitting = Fitting(picked, bones);
                if (fitting == null)
                {
                    if (stray)
                    {
                        logger.LogWarning("Skeleton: parts of the FBX follow bones the game doesn't have for this mesh and can stretch into long spikes in game. The game's skeleton for it has {0} bones, and {1} has {2}.", bones, Path.GetFileName(picked), BoneCount(picked));
                    }
                    return;
                }
                if (stray)
                {
                    logger.LogWarning("Skeleton: parts of the FBX follow bones the game doesn't have for this mesh and can stretch into long spikes in game. The game has it on {0} ({1} bones) and it was imported with {2} ({3} bones). Revert the mesh (keep your FBX), export it with {0}, move the parts from other meshes onto its bones in Blender and import with {0}.", fitting, bones, Path.GetFileName(picked), BoneCount(picked));
                }
                else
                {
                    logger.LogWarning("Skeleton: the game has this mesh on {0} ({1} bones), but it was imported with {2} ({3} bones). That only works when every part of the FBX was exported from a mesh on {0} with {2} picked. A part from any other mesh follows the wrong bones in game.", fitting, bones, Path.GetFileName(picked), BoneCount(picked));
                }
            }
            catch (Exception)
            {
                // only the hint is lost
            }
        }
    }

    // [DAV fix] for batch export: the skeleton a Veilguard mesh is on, from the length of its bone lists and its name
    public static class DavSkeletonPicker
    {
        // a smaller rig the game doesn't have a skeleton for can match another one's count by chance
        private const int TellingBones = 50;

        private static readonly object s_lock = new object();
        private static Dictionary<int, List<string>> s_byBones;

        // "" when no skeleton fits for sure, and why. The doubt is about meshes the project changed
        public static string Pick(string meshName, ResAssetEntry meshRes, MeshSet meshSet, out string why, out string doubt)
        {
            int bones = meshSet.Lods.SelectMany(l => l.Sections).Select(s => s.BoneList.Count).DefaultIfEmpty(0).Max();
            int gameBones = meshRes.HasModifiedData ? DavSkeletonCheck.GameBones(meshRes, meshSet) : bones;
            doubt = "";
            if (gameBones == 0)
            {
                doubt = meshRes.HasModifiedData ? "but the game has no original of it to check that with" : "";
                gameBones = bones;
            }
            else if (gameBones != bones)
            {
                // an import writes the bones of the skeleton it was done with, the game still uses its own
                doubt = "but your project has it imported with a skeleton of " + bones + " bones, so its bones can have the wrong names";
            }
            return Pick(meshName, gameBones, out why);
        }

        private static string Pick(string meshName, int bones, out string why)
        {
            why = "";
            List<string> fitting;
            lock (s_lock)
            {
                if (s_byBones == null)
                {
                    s_byBones = App.AssetManager.EnumerateEbx("SkeletonAsset").Where(e => !e.IsAdded)
                        .GroupBy(e => DavSkeletonCheck.BoneCount(e.Name)).ToDictionary(g => g.Key, g => g.Select(e => e.Name).ToList());
                }
                if (bones == 0 || !s_byBones.TryGetValue(bones, out fitting))
                {
                    why = "the game has no skeleton with its " + bones + " bones";
                    return "";
                }
            }

            string fileName = meshName.Substring(meshName.LastIndexOf('/') + 1).ToLower();
            List<string> named = fitting.Where(s => IsNamed(fileName, s)).ToList();
            if (named.Count == 1)
            {
                return named[0];
            }
            if (fitting.Count == 1 && bones >= TellingBones)
            {
                return fitting[0];
            }
            why = "its name doesn't say if it's on " + string.Join(" or ", (named.Count > 1 ? named : fitting).Take(3).Select(Path.GetFileName)) + " (" + bones + " bones)";
            return "";
        }

        // x_model.rgz_mesh and x_modelbls_mesh name the RGZ and BLS rigs, a tree is named like its own skeleton
        private static bool IsNamed(string meshName, string skeleton)
        {
            string rig = Path.GetFileName(skeleton).ToLower();
            foreach (string end in new[] { "_skeleton", "_skel", "_wind" })
            {
                rig = rig.EndsWith(end, StringComparison.Ordinal) ? rig.Substring(0, rig.Length - end.Length) : rig;
            }
            string[] words = meshName.Split('.', '_');
            return words.Contains(rig) || words.Contains("model" + rig) || meshName.StartsWith(rig + "_", StringComparison.Ordinal);
        }
    }

    // [DAI fix] DAI mesh names carry their race code (hm_, bdy_em_, uni_hf_, mh_qf_), which names the skeleton
    public static class DaiSkeletonPicker
    {
        private static readonly Dictionary<string, string> skeletons = new Dictionary<string, string>
        {
            { "hm", "DA3/Animation/Humanoid/Human/AdultMale/hm_skeleton" },
            { "hf", "DA3/Animation/Humanoid/Human/AdultFemale/hf_skeleton" },
            { "em", "DA3/Animation/Humanoid/Elf/AdultMale/em_skeleton" },
            { "ef", "DA3/Animation/Humanoid/Elf/AdultFemale/ef_skeleton" },
            { "dm", "DA3/Animation/Humanoid/Dwarf/AdultMale/dm_skeleton" },
            { "df", "DA3/Animation/Humanoid/Dwarf/AdultFemale/df_skeleton" },
            { "qm", "DA3/Animation/Humanoid/Qunari/AdultMale/qm_skeleton" },
            { "qf", "DA3/Animation/Humanoid/Qunari/AdultFemale/qf_skeleton" },
            { "cm", "DA3/Animation/Humanoid/Human/Child/ChildMale/cm_skeleton" },
            // the wide Orlesian dresses
            { "hfd", "DA3/Animation/Humanoid/Human/AdultFemale/hfd_skeleton" }
        };

        // animated weapons, by how the file name starts
        private static readonly Dictionary<string, string> weaponSkeletons = new Dictionary<string, string>
        {
            { "w_lbw_", "DA3/Animation/Weapon/LongBow/weplbw_skeleton" },
            { "w_dragon_", "DA3/Animation/Weapon/LongBow/weplbw_skeleton" },
            { "bianca_", "DA3/Animation/Weapon/Bianca/bianca_skeleton" },
            { "dbx_", "DA3/Animation/Weapon/w_DXBOW/wepdxb_skeleton" }
        };

        public static string Pick(string meshName, string lastUsed)
        {
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition) || !Config.Get<bool>("MeshSetPickDaiSkeleton", true, ConfigScope.Game))
            {
                return lastUsed;
            }

            string path = SkeletonPath(meshName);
            if (path == null)
            {
                return lastUsed;
            }

            EbxAssetEntry entry = App.AssetManager.GetEbxEntry(path);
            if (entry == null)
            {
                App.Logger.LogWarning("The skeleton for this mesh name wasn't found ({0}), using the last one", path);
                return lastUsed;
            }
            App.Logger.Log("Skeleton picked from the mesh name: {0}", entry.Filename);
            return entry.Name;
        }

        // [DAI fix] for batch export: the skeleton from the name alone, null when the name doesn't tell
        public static string FromName(string meshName)
        {
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
            {
                return null;
            }

            string path = SkeletonPath(meshName);
            return path == null ? null : App.AssetManager.GetEbxEntry(path)?.Name;
        }

        public static bool HasRule(string meshName) => SkeletonPath(meshName) != null;

        private static string SkeletonPath(string meshName)
        {
            string fileName = meshName.Substring(meshName.LastIndexOf('/') + 1).ToLower();
            foreach (KeyValuePair<string, string> weapon in weaponSkeletons)
            {
                if (fileName.StartsWith(weapon.Key, StringComparison.Ordinal))
                {
                    return weapon.Value;
                }
            }

            string[] parts = fileName.Split('_');

            // creatures (c_hm_hurlock, c_qm_hurlockalpha) can have their own skeleton
            if (parts[0] == "c")
            {
                return null;
            }

            for (int i = 0; i < parts.Length && i < 3; i++)
            {
                if (skeletons.TryGetValue(parts[i], out string path))
                {
                    return path;
                }
            }
            return null;
        }
    }

    [DisplayName("Mesh Import Settings")]
    [Description("Click a setting to see what it does. If you're not sure, leave both 'Don't Fix' boxes unticked.")]
    public class FrostyMeshImportSettings
    {
        [DisplayName("Skeleton")]
        [Description("The skeleton the mesh is weighted to. Use the same one as for the export.")]
        [Editor(typeof(FrostySkeletonEditor))]
        public string SkeletonAsset { get; set; } = "";
        
        [DisplayName("Don't Fix Stretched Shadows")]
        [Description("Leave unticked. The Editor then tries to keep the outfit's shadow from stretching out in game, and tells you if it can't. Tick only if the whole outfit uses 63 bones or fewer, or to import the old way. This setting used to be called Single Depth Section.")]
        public bool SingleDepthSection { get; set; }
        
        [DisplayName("Don't Fix Exploding Outfits")]
        [Description("Leave unticked. The Editor then tries to split any part that uses more than 63 bones, so coat tails and other parts don't shoot out into long spikes in game. If the game's mesh has no room for a split, it asks before moving the weights of the few least used bones onto the bones next to them, and names them. Tick only if you've already kept every part at 63 bones or fewer, or to import the old way.")]
        public bool KeepSectionsWhole { get; set; }

        [DisplayName("Kill Depth Sections")]
        [Description("Empties the mesh's depth sections instead of filling them.")]
        public bool KillDepthSections { get; set; }
    }

    // [DAI fix] what the import window shows for other games, without the DAI-only setting and wording
    [DisplayName("Mesh Import Settings")]
    [Description("Click a setting to see what it does.")]
    public class FrostyMeshImportSettingsOtherGames
    {
        [DisplayName("Skeleton")]
        [Description("The skeleton the mesh is weighted to. Use the same one as for the export.")]
        [Editor(typeof(FrostySkeletonEditor))]
        public string SkeletonAsset { get; set; } = "";

        [DisplayName("Single Depth Section")]
        [Description("Unticked (default): the shadow gets one depth section per shader. Ticked: one depth section for the whole mesh.")]
        public bool SingleDepthSection { get; set; }

        [DisplayName("Kill Depth Sections")]
        [Description("Empties the mesh's depth sections instead of filling them.")]
        public bool KillDepthSections { get; set; }
    }

    // Veilguard: same settings as other games, with the clearer name for Single Depth Section
    [DisplayName("Mesh Import Settings")]
    [Description("Click a setting to see what it does. If you're not sure, leave 'Don't Fix Stretched Shadows' unticked.")]
    public class FrostyMeshImportSettingsVeilguard
    {
        [DisplayName("Skeleton")]
        [Description("The skeleton the mesh is weighted to. Use the same one as for the export.")]
        [Editor(typeof(FrostySkeletonEditor))]
        public string SkeletonAsset { get; set; } = "";

        [DisplayName("Don't Fix Stretched Shadows")]
        [Description("Leave unticked. The outfit's shadow is then imported in separate pieces, one per material, which keeps it from exploding or stretching out in game. Tick only to import it in one piece, the old way. This setting used to be called Single Depth Section.")]
        public bool SingleDepthSection { get; set; }

        [DisplayName("Kill Depth Sections")]
        [Description("Leave unticked. Ticked, the mesh's depth sections are emptied instead of filled, so the outfit casts no shadow in game and none of it is drawn into the depth buffer. The blur repair then leaves those empty copies alone, at the import and when the mod is written, so it won't be put back for you. Tick it only if you want the outfit to have no shadow.")]
        public bool KillDepthSections { get; set; }

        // [DAV fix] each material gets the depth copy the game ships for the shader it is linked to
        [DisplayName("Depth Copies Follow The Shader Links")]
        [Description("Leave ticked. Each material then gets the kind of depth copy the game ships for the shader it is linked to, which is what keeps the outfit, the bare skin, the body paint and the jewelry from smearing or fading in motion with upscaling or frame generation on. Untick only to import the old way.")]
        public bool LinkedDepthCopies { get; set; } = true;

        // [DAV fix] moves the cloth simulation along with a reshaped cloth mesh
        [DisplayName("Reshape Cloth Simulation")]
        [Description("Only for meshes with cloth (capes, skirts, hair with physics). Tick it when you changed the shape of the cloth part. The cloth simulation is then moved along with your mesh, so the cloth hangs and moves in its new shape and isn't pulled back to the old one. The part where the cloth is attached to the body should keep its shape. Leave unticked when the cloth kept its shape. New and still being tested: read the Log after the import. Help > Guides has the steps.")]
        public bool ReshapeClothSimulation { get; set; }
    }

    [TemplatePart(Name = PART_LodComboBox, Type = typeof(ComboBox))]
    [TemplatePart(Name = PART_RenderModeComboBox, Type = typeof(ComboBox))]
    [TemplatePart(Name = PART_Renderer, Type = typeof(FrostyRenderImage))]
    [TemplatePart(Name = PART_DebugTextBox, Type = typeof(TextBox))]
    [TemplatePart(Name = PART_VariationsListBox, Type = typeof(ListBox))]
    [TemplatePart(Name = PART_Details, Type = typeof(FrostyPropertyGrid))]
    [TemplatePart(Name = PART_ExtractMaterialInfoButton, Type = typeof(Button))]
    [TemplatePart(Name = PART_VariationComboBox, Type = typeof(ComboBox))]
    [TemplatePart(Name = PART_PreviewSettings, Type = typeof(FrostyPropertyGrid))]
    [TemplatePart(Name = PART_MeshSettings, Type = typeof(FrostyPropertyGrid))]
    [TemplatePart(Name = PART_MeshTabContent, Type = typeof(FrostyDetachedTabControl))]
    [TemplatePart(Name = PART_MeshTabControl, Type = typeof(FrostyTabControl))]
#if FROSTY_DEVELOPER
    [TemplatePart(Name = PART_RenderDocButton, Type = typeof(Button))]
#endif
    public partial class FrostyMeshSetEditor : FrostyAssetEditor
    {
        public struct MeshSetElementItem
        {
            public string Name { get; set; }
            public int SectionIndex { get; set; }
            public int MaterialId { get; set; }
            public MeshSubsetCategoryFlags Categories { get; set; }
        }

        private const string PART_LodComboBox = "PART_LodComboBox";
        private const string PART_RenderModeComboBox = "PART_RenderModeComboBox";
        private const string PART_Renderer = "PART_Renderer";
        private const string PART_SectionListBox = "PART_SectionListBox";
        private const string PART_DebugTextBox = "PART_DebugTextBox";
        private const string PART_VariationsListBox = "PART_VariationsListBox";
        private const string PART_VariationComboBox = "PART_VariationComboBox";
        private const string PART_Details = "PART_Details";
        private const string PART_ExtractMaterialInfoButton = "PART_ExtractMaterialInfoButton";
        private const string PART_PreviewSettings = "PART_PreviewSettings";
        private const string PART_MeshSettings = "PART_MeshSettings";
        private const string PART_AssetPropertyGrid = "PART_AssetPropertyGrid";
        private const string PART_MeshTabControl = "PART_MeshTabControl";
        private const string PART_MeshTabContent = "PART_MeshTabContent";

#if FROSTY_DEVELOPER
        private const string PART_RenderDocButton = "PART_RenderDocButton";
#endif

        private ComboBox m_lodComboBox;
        private ComboBox m_renderModeComboBox;
        private MeshSet m_meshSet;
        private Guid m_meshGuid;
        private FrostyViewport m_viewport;
        private readonly MultiMeshPreviewScreen m_screen = new MultiMeshPreviewScreen();
        private FrostyPropertyGrid m_pgDetails;
        private Button m_extractButton;
        private ComboBox m_variationsComboBox;
        private FrostyPropertyGrid m_pgPreviewSettings;
        private FrostyPropertyGrid m_pgAsset;
        private FrostyPropertyGrid m_pgMeshSettings;
        private FrostyDetachedTabControl m_meshTabContent;
        private FrostyTabControl m_meshTabControl;
#if FROSTY_DEVELOPER
        private Button m_renderDocButton;
#endif

        private bool m_firstTimeLoad = true;
        private readonly MeshSetPreviewSettings m_previewSettings = new MeshSetPreviewSettings();
        private MeshSetMeshSettings m_meshSettings = new MeshSetMeshSettings();
        private List<List<MeshSetSection>> m_shownSections;
        private List<MeshSetVariationDetails> m_variations;

        private int m_selectedPreviewIndex = 0;
        private int m_selectedVariationsIndex = 0;

        private readonly List<ShaderBlockDepot> m_shaderBlockDepots = new List<ShaderBlockDepot>();

        static FrostyMeshSetEditor()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostyMeshSetEditor), new FrameworkPropertyMetadata(typeof(FrostyMeshSetEditor)));
        }

        public FrostyMeshSetEditor()
            : base(null)
        {
            InitView();
        }

        public FrostyMeshSetEditor(ILogger inLogger)
            : base(inLogger)
        {
            InitView();
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            Loaded += FrostyMeshSetEditor_Loaded;

            m_extractButton = GetTemplateChild(PART_ExtractMaterialInfoButton) as Button;
            m_extractButton.Click += ExtractButton_Click;

            m_viewport = GetTemplateChild(PART_Renderer) as FrostyViewport;

            m_lodComboBox = GetTemplateChild(PART_LodComboBox) as ComboBox;
            m_lodComboBox.SelectionChanged += LodComboBox_SelectionChanged;

            m_renderModeComboBox = GetTemplateChild(PART_RenderModeComboBox) as ComboBox;
            m_renderModeComboBox.SelectionChanged += RenderModeComboBox_SelectionChanged;

            m_pgDetails = GetTemplateChild(PART_Details) as FrostyPropertyGrid;
            m_pgDetails.OnModified += PgDetails_OnModified;
            m_pgDetails.OnPreModified += PgDetails_OnPreModified;

            m_pgPreviewSettings = GetTemplateChild(PART_PreviewSettings) as FrostyPropertyGrid;
            m_pgPreviewSettings.OnModified += PgPreviewSettings_OnModified;

            m_pgMeshSettings = GetTemplateChild(PART_MeshSettings) as FrostyPropertyGrid;
            m_pgMeshSettings.OnPreModified += PgMeshSettings_OnPreModified;
            m_pgMeshSettings.OnModified += PgMeshSettings_OnModified;

            m_pgAsset = GetTemplateChild(PART_AssetPropertyGrid) as FrostyPropertyGrid;
            m_pgAsset.OnModified += PgAsset_OnModified;

            m_variationsComboBox = GetTemplateChild(PART_VariationComboBox) as ComboBox;
            m_variationsComboBox.SelectionChanged += VariationsComboBox_SelectionChanged;
            ((UIElement)GetTemplateChild("PART_VariationTiles")).PreviewMouseLeftButtonUp += Tiles_PreviewMouseLeftButtonUp;

            m_meshTabContent = GetTemplateChild(PART_MeshTabContent) as FrostyDetachedTabControl;
            m_meshTabControl = GetTemplateChild(PART_MeshTabControl) as FrostyTabControl;

            m_meshTabContent.HeaderControl = m_meshTabControl;

#if FROSTY_DEVELOPER
            m_renderDocButton = GetTemplateChild(PART_RenderDocButton) as Button;
            m_renderDocButton.Click += RenderDocButton_Click;
#endif

            m_viewport.Screen = m_screen;
        }

        private void PgMeshSettings_OnModified(object sender, ItemModifiedEventArgs e)
        {
            if (e.Item.Path.Contains("Sections"))
            {
                int lodIdx = GetArrayIndexFromPath("Lods", e.Item.Path);
                int sectionIdx = GetArrayIndexFromPath("Sections", e.Item.Path);

                // [Editor fix] by the section itself, the preview counts them in its own way
                MeshSectionRow row = FindSection(lodIdx, sectionIdx);
                if (row != null && e.Item.Name == "Highlight")
                {
                    m_screen.SetMeshSectionSelected(0, lodIdx, row.Section, (bool)e.NewValue);
                    row.Refresh();
                }
                else if (row != null && e.Item.Name == "Visible")
                {
                    m_screen.SetMeshSectionVisible(0, lodIdx, row.Section, (bool)e.NewValue);
                    row.Refresh();
                }
            }
        }

        private void PgMeshSettings_OnPreModified(object sender, ItemPreModifiedEventArgs e)
        {
            if (e.Item.Path.EndsWith("Sections") || e.Item.Path.EndsWith("Lods"))
            {
                e.Ignore = true;
            }
        }

        private void PgAsset_OnModified(object sender, ItemModifiedEventArgs e)
        {
            if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII))
            {
                if (e.Item.Path.Contains("BoolParameters") || e.Item.Path.Contains("VectorParameters") || e.Item.Path.Contains("TextureParameters") || e.Item.Path.Contains("ConditionalParameters"))
                {
                    dynamic ebxData = RootObject;

                    foreach (ShaderBlockDepot sbd in m_shaderBlockDepots)
                    {
                        for (int lodIndex = 0; lodIndex < m_meshSet.Lods.Count; lodIndex++)
                        {
                            MeshSetLod lod = m_meshSet.Lods[lodIndex];
                            ShaderBlockEntry sbe = sbd.GetSectionEntry(lodIndex);

                            int index = 0;
                            foreach (MeshSetSection section in lod.Sections)
                            {
                                dynamic material = ebxData.Materials[section.MaterialId].Internal;
                                ShaderPersistentParamDbBlock texturesBlock = sbe.GetTextureParams(index);
                                ShaderPersistentParamDbBlock paramsBlock = sbe.GetParams(index);
                                index++;

                                foreach (dynamic param in material.Shader.BoolParameters)
                                {
                                    string paramName = param.ParameterName;
                                    bool value = param.Value;

                                    paramsBlock.SetParameterValue(paramName, value);
                                }
                                foreach (dynamic param in material.Shader.VectorParameters)
                                {
                                    string paramName = param.ParameterName;
                                    dynamic vec = param.Value;

                                    paramsBlock.SetParameterValue(paramName, new float[] { vec.x, vec.y, vec.z, vec.w });
                                }
                                foreach (dynamic param in material.Shader.ConditionalParameters)
                                {
                                    string value = param.Value;
                                    PointerRef assetRef = param.ConditionalAsset;

                                    if (assetRef.Type == PointerRefType.External)
                                    {
                                        EbxAsset asset = App.AssetManager.GetEbx(App.AssetManager.GetEbxEntry(assetRef.External.FileGuid));
                                        dynamic conditionalAsset = asset.RootObject;

                                        string conditionName = conditionalAsset.ConditionName;
                                        byte idx = (byte)conditionalAsset.Branches.IndexOf(value);

                                        paramsBlock.SetParameterValue(conditionName, idx);
                                    }
                                }
                                foreach (dynamic param in material.Shader.TextureParameters)
                                {
                                    string paramName = param.ParameterName;
                                    PointerRef value = param.Value;

                                    texturesBlock.SetParameterValue(paramName, value.External.ClassGuid);
                                }

                                texturesBlock.IsModified = true;
                                paramsBlock.IsModified = true;
                            }
                        }

                        ulong resRid = ((dynamic)RootObject).MeshSetResource;
                        ResAssetEntry resEntry = App.AssetManager.GetResEntry(resRid);

                        App.AssetManager.ModifyRes(sbd.ResourceId, sbd);
                        AssetEntry.LinkAsset(resEntry);
                    }
                }
            }
        }

        private void PgDetails_OnPreModified(object sender, ItemPreModifiedEventArgs e)
        {
            if (!e.Item.Path.Contains("Preview"))
            {
                e.Ignore = true;
            }
        }

        public override List<ToolbarItem> RegisterToolbarItems()
        {
            List<ToolbarItem> toolbarItems = base.RegisterToolbarItems();
            toolbarItems.Add(new ToolbarItem("Export", "Export MeshSet", "FrostyEditor;component/Images/Export.png", new RelayCommand((object state) => { ExportButton_Click(this, new RoutedEventArgs()); })));
            toolbarItems.Add(new ToolbarItem("Import", "Import MeshSet", "FrostyEditor;component/Images/Import.png", new RelayCommand((object state) => { ImportButton_Click(this, new RoutedEventArgs()); }), IsNotReadOnly));

            return toolbarItems;
        }

#if FROSTY_DEVELOPER
        private void RenderDocButton_Click(object sender, RoutedEventArgs e)
        {
            // begin frame capture on the next frame
            m_screen.CaptureNextFrame();
        }
#endif

        private int GetArrayIndexFromPath(string arrayName, string path)
        {
            int idx = path.IndexOf(arrayName + ".", StringComparison.Ordinal);

            if (idx == -1)
            {
                return -1;
            }

            path = path.Substring(idx + arrayName.Length + 1);
            path = path.Substring(0, path.IndexOf(']')).Trim('[', ']');

            return int.Parse(path);
        }

        private void PgPreviewSettings_OnModified(object sender, ItemModifiedEventArgs e)
        {
            if (e.Item.Name.Contains("SunPosition"))
            {
                m_screen.SunPosition = SharpDXUtils.FromVec3(m_previewSettings.SunPosition);
            }
            else if (e.Item.Name.Contains("SunIntensity"))
            {
                m_screen.SunIntensity = m_previewSettings.SunIntensity;
            }
            else if (e.Item.Name.Contains("SunAngularRadius"))
            {
                m_screen.SunAngularRadius = m_previewSettings.SunAngularRadius;
            }
#if FROSTY_DEVELOPER
            else if (e.Item.Name.Contains("EV100"))
            {
                m_screen.MinEV100 = m_previewSettings.MinEV100;
                m_screen.MaxEV100 = m_previewSettings.MaxEV100;
            }
            else if (e.Item.Path.Contains("Animation"))
            {
                m_screen.SetAnimation(LoadAnim(m_previewSettings.Animation));
            }
            else if (e.Item.Name.Contains("iDepthBias") || e.Item.Name.Contains("fSlopeScaledDepthBias") || e.Item.Name.Contains("fDistanceBiasMin") || e.Item.Name.Contains("fDistanceBiasFactor") || e.Item.Name.Contains("fDistanceBiasThreshold") || e.Item.Name.Contains("fDistanceBiasPower"))
            {
                m_screen.iDepthBias = m_previewSettings.iDepthBias;
                m_screen.fSlopeScaledDepthBias = m_previewSettings.fSlopeScaledDepthBias;
                m_screen.fDistanceBiasMin = m_previewSettings.fDistanceBiasMin;
                m_screen.fDistanceBiasFactor = m_previewSettings.fDistanceBiasFactor;
                m_screen.fDistanceBiasThreshold = m_previewSettings.fDistanceBiasThreshold;
                m_screen.fDistanceBiasPower = m_previewSettings.fDistanceBiasPower;
            }
#endif
            else if (e.Item.Name.Contains("CameraSpeedMultiplier"))
            {
                m_screen.CameraSpeed = m_previewSettings.CameraSpeedMultiplier;
                ShowCameraSpeed();
                KeepCameraSpeed();
            }
            else if (e.Item.Name.Contains("ColorLookupTable"))
            {
                EbxAssetEntry entry = App.AssetManager.GetEbxEntry(m_previewSettings.ColorLookupTable.External.FileGuid);
                m_screen.SetLookupTableTexture(entry);
            }
            else if (e.Item.Path.Contains("PreviewLights"))
            {
                string path = e.Item.Path;
                int idx = GetArrayIndexFromPath("PreviewLights", path);
                PreviewLightData lightEntity = null;

                if (e.OldValue == null)
                {
                    // new light
                    lightEntity = e.NewValue as PreviewLightData;
                }
                else if (e.NewValue == null)
                {
                    // light being removed
                    lightEntity = e.OldValue as PreviewLightData;
                    m_screen.RemoveLight(lightEntity.LightId);
                    return;
                }
                else if (e.NewValue is List<PreviewLightData> list)
                {
                    if (list.Count == 0)
                    {
                        m_screen.ClearLights();
                        return;
                    }
                }
                else
                {
                    if (idx == -1)
                    {
                        return;
                    }

                    lightEntity = m_previewSettings.PreviewLights[idx];
                }

                Matrix transform = SharpDXUtils.FromLinearTransform(lightEntity.Transform);
                Vector3 color = SharpDXUtils.FromVec3(lightEntity.Color);

                if (lightEntity.LightId == -1)
                {
                    // add new light to renderer
                    lightEntity.LightId = m_screen.AddLight(LightRenderType.Sphere, transform, color, lightEntity.Intensity, lightEntity.AttenuationRadius, lightEntity.SphereRadius);
                }
                else
                {
                    // modify existing light
                    m_screen.ModifyLight(lightEntity.LightId, transform, color, lightEntity.Intensity, lightEntity.AttenuationRadius, lightEntity.SphereRadius);
                }
            }
            else if (e.Item.Name == "LightProbeTexture")
            {
                EbxAssetEntry entry = App.AssetManager.GetEbxEntry(m_previewSettings.LightProbeTexture.External.FileGuid);
                m_screen.SetDistantLightProbeTexture(entry);
            }
            else if (e.Item.Name == "LightProbeIntensity")
            {
                m_screen.LightProbeIntensity = m_previewSettings.LightProbeIntensity;
            }
            else if (e.Item.Name == "PreviewMeshes")
            {
                if (e.NewValue == null)
                {
                    // mesh being removed
                    PreviewMeshData meshData = e.OldValue as PreviewMeshData;
                    if (meshData.MeshId != -1)
                    {
                        m_screen.RemoveMesh(meshData.MeshId);
                    }
                }
                else if (e.NewValue is List<PreviewMeshData> list)
                {
                    if (list.Count == 0)
                    {
                        m_screen.ClearMeshes();
                    }
                }
            }
            else
            {
                string path = e.Item.Path;
                int idx = GetArrayIndexFromPath("PreviewMeshes", path);

                if (idx == -1)
                {
                    return;
                }

                PreviewMeshData meshData = m_previewSettings.PreviewMeshes[idx];
                if (e.Item.Name == "Mesh")
                {
                    if (meshData.MeshId != -1)
                    {
                        // remove old mesh
                        m_screen.RemoveMesh(meshData.MeshId);
                        meshData.MeshId = -1;
                    }

                    // load new mesh if specified
                    if (meshData.Mesh.Type != PointerRefType.Null)
                    {
                        // [Editor fix] a mesh without its data closed the Editor
                        try
                        {
                            AddPreviewMesh(meshData);
                        }
                        catch (Exception ex)
                        {
                            logger.LogWarning("{0} can't be shown: {1}", GetPreviewMeshName(meshData), ex.Message.TrimEnd('.'));
                            App.NotificationManager.Show("That mesh can't be shown, the log says why");
                        }
                    }
                }
                else if (e.Item.Name == "Variation")
                {
                    // load variation
                    if (meshData.MeshId != -1)
                    {
                        m_screen.LoadMaterials(meshData.MeshId, new MeshMaterialCollection(meshData.Asset, meshData.Variation));
                    }
                }
                else if (e.Item.Path.Contains("Transform"))
                {
                    // change transform
                    if (meshData.MeshId != -1)
                    {
                        Matrix transform = SharpDXUtils.FromLinearTransform(meshData.Transform);
                        m_screen.SetTransform(meshData.MeshId, /*Matrix.Scaling(1, 1, -1) **/ transform);
                    }
                }
            }
        }

        private void AddPreviewMesh(PreviewMeshData meshData)
        {
            EbxAssetEntry ebxEntry = App.AssetManager.GetEbxEntry(meshData.Mesh.External.FileGuid);
            meshData.Asset = App.AssetManager.GetEbx(ebxEntry);

            ulong resRid = ((dynamic)meshData.Asset.RootObject).MeshSetResource;
            MeshSet previewMeshSet = LoadRes<MeshSet>(resRid);
            Matrix transform = SharpDXUtils.FromLinearTransform(meshData.Transform);

            // add to renderer
            meshData.MeshId = m_screen.AddMesh(previewMeshSet, new MeshMaterialCollection(meshData.Asset, meshData.Variation), /*Matrix.Scaling(1, 1, -1) **/ transform, LoadPose(ebxEntry.Filename, meshData.Asset));
        }

        private string GetPreviewMeshName(PreviewMeshData meshData)
        {
            return App.AssetManager.GetEbxEntry(meshData.Mesh.External.FileGuid)?.Name ?? "An additional mesh";
        }

        private void VariationsComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            m_selectedVariationsIndex = m_variationsComboBox.SelectedIndex;
            MeshSetVariationDetails variation = m_variations[m_selectedVariationsIndex];
            m_pgDetails.SetClass(variation);
            ShowPickedVariation();
        }

        private void ExtractButton_Click(object sender, RoutedEventArgs e)
        {
            FrostySaveFileDialog sfd = new FrostySaveFileDialog("Save material info", "*.xml (XML Files)|*.xml", "MaterialInfo");
            if (sfd.ShowDialog() == true)
            {
                MeshMaterialCollection materials = GetVariation(m_selectedPreviewIndex);
                FrostyTaskWindow.Show("Extracting Material Info", "", (task) =>
                {
                    using (NativeWriter writer = new NativeWriter(new FileStream(sfd.FileName, FileMode.Create)))
                    {
                        // [Editor fix] one root around all shaders and matching tags, or no program can read the file
                        writer.WriteLine("<shaders>");
                        int index = -1;
                        foreach (MeshMaterial material in materials)
                        {
                            index++;
                            MeshSetSection section = m_meshSet.Lods.SelectMany((MeshSetLod l) => l.Sections).FirstOrDefault((MeshSetSection a) => a.MaterialId == index);
                            if (section == null)
                            {
                                continue;
                            }

                            EbxAssetEntry shaderEntry = App.AssetManager.GetEbxEntry(material.Shader.External.FileGuid);
                            if (shaderEntry == null)
                            {
                                continue;
                            }

                            writer.WriteLine("<!-- " + shaderEntry.Name + " -->");
                            writer.WriteLine("<shader profile=\"" + ProfilesLibrary.ProfileName + "\">");
                            writer.WriteLine("\t<permutations>");
                            writer.WriteLine("\t\t<permutation>");
                            writer.WriteLine("\t\t\t<vertexshader>");
                            writer.WriteLine("\t\t\t\t<vertexlayout>");
                            foreach (GeometryDeclarationDesc.Element elem in section.GeometryDeclDesc[0].Elements)
                            {
                                if (elem.Usage == VertexElementUsage.Unknown)
                                {
                                    continue;
                                }

                                string line = "\t\t\t\t\t<layoutelement usage=\"" + elem.Usage + "\" format=\"" + elem.Format + "\" ";
                                if (section.GeometryDeclDesc[0].StreamCount > 1)
                                {
                                    line += "stream=\"" + elem.StreamIndex + "\"";
                                }

                                line += "/>";
                                writer.WriteLine(line);
                            }
                            writer.WriteLine("\t\t\t\t</vertexlayout>");
                            writer.WriteLine("\t\t\t</vertexshader>");
                            writer.WriteLine("\t\t\t<pixelshader>");
                            writer.WriteLine("\t\t\t\t<parameters>");
                            foreach (dynamic boolParam in material.BoolParameters)
                            {
                                string paramName = boolParam.ParameterName;
                                writer.WriteLine("\t\t\t\t\t<parameter name=\"" + paramName + "\" type=\"Bool\"/>");
                            }
                            foreach (dynamic vecParam in material.VectorParameters)
                            {
                                string paramName = vecParam.ParameterName;
                                writer.WriteLine("\t\t\t\t\t<parameter name=\"" + paramName + "\" type=\"Float4\"/>");
                            }
                            writer.WriteLine("\t\t\t\t</parameters>");
                            writer.WriteLine("\t\t\t\t<textures>");
                            foreach (dynamic texParam in material.TextureParameters)
                            {
                                string paramName = texParam.ParameterName;
                                writer.WriteLine("\t\t\t\t\t<texture name=\"" + paramName + "\" type=\"Replace\"/>");
                            }
                            writer.WriteLine("\t\t\t\t</textures>");
                            writer.WriteLine("\t\t\t</pixelshader>");
                            writer.WriteLine("\t\t</permutation>");
                            writer.WriteLine("\t</permutations>");
                            writer.WriteLine("</shader>");
                        }
                        writer.WriteLine("</shaders>");
                    }
                });
            }
        }

        private void PgDetails_OnModified(object sender, ItemModifiedEventArgs e)
        {
            if (m_pgDetails.SelectedClass is MeshSetVariationDetails variation && variation.Preview)
            {
                ShowVariation(variation);
            }
        }

        protected override void InvokeOnAssetModified()
        {
            base.InvokeOnAssetModified();
            if (m_selectedPreviewIndex != -1 && m_selectedPreviewIndex < m_variations.Count)
            {
                ShowVariation(m_variations[m_selectedPreviewIndex]);
            }
            else
            {
                UpdateCompare();
            }
        }

        private void RenderModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (m_screen == null)
            {
                return;
            }

            m_screen.RenderMode = (DebugRenderMode)m_renderModeComboBox.SelectedIndex;
        }

        private static MeshSet LoadMeshSet(dynamic root)
        {
            ulong resRid = root.MeshSetResource;
            MeshSet meshSet = LoadRes<MeshSet>(resRid);
            // not needed?
            if (ProfilesLibrary.IsLoaded(ProfileVersion.Madden19, ProfileVersion.Madden20))
            {
                meshSet.TangentSpaceCompressionType = (TangentSpaceCompressionType)root.TangentSpaceCompressionType;
            }
            return meshSet;
        }

        public override void LoadData()
        {
            m_meshSet = LoadMeshSet(RootObject);
            m_meshGuid = (App.AssetManager.GetEbxEntry(m_meshSet.FullName) ?? (EbxAssetEntry)AssetEntry).Guid;

            if (!MeshVariationDb.IsLoaded)
            {
                FrostyTaskWindow.Show("Loading Variations", "", MeshVariationDb.LoadVariations);
            }
            MeshVariationDb.LoadModifiedVariations();
            m_variations = LoadVariations();
            m_variations.Sort((MeshSetVariationDetails a, MeshSetVariationDetails b) =>
            {
                if (a.Name.Equals("Default"))
                {
                    return -1;
                }

                return b.Name.Equals("Default") ? 1 : a.Name.CompareTo(b.Name);
            });

            ReadMeshSettings();
        }

        private void FrostyMeshSetEditor_Loaded(object sender, RoutedEventArgs e)
        {
            if (m_firstTimeLoad)
            {
                if (m_shownSections == null)
                    LoadData();
                ShowMeshSettings();

                m_pgPreviewSettings.SetClass(m_previewSettings);
                m_screen.AddMesh(m_meshSet, GetVariation(m_selectedPreviewIndex), Matrix.Identity /*Matrix.Scaling(1,1,-1)*/, LoadPose(AssetEntry.Filename, asset));

                if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII))
                {
                    string path = AssetEntry.Name.ToLower();
                    foreach (ResAssetEntry resEntry in App.AssetManager.EnumerateRes(resType: (uint)ResourceType.ShaderBlockDepot))
                    {
                        if (resEntry.Name.StartsWith(path))
                        {
                            m_shaderBlockDepots.Add(App.AssetManager.GetResAs<ShaderBlockDepot>(resEntry));
                        }
                    }

                    MeshVariationDb.KeepOriginal(m_meshGuid);
                    MeshSetVariationDetails variation = m_variations[0];
                    int index = 0;

                    dynamic ebxData = RootObject;
                    foreach (PointerRef pr in ebxData.Materials)
                    {
                        dynamic material = pr.Internal;
                        if (material.Shader.TextureParameters.Count == 0)
                        {
                            MeshMaterial varMaterial = variation.MaterialCollection.Materials[index++];
                            foreach (dynamic param in varMaterial.TextureParameters)
                            {
                                material.Shader.TextureParameters.Add(param);
                            }
                        }
                    }
                }

                m_firstTimeLoad = false;
                UpdateCompare();
            }
            else
            {
                RefreshLook();
            }

            UpdateControls();
        }

        private void NameMaterials()
        {
            dynamic materials = ((dynamic)RootObject).Materials;
            foreach (MeshSetLod lod in m_meshSet.Lods)
            {
                foreach (MeshSetSection section in lod.Sections.Where(s => lod.IsSectionRenderable(s) && s.PrimitiveCount > 0))
                {
                    if (section.MaterialId < materials.Count && materials[section.MaterialId].Internal != null)
                        materials[section.MaterialId].Internal.__Id = section.Name;
                }
            }
        }

        // [Fork] after an undo of values, which also takes the names back
        public override bool ShowRestored()
        {
            // there the tab adds the textures to the materials as it opens
            if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII))
                return false;
            if (m_firstTimeLoad)
                return true;
            NameMaterials();
            RefreshValues();
            return true;
        }

        private void UpdateMeshSettings()
        {
            ReadMeshSettings();
            ShowMeshSettings();
        }

        private void ReadMeshSettings()
        {
            NameMaterials();
            MeshSetMeshSettings meshSettings = new MeshSetMeshSettings();
            dynamic materials = ((dynamic)RootObject).Materials;
            List<List<MeshSetSection>> shownSections = new List<List<MeshSetSection>>();

            foreach (MeshSetLod lod in m_meshSet.Lods)
            {
                PreviewMeshLodData lodData = new PreviewMeshLodData() { Name = lod.ShortName };
                shownSections.Add(new List<MeshSetSection>());
                foreach (MeshSetSection section in lod.Sections)
                {
                    if (lod.IsSectionRenderable(section) && section.PrimitiveCount > 0)
                    {
                        dynamic material = materials[section.MaterialId].Internal;

                        EbxAssetEntry shader = App.AssetManager.GetEbxEntry(((PointerRef)material.Shader.Shader).External.FileGuid);
                        PreviewMeshSectionData sectionData = new PreviewMeshSectionData() { Visible = !DeadSpaceMaterials.IsHiddenAtFirst(shader), MaterialId = materials[section.MaterialId], MaxBonesPerVertex = section.BonesPerVertex };
                        lodData.Sections.Add(sectionData);
                        shownSections[shownSections.Count - 1].Add(section);

                        foreach (var elem in section.GeometryDeclDesc[0].Elements)
                        {
                            if (elem.Usage >= VertexElementUsage.TexCoord0 && elem.Usage <= VertexElementUsage.TexCoord7)
                            {
                                sectionData.NumUVChannels++;
                            }
                            else if (elem.Usage >= VertexElementUsage.Color0 && elem.Usage <= VertexElementUsage.Color1)
                            {
                                sectionData.NumColorChannels++;
                            }
                            else
                            {
                                switch (elem.Usage)
                                {
                                    case VertexElementUsage.Pos:
                                    case VertexElementUsage.Normal:
                                    case VertexElementUsage.Binormal:
                                    case VertexElementUsage.BinormalSign:
                                    case VertexElementUsage.Tangent:
                                    case VertexElementUsage.TangentSpace:
                                    case VertexElementUsage.BoneIndices:
                                    case VertexElementUsage.BoneIndices2:
                                    case VertexElementUsage.BoneWeights:
                                    case VertexElementUsage.BoneWeights2:
                                    case VertexElementUsage.Unknown:
                                        break;

                                    default:
                                        sectionData.AdditionalChannels.Add(elem.Usage.ToString());
                                        break;
                                }
                            }
                        }
                    }
                }
                meshSettings.Lods.Add(lodData);
            }

            m_meshSettings = meshSettings;
            m_shownSections = shownSections;
        }

        private void ShowMeshSettings()
        {
            m_pgMeshSettings.SetClass(m_meshSettings);
            FillParts(m_shownSections);
        }

        private MeshRenderAnim LoadAnim(string name)
        {
            MeshRenderAnim anim = null;
            if (File.Exists(name))
            {
                using (NativeReader reader = new NativeReader(new FileStream(name, FileMode.Open, FileAccess.Read)))
                {
                    int frameCount = reader.ReadInt();
                    int keyFrameCount = reader.ReadInt();

                    anim = new MeshRenderAnim(frameCount);
                    Dictionary<string, MeshRenderAnim.Bone> bones = new Dictionary<string, MeshRenderAnim.Bone>();

                    for (int i = 0; i < keyFrameCount; i++)
                    {
                        int frameTime = reader.ReadInt();
                        int boneCount = reader.ReadInt();

                        for (int j = 0; j < boneCount; j++)
                        {
                            string boneName = reader.ReadNullTerminatedString().ToLower();
                            int type = reader.ReadInt();

                            if (!bones.ContainsKey(boneName))
                            {
                                bones.Add(boneName, new MeshRenderAnim.Bone() { NameHash = Fnv1.HashString(boneName) });
                            }

                            switch (type)
                            {
                                case 0x0E:
                                    {
                                        Quaternion q = new Quaternion()
                                        {
                                            X = reader.ReadFloat(),
                                            Y = reader.ReadFloat(),
                                            Z = reader.ReadFloat(),
                                            W = reader.ReadFloat()
                                        };
                                        bones[boneName].Rotations.Add(new MeshRenderAnim.Keyframe<Quaternion>() { FrameTime = frameTime, Value = q });
                                    }
                                    break;

                                case 0x0F:
                                    reader.ReadFloat();
                                    break;

                                case 0x7a2e5497:
                                    {
                                        Vector3 t = new Vector3()
                                        {
                                            X = reader.ReadFloat(),
                                            Y = reader.ReadFloat(),
                                            Z = reader.ReadFloat()
                                        };
                                        bones[boneName].Translations.Add(new MeshRenderAnim.Keyframe<Vector3>() { FrameTime = frameTime, Value = t });
                                    }
                                    break;

                                case 0x7a2e53c6:
                                    {
                                        Vector3 s = new Vector3()
                                        {
                                            X = reader.ReadFloat(),
                                            Y = reader.ReadFloat(),
                                            Z = reader.ReadFloat()
                                        };
                                        bones[boneName].Scales.Add(new MeshRenderAnim.Keyframe<Vector3>() { FrameTime = frameTime, Value = s });
                                    }
                                    break;
                            }
                        }
                    }

                    anim.AddBones(bones.Values);
                }
            }
            return anim;
        }

        private MeshRenderSkeleton LoadPose(string name, EbxAsset meshAsset)
        {
            MeshRenderSkeleton skeleton = new MeshRenderSkeleton();
            Dictionary<string, Tuple<Vector3, Vector3, Quaternion>> facePose = new Dictionary<string, Tuple<Vector3, Vector3, Quaternion>>();

            if (File.Exists("Faces/" + name + ".bin"))
            {
                string skeletonName = "";
                using (NativeReader poseReader = new NativeReader(new FileStream("Faces/" + name + ".bin", FileMode.Open, FileAccess.Read)))
                {
                    byte b = poseReader.ReadByte();
                    if (b == 0x00)
                    {
                        skeletonName = poseReader.ReadNullTerminatedString();
                    }
                    else
                    {
                        poseReader.Position--;
                    }

                    while (poseReader.Position < poseReader.Length)
                    {
                        string str = poseReader.ReadNullTerminatedString().ToLower();
                        uint type = poseReader.ReadUInt();

                        Quaternion q = new Quaternion(0, 0, 0, float.MaxValue);
                        Vector3 v = new Vector3(float.MaxValue, 0, 0);
                        Vector3 s = new Vector3(float.MaxValue, 0, 0);

                        if (!facePose.ContainsKey(str))
                        {
                            facePose.Add(str, new Tuple<Vector3, Vector3, Quaternion>(s, v, q));
                        }

                        if (type == 0xE)
                        {
                            q.X = poseReader.ReadFloat();
                            q.Y = poseReader.ReadFloat();
                            q.Z = poseReader.ReadFloat();
                            q.W = poseReader.ReadFloat();
                            facePose[str] = new Tuple<Vector3, Vector3, Quaternion>(facePose[str].Item1, facePose[str].Item2, q);
                        }
                        else if (type == 0x7a2e5497)
                        {
                            v.X = poseReader.ReadFloat();
                            v.Y = poseReader.ReadFloat();
                            v.Z = poseReader.ReadFloat();
                            facePose[str] = new Tuple<Vector3, Vector3, Quaternion>(facePose[str].Item1, v, facePose[str].Item3);
                        }
                        else if (type == 0x7a2e53c6)
                        {
                            s.X = poseReader.ReadFloat();
                            s.Y = poseReader.ReadFloat();
                            s.Z = poseReader.ReadFloat();
                            facePose[str] = new Tuple<Vector3, Vector3, Quaternion>(s, facePose[str].Item2, facePose[str].Item3);
                        }
                    }
                }

                if (skeletonName == "")
                {
                    switch (ProfilesLibrary.DataVersion)
                    {
                        case (int)ProfileVersion.StarWarsBattlefrontII: skeletonName = "Characters/Rigs/Humanoids/Walrus_HumanMale"; break;
                        case (int)ProfileVersion.Battlefield5: skeletonName = "Characters/skeletons/1P_MaleSoldier_FB"; break;
                        case (int)ProfileVersion.StarWarsBattlefront: skeletonName = "Animations/Rigs/Humanoids/HumanMale"; break;
                        case (int)ProfileVersion.MirrorsEdgeCatalyst: skeletonName = "Characters/Skeletons/Skeleton_Female"; break;
                        case (int)ProfileVersion.MassEffectAndromeda: skeletonName = "Game/characters/_Skeletons/bHMF_skeleton"; break;
                        case (int)ProfileVersion.Battlefield1: skeletonName = "Characters/skeletons/Character/3pAntSkeleton"; break;
                        case (int)ProfileVersion.Anthem: skeletonName = "Animation/HMM/HMM_Skeleton"; break;
                        case (int)ProfileVersion.DragonAgeInquisition: skeletonName = "DA3/Animation/Humanoid/Human/AdultMale/hm_skeleton"; break;
                        case (int)ProfileVersion.DragonAgeTheVeilguard: skeletonName = "TechAnim/Rigs/RGZ/RGZ_skeleton"; break;
                    }
                }

                if (skeletonName != "")
                {
                    EbxAssetEntry skeletonAssetEntry = App.AssetManager.GetEbxEntry(skeletonName);
                    dynamic skeletonAsset = App.AssetManager.GetEbx(skeletonAssetEntry).RootObject;
                    dynamic boneNames = skeletonAsset.BoneNames;
                    dynamic pose = skeletonAsset.ModelPose;
                    dynamic localPose = skeletonAsset.LocalPose;

                    for (int boneIdx = 0; boneIdx < boneNames.Count; boneIdx++)
                    {
                        string boneName = boneNames[boneIdx];
                        if (ProfilesLibrary.IsLoaded(ProfileVersion.MassEffectAndromeda))
                        {
                            boneName = Murmur2.HashString64(boneName, 0x4eb23).ToString("X16");
                        }

                        boneName = boneName.ToLower();
                        Matrix boneMatrix = SharpDXUtils.FromLinearTransform(localPose[boneIdx]);

                        if (facePose.ContainsKey(boneName))
                        {
                            Vector3 scale = Vector3.One;
                            Vector3 trans = boneMatrix.TranslationVector;
                            Quaternion rot = Quaternion.RotationMatrix(boneMatrix);
                            Vector3 euler = Vector3.Zero;

                            boneMatrix.Decompose(out scale, out rot, out trans);
                            euler = SharpDXUtils.ExtractEulerAngles(boneMatrix);

                            if (facePose[boneName].Item1.X < float.MaxValue)
                            {
                                scale = facePose[boneName].Item1;
                            }

                            if (facePose[boneName].Item2.X < float.MaxValue)
                            {
                                trans = facePose[boneName].Item2;
                            }

                            if (facePose[boneName].Item3.W < float.MaxValue)
                            {
                                rot = facePose[boneName].Item3;
                            }

                            boneMatrix = Matrix.Scaling(scale) * Matrix.RotationQuaternion(rot) * Matrix.Translation(trans);
                        }

                        Matrix mp = SharpDXUtils.FromLinearTransform(pose[boneIdx]);
                        mp.Invert();

                        boneName = boneNames[boneIdx];
                        boneName = boneName.ToLower();

                        skeleton.AddBone(new MeshRenderSkeleton.Bone()
                        {
                            NameHash = Fnv1.HashString(boneName),
                            ModelPose = mp,
                            LocalPose = boneMatrix,
                            ParentBoneId = skeletonAsset.Hierarchy[boneIdx]
                        });
                    }

                    if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII, ProfileVersion.StarWarsSquadrons))
                    {
                        if (TypeLibrary.IsSubClassOf(meshAsset.RootObject, "SkinnedMeshAsset"))
                        {
                            int boneId = 0;

                            // SWBF2 procedural animation bones
                            foreach (dynamic bone in ((dynamic)meshAsset.RootObject).SkinnedProceduralAnimation.Bones)
                            {
                                Matrix mp = SharpDXUtils.FromLinearTransform(bone.LocalPose);
                                Matrix boneMatrix = SharpDXUtils.FromLinearTransform(bone.Pose);
                                mp.Invert();

                                skeleton.AddBone(new MeshRenderSkeleton.Bone()
                                {
                                    NameHash = Fnv1.HashString("PROC_" + boneId++),
                                    ModelPose = mp,
                                    LocalPose = boneMatrix,
                                    ParentBoneId = bone.ParentIndex,
                                    IsProcedural = true
                                });
                            }

                            foreach (dynamic rootPose in ((dynamic)meshAsset.RootObject).SkinnedProceduralAnimation.RootPoses)
                            {
                                int index = rootPose.Index;
                                Matrix mp = SharpDXUtils.FromLinearTransform(rootPose.LocalPose);
                                mp.Invert();

                                skeleton.UpdateBone(index, modelPose: mp);
                            }

#if FROSTY_DEVELOPER
                            foreach (dynamic expression in ((dynamic)meshAsset.RootObject).SkinnedProceduralAnimation.Expressions)
                            {


                                EbxAssetEntry exprEntry = App.AssetManager.GetEbxEntry(expression.Graph.External.FileGuid);
                                if (exprEntry.Filename == "RollBone")
                                {
                                    int matrix1 = -1;
                                    int matrix2 = -1;
                                    int matrix3 = -1;
                                    Vector3 v1 = new Vector3(1, 1, 1);
                                    float f1 = 0.0f;

                                    List<dynamic> runtimeParams = new List<dynamic>();
                                    runtimeParams.AddRange(expression.RuntimeParameters);

                                    dynamic param = runtimeParams.Find((dynamic a) => a.NodeHash == 242850164);
                                    matrix1 = param.IntValue;

                                    param = runtimeParams.Find((dynamic a) => a.NodeHash == -1508053196);
                                    matrix2 = param.IntValue;

                                    param = runtimeParams.Find((dynamic a) => a.NodeHash == -72088988);
                                    matrix3 = param.IntValue;

                                    param = runtimeParams.Find((dynamic a) => a.NodeHash == -612073924);
                                    v1.X = param.FloatValue;

                                    param = runtimeParams.Find((dynamic a) => a.NodeHash == -300227826);
                                    v1.Y = param.FloatValue;

                                    param = runtimeParams.Find((dynamic a) => a.NodeHash == 1831777758);
                                    v1.Z = param.FloatValue;

                                    param = runtimeParams.Find((dynamic a) => a.NodeHash == -382567928);
                                    f1 = param.FloatValue;

                                    MeshRenderSkeleton.TestRollBoneExpression expr = new MeshRenderSkeleton.TestRollBoneExpression(
                                        new MeshRenderSkeleton.ExpressionValue<Vector3>(v1),
                                        new MeshRenderSkeleton.ExpressionValue<float>(f1),
                                        new MeshRenderSkeleton.BoneQueryExpressionValue(skeleton, matrix1),
                                        new MeshRenderSkeleton.BoneQueryExpressionValue(skeleton, matrix2),
                                        new MeshRenderSkeleton.BoneQueryExpressionValue(skeleton, matrix3)
                                    );
                                    skeleton.AddExpression(skeleton.BoneCount + expression.BoneIndices[0], expr);
                                }
                            }
#endif
                        }
                    }
                }
            }

            return skeleton;
        }

        private void UpdateControls()
        {
            m_lodComboBox.Items.Clear();
            for (int i = 0; i < m_meshSet.Lods.Count; i++)
            {
                m_lodComboBox.Items.Add(i);
            }

            m_lodComboBox.SelectedIndex = 0;

            m_variationsComboBox.ItemsSource = m_variations;
            m_variationsComboBox.SelectedIndex = m_selectedVariationsIndex;
            FillVariations();
        }

        private MeshMaterialCollection GetVariation(int index)
        {
            if (index >= m_variations.Count)
            {
                return null;
            }

            return GetVariation(m_variations[index]);
        }

        private MeshMaterialCollection GetVariation(MeshSetVariationDetails variation)
        {
            int newSelectedIndex = -1;
            int i = 0;

            foreach (object objClass in m_variations)
            {
                if (i == m_selectedPreviewIndex && objClass != variation)
                {
                    MeshSetVariationDetails mvd = objClass as MeshSetVariationDetails;
                    mvd.Preview = false;
                }
                if (objClass == variation)
                {
                    newSelectedIndex = i;
                }
                i++;
            }

            m_selectedPreviewIndex = newSelectedIndex;
            MarkPreviewed();
            shownDetails = variation;
            shownMaterials = new MeshMaterialCollection(asset, variation.Variation);
            return shownMaterials;
        }

        private List<MeshSetVariationDetails> LoadVariations()
        {
            dynamic ebxData = RootObject;
            MeshVariationDbEntry mvEntry = MeshVariationDb.GetVariations((AssetEntry as EbxAssetEntry).Guid);

            if (mvEntry != null)
            {
                // [Editor fix] this was kept for the next project, where a variation of the last one closed the Editor
                Dictionary<uint, EbxAssetEntry> objectVariations = new Dictionary<uint, EbxAssetEntry>();
                foreach (EbxAssetEntry varEntry in App.AssetManager.EnumerateEbx(type: "ObjectVariation"))
                {
                    objectVariations[(uint)Fnv1.HashString(varEntry.Name.ToLower())] = varEntry;
                }

                List<MeshSetVariationDetails> detailsList = new List<MeshSetVariationDetails>();

                List<MeshVariation> mVariations = mvEntry.Variations.Values.ToList();
                mVariations.Sort((MeshVariation a, MeshVariation b) => { return a.AssetNameHash.CompareTo(b.AssetNameHash); });

                foreach (MeshVariation mv in mVariations)
                {
                    MeshSetVariationDetails variationDetails = new MeshSetVariationDetails { Name = "Default" };

                    if (objectVariations.TryGetValue(mv.AssetNameHash, out EbxAssetEntry objectVariation))
                    {
                        EbxAsset asset = null;
                        try
                        {
                            asset = App.AssetManager.GetEbx(objectVariation);
                        }
                        catch (Exception ex)
                        {
                            FrostySdk.DiagnosticLog.Detail("Read " + objectVariation.Name + ": " + ex);
                        }
                        if (asset?.IsValid != true)
                        {
                            logger.LogWarning("{0} can't be read, so it's left out of the variations", objectVariation.Name);
                            continue;
                        }
                        AssetClassGuid guid = ((dynamic)asset.RootObject).GetInstanceGuid();

                        variationDetails.Name = objectVariation.Filename;
                        variationDetails.Variation = new PointerRef(new EbxImportReference()
                        {
                            FileGuid = objectVariation.Guid,
                            ClassGuid = guid.ExportedGuid
                        });
                    }
                    else if (mv.AssetNameHash != 0)
                    {
                        continue;
                    }

                    for (int i = 0; i < ebxData.Materials.Count; i++)
                    {
                        dynamic material = ebxData.Materials[i].Internal;
                        AssetClassGuid guid = material.GetInstanceGuid();

                        // null when the variation list doesn't have this material
                        MeshVariationMaterial varMaterial = mv.GetMaterial(guid.ExportedGuid);
                        MeshSetMaterialDetails details = new MeshSetMaterialDetails();
                        variationDetails.MaterialCollection = new MeshMaterialCollection.Container(new MeshMaterialCollection(asset, varMaterial == null ? new PointerRef() : new PointerRef(varMaterial.MaterialVariationAssetGuid)));
                    }

                    foreach (Tuple<EbxImportReference, int> dbEntries in mv.DbLocations)
                    {
                        variationDetails.MeshVariationDbs.Add(new MeshSetVariationEntryDetails()
                        {
                            VariationDb = new PointerRef(dbEntries.Item1),
                            Index = dbEntries.Item2
                        });
                    }

                    detailsList.Add(variationDetails);
                    if (detailsList.Count == 1)
                    {
                        variationDetails.Preview = true;
                    }
                }

                if (detailsList.Count > 0)
                    return detailsList;
            }

            MeshSetVariationDetails defaultDetails = new MeshSetVariationDetails { Name = "Default", Preview = true };

            for (int i = 0; i < ebxData.Materials.Count; i++)
            {
                dynamic material = ebxData.Materials[i].Internal;
                if (material == null)
                {
                    continue;
                }

                MeshSetMaterialDetails details = new MeshSetMaterialDetails();
                defaultDetails.MaterialCollection = new MeshMaterialCollection.Container(new MeshMaterialCollection(asset, new PointerRef()));
            }

            return new List<MeshSetVariationDetails> { defaultDetails };
        }

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            m_viewport.SetPaused(true);

            MeshExportSettings settings = (AssetEntry.Type == "SkinnedMeshAsset")
                ? new SkinnedMeshExportSettings()
                : new MeshExportSettings();

            // load settings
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
                exportSettings.SkeletonAsset = DaiSkeletonPicker.Pick(AssetEntry.Name, skeleton);
            }

            // show settings box
            if (FrostyImportExportBox.Show<MeshExportSettings>("Mesh Export Settings", FrostyImportExportType.Export, settings) == MessageBoxResult.OK)
            {
                string filter = "*.fbx (FBX Binary File)|*.fbx|*.fbx (FBX ASCII File)|*.fbx";
                if (!(settings is SkinnedMeshExportSettings) || ((SkinnedMeshExportSettings)settings).SkeletonAsset == "")
                {
                    filter += "|*.obj (OBJ File)|*.obj";
                }

                FrostySaveFileDialog sfd = new FrostySaveFileDialog("Save MeshSet", filter, "Mesh", AssetEntry.Filename);
                if (sfd.ShowDialog())
                {
                    if (m_meshSet.Type == MeshType.MeshType_Skinned)
                    {
                        skeleton = ((SkinnedMeshExportSettings)settings).SkeletonAsset;
                    }

                    EbxAssetEntry entry = App.AssetManager.GetEbxEntry(((dynamic)RootObject).Name);

                    List<MeshSet> meshSets = new List<MeshSet> { m_meshSet };

                    if (settings.ExportAdditionalMeshes)
                    {
                        // collect all additional meshes added to the viewport
                        foreach (var previewMesh in m_previewSettings.PreviewMeshes)
                        {
                            MeshSet mesh = m_screen.GetMesh(previewMesh.MeshId);
                            if (mesh != null)
                                meshSets.Add(mesh);
                            else if (previewMesh.Mesh.Type == PointerRefType.External)
                                logger.LogWarning("{0} isn't in the preview, so it isn't in the exported file. Clear it under Additional Meshes and pick it again.", GetPreviewMeshName(previewMesh));
                        }
                    }

                    // fbx/obj exporting
                    string[] fileTypes = new string[] { "binary", "ascii", "obj" };
                    FrostyTaskWindow.Show("Exporting MeshSet", "", (task) =>
                    {
                        FBXExporter exporter = new FBXExporter(task);
                        exporter.ExportFBX(RootObject, sfd.FileName, settings.Version.ToString().Replace("FBX_", ""), settings.Scale.ToString(), settings.FlattenHierarchy, settings.ExportSingleLod, settings.ExportNonRenderable, skeleton, fileTypes[sfd.FilterIndex - 1], meshSets.ToArray());
                    });

                    if (!FrostyTaskWindow.LastTaskFailed)
                    {
                        logger.Log("Exported {0} to {1}", entry.Name, sfd.FileName);
                        if (m_meshSet.Type == MeshType.MeshType_Skinned)
                        {
                            ResAssetEntry meshRes = App.AssetManager.GetResEntry(((dynamic)RootObject).MeshSetResource);
                            DavSkeletonCheck.WarnExport(logger, skeleton, DavSkeletonCheck.GameBones(meshRes, m_meshSet), meshRes.HasModifiedData);
                        }
                    }

                    // save settings
                    Config.Add("MeshSetExportVersion", settings.Version.ToString(), ConfigScope.Game);
                    Config.Add("MeshSetExportScale", settings.Scale.ToString(), ConfigScope.Game);
                    Config.Add("MeshSetExportFlattenHierarchy", settings.FlattenHierarchy, ConfigScope.Game);
                    Config.Add("MeshSetExportExportSingleLod", settings.ExportSingleLod, ConfigScope.Game);
                    Config.Add("MeshSetExportExportAdditionalMeshes", settings.ExportAdditionalMeshes, ConfigScope.Game);
                    Config.Add("MeshSetExportExportNonRenderable", settings.ExportNonRenderable, ConfigScope.Game);

                    if (settings is SkinnedMeshExportSettings meshExportSettings)
                    {
                        Config.Add("MeshSetExportSkeleton", meshExportSettings.SkeletonAsset, ConfigScope.Game);
                    }

                    Config.Save();
                }
            }

            m_viewport.SetPaused(false);
        }

        private static string MovedWeightsText(List<string[]> folded)
        {
            // the part and its shadow usually get the same change, so they share one entry
            List<string> entries = folded.GroupBy(f => f[0] + "\n" + f[2])
                .Select(g => g.First()[0] + ", " + string.Join(" and ", g.Select(f => f[1])) + ":\r\n    " + g.First()[2]).ToList();
            string list = string.Join("\r\n", entries.Take(6));
            if (entries.Count > 6)
            {
                list += "\r\nand " + (entries.Count - 6) + " more, see the Log";
            }
            return "Some parts use more than 63 bones and the game's mesh has no empty part to split them into. As a last resort the Editor can move the weights of their least used bones onto the bones next to them:\r\n\r\n" + list
                + "\r\n\r\nYes: the weights are moved. Those spots may bend a little differently and could glitch in game, so check them in game. LOD 0 is the closest view, higher numbers are farther away."
                + "\r\n\r\nNo: nothing is moved. Those parts keep more than 63 bones and can stretch or shoot out into spikes in game until you fix them in Blender."
                + "\r\n\r\nMove the weights?";
        }

        private static string CouldNotFixText(List<string> unfixed, bool declined)
        {
            string list = string.Join("\r\n", unfixed.Take(6));
            if (unfixed.Count > 6)
            {
                list += "\r\nand " + (unfixed.Count - 6) + " more, see the Log";
            }
            return (declined ? "The mesh was imported without moving bone weights." : "The mesh was imported, but the Editor couldn't fix all of it.")
                + " These still use more than 63 bones and can stretch or shoot out into spikes in game:\r\n\r\n" + list
                + "\r\n\r\nTo fix it in Blender, do one of these and import again:\r\n- Use fewer bones in that part. The bones named above are the ones it uses least, so removing their weights changes the least.\r\n- Split that part over more of the mesh's materials, so each one uses 63 bones or fewer."
                + "\r\n\r\nIf you leave it, the Mod Manager's 'Fix Stretched Mod Outfits' setting still fixes it for players who keep it on.";
        }

        private static string FixesOffWarning(int off)
        {
            string text = off == 3 ? "'Don't Fix Stretched Shadows' and 'Don't Fix Exploding Outfits' are ticked."
                : off == 1 ? "'Don't Fix Stretched Shadows' is ticked." : "'Don't Fix Exploding Outfits' is ticked.";
            if ((off & 1) != 0)
            {
                text += "\r\n\r\nThe shadow is imported in one piece. If the whole outfit uses more than 63 bones, its shadow can stretch out in game.";
            }
            if ((off & 2) != 0)
            {
                text += "\r\n\r\nEach part is imported as it is. If a part uses more than 63 bones, it can shoot out into long spikes in game.";
            }
            return text + "\r\n\r\nTick only if you've already taken care of that in Blender. If you're not sure, click No and untick, and the Editor tries to fix it for you.\r\n\r\nImport anyway?";
        }

        private static string FixesOffWarningVeilguard(int off)
        {
            List<string> boxes = new List<string>();
            if ((off & 1) != 0)
            {
                boxes.Add("'Don't Fix Stretched Shadows' is ticked");
            }
            if ((off & 2) != 0)
            {
                boxes.Add("'Depth Copies Follow The Shader Links' is unticked");
            }
            if ((off & 4) != 0)
            {
                boxes.Add("'Kill Depth Sections' is ticked");
            }

            // the warning is built before it is known whether it will be shown
            if (boxes.Count == 0)
            {
                return "";
            }

            string text = boxes.Count == 1
                ? boxes[0] + "."
                : string.Join(", ", boxes.GetRange(0, boxes.Count - 1)) + " and " + boxes[boxes.Count - 1] + ".";
            if ((off & 1) != 0)
            {
                text += "\r\n\r\nThe shadow is imported in one piece, the old way, so the depth copies don't follow the shader links either. On some meshes the shadow can stretch out in game, and parts of the outfit can blur under FSR.";
            }
            else if ((off & 2) != 0)
            {
                text += "\r\n\r\nThe depth copies are imported the old way. Parts linked to an alpha or a skin shader can then blur or fade out under FSR and the other upscalers.";
            }
            if ((off & 4) != 0)
            {
                text += "\r\n\r\nThe mesh's depth sections are emptied, so the outfit casts no shadow and none of it is drawn into the depth buffer. The blur repair leaves them empty while this box is ticked, both now and when the mod is written, so it won't be put back for you.";
            }
            return text + "\r\n\r\nIf you're not sure, click No and put it back.\r\n\r\nImport anyway?";
        }

        // 'Don't ask again' holds until a box is ticked that wasn't ticked then
        private static bool ConfirmFixesOff(int off, string warning)
        {
            int accepted = Config.Get<int>("MeshSetImportFixesOffAccepted", 0, ConfigScope.Game);
            if ((accepted & off) != accepted)
            {
                accepted &= off;
                Config.Add("MeshSetImportFixesOffAccepted", accepted, ConfigScope.Game);
            }
            if (off == accepted)
            {
                return true;
            }

            bool dontAsk = false;
            if (FrostyMessageBox.Show(warning, "Frosty Editor", MessageBoxButton.YesNo, ref dontAsk) != MessageBoxResult.Yes)
            {
                return false;
            }
            if (dontAsk)
            {
                Config.Add("MeshSetImportFixesOffAccepted", off, ConfigScope.Game);
            }
            return true;
        }

        private static MessageBoxResult ShowImportSettings(FrostyMeshImportSettings settings, ref bool reshapeCloth, ref bool linkedDepthCopies)
        {
            while (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
            {
                MessageBoxResult daiResult = FrostyImportExportBox.Show<FrostyMeshImportSettings>("Import Skinned Mesh", FrostyImportExportType.Import, settings);
                if (daiResult != MessageBoxResult.OK)
                {
                    return daiResult;
                }

                int off = (settings.SingleDepthSection ? 1 : 0) | (settings.KeepSectionsWhole ? 2 : 0);
                if (ConfirmFixesOff(off, FixesOffWarning(off)))
                {
                    return daiResult;
                }
            }

            while (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
            {
                FrostyMeshImportSettingsVeilguard dav = new FrostyMeshImportSettingsVeilguard
                {
                    SkeletonAsset = settings.SkeletonAsset,
                    SingleDepthSection = settings.SingleDepthSection,
                    KillDepthSections = settings.KillDepthSections,
                    LinkedDepthCopies = linkedDepthCopies,
                    ReshapeClothSimulation = reshapeCloth
                };
                MessageBoxResult davResult = FrostyImportExportBox.Show<FrostyMeshImportSettingsVeilguard>("Import Skinned Mesh", FrostyImportExportType.Import, dav);
                settings.SkeletonAsset = dav.SkeletonAsset;
                settings.SingleDepthSection = dav.SingleDepthSection;
                settings.KillDepthSections = dav.KillDepthSections;
                linkedDepthCopies = dav.LinkedDepthCopies;
                reshapeCloth = dav.ReshapeClothSimulation;

                int davOff = (settings.SingleDepthSection ? 1 : 0) | (linkedDepthCopies ? 0 : 2) | (settings.KillDepthSections ? 4 : 0);
                if (davResult != MessageBoxResult.OK || ConfirmFixesOff(davOff, FixesOffWarningVeilguard(davOff)))
                {
                    return davResult;
                }
            }

            FrostyMeshImportSettingsOtherGames shown = new FrostyMeshImportSettingsOtherGames
            {
                SkeletonAsset = settings.SkeletonAsset,
                SingleDepthSection = settings.SingleDepthSection,
                KillDepthSections = settings.KillDepthSections
            };
            MessageBoxResult result = FrostyImportExportBox.Show<FrostyMeshImportSettingsOtherGames>("Import Skinned Mesh", FrostyImportExportType.Import, shown);
            settings.SkeletonAsset = shown.SkeletonAsset;
            settings.SingleDepthSection = shown.SingleDepthSection;
            settings.KillDepthSections = shown.KillDepthSections;
            return result;
        }

        private void ImportButton_Click(object sender, RoutedEventArgs e)
        {
            m_viewport.SetPaused(true);
            
            FrostyMeshImportSettings settings = new FrostyMeshImportSettings();
            
            bool singleDepthSection = Config.Get<bool>("MeshSetImportSingleDepthSection", false, ConfigScope.Game);
            bool killDepthSections = Config.Get<bool>("MeshSetImportKillDepthSections", false, ConfigScope.Game);
            bool keepSectionsWhole = Config.Get<bool>("MeshSetImportKeepSectionsWhole", false, ConfigScope.Game);
            string skeleton = Config.Get<string>("MeshSetImportSkeleton", "", ConfigScope.Game);
            // [DAV fix] the Reshape Cloth Simulation tick box
            bool reshapeCloth = Config.Get<bool>("MeshSetImportReshapeCloth", false, ConfigScope.Game);
            // [DAV fix] the depth copies follow the shader links unless the creator turns it off
            bool linkedDepthCopies = Config.Get<bool>("MeshSetImportLinkedDepthCopies", true, ConfigScope.Game);
            
            settings.SingleDepthSection = singleDepthSection;
            settings.KillDepthSections = killDepthSections;
            settings.KeepSectionsWhole = keepSectionsWhole;
            settings.SkeletonAsset = skeleton;

            FrostyOpenFileDialog ofd = new FrostyOpenFileDialog("Import MeshSet", "*.fbx (FBX Files)|*.fbx", "Mesh");
            MeshImportReport report = new MeshImportReport(logger);
            if (ofd.ShowDialog())
            {
                bool bOk = false;

                if (m_meshSet.Type == MeshType.MeshType_Skinned)
                {
                    settings.SkeletonAsset = DaiSkeletonPicker.Pick(AssetEntry.Name, skeleton);
                    if (ShowImportSettings(settings, ref reshapeCloth, ref linkedDepthCopies) == MessageBoxResult.OK)
                    {
                        bOk = true;
                        Config.Add("MeshSetImportReshapeCloth", reshapeCloth, ConfigScope.Game);
                        Config.Add("MeshSetImportSingleDepthSection", settings.SingleDepthSection, ConfigScope.Game);
                        Config.Add("MeshSetImportKillDepthSections", settings.KillDepthSections, ConfigScope.Game);
                        Config.Add("MeshSetImportLinkedDepthCopies", linkedDepthCopies, ConfigScope.Game);
                        Config.Add("MeshSetImportKeepSectionsWhole", settings.KeepSectionsWhole, ConfigScope.Game);
                        Config.Add("MeshSetImportSkeleton", settings.SkeletonAsset, ConfigScope.Game);
                    }
                }
                else
                {
                    bOk = true;
                }

                if (bOk)
                {
                    ulong resRid = ((dynamic)RootObject).MeshSetResource;
                    ResAssetEntry resEntry = App.AssetManager.GetResEntry(resRid);
                    Stream resStream = App.AssetManager.GetRes(resEntry);

                    EbxAsset localAsset = asset;
                    EbxAssetEntry localEntry = AssetEntry as EbxAssetEntry;
                    //List<ShaderBlockEntry> tmpShaderBlockEntries = new List<ShaderBlockEntry>();

                    List<string> unfixed = new List<string>();
                    List<string[]> folded = new List<string[]>();

                    bool RunImport(bool keepBoneWeights)
                    {
                        unfixed.Clear();
                        folded.Clear();
                        report.Clear();
                        ProjectHistory.Name("Import into {0}");
                        bool imported = false;

                        Application.Current.Dispatcher.Invoke(() =>
                        {
                            FrostyTaskWindow.Show("Importing", $"{Path.GetFileName(ofd.FileName)}", (task) =>
                            {
                                try
                                {
                                    // import
                                    FBXImporter importer = new FBXImporter(report) { DaiKeepBoneWeights = keepBoneWeights, DavReshapeCloth = reshapeCloth && m_meshSet.Type == MeshType.MeshType_Skinned, DavLinkedDepthCopies = linkedDepthCopies };
                                    importer.ImportFBX(ofd.FileName, m_meshSet, localAsset, localEntry, settings, task);
                                    unfixed.AddRange(importer.DaiUnfixed);
                                    folded.AddRange(importer.DaiFolded);
                                    imported = true;
                                }
                                catch (Exception exp)
                                {
                                    // [Editor fix] the importer changed nothing, so only the copy in this tab is reloaded
                                    report.LogError("{0}. {1}", exp.Message.TrimEnd('.'), keepBoneWeights
                                        ? "Importing again without moving bone weights failed, so the import with moved bone weights is kept."
                                        : "Nothing was imported, the mesh is as it was.");
                                    try
                                    {
                                        m_meshSet = LoadMeshSet(RootObject);
                                    }
                                    catch (Exception reloadExp)
                                    {
                                        report.LogError("Could not reload the mesh, close and reopen its tab: {0}", reloadExp.Message);
                                    }
                                }
                            });
                        });
                        return imported;
                    }

                    bool meshImported = RunImport(false);

                    // [DAI fix] moving bone weights is the modder's call; No imports again without it
                    bool declined = folded.Count > 0 && FrostyMessageBox.Show(MovedWeightsText(folded), "Frosty Editor", MessageBoxButton.YesNo) != MessageBoxResult.Yes;
                    if (declined)
                    {
                        List<string> lods = folded.Select(f => f[0]).Distinct().ToList();
                        logger.Log("Importing again without moving bone weights.");
                        if (RunImport(true))
                        {
                            foreach (string lod in lods)
                            {
                                logger.LogWarning(lod + ": imported without moving bone weights, not repaired.");
                            }
                        }
                    }
                    else
                    {
                        foreach (IGrouping<string, string[]> moved in folded.GroupBy(f => f[0] + "\n" + f[2]))
                        {
                            logger.Log(moved.First()[0] + ": imported and repaired. Bone weights moved: " + moved.First()[2] + ". Check it in game.");
                        }
                    }
                    if (unfixed.Count > 0)
                    {
                        FrostyMessageBox.Show(CouldNotFixText(unfixed, declined), "Frosty Editor");
                    }
                    if (meshImported)
                    {
                        StrandHairCheck.Warn(report, localEntry);
                    }

                    // @todo: Reload the main mesh shader block depot

                    // update UI
                    m_screen.ClearMeshes(clearAll: true);
                    m_screen.AddMesh(m_meshSet, GetVariation(m_selectedPreviewIndex), Matrix.Identity /*Matrix.Scaling(1,1,-1)*/, LoadPose(AssetEntry.Filename, asset));

                    // [Editor fix] the additional meshes stayed in the list, but were gone from the preview and the export
                    foreach (PreviewMeshData meshData in m_previewSettings.PreviewMeshes.Where(a => a.MeshId != -1))
                    {
                        meshData.MeshId = -1;
                        try
                        {
                            AddPreviewMesh(meshData);
                        }
                        catch (Exception)
                        {
                            logger.LogWarning("{0} couldn't be put back into the preview. Clear it under Additional Meshes and pick it again.", GetPreviewMeshName(meshData));
                        }
                    }

                    UpdateMeshSettings();
                    UpdateControls();

                    InvokeOnAssetModified();
                }
            }

            m_viewport.SetPaused(false);
            report.Show();
        }

        private void LodComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (m_lodComboBox.SelectedIndex == -1)
            {
                return;
            }

            m_screen.CurrentLOD = m_lodComboBox.SelectedIndex;
            ShownLod = m_lodComboBox.SelectedIndex;
            OnShownLodChanged();
        }

        public override void Closed()
        {
            m_viewport?.Shutdown();
        }

        //private ShaderBlockEntry FindShaderBlockEntry(int lodIndex)
        //{
        //    foreach (ShaderBlockEntry entry in shaderBlockEntries)
        //    {
        //        MeshParamDbBlock meshBlock = entry.GetMeshParams(0);
        //        if (meshBlock.LodIndex == lodIndex)
        //            return entry;
        //    }
        //    return null;
        //}
    }
}
