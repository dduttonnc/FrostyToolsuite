using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Media3D;
using Frosty.Core;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // each choice offers two and the player picks one of them
    [Flags]
    public enum GameUpgrades
    {
        None = 0,
        Infirmary = 1,
        SparringRing = 2,
        MageTower = 4,
        TemplarTower = 8,
        ChantryGarden = 16,
        HerbGarden = 32,
        Courtyard = Infirmary | SparringRing,
        Tower = MageTower | TemplarTower,
        Garden = ChantryGarden | HerbGarden
    }

    public class UpgradeRule
    {
        // it is there with one of these, or with none of these when IsWithout is set
        public GameUpgrades Upgrades;
        public bool IsWithout;

        public bool Allows(GameUpgrades built) => (built & Upgrades) != 0 != IsWithout;

        // the nearest choice that shows it
        public GameUpgrades Adjust(GameUpgrades built)
        {
            if (Allows(built))
                return built;
            if (IsWithout)
                return built & ~Upgrades;
            GameUpgrades choice = new[] { GameUpgrades.Courtyard, GameUpgrades.Tower, GameUpgrades.Garden }.First(c => (c & Upgrades) != 0);
            // the lowest of its upgrades
            return built & ~choice | (GameUpgrades)((int)Upgrades & -(int)Upgrades);
        }
    }

    // a model standing in the level, as the box around it
    public class MapItem
    {
        public string Name { get; }
        public Guid Id { get; }
        public EbxAssetEntry Room { get; }
        public Matrix3D Place { get; private set; }

        // the upright box around it in the level
        public Rect3D Bounds { get; private set; }

        public ModelShape Shape { get; }
        public ResAssetEntry Mesh { get; }

        // the hash of the name of its special look, 0 without one
        public uint Variation { get; set; }

        // what the card knows of its textures, kept here by CardSkins
        internal CardSkins.Slot Slot;

        // the box from above, X and Z
        public Point[] Outline { get; private set; }

        // what it covers from above, in square meters
        public double Footprint
        {
            get
            {
                double twice = 0;
                for (int i = 0; i < Outline.Length; i++)
                {
                    Point a = Outline[i], b = Outline[(i + 1) % Outline.Length];
                    twice += a.X * b.Y - b.X * a.Y;
                }
                return Math.Abs(twice) / 2;
            }
        }

        public double Floor => Bounds.Y;
        public double Top => Bounds.Y + Bounds.SizeY;

        // its longest side however it is turned
        public double Size { get; }

        // floor tiles, carpets, and ceilings from below
        public bool IsFlat { get; }
        public bool IsWall { get; }

        // big enough to stand on
        public bool IsWide { get; }

        // nothing to stand on however big it is
        public bool IsTree { get; }

        // trees, bushes, vines and flowers
        public bool IsPlant { get; }

        public static bool IsPlantModel(string path) => new[] { "/foliage/", "/ivy/", "/flowers/", "_vine_", "potplant" }.Any(p => path.IndexOf(p, StringComparison.OrdinalIgnoreCase) != -1);

        public static bool IsTreeModel(string name) => name.StartsWith("tre_", StringComparison.OrdinalIgnoreCase);

        // cliffs and whole towers, their box says nothing about where one can stand
        public bool IsHuge { get; }

        // rocks and ice that belong to the ground outside
        public bool IsLand { get; }

        public bool IsHelper => IsHelperModel(Mesh?.Name) || IsMistModel(Mesh?.Name);

        // plain boxes around some rooms, most likely for the game's light. They aren't solid
        public static bool IsHelperModel(string path) => path?.IndexOf("/models/proxy/", StringComparison.OrdinalIgnoreCase) > 0;

        // a ball of mist, as a solid one it would hide half the room
        public static bool IsMistModel(string path) => path?.IndexOf("vfx_volume_sphere", StringComparison.OrdinalIgnoreCase) > 0;

        public bool IsFlame { get; }
        public bool IsWeb { get; }

        // the place in the room's fixed group. A loose thing of the game has -1 and its save id there, a piece -1 and 0
        public int Member { get; set; } = -1;
        public int Instance { get; set; }
        public bool IsGames => Member >= 0 || Instance != 0;

        // the game's settings for its material, clean stone for a wall or no snow for a rock. Null for most
        public EbxAssetEntry Finish { get; set; }

        // the project put it in
        public bool IsNew { get; set; }

        // a part of the terrain, nothing to pick
        public Terrain.Square Ground { get; set; }
        public bool IsGround => Ground != null;

        // whether it is there at each of the story moments, null when it always is
        public bool[] Times { get; set; }

        private readonly Rect3D box;

        // around the model, before it is placed
        public Rect3D Box => box;

        public MapItem(string name, Guid id, EbxAssetEntry room, Matrix3D place, Rect3D box, ModelShape shape = null, ResAssetEntry mesh = null)
        {
            this.box = box;
            Mesh = mesh;
            Name = name;
            Id = id;
            Room = room;
            Shape = shape ?? ModelShape.Of(box);
            Place = place;
            Bounds = new MatrixTransform3D(place).TransformBounds(box);
            Outline = Around(new[]
            {
                box.Location, box.Location + new Vector3D(box.SizeX, 0, 0), box.Location + new Vector3D(0, box.SizeY, 0), box.Location + new Vector3D(0, 0, box.SizeZ),
                box.Location + new Vector3D(box.SizeX, box.SizeY, 0), box.Location + new Vector3D(box.SizeX, 0, box.SizeZ), box.Location + new Vector3D(0, box.SizeY, box.SizeZ), box.Location + (Vector3D)box.Size
            }.Select(place.Transform).Select(p => new Point(p.X, p.Z)));
            Size = Math.Max(box.SizeX, Math.Max(box.SizeY, box.SizeZ)) * new[] { new Vector3D(place.M11, place.M12, place.M13), new Vector3D(place.M21, place.M22, place.M23), new Vector3D(place.M31, place.M32, place.M33) }.Max(v => v.Length);
            IsTree = IsTreeModel(name);
            IsPlant = IsTree || IsPlantModel(mesh?.Name ?? name);
            IsFlame = mesh?.Name.IndexOf("/vfx_environmental/fire/", StringComparison.OrdinalIgnoreCase) > 0;
            IsWeb = name.IndexOf("cobweb", StringComparison.OrdinalIgnoreCase) != -1;
            IsWide = !IsTree && IsWideEnough(Bounds.SizeX, Bounds.SizeZ);
            IsFlat = Bounds.SizeY < 0.35 && IsWide;
            IsLand = new[] { "_mountainrocks_", "_frozenlake" }.Any(p => (mesh?.Name ?? name).IndexOf(p, StringComparison.OrdinalIgnoreCase) != -1);
            IsHuge = !IsTree && !IsFlat && Math.Min(box.SizeX, box.SizeZ) > 8;
            IsWall = !IsPlant && Bounds.SizeY > 2 && Math.Max(box.SizeX, box.SizeZ) > 1.8;
        }

        // turned around its own place too, clockwise from above
        public MapItem MovedBy(Vector3D by, double degrees = 0)
        {
            Matrix3D place = Spin(Place, degrees);
            place.Translate(by);
            if (degrees != 0)
                return At(place);
            MapItem moved = (MapItem)MemberwiseClone();
            moved.Place = place;
            moved.placed = null;
            moved.Bounds = Rect3D.Offset(Bounds, by);
            moved.Outline = Outline.Select(p => p + new Vector(by.X, by.Z)).ToArray();
            return moved;
        }

        public MapItem At(Matrix3D place) => new MapItem(Name, Id, Room, place, box, Shape, Mesh) { Member = Member, Instance = Instance, IsNew = IsNew, Times = Times, Upgrade = Upgrade, Variation = Variation, Finish = Finish };

        public static Matrix3D Spin(Matrix3D place, double degrees)
        {
            if (degrees != 0)
                place.RotateAt(new Quaternion(new Vector3D(0, 1, 0), -degrees), new Point3D(place.OffsetX, place.OffsetY, place.OffsetZ));
            return place;
        }

        // where a line goes through the model, how far along the direction. The nearest to its end, NaN when it misses
        public double HitBy(Point3D from, Vector3D direction, Func<double, bool> isShown)
        {
            double last = double.NaN;
            Matrix3D back = Place;
            if (!back.HasInverse)
                return last;
            back.Invert();
            from = back.Transform(from);
            direction = back.Transform(direction);
            float[] c = Shape.Corners;
            for (int i = 0; i < c.Length; i += 9)
            {
                Point3D a = new Point3D(c[i], c[i + 1], c[i + 2]);
                Vector3D ab = new Vector3D(c[i + 3] - a.X, c[i + 4] - a.Y, c[i + 5] - a.Z), ac = new Vector3D(c[i + 6] - a.X, c[i + 7] - a.Y, c[i + 8] - a.Z);
                Vector3D across = Vector3D.CrossProduct(direction, ac), to = from - a;
                double size = Vector3D.DotProduct(ab, across);
                if (size == 0)
                    continue;
                double u = Vector3D.DotProduct(to, across) / size;
                Vector3D q = Vector3D.CrossProduct(to, ab);
                double v = Vector3D.DotProduct(direction, q) / size, at = Vector3D.DotProduct(ac, q) / size;
                if (u >= 0 && v >= 0 && u + v <= 1 && !(at <= last) && isShown(at))
                    last = at;
            }
            return last;
        }

        // whether it is in the way from one spot to another
        public bool IsBetween(Point3D from, Point3D to, bool isOnlyIn = false)
        {
            Matrix3D back = Place;
            if (!Crosses(Bounds, from, to - from) || !back.HasInverse)
                return false;
            back.Invert();
            from = back.Transform(from);
            Vector3D way = back.Transform(to) - from;
            float[] c = Shape.Corners;
            for (int i = 0; i < c.Length; i += 9)
            {
                double abX = c[i + 3] - c[i], abY = c[i + 4] - c[i + 1], abZ = c[i + 5] - c[i + 2], acX = c[i + 6] - c[i], acY = c[i + 7] - c[i + 1], acZ = c[i + 8] - c[i + 2];
                double x = way.Y * acZ - way.Z * acY, y = way.Z * acX - way.X * acZ, z = way.X * acY - way.Y * acX, size = abX * x + abY * y + abZ * z;
                if (size == 0 || isOnlyIn && size < 0)
                    continue;
                double toX = from.X - c[i], toY = from.Y - c[i + 1], toZ = from.Z - c[i + 2], u = (toX * x + toY * y + toZ * z) / size;
                if (u < 0 || u > 1)
                    continue;
                double qx = toY * abZ - toZ * abY, qy = toZ * abX - toX * abZ, qz = toX * abY - toY * abX, v = (way.X * qx + way.Y * qy + way.Z * qz) / size, at = (acX * qx + acY * qy + acZ * qz) / size;
                if (v >= 0 && u + v <= 1 && at > 0 && at < 1)
                    return true;
            }
            return false;
        }

        private static bool Crosses(Rect3D box, Point3D from, Vector3D way)
        {
            double near = 0, far = 1;
            bool IsIn(double at, double by, double low, double size)
            {
                if (Math.Abs(by) < 1e-9)
                    return at >= low && at <= low + size;
                double a = (low - at) / by, b = (low + size - at) / by;
                near = Math.Max(near, Math.Min(a, b));
                far = Math.Min(far, Math.Max(a, b));
                return near <= far;
            }
            return IsIn(from.X, way.X, box.X, box.SizeX) && IsIn(from.Y, way.Y, box.Y, box.SizeY) && IsIn(from.Z, way.Z, box.Z, box.SizeZ);
        }

        // null when it doesn't depend on one
        public UpgradeRule Upgrade { get; set; }

        public bool IsThereAt(int moment) => Times == null || (moment == RoomMap.AnyTime ? Times.Any(t => t) : Times[moment]);

        public static bool IsWideEnough(double x, double z) => Math.Min(x, z) > 1.5;

        public bool IsOver(double x, double z) => x >= Bounds.X && z >= Bounds.Z && x <= Bounds.X + Bounds.SizeX && z <= Bounds.Z + Bounds.SizeZ;

        // the highest the model reaches at a spot without going over a limit, NaN where it isn't
        public double HeightAt(double x, double z, double limit)
        {
            double highest = double.NaN;
            foreach ((double y, bool _) in SurfacesAt(x, z))
            {
                if (y <= limit && !(y <= highest))
                    highest = y;
            }
            return highest;
        }

        // all of its heights at a spot, and which of them face up
        public List<(double Height, bool IsUp)> SurfacesAt(double x, double z)
        {
            List<(double, bool)> found = new List<(double, bool)>();
            Point3D[] c = placed ?? (placed = PlaceCorners());
            bool isMirrored = Place.Determinant < 0;
            for (int i = 0; i < c.Length; i += 3)
            {
                Point3D a = c[i], b = c[i + 1], d = c[i + 2];
                if (a.X < x && b.X < x && d.X < x || a.X > x && b.X > x && d.X > x || a.Z < z && b.Z < z && d.Z < z || a.Z > z && b.Z > z && d.Z > z)
                    continue;
                double all = (b.X - a.X) * (d.Z - a.Z) - (d.X - a.X) * (b.Z - a.Z);
                if (Math.Abs(all) < 1e-9)
                    continue;
                double partB = ((x - a.X) * (d.Z - a.Z) - (d.X - a.X) * (z - a.Z)) / all, partD = ((b.X - a.X) * (z - a.Z) - (x - a.X) * (b.Z - a.Z)) / all;
                if (partB >= -1e-6 && partD >= -1e-6 && partB + partD <= 1 + 1e-6)
                    found.Add((a.Y + partB * (b.Y - a.Y) + partD * (d.Y - a.Y), all < 0 != isMirrored));
            }
            return found;
        }

        private Point3D[] placed;

        private Point3D[] PlaceCorners()
        {
            float[] c = Shape.Corners;
            Point3D[] corners = new Point3D[c.Length / 3];
            for (int i = 0; i < corners.Length; i++)
                corners[i] = Place.Transform(new Point3D(c[i * 3], c[i * 3 + 1], c[i * 3 + 2]));
            return corners;
        }

        public bool IsInOutline(Point p) => Outline.Length > 2 && !Outline.Where((a, i) => Side(a, Outline[(i + 1) % Outline.Length], p) < 0).Any();

        private static double Side(Point a, Point b, Point p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);

        // the convex outline of some points
        private static Point[] Around(IEnumerable<Point> points)
        {
            List<Point> sorted = points.OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
            List<Point> outline = new List<Point>();
            foreach (IEnumerable<Point> way in new[] { sorted, Enumerable.Reverse(sorted) })
            {
                int start = outline.Count;
                foreach (Point p in way)
                {
                    while (outline.Count >= start + 2 && Side(outline[outline.Count - 2], outline[outline.Count - 1], p) <= 1e-9)
                        outline.RemoveAt(outline.Count - 1);
                    outline.Add(p);
                }
                outline.RemoveAt(outline.Count - 1);
            }
            return outline.Count != 0 ? outline.ToArray() : new[] { sorted[0] };
        }
    }

    // one copy of a model in the fixed group of a room
    public class FixedPiece
    {
        public int Member { get; set; }
        public int Instance { get; set; }
        public EbxAssetEntry Model { get; set; }
        public EbxAssetEntry Mesh { get; set; }
        public Matrix3D Place { get; set; }
        public bool IsSolid { get; set; }
        public bool IsNetworked { get; set; }
        public bool CastsSunShadow { get; set; }

        // the hash of another look's name, 0 for the normal one
        public uint Variation { get; set; }
        public EbxAssetEntry Finish { get; set; }
        public bool IsNew { get; set; }
    }

    public class MapModel
    {
        public Rect3D Box { get; set; }
        public ModelShape Shape { get; set; }
        public ResAssetEntry Mesh { get; set; }
    }

    // everything with a model that the files put into a room
    public static class Surroundings
    {
        // rooms that take the place of others with an upgrade or a choice, the ruins before the first story moment, and things that aren't rooms
        private static readonly Regex Alternates = new Regex("phase_postsetback$|_upg(?!_tower_default)|mainhall_|fakeint|cutscenes|vfx_|lights", RegexOptions.IgnoreCase);

        // the game takes this one down itself after the first of the two quests
        private const string Scaffolding = "art_phase_1_construction";

        // rooms with an upgrade flag of their own instead of a story step. What the stables wait for isn't known, so they come with the courtyard's
        private static readonly Dictionary<string, UpgradeRule> Upgrades = new Dictionary<string, UpgradeRule>(StringComparer.OrdinalIgnoreCase)
        {
            { "art_infirmary2", new UpgradeRule { Upgrades = GameUpgrades.Infirmary, IsWithout = true } },
            { "art_infirmary_upgrade", new UpgradeRule { Upgrades = GameUpgrades.Infirmary } },
            { "art_courtyard_upper_upg_sparring_ring", new UpgradeRule { Upgrades = GameUpgrades.SparringRing } },
            { "art_stables_upgrade", new UpgradeRule { Upgrades = GameUpgrades.Courtyard } },
            { "art_upg_tower_default", new UpgradeRule { Upgrades = GameUpgrades.Tower, IsWithout = true } },
            { "art_upg_tower_mage", new UpgradeRule { Upgrades = GameUpgrades.MageTower } },
            { "art_upg_tower_templar", new UpgradeRule { Upgrades = GameUpgrades.TemplarTower } },
            { "art_garden_upg_chantry", new UpgradeRule { Upgrades = GameUpgrades.ChantryGarden } },
            { "art_garden_upg_nursery", new UpgradeRule { Upgrades = GameUpgrades.HerbGarden } }
        };

        private static readonly Dictionary<EbxAssetEntry, MapModel> Known = new Dictionary<EbxAssetEntry, MapModel>();

        private class Reading
        {
            // what the project has of the room's files
            public List<object> State;
            public List<MapItem> Items;
        }

        private static readonly Dictionary<EbxAssetEntry, Reading> LastRead = new Dictionary<EbxAssetEntry, Reading>();

        // a tab changes a file in place, so a reading can be old without a new file
        public static void ForgetChanged()
        {
            foreach (EbxAssetEntry room in LastRead.Where(r => r.Value.State.Count != 0).Select(r => r.Key).ToList())
                LastRead.Remove(room);
        }

        // the room itself, and what the rooms around it put near it. Without a room the whole level
        public static List<MapItem> Around(Level level, EbxAssetEntry room)
        {
            IReadOnlyList<EbxAssetEntry> rooms = level.Rooms();
            HashSet<EbxAssetEntry> changed = new HashSet<EbxAssetEntry>(Room.Changed(rooms));
            List<EbxAssetEntry> layers = App.AssetManager.EnumerateEbx("WorldPartData", true).ToList();
            List<MapItem> items = new List<MapItem>();
            foreach (EbxAssetEntry r in rooms)
            {
                bool isShown = r == room || IsOnMap(r);
                // of the others only what the project adds
                if (isShown || changed.Contains(r))
                    items.AddRange(ReadOnce(r, StateOf(r, layers)).Where(i => i.IsNew || isShown && (r == room || !IsEffect(i))));
            }
            return items;
        }

        // only what the project adds, in all rooms
        public static List<MapItem> Added(Level level)
        {
            List<EbxAssetEntry> layers = App.AssetManager.EnumerateEbx("WorldPartData", true).ToList();
            return Room.Changed(level.Rooms()).SelectMany(r => ReadOnce(r, StateOf(r, layers))).Where(i => i.IsNew).ToList();
        }

        public static bool IsOnMap(EbxAssetEntry room) => room.Filename.StartsWith("art_", StringComparison.OrdinalIgnoreCase) && (!Alternates.IsMatch(room.Filename) || UpgradeOf(room) != null);

        // the game loads these only at some story steps, with an upgrade or for one character, or there is hardly anything in them
        private static readonly Regex Sometimes = new Regex("_upg_|_upgrade|infirmary|_mer_|_05_|phase_|postsetback|smithy_(arrival|repaired)|lelianna|dagna|deskprops|romance|banners|drapery|flags|globals|vfx", RegexOptions.IgnoreCase);

        // the room most things around a spot belong to. In a small room that is inside a big one it is the small one
        public static EbxAssetEntry RoomAt(ILookup<EbxAssetEntry, MapItem> things, Point3D spot)
        {
            double NearnessOf(MapItem item)
            {
                Rect3D box = item.Bounds;
                double x = Math.Max(0, Math.Max(box.X - spot.X, spot.X - box.X - box.SizeX)), y = Math.Max(0, Math.Max(box.Y - spot.Y, spot.Y - box.Y - box.SizeY)), z = Math.Max(0, Math.Max(box.Z - spot.Z, spot.Z - box.Z - box.SizeZ));
                double away = Math.Sqrt(x * x + y * y + z * z), size = Math.Max(box.SizeX, Math.Max(box.SizeY, box.SizeZ));
                // the box of a big rock reaches around half the castle
                return away < 20 ? Math.Min(1, 64 / (size * size)) / (1 + away * away * away) : 0;
            }
            return things.Where(r => !Sometimes.IsMatch(r.Key.Filename)).Select(r => new { Room = r.Key, Near = r.Where(i => !i.IsHelper && !i.IsPlant).Sum(i => NearnessOf(i)) / Math.Log(2 + r.Count()) })
                .Where(r => r.Near > 0.0003).OrderByDescending(r => r.Near).FirstOrDefault()?.Room;
        }

        // whether other things than its own can go into a room
        public static bool CanTake(Level level, EbxAssetEntry room)
        {
            return room.Filename.StartsWith("art_", StringComparison.OrdinalIgnoreCase) && !Alternates.IsMatch(room.Filename) && !Sometimes.IsMatch(room.Filename) && !room.Filename.StartsWith("art_vista", StringComparison.OrdinalIgnoreCase) && LoadAreas.Of(level).IsSteady(room.Filename);
        }

        // the room a spot is in, of those the game has loaded there
        public static EbxAssetEntry LoadedRoomAt(Level level, Point3D spot)
        {
            LoadAreas areas = LoadAreas.Of(level);
            return RoomAt(Around(level, null).Where(i => !IsEffect(i) && areas.IsLoaded(i.Room.Filename, spot)).ToLookup(i => i.Room), spot);
        }

        public static UpgradeRule UpgradeOf(EbxAssetEntry room) => Upgrades.TryGetValue(room.Filename, out UpgradeRule rule) ? rule : null;

        public static bool IsEffect(MapItem item) => item.Name.StartsWith("vfx_", StringComparison.OrdinalIgnoreCase);

        private static List<object> StateOf(EbxAssetEntry room, List<EbxAssetEntry> changedLayers)
        {
            List<AssetEntry> files = new List<AssetEntry> { room, App.AssetManager.GetResEntry(PhysicsOf(room)) };
            files.AddRange(changedLayers.Where(l => l.Name.StartsWith(room.Name + "/", StringComparison.OrdinalIgnoreCase)));
            return files.Where(f => f?.IsModified == true).SelectMany(f => new[] { f, f.ModifiedEntry?.Data, f.ModifiedEntry?.DataObject }).ToList();
        }

        private static List<MapItem> ReadOnce(EbxAssetEntry room, List<object> state)
        {
            if (LastRead.TryGetValue(room, out Reading last) && last.State.SequenceEqual(state) && !HasImports(last.Items))
                return last.Items;

            List<MapItem> items;
            try
            {
                items = Read(room);
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Scenery Editor: {0} is missing on the map: {1}", room.Filename, e.Message);
                return new List<MapItem>();
            }
            if (HasImports(items))
                LastRead.Remove(room);
            else
                LastRead[room] = new Reading { State = state, Items = items };
            return items;
        }

        private static bool HasImports(List<MapItem> items) => items.Any(i => i.Mesh.IsModified);

        private static string PhysicsOf(EbxAssetEntry room) => (room.Name + "/staticmodelgroup_physics_win32").ToLower();

        public static List<MapItem> Read(EbxAssetEntry room)
        {
            List<MapItem> items = new List<MapItem>();
            RoomFile file = new RoomFile(room, false);
            if (file.Asset == null || !file.Asset.IsValid)
                return items;

            List<KeyValuePair<RoomFile, Matrix3D>> layers = new List<KeyValuePair<RoomFile, Matrix3D>>();
            foreach (PointerRef pointer in file.Root.Objects)
            {
                if (pointer.Type != PointerRefType.Internal || pointer.Internal.GetType().Name != "WorldPartReferenceObjectData")
                    continue;
                PointerRef blueprint = ((dynamic)pointer.Internal).Blueprint;
                EbxAssetEntry entry = blueprint.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(blueprint.External.FileGuid) : null;
                RoomFile layer = entry != null ? new RoomFile(entry, false) : null;
                if (layer?.Asset != null && layer.Asset.IsValid)
                    layers.Add(new KeyValuePair<RoomFile, Matrix3D>(layer, ToMatrix(((dynamic)pointer.Internal).BlueprintTransform)));
            }

            StoryTimes times = new StoryTimes(new[] { file }.Concat(layers.Select(l => l.Key)));
            Wiring wiring = new Wiring(file, layers.Select(l => l.Key).ToList(), null);
            List<object> groups = file.Asset.Objects.Where(o => o.GetType().Name == "StaticModelGroupEntityData").ToList();
            Twins twins = new Twins(file, groups.FirstOrDefault(), layers.SelectMany(l => l.Key.Asset.Objects.Where(o => IsLoose(o) && l.Key.IsAdded(o)).Select(o => new KeyValuePair<RoomFile, object>(l.Key, o))), wiring);
            List<FixedPiece> own = new List<FixedPiece>();
            foreach (object group in groups)
            {
                HashSet<uint> switched = wiring.SwitchedByProject(new PointerRef(group));
                List<FixedPiece> pieces = FixedIn(file, group).Where(p => !p.IsNew || !twins.IsTwin(p.Member, p.Instance)).ToList();
                own.AddRange(pieces);
                ReadModels(pieces.Select(p => p.Mesh ?? (p.Model != null ? Models.ShownMeshOf(p.Model) : null)));
                foreach (FixedPiece piece in pieces)
                    Add(items, room, IdOf(room, piece.Member, piece.Instance), piece.Model, piece.Mesh, piece.Place, (switched.Contains(Wiring.FieldOf(piece.Member, piece.Instance)) ? TimesOf(p => wiring.ReadMember(new PointerRef(group), piece.IsSolid, p), piece.Member, piece.Instance) : null) ?? times.OfMember(group, piece.Member, piece.Instance), piece.IsNew, piece.Member, piece.Instance, piece.Variation, piece.Finish);
            }
            Finishes.Remember(room, own);
            foreach (KeyValuePair<RoomFile, Matrix3D> layer in layers)
            {
                foreach (object obj in layer.Key.Asset.Objects.Where(IsLoose))
                {
                    PointerRef pointer = ((dynamic)obj).Blueprint;
                    if (pointer.Type != PointerRefType.External)
                        continue;
                    EbxAssetEntry model = App.AssetManager.GetEbxEntry(pointer.External.FileGuid);
                    if (layer.Key.IsAdded(obj))
                    {
                        Guid id = RoomFile.IdOf(obj);
                        bool hasTwin = twins.Has(id);
                        Add(items, room, id, model, null, PlaceOf(obj) * layer.Value, TimesOf(p => wiring.Read(layer.Key.LinkTo(obj), p, hasTwin)) ?? (hasTwin ? null : times.Of(obj)), true, variation: Models.HashOf(Models.LookOf(obj)), finish: twins.FinishOf(id));
                        continue;
                    }
                    bool isLowered = IsLowered(layer.Key, obj);
                    Add(items, room, IdOf(room, obj), model, null, PlaceOf(isLowered ? layer.Key.OwnOf(obj) : obj) * layer.Value, isLowered ? new bool[StoryMoment.All.Count] : times.Of(obj), false, -1, unchecked((int)RoomFile.SaveIdOf(obj)), Models.HashOf(Models.LookOf(obj)));
                }
            }
            if (room.Filename.Equals(Scaffolding, StringComparison.OrdinalIgnoreCase))
            {
                foreach (MapItem item in items)
                    item.Times = StoryMoment.All.Select((m, i) => m.IsSet(StoryStep.AdamantOrHalamshiral) != true && item.Times?[i] != false).ToArray();
            }
            items.ForEach(i => i.Upgrade = UpgradeOf(room));
            return items;
        }

        // a thing of the project that depends on other choices too counts as if they allow it
        private static bool[] TimesOf(Action<Piece> read, int member = -1, int instance = 0)
        {
            Piece piece = new Piece { Member = member, Instance = instance };
            read(piece);
            return piece.Switch == PieceSwitch.Visibility ? StoryMoment.All.Select(piece.IsShownAt).ToArray() : null;
        }

        private static readonly Dictionary<EbxAssetEntry, int> OwnCounts = new Dictionary<EbxAssetEntry, int>();

        // a project can only add members at the end, the connections count them
        public static int OwnMembers(RoomFile file, object group)
        {
            if (file.Entry.IsAdded)
                return 0;
            if (!file.Entry.HasModifiedData && !file.IsChanged)
                return int.MaxValue;
            if (!OwnCounts.TryGetValue(file.Entry, out int count))
            {
                object own = App.AssetManager.GetEbx(file.Entry, true).Objects.FirstOrDefault(o => o.GetType() == group.GetType() && RoomFile.IdOf(o) == RoomFile.IdOf(group));
                OwnCounts[file.Entry] = count = own != null ? ((dynamic)own).MemberDatas.Count : 0;
            }
            return count;
        }

        public static bool IsLoose(object obj) => obj.GetType().Name == "ObjectReferenceObjectData";

        private static Matrix3D PlaceOf(object obj) => ToMatrix(((dynamic)obj).BlueprintTransform);

        // how a loose thing without an id is hidden, cleanup mods do it too
        public const double Lowered = 300;

        public static bool IsLowered(RoomFile file, object obj)
        {
            Matrix3D own = PlaceOf(file.OwnOf(obj)), now = PlaceOf(obj);
            return own.OffsetY - now.OffsetY > Lowered / 3 && Math.Abs(own.OffsetX - now.OffsetX) < 1 && Math.Abs(own.OffsetZ - now.OffsetZ) < 1;
        }

        // whether the project has it somewhere else than the game
        public static bool IsMoved(RoomFile file, object obj)
        {
            Matrix3D a = PlaceOf(file.OwnOf(obj)), b = PlaceOf(obj);
            return new[] { a.OffsetX - b.OffsetX, a.OffsetY - b.OffsetY, a.OffsetZ - b.OffsetZ, a.M11 - b.M11, a.M12 - b.M12, a.M13 - b.M13, a.M21 - b.M21, a.M22 - b.M22, a.M23 - b.M23, a.M31 - b.M31, a.M32 - b.M32, a.M33 - b.M33 }.Any(d => Math.Abs(d) > 0.00005);
        }

        // fixed things have no id in the files, this one stays the same as long as the room does
        public static Guid IdOf(EbxAssetEntry room, int member, int instance) => IdFrom(room, 0, (uint)((member + 1) << 16 | instance));

        // most of the game's loose things have none either
        public static Guid IdOf(EbxAssetEntry room, object loose) => RoomFile.IdOf(loose) is Guid id && id != Guid.Empty ? id : IdOf(room, RoomFile.SaveIdOf(loose));
        public static Guid IdOf(EbxAssetEntry room, uint saveId) => IdFrom(room, 4, saveId);

        // the way back from the id of a moved piece: which of the game's things it was
        public static bool FindOrigin(Level level, Guid piece, out EbxAssetEntry room, out int member, out int instance)
        {
            byte[] bytes = Wiring.GameIdIn(piece);
            foreach (EbxAssetEntry entry in level.Rooms())
            {
                byte[] own = entry.Guid.ToByteArray();
                if (!bytes.Skip(8).SequenceEqual(own.Skip(8).Take(4)))
                    continue;
                bool isLoose = bytes.Take(4).SequenceEqual(own.Take(4));
                if (!isLoose && !bytes.Skip(4).Take(4).SequenceEqual(own.Skip(4).Take(4)))
                    continue;
                int at = isLoose ? 4 : 0;
                uint number = BitConverter.ToUInt32(bytes, at) ^ BitConverter.ToUInt32(own, at);
                room = entry;
                member = isLoose ? -1 : (int)(number >> 16) - 1;
                instance = isLoose ? unchecked((int)number) : (int)(number & 0xFFFF);
                return true;
            }
            room = null;
            member = instance = 0;
            return false;
        }

        private static Guid IdFrom(EbxAssetEntry room, int at, uint number)
        {
            byte[] id = room.Guid.ToByteArray();
            foreach (byte part in BitConverter.GetBytes(number))
                id[at++] ^= part;
            return new Guid(id);
        }

        public static IEnumerable<FixedPiece> FixedIn(RoomFile file, dynamic group)
        {
            EbxAssetEntry room = file.Entry;
            List<Matrix3D> parts = null;
            int ownCount = OwnMembers(file, group), index = -1;
            foreach (dynamic member in group.MemberDatas)
            {
                index++;
                PointerRef type = member.MemberType;
                EbxAssetEntry model = type.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(type.External.FileGuid) : null;
                PointerRef own = member.MeshAsset;
                EbxAssetEntry mesh = own.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(own.External.FileGuid) : null;

                List<bool> shadows = member.InstanceCastSunShadow;
                List<uint> variations = member.InstanceObjectVariation;
                FixedPiece Piece(int i, Matrix3D place, bool isSolid) => new FixedPiece
                {
                    Member = index, Instance = i, Model = model, Mesh = mesh, Place = place, IsSolid = isSolid, IsNetworked = (uint)member.NetworkIdRange.First != uint.MaxValue, IsNew = index >= ownCount,
                    CastsSunShadow = i >= shadows.Count || shadows[i], Variation = i < variations.Count ? variations[i] : 0, Finish = Twins.FinishOf(member, i)
                };

                uint first = (uint)member.PhysicsPartRange.First;
                if (first == uint.MaxValue)
                {
                    int instance = 0;
                    foreach (dynamic transform in member.InstanceTransforms)
                        yield return Piece(instance++, ToMatrix(transform), false);
                    continue;
                }

                if (parts == null)
                    parts = ReadParts(room);
                uint step = Math.Max(1, (uint)member.PhysicsPartCountPerInstance);
                for (uint i = 0; i < (uint)member.InstanceCount && first + i * step < parts.Count; i++)
                    yield return Piece((int)i, parts[(int)(first + i * step)], true);
            }
        }

        private static List<Matrix3D> ReadParts(EbxAssetEntry room)
        {
            byte[] data = ReadRes(PhysicsOf(room));
            return data != null ? PhysicsParts.Read(data) : new List<Matrix3D>();
        }

        private static byte[] ReadRes(string name)
        {
            ResAssetEntry entry = App.AssetManager.GetResEntry(name.ToLower());
            using (Stream stream = entry != null ? App.AssetManager.GetRes(entry) : null)
            {
                if (stream == null)
                    return null;
                using (NativeReader reader = new NativeReader(stream))
                    return reader.ReadToEnd();
            }
        }

        // a piece that isn't in the project yet, null when its size isn't known
        public static MapItem Describe(EbxAssetEntry room, Guid id, EbxAssetEntry model, Matrix3D place, uint variation, EbxAssetEntry finish = null)
        {
            List<MapItem> items = new List<MapItem>();
            Add(items, room, id, model, null, place, variation: variation, finish: finish);
            return items.FirstOrDefault();
        }

        private static void Add(List<MapItem> items, EbxAssetEntry room, Guid id, EbxAssetEntry model, EbxAssetEntry mesh, Matrix3D place, bool[] times = null, bool isNew = false, int member = -1, int instance = 0, uint variation = 0, EbxAssetEntry finish = null)
        {
            if (mesh == null && model != null)
                mesh = Models.ShownMeshOf(model);
            MapModel known = mesh != null ? ReadModel(mesh) : null;
            if (known != null)
                items.Add(new MapItem((model ?? mesh).Filename, id, room, place, known.Box, known.Shape, known.Mesh) { Times = times, IsNew = isNew, Member = member, Instance = instance, Variation = variation, Finish = finish });
        }

        private static MapModel ReadModel(EbxAssetEntry mesh)
        {
            ResAssetEntry res = App.AssetManager.GetResEntry(mesh.Name.ToLower());
            if (res == null)
                return null;
            if (!res.IsModified && Known.TryGetValue(mesh, out MapModel model))
                return model;

            model = ReadNew(mesh, res);
            if (!res.IsModified)
                Known[mesh] = model;
            return model;
        }

        private static MapModel ReadNew(EbxAssetEntry mesh, ResAssetEntry res)
        {
            try
            {
                Rect3D box = BoxOf(ReadRes(res.Name));
                if (!box.IsEmpty)
                {
                    ModelShape shape = ReadShape(res, box);
                    // an import leaves the old box in the file
                    return new MapModel { Box = res.IsModified ? shape.Box() : box, Shape = shape, Mesh = res };
                }
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Scenery Editor: {0} is missing on the map: {1}", mesh.Filename, e.Message);
            }
            return null;
        }

        // a big room has hundreds of models the map doesn't know yet, and each takes a few milliseconds to read. The textures are read side by side the same way
        private static void ReadModels(IEnumerable<EbxAssetEntry> meshes)
        {
            // the window must never wait for other threads, they could be waiting for the window
            if (Application.Current?.Dispatcher.CheckAccess() == true)
                return;
            List<EbxAssetEntry> unknown = meshes.Where(m => m != null && !Known.ContainsKey(m)).Distinct().ToList();
            if (unknown.Count < 4)
                return;
            MapModel[] read = new MapModel[unknown.Count];
            bool[] isRead = new bool[unknown.Count];
            Parallel.For(0, unknown.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(8, Environment.ProcessorCount / 2)) }, i =>
            {
                ResAssetEntry res = App.AssetManager.GetResEntry(unknown[i].Name.ToLower());
                if (res == null || res.IsModified)
                    return;
                read[i] = ReadNew(unknown[i], res);
                isRead[i] = true;
            });
            for (int i = 0; i < read.Length; i++)
            {
                if (isRead[i])
                    Known[unknown[i]] = read[i];
            }
        }

        private static ModelShape ReadShape(ResAssetEntry res, Rect3D box)
        {
            try
            {
                // what one can stand on has to be exact, and plants look odd with big leaves
                return ModelShape.Read(res, MapItem.IsWideEnough(box.SizeX, box.SizeZ) || MapItem.IsPlantModel(res.Name) || MapItem.IsTreeModel(res.Filename) ? int.MaxValue : ModelShape.EnoughTriangles);
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Scenery Editor: {0} is only a box on the map: {1}", res.Filename, e.Message);
                return ModelShape.Of(box);
            }
        }

        // a mesh resource starts with the box around the mesh
        private static Rect3D BoxOf(byte[] data)
        {
            if (data == null || data.Length < 32)
                return Rect3D.Empty;
            double F(int i) => BitConverter.ToSingle(data, i * 4);
            Vector3D size = new Point3D(F(4), F(5), F(6)) - new Point3D(F(0), F(1), F(2));
            return size.X >= 0 && size.Y >= 0 && size.Z >= 0 && size.Length > 0 ? new Rect3D(F(0), F(1), F(2), size.X, size.Y, size.Z) : Rect3D.Empty;
        }

        public static Matrix3D ToMatrix(dynamic t)
        {
            return new Matrix3D(t.right.x, t.right.y, t.right.z, 0, t.up.x, t.up.y, t.up.z, 0, t.forward.x, t.forward.y, t.forward.z, 0, t.trans.x, t.trans.y, t.trans.z, 1);
        }
    }
}
