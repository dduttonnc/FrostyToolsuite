using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Frosty.Core.Viewport
{
    public class DeadSpaceMaterial
    {
        // Guid.Empty when the material has none
        public Guid Color { get; internal set; }
        public Guid Normal { get; internal set; }

        // walls and floors have a gray color texture that repeats Tiling times, painted with a row of this one
        public Guid Palette { get; internal set; }
        public float Tiling { get; internal set; } = 1.0f;

        /// <summary>
        /// The palette row a triangle is painted with, from the average of its corners' TexCoord2.y, or TexCoord0.y where the section has no TexCoord2
        /// </summary>
        public static int GetPaletteRow(float texCoordY)
        {
            int row = 23 + (int)Math.Floor(texCoordY);
            return Math.Max(0, Math.Min(DeadSpaceMaterials.PaletteRows - 1, row));
        }
    }

    /// <summary>
    /// Finds the textures of Dead Space's materials, which only its variation databases name. For viewing only, any thread can ask
    /// </summary>
    public static class DeadSpaceMaterials
    {
        public const int PaletteRows = 32;

        // color = surface * palette * this, all as stored. The surfaces are light grays, the factor is by eye
        public const float PaletteGain = 1.5f;

        private class Parameters
        {
            public readonly Dictionary<string, Guid> Textures = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            public float? Tiling;

            public Parameters(dynamic textures, dynamic vectors)
            {
                foreach (dynamic parameter in textures)
                {
                    PointerRef value = parameter.Value;
                    if (value.Type == PointerRefType.External)
                        Textures[(string)parameter.ParameterName] = value.External.FileGuid;
                }
                foreach (dynamic parameter in vectors)
                {
                    if (((string)parameter.ParameterName).Equals(TilingName, StringComparison.OrdinalIgnoreCase) && parameter.Value.x > 0.0f)
                        Tiling = parameter.Value.x;
                }
            }
        }

        private class Database
        {
            // mesh, variation, material
            public readonly Dictionary<Guid, Dictionary<uint, Dictionary<Guid, Parameters>>> Meshes = new Dictionary<Guid, Dictionary<uint, Dictionary<Guid, Parameters>>>();
        }

        private const string TilingName = "MasterDetailTiling";

        private static readonly string[] s_colorNames =
        {
            "TSD_BaseTextureSet_00", "TSD_TextureSet_00", "TSD_TextureSet_01", "TSD_T_Surface_00", "TSD_FakeUI_00", "TSD_T_Glass_Base_00",
            "T_Iris_BaseColor", "T_Layer1_BaseColor", "T_BaseColor", "BaseColor", "Diffuse", "CS", "TSD_T_Decal_00"
        };
        private static readonly string[] s_normalNames =
        {
            "TSD_BaseTextureSet_01", "TSD_TextureSet_01", "TSD_TextureSet_00", "TSD_T_Surface_01", "TSD_FakeUI_01", "TSD_T_Glass_Base_01",
            "T_Layer1_Tangent_Normal", "T_TangentNormal", "Normal", "TSD_T_Decal_01"
        };

        private static readonly object s_lock = new object();
        private static AssetManager s_owner;
        private static uint s_ebxCount;
        private static List<EbxAssetEntry> s_entries = new List<EbxAssetEntry>();
        private static readonly Dictionary<Guid, Database> s_databases = new Dictionary<Guid, Database>();
        // the databases that are read right now, so that no other thread reads the same one
        private static readonly Dictionary<Guid, object> s_reading = new Dictionary<Guid, object>();
        private static readonly Dictionary<Guid, bool> s_isSrgb = new Dictionary<Guid, bool>();

        /// <summary>
        /// Gives null when it isn't Dead Space or no database has the material
        /// </summary>
        public static DeadSpaceMaterial Get(EbxAssetEntry mesh, Guid materialGuid, uint variation = 0)
        {
            if (mesh == null || !ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
                return null;

            Parameters found = Find(mesh, new[] { materialGuid }, variation)[0];
            return found == null ? null : Read(found);
        }

        /// <summary>
        /// The same for a material that already has its parameters
        /// </summary>
        public static DeadSpaceMaterial Get(MeshMaterial material)
        {
            lock (s_lock)
                TakeAssets();
            return Read(new Parameters(material.TextureParameters, material.VectorParameters));
        }

        /// <summary>
        /// Adds what the databases say to the materials of the mesh viewer
        /// </summary>
        public static void AddParameters(EbxAssetEntry mesh, List<MeshMaterial> materials, uint variation)
        {
            if (mesh == null)
                return;

            Parameters[] found = Find(mesh, materials.Select(m => m.Guid).ToArray(), variation);

            for (int i = 0; i < materials.Count; i++)
            {
                if (found[i] == null)
                    continue;

                // the parameters already there belong to the mesh asset and would be saved with it, so they are replaced and not changed
                MeshMaterial material = materials[i];
                material.TextureParameters.RemoveAll((dynamic p) => found[i].Textures.ContainsKey((string)p.ParameterName));
                foreach (KeyValuePair<string, Guid> texture in found[i].Textures)
                    material.SetTextureParameter(texture.Key, App.AssetManager.GetEbxEntry(texture.Value));

                if (found[i].Tiling is float tiling)
                {
                    material.VectorParameters.RemoveAll((dynamic p) => TilingName.Equals((string)p.ParameterName, StringComparison.OrdinalIgnoreCase));
                    material.SetVectorParameter(TilingName, tiling, 0.0f, 0.0f, 0.0f);
                }
            }
        }

        /// <summary>
        /// Eyelashes and the clear layer on the eyes, which the viewer draws solid, right over the eyes
        /// </summary>
        public static bool IsHiddenAtFirst(EbxAssetEntry shader)
        {
            return ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace) && (shader?.Filename == "SS_Cha_EyeOverlay_Raytrace" || shader?.Filename == "SS_Cha_Eyelashes");
        }

        private static void TakeAssets()
        {
            if (s_owner != App.AssetManager)
            {
                s_databases.Clear();
                s_reading.Clear();
                s_isSrgb.Clear();
                s_owner = App.AssetManager;
                s_ebxCount = 0;
            }

            // a project can add databases and take them away again
            uint count = s_owner.GetEbxCount();
            if (s_ebxCount != count || s_entries.Any(e => s_owner.GetEbxEntry(e.Guid) != e))
            {
                s_entries = s_owner.EnumerateEbx("MeshVariationDatabase").ToList();
                s_ebxCount = count;
            }
        }

        private static Parameters[] Find(EbxAssetEntry mesh, Guid[] materials, uint variation)
        {
            HashSet<int> bundles = new HashSet<int>(mesh.EnumerateBundles());
            List<EbxAssetEntry> entries;
            lock (s_lock)
            {
                TakeAssets();

                // an edited database goes first, then the ones that are read fast
                bool isGames = App.AssetManager.IsReadingOriginals;
                entries = s_entries.Where(e => e.EnumerateBundles().Any(bundles.Contains) && !(isGames && e.IsAdded))
                    .OrderBy(e => e.HasModifiedData ? -2 : s_databases.ContainsKey(e.Guid) ? -1 : e.OriginalSize).ToList();
            }

            Parameters[] result = new Parameters[materials.Length];
            Parameters[] others = new Parameters[materials.Length];
            foreach (EbxAssetEntry entry in entries)
            {
                Database database = Load(entry);
                for (int i = 0; i < materials.Length; i++)
                {
                    if (result[i] != null || database == null)
                        continue;

                    Dictionary<uint, Dictionary<Guid, Parameters>> variations = Find(database, mesh.Guid, materials[i]);
                    if (variations == null)
                        continue;

                    if (variations.TryGetValue(variation, out Dictionary<Guid, Parameters> found) && found.TryGetValue(materials[i], out result[i]))
                        continue;

                    // some meshes only have named variations
                    if (others[i] == null)
                        others[i] = variations.OrderBy(v => v.Key).Select(v => v.Value.TryGetValue(materials[i], out Parameters p) ? p : null).FirstOrDefault(p => p != null);
                }
                if (result.All(r => r != null))
                    break;
            }

            for (int i = 0; i < materials.Length; i++)
                result[i] = result[i] ?? others[i];
            return result;
        }

        private static Dictionary<uint, Dictionary<Guid, Parameters>> Find(Database database, Guid mesh, Guid material)
        {
            if (database.Meshes.TryGetValue(mesh, out Dictionary<uint, Dictionary<Guid, Parameters>> variations))
                return variations;

            // a duplicated mesh keeps the ids of its materials
            return database.Meshes.Values.FirstOrDefault(m => m.Values.Any(v => v.ContainsKey(material)));
        }

        private static Database Load(EbxAssetEntry entry)
        {
            object reading;
            AssetManager owner;
            lock (s_lock)
            {
                if (!entry.HasModifiedData && s_databases.TryGetValue(entry.Guid, out Database database))
                    return database;
                owner = s_owner;
                if (!s_reading.TryGetValue(entry.Guid, out reading))
                    s_reading.Add(entry.Guid, reading = new object());
            }

            lock (reading)
            {
                lock (s_lock)
                {
                    if (!entry.HasModifiedData && s_databases.TryGetValue(entry.Guid, out Database database))
                        return database;
                }

                // an edit can be taken back while it is read
                bool isGames = !entry.HasModifiedData;
                Database result = ReadDatabase(owner, entry);
                lock (s_lock)
                {
                    if (result != null && isGames && !entry.HasModifiedData && owner == s_owner)
                        s_databases[entry.Guid] = result;
                }
                return result;
            }
        }

        private static Database ReadDatabase(AssetManager owner, EbxAssetEntry entry)
        {
            EbxAsset asset = owner.GetEbx(entry);
            if (asset == null)
                return null;

            Database database = new Database();
            foreach (dynamic mesh in ((dynamic)asset.RootObject).Entries)
            {
                Guid meshGuid = ((PointerRef)mesh.Mesh).External.FileGuid;
                if (!database.Meshes.TryGetValue(meshGuid, out Dictionary<uint, Dictionary<Guid, Parameters>> variations))
                    database.Meshes.Add(meshGuid, variations = new Dictionary<uint, Dictionary<Guid, Parameters>>());

                Dictionary<Guid, Parameters> materials = new Dictionary<Guid, Parameters>();
                foreach (dynamic material in mesh.Materials)
                {
                    PointerRef values = material.MaterialVariation;
                    if (values.Type == PointerRefType.Internal)
                    {
                        dynamic shader = ((dynamic)values.Internal).Shader;
                        materials[((PointerRef)material.Material).External.ClassGuid] = new Parameters(shader.TextureParameters, shader.VectorParameters);
                    }
                }
                variations[(uint)mesh.VariationAssetNameHash] = materials;
            }
            return database;
        }

        private static DeadSpaceMaterial Read(Parameters parameters)
        {
            // hair has its normal map first, so the name alone doesn't tell them apart
            DeadSpaceMaterial result = new DeadSpaceMaterial
            {
                Color = Pick(parameters.Textures, s_colorNames, true),
                Normal = Pick(parameters.Textures, s_normalNames, false)
            };

            if (parameters.Textures.TryGetValue("T_Surface_MaterialPalette", out Guid palette) && parameters.Textures.TryGetValue("TSD_T_Surface_00", out Guid surface) && surface == result.Color)
            {
                result.Palette = palette;
                result.Tiling = parameters.Tiling ?? 1.0f;
            }
            return result;
        }

        private static Guid Pick(Dictionary<string, Guid> textures, string[] names, bool srgb)
        {
            foreach (string name in names)
            {
                if (textures.TryGetValue(name, out Guid texture) && IsSrgb(texture) == srgb)
                    return texture;
            }
            return Guid.Empty;
        }

        private static bool? IsSrgb(Guid guid)
        {
            AssetManager owner;
            EbxAssetEntry entry;
            bool isSrgb, isGames;
            lock (s_lock)
            {
                owner = s_owner;
                entry = owner.GetEbxEntry(guid);
                if (entry == null || entry.Type != "TextureAsset")
                    return null;
                isGames = !entry.IsModified;
                if (isGames && s_isSrgb.TryGetValue(guid, out isSrgb))
                    return isSrgb;
            }

            ResAssetEntry res = owner.GetResEntry((ulong)((dynamic)owner.GetEbx(entry).RootObject).Resource);
            if (res == null)
                return null;

            // the texture without its picture, which can be 16 MB
            using (NativeReader reader = new NativeReader(owner.GetRes(res)))
            {
                reader.Position = 12;
                isSrgb = Enum.GetName(TypeLibrary.GetType("RenderFormat"), reader.ReadInt())?.EndsWith("_SRGB") == true;
            }

            lock (s_lock)
            {
                if (isGames && !entry.IsModified && owner == s_owner)
                    s_isSrgb[guid] = isSrgb;
            }
            return isSrgb;
        }
    }
}
