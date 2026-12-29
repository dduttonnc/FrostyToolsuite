using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Frosty.Core;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using MeshSetPlugin.Resources;
using Vector3 = SharpDX.Vector3;

namespace FrostyEditor.Scenery
{
    // the triangles of a model with the color textures of the game
    internal sealed class ModelSkin
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Corner
        {
            public float X, Y, Z;

            // where it is on the texture. For a rock with snow how it is turned, see TurnsOf
            public float U, V;
        }

        // triangles with the same texture
        public struct Part
        {
            public int First, Count;
            public SkinTexture Texture;
        }

        // enough for something that is small on the screen
        private const int EnoughTriangles = 400;

        public Corner[] Corners { get; private set; }

        // all triangles, and the fewer ones the game has for far away
        public Part[] Fine { get; private set; }
        public Part[] Coarse { get; private set; }

        // null when no texture is known
        public static ModelSkin Read(ResAssetEntry mesh, SkinTexture[] textures)
        {
            MeshSet meshSet = App.AssetManager.GetResAs<MeshSet>(mesh);
            if (meshSet.Type == MeshType.MeshType_Composite)
                return null;
            MeshSetLod fine = meshSet.Lods[0], coarse = ModelShape.SimplestOf(meshSet, EnoughTriangles);
            Corner[] corners = new Corner[(ModelShape.CountOf(fine) + (coarse == fine ? 0 : ModelShape.CountOf(coarse))) * 3];
            ModelSkin skin = new ModelSkin { Corners = corners, Fine = PartsOf(fine, textures, corners, 0) };
            if (skin.Fine.All(p => p.Texture == null))
                return null;
            skin.Coarse = coarse == fine ? skin.Fine : PartsOf(coarse, textures, corners, ModelShape.CountOf(fine) * 3);
            return skin;
        }

        private static Part[] PartsOf(MeshSetLod lod, SkinTexture[] textures, Corner[] corners, int next)
        {
            byte[] data = ModelShape.DataOf(lod);
            List<Part> parts = new List<Part>();
            foreach (MeshSetSection section in lod.Sections.Where(s => ModelShape.IsShown(lod, s)))
            {
                CornerReader reader = new CornerReader(lod, section, data);
                SkinTexture texture = reader.HasSpots ? (section.MaterialId < textures.Length ? textures[section.MaterialId] : null) ?? SkinTexture.ByName(section.Name) : null;
                Part part = new Part { First = next, Count = (int)section.PrimitiveCount * 3, Texture = texture };
                for (int i = 0; i < part.Count; i++)
                {
                    int point = reader.PointAt(i);
                    Corner corner = new Corner { X = reader.PlaceAt(point, 0), Y = reader.PlaceAt(point, 1), Z = reader.PlaceAt(point, 2) };
                    if (texture != null)
                    {
                        corner.U = reader.SpotAt(point, 0);
                        corner.V = reader.SpotAt(point, 1);
                    }
                    corners[next++] = corner;
                }
                if (texture?.IsSnowy == true)
                    TurnsOf(corners, part.First, next);
                parts.Add(part);
            }
            return parts.ToArray();
        }

        // folds the way a corner is turned into two numbers, the shader unfolds them
        private static void TurnsOf(Corner[] corners, int first, int end)
        {
            Dictionary<(float, float, float), Vector3> turns = new Dictionary<(float, float, float), Vector3>();
            Vector3 middle = new Vector3();
            for (int i = first; i < end; i++)
                middle += PlaceOf(corners[i]) / (end - first);
            float volume = 0;
            for (int i = first; i + 2 < end; i += 3)
            {
                Vector3 a = PlaceOf(corners[i]), turn = Vector3.Cross(PlaceOf(corners[i + 1]) - a, PlaceOf(corners[i + 2]) - a);
                volume += Vector3.Dot(turn, a - middle);
                for (int j = i; j < i + 3; j++)
                {
                    var place = (corners[j].X, corners[j].Y, corners[j].Z);
                    turns.TryGetValue(place, out Vector3 sum);
                    turns[place] = sum + turn;
                }
            }
            for (int i = first; i < end; i++)
            {
                Corner corner = corners[i];
                Vector3 turn = turns[(corner.X, corner.Y, corner.Z)] * (volume < 0 ? -1 : 1);
                float size = Math.Abs(turn.X) + Math.Abs(turn.Y) + Math.Abs(turn.Z);
                turn = size > 0 ? turn / size : Vector3.UnitY;
                corner.U = turn.Y >= 0 ? turn.X : (1 - Math.Abs(turn.Z)) * (turn.X >= 0 ? 1 : -1);
                corner.V = turn.Y >= 0 ? turn.Z : (1 - Math.Abs(turn.X)) * (turn.Z >= 0 ? 1 : -1);
                corners[i] = corner;
            }
        }

        private static Vector3 PlaceOf(Corner corner) => new Vector3(corner.X, corner.Y, corner.Z);
    }

    // a color texture of the game
    internal sealed class SkinTexture
    {
        // a mask, the blue is the game's shader
        public const string Ice = "da3/factions/nature/caves/textures/lava_cave_ice_cracks_d";

        private const string SnowyRock = "da3/factions/nature/mountain/terrain_materials/rocksharp_b_d";
        private const string Ferelden = "da3/factions/ferelden/architecture/tilesets/", Castle = Ferelden + "castle/interior/textures/", Playerbase = Ferelden + "playerbase/textures/", Props = "da3/factions/generic/props/textures/";

        // some shaders have their textures built in, the files don't say which. These go by the names of the shaders and of the parts of the models
        private static readonly Dictionary<string, string> BuiltIn = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Castle_Ext_WallBlend_01", Castle + "til_fer_stonewalla_d" },
            { "Castle_Int_WallBlend_01", Castle + "til_fer_stonewalla_d" },
            { "Castle_Int_Floor_01", Castle + "castle_int_stonefloor_d" },
            { "Castle_Ext", Ferelden + "fortress/exterior/textures/til_fer_castle_exterior_d" },
            { "Castle_Ext_Roof_01", Castle + "castle_ext_rooftile_d" },
            { "basicStone", Castle + "castle_stoneblocks_d" },
            { "basicStone_lighter", Castle + "castle_stoneblocks_d" },
            { "StoneBlock", Castle + "til_fer_stoneblock_d" },
            { "basicWood", Castle + "woodplanks_d" },
            { "basicWoodTrim", Castle + "castle_woodtrim_d" },
            { "til_fer_MainDoor", Castle + "til_fer_maindoor_d" },
            { "til_fer_MainDoor_Seeker", Castle + "til_fer_maindoor_seeker_d" },
            { "StainedGlass_Transparent", Castle + "til_fer_stainedglass_d" },
            { "StainedGlass_MainHall_Transparent", Castle + "skyholdmainglass_d" },
            { "StainedGlass_Transparent_Barbarian", Castle + "til_fer_stainedglassbarbarian_d" },
            { "StainedGlass_Transparent_Avvar", Castle + "til_fer_stainedglassavvar_d" },
            { "StainedGlassGonzalo_Transparent", Castle + "til_fer_stainedglassgonzalo_d" },
            { "Playerbase_Stone", Playerbase + "til_playerbase_stone_d" },
            { "Playerbase_Stone_Large", Playerbase + "til_playerbase_stone_large_d" },
            { "Playerbase_Trim", Playerbase + "playerbase_trim_d" },
            { "Playerbase_Plaster_02", Playerbase + "playerbase_ceilingplaster_d" },
            { "Playerbase_Pillar_Plaster_01", Playerbase + "playerbase_ceilingplaster_d" },
            { "Playerbase_Cobwebs_01", Playerbase + "playerbase_cobwebs_01_diff" },
            { "Playerbase_HayClutter_01", Playerbase + "playerbase_hay_d" },
            { "Temple", Ferelden + "temple/exterior/textures/til_temple_d" },
            { "temple_stoneFloor", Ferelden + "temple/interior/textures/til_temple_stonefloor_d" },
            { "Ferelden_Post", Ferelden + "settlements/exterior/textures/fer_post_d" },
            { "Cave_Vines", "da3/factions/nature/caves/textures/cave_vines_d" },
            { "Cave_Vines_Branch", "da3/factions/nature/caves/textures/cave_vines_d" },
            { "detail_deposition_snow_rocks", SnowyRock },
            { "Frozen_Lake_Skyhold", Ice },
            { "Frozen_LakeIce_Skyhold", Ice },
            { "prp_hay_scatter_decal_01", "da3/factions/generic/decals/prp_hay_decal" },
            { "Flag_01_Mat", Props + "flags/prp_inqflag_01_d" },
            { "Flag_Chan_01_Mat_Alpha_2Sided", Props + "flags/prp_chanflag_01_d" },

            { "CastleWall_m", Castle + "til_fer_stonewalla_d" },
            { "CastleWall_B_m", Castle + "til_fer_stonewalla_d" },
            { "CastleFloor_M", Castle + "castle_int_stonefloor_d" },
            { "StoneFloor_M", Castle + "castle_int_stonefloor_d" },
            { "RoofTile_M", Castle + "castle_ext_rooftile_d" },
            { "CastleTrimA", Castle + "til_fer_castletrima_d" },
            { "CastleWood_m", Castle + "woodplanks_d" },
            { "WoodPlanks_M", Castle + "woodplanks_d" },
            { "WoodTrim_m", Castle + "castle_woodtrim_d" },
            { "WoodTrim_B", Castle + "castle_woodtrim_d" },
            { "prp_gen_mining_d", Props + "prp_gen_mining_d" },
            { "FlagPole_Mat", Props + "flags/prp_inqflag_01_d" },
            { "huntersTent", Props + "prp_hunterstent_da" },
            { "highland_rock", "da3/factions/nature/highlands/props/textures/prp_highland_rocks_chunks_d" },
            { "nat_chunks", "da3/factions/nature/highlands/props/textures/prp_highland_rocks_chunks_d" }
        };

        public ResAssetEntry Entry { get; private set; }

        // leaves and the like are cut out of it
        public bool HasHoles { get; private set; }

        // a rock outside, with snow where it is even
        public bool IsSnowy { get; private set; }

        public static SkinTexture ByName(string name) => name != null && BuiltIn.TryGetValue(name, out string path) ? Of(path, false) : null;

        private static SkinTexture Of(string path, bool hasHoles)
        {
            // glows and beams are see-through, they would only be in the way
            ResAssetEntry entry = path.IndexOf("/vfx/", StringComparison.OrdinalIgnoreCase) == -1 ? App.AssetManager.GetResEntry(path) : null;
            return entry == null ? null : new SkinTexture
            {
                Entry = entry, IsSnowy = path == SnowyRock, HasHoles = hasHoles || path.EndsWith("_da", StringComparison.OrdinalIgnoreCase) || new[] { "/ivy/", "/decals/", "cobweb" }.Any(w => path.IndexOf(w, StringComparison.OrdinalIgnoreCase) != -1)
            };
        }

        // from the entry of a material in the list of a room
        public static SkinTexture Of(dynamic material)
        {
            string best = null, name = null;
            foreach (dynamic parameter in material.TextureParameters)
            {
                string called = ((object)parameter.ParameterName).ToString();
                if (called.IndexOf("diff", StringComparison.OrdinalIgnoreCase) == -1 || new[] { "detail", "overlay", "pattern", "tint" }.Any(w => called.IndexOf(w, StringComparison.OrdinalIgnoreCase) != -1))
                    continue;
                PointerRef value = parameter.Value;
                EbxAssetEntry texture = value.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(value.External.FileGuid) : null;
                if (texture == null || best != null && !called.Equals("Diffuse", StringComparison.OrdinalIgnoreCase))
                    continue;
                best = texture.Name;
                name = called;
            }
            return best != null ? Of(best, name.EndsWith("_alpha", StringComparison.OrdinalIgnoreCase)) : null;
        }

        // for a material that names none itself
        public static SkinTexture ByShader(dynamic material)
        {
            PointerRef shader = material.Shader.Shader;
            EbxAssetEntry graph = shader.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(shader.External.FileGuid) : null;
            return graph == null ? null : ByName(graph.Filename) ?? Of(graph.Name + "_d", false);
        }
    }

    // which textures the models have. Every room has a list of those in it
    internal sealed class SkinMaterials
    {
        private readonly Level level;
        private readonly HashSet<EbxAssetEntry> read = new HashSet<EbxAssetEntry>();
        private readonly Dictionary<(Guid, uint), SkinTexture[]> materials = new Dictionary<(Guid, uint), SkinTexture[]>();
        private readonly Dictionary<Guid, SkinTexture[]> byShader = new Dictionary<Guid, SkinTexture[]>();

        // the lists that a model is in
        private ILookup<Guid, EbxAssetEntry> lists;

        public SkinMaterials(Level level) => this.level = level;

        public SkinTexture[] Of(EbxAssetEntry mesh, uint variation, EbxAssetEntry room)
        {
            lock (materials)
            {
                if (!materials.TryGetValue((mesh.Guid, variation), out SkinTexture[] found))
                {
                    Read(App.AssetManager.GetEbxEntry(Models.MaterialsOf(room)));
                    if (!materials.TryGetValue((mesh.Guid, variation), out found))
                    {
                        // a new piece is only in the list of the room it comes from. All of them would take seconds
                        lists = lists ?? Lists().SelectMany(l => l.DependentAssets.Select(d => (Mesh: d, List: l))).ToLookup(p => p.Mesh, p => p.List);
                        foreach (EbxAssetEntry list in lists[mesh.Guid])
                            Read(list);
                        if (!materials.TryGetValue((mesh.Guid, variation), out found))
                            materials.TryGetValue((mesh.Guid, 0), out found);
                    }
                }
                found = found ?? new SkinTexture[0];
                return found.Length != 0 && found.All(t => t != null) ? found : WithShaders(mesh, found);
            }
        }

        private List<EbxAssetEntry> Lists()
        {
            for (int tries = 0; ; tries++)
            {
                try
                {
                    return App.AssetManager.EnumerateEbx("MeshVariationDatabase").Where(e => level.IsInside(e.Name)).ToList();
                }
                catch (InvalidOperationException) when (tries < 5)
                {
                    // a project that opens or an import adds files meanwhile
                    Thread.Sleep(200);
                }
            }
        }

        private void Read(EbxAssetEntry list)
        {
            if (list == null || !read.Add(list))
                return;
            // as the game has it, the project's own copy may be changed while this reads
            EbxAsset asset = App.AssetManager.GetEbx(list, true);
            if (asset == null || !asset.IsValid)
                return;
            foreach (dynamic entry in ((dynamic)asset.RootObject).Entries)
            {
                PointerRef mesh = entry.Mesh;
                if (mesh.Type != PointerRefType.External || materials.ContainsKey((mesh.External.FileGuid, (uint)entry.VariationAssetNameHash)))
                    continue;
                List<SkinTexture> textures = new List<SkinTexture>();
                foreach (dynamic material in entry.Materials)
                    textures.Add(SkinTexture.Of(material));
                materials[(mesh.External.FileGuid, (uint)entry.VariationAssetNameHash)] = textures.ToArray();
            }
        }

        private SkinTexture[] WithShaders(EbxAssetEntry mesh, SkinTexture[] found)
        {
            if (!byShader.TryGetValue(mesh.Guid, out SkinTexture[] textures))
            {
                List<SkinTexture> named = new List<SkinTexture>();
                EbxAsset asset = App.AssetManager.GetEbx(mesh, true);
                if (asset != null && asset.IsValid)
                {
                    foreach (PointerRef material in ((dynamic)asset.RootObject).Materials)
                        named.Add(material.Type == PointerRefType.Internal ? SkinTexture.ByShader(material.Internal) : null);
                }
                byShader[mesh.Guid] = textures = named.ToArray();
            }
            return Enumerable.Range(0, Math.Max(found.Length, textures.Length)).Select(i => (i < found.Length ? found[i] : null) ?? (i < textures.Length ? textures[i] : null)).ToArray();
        }
    }
}
