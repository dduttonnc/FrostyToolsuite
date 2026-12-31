using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using Frosty.Core;
using FrostySdk.Ebx;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // what in the changes of a project most likely isn't meant. It only reads
    public class SceneryCheck
    {
        public class Kind
        {
            public string Name { get; }
            public string Reason { get; }

            // the mod works in the game all the same
            public bool IsHarmless { get; }

            // how the box before an export says it, for one and for more
            private readonly string one;
            private readonly string more;

            public Kind(string name, string reason, string inOne, string inMore, bool isHarmless = false)
            {
                Name = name;
                Reason = reason;
                one = inOne;
                more = inMore;
                IsHarmless = isHarmless;
            }

            public string Say(int count) => count == 1 ? one : string.Format(more, count);
        }

        public class Finding
        {
            public Kind Kind;
            public EbxAssetEntry Room;

            // empty when it is about the whole room
            public Guid Piece;
            public string Name;
            public string Tip;

            public bool IsSame(Finding other) => Kind == other.Kind && Room == other.Room && Piece == other.Piece;
        }

        private static readonly Kind Half = new Kind("Parts of a room are missing", "Your project has some of the room's files, but not others that belong to them, maybe after an import. What you hid there or set to a story step may not work.",
            "Your project doesn't have all the files of one room. What you hid there or set to a story step may not work.", "Your project doesn't have all the files of {0} rooms. What you hid there or set to a story step may not work.");
        private static readonly Kind Unread = new Kind("Can't be read", "The log says why.",
            "One room can't be read, so it wasn't checked. The log says why.", "{0} rooms can't be read, so they weren't checked. The log says why.");
        private static readonly Kind Unhidden = new Kind("Not hidden anymore", "They lost the switch your project hides them with. Hide them again or press Put It Back.",
            "One thing you hid shows again, because it lost the switch that hides it.", "{0} things you hid show again, because they lost the switch that hides them.");
        private static readonly Kind NoModel = new Kind("Model not in the room", "The game doesn't have these models ready in their room. Choose another model for them.",
            "One thing may be missing, because the game doesn't have its model ready in that room.", "{0} things may be missing, because the game doesn't have their models ready in their room.");
        private static readonly Kind Unseen = new Kind("Not seen by players", "This does no harm. The game doesn't load their room at the spot where they stand. Moving them once more puts them into a room that is loaded there, if one has the model.",
            "One thing stands where the game doesn't load its room,\nso players won't see it.", "{0} things stand where the game doesn't load their room,\nso players won't see them.", true);
        private static readonly Kind Double = new Kind("Twice in the same spot", "This does no harm. The same model stands there more than once, so you only see one. Move or remove the others.",
            "In one spot the same model stands more than once, so players only see one.", "In {0} spots the same model stands more than once, so players only see one.", true);
        private static readonly Kind Draft = new Kind("No model yet", "New pieces that go into your project once you choose a model for them.",
            "One new piece isn't in your mod yet, because it has no model.", "{0} new pieces aren't in your mod yet, because they have no model.", true);

        // most important first
        public static readonly IReadOnlyList<Kind> Kinds = new[] { Half, Unread, Unhidden, NoModel, Unseen, Double, Draft };

        private readonly Level level;
        private readonly Dictionary<string, HashSet<KeyValuePair<Guid, uint>>> materials = new Dictionary<string, HashSet<KeyValuePair<Guid, uint>>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Finding> found = new List<Finding>();

        private SceneryCheck(Level inLevel)
        {
            level = inLevel;
        }

        public static List<Finding> Run(Level level, Func<EbxAssetEntry, IEnumerable<Piece>> draftsIn)
        {
            SceneryCheck check = new SceneryCheck(level);
            List<Piece> added = new List<Piece>();
            foreach (EbxAssetEntry room in Room.Changed(level.Rooms()))
            {
                try
                {
                    added.AddRange(check.CheckRoom(room));
                }
                catch (Exception e)
                {
                    App.Logger.LogWarning("Scenery Editor: {0} couldn't be checked: {1}", room.Filename, e.GetBaseException().Message);
                    check.Add(Unread, room);
                }
            }
            check.FindDoubles(added);
            foreach (EbxAssetEntry room in level.Rooms())
            {
                foreach (Piece draft in draftsIn(room))
                    check.Add(Draft, room, draft, "New piece");
            }
            return check.found.OrderBy(f => Kinds.ToList().IndexOf(f.Kind)).ToList();
        }

        private void Add(Kind kind, EbxAssetEntry room, Piece piece = null, string name = null, string tip = null)
        {
            found.Add(new Finding { Kind = kind, Room = room, Piece = piece?.Id ?? Guid.Empty, Name = name ?? piece?.Model ?? room.Filename, Tip = tip });
        }

        // gives back what the project adds there
        private IEnumerable<Piece> CheckRoom(EbxAssetEntry entry)
        {
            Room room = new Room(level, entry);
            List<Piece> pieces = room.Pieces();
            if (room.IsHalf)
                Add(Half, entry);
            foreach (Piece piece in pieces)
            {
                if (piece.IsBroken)
                    Add(Unhidden, entry, piece);
                else if (piece.IsUnseen)
                    Add(Unseen, entry, piece, tip: SceneryEditor.WhyUnseen(piece));
                else if (!piece.IsGames && piece.IsModel && piece.Shown != PieceShown.Never && WhyNoModel(entry, piece) is string reason)
                    Add(NoModel, entry, piece, tip: reason);
            }
            return pieces.Where(p => !p.IsGames);
        }

        private string WhyNoModel(EbxAssetEntry room, Piece piece)
        {
            EbxAssetEntry model = App.AssetManager.GetEbxEntry(piece.ModelPath);
            if (model == null)
                return "Its model isn't in the game or in your project.";
            EbxAssetEntry mesh = Models.ShownMeshOf(model);
            if (!Models.IsLoadedIn(level, room, model) || mesh != null && !Models.IsLoadedIn(level, room, mesh))
                return "The game doesn't load this model together with the room.";
            if (piece.Variation != null && !Models.IsLoadedIn(level, room, piece.Variation))
                return "The game doesn't load the special look of this one together with the room.";
            KeyValuePair<Guid, uint> look = new KeyValuePair<Guid, uint>(mesh?.Guid ?? Guid.Empty, Models.HashOf(piece.Variation));
            if (mesh != null && !level.AlwaysLoaded.Select(n => level.Path + n + "/meshvariationdb_win32").Concat(new[] { Models.MaterialsOf(room) }).Any(l => ListedIn(l).Contains(look)))
                return "The materials of this model are missing in the room's list, maybe after an import.";
            return null;
        }

        private HashSet<KeyValuePair<Guid, uint>> ListedIn(string list)
        {
            if (!materials.TryGetValue(list, out HashSet<KeyValuePair<Guid, uint>> listed))
            {
                EbxAssetEntry entry = App.AssetManager.GetEbxEntry(list);
                materials[list] = listed = new HashSet<KeyValuePair<Guid, uint>>();
                if (entry != null)
                    listed.UnionWith(Models.Listed(App.AssetManager.GetEbx(entry)));
            }
            return listed;
        }

        // the same model in the same spot at the same time
        private void FindDoubles(List<Piece> added)
        {
            foreach (IGrouping<string, Piece> model in added.Where(p => p.Shown != PieceShown.Never && p.Switch != PieceSwitch.Other && !p.HasMoreChecks && p.Matrix != null).GroupBy(p => p.ModelPath, StringComparer.OrdinalIgnoreCase))
            {
                List<Piece> left = model.ToList();
                while (left.Count > 1)
                {
                    Piece first = left[0];
                    List<Piece> same = left.Skip(1).Where(p => IsAt(first.Matrix.Value, p.Matrix.Value) && IsTogether(first, p)).ToList();
                    left.RemoveAt(0);
                    left.RemoveAll(same.Contains);
                    if (same.Count == 0)
                        continue;
                    // the order in the file changes, the one shown should stay the same
                    Piece last = same.Concat(new[] { first }).OrderBy(p => p.Id).Last();
                    Add(Double, last.Room, last, same.Count == 1 ? null : last.Model + ", " + (same.Count + 1) + " times");
                }
            }
        }

        private static bool IsAt(Matrix3D a, Matrix3D b)
        {
            return new Vector3D(a.OffsetX - b.OffsetX, a.OffsetY - b.OffsetY, a.OffsetZ - b.OffsetZ).Length < 0.01
                && new[] { a.M11 - b.M11, a.M12 - b.M12, a.M13 - b.M13, a.M21 - b.M21, a.M22 - b.M22, a.M23 - b.M23, a.M31 - b.M31, a.M32 - b.M32, a.M33 - b.M33 }.All(d => Math.Abs(d) < 0.01);
        }

        // one can be there until a step and the other one from then on
        private static bool IsTogether(Piece a, Piece b) => a.HasSameStory(b) || StoryMoment.All.Any(m => a.IsShownAt(m) && b.IsShownAt(m));
    }
}
