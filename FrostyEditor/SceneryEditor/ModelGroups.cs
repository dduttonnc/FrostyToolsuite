using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace FrostyEditor.Scenery
{
    // sorts models into groups with plain names, by their file name and folder
    public static class ModelGroups
    {
        public const string Other = "Other Things";

        private const string Walls = "Walls and Pillars";
        private const string Floors = "Floors, Roofs and Beams";
        private const string Doors = "Doors and Windows";
        private const string Stairs = "Stairs, Ladders and Railings";
        public const string Furniture = "Furniture";
        private const string Lights = "Lights and Fire";
        private const string Cloth = "Rugs, Flags and Curtains";
        private const string Art = "Pictures and Statues";
        private const string Papers = "Books and Papers";
        private const string Boxes = "Boxes, Barrels and Treasure";
        private const string Food = "Food and Kitchen";
        private const string Tools = "Weapons and Tools";
        private const string Camp = "Camp, Market and Building Site";
        private const string Plants = "Plants and Trees";
        private const string Rocks = "Rocks, Ice and Caves";

        // in the order they are listed
        public static readonly string[] Names = { Walls, Floors, Doors, Stairs, Furniture, Lights, Cloth, Art, Papers, Boxes, Food, Tools, Camp, Plants, Rocks, Other };

        // the first hit counts. "/x/" is a folder, "=x" a whole word of the file name
        private static readonly string[][] Rules =
        {
            new[] { Art, "rockinggr sword_statue paragon" },
            new[] { Lights, "gen_fire lightfloor highlight" },
            new[] { Plants, "=vine" },
            new[] { Camp, "bird_cage brokencart" },
            new[] { Furniture, "throne warroom_top prp_orl_desk" },
            new[] { Tools, "sword _gsw blacksmith_forge" },
            new[] { Rocks, "/caves/ cobweb rockwall cavewall" },
            new[] { Walls, "groinvaultpillar garden_arch gatehouse wall_walkway bedroomwall" },
            new[] { Stairs, "0rr_ 4ss_ 4sr_ 9ss_ stair ladder railing ramp_ _steps floorsteps scaffoldrail" },
            new[] { Doors, "0dd_ 9dd_ 0ow_ door window portcullis drawbridge stainedglass fer_gate wattlegate fer_frame" },
            new[] { Floors, "0ff_ 9ff_ 0cc_ 9cc_" },
            new[] { Walls, "0ww_ 9ww_ 0pp_ 9pp_ 1pp_ set_fer_fort set_fer_wall set_fer_edge set_fer_corner fer_wall vaultwall chimney" },
            new[] { Cloth, "furniture_cover mirror_cover" },
            new[] { Rocks, "rock frozen ice_sheet snowbank stalactite lyrium rubble debris stonepile stone_pallet snow waterfall" },
            new[] { Floors, "roof ceiling beam groin balcony floor supportsframe hut_post" },
            new[] { Walls, "castledeco wallskirt walltrim plinth archlow archlarge stonearch pillar frontwall block_2m" },
            new[] { Tools, "hammer whippingpost archery grindstone dagger =bow staff axe shovel pitchfork broom scrubbrush theodolite shield toolpile dummy warhorn _dgr _ddgr _gax _lsw _mal0 _mce _stf =scale ammobox glove" },
            new[] { Cloth, "flag banner curtain drapery tapestry hangingcloth clothrope pelt tawneyhide velvet sheepskin silk =wool standard_ =pillow pillows =rug clothrug crest" },
            new[] { Lights, "candle candel chandelier torch lantern brazier campfire walllight wallsconce fireplace coalscuttle power_fire" },
            new[] { Papers, "book paper scroll ledger =map mapmarker quill inkwell tome grimoire chart tarot josephinebrush customizer carddeck" },
            new[] { Food, "/food/ /kitchen/ marketbox apple cheese meat orange lemon potato bread sausage turnip =ham =cup mug goblet tankar wine bottle jug bowl dish tray couldron cauldron potion vial spitoon grog banquet cupwood" },
            new[] { Art, "/walltiles/ /portraits/ /posters/ /statues/ /signs/ painting poster statue bust trophy totem sculpture frame04 =lion andraste warrior dragonhead plaque stuffed buzzard shuck goldnug" },
            new[] { Camp, "tent marketstall scaffold plank walkway pulley fence =rope chain cart hay sandbag lumber splitwood woodstack boisdarc pole fishing canoe watercarrier mountainwell splinter wallboards" },
            new[] { Furniture, "chair table bench bed couch divan desk stool shelf cabinet dresser cupboard =cot bunk seat pew mirror pedestal shrine bathtub mrtch" },
            new[] { Boxes, "barrel crate chest box basket sack container keg bucket gold platinum coin jewel loot moneypouch urn vase lowpot =pot =vault =bale" },
            new[] { Plants, "flower plant gardenpot tre_ seadling ivy grass =tree =bush" }
        };

        private static readonly List<KeyValuePair<string, string>> Hints = Rules.SelectMany(r => r[1].Split(' ').Select(w => new KeyValuePair<string, string>(w, r[0]))).ToList();
        private static readonly Regex Word = new Regex("[A-Z]?[a-z]+|[A-Z]+(?![a-z])");
        private static readonly Dictionary<string, string> Known = new Dictionary<string, string>();

        public static string Of(string path)
        {
            if (!Known.TryGetValue(path, out string group))
                Known[path] = group = Find(path);
            return group;
        }

        // tables, shelves, barrels and boxes
        public static bool HoldsThings(string path) => Of(path) == Furniture || Of(path) == Boxes;

        private static string Find(string path)
        {
            string file = path.Substring(path.LastIndexOf('/') + 1), name = file.ToLowerInvariant(), folder = path.Substring(0, path.Length - file.Length).ToLowerInvariant();
            HashSet<string> words = new HashSet<string>(Word.Matches(file).Cast<Match>().Select(m => m.Value.ToLowerInvariant()));
            foreach (KeyValuePair<string, string> hint in Hints)
            {
                string text = hint.Key;
                if (text[0] == '/' ? folder.Contains(text) : text[0] == '=' ? words.Contains(text.Substring(1)) : name.Contains(text))
                    return hint.Value;
            }
            return Other;
        }
    }
}
