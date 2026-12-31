using Frosty.Core;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Frosty.ModSupport
{
    // one mod's copy of a file that several mods can change
    public sealed class ModFileCopy
    {
        public string Mod;
        public int ModIndex; // the mod's place in the load order
        public Sha1 Sha1;
        public byte[] Data;
    }

    // the spot of every new hair on its slider, kept for good since saves remember a hair by it
    public sealed class DaiHairSpots
    {
        public Dictionary<string, Dictionary<string, int>> Spots { get; set; } = new Dictionary<string, Dictionary<string, int>>();
    }

    // [DAI fix] a new hair is an extra entry in the creator's slider, the hair list, the player files and the model lists; the entries of all applied mods are put together instead of only the last mod's files being used
    public sealed class DaiHairLists
    {
        public const string SpotsKey = "DaiHairSpots";

        // per race, the most that was tried in game
        private const int MaxNewHairs = 100;

        private const string SliderFile = "systems/charactercreation/charactercreationlogicprefab";
        private const string ModelListEnd = "/meshvariationdb_win32";
        private static readonly Regex s_listFile = new Regex(@"^da3/actors/morphtargets/(human|elf|dwarf|qunari)(male|female)targets$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex s_playerFile = new Regex(@"^da3/actors/party/(?:specializations/gen_partymember_(?:mage|rogue|warrior)_inquisitor_(?<sex>male|female)_(?<race>human|elf|dwarf|qunari)(?:_paperdoll)?|gen_partymember_(?<race>human|elf|dwarf|qunari)_(?<sex>male|female)_chargen_npc)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly string[] s_races = { "human", "elf", "dwarf", "qunari", "human" }; // the last one is Hawke

        public static bool Enabled => ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition)
            && Config.Get<bool>(Frosty.Core.Windows.DaiPatchVersionOptionsData.CombineHairModsKey, true, ConfigScope.Game);

        private static bool IsSlider(string name) => name.Equals(SliderFile, StringComparison.OrdinalIgnoreCase);
        private static bool IsHairList(string name) => s_listFile.IsMatch(name);
        private static bool IsModelList(string name) => name.EndsWith(ModelListEnd, StringComparison.OrdinalIgnoreCase);
        public static bool IsHairFile(string name) => IsSlider(name) || IsHairList(name) || s_playerFile.IsMatch(name) || IsModelList(name);

        private sealed class Hair
        {
            public string Name; // the bundle and the mesh, mods can use the same bundle name
            public PointerRef Mesh;
            public object Bundle; // null when no mod has it in a player file
            public ModFileCopy Mod;
        }

        private sealed class Race
        {
            public string Key;
            public int GameCount;
            public bool Failed;
            public Dictionary<int, Dictionary<int, string>> Numbers = new Dictionary<int, Dictionary<int, string>>(); // per mod, list number to hair name
            public HashSet<PointerRef> Meshes = new HashSet<PointerRef>(); // also of hairs that are left out
            public List<Hair> Hairs = new List<Hair>();
            public int StandIn => Math.Min(3, GameCount - 1); // the game's unused hair H

            public int NumberOf(string hair)
            {
                int index = Hairs.FindIndex(other => other.Name == hair);
                return (index == -1) ? StandIn : GameCount + index;
            }
        }

        private sealed class Spot
        {
            public object Style;
            public string Look;
            public string Hair; // a new hair's name
            public bool IsUnknown; // a number past the end of the list
            public string Key;
        }

        private readonly Func<string, EbxAsset> m_game;
        private readonly Func<ModFileCopy, EbxAsset> m_read;
        private readonly Func<Guid, bool> m_hasFile;
        private readonly DaiHairSpots m_spots;
        private readonly Dictionary<string, Race> m_races = new Dictionary<string, Race>();
        private readonly Dictionary<string, EbxAsset> m_gameFiles = new Dictionary<string, EbxAsset>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<ModFileCopy, EbxAsset> m_copies = new Dictionary<ModFileCopy, EbxAsset>();
        private Dictionary<string, List<ModFileCopy>> m_files;
        private HashSet<int> m_sliderMods;

        public List<string> Log { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();

        public DaiHairLists(Func<string, EbxAsset> game, Func<ModFileCopy, EbxAsset> read, Func<Guid, bool> hasFile, DaiHairSpots spots)
        {
            m_game = game;
            m_read = read;
            m_hasFile = hasFile;
            m_spots = spots;
        }

        // the copies are in load order, the last one wins; returns the files that have to change
        public Dictionary<string, EbxAsset> Combine(IDictionary<string, List<ModFileCopy>> files)
        {
            m_files = new Dictionary<string, List<ModFileCopy>>(files, StringComparer.OrdinalIgnoreCase);
            Dictionary<string, EbxAsset> result = new Dictionary<string, EbxAsset>();
            if (!m_files.Keys.Any(name => IsHairList(name) || IsSlider(name)))
                return result;
            m_sliderMods = new HashSet<int>(m_files.Where(file => IsSlider(file.Key)).SelectMany(file => file.Value).Select(copy => copy.ModIndex));

            foreach (string key in s_races.Distinct().SelectMany(race => new[] { race + "male", race + "female" }))
            {
                Race race = new Race() { Key = key };
                m_races.Add(key, race);
                Dictionary<string, EbxAsset> changed = new Dictionary<string, EbxAsset>();
                try
                {
                    FindHairs(race);
                    if (race.Numbers.Count > 0)
                    {
                        CombineHairList(race, changed);
                        CombinePlayerFiles(race, changed);
                    }
                    foreach (KeyValuePair<string, EbxAsset> file in changed)
                        result.Add(file.Key, file.Value);
                }
                catch (InvalidDataException e)
                {
                    race.Failed = true;
                    race.Hairs.Clear();
                    race.Meshes.Clear();
                    Warnings.Add($"the new hairs for {key} can't be combined, so only the last mod's are used ({e.Message})");
                }
            }

            CombineSlider(result);
            CombineModelLists(result);
            return result;
        }

        // these are shared and stay as they are; what gets changed is read again with m_game or m_read
        private EbxAsset ReadGame(string name)
        {
            if (!m_gameFiles.TryGetValue(name, out EbxAsset asset))
                m_gameFiles.Add(name, asset = m_game(name));
            return asset;
        }

        private EbxAsset Read(ModFileCopy copy)
        {
            if (!m_copies.TryGetValue(copy, out EbxAsset asset))
                m_copies.Add(copy, asset = m_read(copy));
            return asset;
        }

        private static string RaceOf(string name)
        {
            Match match = s_listFile.Match(name);
            if (match.Success)
                return (match.Groups[1].Value + match.Groups[2].Value).ToLowerInvariant();
            match = s_playerFile.Match(name);
            return match.Success ? (match.Groups["race"].Value + match.Groups["sex"].Value).ToLowerInvariant() : null;
        }

        private static string BundleName(object bundle) => ((dynamic)bundle).Name.ToString().ToLowerInvariant();

        // the hair list holds one part per head
        private static IList HairList(EbxAsset asset, out int heads, out int count)
        {
            dynamic root = asset.RootObject;
            IList meshes = root.HairMeshAssets;
            heads = Math.Max(1, (int)root.HeadMeshAssets.Count);
            count = meshes.Count / heads;
            if (count == 0 || meshes.Count % heads != 0)
                throw new InvalidDataException("the hair list doesn't fit the number of heads");
            return meshes;
        }

        private void FindHairs(Race race)
        {
            HairList(ReadGame("da3/actors/morphtargets/" + race.Key + "targets"), out _, out race.GameCount);
            List<KeyValuePair<string, List<ModFileCopy>>> files = m_files.Where(file => RaceOf(file.Key) == race.Key).ToList();
            List<List<ModFileCopy>> playerFiles = files.Where(file => !IsHairList(file.Key)).Select(file => file.Value).ToList();
            HashSet<int> listMods = new HashSet<int>(files.Where(file => IsHairList(file.Key)).SelectMany(file => file.Value).Select(copy => copy.ModIndex));
            Dictionary<string, Hair> hairs = new Dictionary<string, Hair>();

            foreach (ModFileCopy copy in files.Where(file => IsHairList(file.Key)).SelectMany(file => file.Value))
            {
                IList meshes = HairList(Read(copy), out int heads, out int count);
                if (count < race.GameCount)
                    throw new InvalidDataException(copy.Mod + " removes hairs");
                if (Enumerable.Range(0, meshes.Count).Any(i => i % count >= race.GameCount && !((PointerRef)meshes[i]).Equals((PointerRef)meshes[i % count])))
                    throw new InvalidDataException(copy.Mod + " has a new hair that isn't the same for every head");

                // a mod can come in parts, then its player files are in another one
                List<IList> own = playerFiles.SelectMany(file => file).Where(other => other.ModIndex == copy.ModIndex).SelectMany(other => BundleLists(Read(other))).ToList();
                List<List<IList>> parts = playerFiles.SelectMany(file => file).Where(other => !listMods.Contains(other.ModIndex)).GroupBy(other => other.ModIndex).OrderBy(mod => Math.Abs(mod.Key - copy.ModIndex)).ThenBy(mod => mod.Key).Select(mod => mod.SelectMany(other => BundleLists(Read(other))).ToList()).ToList();
                Dictionary<int, string> numbers = new Dictionary<int, string>();
                for (int i = race.GameCount; i < count; i++)
                {
                    PointerRef mesh = (PointerRef)meshes[i];
                    HashSet<string> taken = new HashSet<string>(hairs.Values.Where(hair => hair.Bundle != null && hair.Mod.ModIndex != copy.ModIndex && !hair.Mesh.Equals(mesh)).Select(hair => BundleName(hair.Bundle)));
                    object BundleIn(List<IList> lists) => lists.Where(list => list.Count > i && BundleName(list[i]) != "").Select(list => list[i]).GroupBy(BundleName).OrderByDescending(group => group.Count()).FirstOrDefault()?.First();
                    object bundle = BundleIn(own);
                    if (bundle == null)
                    {
                        // the bundle's own model list tells which hair it is for
                        List<object> others = parts.Select(BundleIn).Where(other => other != null).ToList();
                        bundle = others.FirstOrDefault(other => ModelLists(other).Any(list => HasMesh(list, mesh))) ?? others.FirstOrDefault(other => ModelLists(other).Count == 0 && !taken.Contains(BundleName(other)));
                    }
                    string name = ((bundle != null) ? BundleName(bundle) : "") + "#" + mesh.External.FileGuid;
                    numbers[i] = name;
                    hairs[name] = new Hair() { Name = name, Mesh = mesh, Bundle = bundle, Mod = copy };
                    race.Meshes.Add(mesh);
                }
                if (numbers.Count > 0)
                    race.Numbers[copy.ModIndex] = numbers;
            }

            // the mod that wins the load order comes first, so its files can stay as they are
            foreach (KeyValuePair<int, Dictionary<int, string>> mod in race.Numbers.OrderByDescending(mod => mod.Key))
                race.Hairs.AddRange(mod.Value.OrderBy(number => number.Key).Select(number => hairs[number.Value]).Where(hair => !race.Hairs.Contains(hair)).Distinct().ToList());

            // two mods with a hair of the same name: the last one's files replace the other's
            foreach (Hair hair in race.Hairs.Where(hair => !hair.Name.StartsWith("#")).GroupBy(hair => hair.Name.Split('#')[0]).Where(group => group.Count() > 1).SelectMany(group => group).Where(hair => !m_hasFile(hair.Mesh.External.FileGuid)).ToList())
            {
                race.Hairs.Remove(hair);
                Warnings.Add($"{ShortName(hair.Name)} from {hair.Mod.Mod} is left out, another mod has a hair with the same name");
            }

            if (race.Numbers.Count == 0)
                return;
            KeepSpotsOfUpdates(race);

            // hairs a save can already have go first
            HashSet<Hair> fitting = new HashSet<Hair>(race.Hairs.OrderByDescending(hair => IsRemembered(race, hair)).Take(MaxNewHairs));
            foreach (IGrouping<string, Hair> mod in race.Hairs.Where(hair => !fitting.Contains(hair)).GroupBy(hair => hair.Mod.Mod))
                Warnings.Add($"only {MaxNewHairs} new hairs for {race.Key} are added, more than that isn't tested. Left out from {mod.Key}: {Names(mod)}. Hairs you already had go first, then the mods that win the load order");
            race.Hairs.RemoveAll(hair => !fitting.Contains(hair));
            foreach (IGrouping<string, Hair> mod in race.Hairs.Where(hair => hair.Bundle == null).GroupBy(hair => hair.Mod.Mod))
                Warnings.Add($"{mod.Key} has {mod.Count()} new hair(s) for {race.Key} without a bundle in the player files, so they may not show up");
        }

        private List<ModFileCopy> ModelLists(object bundle) => m_files.TryGetValue(BundleName(bundle) + ModelListEnd, out List<ModFileCopy> lists) ? lists : new List<ModFileCopy>();
        private bool HasMesh(ModFileCopy modelList, PointerRef mesh) => ((IEnumerable)((dynamic)Read(modelList).RootObject).Entries).Cast<object>().Any(entry => ((PointerRef)((dynamic)entry).Mesh).Equals(mesh));

        // the new version of a hair can have another mesh under the same name, it takes over the old one's spot
        private void KeepSpotsOfUpdates(Race race)
        {
            HashSet<string> applied = new HashSet<string>(race.Numbers.Values.SelectMany(numbers => numbers.Values));
            foreach (Dictionary<string, int> spots in m_spots.Spots.Where(set => set.Value != null && RaceKeyOf(set.Key) == race.Key).Select(set => set.Value))
            {
                foreach (Hair hair in race.Hairs.Where(hair => !hair.Name.StartsWith("#") && !spots.Keys.Any(key => key.StartsWith(hair.Name + " "))))
                {
                    string old = spots.Keys.FirstOrDefault(key => key.StartsWith(hair.Name.Split('#')[0] + "#") && !applied.Contains(key.Substring(0, key.LastIndexOf(' '))));
                    if (old == null)
                        continue;
                    spots[hair.Name + old.Substring(old.LastIndexOf(' '))] = spots[old];
                    spots.Remove(old);
                    Log.Add($"{ShortName(hair.Name)} from {hair.Mod.Mod} takes over the spot of an earlier hair with the same name");
                }
            }
        }

        private bool IsRemembered(Race race, Hair hair) => m_spots.Spots.Any(set => set.Value != null && RaceKeyOf(set.Key) == race.Key && set.Value.Keys.Any(key => key.StartsWith(hair.Name + " ")));

        // the numbers a slider without its own hair list goes by: the list of a mod without a slider, or else of the mod right below it
        private Dictionary<int, string> NumbersOf(Race race, int mod)
        {
            if (race.Numbers.TryGetValue(mod, out Dictionary<int, string> own))
                return own;
            List<int> mods = race.Numbers.Keys.Where(other => !m_sliderMods.Contains(other)).ToList();
            if (mods.Count == 0)
                mods = race.Numbers.Keys.ToList();
            return (mods.Count > 0) ? race.Numbers[mods.Where(other => other < mod).DefaultIfEmpty(mods.Max()).Max()] : new Dictionary<int, string>();
        }

        private static string ShortName(string hair)
        {
            string bundle = hair.Split('#')[0];
            return (bundle == "") ? "a hair without a name" : Regex.Replace(bundle.Substring(bundle.LastIndexOf('/') + 1), "_morphbpb$", "", RegexOptions.IgnoreCase);
        }

        private static string Names(IEnumerable<Hair> hairs) => string.Join(", ", hairs.Take(10).Select(hair => ShortName(hair.Name))) + ((hairs.Count() > 10) ? $" and {hairs.Count() - 10} more" : "");

        private static string SpotName(Spot spot) => (spot.Hair != null) ? ShortName(spot.Hair) : spot.IsUnknown ? "a hair that isn't in any hair list" : "a look with one of the game's hairs";

        // the last mod that changes more than its new hairs stays the base, otherwise (null) the game's file does
        private ModFileCopy FindBase(string name, Func<EbxAsset, string> withoutNewHairs)
        {
            string game = withoutNewHairs(ReadGame(name));
            return m_files[name].AsEnumerable().Reverse().FirstOrDefault(copy => withoutNewHairs(Read(copy)) != game);
        }

        private EbxAsset ReadBase(string name, ModFileCopy from) => (from != null) ? m_read(from) : m_game(name);

        private void AddResult(Dictionary<string, EbxAsset> result, string name, EbxAsset combined, string winner = null)
        {
            if (EbxText.Of(combined) != (winner ?? EbxText.Of(Read(m_files[name].Last()))))
                result.Add(name, combined);
        }

        private void CombineHairList(Race race, Dictionary<string, EbxAsset> result)
        {
            string name = m_files.Keys.First(file => IsHairList(file) && RaceOf(file) == race.Key);
            EbxAsset combined = ReadBase(name, FindBase(name, asset =>
            {
                IList own = HairList(asset, out _, out int size);
                return EbxText.Of(asset, list => ReferenceEquals(list, own) ? list.Cast<object>().Where((mesh, i) => i % size < race.GameCount) : null);
            }));

            IList meshes = HairList(combined, out int heads, out int count);
            List<object> old = meshes.Cast<object>().ToList();
            meshes.Clear();
            for (int head = 0; head < heads; head++)
            {
                foreach (object mesh in old.Skip(head * count).Take(race.GameCount).Concat(race.Hairs.Select(hair => (object)hair.Mesh)))
                    meshes.Add(mesh);
            }
            AddResult(result, name, combined);
        }

        private static List<IList> BundleLists(EbxAsset asset)
        {
            List<IList> lists = new List<IList>();
            EbxText.Reach(asset.Objects, (property, value) => { if (property == "HairMeshBundles") lists.Add((IList)value); });
            return lists;
        }

        private void CombinePlayerFiles(Race race, Dictionary<string, EbxAsset> result)
        {
            foreach (string name in m_files.Keys.Where(file => s_playerFile.IsMatch(file) && RaceOf(file) == race.Key))
            {
                // a single mod whose numbers are already right needs nothing
                if (m_files[name].Count == 1 && BundleLists(Read(m_files[name][0])).All(list => list.Cast<object>().Skip(race.GameCount).Select(BundleName).SequenceEqual(race.Hairs.Select(hair => (hair.Bundle != null) ? BundleName(hair.Bundle) : null))))
                    continue;

                ModFileCopy from = (m_files[name].Count == 1) ? m_files[name][0] : FindBase(name, asset =>
                {
                    List<IList> own = BundleLists(asset);
                    return EbxText.Of(asset, list => own.Any(hairs => ReferenceEquals(hairs, list)) ? list.Cast<object>().Take(race.GameCount) : null);
                });
                EbxAsset combined = ReadBase(name, from);
                foreach (IList list in BundleLists(combined))
                {
                    if (list.Count < race.GameCount)
                        throw new InvalidDataException($"{from?.Mod ?? "the game"} has too few hairs in {name}");
                    while (list.Count > race.GameCount)
                        list.RemoveAt(list.Count - 1);
                    foreach (Hair hair in race.Hairs)
                        list.Add(hair.Bundle ?? list[race.StandIn]);
                }
                AddResult(result, name, combined);
            }
        }

        // every slider that picks a hair, with the race it belongs to
        private static IEnumerable<KeyValuePair<string, dynamic>> HairSliders(EbxAsset asset)
        {
            foreach (dynamic config in asset.Objects.Where(obj => obj.GetType().Name == "UIHeadMorphConfiguration"))
            {
                int race = (int)config.RaceOverrideType;
                if (race < 0 || race >= s_races.Length)
                    continue;
                string key = race + (((int)config.GenderOverrideType == 0) ? "male" : "female");
                foreach (dynamic slider in EbxText.Reach(new[] { (object)config }).Where(obj => obj.GetType().Name == "UIHeadMorphSliderStyle"))
                {
                    if (((IEnumerable)slider.RuntimeStyleChooser).Cast<object>().Any(style => HairPreset(style) != null))
                        yield return new KeyValuePair<string, dynamic>(key + " " + slider.UsageId.ToString(), slider);
                }
            }
        }

        private static string RaceKeyOf(string slider) => s_races[slider[0] - '0'] + slider.Substring(1, slider.IndexOf(' ') - 1);
        private Race RaceOfSlider(string slider) => m_races[RaceKeyOf(slider)];

        private static dynamic HairPreset(object style) => ((IEnumerable)((dynamic)style).RuntimePresetStyle).Cast<object>().FirstOrDefault(preset => ((dynamic)preset).PresetType.ToString().EndsWith("_Hair"));

        private static void SetHair(object style, int number)
        {
            IList presets = ((dynamic)style).RuntimePresetStyle;
            for (int i = 0; i < presets.Count; i++)
            {
                dynamic preset = presets[i];
                if (!preset.PresetType.ToString().EndsWith("_Hair"))
                    continue;
                preset.Value = Convert.ChangeType((number == -1 && preset.Value is uint) ? (object)uint.MaxValue : number, preset.Value.GetType());
                presets[i] = preset;
            }
        }

        // gives every spot a text that doesn't depend on the numbers a mod uses, and new ones a key to remember them by
        private List<Spot> ReadSpots(dynamic slider, Race race, int mod, List<Spot> game, out bool onlyAdds)
        {
            List<Spot> spots = new List<Spot>();
            Dictionary<string, int> left = new Dictionary<string, int>();
            foreach (Spot spot in game ?? new List<Spot>())
                left[spot.Look] = (left.TryGetValue(spot.Look, out int n) ? n : 0) + 1;

            bool hasOwnList = race.Numbers.ContainsKey(mod);
            Dictionary<int, string> numbers = NumbersOf(race, mod);
            Dictionary<string, int> seen = new Dictionary<string, int>();
            List<object> styles = ((IEnumerable)slider.RuntimeStyleChooser).Cast<object>().ToList();
            List<int> hairs = styles.Select(style => (HairPreset(style) is object preset) ? unchecked((int)(long)((dynamic)preset).Value) : -1).ToList();
            for (int i = 0; i < styles.Count; i++)
            {
                int number = hairs[i];
                Spot spot = new Spot() { Style = styles[i] };
                if (number >= race.GameCount)
                {
                    // the game's slider for qunari women already has a spot with the first free number, that one isn't the mod's
                    bool isGames = game != null && game.Any(other => other.Look.StartsWith("? " + number + " ")) && i == hairs.IndexOf(number) && (!hasOwnList || hairs.LastIndexOf(number) > i);
                    if (game != null && !isGames && numbers.TryGetValue(number, out string name))
                        spot.Hair = name;
                    spot.IsUnknown = spot.Hair == null;
                }
                spot.Look = (spot.Hair ?? (spot.IsUnknown ? "? " + number : (number >= 0) ? "#" + number : "")) + " " + EbxText.OfValue(spot.Style, "HairNumber");
                spots.Add(spot);
                if (game == null || (left.TryGetValue(spot.Look, out int rest) && rest > 0))
                {
                    if (game != null)
                        left[spot.Look]--;
                    continue;
                }
                string key = spot.Hair ?? "look " + EbxText.Hash(spot.Look);
                seen[key] = (seen.TryGetValue(key, out int times) ? times : 0) + 1;
                spot.Key = key + " " + seen[key];
            }
            onlyAdds = game != null && spots.Count >= game.Count && !game.Where((spot, i) => spot.Look != spots[i].Look).Any();
            return spots;
        }

        private void CombineSlider(Dictionary<string, EbxAsset> result)
        {
            string file = m_files.Keys.FirstOrDefault(IsSlider);
            if (file == null)
                return;

            bool Skips(string slider) => RaceOfSlider(slider).Failed;
            Dictionary<string, List<Spot>> gameSpots = HairSliders(ReadGame(file)).Where(slider => !Skips(slider.Key)).ToDictionary(slider => slider.Key, slider => (List<Spot>)ReadSpots(slider.Value, RaceOfSlider(slider.Key), -1, null, out bool _));
            string WithoutNew(EbxAsset asset, int mod)
            {
                Dictionary<object, int> keep = new Dictionary<object, int>(ReferenceComparer.Instance);
                foreach (KeyValuePair<string, dynamic> slider in HairSliders(asset))
                {
                    if (!gameSpots.TryGetValue(slider.Key, out List<Spot> game))
                        continue;
                    ReadSpots(slider.Value, RaceOfSlider(slider.Key), mod, game, out bool onlyAdds);
                    if (onlyAdds)
                        keep[(object)slider.Value.RuntimeStyleChooser] = game.Count;
                }
                return EbxText.Of(asset, list => keep.TryGetValue(list, out int count) ? list.Cast<object>().Take(count) : null);
            }

            string gameText = WithoutNew(ReadGame(file), -1);
            string winner = EbxText.Of(Read(m_files[file].Last()));
            ModFileCopy from = m_files[file].AsEnumerable().Reverse().FirstOrDefault(copy => WithoutNew(Read(copy), copy.ModIndex) != gameText);
            EbxAsset combined = ReadBase(file, from);
            HashSet<string> shown = new HashSet<string>();

            // from here on the spots of the mods' own copies move into the combined file
            List<KeyValuePair<ModFileCopy, List<KeyValuePair<string, dynamic>>>> donors = m_files[file].AsEnumerable().Reverse().Select(copy => new KeyValuePair<ModFileCopy, List<KeyValuePair<string, dynamic>>>(copy, HairSliders(Read(copy)).ToList())).ToList();
            Lazy<List<KeyValuePair<string, dynamic>>> spare = new Lazy<List<KeyValuePair<string, dynamic>>>(() => HairSliders(m_game(file)).ToList());

            foreach (KeyValuePair<string, dynamic> slider in HairSliders(combined).ToList())
            {
                if (!gameSpots.TryGetValue(slider.Key, out List<Spot> game))
                    continue;
                Race race = RaceOfSlider(slider.Key);
                IList styles = slider.Value.RuntimeStyleChooser;

                List<Spot> spots = ReadSpots(slider.Value, race, from?.ModIndex ?? -1, game, out bool onlyAdds);
                int ownCount = onlyAdds ? game.Count : Math.Max(spots.FindLastIndex(spot => spot.Hair == null) + 1, (spots.Count < game.Count) ? 0 : game.Count);
                spots.RemoveRange(ownCount, spots.Count - ownCount);
                HashSet<string> have = new HashSet<string>(spots.Where(spot => spot.Key != null).Select(spot => spot.Key));

                // spots a mod adds, the winning mod's first; what it changes in the game's own spots follows the load order
                List<KeyValuePair<Spot, ModFileCopy>> added = new List<KeyValuePair<Spot, ModFileCopy>>();
                foreach (KeyValuePair<ModFileCopy, List<KeyValuePair<string, dynamic>>> donor in donors)
                {
                    foreach (KeyValuePair<string, dynamic> other in donor.Value.Where(other => other.Key == slider.Key))
                    {
                        List<Spot> otherSpots = ReadSpots(other.Value, race, donor.Key.ModIndex, game, out bool otherOnlyAdds);
                        List<Spot> adds = otherSpots.Where((spot, i) => spot.Key != null && ((spot.Hair != null) ? race.Hairs.Any(hair => hair.Name == spot.Hair) : spot.IsUnknown || (otherOnlyAdds && i >= game.Count)) && have.Add(spot.Key)).ToList();
                        added.AddRange(adds.Select(spot => new KeyValuePair<Spot, ModFileCopy>(spot, donor.Key)));
                        foreach (Spot spot in adds.Where(spot => spot.Hair != null && otherSpots.Count >= game.Count && otherSpots.IndexOf(spot) < Math.Min(ownCount, game.Count) && donor.Key != from))
                            Warnings.Add($"{donor.Key.Mod} puts {SpotName(spot)} on spot {otherSpots.IndexOf(spot) + 1} of the Hair slider ({race.Key}), which {from?.Mod ?? "the game"} uses for another look. It gets a spot of its own while both are applied, so it may have to be picked again");
                        if (otherSpots.Any(spot => spot.IsUnknown && spot.Key != null))
                            Warnings.Add($"{donor.Key.Mod} has a spot on the Hair slider ({race.Key}) for a hair that isn't in any hair list");
                    }
                }

                SortedDictionary<int, Spot> places = PlaceSpots(slider.Key, spots, game.Count, added, from);
                foreach (IGrouping<string, KeyValuePair<int, Spot>> mod in places.GroupBy(place => added.First(pair => pair.Key == place.Value).Value.Mod))
                {
                    string where = $"to the Hair slider ({((slider.Key[0] == '4') ? "Hawke, " : "")}{race.Key})";
                    if (mod.Count() > 10)
                        Log.Add($"{mod.Key} adds {mod.Count()} hairs {where}, spots {mod.First().Key + 1} to {mod.Last().Key + 1}");
                    else
                        Log.AddRange(mod.Select(place => $"{mod.Key} adds {SpotName(place.Value)} {where}, spot {place.Key + 1}"));
                }

                shown.UnionWith(spots.Concat(places.Values).Where(spot => spot.Hair != null).Select(spot => spot.Hair));
                while (styles.Count > spots.Count)
                    styles.RemoveAt(styles.Count - 1);
                foreach (Spot spot in spots)
                    Renumber(spot, race);
                object standIn = null;
                for (int place = styles.Count; places.Count > 0 && place <= places.Keys.Last(); place++)
                {
                    if (places.TryGetValue(place, out Spot spot))
                    {
                        Renumber(spot, race);
                        styles.Add(spot.Style);
                        continue;
                    }
                    // the mod of this spot isn't applied; without a stand-in the hairs after it would move
                    if (standIn == null)
                    {
                        standIn = spare.Value.First(other => other.Key == slider.Key).Value.RuntimeStyleChooser[game.FindIndex(other => !other.Look.StartsWith(" "))];
                        SetHair(standIn, race.StandIn);
                    }
                    styles.Add(standIn);
                }
            }
            foreach (IGrouping<string, Hair> mod in m_races.Values.SelectMany(race => race.Hairs).Where(hair => !shown.Contains(hair.Name)).GroupBy(hair => hair.Mod.Mod))
                Warnings.Add($"new hairs from {mod.Key} without a spot on the Hair slider: {Names(mod)}");
            AddResult(result, file, combined, winner);
        }

        // a mod with a slider of another length gets its own set of spots, so the hairs are back in their old ones once it is gone
        private SortedDictionary<int, Spot> PlaceSpots(string slider, List<Spot> spots, int gameCount, List<KeyValuePair<Spot, ModFileCopy>> added, ModFileCopy from)
        {
            int first = spots.Count;
            string set = slider + ((first == gameCount) ? "" : " " + first);
            Dictionary<string, int> known = (m_spots.Spots.TryGetValue(set, out Dictionary<string, int> stored) && stored != null) ? stored : new Dictionary<string, int>();
            List<Dictionary<string, int>> others = m_spots.Spots.Where(other => other.Key != set && other.Value != null && (other.Key + " ").StartsWith(slider + " ")).OrderBy(other => other.Key.Length).ThenBy(other => other.Key, StringComparer.Ordinal).Select(other => other.Value).ToList();

            SortedDictionary<int, Spot> places = new SortedDictionary<int, Spot>();
            List<KeyValuePair<Spot, int>> moving = new List<KeyValuePair<Spot, int>>();
            bool isShorter = first < gameCount; // the old spots would leave a gap there
            int end = first + Math.Max(MaxNewHairs, added.Count);
            foreach (Spot spot in added.Select(pair => pair.Key))
            {
                bool isKnown = known.TryGetValue(spot.Key, out int place) && place >= first;
                if (!isKnown)
                    place = others.Where(other => other.ContainsKey(spot.Key)).Select(other => other[spot.Key]).DefaultIfEmpty(-1).First();
                if (place < first || place >= end || (isShorter && !isKnown) || places.ContainsKey(place) || known.Any(other => other.Value == place && other.Key != spot.Key))
                {
                    known.Remove(spot.Key);
                    moving.Add(new KeyValuePair<Spot, int>(spot, place));
                    continue;
                }
                known[spot.Key] = place;
                places.Add(place, spot);
            }
            List<string> takeovers = new List<string>();
            List<string> moves = new List<string>();
            foreach (KeyValuePair<Spot, int> pair in moving)
            {
                // spots that only another set knows stay free, their hairs may come back to them
                List<int> kept = (isShorter ? new List<Dictionary<string, int>>() : others).SelectMany(other => other.Where(entry => !known.ContainsKey(entry.Key))).Select(entry => entry.Value).ToList();
                int place = Math.Max(first, known.Values.Concat(kept).DefaultIfEmpty(-1).Max() + 1);
                if (place >= end)
                {
                    // the slider is as long as it gets, so a hair that isn't applied loses its spot
                    place = Enumerable.Range(first, end - first).Where(i => !places.ContainsKey(i)).OrderBy(i => known.ContainsValue(i) ? 2 : kept.Contains(i) ? 1 : 0).First();
                    foreach (string old in known.Where(entry => entry.Value == place).Select(entry => entry.Key).ToList())
                    {
                        known.Remove(old);
                        takeovers.Add($"the Hair slider is full, so {SpotName(pair.Key)} takes over spot {place + 1} from {(old.Contains("#") ? ShortName(old) : "a look")}, which isn't applied");
                    }
                }
                if (pair.Value >= 0 && pair.Value != place)
                    moves.Add($"{SpotName(pair.Key)} moves from spot {pair.Value + 1} to spot {place + 1} on the Hair slider{((from != null) ? $" while {from.Mod} is applied" : "")}, so it may have to be picked again");
                known[pair.Key.Key] = place;
                places.Add(place, pair.Key);
            }
            Warnings.AddRange((takeovers.Count > 10) ? new List<string>() { $"the Hair slider is full, so {takeovers.Count} new hairs take over the spots of hairs that aren't applied" } : takeovers);
            Warnings.AddRange((moves.Count > 10) ? new List<string>() { $"{moves.Count} new hairs move to other spots on the Hair slider{((from != null) ? $" while {from.Mod} is applied" : "")}, so they may have to be picked again" } : moves);
            for (int i = gameCount; i < first; i++)
            {
                if (spots[i].Hair != null)
                    known[spots[i].Key] = i;
            }
            if (known.Count > 0)
                m_spots.Spots[set] = known;
            return places;
        }

        private static void Renumber(Spot spot, Race race)
        {
            if (spot.Hair != null)
                SetHair(spot.Style, race.NumberOf(spot.Hair));
            else if (spot.IsUnknown && race.Hairs.Count > 0)
                SetHair(spot.Style, -1); // this number belongs to a new hair now
        }

        private void CombineModelLists(Dictionary<string, EbxAsset> result)
        {
            HashSet<PointerRef> newMeshes = new HashSet<PointerRef>(m_races.Values.SelectMany(race => race.Meshes));
            HashSet<PointerRef> used = new HashSet<PointerRef>(m_races.Values.SelectMany(race => race.Hairs).Select(hair => hair.Mesh));
            HashSet<int> hairMods = new HashSet<int>(m_races.Values.SelectMany(race => race.Numbers.Keys));

            foreach (KeyValuePair<string, List<ModFileCopy>> file in m_files.Where(file => IsModelList(file.Key) && file.Value.Count > 1 && file.Value.Any(copy => hairMods.Contains(copy.ModIndex))))
            {
                if (ReadGame(file.Key) == null)
                    continue;

                HashSet<string> gameEntries = new HashSet<string>(((IEnumerable)((dynamic)ReadGame(file.Key).RootObject).Entries).Cast<object>().Select(EntryKey));
                bool IsNew(object entry) => newMeshes.Contains((PointerRef)((dynamic)entry).Mesh) && !gameEntries.Contains(EntryKey(entry));
                EbxAsset combined = ReadBase(file.Key, FindBase(file.Key, asset =>
                {
                    IList own = ((dynamic)asset.RootObject).Entries;
                    return EbxText.Of(asset, list => ReferenceEquals(list, own) ? list.Cast<object>().Where(entry => !IsNew(entry)) : null);
                }));
                IList entries = ((dynamic)combined.RootObject).Entries;
                HashSet<string> have = new HashSet<string>(entries.Cast<object>().Where(IsNew).Select(EntryKey));
                foreach (object entry in file.Value.AsEnumerable().Reverse().SelectMany(copy => ((IEnumerable)((dynamic)Read(copy).RootObject).Entries).Cast<object>()).Where(entry => IsNew(entry) && used.Contains((PointerRef)((dynamic)entry).Mesh) && have.Add(EntryKey(entry))))
                {
                    // the game sorts these by the bytes of the mesh's guid
                    int place = 0;
                    while (place < entries.Count && string.CompareOrdinal(MeshBytes(entries[place]), MeshBytes(entry)) <= 0)
                        place++;
                    entries.Insert(place, entry);
                }
                AddResult(result, file.Key, combined);
            }
        }

        private static string MeshBytes(object entry) => BitConverter.ToString(((PointerRef)((dynamic)entry).Mesh).External.ClassGuid.ToByteArray());
        private static string EntryKey(object entry) => MeshBytes(entry) + " " + ((dynamic)entry).VariationAssetNameHash;
    }

    internal sealed class ReferenceComparer : IEqualityComparer<object>
    {
        public static readonly ReferenceComparer Instance = new ReferenceComparer();
        bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
        public int GetHashCode(object obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
    }

    // an ebx file as a text (hashed), to see whether two files have the same content whatever order their objects are stored in
    internal sealed class EbxText
    {
        private static readonly ConcurrentDictionary<Type, PropertyInfo[]> s_properties = new ConcurrentDictionary<Type, PropertyInfo[]>();
        private static readonly ConcurrentDictionary<Type, bool> s_canPoint = new ConcurrentDictionary<Type, bool>();

        private readonly StringBuilder m_text = new StringBuilder();
        private readonly Dictionary<object, int> m_seen = new Dictionary<object, int>(ReferenceComparer.Instance);
        private readonly Queue<object> m_queue = new Queue<object>();
        private Func<IList, IEnumerable<object>> m_filter;
        private Action<string, object> m_visit;
        private string m_skipHairNumber;
        private bool m_onlyWalk;

        public static string Of(EbxAsset asset, Func<IList, IEnumerable<object>> filter = null)
        {
            EbxText text = new EbxText() { m_filter = filter };
            text.m_text.Append(asset.FileGuid);
            text.Reference(asset.RootObject);
            text.Drain();
            // objects nothing points to, like the ones only other files use
            foreach (object obj in asset.Objects.Where(obj => !text.m_seen.ContainsKey(obj)).OrderBy(obj => (string)((dynamic)obj).GetInstanceGuid().ToString(), StringComparer.Ordinal).ToList())
            {
                text.Reference(obj);
                text.Drain();
            }
            return Hash(text.m_text.ToString());
        }

        public static string OfValue(object value, string skipHairNumber)
        {
            EbxText text = new EbxText() { m_skipHairNumber = skipHairNumber };
            text.Value(value);
            text.Drain();
            return Hash(text.m_text.ToString());
        }

        // the objects and everything they point to inside their file; visit gets every list on the way
        public static List<object> Reach(IEnumerable<object> objects, Action<string, object> visit = null)
        {
            EbxText text = new EbxText() { m_onlyWalk = true, m_visit = visit };
            foreach (object obj in objects)
                text.Reference(obj);
            text.Drain();
            return text.m_seen.Keys.ToList();
        }

        private static bool CanPoint(Type type) => s_canPoint.GetOrAdd(type, t =>
        {
            if (t == typeof(PointerRef) || t == typeof(BoxedValueRef))
                return true;
            if (t.IsGenericType && typeof(IList).IsAssignableFrom(t))
                return CanPoint(t.GetGenericArguments()[0]);
            return !t.IsPrimitive && !t.IsEnum && t.Assembly != typeof(PointerRef).Assembly && t.Assembly != typeof(Guid).Assembly;
        });

        public static string Hash(string text)
        {
            using (SHA1 sha1 = SHA1.Create())
                return BitConverter.ToString(sha1.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "");
        }

        private void Reference(object obj)
        {
            if (!m_seen.TryGetValue(obj, out int number))
            {
                m_seen.Add(obj, number = m_seen.Count);
                m_queue.Enqueue(obj);
            }
            m_text.Append('#').Append(number).Append(';');
        }

        private void Drain()
        {
            while (m_queue.Count > 0)
            {
                object obj = m_queue.Dequeue();
                if (m_onlyWalk)
                {
                    Walk(obj);
                    continue;
                }
                AssetClassGuid guid = ((dynamic)obj).GetInstanceGuid();
                m_text.Append('\n').Append(guid.IsExported ? guid.ExportedGuid.ToString() : "").Append(' ');
                Fields(obj);
            }
        }

        private void Value(object value)
        {
            switch (value)
            {
                case null: m_text.Append("null;"); return;
                case string text: m_text.Append(text.Length).Append(':').Append(text).Append(';'); return;
                case float number: m_text.Append(BitConverter.ToInt32(BitConverter.GetBytes(number), 0)).Append(';'); return;
                case double number: m_text.Append(BitConverter.DoubleToInt64Bits(number)).Append(';'); return;
                case BoxedValueRef boxed: Value(boxed.Value); return;
                case PointerRef pointer:
                    if (pointer.Type == PointerRefType.Internal)
                        Reference(pointer.Internal);
                    else if (pointer.Type == PointerRefType.External)
                        m_text.Append(pointer.External.FileGuid).Append('/').Append(pointer.External.ClassGuid).Append(';');
                    else
                        m_text.Append("null;");
                    return;
                case IList list:
                    m_text.Append('[');
                    foreach (object item in m_filter?.Invoke(list) ?? list.Cast<object>())
                        Value(item);
                    m_text.Append(']');
                    return;
            }
            Type type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || type.Assembly == typeof(PointerRef).Assembly || type.Assembly == typeof(Guid).Assembly)
                m_text.Append(value).Append(';');
            else
                Fields(value);
        }

        private void Fields(object obj)
        {
            Type type = obj.GetType();
            m_text.Append(type.Name).Append('{');
            bool hairPreset = m_skipHairNumber != null && type.Name == "RuntimeStylePreset" && ((dynamic)obj).PresetType.ToString().EndsWith("_Hair");
            foreach (PropertyInfo property in PropertiesOf(type))
            {
                if (hairPreset && property.Name == "Value")
                    continue;
                Value(property.GetValue(obj));
            }
            m_text.Append('}');
        }

        private void Walk(object value)
        {
            if (value is PointerRef pointer)
            {
                if (pointer.Type == PointerRefType.Internal)
                    Reference(pointer.Internal);
            }
            else if (value is IList list)
            {
                foreach (object item in list)
                    Walk(item);
            }
            else if (value is BoxedValueRef boxed)
            {
                if (boxed.Value != null && CanPoint(boxed.Value.GetType()))
                    Walk(boxed.Value);
            }
            else if (value != null)
            {
                foreach (PropertyInfo property in PropertiesOf(value.GetType()))
                {
                    bool isList = typeof(IList).IsAssignableFrom(property.PropertyType);
                    if (!isList && !CanPoint(property.PropertyType))
                        continue;
                    object inside = property.GetValue(value);
                    if (isList)
                        m_visit?.Invoke(property.Name, inside);
                    if (CanPoint(property.PropertyType))
                        Walk(inside);
                }
            }
        }

        private static PropertyInfo[] PropertiesOf(Type type) => s_properties.GetOrAdd(type, t => t.GetProperties().Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0 && !p.Name.StartsWith("__")).OrderBy(p => p.Name, StringComparer.Ordinal).ToArray());
    }
}
