using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Media.Media3D;
using Frosty.Core;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // a room of a level: the room file with the wiring, and its layers with the pieces
    public class Room
    {
        private const string NoModel = "(no model)";
        private const string LightSetting = "RadiosityTypeOverride";

        private readonly Level level;
        private readonly RoomFile file;
        private readonly List<RoomFile> layers = new List<RoomFile>();
        private readonly RoomFile registry;
        private readonly RoomFile materials;
        private readonly Wiring wiring;
        private readonly Twins twins;
        private readonly bool isForEditing;
        private readonly Func<EbxAssetEntry, EbxAsset> source;

        // this one and the others that a change reaches, a thing can go from one room into another
        private readonly Dictionary<EbxAssetEntry, Room> open;

        public EbxAssetEntry Entry => file.Entry;

        private IEnumerable<RoomFile> Files => new[] { file, registry, materials }.Concat(layers).Where(f => f != null);

        // a room for editing works on copies
        public Room(Level inLevel, EbxAssetEntry entry, bool forEditing = false)
            : this(inLevel, entry, forEditing, new Dictionary<EbxAssetEntry, Room>(), null)
        {
        }

        // the room the way it is in other files than the project's, like those of a mod
        public Room(Level inLevel, EbxAssetEntry entry, Func<EbxAssetEntry, EbxAsset> inSource)
            : this(inLevel, entry, false, new Dictionary<EbxAssetEntry, Room>(), inSource)
        {
        }

        private Room(Level inLevel, EbxAssetEntry entry, bool forEditing, Dictionary<EbxAssetEntry, Room> inOpen, Func<EbxAssetEntry, EbxAsset> inSource)
        {
            level = inLevel;
            isForEditing = forEditing;
            source = inSource;
            open = inOpen;
            open[entry] = this;
            file = new RoomFile(entry, forEditing, source?.Invoke(entry));
            foreach (PointerRef pointer in file.Root.Objects)
            {
                if (pointer.Type != PointerRefType.Internal || pointer.Internal.GetType().Name != "WorldPartReferenceObjectData")
                    continue;
                PointerRef blueprint = ((dynamic)pointer.Internal).Blueprint;
                EbxAssetEntry layer = blueprint.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(blueprint.External.FileGuid) : null;
                if (layer != null && layers.All(l => l.Entry != layer))
                    layers.Add(new RoomFile(layer, forEditing, source?.Invoke(layer)));
            }

            if (forEditing)
            {
                registry = Open(entry.Name + "_networkregistry_win32");
                materials = Open(Models.MaterialsOf(entry));
            }
            wiring = new Wiring(file, layers, registry);
            twins = new Twins(file, Group, AddedObjects(), wiring);
        }

        private Room Other(EbxAssetEntry entry) => open.TryGetValue(entry, out Room room) ? room : new Room(level, entry, isForEditing, open, source);

        private static RoomFile Open(string name)
        {
            EbxAssetEntry entry = App.AssetManager.GetEbxEntry(name);
            RoomFile opened = entry != null ? new RoomFile(entry, true) : null;
            return opened != null && opened.Asset.IsValid ? opened : null;
        }

        #region -- Reading --

        // rooms with a change in the room file or a layer
        public static List<EbxAssetEntry> Changed(IEnumerable<EbxAssetEntry> rooms)
        {
            List<string> layers = App.AssetManager.EnumerateEbx("WorldPartData", true).Select(e => e.Name).ToList();
            return rooms.Where(r => r.IsModified || layers.Any(l => l.StartsWith(r.Name + "/", StringComparison.OrdinalIgnoreCase))).ToList();
        }

        // what the project adds to the room, the game's own pieces aren't in it
        public List<Piece> AddedPieces() => AddedObjects().Select(p => Describe(p.Key, p.Value)).ToList();

        private IEnumerable<KeyValuePair<RoomFile, object>> AddedObjects()
        {
            return layers.SelectMany(layer => layer.Asset.Objects.Where(o => IsPiece(o) && layer.IsAdded(o)).Select(o => new KeyValuePair<RoomFile, object>(layer, o)));
        }

        // a moved one is there once, where it stands now
        public List<Piece> Pieces()
        {
            List<Piece> added = AddedPieces(), hidden = HiddenPieces();
            foreach (Piece piece in added)
                piece.From = hidden.FirstOrDefault(h => !h.IsBroken && (Wiring.IsFrom(piece.Id, h.MarkId) || Wiring.IsFrom(piece.Id, h.Id))) ?? OriginElsewhere(piece.Id);
            List<Piece> all = added.Concat(hidden.Except(added.Select(p => p.From))).ToList();
            foreach (Piece piece in all.Where(p => p.Shown != PieceShown.Never && (!p.IsGames || p.IsMoved)))
                piece.IsUnseen = IsUnseen(piece);
            return all;
        }

        // in this room or in one that a change went into
        public Piece Find(Guid id, bool everywhere) => (everywhere ? open.Values.ToList() : new List<Room> { this }).SelectMany(r => r.Pieces()).FirstOrDefault(p => p.Id == id);

        private Piece OriginElsewhere(Guid id)
        {
            if (!Surroundings.FindOrigin(level, id, out EbxAssetEntry room, out int member, out int instance) || room == Entry)
                return null;
            return Other(room).HiddenPieces().FirstOrDefault(h => h.Member == member && h.Instance == instance && !h.IsMoved && !h.IsBroken);
        }

        // where the game has a thing it is fine, whatever the areas say
        private bool IsUnseen(Piece piece)
        {
            return !LoadAreas.Of(level).IsLoaded(Entry.Filename, SpotOf(piece)) && !(piece.From?.GameRoom == Entry && IsNear(piece, piece.From));
        }

        private static Point3D SpotOf(Piece piece) => new Point3D(piece.Transform.Position.X, piece.Transform.Position.Y, piece.Transform.Position.Z);

        private static bool IsNear(Piece a, Piece b) => (SpotOf(a) - SpotOf(b)).Length < 2;

        // the game's own things that the project hides or moves
        public List<Piece> HiddenPieces()
        {
            List<Piece> loose = layers.Where(l => l.Entry.HasModifiedData || l.IsChanged)
                .SelectMany(l => l.Asset.Objects.Where(o => Surroundings.IsLoose(o) && !l.IsAdded(o) && Surroundings.IsMoved(l, o)).Select(o => DescribeLoose(l, o))).ToList();
            HashSet<uint> switched = Group != null ? wiring.SwitchedByProject(new PointerRef(Group)) : new HashSet<uint>();
            if (switched.Count == 0)
                return loose;
            return Surroundings.FixedIn(file, Group).Where(f => !f.IsNew && switched.Contains(Wiring.FieldOf(f.Member, f.Instance))).Select(Describe).Where(p => p.Shown != PieceShown.Always || p.Switch == PieceSwitch.Other || p.IsBroken).Concat(loose).ToList();
        }

        public Piece GamePiece(int member, int instance)
        {
            if (member >= 0)
                return Describe(FixedAt(member, instance));
            KeyValuePair<RoomFile, object> loose = LooseAt(instance);
            return DescribeLoose(loose.Key, loose.Value);
        }

        private KeyValuePair<RoomFile, object> LooseAt(int saveId)
        {
            return layers.SelectMany(l => l.Asset.Objects.Where(o => Surroundings.IsLoose(o) && RoomFile.SaveIdOf(o) == unchecked((uint)saveId) && !l.IsAdded(o)).Select(o => new KeyValuePair<RoomFile, object>(l, o))).DefaultIfEmpty().First() is KeyValuePair<RoomFile, object> found && found.Key != null ? found : throw new PieceException(IsGone);
        }

        private Piece DescribeLoose(RoomFile layer, object obj)
        {
            bool isLowered = Surroundings.IsLowered(layer, obj);
            object place = ((dynamic)(isLowered ? layer.OwnOf(obj) : obj)).BlueprintTransform;
            return new Piece
            {
                Id = Surroundings.IdOf(Entry, obj),
                Room = Entry,
                File = layer.Entry,
                GameRoom = Entry,
                Member = -1,
                Instance = unchecked((int)RoomFile.SaveIdOf(obj)),
                ModelPath = PathOf(obj),
                Variation = Models.LookOf(obj),
                CastsSunShadow = ((dynamic)obj).CastSunShadowEnable,
                Shown = isLowered ? PieceShown.Never : PieceShown.Always,
                IsMoved = !isLowered && Surroundings.IsMoved(layer, obj),
                Transform = PieceTransform.Read(place),
                Matrix = Surroundings.ToMatrix(place),
                Problem = !CanAdd || !layer.CanChange ? CantRead
                    : RoomFile.IdOf(obj) != Guid.Empty && wiring.IsConnected(layer.LinkTo(obj)) ? "The game or this project connects this one to something else, like a scene, a door or a note, so it is left alone." : null
            };
        }

        private FixedPiece FixedAt(int member, int instance) => Surroundings.FixedIn(file, Group).FirstOrDefault(f => f.Member == member && f.Instance == instance) ?? throw new PieceException(IsGone);

        private object Group => file.Asset.Objects.FirstOrDefault(o => o.GetType().Name == "StaticModelGroupEntityData");

        private Piece Describe(FixedPiece fixedPiece)
        {
            Piece piece = new Piece
            {
                Id = Surroundings.IdOf(Entry, fixedPiece.Member, fixedPiece.Instance),
                Room = Entry,
                File = Entry,
                GameRoom = Entry,
                Member = fixedPiece.Member,
                Instance = fixedPiece.Instance,
                ModelPath = (fixedPiece.Model ?? fixedPiece.Mesh)?.Name ?? NoModel,
                Finish = fixedPiece.Finish,
                CanBreak = fixedPiece.IsNetworked,
                Transform = new PieceTransform { Position = new Triple((float)fixedPiece.Place.OffsetX, (float)fixedPiece.Place.OffsetY, (float)fixedPiece.Place.OffsetZ) }
            };
            wiring.ReadMember(new PointerRef(Group), fixedPiece.IsSolid, piece);
            piece.IsLeft = file.CanChange && twins.IsAlone(fixedPiece.Member, fixedPiece.Instance);
            piece.Problem = ProblemOf(fixedPiece, piece);
            return piece;
        }

        private const string IsGone = "This one isn't in the room any more. Press Refresh to see the room as it is now.";
        private const string CantRead = "Frosty can't read this room's files completely, so nothing can be hidden here.";

        private string ProblemOf(FixedPiece fixedPiece, Piece piece)
        {
            if (fixedPiece.IsNew)
                return "A project added this one to the room's fixed things. It can only be changed in the room's files" + (piece.IsLeft ? " or taken out with Remove." : ".");
            if (!CanAdd)
                return CantRead;
            if (IsTree(piece))
                return "Trees and bushes stay in the game even when they are switched off, so this one can't be hidden or moved here.";
            if (!Wiring.HasField(fixedPiece.Member, fixedPiece.Instance))
                return "This room has too many things for the game to switch this one on its own.";
            if (wiring.IsSwitchedByGame(new PointerRef(Group), fixedPiece.Member, fixedPiece.Instance))
                return "The game switches this one itself during the story, so it is left alone.";
            if (piece.Switch == PieceSwitch.Other)
                return "This project switches this one with its own wiring, so it can only be changed in the room's files. The project's own pieces, the orange ones, can be moved.";
            return null;
        }

        private static bool IsTree(Piece piece) => MapItem.IsTreeModel(piece.Model);

        private static bool IsPiece(object obj) => obj.GetType().GetProperty("BlueprintTransform") != null;

        private Piece Describe(RoomFile layer, object obj)
        {
            dynamic data = obj;
            Piece piece = new Piece
            {
                Variation = Models.LookOf(obj),
                Id = RoomFile.IdOf(obj),
                Room = Entry,
                File = layer.Entry,
                ModelPath = PathOf(obj),
                IsModel = IsModel(obj),
                Transform = PieceTransform.Read(data.BlueprintTransform),
                Matrix = Surroundings.ToMatrix(data.BlueprintTransform),
                CastsSunShadow = data.CastSunShadowEnable
            };
            wiring.Read(layer.LinkTo(obj), piece, twins.Has(piece.Id));
            twins.Read(piece.Id, piece);
            if (piece.Id == Guid.Empty)
                piece.Problem = "This one was added without an id of its own, so it can't be changed here.";
            return piece;
        }

        private static bool IsModel(object obj) => obj.GetType().Name == "ObjectReferenceObjectData" && ModelOf(obj)?.Type == "ObjectBlueprint";

        private static string PathOf(object obj) => ModelOf(obj)?.Name ?? NoModel;

        private static EbxAssetEntry ModelOf(object obj)
        {
            PointerRef pointer = ((dynamic)obj).Blueprint;
            return pointer.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(pointer.External.FileGuid) : null;
        }

        #endregion

        #region -- Changing --

        public bool CanAdd => file.CanChange && layers.Any(l => l.CanChange);

        public Guid Add(Piece values) => Add(values, Guid.Empty);

        // goes into another room when this one isn't loaded where it stands
        private Guid Add(Piece values, Guid movedFrom) => HomeFor(values).AddHere(values, movedFrom);

        private Room HomeFor(Piece values)
        {
            LoadAreas areas = LoadAreas.Of(level);
            Point3D spot = SpotOf(values);
            if (areas.Coverage(Entry.Filename, spot, null) == LoadAreas.Places)
                return this;
            EbxAssetEntry landed = Surroundings.LoadedRoomAt(level, spot);
            int own = areas.Coverage(Entry.Filename, spot, landed?.Filename);
            if (landed == Entry || (landed == null ? own > 0 : own == areas.Coverage(landed.Filename, spot, landed.Filename)))
                return this;
            EbxAssetEntry model = App.AssetManager.GetEbxEntry(values.ModelPath);
            return level.Rooms().Where(r => r != Entry && Surroundings.CanTake(level, r)).Select(r => new { Room = r, Covered = areas.Coverage(r.Filename, spot, landed?.Filename) })
                .Where(r => r.Covered > own && Models.IsUsable(level, r.Room, model, values.Variation)).OrderByDescending(r => r.Covered).ThenBy(r => r.Room != landed)
                .Select(r => Other(r.Room)).FirstOrDefault(r => r.CanAdd && r.materials != null && Models.HasMaterials(level, r.materials, model, values.Variation)) ?? this;
        }

        private Guid AddHere(Piece values, Guid movedFrom, object old = null, bool keepsId = true)
        {
            RoomFile layer = LayerForNewPiece();
            dynamic obj = wiring.Create(layer, "ObjectReferenceObjectData", 0, movedFrom, old != null && keepsId ? RoomFile.IdOf(old) : Guid.Empty);
            obj.LightmapResolutionScale = 1;
            obj.IsOccluder = false;
            Wiring.SetEnum(obj, LightSetting, LightOf(false));
            if (old != null)
                CopySettings(old, obj);
            layer.Put(obj);
            Apply(layer, obj, values);
            return RoomFile.IdOf(obj);
        }

        // what someone may have set on it in the room's files
        private static void CopySettings(object from, object to)
        {
            foreach (PropertyInfo setting in to.GetType().GetProperties().Where(p => p.CanWrite && p.PropertyType.IsValueType && p.PropertyType != typeof(PointerRef) && p.Name != "StableSaveId" && p.Name != "Flags"))
                setting.SetValue(to, setting.GetValue(from));
        }

        // gives back its id. Into the given room, or into one that is loaded where it stands then
        public Guid Change(Guid id, Piece values, EbxAssetEntry into = null)
        {
            KeyValuePair<RoomFile, object> piece = Find(id);
            Piece now = Pieces().First(p => p.Id == id), from = now.From;
            Room home = this;
            bool canLeave = now.CanCopy && now.Switch != PieceSwitch.Streaming && !wiring.IsTied(piece.Key.LinkTo(piece.Value));
            if (canLeave && into != null)
                home = Other(into);
            else if (canLeave && !now.Transform.Position.Equals(values.Transform.Position) && !(from?.GameRoom == Entry && IsNear(values, from)))
                home = HomeFor(values);
            if (home != this)
            {
                id = home.AddHere(values, from?.MarkId ?? Guid.Empty, piece.Value);
                Take(piece);
            }
            else
            {
                Apply(piece.Key, piece.Value, values);
            }
            // a loose one stays lowered, nothing can switch it at a story step
            if (from == null || from.Member < 0)
                return id;
            // at its old place while it isn't at the new one
            PieceShown shown = values.Shown == PieceShown.FromStep ? PieceShown.UntilStep : values.Shown == PieceShown.UntilStep ? PieceShown.FromStep : PieceShown.Never;
            if (from.Shown != shown || shown != PieceShown.Never && !from.Step.IsSame(values.Step))
                Other(from.GameRoom).SetGamePiece(from.Member, from.Instance, shown, values.Step);
            return id;
        }

        // another one with these values from the step on, and the old one until then
        public Guid ChangeFrom(Guid id, Piece values, StoryStep step)
        {
            KeyValuePair<RoomFile, object> piece = Find(id);
            Piece old = Describe(piece.Key, piece.Value);
            values.StartAt(step);
            Room home = old.Transform.Position.Equals(values.Transform.Position) ? this : HomeFor(values);
            Guid changed = home.AddHere(values, Guid.Empty, piece.Value, false);
            old.Shown = PieceShown.UntilStep;
            old.Step = step;
            Apply(piece.Key, piece.Value, old);
            return changed;
        }

        private Piece FromOf(Guid id) => Pieces().FirstOrDefault(p => p.Id == id)?.From;

        // hides one of the game's things and puts the same model somewhere else, both from the step on if there is one. A tree goes there itself
        public Guid Move(int member, int instance, Func<PieceTransform, PieceTransform> change, StoryStep step = null)
        {
            Piece now = GamePiece(member, instance);
            if (now.Problem != null)
                throw new PieceException(now.Problem);
            if (now.Shown != PieceShown.Always && !now.IsMoved)
                throw new PieceException("Your project hides this one. Choose Bring It Back first, then it can be moved.");
            if (member < 0 && (now.IsMoved || !CanBePiece(CopyOfLoose(instance))))
            {
                KeyValuePair<RoomFile, object> loose = LooseAt(instance);
                PieceTransform place = change(now.Transform);
                loose.Key.Change();
                place.Write(((dynamic)loose.Value).BlueprintTransform);
                return now.Id;
            }
            Piece moved = CopyOf(member, instance);
            moved.Transform = change(moved.Transform);
            // until the step a copy stands in for a loose one, so this one is only an added one
            Guid from = step == null || member >= 0 ? now.MarkId : Guid.Empty;
            if (step != null)
                moved.StartAt(step);
            Guid id = IsNear(moved, now) ? AddHere(moved, from) : Add(moved, from);
            SetGamePiece(member, instance, step == null ? PieceShown.Never : PieceShown.UntilStep, step);
            return id;
        }

        // another one like one of the game's things, which stays
        public Guid Copy(int member, int instance, Func<PieceTransform, PieceTransform> change = null, StoryStep step = null)
        {
            if (!CanAdd)
                throw new PieceException("Frosty can't read this room's files completely, so nothing can be added here.");
            Piece copy = CopyOf(member, instance);
            if (member < 0 && !CanBePiece(copy))
                throw new PieceException("This one can only be hidden and moved, not copied.");
            if (change != null)
                copy.Transform = change(copy.Transform);
            if (step != null)
                copy.StartAt(step);
            return Add(copy);
        }

        private Piece CopyOfLoose(int saveId)
        {
            KeyValuePair<RoomFile, object> loose = LooseAt(saveId);
            Piece piece = Describe(loose.Key, loose.Value);
            if (Surroundings.IsLowered(loose.Key, loose.Value))
                piece.Transform = PieceTransform.Read(((dynamic)loose.Key.OwnOf(loose.Value)).BlueprintTransform);
            piece.Shown = PieceShown.Always;
            piece.Step = null;
            return piece;
        }

        private bool CanBePiece(Piece piece)
        {
            try
            {
                Models.LinkTo(level, Entry, App.AssetManager.GetEbxEntry(piece.ModelPath));
                Models.LinkToVariation(level, Entry, piece.Variation);
                return materials != null;
            }
            catch (PieceException)
            {
                return false;
            }
        }

        private Piece CopyOf(int member, int instance)
        {
            if (member < 0)
                return CopyOfLoose(instance);
            FixedPiece fixedPiece = FixedAt(member, instance);
            Piece piece = Describe(fixedPiece);
            if (fixedPiece.Model == null || fixedPiece.Model.Type != "ObjectBlueprint")
                throw new PieceException("The game's files don't say which model this is, so it can't be moved or copied.");
            piece.Variation = Models.VariationOf(fixedPiece.Variation);
            piece.CastsSunShadow = fixedPiece.CastsSunShadow;
            piece.Transform = PieceTransform.Read(fixedPiece.Place);
            piece.Shown = PieceShown.Always;
            piece.Step = null;
            return piece;
        }

        // one of the game's things that was moved is back at its old place then
        public void Remove(Guid id)
        {
            KeyValuePair<RoomFile, object> piece = Find(id);
            Piece from = FromOf(id);
            if (from != null)
                Other(from.GameRoom).SetGamePiece(from.Member, from.Instance, PieceShown.Always, null);
            Take(piece);
        }

        private void Take(KeyValuePair<RoomFile, object> piece)
        {
            EbxAssetEntry model = ModelOf(piece.Value);
            twins.Take(RoomFile.IdOf(piece.Value));
            piece.Key.Take(piece.Value);
            wiring.DisconnectAll(piece.Key.LinkTo(piece.Value));
            DropMaterials(model);
            wiring.SetRoomFlags();
        }

        // one of the added fixed ones that no piece belongs to
        public Guid RemoveLeft(int member, int instance)
        {
            Piece left = GamePiece(member, instance);
            if (!left.IsLeft)
                throw new PieceException(left.Problem ?? IsGone);
            twins.Take(member, instance);
            wiring.SetRoomFlags();
            return left.Id;
        }

        public Guid PutBack(Piece moved)
        {
            if (moved.IsMoved)
                return SetGamePiece(moved.Member, moved.Instance, PieceShown.Always, null);
            Remove(moved.Id);
            return moved.Id;
        }

        // gives back the id of what stands there now
        public Guid SetGamePiece(int member, int instance, PieceShown shown, StoryStep step)
        {
            Piece now = GamePiece(member, instance);
            if (now.Problem != null)
                throw new PieceException(now.Problem);
            if (member < 0)
                return SetLoose(instance, now, shown, step);
            wiring.SetMember(LayerForNewPiece(), new PointerRef(Group), member, instance, FixedAt(member, instance).IsSolid, shown, step);
            wiring.SetRoomFlags();
            return now.Id;
        }

        private Guid SetLoose(int saveId, Piece now, PieceShown shown, StoryStep step)
        {
            Guid id = now.Id;
            if (step != null)
            {
                // most have no id that something could switch, so a copy with one takes its place
                Piece copy = CopyOfLoose(saveId);
                if (!CanBePiece(copy))
                    throw new PieceException("This one can be hidden, but not at a story step.");
                copy.Shown = shown;
                copy.Step = step;
                id = AddHere(copy, now.MarkId);
            }
            KeyValuePair<RoomFile, object> loose = LooseAt(saveId);
            loose.Key.Change();
            dynamic place = ((dynamic)loose.Value).BlueprintTransform;
            PieceTransform.Copy(((dynamic)loose.Key.OwnOf(loose.Value)).BlueprintTransform, place);
            if (shown != PieceShown.Always)
            {
                PieceTransform lowered = PieceTransform.Read(place);
                lowered.Position.Y -= (float)Surroundings.Lowered;
                lowered.Write(place);
            }
            return id;
        }

        public int OldHides => wiring.CountOldHides();

        // some of its files are missing in the project, like after an import
        public bool IsHalf => wiring.HasLostEnds() || wiring.HasUnusedBools();

        public void RepairHides()
        {
            wiring.RepairHides();
            wiring.SetRoomFlags();
        }

        public bool HasFinishes => !twins.IsEmpty;

        // the added ones that could have a finish and don't
        public List<Piece> PlainPieces()
        {
            return Group == null || !CanAdd ? new List<Piece>() : Pieces().Where(p => p.CanCopy && p.CanFinish && p.Problem == null && p.Finish == null && p.Shown != PieceShown.Never).ToList();
        }

        public void SetFinishes(IEnumerable<KeyValuePair<Guid, EbxAssetEntry>> finishes)
        {
            foreach (KeyValuePair<Guid, EbxAssetEntry> finish in finishes)
            {
                KeyValuePair<RoomFile, object> piece = Find(finish.Key);
                Piece values = Describe(piece.Key, piece.Value);
                values.Finish = finish.Value;
                Apply(piece.Key, piece.Value, values);
            }
        }

        // a thing without stored light needs the light points, and with them the game doesn't look for stored light. A mod gives it some, see ModLight
        public static string LightOf(bool isStored) => isStored ? "RadiosityTypeOverride_None" : "RadiosityTypeOverride_LightProbe";

        // for added things, with whether each has stored light. Gives back the changed files for a mod
        public Dictionary<AssetEntry, ModifiedAssetEntry> SetLight(IEnumerable<KeyValuePair<MapItem, bool>> things)
        {
            // a few have no id of their own
            ILookup<Guid, KeyValuePair<RoomFile, object>> loose = AddedObjects().Where(p => Surroundings.IsLoose(p.Value)).ToLookup(p => RoomFile.IdOf(p.Value));
            foreach (KeyValuePair<MapItem, bool> thing in things)
            {
                if (thing.Key.Member >= 0)
                {
                    twins.SetLight(thing.Key.Member, thing.Key.Instance, thing.Value);
                    continue;
                }
                twins.SetLight(thing.Key.Id, thing.Value);
                foreach (KeyValuePair<RoomFile, object> piece in loose[thing.Key.Id].Where(p => Surroundings.ToMatrix(((dynamic)p.Value).BlueprintTransform) == thing.Key.Place))
                {
                    if (((dynamic)piece.Value).RadiosityTypeOverride.ToString() == LightOf(thing.Value))
                        continue;
                    piece.Key.Change();
                    Wiring.SetEnum(piece.Value, LightSetting, LightOf(thing.Value));
                }
            }
            return Files.Where(f => f.IsChanged).ToDictionary(f => (AssetEntry)f.Entry, f => f.ForMod());
        }

        // the changed files, checked and ready to go into the project
        public List<FileChange> Prepare() => open.Values.SelectMany(r => r.Files).Where(f => f.IsChanged).Select(f => f.PrepareSave()).ToList();

        private KeyValuePair<RoomFile, object> Find(Guid id)
        {
            KeyValuePair<RoomFile, object> found = AddedObjects().FirstOrDefault(p => RoomFile.IdOf(p.Value) == id);
            if (found.Value == null)
                throw new PieceException("This piece isn't in the project any more.");
            return found;
        }

        private void Apply(RoomFile layer, object obj, Piece values)
        {
            Guid id = RoomFile.IdOf(obj);
            Piece now = Describe(layer, obj);
            bool isStreamed = now.Switch == PieceSwitch.Streaming;
            if (IsTree(values) && values.Shown != PieceShown.Always && !(isStreamed && values.Step != null))
                throw new PieceException("Trees and bushes stay in the game even when they are switched off, so this one can only be there all the time.");
            layer.Change();
            dynamic data = obj;
            EbxAssetEntry oldModel = ModelOf(obj);
            bool isOther = !string.Equals(PathOf(obj), values.ModelPath, StringComparison.OrdinalIgnoreCase);
            if (isOther || Models.LookOf(obj) != values.Variation)
            {
                EbxAssetEntry model = App.AssetManager.GetEbxEntry(values.ModelPath) ?? throw new PieceException("Choose a model first.");
                if (oldModel != null && !IsModel(obj) || obj.GetType().Name != "ObjectReferenceObjectData")
                    throw new PieceException("Only a model can be swapped for another model.");
                if (isOther)
                    data.Blueprint = Models.LinkTo(level, Entry, model);
                if (materials == null)
                    throw new PieceException("This room has no list of model materials, so no model can be added to it.");
                // the room already has the materials of another look
                data.ObjectVariation = Models.LinkToVariation(level, Entry, values.Variation);
                if (values.Variation == null)
                    Models.AddMaterials(level, materials, model);
            }

            values.Transform.Write(data.BlueprintTransform);
            bool hadTwin = twins.Has(id), hasTwin = values.Finish != null && !isStreamed && CanFinish(values, now);
            if (!hasTwin)
                twins.Take(id);
            data.CastSunShadowEnable = values.CastsSunShadow && !hasTwin;
            wiring.SetStory(layer, obj, values.Shown, values.Step, hadTwin, hasTwin);
            if (hasTwin)
                twins.Put(layer, obj, ModelOf(obj), values);
            if (isOther)
                DropMaterials(oldModel);
            wiring.SetRoomFlags();
        }

        // the game has to have it loaded there. Own wiring behind a story step can't be made twice
        private bool CanFinish(Piece values, Piece now)
        {
            bool keepsChecks = now.HasMoreChecks && now.Shown == values.Shown && now.Step == values.Step;
            return Group != null && file.CanChange && !IsTree(values) && !keepsChecks && (now.Switch != PieceSwitch.Other || now.Finish != null) && Models.IsLoadedIn(level, Entry, values.Finish);
        }

        private void DropMaterials(EbxAssetEntry model)
        {
            EbxAssetEntry mesh = model != null ? Models.MeshOf(model) : null;
            HashSet<Guid> seen = new HashSet<Guid>();
            if (mesh == null || materials == null || layers.Concat(new[] { file }).Any(f => f.Asset.Objects.Any(o => UsesMesh(o, mesh) || IsPiece(o) && !IsModel(o) && IsInside(ModelOf(o), mesh, seen))))
                return;
            Models.RemoveMaterials(materials, mesh);
        }

        // a prefab brings its models along
        private static bool IsInside(EbxAssetEntry prefab, EbxAssetEntry mesh, HashSet<Guid> seen)
        {
            return prefab != null && prefab.Type.EndsWith("Blueprint") && seen.Add(prefab.Guid)
                && prefab.EnumerateDependencies().Any(d => d == mesh.Guid || IsInside(App.AssetManager.GetEbxEntry(d), mesh, seen));
        }

        private static bool UsesMesh(object obj, EbxAssetEntry mesh)
        {
            if (obj.GetType().Name == "StaticModelGroupEntityData")
                return ((IEnumerable<dynamic>)Enumerable.Cast<dynamic>(((dynamic)obj).MemberDatas)).Any(m => HasMesh(App.AssetManager.GetEbxEntry(((PointerRef)m.MemberType).External.FileGuid), mesh));
            return IsPiece(obj) && HasMesh(ModelOf(obj), mesh);
        }

        private static bool HasMesh(EbxAssetEntry model, EbxAssetEntry mesh) => model != null && Models.MeshOf(model) == mesh;

        private RoomFile LayerForNewPiece()
        {
            HashSet<RoomFile> used = new HashSet<RoomFile>(AddedObjects().Select(p => p.Key));
            return layers.Where(l => l.CanChange)
                .OrderByDescending(used.Contains)
                .ThenBy(l => l.LosesLinks())
                .ThenByDescending(l => l.Entry.Filename.EndsWith("_main", StringComparison.OrdinalIgnoreCase))
                .FirstOrDefault() ?? throw new PieceException("No layer of this room can be read completely, so nothing can be added to it.");
        }

        #endregion
    }
}
