using System;
using System.Collections.Generic;
using System.Linq;
using Frosty.Core;
using FrostySdk;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // a part of the valley or the mountains, by height
    public class LandStep
    {
        public double From { get; }
        public double To { get; }
        public string Note { get; }
        public string Name => From == 0 ? "Under " + To : From + " to " + To;

        public LandStep(double from, double to, string note)
        {
            From = from;
            To = to;
            Note = note;
        }

        public bool Holds(double height) => height >= From && height < To;
    }

    // the files with the soft light, all inside the level's folder
    public class LightNames
    {
        public string Zones { get; set; }

        // a file for each time of day
        public string[] Points { get; set; }
        public string Boxes { get; set; }

        public IEnumerable<string> All => Points.Concat(new[] { Zones, Boxes });
    }

    public class Level
    {
        private const string Nature = "da3/factions/nature/";

        public static readonly Level Skyhold = new Level("Skyhold", "da3/layouts/inquisitorbase2/mainbase/", "mainbase", "art_skyhold")
        {
            FloorGroups = new[] { Group(double.NegativeInfinity, "Valley"), Group(1000, "After Haven"), Group(1087, "Underground"), Group(1127, "Castle"), Group(1200, "Mountains") },
            Land = Steps("", 0, 500).Concat(Steps("lake, army camp", 500, 600)).Concat(Steps("", 600, 700, 800, 900, 1000)).Concat(Steps("", 1200, 1300, 1400, 1500, 1750, 2000, 2500, 3000)).ToArray(),
            Light = new LightNames { Zones = "lighting/mainbase_dynamicenlighten", Points = new[] { "lighting/mainbaseday_static", "lighting/mainbasenight_static" }, Boxes = "art_00_globals/layer3_art_lightprobe_volumes" },
            Ground = new GroundLook
            {
                Rock = Nature + "snow/terrain_materials/ter_rock_skyhold_d", RockMeters = 24, Snow = Nature + "snow/terrain_materials/ter_snow_d", SnowMeters = 8, SnowLayers = new[] { 3, 8 }, Ice = SkinTexture.Ice, IceMeters = 400, IceLayer = 2, LowestEarth = 1100,
                Earths = new[]
                {
                    new GroundLook.Earth { Layers = new[] { 4, 9 }, Texture = Nature + "snow/terrain_materials/ter_ground_dirt_d", Meters = 4 },
                    new GroundLook.Earth { Layers = new[] { 5 }, Texture = Nature + "snow/terrain_materials/ter_forestfloor_d", Meters = 4 },
                    new GroundLook.Earth { Layers = new[] { 6 }, Texture = Nature + "snow/terrain_materials/ter_cobble2_d", Meters = 4 },
                    new GroundLook.Earth { Layers = new[] { 7 }, Texture = Nature + "snow/terrain_materials/ter_forestmoss_d", Meters = 4 }
                }
            }
        };

        private static readonly string[] RoomKinds = { "art_", "dsg_" };

        private static readonly Dictionary<string, string> KnownRooms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "art_skyhold", "Main hall and castle" },
            { "art_mainhall2", "Thrones in the main hall" },
            { "art_bedroom_int", "Inquisitor's tower" },
            { "art_walls_tower4_ironbull_int", "Bull's room" },
            { "art_tavern_05_ironbull", "Bull's belongings, while he is recruited" },
            { "art_warwing", "Hall to the war room" }
        };

        public string Name { get; }
        public string Path { get; }

        // rooms that are loaded no matter where the player is, their models can be used everywhere
        public IReadOnlyList<string> AlwaysLoaded { get; }

        // headings for the list of floors, each from its height on
        private IReadOnlyList<KeyValuePair<double, string>> FloorGroups { get; set; }

        private static KeyValuePair<double, string> Group(double from, string name) => new KeyValuePair<double, string>(from, name);

        public string GroupOfFloor(double floor) => FloorGroups.Last(g => floor >= g.Key).Value;

        // the land around has no floors, so it is cut into these
        public IReadOnlyList<LandStep> Land { get; private set; } = new LandStep[0];

        // null when nobody has looked for the textures of its ground yet
        public GroundLook Ground { get; private set; }

        // where the soft light of the level is, null when it has none
        public LightNames Light { get; private set; }

        private static IEnumerable<LandStep> Steps(string note, params double[] heights) => heights.Skip(1).Select((to, i) => new LandStep(heights[i], to, note));

        private Level(string name, string path, params string[] alwaysLoaded)
        {
            Name = name;
            Path = path;
            AlwaysLoaded = alwaysLoaded;
        }

        private List<EbxAssetEntry> rooms;
        private uint filesRead;

        // looking through all files of the game takes long, so again only when there are more or fewer
        public IReadOnlyList<EbxAssetEntry> Rooms()
        {
            if (rooms == null || filesRead != App.AssetManager.GetEbxCount())
            {
                filesRead = App.AssetManager.GetEbxCount();
                rooms = FindRooms().ToList();
            }
            return rooms;
        }

        private IEnumerable<EbxAssetEntry> FindRooms()
        {
            // asking for a type looks at the type of every file of the game, which takes far longer than its name
            HashSet<string> withLayers = new HashSet<string>(App.AssetManager.EnumerateEbx()
                .Where(e => IsInRoom(e.Name) && IsOfType(e, "WorldPartData")).Select(e => RoomPathOf(e.Name)), StringComparer.OrdinalIgnoreCase);
            // the others are cutscenes and conversations
            return App.AssetManager.EnumerateEbx().Where(e => withLayers.Contains(e.Name) && IsOfType(e, "SubWorldData") && RoomKinds.Any(k => e.Filename.StartsWith(k, StringComparison.OrdinalIgnoreCase)) && App.AssetManager.GetEbxEntry(Models.MaterialsOf(e)) != null)
                .OrderBy(e => e.Filename, StringComparer.OrdinalIgnoreCase);
        }

        private static bool IsOfType(EbxAssetEntry entry, string type) => entry.Type != null && TypeLibrary.IsSubClassOf(entry.Type, type);

        public bool IsInside(string name) => name.StartsWith(Path, StringComparison.OrdinalIgnoreCase);

        private bool IsInRoom(string name) => IsInside(name) && name.IndexOf('/', Path.Length) != -1;

        private string RoomPathOf(string layerName) => layerName.Substring(0, layerName.IndexOf('/', Path.Length));

        public static string FriendlyName(string fileName) => KnownRooms.TryGetValue(fileName, out string name) ? name : "";
    }
}
