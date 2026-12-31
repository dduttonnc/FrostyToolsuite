using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;

namespace FrostyEditor.Scenery
{
    // new things that go along with the mouse, and a picked one that comes to the camera or goes to another floor
    public partial class RoomMap
    {
        // so much air has to be over a floor
        private const double Headroom = 1.8;

        // Skyhold is built in steps of this
        private const double FloorStep = 4;

        private bool isFollowing;

        // the picked thing goes along with the mouse until a click puts it down
        public bool IsFollowing
        {
            get => isFollowing;
            set
            {
                if (isFollowing == value)
                    return;
                isFollowing = value;
                hovered = Handle.None;
                // back to where it waits
                if (!value)
                    MoveBy(new Vector3D());
                InvalidateVisual();
            }
        }

        // false where it can't go, it stays at the last spot then
        private bool Follow(Point mouse)
        {
            if (!(ClickedSpot(mouse, false) is Point3D spot))
                return false;
            Vector3D by = PlaceAt(current, spot, true) - PlaceOf(current);
            if (by != movedBy)
                MoveBy(by);
            return true;
        }

        private void FollowMouse(Point mouse)
        {
            if (isFollowing && current != null && view.Eye != 0 && !IsMouseCaptured && !IsRaising && IsMouseOver)
                Follow(mouse);
        }

        // the place of an item with its middle over a spot of the floor
        public static Point3D PlaceAt(MapItem item, Point3D spot) => item == null ? Rounded(spot) : PlaceAt(item, spot, item.IsPlant || IsNearPlace(item) && !IsUnderPlace(item, item.Place.OffsetY) ? item.Place.OffsetY : item.Floor);

        private Point3D PlaceAt(MapItem item, Point3D spot, bool isNew) => isNew ? PlaceAt(item, spot) : PlaceAt(item, spot, StandOf(item));

        private static Point3D PlaceAt(MapItem item, Point3D spot, double stand)
        {
            Point3D at = PlaceOf(item), middle = MiddleOf(item.Bounds);
            // the middle of a tree isn't where it grows
            Vector3D off = item.IsPlant ? new Vector3D() : at - middle;
            return Rounded(new Point3D(spot.X + off.X, spot.Y + at.Y - stand, spot.Z + off.Z));
        }

        private static Point3D Rounded(Point3D at) => new Point3D(Math.Round(at.X, 2), Math.Round(at.Y, 3), Math.Round(at.Z, 2));

        // beams and the castle's outer walls go down from their place, on a floor nothing of them would be seen
        private static bool IsUnderPlace(MapItem item, double floor) => !item.IsFlat && item.Top < floor + 0.3 && item.Floor < floor - 0.3;

        // the height at an item that belongs on a floor. One that hung or stood on something goes onto the floor itself
        private double StandOf(MapItem item)
        {
            Point3D at = PlaceOf(item);
            if (item.IsPlant)
                return at.Y;
            double top = TopUnder(item), stand = StandsOn(at.X, at.Y, at.Z, item);
            if (!double.IsNaN(top) && NearestTo(at.Y, top, stand) == top)
                return top;
            return IsNearPlace(item) && at.Y - stand <= 0.5 && !IsUnderPlace(item, stand) ? stand : item.Floor + SunkDepth();
        }

        // where an item goes so that it stands in front of the camera and is well in view. Null when there is no floor
        public Point3D? PlaceInFront(MapItem item, bool isNew)
        {
            if (items.Count == 0 || view.Scale == 0 || item == null)
                return null;
            if (view.Eye == 0)
            {
                Point at = SpotAt(new Point(ActualWidth / 2, ActualHeight / 2)) ?? view.Center;
                double floor = ShownFloorAt(at.X, at.Y);
                return double.IsNaN(floor) ? (Point3D?)null : PlaceAt(item, new Point3D(at.X, floor, at.Y), isNew);
            }
            MapItem was = current, wasDragged = dragged;
            current = item;
            dragged = null;
            try
            {
                return FloorInFront(new Vector(item.Bounds.SizeX, item.Bounds.SizeZ).Length / 2) is Point3D spot ? PlaceAt(item, spot, isNew) : (Point3D?)null;
            }
            finally
            {
                current = was;
                dragged = wasDragged;
            }
        }

        private Point3D? FloorInFront(double around)
        {
            Point3D eye = view.EyeSpot;
            double AwayOf(Point3D spot) => new Vector(spot.X - eye.X, spot.Z - eye.Z).Length;
            double least = Math.Max(2, around * 1.5 + 1), most = Math.Max(10, around * 4);
            // from the middle of the picture down to its lower edge
            List<Point3D> seen = new[] { 0.5, 0.58, 0.66, 0.74, 0.82, 0.9 }.Select(y => ClickedSpot(new Point(ActualWidth / 2, ActualHeight * y), false)).OfType<Point3D>().ToList();
            List<Point3D> fits = seen.Where(s => AwayOf(s) >= least || view.Tilt < 45).ToList();
            if (fits.Count != 0)
            {
                // from high up everything is far away, then what the camera looks at
                double nearest = fits.Min(s => (s - eye).Length);
                return fits.First(s => (s - eye).Length <= Math.Max(most, nearest * 1.3));
            }
            if (seen.Count != 0)
                return seen.OrderByDescending(AwayOf).First();
            Vector ahead = MapView.Turn(new Vector(0, -1), -view.Angle);
            foreach (double away in new[] { least, least / 2, 0 })
            {
                Point at = new Point(eye.X, eye.Z) + ahead * away;
                double floor = SurfaceAt(at.X, at.Y, eye.Y);
                if (IsShownFloor(at.X, at.Y, floor) && (away == 0 || IsSeen(new Point3D(at.X, floor + 0.2, at.Y))))
                    return new Point3D(at.X, floor, at.Y);
            }
            return null;
        }

        // the picked thing comes to the camera
        public void BringHere()
        {
            if (current == null || IsMouseCaptured)
                return;
            FinishRaise();
            if (!CanDrag)
            {
                DragRefused?.Invoke();
                return;
            }
            if (!(PlaceInFront(current, isFollowing) is Point3D place))
                Say("There is no floor in front of you to put it on.");
            else if ((place - PlaceOf(current)).Length >= 0.02)
                Dropped?.Invoke(place, 0);
        }

        // where Home and End took the picked thing. The other one takes it back to the very same spot
        private readonly Stack<(Point3D From, Point3D To)> floorSteps = new Stack<(Point3D, Point3D)>();

        // to the next floor over or under it, or as far as one mostly is in the castle when it doesn't stick to them
        public void ChangeFloor(bool isUp)
        {
            if (current == null || IsMouseCaptured)
                return;
            if (!CanDrag)
            {
                DragRefused?.Invoke();
                return;
            }
            Point3D at = PlaceOf(dragged ?? current);
            if (!SticksToFloor || floorSteps.Count != 0 && (at - floorSteps.Peek().To).Length > 0.002)
                floorSteps.Clear();
            bool isBack = floorSteps.Count != 0 && floorSteps.Peek().From.Y > at.Y == isUp;
            double by = isBack ? floorSteps.Peek().From.Y - at.Y : SticksToFloor ? ToNextFloor(dragged ?? current, isUp) : isUp ? FloorStep : -FloorStep;
            if (double.IsNaN(by))
            {
                Say(string.Format(CultureInfo.InvariantCulture, "There is no floor {0} it here. With Stick to Floor off it goes {1} {2} m.", isUp ? "over" : "under", isUp ? "up" : "down", FloorStep));
                return;
            }
            Raise(by, 0);
            MapItem now = dragged ?? current;
            if (isBack)
                floorSteps.Pop();
            else if (SticksToFloor)
                floorSteps.Push((at, PlaceOf(now)));
            ShowLayerOf(now.Place.OffsetX, now.Place.OffsetY, now.Place.OffsetZ);
            bool isSeen = view.Eye == 0 || view.DepthOf(MiddleOf(now.Bounds)) > view.Front && new Rect(RenderSize).Contains(view.ToScreen(MiddleOf(now.Bounds))) && IsInSight(PlaceOf(now));
            Say(string.Format(CultureInfo.InvariantCulture, "{0} {1:0.##} m.{2}", isUp ? "Up" : "Down", Math.Abs(by), isSeen ? "" : hasUnrealControls ? " Press F to go there." : " Go There in its right click menu takes you to it."));
        }

        // how far up or down, NaN when there is none
        private double ToNextFloor(MapItem item, bool isUp)
        {
            const double Sunk = 0.5, Same = 0.15;
            double stand = StandOf(item);
            // under the ground it isn't on it
            if (stand > PlaceOf(item).Y + Sunk && SunkDepth() == 0)
                stand = item.Floor;
            List<double> floors = FloorsNear(item);
            // one that is a little deeper than its floor stays so
            List<double> own = floors.Where(f => f >= stand - Same && f <= stand + Sunk).OrderBy(f => Math.Abs(f - stand)).ToList();
            double from = own.Count != 0 ? own[0] : stand, least = own.Count != 0 ? Headroom : Same;
            return (isUp ? floors.Where(f => f >= from + least).DefaultIfEmpty(double.NaN).Min() : floors.Where(f => f <= from - least).DefaultIfEmpty(double.NaN).Max()) - from;
        }

        // the heights where a meter of level floor is close by, so also for a wall at the edge of one. No tables, stairs, beams, ledges or roofs
        private List<double> FloorsNear(MapItem item)
        {
            const double Step = 0.5, Level = 0.1;
            int reach = (int)Math.Ceiling(Math.Min(4, Math.Max(item.Bounds.SizeX, item.Bounds.SizeZ) / 2) / Step) + 2, size = reach * 2 + 1;
            Point3D middle = MiddleOf(item.Bounds);
            Point spot = IsNearPlace(item) ? new Point(item.Place.OffsetX, item.Place.OffsetZ) : new Point(middle.X, middle.Z);
            Rect around = new Rect(spot.X - reach * Step, spot.Y - reach * Step, reach * Step * 2, reach * Step * 2);
            List<(MapItem Item, bool IsFloor)> near = new[] { around.TopLeft, around.TopRight, around.BottomLeft, around.BottomRight }.SelectMany(c => WideNear(c.X, c.Y)).Distinct()
                .Where(i => around.IntersectsWith(new Rect(i.Bounds.X, i.Bounds.Z, i.Bounds.SizeX, i.Bounds.SizeZ)) && IsBuilt(i) && !IsCurrent(i) && !IsTwin(i)).Select(i => (i, IsFloorModel(i))).ToList();
            List<double>[,] at = new List<double>[size, size];
            for (int i = 0; i < size; i++)
            {
                for (int j = 0; j < size; j++)
                    at[i, j] = FloorsAt(near, around.X + i * Step, around.Y + j * Step);
            }
            List<double> floors = new List<double>();
            for (int i = 1; i < size - 1; i++)
            {
                for (int j = 1; j < size - 1; j++)
                    floors.AddRange(at[i, j].Where(f => Enumerable.Range(0, 9).All(n => at[i - 1 + n / 3, j - 1 + n % 3].Any(o => Math.Abs(o - f) <= Level))).Select(f => Math.Round(f, 2)));
            }
            // slabs that lie a little higher or lower than the ones beside them are the same floor, it is where most are
            List<double> all = new List<double>();
            foreach (IGrouping<double, double> floor in floors.GroupBy(f => f).OrderByDescending(f => f.Count()).ThenBy(f => f.Key))
            {
                if (!all.Any(f => Math.Abs(f - floor.Key) <= Level * 2))
                    all.Add(floor.Key);
            }
            return all;
        }

        // those with room to stand
        private List<double> FloorsAt(List<(MapItem Item, bool IsFloor)> near, double x, double z)
        {
            List<(double Height, bool IsFloor)> found = new List<(double, bool)>();
            foreach ((MapItem item, bool isFloor) in near.Where(n => n.Item.IsOver(x, z)))
            {
                foreach ((double height, bool isUp) in item.SurfacesAt(x, z))
                    found.Add((height, isFloor && isUp));
            }
            double ground = GroundAt(x, z);
            if (!double.IsNaN(ground))
                found.Add((ground, true));
            return found.Where(f => f.IsFloor && !found.Any(o => o.Height > f.Height + 0.05 && o.Height < f.Height + Headroom)).Select(f => f.Height).ToList();
        }

        // parts of buildings and rocks, not what stands and lies around
        private static bool IsBuilt(MapItem item) => !item.IsPlant && !item.IsWeb && !item.IsFlame && !item.IsHelper && !new[] { "/props/", "/decals/" }.Any(p => item.Mesh?.Name.IndexOf(p, StringComparison.OrdinalIgnoreCase) > 0);

        // the start of a name says what a part of a building is
        private static bool IsFloorModel(MapItem item)
        {
            bool Has(string part) => (item.Mesh?.Name ?? item.Name).IndexOf(part, StringComparison.OrdinalIgnoreCase) != -1;
            return item.IsLand || !new[] { "0cc_", "9cc_", "4ss_", "9ss_" }.Any(s => item.Name.StartsWith(s, StringComparison.OrdinalIgnoreCase)) && !new[] { "roof", "ceil", "stair", "rubble", "ruined_", "/nature/" }.Any(Has);
        }

        private IEnumerable<MapItem> WideNear(double x, double z) => wide.TryGetValue((CellOf(x), CellOf(z)), out List<MapItem> there) ? there.Concat(vast) : vast;
    }
}
