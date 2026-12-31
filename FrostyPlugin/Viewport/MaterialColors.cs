using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Frosty.Core.Viewport
{
    // [Fork] finds the texture a material has its color from, for the 3D view and the pictures on the tiles. Doesn't need the graphics card
    public static class MaterialColors
    {
        private const string Ferelden = "da3/factions/ferelden/architecture/tilesets/", Castle = Ferelden + "castle/interior/textures/", Playerbase = Ferelden + "playerbase/textures/", Props = "da3/factions/generic/props/textures/";

        // many shaders of Inquisition have their textures built in, and no file says which. These go by the names of the shaders and of the parts of the models
        private static readonly Dictionary<string, string> builtIn = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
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
            { "detail_deposition_snow_rocks", "da3/factions/nature/mountain/terrain_materials/rocksharp_b_d" },
            { "Frozen_Lake_Skyhold", "da3/factions/nature/caves/textures/lava_cave_ice_cracks_d" },
            { "Frozen_LakeIce_Skyhold", "da3/factions/nature/caves/textures/lava_cave_ice_cracks_d" },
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

        private static readonly string[] colorEndings = { "_diffuse", "_diff", "_da", "_d" };
        private static readonly HashSet<string> kinds = new HashSet<string> { "prp", "til", "set", "nat", "dec", "shd", "mat", "m", "ter", "fol", "tre", "rck" };
        private static readonly object sync = new object();
        private static readonly Dictionary<string, string> byShader = new Dictionary<string, string>();
        private static ILookup<string, string> folders;

        // null when none is known
        public static EbxAssetEntry TextureOf(MeshMaterial material, string part)
        {
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
                return App.AssetManager.GetEbxEntry(DeadSpaceMaterials.Get(material).Color);

            EbxAssetEntry best = null;
            int least = int.MaxValue;
            foreach (dynamic parameter in material.TextureParameters)
            {
                string name = parameter.ParameterName;
                int rank = RankOf(name.Substring(name.LastIndexOf('/') + 1).ToLowerInvariant());
                PointerRef value = parameter.Value;
                if (rank >= least || value.Type != PointerRefType.External)
                    continue;
                EbxAssetEntry texture = App.AssetManager.GetEbxEntry(value.External.FileGuid);
                if (texture == null)
                    continue;
                best = texture;
                least = rank;
            }
            if (best != null || !ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
                return best;

            EbxAssetEntry shader = material.Shader.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(material.Shader.External.FileGuid) : null;
            string found = shader != null ? BuiltIn(shader.Filename) ?? NearShader(shader) : null;
            found = found ?? BuiltIn(part);
            return found != null ? App.AssetManager.GetEbxEntry(found) : null;
        }

        // the path of the texture
        public static string BuiltIn(string name) => name != null && builtIn.TryGetValue(name, out string path) ? path : null;

        // the lower the better, int.MaxValue for textures that aren't a color
        private static int RankOf(string name)
        {
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
            {
                return name == "basecolor" || name == "diffuse" || name == "diffusebase" || name == "diff_mean" ? 0
                    : name.StartsWith("basecolor") ? name.Contains("parallax") ? 3 : 1
                    : name == "gradientmap" ? 2 : int.MaxValue;
            }
            if (new[] { "detail", "overlay", "pattern", "tint" }.Any(name.Contains))
                return int.MaxValue;
            return name == "diffuse" || name == "basecolor" ? 0 : name == "d1_diffuse" || name == "diffuse_alpha" || name == "diff_mean" ? 1
                : name.StartsWith("diffuse") || name.StartsWith("basecolor") || name.StartsWith("colortexture") ? 2
                : name.Contains("diff") || name.Contains("basecolor") || name.Contains("albedo") || name.EndsWith("_cs") ? 3 : int.MaxValue;
        }

        // a texture beside the shader with the same words in its name, like Fortress_Trims_01_D for Tev_Fortress_Trim_01_sandy
        private static string NearShader(EbxAssetEntry shader)
        {
            lock (sync)
            {
                if (byShader.TryGetValue(shader.Name, out string found))
                    return found;
                folders = folders ?? App.AssetManager.EnumerateEbx("TextureAsset").Where(e => !e.IsAdded).Select(e => e.Name).ToLookup(FolderOf);
                HashSet<string> words = new HashSet<string>(WordsOf(shader.Filename));
                int most = 0;
                foreach (string texture in folders[FolderOf(shader.Name)])
                {
                    string name = texture.Substring(texture.LastIndexOf('/') + 1), ending = colorEndings.FirstOrDefault(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));
                    if (ending == null)
                        continue;
                    name = name.Substring(0, name.Length - ending.Length);
                    HashSet<string> own = new HashSet<string>(WordsOf(name).Where(w => !kinds.Contains(w)));
                    int same = name.Equals(shader.Filename, StringComparison.OrdinalIgnoreCase) ? int.MaxValue : own.Any(w => !char.IsDigit(w[0])) && own.IsSubsetOf(words) ? own.Count : 0;
                    if (same == 0 || same < most)
                        continue;
                    // two that fit as well as each other say nothing
                    found = same > most ? texture : null;
                    most = same;
                }
                return byShader[shader.Name] = found;
            }
        }

        private static string FolderOf(string name) => name.Substring(0, name.LastIndexOf('/') + 1).ToLowerInvariant();

        private static IEnumerable<string> WordsOf(string name)
        {
            foreach (Match word in Regex.Matches(name, "[A-Z]?[a-z]+|[A-Z]+(?![a-z])|[0-9]+"))
            {
                string value = word.Value.ToLowerInvariant();
                yield return char.IsDigit(value[0]) ? value.TrimStart('0').PadLeft(1, '0') : value.Length > 3 ? value.TrimEnd('s') : value;
            }
        }
    }
}
