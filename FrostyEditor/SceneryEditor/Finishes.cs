using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using Frosty.Core;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // the material settings the game gives its own things, by room and model. The same model has them in one place and not in another
    public static class Finishes
    {
        private struct Known
        {
            public Point3D Spot;
            public int Member;
            public int Instance;
            public EbxAssetEntry Finish;
        }

        private static readonly Dictionary<EbxAssetEntry, ILookup<EbxAssetEntry, Known>> ByRoom = new Dictionary<EbxAssetEntry, ILookup<EbxAssetEntry, Known>>();

        // the map reads the rooms anyway, on another thread than the window
        public static void Remember(EbxAssetEntry room, IEnumerable<FixedPiece> pieces)
        {
            ILookup<EbxAssetEntry, Known> known = pieces.Where(p => !p.IsNew && p.Model != null)
                .ToLookup(p => p.Model, p => new Known { Spot = new Point3D(p.Place.OffsetX, p.Place.OffsetY, p.Place.OffsetZ), Member = p.Member, Instance = p.Instance, Finish = p.Finish });
            lock (ByRoom)
                ByRoom[room] = known;
        }

        private static ILookup<EbxAssetEntry, Known> In(EbxAssetEntry room)
        {
            lock (ByRoom)
            {
                if (ByRoom.TryGetValue(room, out ILookup<EbxAssetEntry, Known> known))
                    return known;
            }
            List<FixedPiece> pieces = new List<FixedPiece>();
            try
            {
                RoomFile file = new RoomFile(room, false);
                foreach (object group in file.Asset.IsValid ? file.Asset.Objects.Where(o => o.GetType().Name == "StaticModelGroupEntityData") : new object[0])
                    pieces.AddRange(Surroundings.FixedIn(file, group));
            }
            catch (System.Exception e)
            {
                App.Logger.LogWarning("Scenery Editor: the looks in {0} couldn't be read: {1}", room.Filename, e.Message);
            }
            Remember(room, pieces);
            return In(room);
        }

        // what the game's nearest one of this model has, that fits nearly always. Or the nearest one that this room can use
        public static EbxAssetEntry Near(Level level, EbxAssetEntry room, EbxAssetEntry model, Triple spot, bool isWanted = false)
        {
            Point3D at = new Point3D(spot.X, spot.Y, spot.Z);
            IEnumerable<Known> all = level.Rooms().Where(r => r == room || Surroundings.IsOnMap(r)).SelectMany(r => In(r)[model]);
            if (isWanted)
            {
                HashSet<EbxAssetEntry> usable = new HashSet<EbxAssetEntry>(all.Select(k => k.Finish).Distinct().Where(f => IsUsable(level, room, f)));
                all = all.Where(k => usable.Contains(k.Finish));
            }
            return all.OrderBy(k => (k.Spot - at).LengthSquared).FirstOrDefault().Finish;
        }

        // a few rooms have no fixed group that could take it
        private static bool IsUsable(Level level, EbxAssetEntry room, EbxAssetEntry finish) => Models.IsLoadedIn(level, room, finish) && In(room).Count != 0;

        // a moved one has what it had at its old place, and the game's loose things have none
        public static EbxAssetEntry For(Level level, EbxAssetEntry room, Piece piece)
        {
            EbxAssetEntry model = App.AssetManager.GetEbxEntry(piece.ModelPath);
            EbxAssetEntry finish = null;
            if (piece.IsModel && model != null && !MapItem.IsTreeModel(model.Filename))
            {
                if (!Surroundings.FindOrigin(level, piece.Id, out EbxAssetEntry from, out int member, out int instance))
                    finish = Near(level, room, model, piece.Transform.Position);
                else if (member >= 0)
                    finish = In(from)[model].Where(k => k.Member == member && k.Instance == instance).Select(k => k.Finish).DefaultIfEmpty(Near(level, room, model, piece.Transform.Position)).First();
            }
            return IsUsable(level, room, finish) ? finish : null;
        }
    }
}
