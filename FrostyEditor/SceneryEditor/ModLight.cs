using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Frosty.Core;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // while this is open, the project holds soft light that fits its added things. So every mod gets it right, and the project stays as it was
    public sealed class ModLight : IDisposable
    {
        public const string Option = "SceneryEditorFitLight";

        private readonly Dictionary<AssetEntry, ModifiedAssetEntry> before = new Dictionary<AssetEntry, ModifiedAssetEntry>();

        public ModLight(CancellationToken cancelToken)
        {
            bool isOn = Config.Get(Option, true);
            try
            {
                // light from a mod that was imported can also be there without any room
                if (!HideRepair.HasRooms() && !LightFiles.AreChanged(Level.Skyhold))
                    return;
                List<MapItem> added = Surroundings.Added(Level.Skyhold).Where(i => !i.IsFlame && !i.IsHelper && !Surroundings.IsEffect(i) && (i.Times == null || i.Times.Contains(true))).ToList();
                HashSet<MapItem> stored = new HashSet<MapItem>();
                Dictionary<AssetEntry, ModifiedAssetEntry> files = new Dictionary<AssetEntry, ModifiedAssetEntry>();
                try
                {
                    files = Fit(isOn ? added : new List<MapItem>(), stored, cancelToken);
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    stored.Clear();
                    if (isOn && added.Count != 0)
                        Warn(e);
                }
                // one with stored light has to say so, and one that lost it would stay dark
                foreach (IGrouping<EbxAssetEntry, MapItem> room in added.Where(i => stored.Contains(i) || StoredLight.IsWanted(i.Mesh)).GroupBy(i => i.Room))
                {
                    cancelToken.ThrowIfCancellationRequested();
                    foreach (KeyValuePair<AssetEntry, ModifiedAssetEntry> file in new Room(Level.Skyhold, room.Key, true).SetLight(room.Select(i => new KeyValuePair<MapItem, bool>(i, stored.Contains(i)))))
                        files[file.Key] = file.Value;
                }
                foreach (KeyValuePair<AssetEntry, ModifiedAssetEntry> file in files)
                {
                    before[file.Key] = file.Key.ModifiedEntry;
                    file.Key.ModifiedEntry = file.Value;
                }
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                if (isOn)
                    Warn(e);
            }
        }

        private static void Warn(Exception e) => App.Logger.LogWarning("Scenery Editor: the light of added things couldn't be fitted, they get the one of the room around them: {0}", e.GetBaseException().Message);

        // withStored gets those that have stored light then
        private static Dictionary<AssetEntry, ModifiedAssetEntry> Fit(List<MapItem> added, HashSet<MapItem> withStored, CancellationToken cancelToken)
        {
            Dictionary<AssetEntry, ModifiedAssetEntry> nothing = new Dictionary<AssetEntry, ModifiedAssetEntry>();
            if (added.Count == 0 && !LightFiles.AreChanged(Level.Skyhold))
                return nothing;
            LightFiles files = LightFiles.Of(Level.Skyhold);
            if (files == null)
                return nothing;

            List<MapItem> things = added.Count != 0 ? Surroundings.Around(Level.Skyhold, null) : new List<MapItem>();
            StoredLight stored = StoredLight.Of(Level.Skyhold, files, things);
            Dictionary<MapItem, List<LightPatch>> patches = stored != null && added.Count != 0 ? stored.For(added, cancelToken) : new Dictionary<MapItem, List<LightPatch>>();
            List<MapItem> rest = added.Where(i => !patches.ContainsKey(i)).ToList();
            List<AddedZone> zones = rest.Count != 0 ? new LightFinder(files, things, stored).For(rest, cancelToken) : new List<AddedZone>();
            if (zones.Count == 0 && patches.Count == 0 && !files.HasAdded)
                return nothing;
            if (zones.Count > files.MostAdded)
            {
                App.Logger.LogWarning("Scenery Editor: {0} added things need light of their own, but there is only room for {1}. The others get the one of the room around them", zones.Count, files.MostAdded);
                zones = zones.OrderByDescending(z => z.Off).Take(files.MostAdded).ToList();
            }
            Dictionary<AssetEntry, ModifiedAssetEntry> fitted = stored?.Prepare() ?? new Dictionary<AssetEntry, ModifiedAssetEntry>();
            foreach (KeyValuePair<AssetEntry, ModifiedAssetEntry> file in files.Prepare(zones, patches.Values.SelectMany(p => p).ToList(), fitted.Values.Any(p => p != null)))
                fitted[file.Key] = file.Value;
            withStored.UnionWith(patches.Keys);
            int count = added.Count(i => patches.ContainsKey(i) || zones.Any(z => (z.Middle - LightFinder.MiddleOf(i)).LengthSquared < 1e-6));
            if (count != 0)
                App.Logger.Log("Scenery Editor: {0} added {1} light of {2} own in the mod to fit the walls around", count, count == 1 ? "thing gets" : "things get", count == 1 ? "its" : "their");
            return fitted;
        }

        public void Dispose()
        {
            foreach (KeyValuePair<AssetEntry, ModifiedAssetEntry> file in before)
                file.Key.ModifiedEntry = file.Value;
            before.Clear();
        }
    }
}
