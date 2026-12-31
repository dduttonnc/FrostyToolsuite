using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Frosty.Core;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // a room from above, cut into layers: a floor and what stands on it up to a bit over the head of the player
    public partial class RoomMap : FrameworkElement
    {
        public const int AnyTime = -1;

        private const double OverHead = 2.2;
        private const double LayerReach = 1.5;

        // a floor further down than this isn't what a piece stands on
        private const double FarDown = 3;

        // the tilt where turning around a spot stops to take the eye further down
        private const double LowestTurn = 75;
        // the ground shows below the layer too
        private const double GroundReach = 10;
        private const double MinScale = 0.5;
        // with perspective one can look almost to the horizon
        public double MostTilt => !isPerspective || !usesCard ? 75 : isWalking ? 150 : 85;
        private const double MaxScale = 200;

        private static readonly Brush Back = Frozen(0x1A, 0x1A, 0x1A);
        private static readonly Brush GroundFill = Frozen(MapPicture.Ground.R, MapPicture.Ground.G, MapPicture.Ground.B);
        private static readonly Brush Shade = Frozen(0x15, 0x15, 0x15, 0xB3);
        private static readonly Brush TextFill = Frozen(0xE0, 0xE0, 0xE0);
        private static readonly Brush UnsavedFill = Frozen(0xF0, 0xBE, 0x4A);
        private static readonly Pen WallLine = Frozen(Frozen(0xA8, 0xB2, 0xC2));
        private static readonly Pen CurrentLine = Frozen(Brushes.White);
        private static readonly Brush CompassFill = Frozen(0x18, 0x18, 0x18, 0xD0);
        private static readonly Pen XLine = Frozen(Frozen(0xE8, 0x41, 0x3C), null, 2);
        private static readonly Pen YLine = Frozen(Frozen(0x7F, 0xD3, 0x2C), null, 2);
        private static readonly Pen ZLine = Frozen(Frozen(0x2F, 0x7D, 0xFF), null, 2);
        private static readonly Pen RoomLine = Frozen(Frozen(0x35, 0xD0, 0xE6), DashStyles.Dash);

        // everything, and what is there at the shown time
        private List<MapItem> items = new List<MapItem>();
        private List<MapItem> present = new List<MapItem>();
        private Box[] boxes = new Box[0];
        private List<MapItem> boxesOf;

        // how many things the last picture had, and the last one of what is around it
        private readonly int[] seen = new int[2];
        // what one can stand on, by squares of 16 m
        private readonly Dictionary<(int, int), List<MapItem>> wide = new Dictionary<(int, int), List<MapItem>>();
        private readonly List<MapItem> vast = new List<MapItem>();
        private HashSet<Guid> added = new HashSet<Guid>();
        private EbxAssetEntry room;
        private Rect3D limits = Rect3D.Empty;
        private RoomArea roomArea;
        private MapItem current;
        private bool isThing;
        private PieceTransform cameFrom;
        private List<double> layers = new List<double>();

        // drawn once, and again when something in them changes
        private readonly Kept keptSpeed = new Kept(), keptKeys = new Kept(), keptHelp = new Kept();

        private double mainLayer;
        private double roomLayer;
        private double height;
        private bool isAll;
        private LandStep land;
        private bool isLevel;
        private bool isDimmed = true;
        private bool listsAllFloors;
        private int moment = AnyTime;
        private GameUpgrades upgrades;

        private MapView view;
        private MapPicture picture;

        // a coarse one of a lot more than the window, seen at the edges while the map moves fast
        private MapPicture backdrop;
        private bool isBackdropOld;
        private bool isViewMoving;
        private HashSet<Guid> unsaved = new HashSet<Guid>();
        private List<MapItem> starred;
        private (List<MapItem>, HashSet<Guid>) starredOf;
        private bool isDrawing;
        private bool showsRoomFrame;

        // the box with what one can do during a drag, and whether it had to go down out of the way
        private bool showsDragHelp;
        private bool showsKeyHelp;
        private bool showsCompass = true;
        private bool showsSpeed;
        private double topInset;
        private bool isHelpLow;

        // a second picture for the same frame of the screen would have to wait until that one is over
        private bool isFrameTaken;
        private TimeSpan frame;
        private volatile bool isStale;
        // false once the graphics card failed, then the processor draws
        private volatile bool usesCard = true;
        private bool isPerspective;
        private Terrain ground;
        private bool showsGround;
        private bool showsPlants = true;
        private double fieldOfView = 50;
        private int sharpestTexture;
        private bool isTextureOld;
        private bool hasNewTextures;
        private bool isGroundOpen;
        private Rect3D castle;
        private bool countsTrees;
        private MapCard card;
        private readonly CardFrame pictureFrame = new CardFrame(), backdropFrame = new CardFrame();
        private readonly DrawSpeed speed;
        private readonly Stopwatch clock = Stopwatch.StartNew();

        // when the next picture was asked for, and when the last one was done
        private double askedAt;
        private double doneAt;
        private bool isFitted;
        private bool isViewPicked;
        private Point mouseDown;
        private MapView viewDown;
        private bool isMoving;
        private bool isGrabbed;
        private bool isRefused;
        private double grabHeight;
        private bool isLifting;

        // after the keys have moved the eye it can look up too, and it stays where it is when the slider turns the view
        private bool isWalking;

        // the mouse turns the view around what is under it, not around the eye
        private bool isPivoting;
        private readonly HashSet<Key> held = new HashSet<Key>();
        private TimeSpan lastStep;
        private double walked;
        private int walkEnd;
        private bool wasTurnButtonDown;
        private int turnEnd;

        // dragging moves as far as if the thing under the mouse was at least this many meters away
        private const double NearDrag = 30;

        // what the wheel flies to
        private Point3D? wheelSpot;
        private Point wheelMouse;
        private int wheelTime;
        private bool canFlyThrough;

        // the picked thing while the mouse drags or raises it
        private MapItem dragged;
        private Vector3D movedBy;
        private double spunBy;

        // from where Shift moves the dragged thing up and down, and how far it was then
        private Point liftedFrom;
        private Vector3D liftedAt;
        private bool isLifted;

        private Point3D? droppedOn;

        // how far the keys took the dragged thing along, and how far it was lifted
        private Vector carried;
        private double lifted;

        // the floor a drag began on, NaN when the thing keeps its height. A floor that can be seen is followed anywhere
        private double standsOn;
        private bool isFloorSeen;

        // things on the map stay on the floor while they are dragged
        public bool SticksToFloor { get; set; } = true;

        // a thing that was lifted here stays whole on this floor, or it would be gone in the middle of a drag
        private bool wasLifted;
        private Point3D? wholeAt;
        private double wholeOn;
        private readonly DispatcherTimer raiseEnd = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        private readonly DispatcherTimer sayEnd = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        private string said;
        private bool isTurning;

        // where the turning began, and how far the hidden mouse has jumped since then
        private Int32Point? turnedAt;
        private Point turnSpot;
        private Vector jumped;
        private bool isKeptInside;

        // how much faster than normal the keys and the left mouse button move
        public double Speed { get; set; } = 1;
        public bool IsTurnInverted { get; set; }

        // how much looking up or down makes flying climb or sink, -5 is level and 5 the most
        public double ClimbOffset { get; set; }
        public bool IsTiltInverted { get; set; }

        // a dashed line around everything in the room
        public bool ShowsRoomFrame
        {
            get => showsRoomFrame;
            set
            {
                showsRoomFrame = value;
                InvalidateVisual();
            }
        }

        public bool ShowsDragHelp
        {
            get => showsDragHelp;
            set
            {
                showsDragHelp = value;
                InvalidateVisual();
            }
        }

        public bool ShowsKeyHelp
        {
            get => showsKeyHelp;
            set
            {
                showsKeyHelp = value;
                InvalidateVisual();
            }
        }

        public event Action KeyHelpClosed;

        public bool ShowsCompass
        {
            get => showsCompass;
            set
            {
                showsCompass = value;
                InvalidateVisual();
            }
        }

        // the numbers on how long a picture takes
        public bool ShowsSpeed
        {
            get => showsSpeed;
            set
            {
                showsSpeed = value;
                InvalidateVisual();
            }
        }

        public string PerSecond => speed.PerSecond;
        public event Action SpeedChanged;

        // what lies over the top of the map, the boxes here start below that
        public double TopInset
        {
            get => topInset;
            set
            {
                if (topInset == value)
                    return;
                topInset = value;
                InvalidateVisual();
            }
        }

        // with perspective the wheel goes through the ground, and from below it isn't there
        public bool IsGroundOpen
        {
            get => isGroundOpen;
            set
            {
                isGroundOpen = value;
                Redraw();
            }
        }

        // the layers of the whole level, not only those in the room
        public bool ListsAllFloors
        {
            get => listsAllFloors;
            set
            {
                listsAllFloors = value;
                FindLayers();
                double layer = LayerOf(height);
                if (land == null || !ListsLand)
                {
                    land = null;
                    height = isAll && layers.Count != 0 ? layers.Last() : double.IsNaN(layer) ? mainLayer : layer;
                }
                Redraw();
            }
        }

        // which of the story moments the map shows
        public int Moment
        {
            get => moment;
            set
            {
                moment = value;
                FindPresent();
                Redraw();
            }
        }

        // with what the player can have built, instead of what stands there before
        public GameUpgrades Upgrades
        {
            get => upgrades;
            set
            {
                upgrades = value;
                FindPresent();
                Redraw();
            }
        }

        // the whole level without a picked room
        public bool IsLevelOnly => room == null && items.Count != 0;

        // the highest, lowest and outermost the room's own things reach
        public Rect3D Limits => limits;

        // the floor of the layer the map shows
        public double FloorHeight => height;
        public bool IsAll => isAll;

        // the rest of the level darker than the room
        public bool IsDimmed
        {
            get => isDimmed;
            set
            {
                isDimmed = value;
                Redraw();
            }
        }

        // like a camera, only the graphics card draws it
        public bool IsPerspective
        {
            get => isPerspective;
            set
            {
                isPerspective = value;
                if (!value)
                    StopWalking();
                TurnTo(view.Angle, view.Tilt);
            }
        }

        // the terrain outside, null as long as it isn't read
        public Terrain Outside
        {
            get => ground;
            set
            {
                ground = value;
                Redraw();
            }
        }

        public bool ShowsGround
        {
            get => showsGround;
            set
            {
                showsGround = value;
                Redraw();
            }
        }

        // trees, bushes, vines and flowers of the game
        public bool ShowsPlants
        {
            get => showsPlants;
            set
            {
                showsPlants = value;
                FindPresent();
                Redraw();
            }
        }

        // whose rooms these are
        public Level Level { get; set; }

        // the most pixels the short side of a texture can have, 0 for plain colors
        public int SharpestTexture
        {
            get => sharpestTexture;
            set
            {
                sharpestTexture = value;
                isBackdropOld = true;
                Redraw();
            }
        }

        // an import may have changed some
        public void ReadTexturesAgain()
        {
            isTextureOld = true;
            Redraw();
        }

        // degrees from the top of the window to the bottom, with perspective
        public double FieldOfView
        {
            get => fieldOfView;
            set
            {
                fieldOfView = value;
                Redraw(true);
            }
        }

        // stays under the next layer
        private double Cut => isAll && (isLevel || listsAllFloors) ? double.MaxValue : land != null ? land.To : layers.Where(l => l > height).Select(l => l - 0.1).Concat(new[] { height + OverHead }).Min();

        public event Action CardFailed;

        // how much higher the wheel has put the picked thing so far
        public event Action<double, double> Raising;

        // the picked thing was dragged or raised to there
        public event Action<Point3D, double> Dropped;
        // X, Z and the floor there, NaN where none is known
        public event Action<double, double, double> SpotPicked;
        public event Action<MapItem> ThingPicked;

        // what a click there picks, and all that is there
        // the thing under the mouse, everything there, and the spot itself
        public event Action<MapItem, List<MapItem>, Point3D?> MenuAsked;

        // the picked thing doesn't come along with the mouse
        public event Action DragRefused;
        public event Action<double, double, double, MapItem> MouseOver;
        public event Action Turned;

        // degrees, 0 looks straight down
        public double Tilt
        {
            get => view.Tilt;
            set => TurnTo(view.Angle, value);
        }

        public RoomMap()
        {
            ClipToBounds = true;
            Cursor = Cursors.Cross;
            Focusable = true;
            FocusVisualStyle = null;
            Unloaded += (s, e) =>
            {
                CancelMove();
                LetGoOfKeys();
                FreeCard();
            };
            Loaded += (s, e) => Redraw();
            pictureFrame.Lost += () => Redraw();
            speed = new DrawSpeed(About);
            speed.Changed += () =>
            {
                if (showsSpeed)
                    InvalidateVisual();
                SpeedChanged?.Invoke();
            };
            raiseEnd.Tick += (s, e) => FinishRaise();
            sayEnd.Tick += (s, e) => Say(null);
        }

        #region -- Content --

        // the next click means a spot, whatever stands there
        public bool IsPlacing { get; set; }

        // whether the picked thing can be dragged
        public bool CanDrag { get; set; }

        // another room shows up without the map going to it
        public bool KeepsView { get; set; }

        // the camera picked the room, so the others stay as bright as they were
        public bool IsRoomFollowed { get; set; }

        public bool IsMoving => IsMouseCaptured || held.Count != 0 || !isFitted;

        // moved by hand since a room or all of Skyhold was shown
        public bool IsViewPicked => isViewPicked;

        // where one is with Perspective, otherwise the middle of the map. Null from far away
        public Point3D? CameraSpot => items.Count == 0 || view.Scale == 0 ? null
            : view.Eye != 0 ? view.EyeSpot
            : ActualWidth / view.Scale < 60 ? PictureSpot(new Point(ActualWidth / 2, ActualHeight / 2)) : null;

        // what the camera looks at from up close
        public Point3D? SeenSpot => items.Count != 0 && view.Eye != 0 && PictureSpot(new Point(ActualWidth / 2, ActualHeight / 2)) is Point3D seen && (seen - view.EyeSpot).Length < 40 ? seen : (Point3D?)null;

        public void Show(EbxAssetEntry inRoom, List<MapItem> inItems, IEnumerable<Guid> addedPieces)
        {
            bool isOther = room != inRoom && !KeepsView;
            isViewPicked |= KeepsView;
            KeepsView = false;
            room = inRoom;
            isLevel |= room == null && !isOther;
            items = inItems.Where(i => !i.IsHelper || i.IsNew).GroupBy(i => i.Room).SelectMany(WithoutSunk).ToList();
            FindPresent();
            added = new HashSet<Guid>(addedPieces);
            if (room == null)
                current = null;
            // trees reach far over the walls
            countsTrees = items.All(i => i.Room != room || i.IsTree);
            List<MapItem> own = WithoutLowered(items.Where(i => i.Room == room && (countsTrees || !i.IsTree)).ToList());
            limits = own.Aggregate(Rect3D.Empty, (all, i) => Rect3D.Union(all, i.Bounds));
            roomArea = own.Count != 0 ? new RoomArea(own) : null;
            castle = Rect3D.Empty;
            if (isOther)
            {
                isFitted = isViewPicked = isAll = isLevel = false;
                land = null;
                StopWalking();
                view.Tilt = Math.Min(view.Tilt, MostTilt);
                Turned?.Invoke();
            }
            double before = Ground;
            FindLayers();
            if (isOther)
                height = mainLayer;
            else if (!isAll && land == null && LayerOf(height) is double near && !double.IsNaN(near))
                // the floors of two rooms beside each other are often a few centimeters apart
                height = near;
            else if (isAll && view.Eye == 0 && view.Scale != 0)
            {
                // what was in the middle stays there
                view.Height = Ground;
                view.Center = view.ToLevel(view.ToScreen(view.Center.X, before, view.Center.Y));
            }
            if (isOther)
            {
                Replace(ref picture, null);
                Replace(ref backdrop, null);
            }
            Redraw();
        }

        // the picked room is always there
        private void FindPresent()
        {
            GameUpgrades shown = (room != null ? Surroundings.UpgradeOf(room) : null)?.Adjust(upgrades) ?? upgrades;
            present = items.Where(i => i.IsThereAt(moment) && (i.Upgrade?.Allows(shown) != false || i.Room == room) && (showsPlants || !i.IsPlant || i.IsNew)).ToList();
            FindSolid();
            wide.Clear();
            vast.Clear();
            foreach (MapItem item in present.Where(i => i.IsWide))
            {
                Rect3D box = item.Bounds;
                if (Math.Max(box.SizeX, box.SizeZ) > 100)
                {
                    vast.Add(item);
                    continue;
                }
                for (int x = CellOf(box.X); x <= CellOf(box.X + box.SizeX); x++)
                    for (int z = CellOf(box.Z); z <= CellOf(box.Z + box.SizeZ); z++)
                    {
                        if (!wide.TryGetValue((x, z), out List<MapItem> there))
                            wide.Add((x, z), there = new List<MapItem>());
                        there.Add(item);
                    }
            }
        }

        private static int CellOf(double way) => (int)Math.Floor(way / 16);

        // cleanup mods hide things by lowering them far under their room
        private static IEnumerable<MapItem> WithoutSunk(IEnumerable<MapItem> ofRoom)
        {
            double middle = ofRoom.Select(i => i.Floor).OrderBy(f => f).ElementAt(ofRoom.Count() / 2);
            return ofRoom.Where(i => i.Top > middle - 200);
        }

        // these get a star
        public void MarkUnsaved(IEnumerable<Guid> pieces)
        {
            unsaved = new HashSet<Guid>(pieces);
            InvalidateVisual();
        }

        public IEnumerable<MapItem> InRoom => items.Where(i => i.Room == room);

        public MapItem Find(Guid id) => items.FirstOrDefault(i => i.Id == id);

        // the piece in the form, where the form says it is. One of the game's things is only marked while it is hidden
        public void ShowCurrent(MapItem item, bool isGames = false, PieceTransform from = null)
        {
            // the map can be read again while the same thing is still on the move
            if (!IsCurrent(item))
                CancelMove();
            current = item;
            isThing = isGames;
            cameFrom = from;
            MoveBy(movedBy, spunBy);
        }

        // cleanup mods hide things by lowering them far under the room
        private static List<MapItem> WithoutLowered(List<MapItem> own)
        {
            double middle = own.Select(i => i.Place.OffsetY).OrderBy(y => y).ElementAtOrDefault(own.Count / 2);
            return own.Where(i => i.Place.OffsetY > middle - 100).ToList();
        }

        // the dashed line isn't along X and Z
        public bool IsOutside(double x, double y, double z) => roomArea != null && (!roomArea.Contains(x, z) || y < limits.Y - 1 || y > limits.Y + limits.SizeY + 1);

        // goes to the layer of a piece. Without a floor the map stays where it is as long as the piece fits on it
        public void ShowLayerOf(double x, double y, double z)
        {
            double under = FloorOf(x, y, z, current);
            if (isAll || land?.Holds(y) == true || Math.Abs(y - height) <= 0.5 || double.IsNaN(under) && Math.Abs(y - height) <= FarDown)
                return;
            double shown = double.IsNaN(under) ? y : under, layer = LayerOf(shown);
            // the ground goes up and down without being a layer
            if (double.IsNaN(layer) && under == GroundAt(x, z) && Math.Abs(y - height) <= FarDown)
                return;
            LandStep step = double.IsNaN(layer) ? Level?.Land.FirstOrDefault(l => l.Holds(y)) : null;
            ShowLayer(step?.From ?? (double.IsNaN(layer) ? shown : layer), false, step);
        }

        private void ShowLayer(double y, bool all, LandStep step = null)
        {
            if (y == height && all == isAll && step == land)
                return;
            height = y;
            isAll = all;
            land = step;
            Redraw();
        }

        private double LayerOf(double y) => layers.Where(l => Math.Abs(l - y) <= LayerReach).OrderBy(l => Math.Abs(l - y)).DefaultIfEmpty(double.NaN).First();

        private List<double> allLayers;
        private List<double> AllLayers => allLayers ?? (allLayers = Layers(true));

        private void FindLayers()
        {
            allLayers = null;
            layers = Layers(false);
            mainLayer = roomLayer = MainLayer(false);
            if (!isLevel && !listsAllFloors)
                return;
            layers = Layers(true);
            mainLayer = MainLayer(isLevel);
        }

        // the floors from the lowest to the highest. Smaller ones close to a bigger one belong to its layer
        private List<double> Layers(bool ofLevel)
        {
            List<double> found = new List<double>();
            if (limits.IsEmpty && !ofLevel)
                return found;
            // far below there are only things a cleanup mod has lowered
            double lowest = items.Select(i => i.Floor).OrderBy(f => f).ElementAtOrDefault(items.Count / 2) - 200;
            foreach (var floor in items.Where(i => i.IsFlat && (ofLevel ? i.Top > lowest : IsInLimits(i))).GroupBy(i => Math.Round(i.Top, 1))
                .Select(g => new { Height = g.OrderByDescending(SizeOf).First().Top, Size = g.Sum(SizeOf) }).Where(f => f.Size >= 6).OrderByDescending(f => f.Size))
            {
                if (found.All(f => Math.Abs(f - floor.Height) > LayerReach))
                    found.Add(floor.Height);
            }
            if (found.Count == 0 && !ofLevel)
            {
                // no floor of its own, like the garden: where most things stand
                List<double> stands = items.Where(i => i.Room == room && !i.IsHuge && !i.IsTree && i.Bounds.IntersectsWith(limits)).Select(i => i.Floor).OrderBy(f => f).ToList();
                found.Add(stands.Count != 0 ? stands[stands.Count / 2] : limits.Y);
            }
            return found.OrderBy(f => f).ToList();
        }

        private static double SizeOf(MapItem item) => item.Bounds.SizeX * item.Bounds.SizeZ;

        // the one most things stand on
        private double MainLayer(bool ofLevel)
        {
            if (layers.Count == 0)
                return 0;
            return items.Where(i => !i.IsFlat && !i.IsHuge && !i.IsTree && (ofLevel || i.Room == room && i.Bounds.IntersectsWith(limits)))
                .Select(i => LayerOf(i.Floor)).Where(l => !double.IsNaN(l)).GroupBy(l => l)
                .OrderByDescending(g => g.Count()).Select(g => g.Key).DefaultIfEmpty(layers[0]).First();
        }

        private bool IsInLimits(MapItem item)
        {
            Rect3D shared = item.Bounds;
            shared.Intersect(limits);
            return !shared.IsEmpty && item.Top < limits.Y + limits.SizeY - 1;
        }

        // the floor a click on the shown layer means, not one of a hidden layer
        public double ShownFloorAt(double x, double z)
        {
            double floor = FloorAt(x, Cut - 0.5, z);
            return IsShownFloor(x, z, floor) ? floor : double.NaN;
        }

        private bool IsShownFloor(double x, double z, double floor) => !double.IsNaN(floor) && (isAll || land != null || floor >= height - (floor == GroundAt(x, z) ? GroundReach : LayerReach));

        // where a new piece starts
        public double StartHeight(double x, double z)
        {
            double layer = isAll ? roomLayer : height, floor = FloorAt(x, land?.To ?? layer + 0.5, z);
            return land != null && !double.IsNaN(floor) || floor >= layer - LayerReach ? floor : layer;
        }

        // how far a piece is from the floor it belongs to
        public double OverFloor(double x, double y, double z)
        {
            double under = NearestTo(y, ClickedTopUnder(current), FloorOf(x, y, z, current));
            return y - (!double.IsNaN(under) ? under : isAll || land != null ? y : height);
        }

        // where one of the game's things goes. On the floor when nothing is known about where it stood, at its old height when there is no floor
        public double HeightFor(MapItem item, double floor)
        {
            double y = item.Place.OffsetY, over = y - NearestTo(y, ClickedTopUnder(item), FloorOf(item.Place.OffsetX, y, item.Place.OffsetZ, item));
            return double.IsNaN(floor) ? y : over <= FarDown ? floor + over : floor;
        }

        private static double NearestTo(double y, double top, double floor) => double.IsNaN(floor) || Math.Abs(y - top) < Math.Abs(y - floor) ? top : floor;

        // a click only knows tables with perspective
        private double ClickedTopUnder(MapItem item) => UsesTables && view.Eye != 0 && item != null ? TopUnder(item) : double.NaN;

        // the highest floor at a spot that the eye can look down on
        private double SeenFloorAt(double x, double z)
        {
            double floor = FloorAt(x, (view.Eye != 0 ? Math.Min(Cut, view.EyeSpot.Y) : Cut) - 0.5, z);
            return floor >= Lowest ? floor : double.NaN;
        }

        private void FindStand()
        {
            Point3D at = PlaceOf(current);
            standsOn = SticksToFloor ? StandsOn(at.X, at.Y, at.Z, current) : double.NaN;
            double seen = SticksToFloor ? SeenFloorAt(at.X, at.Z) : double.NaN;
            // one that was sunk into its floor stays that deep
            isFloorSeen = Math.Abs(seen - standsOn) <= 0.3 || seen > at.Y && seen <= at.Y + 2;
            if (isFloorSeen)
                standsOn = seen;
            // the game lays rugs around the feet of its chairs
            if (standsOn > at.Y && standsOn <= at.Y + 0.1 && !added.Contains(current.Id))
                standsOn = at.Y;
        }

        // a floor that is out of sight is only followed up or down a step, or it would be mixed up with another one
        private double DragHeight(double x, double z)
        {
            double y = current.Place.OffsetY, from = standsOn, to = double.IsNaN(from) ? from : isFloorSeen ? SeenFloorAt(x, z) : FloorAt(x, from, z);
            if (double.IsNaN(from))
                return y;
            if (isFloorSeen)
                return double.IsNaN(to) ? y + movedBy.Y - lifted : y + to - from;
            if (Math.Abs(to - from) <= 0.5)
                return y + to - from;
            // outside there are no floors to mix up
            double outside = y - from <= FarDown && from == GroundAt(current.Place.OffsetX, current.Place.OffsetZ) ? FloorAt(x, GroundAt(x, z), z) : double.NaN;
            return double.IsNaN(outside) ? y : y + outside - from;
        }

        // the floor under the picked thing, or the ground that it goes down into
        public double FloorOfCurrent(double x, double y, double z) => StandsOn(x, y, z, current);

        // rocks and trees go down into the ground, and the wells 7 m
        private double StandsOn(double x, double y, double z, MapItem item)
        {
            double ground = GroundAt(x, z), built = BuiltFloorAt(x, y, z);
            bool isSunk = ground <= y + 2 ? !(y - built <= FarDown) : ground < item?.Top && !(Math.Abs(item.Floor - built) <= 0.5) && !(Math.Abs(y - built) <= 0.5);
            return ground > y + 0.5 && isSunk ? ground : FloorAt(x, y, z);
        }

        // how deep the game has the picked thing in the ground, 0 for one of the modder's own
        private double SunkDepth()
        {
            MapItem first = isThing ? current : cameFrom != null ? current.At(cameFrom.ToMatrix()) : null;
            if (first == null)
                return 0;
            Point3D at = PlaceOf(first);
            double floor = StandsOn(at.X, at.Y, at.Z, first), depth = floor - first.Floor;
            return depth > 0.3 && floor == GroundAt(at.X, at.Z) ? depth : 0;
        }

        // over a hole or past the edge of the floor the height of the layer counts, not something far below
        private double FloorOf(double x, double y, double z, MapItem item)
        {
            double floor = StandsOn(x, y, z, item), layer = LayerOf(y);
            bool isOnLayer = Math.Abs(y - layer) < 0.05 && y - floor > 0.5;
            return double.IsNaN(layer) || y - floor <= FarDown && !isOnLayer ? floor : layer;
        }

        private double GroundAt(double x, double z) => showsGround && ground != null ? ground.HeightAt(x, z) : double.NaN;

        // the floor or the ground under a spot without the piece in the form, NaN where the files have none
        public double FloorAt(double x, double y, double z)
        {
            double floor = BuiltFloorAt(x, y, z), outside = GroundAt(x, z);
            return outside <= y + 0.5 && !(outside <= floor) ? outside : floor;
        }

        private double BuiltFloorAt(double x, double y, double z)
        {
            List<MapItem> under = WideNear(x, z).Where(i => i.Floor <= y + 0.5 && i.IsOver(x, z) && !IsCurrent(i) && !IsTwin(i)).ToList();
            double floor = HighestAt(under.Where(i => i.IsFlat), x, y + 0.5, z);
            if (y - floor <= FarDown)
                return floor;
            // stairs, and floors that are one model with the walls
            double other = HighestAt(under.Where(i => !i.IsFlat), x, y + 0.5, z);
            return floor >= other || double.IsNaN(other) ? floor : other;
        }

        private static double HighestAt(IEnumerable<MapItem> under, double x, double limit, double z)
        {
            double highest = double.NaN;
            foreach (MapItem item in under)
            {
                double top = item.HeightAt(x, z, limit);
                if (!(top <= highest) && !double.IsNaN(top))
                    highest = top;
            }
            return highest;
        }

        #endregion

        #region -- Drawing --

        protected override void OnRender(DrawingContext context)
        {
            helpBox = closeSpot = Rect.Empty;
            bool isEmpty = room == null ? items.Count == 0 : limits.IsEmpty && current == null && !isLevel;
            context.DrawRectangle(isEmpty ? Back : GroundFill, null, new Rect(RenderSize));
            if (ActualWidth < 10 || ActualHeight < 10)
                return;
            if (isEmpty)
            {
                FormattedText hint = Text(room == null ? "Pick a room in the list" : "Nothing to show in this room");
                context.DrawText(hint, new Point((ActualWidth - hint.Width) / 2, (ActualHeight - hint.Height) / 2));
                return;
            }
            if (!isFitted)
                Fit();

            // until the new picture is ready the last one moves along
            foreach (MapPicture drawn in new[] { view.Eye == 0 ? backdrop : null, picture }.Where(p => p != null))
            {
                context.PushTransform(new MatrixTransform(From(drawn)));
                context.DrawImage(drawn.Image, new Rect(0, 0, drawn.Width / drawn.Pixels, drawn.Height / drawn.Pixels));
                context.Pop();
            }
            MapView shown = Shown;
            if (showsRoomFrame)
                DrawRoomFrame(context, shown);
            if (unsaved.Count != 0)
            {
                // looking through all things for every picture would be felt while something is unsaved
                if (starredOf.Item1 != items || starredOf.Item2 != unsaved)
                {
                    starred = items.Where(i => unsaved.Contains(i.Id)).ToList();
                    starredOf = (items, unsaved);
                }
                FormattedText star = Label("*", 26, UnsavedFill), shadow = Label("*", 26, Back);
                foreach (MapItem item in starred)
                {
                    if (!(shown.DepthOf(item.Place.OffsetX, item.Top, item.Place.OffsetZ) > shown.Front))
                        continue;
                    // the star sits high in its line
                    Point at = shown.ToScreen(item.Bounds.X + item.Bounds.SizeX / 2, item.Top, item.Bounds.Z + item.Bounds.SizeZ / 2) - new Vector(star.Width / 2, star.Height * 0.4);
                    context.DrawText(shadow, at + new Vector(1, 1));
                    context.DrawText(star, at);
                }
            }
            else if (starred != null)
            {
                starred = null;
                starredOf = (null, null);
            }
            if (current != null)
            {
                Matrix3D place = (dragged ?? current).Place;
                Point at = shown.ToScreen(place.OffsetX, place.OffsetY, place.OffsetZ);
                if (ShowsHandles)
                    DrawHandles(context, shown);
                else if (shown.DepthOf(place.OffsetX, place.OffsetY, place.OffsetZ) > shown.Front)
                    DrawCross(context, at);
            }
            if (marked != null)
                DrawMarked(context, shown);
            if (isTurning && isMoving && isPivoting)
                DrawCross(context, turnSpot);
            TellFloors();
            bool isDragging = isGrabbed && isMoving && showsDragHelp;
            bool hasHelp = showsKeyHelp && !isDragging && DrawKeyHelp(context);
            DrawRuler(context, !hasHelp);
            if (isDragging)
                DrawDragHelp(context);
            if (said != null)
            {
                FormattedText text = Text(said, 14);
                text.MaxTextWidth = Math.Max(100, Math.Min(460, ActualWidth - 60));
                Rect box = new Rect((ActualWidth - text.Width) / 2 - 12, 12 + topInset, text.Width + 24, text.Height + 16);
                context.DrawRoundedRectangle(Back, new Pen(UnsavedFill, 1), box, 4, 4);
                context.DrawText(text, new Point(box.X + 12, box.Y + 8));
            }
        }

        private const string DragKeys = "Drag\nShift + drag\nShift + mouse wheel\nCtrl + mouse wheel\nCtrl + Shift + mouse wheel\nF\nW A S D\nQ, E\nEscape";
        private const string DragWords = "Move it\nUp and down\nUp and down in steps of 5 cm\nTurn it by 5 degrees\nTurn it by 1 degree\nPut it on the floor, again for the next one down\nTake it along while you fly\nGo lower or higher with it\nPut it back where it was";

        private void DrawDragHelp(DrawingContext context)
        {
            FormattedText keys = Text(hasUnrealControls ? HandleKeys : DragKeys, 13, CurrentLine.Brush), words = Text(hasUnrealControls ? HandleWords : DragWords, 13), end = Text("Show, up on the map, turns this box off", 11);
            Size size = new Size(Math.Max(keys.Width + 18 + words.Width, end.Width) + 24, words.Height + end.Height + 22);
            Rect Box(bool isLow) => new Rect(new Point(Math.Round((ActualWidth - size.Width) / 2), isLow ? Math.Round(ActualHeight - size.Height - 34) : 12 + topInset), size);
            // never over the dragged thing
            Rect near = Box(isHelpLow);
            near.Inflate(70, 70);
            if (near.Contains(Mouse.GetPosition(this)))
                isHelpLow = !isHelpLow;
            Rect box = Box(isHelpLow);
            context.DrawRoundedRectangle(Back, new Pen(CurrentLine.Brush, 1), box, 4, 4);
            context.DrawText(keys, new Point(box.X + 12, box.Y + 8));
            context.DrawText(words, new Point(box.X + 30 + keys.Width, box.Y + 8));
            context.DrawText(end, new Point(box.X + 12, box.Bottom - end.Height - 8));
        }

        private const string HelpKeys = "W A S D\nQ, E\nRight drag\nLeft drag\nMouse wheel\nClick\nDrag it\nCtrl + drag it\nShift + drag it\nCtrl + mouse wheel\nF\nShift + F\nHome, End\nCtrl + 1 to 9, then 1 to 9\nEscape";
        private const string HelpWords = "Fly, faster with Shift\nGo down or up\nTurn the map, or look around while you fly\nSlide the map\nCloser or farther away\nPick a thing\nMove it\nMove it, floors and walls too\nUp and down\nTurn it\nPut it on the floor\nBring it to you\nUp or down a floor\nSave this view, come back to it\nLet go of it";
        private Rect helpBox = Rect.Empty, closeSpot = Rect.Empty;
        private FormattedText[] helpTexts;
        private object helpTextsOf;

        // false when the map is too small for it
        private bool DrawKeyHelp(DrawingContext context)
        {
            if (!(hasUnrealControls, Pixels).Equals(helpTextsOf))
            {
                helpTextsOf = (hasUnrealControls, Pixels);
                helpTexts = new[]
                {
                    Text(hasUnrealControls ? "Unreal controls" : "Controls", 15), Text("\u00D7", 20), Text(hasUnrealControls ? UnrealHelpKeys : HelpKeys, 14, UnsavedFill), Text(hasUnrealControls ? UnrealHelpWords : HelpWords, 14),
                    Text("Close it with the \u00D7, Show up on the map brings it back", 11)
                };
                helpTexts[0].SetFontWeight(FontWeights.Bold);
            }
            FormattedText title = helpTexts[0], close = helpTexts[1], keys = helpTexts[2], words = helpTexts[3], end = helpTexts[4];
            Size size = new Size(Math.Round(Math.Max(keys.Width + 18 + words.Width, end.Width) + 28), Math.Round(title.Height + words.Height + end.Height + 34));
            Rect box = new Rect(new Point(Math.Round(ActualWidth - size.Width - 12), 12 + topInset), size);
            if (box.X < 8 || box.Bottom > ActualHeight - 8)
                return false;
            helpBox = box;
            closeSpot = new Rect(box.Right - 32, box.Top + 4, 28, 28);
            DrawKept(context, keptHelp, (box, Pixels), c =>
            {
                c.DrawRoundedRectangle(Back, new Pen(UnsavedFill, 1.5), box, 4, 4);
                c.DrawText(title, new Point(box.X + 14, box.Y + 9));
                c.DrawText(close, new Point(closeSpot.X + (closeSpot.Width - close.Width) / 2, closeSpot.Y + (closeSpot.Height - close.Height) / 2));
                c.DrawText(keys, new Point(box.X + 14, box.Y + 16 + title.Height));
                c.DrawText(words, new Point(box.X + 32 + keys.Width, box.Y + 16 + title.Height));
                c.DrawText(end, new Point(box.X + 14, box.Bottom - end.Height - 9));
            });
            return true;
        }

        private static void DrawCross(DrawingContext context, Point at)
        {
            context.DrawLine(CurrentLine, new Point(at.X - 8, at.Y), new Point(at.X + 8, at.Y));
            context.DrawLine(CurrentLine, new Point(at.X, at.Y - 8), new Point(at.X, at.Y + 8));
        }

        // a few words at the top of the map for a while
        public void Say(string text)
        {
            said = text;
            sayEnd.Stop();
            sayEnd.IsEnabled = text != null;
            InvalidateVisual();
        }

        private double Pixels => VisualTreeHelper.GetDpi(this).PixelsPerDip;

        private static MapView WithoutEye(MapView of)
        {
            of.Eye = 0;
            return of;
        }

        // with perspective there is no way to bend the last picture to a new view, so it stays as it is until the next one
        private bool IsShownAsDrawn(MapPicture drawn) => drawn != null && view.Eye != 0 && drawn.View.Eye != 0 && drawn.View.Size == view.Size;

        // the view that is on the screen
        private MapView Shown => IsShownAsDrawn(picture) ? picture.View : view;

        private double Ground => isAll ? mainLayer : height;

        private Matrix From(MapPicture drawn)
        {
            if (IsShownAsDrawn(drawn))
                return Matrix.Identity;
            if (view.Eye != 0 || drawn.View.Eye != 0 || !IsTurnedLike(drawn) && (view.Tilt != 0 || drawn.View.Tilt != 0))
            {
                // turning a tilted picture would stretch everything that stands up, so it only moves
                double scale = view.Scale / drawn.View.Scale;
                Vector to = WithoutEye(view).ToScreen(drawn.View.Center) - new Point(drawn.View.Size.Width / 2 * scale, drawn.View.Size.Height / 2 * scale);
                return new Matrix(scale, 0, 0, scale, to.X, to.Y);
            }
            Point start = view.ToScreen(drawn.View.ToLevel(new Point(0, 0)));
            Vector right = view.ToScreen(drawn.View.ToLevel(new Point(1, 0))) - start, down = view.ToScreen(drawn.View.ToLevel(new Point(0, 1))) - start;
            return new Matrix(right.X, right.Y, down.X, down.Y, start.X, start.Y);
        }

        // where a spot of the window is in a picture
        private Point In(MapPicture drawn, Point at)
        {
            Matrix from = From(drawn);
            from.Invert();
            return from.Transform(at);
        }

        private bool IsTurnedLike(MapPicture drawn) => drawn.View.Angle == view.Angle && drawn.View.Tilt == view.Tilt && drawn.View.Eye == view.Eye;

        // shows the map as it is now, and draws a new picture of the models for it
        private void Redraw(bool isOnlyView = false)
        {
            if (!isStale)
                askedAt = clock.Elapsed.TotalMilliseconds;
            isStale = true;
            isViewMoving = isOnlyView;
            isBackdropOld |= !isOnlyView;
            SetEye();
            InvalidateVisual();
            DrawSoon();
        }

        // more of them are ready
        private void ShowTextures()
        {
            bool wasMoving = isViewMoving;
            Redraw(true);
            isViewMoving = wasMoving;
            hasNewTextures = true;
        }

        private void DrawSoon()
        {
            // anything lower waits until the mouse and the keys have a break
            if (!isDrawing && !isFrameTaken)
                Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(DrawPicture));
        }

        private void TakeFrame()
        {
            if (!isFrameTaken)
                CompositionTarget.Rendering += WaitForFrame;
            isFrameTaken = true;
        }

        private void WaitForFrame(object sender, EventArgs e)
        {
            // comes more than once for some
            TimeSpan now = ((RenderingEventArgs)e).RenderingTime;
            if (now == frame)
                return;
            frame = now;
            isFrameTaken = false;
            CompositionTarget.Rendering -= WaitForFrame;
            if (isStale)
                DrawSoon();
        }

        private void SetEye()
        {
            if (ActualHeight < 10)
                return;
            double eye = isPerspective && usesCard ? ActualHeight / 2 / Math.Tan(fieldOfView * Math.PI / 360) : 0;
            if (view.Eye != 0 && eye != 0)
                view.Scale *= eye / view.Eye;
            else if (view.Eye != 0)
            {
                // what was in the middle stays there
                double middle = view.Height;
                view.Eye = 0;
                view.Scale = Math.Max(MinScale, Math.Min(MaxScale, view.Scale));
                view.Height = Ground;
                view.Center = view.ToLevel(view.ToScreen(view.Center.X, middle, view.Center.Y));
            }
            else
                view.Height = Ground;
            view.Eye = eye;
        }

        private async void DrawPicture()
        {
            if (!IsLoaded || isDrawing || isFrameTaken || !isStale || items.Count == 0 || view.Scale == 0 || ActualWidth < 10 || ActualHeight < 10)
                return;
            isDrawing = true;
            try
            {
                // the processor draws coarse while the map moves, fine once it stands still
                int samples = 1;
                bool wasLost = false;
                do
                {
                    samples = isStale && !usesCard ? 1 : 2;
                    // the fine picture after a movement isn't part of it
                    DrawTime time = new DrawTime { IsMoving = (isViewMoving || isGrabbed && dragged != null) && isStale, GoesOn = isStale && askedAt - doneAt < 35 };
                    isStale = false;
                    List<MapItem> of = items;
                    Stopwatch watch = Stopwatch.StartNew();
                    Func<MapPicture> draw = Prepare(view, samples == 1 && isViewMoving ? PixelsFor(view.Size, Pixels) : Pixels, samples, () => samples > 1 && isStale);
                    MapPicture drawn = await Task.Run(() =>
                    {
                        Stopwatch work = Stopwatch.StartNew();
                        MapPicture done = draw();
                        time.Prepare = work.Elapsed.TotalMilliseconds;
                        return done;
                    });
                    double drawnIn = watch.Elapsed.TotalMilliseconds;
                    if (items == of)
                        drawn.ShowIn(pictureFrame);
                    if (items == of && drawn.Image != null)
                    {
                        Replace(ref picture, drawn);
                        Count(time, drawn, drawnIn, watch.Elapsed.TotalMilliseconds);
                        InvalidateVisual();
                        if (drawn.Page != null)
                            TakeFrame();
                    }
                    else if (drawn.Page != null)
                    {
                        if (items == of)
                        {
                            // once more with a new one, then the processor has to do
                            LoseCard(wasLost);
                            wasLost = isStale = true;
                        }
                        drawn.Page.Free();
                    }
                    if (hasNewTextures && card?.SkinsLeft == 0)
                    {
                        hasNewTextures = false;
                        isBackdropOld = true;
                    }
                    if (view.Eye == 0 && (isStale ? picture != null && IsTurnedLike(picture) && !IsInBackdrop(0) : samples > 1 && (isBackdropOld || !IsBackdropGood())))
                        await DrawBackdrop();
                }
                while (IsLoaded && !isFrameTaken && (isStale || samples == 1));
            }
            catch (Exception e)
            {
                App.Logger.LogError("Scenery Editor: the map can't be drawn: {0}", e);
                Say("The map can't be drawn right now, the log tells why.");
            }
            isDrawing = false;
            FreeCard();
            if (isStale)
            {
                if (!isFrameTaken)
                    Redraw();
            }
            // what is under the mouse wasn't looked up while the card was busy
            else if (IsMouseOver && !IsMouseCaptured)
                LookUnder(Mouse.GetPosition(this));
        }

        // what is left of the whole time is waiting. The card can start before everything is prepared
        private void Count(DrawTime time, MapPicture drawn, double drawnIn, double total)
        {
            time.By = drawn.Page == null ? "CPU" : drawn.Image is D3DImage ? "GPU" : "GPU copy";
            time.Total = total;
            if (drawn.Page != null)
            {
                time.Prepare -= drawn.Page.Waiting + drawn.Page.Copying;
                time.Card = drawn.Page.Drawing;
                time.WaitForCard = Math.Max(0, drawn.Page.Waiting - time.Card);
                time.WaitForWindow = drawn.Page.Locking;
                time.Show = total - drawnIn - drawn.Page.Locking + drawn.Page.Copying;
                time.Things = drawn.Page.Things;
                time.Triangles = drawn.Page.Triangles;
                time.Cull = drawn.Culling;
                time.Look = drawn.Page.Looking;
                time.Batch = drawn.Page.Batching;
                time.Place = drawn.Page.Placing;
                time.Calls = drawn.Page.Calling;
            }
            time.Wait = Math.Max(0, total - time.Prepare - time.Card - time.Show);
            doneAt = clock.Elapsed.TotalMilliseconds;
            speed.Add(time);
        }

        // for the log
        private string About()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}{1} x {2} pixels, {3}{4}{5}{6}{7}", card != null ? card.Name + ", " : "", picture?.Width, picture?.Height, isAll ? "all floors" : "one floor", view.Eye != 0 ? ", perspective" : "", showsGround && ground != null ? ", ground" : "",
                view.Eye != 0 ? string.Format(CultureInfo.InvariantCulture, ", eye at {0:0}, {1:0}, {2:0}", view.EyeSpot.X, view.EyeSpot.Y, view.EyeSpot.Z) : "",
                sharpestTexture != 0 && card != null ? string.Format(CultureInfo.InvariantCulture, ", textures up to {0}, {1} MB, {2} left", sharpestTexture == int.MaxValue ? "full size" : sharpestTexture.ToString(), card.SkinMegabytes, card.SkinsLeft) : "");
        }

        private async Task DrawBackdrop()
        {
            bool isMoving = isStale;
            isBackdropOld = false;
            List<MapItem> of = items;
            MapView wide = view;
            wide.Size = new Size(view.Size.Width * 3, view.Size.Height * 3);
            MapPicture drawn = await Task.Run(Prepare(wide, PixelsFor(wide.Size, Pixels / 3), 1, () => !isMoving && isStale, true));
            if (items == of)
                drawn.ShowIn(backdropFrame);
            if (items != of || drawn.Image == null)
            {
                drawn.Page?.Free();
                isBackdropOld = true;
                return;
            }
            Replace(ref backdrop, drawn);
            InvalidateVisual();
        }

        private static void Replace(ref MapPicture shown, MapPicture by)
        {
            shown?.Page?.Free();
            shown = by;
        }

        // so many that the processor keeps up with the mouse on a 4K screen too
        private static double PixelsFor(Size size, double most) => Math.Min(most, Math.Sqrt(1.5e6 / (size.Width * size.Height)));

        private bool IsBackdropGood()
        {
            return IsInBackdrop(0.3) && view.Scale < backdrop.View.Scale * 2;
        }

        // with a part of the window's size around it
        private bool IsInBackdrop(double around)
        {
            if (backdrop == null || !IsTurnedLike(backdrop))
                return false;
            Rect area = new Rect(backdrop.View.Size), seen = new Rect(view.Size);
            seen.Inflate(seen.Width * around, seen.Height * around);
            return new[] { seen.TopLeft, seen.TopRight, seen.BottomLeft, seen.BottomRight }.All(p => area.Contains(In(backdrop, p)));
        }

        private double Lowest => isAll || land != null ? double.MinValue : height - LayerReach;

        // where it is dragged to, null when it isn't there at the shown moment
        private MapItem Picked => isThing && (dragged ?? current)?.IsThereAt(moment) == false ? null : dragged ?? current;

        // what Visible needs of a thing. Those of all present things lie side by side, so going through thousands of them for every picture is quick
        private struct Box
        {
            public double MidX, MidY, MidZ, HalfX, HalfY, HalfZ, Wide, Floor, Top;
            public bool IsGround;

            public Box(MapItem item)
            {
                Rect3D box = item.Bounds;
                HalfX = box.SizeX / 2;
                HalfY = box.SizeY / 2;
                HalfZ = box.SizeZ / 2;
                MidX = box.X + HalfX;
                MidY = box.Y + HalfY;
                MidZ = box.Z + HalfZ;
                Wide = Math.Max(box.SizeX, box.SizeZ);
                Floor = item.Floor;
                Top = item.Top;
                IsGround = item.IsGround;
            }
        }

        private Box[] Boxes()
        {
            if (boxesOf != present)
            {
                Box[] made = new Box[present.Count];
                for (int i = 0; i < made.Length; i++)
                    made[i] = new Box(present[i]);
                boxes = made;
                boxesOf = present;
            }
            return boxes;
        }

        // room is how many it will be about
        private static List<MapItem> Visible(MapView of, double pixels, double cut, double lowest, List<MapItem> present, Box[] boxes, MapItem current, MapItem picked, MapItem whole, IReadOnlyList<MapItem> ground = null, int room = 0)
        {
            // how far a meter of X, Y and Z goes over the window
            MapView flat = WithoutEye(of);
            Point middle = flat.ToScreen(of.Center.X, of.Height, of.Center.Y);
            Vector x = flat.ToScreen(of.Center.X + 1, of.Height, of.Center.Y) - middle, y = flat.ToScreen(of.Center.X, of.Height + 1, of.Center.Y) - middle, z = flat.ToScreen(of.Center.X, of.Height, of.Center.Y + 1) - middle;
            // and how much nearer to the eye it is
            double nearX = 1 - of.DepthOf(of.Center.X + 1, of.Height, of.Center.Y), nearY = 1 - of.DepthOf(of.Center.X, of.Height + 1, of.Center.Y), nearZ = 1 - of.DepthOf(of.Center.X, of.Height, of.Center.Y + 1);
            double halfWidth = of.Size.Width / 2, halfHeight = of.Size.Height / 2, front = of.Front, scale = of.Scale;
            double centerX = of.Center.X, centerY = of.Height, centerZ = of.Center.Y;
            double xX = x.X, xY = x.Y, yX = y.X, yY = y.Y, zX = z.X, zY = z.Y;
            double wideX = Math.Abs(xX), wideY = Math.Abs(yX), wideZ = Math.Abs(zX), highX = Math.Abs(xY), highY = Math.Abs(yY), highZ = Math.Abs(zY), deepX = Math.Abs(nearX), deepY = Math.Abs(nearY), deepZ = Math.Abs(nearZ);
            bool IsInWindow(ref Box box)
            {
                double atX = box.MidX - centerX, atY = box.MidY - centerY, atZ = box.MidZ - centerZ;
                double depth = 1 - (nearX * atX + nearY * atY + nearZ * atZ), deep = deepX * box.HalfX + deepY * box.HalfY + deepZ * box.HalfZ;
                double far = depth + deep;
                if (!(far > front))
                    return false;
                double acrossX = xX * atX + yX * atY + zX * atZ, acrossY = xY * atX + yY * atY + zY * atZ;
                double wide = wideX * box.HalfX + wideY * box.HalfY + wideZ * box.HalfZ, high = highX * box.HalfX + highY * box.HalfY + highZ * box.HalfZ;
                return Math.Abs(acrossX) - wide <= halfWidth * far && Math.Abs(acrossY) - high <= halfHeight * far && box.Wide * scale * pixels > Math.Max(front, depth - deep);
            }
            // thousands of things for every picture, so no queries here
            List<MapItem> visible = new List<MapItem>(Math.Min(present.Count + (ground?.Count ?? 0) + 1, Math.Max(room, 16)));
            void Look(MapItem item)
            {
                Box box = new Box(item);
                if ((item == whole || box.Floor < cut && (box.Top > lowest || box.IsGround)) && IsInWindow(ref box))
                    visible.Add(item);
            }
            if (ground != null)
            {
                for (int i = 0; i < ground.Count; i++)
                    Look(ground[i]);
            }
            for (int i = 0; i < boxes.Length; i++)
            {
                ref Box box = ref boxes[i];
                if (!(box.Floor < cut && (box.Top > lowest || box.IsGround)) && (whole == null || present[i] != whole) || !IsInWindow(ref box))
                    continue;
                MapItem item = present[i];
                if (current == null || item != current && (item.Id == Guid.Empty || item.Id != current.Id))
                    visible.Add(item);
            }
            if (picked != null)
                Look(picked);
            return visible;
        }

        private Func<MapPicture> Prepare(MapView of, double pixels, int samples, Func<bool> isOld, bool isBackdrop = false)
        {
            double cut = Cut, lowest = Lowest, floor = isAll ? mainLayer : height;
            List<MapItem> there = present;
            Box[] thereBoxes = Boxes();
            HashSet<Guid> pieces = added;
            IReadOnlyList<MapItem> outside = showsGround && ground != null ? of.Eye != 0 || land != null ? ground.Items : ground.NearItems : new MapItem[0];
            MapItem hidden = isCopying && dragged != null ? null : current, picked = Picked, whole = IsPickedWhole ? picked : null;
            RoomArea around = roomArea;
            int groundSide = 0;
            if (isGroundOpen && of.Eye != 0)
            {
                Point3D eye = of.EyeSpot;
                double over = GroundAt(eye.X, eye.Z);
                groundSide = eye.Y < (double.IsNaN(over) ? floor : over) ? 2 : 1;
            }
            bool isDimming = isDimmed && !IsRoomFollowed, isOldTexture = isTextureOld;
            isTextureOld = false;
            int sharpest = Level != null ? sharpestTexture : 0;
            // the processor would need far too much memory so near
            MapView flat = WithoutEye(of);
            flat.Scale = Math.Min(MaxScale, flat.Scale);
            flat.Tilt = Math.Min(75, flat.Tilt);
            return () =>
            {
                long start = Stopwatch.GetTimestamp();
                int kind = isBackdrop ? 1 : 0;
                List<MapItem> visible = Visible(of, pixels, cut, lowest, there, thereBoxes, hidden, picked, whole, outside, seen[kind] + seen[kind] / 8 + 16);
                seen[kind] = visible.Count;
                MapPaint[] paints = new MapPaint[visible.Count];
                bool[] isDim = new bool[visible.Count];
                for (int i = 0; i < paints.Length; i++)
                {
                    MapItem item = visible[i];
                    paints[i] = PaintOf(item, picked, pieces);
                    isDim[i] = isDimming && !item.IsGround && !item.IsLand && around?.Touches(item.Bounds) == false;
                }
                double culling = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                MapPicture drawn = (usesCard ? OnCard(c =>
                {
                    if (isOldTexture)
                        c.DropSkins();
                    c.UseSkins(Level, sharpest);
                    c.IsBackdrop = isBackdrop;
                    return new MapPicture(of, pixels, samples, floor, cut, lowest, visible, paints, isDim, c, null, groundSide, whole);
                }) : null)
                    ?? new MapPicture(flat, pixels, samples, floor, cut, lowest, visible, paints, isDim, null, isOld, 0, whole);
                drawn.Culling = culling;
                return drawn;
            };
        }

        // null when the card can't do it
        private MapPicture OnCard(Func<MapCard, MapPicture> draw)
        {
            // a card that worked before can be gone for a moment, like after a driver update
            for (int tries = card != null ? 2 : 1; tries > 0; tries--)
            {
                try
                {
                    if (card == null)
                    {
                        card = new MapCard();
                        card.SkinsLoaded += () => Dispatcher.BeginInvoke(new Action(ShowTextures));
                    }
                    return draw(card);
                }
                catch (Exception e)
                {
                    card?.Dispose();
                    card = null;
                    if (tries > 1)
                        continue;
                    App.Logger.LogError("Scenery Editor: the graphics card can't draw the map, the processor does it now: {0}", e.Message);
                }
            }
            LoseCard(true);
            return null;
        }

        private void LoseCard(bool isForGood)
        {
            card?.Dispose();
            card = null;
            if (!isForGood)
                return;
            usesCard = false;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                CardFailed?.Invoke();
                CancelMove();
                StopWalking();
                TurnTo(view.Angle, view.Tilt);
            }));
        }

        private void FreeCard()
        {
            if (isDrawing || usesCard && IsLoaded)
                return;
            if (!IsLoaded)
            {
                Replace(ref picture, null);
                Replace(ref backdrop, null);
            }
            card?.Dispose();
            card = null;
            foreach (CardFrame frame in new[] { pictureFrame, backdropFrame })
            {
                if (picture?.Image == frame.Image || backdrop?.Image == frame.Image)
                    frame.Drop();
                else
                    frame.Clear();
            }
        }

        private static MapPaint PaintOf(MapItem item, MapItem picked, HashSet<Guid> added)
        {
            return item.IsGround ? MapPaint.Ground : item == picked ? MapPaint.Current : added.Count != 0 && added.Contains(item.Id) ? MapPaint.Added : item.IsNew ? MapPaint.New : item.IsPlant ? MapPaint.Plant : item.IsFlat ? MapPaint.Floor : item.IsWall || item.IsHuge ? MapPaint.Wall : MapPaint.Thing;
        }

        private void DrawRoomFrame(DrawingContext context, MapView shown)
        {
            if (roomArea == null)
                return;
            Point[] corners = roomArea.Corners;
            for (int i = 0; i < 4; i++)
            {
                Point from = corners[i], to = corners[(i + 1) % 4];
                double y = Ground, front = shown.Front, fromDepth = shown.DepthOf(from.X, y, from.Y), toDepth = shown.DepthOf(to.X, y, to.Y);
                if (Math.Max(fromDepth, toDepth) <= front)
                    continue;
                // what is behind the eye is cut off
                if (fromDepth < front)
                    from += (to - from) * ((front - fromDepth) / (toDepth - fromDepth));
                else if (toDepth < front)
                    to += (from - to) * ((front - toDepth) / (fromDepth - toDepth));
                DrawInWindow(context, shown.ToScreen(from.X, y, from.Y), shown.ToScreen(to.X, y, to.Y));
            }
        }

        // near the eye a line can be a million pixels long, and all its dashes take time
        private void DrawInWindow(DrawingContext context, Point from, Point to)
        {
            Vector way = to - from;
            double start = 0, end = 1;
            void Cut(double at, double by, double size)
            {
                if (by == 0)
                    start = at < 0 || at > size ? 2 : start;
                else
                {
                    start = Math.Max(start, Math.Min(-at / by, (size - at) / by));
                    end = Math.Min(end, Math.Max(-at / by, (size - at) / by));
                }
            }
            Cut(from.X, way.X, ActualWidth);
            Cut(from.Y, way.Y, ActualHeight);
            if (start < end)
                context.DrawLine(RoomLine, from + way * start, from + way * end);
        }

        private class Kept
        {
            public object Of;
            public DrawingGroup Drawing;
        }

        private void DrawKept(DrawingContext context, Kept kept, object of, Action<DrawingContext> draw)
        {
            if (!of.Equals(kept.Of))
            {
                kept.Drawing = new DrawingGroup();
                using (DrawingContext inner = kept.Drawing.Open())
                    draw(inner);
                kept.Drawing.Freeze();
                kept.Of = of;
            }
            context.DrawDrawing(kept.Drawing);
        }

        private void DrawRuler(DrawingContext context, bool withKeys)
        {
            double y = ActualHeight - 14, left = 12;
            if (showsCompass)
            {
                DrawCompass(context);
                left += CompassSize + 12;
            }
            double start = left;
            // with perspective a meter isn't the same everywhere
            if (view.Eye == 0)
            {
                double meters = new[] { 1.0, 2, 5, 10, 20, 50, 100, 200 }.First(m => m * view.Scale > 50 || m == 200);
                context.DrawLine(WallLine, new Point(start, y), new Point(start + meters * view.Scale, y));
                FormattedText length = Label(meters + " m");
                context.DrawText(length, new Point(start, y - 17));
                left += Math.Max(meters * view.Scale, length.Width) + 24;
            }
            context.PushTransform(new TranslateTransform(Math.Round(left), Math.Round(y - 10)));
            int loading = card?.SkinsLeft ?? 0;
            double wide = Math.Max(100, ActualWidth - left - 12);
            string line = (!withKeys ? "" : hasUnrealControls ? UnrealKeys : view.Eye == 0 ? "WASD: slide the map   Shift: faster   Right drag: turn" : "WASD: move   Q, E: down, up   Shift: faster   Right drag: turn, or look around while moving") + (loading != 0 ? (withKeys ? "   " : "") + "Loading textures: " + loading + " left" : "");
            DrawKept(context, keptKeys, (line, wide, Pixels), c =>
            {
                if (line == "")
                    return;
                FormattedText text = Text(line);
                text.MaxTextWidth = wide;
                text.MaxLineCount = 1;
                text.Trimming = TextTrimming.CharacterEllipsis;
                c.DrawRectangle(Shade, null, new Rect(-6, -3, text.Width + 12, text.Height + 6));
                c.DrawText(text, new Point());
            });
            context.Pop();
            if (!showsSpeed)
                return;
            context.PushTransform(new TranslateTransform(Math.Round(ActualWidth - SpeedWidth - 8), Math.Round(ActualHeight - speed.Rows.Count * SpeedRow - 12 - (line != "" && left + (hasUnrealControls ? 840 : 520) + SpeedWidth > ActualWidth ? 24 : 0))));
            DrawKept(context, keptSpeed, (speed.Rows, Pixels), DrawSpeedRows);
            context.Pop();
        }

        private const double SpeedRow = 16, SpeedColumn = 50, SpeedWidth = 80 + SpeedColumn * (DrawSpeed.Columns - 1) + 12;

        private void DrawSpeedRows(DrawingContext context)
        {
            if (speed.Rows.Count == 0)
                return;
            context.DrawRectangle(Shade, null, new Rect(0, 0, SpeedWidth, speed.Rows.Count * SpeedRow + 6));
            for (int row = 0; row < speed.Rows.Count; row++)
            {
                for (int column = 0; column < DrawSpeed.Columns; column++)
                {
                    FormattedText text = Text(speed.Rows[row][column]);
                    context.DrawText(text, new Point(column == 0 ? 6 : SpeedWidth - 6 - (DrawSpeed.Columns - 1 - column) * SpeedColumn - text.Width, 3 + row * SpeedRow));
                }
            }
        }

        private const double CompassSize = 78;

        // points to where X, Y and Z grow
        private void DrawCompass(DrawingContext context)
        {
            Point middle = new Point(12 + CompassSize / 2, ActualHeight - 12 - CompassSize / 2);
            context.DrawEllipse(CompassFill, null, middle, CompassSize / 2, CompassSize / 2);
            Vector x = MapView.Turn(new Vector(1, 0), view.Angle), z = MapView.Turn(new Vector(0, 1), view.Angle);
            double sin = Math.Sin(view.Tilt * Math.PI / 180);
            // the one that points away is drawn first
            foreach (var axis in new[]
            {
                (Name: "X", Way: new Vector(x.X, x.Y * view.TiltCos), Near: x.Y * sin, Line: XLine),
                (Name: "Y", Way: new Vector(0, -sin), Near: view.TiltCos, Line: YLine),
                (Name: "Z", Way: new Vector(z.X, z.Y * view.TiltCos), Near: z.Y * sin, Line: ZLine)
            }.OrderBy(a => a.Near))
            {
                Point tip = middle + axis.Way * 23;
                if (axis.Way.Length < 0.12)
                {
                    // straight at the eye
                    context.DrawEllipse(axis.Line.Brush, null, middle, 3.5, 3.5);
                    continue;
                }
                context.DrawLine(axis.Line, middle, tip);
                FormattedText name = Label(axis.Name, 11);
                Point at = middle + axis.Way * 23 + axis.Way / axis.Way.Length * 8;
                context.DrawText(name, new Point(at.X - name.Width / 2, at.Y - name.Height / 2));
            }
        }

        #region -- Floors --

        // the floors that can be picked, from the lowest to the highest
        public IReadOnlyList<double> Floors => layers;
        public double MainFloor => mainLayer;
        // and the valley and the mountains around them, which have no floors
        public IReadOnlyList<LandStep> Land => ListsLand ? Level.Land : new LandStep[0];
        public LandStep ShownLand => land;
        private bool ListsLand => Level != null && (isLevel || listsAllFloors);
        public LandStep LandOfPicked => current != null && double.IsNaN(FloorOfPicked) ? Land.FirstOrDefault(l => l.Holds(current.Place.OffsetY)) : null;
        public double FloorOfPicked => current != null ? LayerOf(current.Place.OffsetY) : double.NaN;

        // the list of them changed, or which one is shown
        public event Action FloorsChanged;
        private object toldFloors;

        private void TellFloors()
        {
            object now = (layers, isAll, height, mainLayer, FloorOfPicked, land, LandOfPicked, ListsLand);
            if (now.Equals(toldFloors))
                return;
            toldFloors = now;
            Dispatcher.BeginInvoke(new Action(() => FloorsChanged?.Invoke()));
        }

        // shows one and hides those above it, like the layers of the game's own map
        public void PickFloor(double floor, bool all, LandStep step = null)
        {
            if (items.Count == 0 || layers.Count == 0)
                return;
            double before = Ground;
            bool isFar = land != null || step != null;
            ShowLayer(all ? layers.Last() : floor, all, step);
            // the eye goes up or down with it
            if (view.Eye != 0 && !isFar)
                view.Height += Ground - before;
        }

        #endregion

        private FormattedText Text(string text, double size = 12, Brush brush = null)
        {
            return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush ?? TextFill, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        // a short text that is drawn with every picture and never changed. Laying one out costs more than drawing it
        private FormattedText Label(string text, double size = 12, Brush brush = null)
        {
            var key = (text, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (!labels.TryGetValue(key, out FormattedText label))
            {
                if (labels.Count > 64)
                    labels.Clear();
                labels[key] = label = Text(text, size, brush);
            }
            return label;
        }

        private readonly Dictionary<(string, double, Brush, double), FormattedText> labels = new Dictionary<(string, double, Brush, double), FormattedText>();

        private static Brush Frozen(byte r, byte g, byte b, byte alpha = 0xFF)
        {
            Brush brush = new SolidColorBrush(Color.FromArgb(alpha, r, g, b));
            brush.Freeze();
            return brush;
        }

        private static Pen Frozen(Brush brush, DashStyle dashes = null, double width = 1)
        {
            Pen pen = new Pen(brush, width) { DashStyle = dashes ?? DashStyles.Solid };
            pen.Freeze();
            return pen;
        }

        #endregion

        #region -- View --

        // the picked room straight from above
        public void ShowRoom(bool isMainFloor = false)
        {
            if (limits.IsEmpty)
            {
                ShowLevel();
                return;
            }
            if (isLevel || isMainFloor)
            {
                isLevel = isAll = false;
                land = null;
                FindLayers();
                height = mainLayer;
            }
            StopWalking();
            view.Angle = view.Tilt = 0;
            Turned?.Invoke();
            Fit();
        }

        // everything straight from above, roofs too
        public void ShowLevel()
        {
            if (items.Count == 0)
                return;
            isAll = isLevel = true;
            land = null;
            FindLayers();
            height = layers.DefaultIfEmpty(0).Last();
            StopWalking();
            view.Angle = view.Tilt = 0;
            Turned?.Invoke();
            Fit();
            isViewPicked = true;
        }

        // without the mountains around it, some of them stand kilometers away
        public static IEnumerable<MapItem> Castle(IReadOnlyList<MapItem> items)
        {
            List<MapItem> built = items.Where(i => !i.IsHuge && !i.IsTree).ToList();
            if (built.Count == 0)
                return built;
            double x = built.Select(i => i.Bounds.X).OrderBy(v => v).ElementAt(built.Count / 2), z = built.Select(i => i.Bounds.Z).OrderBy(v => v).ElementAt(built.Count / 2);
            return built.Where(i => Math.Abs(i.Bounds.X - x) < 200 && Math.Abs(i.Bounds.Z - z) < 200);
        }

        private void Fit()
        {
            // measured the way the map is turned, so a room at an angle fills it too
            Rect all = Rect.Empty;
            view.Height = Ground;
            MapView plain = new MapView { Scale = 1, Height = view.Height, Angle = view.Angle, Tilt = view.Tilt };
            double lowest = Lowest, cut = Cut;
            foreach (MapItem item in isLevel ? Castle(items) : items.Where(i => i.Room == room && (countsTrees || !i.IsTree) && i.Bounds.IntersectsWith(limits) && (view.Tilt == 0 || i.Floor < cut && i.Top > lowest)))
            {
                foreach (Point corner in item.Outline)
                {
                    all.Union(plain.ToScreen(corner.X, Math.Max(item.Floor, lowest), corner.Y));
                    all.Union(plain.ToScreen(corner.X, Math.Min(item.Top, cut), corner.Y));
                }
            }
            if (all.IsEmpty)
                all = new Rect(-10, -10, 20, 20);
            view.Size = RenderSize;
            view.Center = plain.ToLevel(new Point(all.X + all.Width / 2, all.Y + all.Height / 2));
            view.Scale = Math.Max(MinScale, Math.Min(MaxScale, Math.Min(ActualWidth / (all.Width + 3), ActualHeight / (all.Height + 3)) * (view.Eye != 0 ? 0.8 : 1)));
            wheelSpot = null;
            isFitted = true;
            isViewPicked = false;
            Redraw();
        }

        // to the next eighth of a turn, 1 is clockwise. Many rooms stand at 45 degrees
        public void TurnStep(int direction)
        {
            double eighths = view.Angle / 45;
            TurnTo(45 * (direction > 0 ? Math.Floor(eighths + 1.001) : Math.Ceiling(eighths - 1.001)), view.Tilt);
        }

        private void TurnTo(double degrees, double tilt)
        {
            degrees %= 360;
            tilt = Math.Max(0, Math.Min(MostTilt, tilt));
            if (view.Eye != 0 && isWalking)
                view = view.TurnedTo(degrees, tilt, null);
            view.Angle = degrees;
            view.Tilt = tilt;
            Turned?.Invoke();
            isFitted = isViewPicked;
            Redraw(true);
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            isFitted = isViewPicked;
            view.Size = RenderSize;
            Redraw(true);
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            Redraw();
        }

        private void MoveBy(Vector3D by, double spin = 0)
        {
            movedBy = by;
            spunBy = spin;
            dragged = current == null ? null : change?.IsNothing == false ? current.At(change.Apply(current.Place)) : by.LengthSquared > 0 || spin != 0 ? current.MovedBy(by, spin) : null;
            Redraw();
        }

        private bool IsPickedWhole => current != null && ((wasLifted || aim != null) && dragged != null || wholeAt is Point3D at && wholeOn == height && (at - PlaceOf(current)).Length < 0.02);

        private static Point3D PlaceOf(MapItem item) => new Point3D(item.Place.OffsetX, item.Place.OffsetY, item.Place.OffsetZ);

        private void PutDown(MapItem moved, double spin)
        {
            if (wasLifted || IsPickedWhole)
            {
                wholeAt = PlaceOf(moved);
                wholeOn = height;
            }
            wasLifted = false;
            Dropped?.Invoke(new Point3D(moved.Place.OffsetX, Math.Round(moved.Place.OffsetY, 3), moved.Place.OffsetZ), spin);
        }

        // the wheel moved the picked thing and it isn't in the project yet
        public bool IsRaising => raiseEnd.IsEnabled;

        private void Raise(double by, double spin)
        {
            wasLifted = by != 0 || wasLifted && (isGrabbed || IsRaising);
            MoveBy(new Vector3D(movedBy.X, Math.Round(movedBy.Y + by, 3), movedBy.Z), (spunBy + spin) % 360);
            Raising?.Invoke(movedBy.Y, spunBy);
            if (isGrabbed)
            {
                // the drag goes on from there
                Point mouse = Mouse.GetPosition(this);
                if (by != 0 && isLifted)
                    BeginLift(mouse);
                else if (by != 0)
                    KeepLift(mouse);
                return;
            }
            raiseEnd.Stop();
            raiseEnd.Start();
        }

        // onto what is under it, the floor or a table. Again at the same spot goes one further down
        public void DropToFloor()
        {
            if (current == null)
                return;
            if (!CanDrag)
            {
                DragRefused?.Invoke();
                return;
            }
            MapItem item = dragged ?? current;
            // plants go down into the ground
            double x = item.Place.OffsetX, z = item.Place.OffsetZ, foot = item.IsPlant ? item.Place.OffsetY : item.Floor + SunkDepth(), outside = GroundAt(x, z);
            List<MapItem> under = present.Where(i => !i.IsPlant && !IsCurrent(i) && !IsTwin(i) && i.IsOver(x, z)).ToList();
            const double Sunk = 0.5, Same = 0.02;
            bool isAgain = droppedOn is Point3D last && (new Point3D(x, foot, z) - last).Length < Same;
            double FloorBelow(double limit)
            {
                double built = under.SelectMany(i => i.SurfacesAt(x, z)).Where(s => s.Height <= limit && (s.IsUp || !isAgain && Math.Abs(s.Height - foot) < Same)).Select(s => s.Height).DefaultIfEmpty(double.NaN).Max();
                return outside <= limit && !(outside <= built) ? outside : built;
            }
            double floor = FloorBelow(foot + (isAgain ? -0.3 : Sunk));
            if (double.IsNaN(floor))
            {
                Say("There is no floor under it at this spot.");
                return;
            }
            droppedOn = new Point3D(x, floor, z);
            if (Math.Abs(floor - foot) < Same)
                Say("It is on the floor already. Once more takes it one further down.");
            else
                Raise(floor - foot, 0);
        }

        // every step on its own would be a change of the project
        public void FinishRaise()
        {
            if (!IsRaising)
                return;
            raiseEnd.Stop();
            MapItem raised = dragged;
            double spin = spunBy;
            MoveBy(new Vector3D());
            if (raised != null)
                PutDown(raised, spin);
            else
                Raising?.Invoke(0, 0);
        }

        // the picked thing goes back to where it was. False when it wasn't on the move
        public bool CancelMove()
        {
            bool wasRaised = IsRaising;
            if (!isGrabbed && !wasRaised)
                return false;
            raiseEnd.Stop();
            isGrabbed = false;
            // the camera came along
            if (isEndless)
                view = viewDown;
            LetGoOfHandle();
            MoveBy(new Vector3D());
            ReleaseMouseCapture();
            Raising?.Invoke(0, 0);
            return true;
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            FinishRaise();
            if (isFollowing && !IsMouseCaptured)
                MoveBy(new Vector3D());
            hovered = Handle.None;
            InvalidateVisual();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            e.Handled = true;
            if (hasUnrealControls && isTurning)
            {
                SpeedAsked?.Invoke(Math.Sign(e.Delta));
                return;
            }
            bool spins = (Keyboard.Modifiers & ModifierKeys.Control) != 0, isFine = Keyboard.Modifiers != ModifierKeys.Control;
            if (!hasUnrealControls && current != null && (spins || Keyboard.Modifiers == ModifierKeys.Shift && CanDrag))
            {
                Focus();
                if (!CanDrag)
                    DragRefused?.Invoke();
                else if (isGrabbed || !IsMouseCaptured && !IsPlacing)
                    Raise(spins ? 0 : 0.05 * e.Delta / 120, spins ? (isFine ? 1 : 5) * e.Delta / 120.0 : 0);
                return;
            }
            if (isGrabbed)
                return;
            // the spot under the mouse stays where it is
            Point mouse = e.GetPosition(this);
            if (view.Eye != 0)
                FlyTo(mouse, e.Delta / 120.0, e.Timestamp);
            else
            {
                Point before = view.ToLevel(mouse);
                view.Scale = Math.Max(MinScale, Math.Min(MaxScale, view.Scale * Math.Pow(1.2, e.Delta / 120.0)));
                view.Center += before - view.ToLevel(mouse);
            }
            isViewPicked = true;
            mouseDown = mouse;
            if (!isOrbiting)
                pivotAt = mouse;
            viewDown = view;
            Redraw(true);
            FollowMouse(mouse);
        }

        // nearer to what is under the mouse or away from it
        private void FlyTo(Point mouse, double steps, int time)
        {
            // quick steps all go to the same thing
            if (wheelSpot == null || (mouse - wheelMouse).Length > 3 || time - wheelTime > 500)
            {
                wheelSpot = NearSpot(mouse);
                wheelMouse = mouse;
                canFlyThrough = isGroundOpen || picture?.ItemAt(In(picture, mouse), false)?.IsGround != true;
            }
            wheelTime = time;
            double ahead = 20;
            // right before a wall it goes on behind it
            if (wheelSpot is Point3D spot && (view.DepthOf(spot.X, spot.Y, spot.Z) <= 0 || steps > 0 && canFlyThrough && (view.EyeSpot - spot).Length < 1))
            {
                wheelSpot = null;
                ahead = 9;
                isPivoting = false;
                LookAround();
            }
            Point3D to = wheelSpot ?? view.WithMiddleAt(Math.Max(AwayFromAll, ahead)).SpotOf(mouse, 0), eye = view.EyeSpot;
            Vector3D way = eye - to;
            double away = way.Length, next = away * Math.Pow(1.2, -steps);
            next = steps > 0 ? Math.Max(Math.Min(next, away - 0.6 * steps), Math.Min(away, 0.5)) : Math.Min(Math.Max(next, away - 0.6 * steps), Math.Max(away, 2000));
            if (away < 0.01)
                return;
            Vector3D step = way * (next / away - 1);
            // away from something high up would take the eye down through the floor
            if (steps < 0 && view.Tilt <= 90)
                step.Y = Math.Max(0, step.Y);
            view = view.MovedBy(step);
            if (wheelSpot != null)
                view = view.WithMiddleAt(view.DepthOf(to.X, to.Y, to.Z) * view.EyeAway);
        }

        // turning around a mountain far behind the castle would take the eye out of it
        private Point3D? NearSpot(Point mouse)
        {
            Point3D? seen = PictureSpot(mouse);
            if (seen == null || view.Eye == 0)
                return seen;
            double far = Math.Max(150, (IsAtCastle(out double away) ? away : view.EyeAway) * 2);
            return (seen.Value - view.EyeSpot).Length > far && AwayFromCastle(seen.Value).Length > 30 ? null : seen;
        }

        // so that dragging and turning hold on to what is under the mouse
        private Point3D TakeHold(Point mouse)
        {
            if (items.Count == 0 || view.Scale == 0)
                return new Point3D(view.Center.X, view.Height, view.Center.Y);
            Point3D? seen = NearSpot(mouse);
            if (view.Eye == 0)
                return seen ?? new Point3D(view.Center.X, view.Height, view.Center.Y);
            if (seen == null)
                view = view.WithMiddleAt(AwayFromAll);
            else if (view.DepthOf(seen.Value.X, seen.Value.Y, seen.Value.Z) > 0)
                view = view.WithMiddleAt(view.DepthOf(seen.Value.X, seen.Value.Y, seen.Value.Z) * view.EyeAway);
            return seen ?? view.SpotOf(mouse, 0);
        }

        // how far away the eye is when there is only sky or a far mountain under the mouse. The keys may have taken it high over the castle or down into it
        private double AwayFromAll => IsAtCastle(out double away) ? Math.Max(Math.Min(view.EyeAway, 150), away) : view.EyeAway;

        // some places of the story are kilometers away from it
        private bool IsAtCastle(out double away) => (away = AwayFromCastle(view.EyeSpot).Length) < 1500;

        #endregion

        #region -- Keys --

        private static readonly Dictionary<Key, Vector3D> Ways = new Dictionary<Key, Vector3D>
        {
            { Key.W, new Vector3D(0, 0, -1) }, { Key.Up, new Vector3D(0, 0, -1) }, { Key.S, new Vector3D(0, 0, 1) }, { Key.Down, new Vector3D(0, 0, 1) },
            { Key.A, new Vector3D(-1, 0, 0) }, { Key.Left, new Vector3D(-1, 0, 0) }, { Key.D, new Vector3D(1, 0, 0) }, { Key.Right, new Vector3D(1, 0, 0) },
            { Key.E, new Vector3D(0, 1, 0) }, { Key.PageUp, new Vector3D(0, 1, 0) }, { Key.Q, new Vector3D(0, -1, 0) }, { Key.PageDown, new Vector3D(0, -1, 0) }
        };

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            // Alt or Ctrl can seem to be down long after they went up in another window
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (!e.Handled && UseCameraKey(key, e.IsRepeat))
            {
                e.Handled = true;
                return;
            }
            if (!e.Handled && (!Flies(key) || !Ways.ContainsKey(key) && (hasUnrealControls || key == Key.Home || key == Key.End)))
            {
                e.Handled = UseKey(key, e.IsRepeat);
                return;
            }
            if (key == Key.F && !hasUnrealControls && !e.Handled && current != null && !IsDown(0x11) && !IsDown(0x12))
            {
                e.Handled = true;
                if (e.IsRepeat || isTurning)
                    return;
                if (Keyboard.Modifiers != ModifierKeys.Shift)
                    DropToFloor();
                // Shift is held to fly faster too
                else if (held.Count == 0)
                    BringHere();
                return;
            }
            if (e.Handled || !Ways.ContainsKey(key) || IsDown(0x11) && !isGrabbed || IsDown(0x12) || items.Count == 0 || !isFitted)
                return;
            e.Handled = true;
            isMoving |= isGrabbed && !e.IsRepeat;
            // repeats can still come in after the key is up
            if (e.IsRepeat && !IsDown(KeyInterop.VirtualKeyFromKey(key)) || !held.Add(key) || held.Count != 1)
                return;
            lastStep = TimeSpan.Zero;
            // from one key to the next it stays as fast as it is
            if (Environment.TickCount - walkEnd > 200)
                walked = 0;
            wasTurnButtonDown = IsTurnButtonDown;
            CompositionTarget.Rendering += Walk;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            // or the menu bar would take it
            if (wasAltUsed && e.Key == Key.System && (e.SystemKey == Key.LeftAlt || e.SystemKey == Key.RightAlt))
            {
                e.Handled = true;
                wasAltUsed = false;
            }
            if (held.Remove(e.Key) && held.Count == 0)
                LetGoOfKeys();
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            LetGoOfKeys();
        }

        private void LetGoOfKeys()
        {
            if (held.Count != 0 || walked > 0)
                walkEnd = Environment.TickCount;
            held.Clear();
            CompositionTarget.Rendering -= Walk;
        }

        // meters a second, the same everywhere in the castle
        private double SpeedAt(Point3D eye)
        {
            Vector3D away = AwayFromCastle(eye);
            away.Y = eye.Y > castle.Y ? away.Y : 0;
            return Math.Min(80, 12 + away.Length / 2);
        }

        private Vector3D AwayFromCastle(Point3D spot)
        {
            if (castle.IsEmpty)
            {
                foreach (MapItem item in Castle(items))
                    castle.Union(item.Bounds);
            }
            return castle.IsEmpty ? new Vector3D() : new Vector3D(Past(spot.X, castle.X, castle.SizeX), Past(spot.Y, castle.Y, castle.SizeY), Past(spot.Z, castle.Z, castle.SizeZ));
        }

        private static double Past(double at, double from, double size) => Math.Max(0, Math.Max(from - at, at - from - size));

        private void LookAround()
        {
            isWalking = true;
            Turned?.Invoke();
        }

        private void StopWalking()
        {
            isWalking = false;
            LetGoOfKeys();
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out Int32Point point);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        private static extern bool ClipCursor(ref Int32Box box);

        [DllImport("user32.dll")]
        private static extern bool ClipCursor(IntPtr none);

        private struct Int32Point
        {
            public int X, Y;
        }

        private struct Int32Box
        {
            public int Left, Top, Right, Bottom;
        }

        private static bool IsDown(int key) => GetAsyncKeyState(key) < 0;

        private static bool IsLeftDown => IsDown(SystemParameters.SwapButtons ? 2 : 1);

        private bool IsTurnButtonDown => isOrbiting ? IsLeftDown : IsDown(SystemParameters.SwapButtons ? 1 : 2);

        private Point MouseNow()
        {
            Point mouse = GetCursorPos(out Int32Point at) ? PointFromScreen(new Point(at.X, at.Y)) : Mouse.GetPosition(this);
            if (!isTurning && !isEndless)
                return mouse;
            Rect inside = new Rect(RenderSize);
            inside.Inflate(-ActualWidth / 8, -ActualHeight / 8);
            if (isMoving && !inside.Contains(mouse))
            {
                // nobody sees it jump back to the middle, so there is always room to go on turning
                Point middle = PointToScreen(new Point(ActualWidth / 2, ActualHeight / 2));
                if (SetCursorPos((int)middle.X, (int)middle.Y) && GetCursorPos(out at))
                {
                    Point now = PointFromScreen(new Point(at.X, at.Y));
                    jumped += mouse - now;
                    mouse = now;
                }
            }
            return mouse + jumped;
        }

        // the mouse can't leave the map while it drags something
        private void KeepInside()
        {
            Point from = PointToScreen(new Point(0, 0)), to = PointToScreen(new Point(ActualWidth, ActualHeight));
            Int32Box box = new Int32Box { Left = (int)Math.Ceiling(from.X), Top = (int)Math.Ceiling(from.Y), Right = (int)to.X, Bottom = (int)to.Y };
            isKeptInside = ClipCursor(ref box);
        }

        // for every picture of the screen while a key is down. The events of keys and mouse come late then
        private void Walk(object sender, EventArgs e)
        {
            try
            {
                Walk(((RenderingEventArgs)e).RenderingTime);
            }
            catch
            {
                // or the error comes again with every picture
                LetGoOfKeys();
                ReleaseMouseCapture();
                throw;
            }
        }

        private double DiveOf(double down)
        {
            double more = Math.Max(-1, Math.Min(1, ClimbOffset / 5)), flat = 15 * (1 - Math.Max(0, Math.Min(1, more * 2)));
            double dive = Math.Max(0, Math.Abs(down) - flat) * 1.2;
            // still forward a little, except when it looks straight down
            return Math.Sign(down) * Math.Min(Math.Max(80, Math.Abs(down)), dive * (1 + more));
        }

        private void Walk(TimeSpan now)
        {
            // a short tap can be over before the first step
            bool isFirst = lastStep == TimeSpan.Zero;
            if (!isFirst)
            {
                held.Clear();
                held.UnionWith(Ways.Keys.Where(k => Flies(k) && IsDown(KeyInterop.VirtualKeyFromKey(k))));
            }
            if (IsMouseCaptured && isMoving && !isTurning && !isGrabbed && !(dragButton == MouseButton.Middle ? IsDown(4) : IsLeftDown))
                ReleaseMouseCapture();
            bool isTurnButtonDown = IsTurnButtonDown;
            if (isTurning && !isTurnButtonDown)
            {
                ReleaseMouseCapture();
                turnEnd = Environment.TickCount;
            }
            else if (isTurnButtonDown && !wasTurnButtonDown && !IsMouseCaptured && IsMouseOver && new Rect(RenderSize).Contains(MouseNow()))
                BeginTurn(MouseNow());
            wasTurnButtonDown = isTurnButtonDown;
            if (isTurning && TurnsWithKeys)
                TurnWith(MouseNow());
            if (held.Count == 0)
            {
                LetGoOfKeys();
                return;
            }
            double seconds = isFirst ? 1 / 60.0 : Math.Min(0.05, (now - lastStep).TotalSeconds);
            lastStep = now;
            Vector3D way = held.Aggregate(new Vector3D(), (sum, k) => sum + Ways[k]);
            // the button can be up long before its event comes
            bool isCarrying = isGrabbed && isMoving && handle == Handle.None && IsLeftDown;
            if (seconds == 0 || way.LengthSquared == 0 || IsMouseCaptured && (!isTurning || isOrbiting) && !isCarrying)
                return;
            if (view.Eye == 0 && way.X == 0 && way.Z == 0)
                return;
            isMoving |= isTurning;
            // starts slowly, so that a tap is only a small step
            seconds *= Math.Min(1, 0.25 + (walked += seconds) / 0.4);
            // faster than normal the thing would be gone in no time
            way *= seconds * (isCarrying ? Math.Min(1, Speed) : Speed * (IsDown(0x10) ? 3 : 1)) / way.Length;
            isViewPicked = true;
            wheelSpot = null;
            if (view.Eye != 0)
            {
                if (!isWalking || isTurning && isPivoting)
                {
                    LookAround();
                    if (isTurning)
                        StartTurn(MouseNow());
                }
                // looking well up or down it flies that way, otherwise it stays level
                double dive = isCarrying ? 0 : DiveOf(90 - view.Tilt) * Math.PI / 180;
                way = new Vector3D(way.X, way.Y + way.Z * Math.Sin(dive), way.Z * Math.Cos(dive)) * SpeedAt(view.EyeSpot);
                Vector level = MapView.Turn(new Vector(way.X, way.Z), -view.Angle);
                way = new Vector3D(level.X, way.Y, level.Y);
                if (isCarrying)
                    Carry(way, MouseNow());
                else
                    view = view.MovedBy(way);
            }
            else
            {
                // over the window, not over the level
                Vector level = MapView.Turn(new Vector(way.X, way.Z / view.TiltCos) * (Math.Max(300, ActualWidth * 0.4) / view.Scale), -view.Angle);
                if (isCarrying)
                    Carry(new Vector3D(level.X, 0, level.Y), MouseNow());
                else
                    view.Center += level;
                if (isTurning)
                    viewDown.Center = view.Center;
            }
            Redraw(true);
            FollowMouse(MouseNow());
        }

        #endregion

        #region -- Mouse --

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            // comes late for a turn that is already over
            if (IsMouseCaptured || e.Timestamp - turnEnd <= 0 && turnEnd != 0)
                return;
            Focus();
            FinishRaise();
            // a message came up in between
            if (Mouse.RightButton != MouseButtonState.Pressed)
                return;
            BeginTurn(e.GetPosition(this));
        }

        private void BeginTurn(Point mouse)
        {
            isMoving = false;
            jumped = new Vector();
            turnedAt = GetCursorPos(out Int32Point at) ? at : (Int32Point?)null;
            turnSpot = mouse;
            StartTurn(mouse);
            isTurning = CaptureMouse();
        }

        // while it turns the mouse is hidden, a cross stays where it was
        private void EndTurn()
        {
            isTurning = isOrbiting = false;
            if (Cursor != Cursors.None)
                return;
            Cursor = Cursors.Cross;
            if (turnedAt is Int32Point at)
                SetCursorPos(at.X, at.Y);
            InvalidateVisual();
        }

        private void StartTurn(Point mouse)
        {
            // with a key down one looks around like in a game. Right before a wall the eye would swing through it
            isPivoting = view.Eye != 0 && held.Count == 0 && !hasUnrealControls && (NearSpot(mouse) is Point3D seen ? (seen - view.EyeSpot).Length >= 1 : !isWalking);
            if (isPivoting)
                TakeHold(mouse);
            else if (view.Eye != 0)
                LookAround();
            mouseDown = pivotAt = mouse;
            viewDown = view;
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            if (!isTurning || isOrbiting)
                return;
            ReleaseMouseCapture();
            e.Handled = true;
            if (isMoving || items.Count == 0)
                return;
            MapItem hit = HitAt(mouseDown, true);
            MenuAsked?.Invoke(IsCurrent(hit) ? hit : WebAt(mouseDown, hit), AllAt(mouseDown), PictureSpot(mouseDown));
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (isKeptInside)
                ClipCursor(IntPtr.Zero);
            isKeptInside = false;
            dragButton = MouseButton.Left;
            if (isTurning)
                EndTurn();
            if (!isGrabbed)
                return;
            isGrabbed = false;
            DropAim();
            LetGoOfHandle();
            MoveBy(new Vector3D());
            Raising?.Invoke(0, 0);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (isTurning || dragButton == MouseButton.Middle)
                return;
            e.Handled = true;
            Focus();
            FinishRaise();
            if (Mouse.LeftButton != MouseButtonState.Pressed)
                return;
            mouseDown = e.GetPosition(this);
            if (helpBox.Contains(mouseDown))
            {
                if (closeSpot.Contains(mouseDown))
                    KeyHelpClosed?.Invoke();
                return;
            }
            marked = null;
            if (hasUnrealControls && (TakeHandle(mouseDown) || TakeOrbit(mouseDown)))
                return;
            Press();
        }

        private void Press()
        {
            isMoving = isLifted = wasLifted = false;
            carried = new Vector();
            lifted = 0;
            isGrabbed = CaptureMouse() && dragButton == MouseButton.Left && (!hasUnrealControls || IsPlacing) && CanGrab(mouseDown);
            if (IsMouseCaptured)
                KeepInside();
            isRefused = !isGrabbed && !IsPlacing && !(hasUnrealControls && CanDrag) && IsCurrent(HitAt(mouseDown, true));
            Point3D grabbed = TakeHold(mouseDown);
            if (isGrabbed && view.Eye != 0)
            {
                // the outline of a cut piece shows what is behind it
                Rect3D box = current.Bounds;
                if (grabbed.X < box.X - 0.2 || grabbed.Y < box.Y - 0.2 || grabbed.Z < box.Z - 0.2 || grabbed.X > box.X + box.SizeX + 0.2 || grabbed.Y > box.Y + box.SizeY + 0.2 || grabbed.Z > box.Z + box.SizeZ + 0.2)
                {
                    grabbed = new Point3D(current.Place.OffsetX, current.Place.OffsetY, current.Place.OffsetZ);
                    view = view.WithMiddleAt(view.DepthOf(grabbed.X, grabbed.Y, grabbed.Z) * view.EyeAway);
                }
            }
            viewDown = view;
            grabHeight = view.Eye != 0 || isGrabbed ? grabbed.Y : view.Height;
            // seen from the side the height is easier to follow than the ground
            isLifting = view.Eye != 0 && view.RiseOver(grabHeight) < MapView.NearlyLevel;
            if (isGrabbed)
            {
                FindStand();
                reach = grabbed - PlaceOf(current);
                TakeAim(mouseDown);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Point mouse = isTurning || isEndless ? MouseNow() : e.GetPosition(this);
            isMoving |= IsMouseCaptured && (mouse - mouseDown).Length >= 5;
            if (IsMouseCaptured && !isMoving)
                return;
            if (isTurning)
            {
                if (!TurnsWithKeys)
                    TurnWith(mouse);
                return;
            }
            if (handle != Handle.None)
                DragHandle(mouse);
            else if (isGrabbed)
                Drag(mouse);
            else if (IsMouseCaptured)
            {
                if (isRefused)
                    DragRefused?.Invoke();
                isRefused = false;
                isViewPicked = true;
                double more = view.Eye != 0 ? Math.Max(1, NearDrag * Math.Sqrt(Speed) / viewDown.EyeAway) : 1;
                if (isLifting)
                    view = viewDown.MovedBy((viewDown.SpotOf(mouseDown, 0) - viewDown.SpotOf(mouse, 0)) * more);
                else
                    view.Center = viewDown.Center - viewDown.WayBetween(mouseDown, mouse, grabHeight, 1) * more;
                Redraw(true);
            }
            else
            {
                HoverHandles(mouse);
                FollowMouse(mouse);
            }
            if (!isDrawing && !isFrameTaken || picture?.Page == null)
                LookUnder(mouse);
        }

        private void Drag(Point mouse)
        {
            bool lifts = IsDown(0x10) && !hasUnrealControls;
            wasLifted |= lifts;
            if (lifts && !isLifted)
                BeginLift(mouse);
            else if (!lifts && isLifted)
                KeepLift(mouse);
            isLifted = lifts;
            Vector3D by = lifts ? LiftBy(mouse) : DragBy(mouse);
            MoveBy(by, spunBy);
            if (wasLifted)
                Raising?.Invoke(by.Y, spunBy);
        }

        private void BeginLift(Point mouse)
        {
            liftedFrom = mouse;
            liftedAt = movedBy;
        }

        // the drag goes on from there, that much higher over the floor
        private void KeepLift(Point mouse)
        {
            Point3D place = PlaceOf(current);
            lifted = 0;
            lifted = place.Y + movedBy.Y - DragHeight(place.X + movedBy.X, place.Z + movedBy.Z);
            carried = new Vector(movedBy.X, movedBy.Z) - PullOf(viewDown, mouse, movedBy.Y);
            TakeAim(mouse);
        }

        private Vector3D LiftBy(Point mouse)
        {
            Point3D place = PlaceOf(current), at = place + liftedAt;
            // as far as something across the window would go, or seen from above it would jump
            Vector right = MapView.Turn(new Vector(1, 0), -view.Angle);
            double meter = (view.ToScreen(at.X + right.X, at.Y, at.Z + right.Y) - view.ToScreen(at.X, at.Y, at.Z)).Length;
            return new Vector3D(liftedAt.X == 0 ? 0 : Math.Round(at.X, 2) - place.X,
                Math.Round(at.Y + (liftedFrom.Y - mouse.Y) / Math.Max(1, meter), 2) - place.Y,
                liftedAt.Z == 0 ? 0 : Math.Round(at.Z, 2) - place.Z);
        }

        // the view moves, and the thing stays under the mouse
        private void Carry(Vector3D way, Point mouse)
        {
            MapView before = viewDown;
            view = viewDown = before.MovedBy(way);
            if (isLifted)
                liftedAt += way;
            else
            {
                Vector level = new Vector(way.X, way.Z);
                if (way.Y != 0)
                {
                    // from higher up another spot is under the mouse, but not when it is seen from the side
                    double y = grabHeight + movedBy.Y;
                    if (Math.Min(before.RiseOver(y), view.RiseOver(y)) > MapView.NearlyLevel && before.Reaches(mouse, y) && view.Reaches(mouse, y))
                        level = view.ToLevel(mouse, y) - before.ToLevel(mouse, y);
                    level += PullOf(before, mouse, movedBy.Y) - PullOf(view, mouse, movedBy.Y);
                }
                carried += level;
            }
            Drag(mouse);
        }

        private Vector PullOf(MapView of, Point mouse, double rise)
        {
            Vector by = of.WayBetween(mouseDown, mouse, grabHeight, 1, current.Floor > of.EyeSpot.Y);
            return rise != 0 ? by + (of.ToLevel(mouse, grabHeight + rise) - of.ToLevel(mouse, grabHeight)) : by;
        }

        private Vector3D DragBy(Point mouse)
        {
            // where there is no place for it, like over the sky, it stays where it was
            if (aim != null)
                return SpotFor(mouse) is Point3D to ? to - PlaceOf(current) : movedBy;
            Vector3D by = DragAlong(mouse);
            if (view.Eye == 0)
                return by;
            Point3D from = PlaceOf(current);
            // seen from the side a floor far behind it can be meant
            bool isTooFar = (by - movedBy).Length > Math.Max(5, (from + movedBy - view.EyeSpot).Length);
            return isTooFar || wasInSight && !IsInSight(from + by) && !IsSeen(from + by + reach) ? movedBy : by;
        }

        private Vector3D DragAlong(Point mouse)
        {
            Vector3D by = DragWay(mouse, 0);
            double rise = 0;
            if (isFloorSeen && (view.Eye != 0 || view.Tilt != 0))
            {
                // the first floor behind the mouse is the one that is seen there
                foreach (double way in AllLayers.Select(l => l - standsOn + lifted).Where(w => viewDown.RiseOver(grabHeight + w) > MapView.NearlyLevel).Reverse())
                {
                    Vector3D onto = DragWay(mouse, way);
                    if (Math.Abs(onto.Y - way) > 0.6)
                        continue;
                    by = onto;
                    rise = way;
                    break;
                }
            }
            // up or down a slope another spot is under the mouse
            for (int i = 0; i < 6 && viewDown.RiseOver(grabHeight + by.Y) > MapView.NearlyLevel; i++)
            {
                Vector3D better = DragWay(mouse, by.Y);
                if (Math.Abs(better.Y - by.Y) >= Math.Abs(by.Y - rise))
                    break;
                rise = by.Y;
                by = better;
            }
            return by;
        }

        // where the dragged thing goes when it ends that much higher
        private Vector3D DragWay(Point mouse, double rise)
        {
            Vector by = carried + PullOf(viewDown, mouse, rise);
            double x = Placed(current.Place.OffsetX, by.X), z = Placed(current.Place.OffsetZ, by.Y);
            return new Vector3D(x - current.Place.OffsetX, DragHeight(x, z) - current.Place.OffsetY + lifted, z - current.Place.OffsetZ);
        }

        private bool TurnsWithKeys => held.Count != 0 && (view.Eye == 0 || isWalking);

        private void TurnWith(Point mouse)
        {
            if (isMoving && Cursor != Cursors.None)
            {
                Cursor = Cursors.None;
                InvalidateVisual();
            }
            double turn = (mouse.X - mouseDown.X) * (IsTurnInverted ? 1 : -1), up = (mouseDown.Y - mouse.Y) * (IsTiltInverted ? -1 : 1);
            // turning alone is hard to do without going up or down a bit
            if (viewDown.Tilt == 0)
                up = Math.Max(0, up - 25);
            if (view.Eye == 0)
                TurnTo(viewDown.Angle + turn / 2, viewDown.Tilt + up / 3);
            else if (!isPivoting)
                TurnTo(viewDown.Angle + turn / 5, viewDown.Tilt + up / 5);
            else
            {
                // up to there the eye goes around the spot, further up it would sink to the floor, so it only looks up
                double tilt = Math.Max(0, Math.Min(MostTilt, viewDown.Tilt + up / 3)), around = Math.Min(tilt, Math.Max(LowestTurn, viewDown.Tilt));
                view = viewDown.TurnedTo(viewDown.Angle + turn / 2, around, pivotAt);
                if (tilt > around)
                    view = view.TurnedTo(view.Angle, tilt, null);
                isViewPicked = true;
                TurnTo(view.Angle, view.Tilt);
            }
        }

        private void LookUnder(Point mouse)
        {
            if (handle != Handle.None)
                return;
            Cursor = isGrabbed ? Cursors.SizeAll : Cursors.Cross;
            if (items.Count == 0 || view.Scale == 0)
                return;
            if (!IsMouseCaptured && Cursor == Cursors.Cross && (hovered != Handle.None || (!hasUnrealControls || IsPlacing) && CanGrab(mouse)))
                Cursor = Cursors.SizeAll;
            if (SpotAt(mouse) is Point spot)
                MouseOver?.Invoke(spot.X, spot.Y, view.Eye != 0 && PictureSpot(mouse) is Point3D seen ? SurfaceAt(seen.X, seen.Z, seen.Y + StepUp) : ShownFloorAt(spot.X, spot.Y), ItemAt(mouse, false));
        }

        // looking straight down it is the same for every height
        private Point? SpotAt(Point mouse)
        {
            MapView shown = Shown;
            Point at = shown.ToLevel(mouse, Ground);
            Point3D? seen = shown.Tilt > 0 || shown.Eye != 0 ? PictureSpot(mouse) : null;
            return seen != null ? new Point(seen.Value.X, seen.Value.Z) : shown.Reaches(mouse, Ground) ? at : (Point?)null;
        }

        private Point3D? PictureSpot(Point mouse)
        {
            Point3D? spot = picture?.SpotAt(In(picture, mouse));
            RedrawLost();
            return spot;
        }

        // the picture can still be the one from before a change
        private MapItem ItemAt(Point mouse, bool isAdded)
        {
            MapItem item = picture?.ItemAt(In(picture, mouse), isAdded);
            RedrawLost();
            if (item?.IsGround == true)
                return null;
            return item == null || item.Id == Guid.Empty || items.Contains(item) ? item : Find(item.Id);
        }

        // after things like a driver update
        private void RedrawLost()
        {
            if (picture?.IsLost == true && !isStale)
                Redraw();
        }

        // of an added wall only a line is left to click on
        private MapItem CutPieceAt(Point at) => present.Where(i => i.Top > Cut && i.Floor < Cut && added.Contains(i.Id) && i.IsInOutline(at)).OrderBy(SizeOf).FirstOrDefault();

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (isOrbiting)
                ReleaseMouseCapture();
            if (!IsMouseCaptured || isTurning || dragButton != MouseButton.Left)
                return;
            MapItem dropped = isGrabbed ? dragged : null;
            double spin = spunBy;
            bool copies = isCopying, wasHandle = isGrabbed && hasUnrealControls && (handle != Handle.None || !IsPlacing);
            PlaceChange done = change ?? (copies ? new PlaceChange { Way = movedBy } : null);
            ReleaseMouseCapture();
            if (dropped != null)
            {
                if (done != null)
                    Reshaped?.Invoke(done.Apply, copies);
                else
                    PutDown(dropped, spin);
                return;
            }
            if (isMoving || wasHandle || items.Count == 0)
                return;
            Point mouse = e.GetPosition(this);
            if (IsPlacing)
            {
                // where the dot of its arrows goes
                Vector3D off = current != null ? HandleSpotOf(current) - PlaceOf(current) : new Vector3D();
                if (view.Eye == 0 && SpotAt(mouse) is Point spot)
                    SpotPicked?.Invoke(spot.X - off.X, spot.Y - off.Z, ShownFloorAt(spot.X, spot.Y));
                else if (isFollowing && view.Eye != 0 && Follow(mouse))
                    Dropped?.Invoke(PlaceOf(dragged ?? current), 0);
                else if (!isFollowing && view.Eye != 0 && ClickedSpot(mouse) is Point3D at)
                    SpotPicked?.Invoke(at.X - off.X, at.Z - off.Z, at.Y);
                else if (view.Eye != 0)
                    Say(IsSky(mouse) ? "There is nothing there to put it on." : "There is no room for it there.");
                return;
            }
            MapItem hit = WebAt(mouse, HitAt(mouse));
            // only Escape lets go of it then
            if (hit != null && !(hasUnrealControls && IsCurrent(hit)))
                ThingPicked?.Invoke(hit);
        }

        // what a click picks. The picked piece doesn't get in the way of what covers it, unless it is the one looked for
        private MapItem HitAt(Point mouse, bool wantsCurrent = false)
        {
            MapView shown = Shown;
            double cut = Math.Min(Cut, 1e6);
            MapItem piece = ItemAt(mouse, true) ?? (shown.Reaches(mouse, cut) ? CutPieceAt(shown.ToLevel(mouse, cut)) : null), top = ItemAt(mouse, false);
            if (piece == null || IsCurrent(piece) && !wantsCurrent)
                return top;
            if (top == null || top.IsHuge)
                return piece;
            // an added piece under a roof, a floor or a tree is still the one to pick, but not under anything else or what stands on it
            bool isOnPiece = piece.IsFlat && top.Floor < piece.Top + 0.5;
            return (top.IsFlat || top.IsWall || top.IsTree) && !isOnPiece ? piece : top;
        }

        // the threads of a cobweb are too thin to click on, so near one is enough
        private MapItem WebAt(Point mouse, MapItem hit)
        {
            for (int i = 0; i < 16 && hit?.IsWeb != true && !(hit != null && added.Contains(hit.Id)); i++)
            {
                double angle = i * Math.PI / 4, away = i < 8 ? 2.5 : 5;
                MapItem near = ItemAt(mouse + new Vector(Math.Cos(angle), Math.Sin(angle)) * away, false);
                if (near?.IsWeb == true)
                    return near;
            }
            return hit;
        }

        // a floor or a wall is too easy to drag along when only the map should move
        private bool CanGrab(Point mouse)
        {
            if (!CanDrag || current == null || isFollowing && view.Eye != 0)
                return false;
            bool isKeyHeld = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;
            if (!isKeyHeld && (current.IsHuge || (current.IsFlat || current.IsWall) && !IsPlacing))
                return false;
            MapItem hit = HitAt(mouse, true);
            return IsCurrent(hit) || IsPlacing && IsTwin(hit);
        }

        // a new copy is still in the same spot as what it was made from
        private bool IsTwin(MapItem item) => item != null && current != null && item.Shape == current.Shape && (PlaceOf(item) - PlaceOf(current)).Length < 0.02;

        private bool IsCurrent(MapItem item) => item != null && current != null && (item == current || item.Id != Guid.Empty && item.Id == current.Id);

        // everything at a spot on the screen, the nearest first
        private List<MapItem> AllAt(Point mouse)
        {
            MapView shown = Shown;
            Point3D from = shown.SpotOf(mouse, 0);
            Vector3D direction = shown.SpotOf(mouse, 1) - from;
            double cut = Cut, lowest = Lowest;
            MapItem picked = Picked, whole = IsPickedWhole ? picked : null;
            return Visible(shown, Pixels, Cut, Lowest, present, Boxes(), current, picked, whole, null, present.Count).Where(i => shown.Around(i.Bounds).Contains(mouse))
                .Select(i => new { Item = i, Near = i.HitBy(from, direction, n => (shown.Eye == 0 || n * shown.Scale < shown.Eye) && (i == whole || from.Y + direction.Y * n <= cut && from.Y + direction.Y * n >= lowest)) })
                .Where(h => !double.IsNaN(h.Near)).OrderByDescending(h => h.Near).Select(h => h.Item).ToList();
        }

        #endregion
    }
}
