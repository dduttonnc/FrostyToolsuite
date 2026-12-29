using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;

namespace FrostyEditor.Scenery
{
    // with perspective a dragged or clicked thing goes onto the floor that is seen under the mouse, and a wall stops it
    public partial class RoomMap
    {
        // looking along the floor a pixel further away is meters wide
        private const double FarthestAim = 150;
        private const double FarthestClick = 3000;

        // a step of stairs is no wall
        private const double StepUp = 0.35;

        // what is in the way of a dragged thing. The game's clutter isn't
        private MapItem[] solid = new MapItem[0];

        // the tables and boxes that are big enough for the dragged or clicked thing, empty at any other time
        private MapItem[] tops = new MapItem[0];
        private MapItem[] foundTops;
        private MapItem topsFor;

        // small things land on tables and shelves too
        public bool UsesTables { get; set; } = true;

        private class Aim
        {
            // how it was when the mouse took it
            public MapView View;
            public Point Mouse;
            public Point3D Held;

            // from its place to where it is held
            public Vector3D Reach;

            // how high over the floor it is held, and how far its place is from its own floor
            public double High;
            public double Over;

            // the floor it was put on last
            public double Floor;

            // how deep it is in the wall behind it
            public double Into;

            // it hangs on a wall or stands on something small, and keeps its height
            public bool IsLevel;
            public double Height;

            // held about as high as the eye, and how it was the last time
            public bool IsAtEye;
            public MapView LastView;
            public Point LastMouse;
            public Point3D LastHeld;

            public bool IsClick;
            public double Farthest => IsClick ? FarthestClick : FarthestAim;
        }

        // null while the thing only moves along like from above
        private Aim aim;
        private bool wasInSight;
        private Vector3D reach;

        private void FindSolid()
        {
            solid = present.Where(i => !i.IsPlant && !i.IsFlame && !i.IsWeb && (i.IsWide || i.IsWall || i.IsFlat)).ToArray();
            topsFor = null;
        }

        private MapItem[] FindTops() => UsesTables ? TopsForCurrent() : new MapItem[0];

        private MapItem[] TopsForCurrent()
        {
            MapItem item = current;
            if (item == null || item.IsPlant || item.IsWide || item.Bounds.SizeY > 1 || IsFurniture(item))
                return new MapItem[0];
            if (topsFor != item)
            {
                double least = item.Footprint * 0.95;
                foundTops = present.Where(i => !i.IsWide && !i.IsWall && ModelGroups.HoldsThings(i.Mesh?.Name ?? i.Name) && i.Footprint >= least).ToArray();
                topsFor = item;
            }
            return foundTops;
        }

        private static bool IsFurniture(MapItem item) => ModelGroups.Of(item.Mesh?.Name ?? item.Name) == ModelGroups.Furniture;

        // the height of the table or box it stands on, NaN when it stands on the floor
        private double TopUnder(MapItem item)
        {
            Point3D at = PlaceOf(item);
            IEnumerable<MapItem> wide = WideNear(at.X, at.Z).Where(i => ModelGroups.HoldsThings(i.Mesh?.Name ?? i.Name));
            double under = HighestAt(TopsForCurrent().Concat(wide).Where(i => i.IsOver(at.X, at.Z) && !IsCurrent(i) && !IsTwin(i)), at.X, at.Y + 0.06, at.Z);
            return at.Y - under <= 0.06 ? under : double.NaN;
        }

        private void TakeAim(Point mouse)
        {
            DropAim();
            wasInSight = false;
            if (view.Eye == 0 || current == null)
                return;
            Point3D place = PlaceOf(current) + movedBy;
            double stand = SticksToFloor ? StandsOn(place.X, place.Y, place.Z, current) : double.NaN;
            if (!double.IsNaN(stand))
            {
                // the floor code takes the floor below for one on stairs, and the game lays rugs around the feet of its chairs
                double near = SurfaceNear(place.X, place.Z, place.Y, 0.3);
                if (Math.Abs(place.Y - stand) > 0.3 && !double.IsNaN(near))
                    stand = near;
                double top = UsesTables ? TopUnder(dragged ?? current) : double.NaN;
                if (!double.IsNaN(top))
                    stand = top;
                if (stand > place.Y && stand <= place.Y + 0.1 && !added.Contains(current.Id))
                    stand = place.Y;
                tops = FindTops();
            }
            MapItem item = dragged ?? current;
            Vector3D middle = MiddleOf(item.Bounds) - PlaceOf(item);
            wasInSight = IsInSight(place) || IsSeen(place + reach);
            if (!wasInSight)
                return;
            // where the mouse has it can be behind something, like the dot in the middle
            foreach (Vector3D by in new[] { reach, middle, middle + new Vector3D(0, item.Bounds.SizeY / 2, 0) })
            {
                Point3D at = place + by;
                double floor = SurfaceNear(at.X, at.Z, stand, 1);
                if (double.IsNaN(floor))
                    floor = stand;
                aim = new Aim { View = view, Mouse = mouse, Held = at, Reach = by, High = at.Y - floor, Over = place.Y - stand, Floor = floor, IsLevel = !(place.Y - stand <= 0.5), Height = place.Y, LastView = view, LastMouse = mouse, LastHeld = at };
                aim.IsAtEye = Math.Abs(at.Y - view.EyeSpot.Y) < LeastUnderEye();
                Vector ahead = new Vector(at.X - view.EyeSpot.X, at.Z - view.EyeSpot.Z);
                if (ahead.Length > 0.01)
                    aim.Into = Math.Max(0, DepthIn(at, floor, ahead / ahead.Length, out _));
                if (SpotFor(mouse) is Point3D start && (start - place).Length <= 0.3)
                    return;
            }
            DropAim();
        }

        private void DropAim()
        {
            aim = null;
            tops = new MapItem[0];
        }

        // where a click puts the picked thing, its height is the floor's. Null over the sky, on a ceiling and where it would be out of sight
        private Point3D? ClickedSpot(Point mouse, bool countsSmall = true)
        {
            Aim before = aim;
            MapItem[] topsBefore = tops;
            tops = FindTops();
            aim = new Aim { View = view, Mouse = mouse, Held = view.SpotOf(mouse, 0), IsClick = true, Floor = view.Height };
            Point3D? spot = SpotFor(mouse);
            // something small in front of it was meant
            if (countsSmall && PictureSpot(mouse) is Point3D seen && (spot == null || (seen - view.EyeSpot).Length < (spot.Value - view.EyeSpot).Length - 0.5) && !IsSolidAt(mouse, seen))
            {
                double floor = SurfaceAt(seen.X, seen.Z, seen.Y + StepUp);
                if (IsShownFloor(seen.X, seen.Z, floor))
                    spot = new Point3D(seen.X, floor, seen.Z);
            }
            aim = before;
            tops = topsBefore;
            return spot;
        }

        private bool IsSky(Point mouse)
        {
            Vector3D way = view.SpotOf(mouse, 0) - view.EyeSpot;
            way.Normalize();
            double far = FarthestClick;
            FirstHit(view.EyeSpot, way, ref far);
            return far >= FarthestClick;
        }

        private bool IsSolidAt(Point mouse, Point3D seen)
        {
            Vector3D way = seen - view.EyeSpot;
            double far = way.Length + 0.2;
            way.Normalize();
            FirstHit(view.EyeSpot, way, ref far);
            return far < (seen - view.EyeSpot).Length + 0.2;
        }

        // the place of the picked thing for that spot of the window, null when it can't go there
        private Point3D? SpotFor(Point mouse)
        {
            if (aim.IsLevel)
                return LevelSpotFor(mouse);
            double eye = view.EyeSpot.Y, under = aim.Floor;
            Point3D? found = null;
            for (int i = 0; i < 4; i++)
            {
                // held higher than the eye it would come nearer when the mouse goes up
                double high = HeldOver(eye - under);
                if (!(SpotFrom(mouse, high, out double floor) is Point3D to))
                    break;
                found = to;
                under = floor;
                if (eye - floor < 0.3 || Math.Abs(HeldOver(eye - floor) - high) < 0.02)
                    break;
            }
            aim.Floor = under;
            return found;
        }

        private double HeldOver(double eye) => Math.Max(0, Math.Min(aim.High, eye / 2));

        // from the eye to a spot of the thing that was at this height when the mouse took it
        private bool FindWay(Point mouse, double height, out Vector3D way, out Vector ahead)
        {
            way = new Vector3D();
            ahead = new Vector();
            Point3D held = new Point3D(aim.Held.X, height, aim.Held.Z);
            if (!aim.IsClick)
            {
                if (aim.View.DepthOf(held) <= aim.View.Front)
                    return false;
                mouse += aim.View.ToScreen(held) - aim.Mouse;
            }
            way = view.SpotOf(mouse, 0) - view.EyeSpot;
            way.Normalize();
            ahead = new Vector(way.X, way.Z);
            ahead = ahead.Length > 0.01 ? ahead / ahead.Length : new Vector();
            return true;
        }

        private Point3D? SpotFrom(Point mouse, double high, out double floor)
        {
            floor = aim.Floor;
            if (!FindWay(mouse, aim.Held.Y - aim.High + high, out Vector3D way, out Vector ahead))
                return null;
            Point3D eye = view.EyeSpot;
            double far = aim.Farthest;
            MapItem hit = FirstHit(eye, way, ref far);
            FirstTop(eye, way, ref far);
            if (high > 0.01 && FootOn(eye - new Vector3D(0, high, 0), way, ahead, far, high) is Point3D foot)
            {
                floor = foot.Y;
                return PutOn(BeforeNext(foot, floor, ahead), floor, false);
            }
            if (far >= aim.Farthest)
                return null;
            Point3D at = eye + way * far;
            double tread = TreadAt(at, ahead, StepUp);
            if (tread < eye.Y)
            {
                floor = tread;
                return PutOn(BeforeNext(at, floor, ahead), floor, false);
            }
            if (!(BeforeWall(hit, way, ahead, far) is Point3D before))
                return null;
            // a ledge that hides it isn't meant
            double limit = at.Y + 0.1;
            for (int i = 0; i < 4; i++)
            {
                floor = SurfaceAt(before.X, before.Z, limit);
                if (!IsShownFloor(before.X, before.Z, floor))
                    return null;
                if (PutOn(before, floor, true) is Point3D place)
                    return place;
                limit = floor - 0.5;
            }
            return null;
        }

        // at the height of the eye a pixel would be far too many meters, so a thing held there goes along a height below it
        private double LeastUnderEye() => Math.Max(0.5, new Vector(aim.Held.X - aim.View.EyeSpot.X, aim.Held.Z - aim.View.EyeSpot.Z).Length * MapView.NearlyLevel);

        private Point3D? LevelSpotFor(Point mouse)
        {
            Point3D eye = view.EyeSpot;
            bool isAtEye = Math.Abs(aim.Held.Y - eye.Y) < LeastUnderEye() * (aim.IsAtEye ? 1.2 : 1);
            if (isAtEye != aim.IsAtEye)
            {
                // the other height would mean another spot, so it goes on from where it was
                aim.IsAtEye = isAtEye;
                aim.View = aim.LastView;
                aim.Mouse = aim.LastMouse;
                aim.Held = aim.LastHeld;
            }
            Point3D? held = null, place = null;
            double height = isAtEye ? eye.Y - LeastUnderEye() : aim.Held.Y;
            if (FindWay(mouse, height, out Vector3D way, out Vector ahead))
            {
                double far = Math.Abs(way.Y) > 0.001 ? (height - eye.Y) / way.Y : -1;
                if (far > 0 && far < FarthestAim)
                {
                    held = eye + way * far;
                    place = PutOn(BeforeNext(held.Value, aim.Floor, ahead), aim.Floor, true);
                }
            }
            if (place == null && FindWay(mouse, aim.Held.Y, out way, out ahead))
            {
                double wall = FarthestAim;
                MapItem hit = FirstHit(eye, way, ref wall);
                held = wall < FarthestAim ? BeforeWall(hit, way, ahead, wall) : null;
                if (held != null)
                    place = PutOn(held.Value, aim.Floor, true);
            }
            if (place != null)
            {
                aim.LastView = view;
                aim.LastMouse = mouse;
                aim.LastHeld = new Point3D(held.Value.X, aim.Held.Y, held.Value.Z);
            }
            return place;
        }

        // as near to a wall as the thing fits, null under a ceiling
        private Point3D? BeforeWall(MapItem hit, Vector3D way, Vector ahead, double far)
        {
            Point3D eye = view.EyeSpot, at = eye + way * far;
            Vector3D normal = NormalAt(hit, eye, way, far);
            if (normal.Y < -0.6)
                return null;
            Vector off = new Vector(normal.X, normal.Z);
            off = off.Length > 0.4 ? off / off.Length : -ahead;
            off *= Math.Max(0, ReachTo(-off) - aim.Into) + 0.02;
            at += new Vector3D(off.X, 0, off.Y);
            return new Vector(at.X - eye.X, at.Z - eye.Z) * ahead < 0.5 ? (Point3D?)null : at;
        }

        // how far the picked thing goes from where it is held
        private double ReachTo(Vector way)
        {
            MapItem item = dragged ?? current;
            if (item == null)
                return 0;
            Point3D from = PlaceOf(item) + aim.Reach;
            return Math.Max(0, item.Outline.Max(p => way * (p - new Point(from.X, from.Z))));
        }

        // still on the floor, but so near to a wall that the thing would go into it
        private Point3D BeforeNext(Point3D held, double floor, Vector ahead)
        {
            double deep = DepthIn(held, floor, ahead, out Vector off) - aim.Into;
            Point3D eye = view.EyeSpot, to = held + new Vector3D(off.X, 0, off.Y) * deep;
            return deep > 0 && new Vector(to.X - eye.X, to.Z - eye.Z) * ahead >= 0.5 ? to : held;
        }

        // how deep the picked thing would be in the wall behind that spot, and the way out of it
        private double DepthIn(Point3D held, double floor, Vector ahead, out Vector off)
        {
            const double Back = 0.1;
            off = new Vector();
            MapItem item = dragged ?? current;
            // a wall is there to touch others, and a click says exactly where
            if (item == null || item.IsWall || aim.IsClick)
                return 0;
            double height = aim.IsLevel ? aim.Height + MiddleOf(item.Bounds).Y - PlaceOf(item).Y : floor + Math.Max(StepUp + 0.05, item.Bounds.SizeY / 2);
            Vector3D way = new Vector3D(ahead.X, 0, ahead.Y);
            Point3D from = new Point3D(held.X, height, held.Z) - way * Back;
            double limit = ReachTo(ahead) * 2 + Back, far = limit;
            MapItem hit = FirstHit(from, way, ref far);
            if (hit == null || far >= limit)
                return 0;
            Vector3D normal = NormalAt(hit, from, way, far);
            off = new Vector(normal.X, normal.Z);
            off = off.Length > 0.4 ? off / off.Length : -ahead;
            return ReachTo(-off) + 0.02 + (far - Back) * (ahead * off);
        }

        // the floor its foot comes to while the spot it is held at can be seen. Behind a table there are two, then the nearer one to where it is
        private Point3D? FootOn(Point3D from, Vector3D way, Vector ahead, double far, double high)
        {
            Point3D? best = null;
            Point3D last = PlaceOf(current) + movedBy + aim.Reach;
            double nearest = double.MaxValue;
            foreach (double hit in AllHits(from, way, far))
            {
                Point3D at = from + way * hit;
                double tread = TreadAt(at, ahead, Math.Min(StepUp, high));
                if (double.IsNaN(tread))
                    continue;
                Point3D foot = new Point3D(at.X, tread, at.Z);
                double away = (foot + new Vector3D(0, aim.High, 0) - last).Length;
                if (away >= nearest)
                    continue;
                nearest = away;
                best = foot;
            }
            return best;
        }

        // the place for a held spot over a floor. Null when it would be out of sight there
        private Point3D? PutOn(Point3D held, double floor, bool isMoved)
        {
            if (aim.IsClick)
                return isMoved && !IsInSight(new Point3D(held.X, floor, held.Z)) ? (Point3D?)null : new Point3D(held.X, floor, held.Z);
            Point3D from = PlaceOf(current);
            double x = held.X - aim.Reach.X, z = held.Z - aim.Reach.Z, toX = Placed(from.X, x - from.X), toZ = Placed(from.Z, z - from.Z), aside = new Vector(aim.Reach.X, aim.Reach.Z).Length;
            double by = new Vector(toX - x, toZ - z).Length, under = aim.IsLevel ? floor : SurfaceNear(toX, toZ, floor, 0.6 + aside + by);
            Point3D to = new Point3D(toX, aim.IsLevel ? aim.Height : (double.IsNaN(under) ? floor : under) + aim.Over, toZ);
            return (isMoved || by > 0.3) && !IsInSight(to) ? (Point3D?)null : to;
        }

        // whether the picked thing could be seen at a place
        private bool IsInSight(Point3D place)
        {
            if (current == null)
                return true;
            MapItem item = dragged ?? current;
            Rect3D box = Rect3D.Offset(item.Bounds, place - PlaceOf(item));
            Point3D middle = MiddleOf(box);
            return IsSeen(middle) || IsSeen(new Point3D(middle.X, box.Y + box.SizeY, middle.Z)) || aim != null && !aim.IsClick && IsSeen(place + aim.Reach);
        }

        private bool IsSeen(Point3D spot)
        {
            Vector3D way = spot - view.EyeSpot;
            double far = way.Length - 0.1, first = far;
            if (far <= 0)
                return true;
            way.Normalize();
            FirstHit(view.EyeSpot, way, ref first);
            return first >= far;
        }

        // the first thing on the way, and how far it is. Null for the ground too
        private MapItem FirstHit(Point3D from, Vector3D way, ref double far)
        {
            MapItem hit = null;
            Func<double, bool> isShown = ShownOn(from, way);
            foreach (MapItem item in solid)
            {
                if (!Crosses(item.Bounds, from, way, far) || IsCurrent(item) || IsTwin(item))
                    continue;
                double at = -item.HitBy(from, -way, isShown);
                if (!(at < far))
                    continue;
                far = at;
                hit = item;
            }
            double ground = GroundOn(from, way, far);
            if (!(ground < far))
                return hit;
            far = ground;
            return null;
        }

        // the top of a table or a shelf that comes before it. Nothing stops at the sides of one
        private void FirstTop(Point3D from, Vector3D way, ref double far)
        {
            Func<double, bool> isShown = ShownOn(from, way);
            foreach (MapItem item in tops)
            {
                if (!Crosses(item.Bounds, from, way, far) || IsCurrent(item) || IsTwin(item))
                    continue;
                double at = -item.HitBy(from, -way, isShown);
                if (at < far && IsLevelAt(item, from + way * at))
                    far = at;
            }
        }

        private static bool IsLevelAt(MapItem item, Point3D at)
        {
            bool IsThere(double x, double z) => Math.Abs(item.HeightAt(at.X + x, at.Z + z, at.Y + 0.03) - at.Y) <= 0.03;
            return IsThere(0, 0) && (IsThere(0.04, 0) || IsThere(-0.04, 0)) && (IsThere(0, 0.04) || IsThere(0, -0.04));
        }

        // for looking back along a line: what is on the shown floor
        private Func<double, bool> ShownOn(Point3D from, Vector3D way)
        {
            double cut = Cut, lowest = Lowest;
            return back => back < -0.05 && from.Y - way.Y * back <= cut && from.Y - way.Y * back >= lowest;
        }

        // every spot where a line goes through something to stand on
        private List<double> AllHits(Point3D from, Vector3D way, double far)
        {
            double cut = Cut, lowest = Lowest, last = 0;
            bool IsShown(double back) => back < -last - 0.02 && from.Y - way.Y * back <= cut && from.Y - way.Y * back >= lowest;
            Func<double, bool> isShown = IsShown;
            List<double> hits = new List<double>();
            foreach (MapItem item in solid.Where(i => i.IsWide).Concat(tops))
            {
                if (!Crosses(item.Bounds, from, way, far) || IsCurrent(item) || IsTwin(item))
                    continue;
                last = 0;
                while ((last = -item.HitBy(from, -way, isShown)) < far)
                    hits.Add(last);
            }
            double ground = GroundOn(from, way, far);
            if (!double.IsNaN(ground))
                hits.Add(ground);
            return hits;
        }

        private static bool Crosses(Rect3D box, Point3D from, Vector3D way, double far)
        {
            double near = 0;
            return Crosses(box.X, box.SizeX, from.X, way.X, ref near, ref far) && Crosses(box.Y, box.SizeY, from.Y, way.Y, ref near, ref far) && Crosses(box.Z, box.SizeZ, from.Z, way.Z, ref near, ref far);
        }

        private static bool Crosses(double low, double size, double from, double way, ref double near, ref double far)
        {
            if (Math.Abs(way) < 1e-9)
                return from >= low && from <= low + size;
            double a = (low - from) / way, b = (low + size - from) / way;
            near = Math.Max(near, Math.Min(a, b));
            far = Math.Min(far, Math.Max(a, b));
            return near <= far;
        }

        // where a line goes down into the ground, NaN when it doesn't. From below the ground isn't there, and over the shown floor neither
        private double GroundOn(Point3D from, Vector3D way, double far)
        {
            double cut = Cut, last = 0;
            bool? IsOver(double by)
            {
                double y = from.Y + way.Y * by, height = GroundAt(from.X + way.X * by, from.Z + way.Z * by);
                return double.IsNaN(height) ? (bool?)null : y > height || height > cut;
            }
            bool wasOver = IsOver(0) == true;
            for (double at = 0; at < far;)
            {
                at = Math.Min(far, at + Math.Max(0.5, at / 50));
                bool? isOver = IsOver(at);
                if (wasOver && isOver == false)
                {
                    for (int i = 0; i < 10; i++)
                    {
                        double middle = (last + at) / 2;
                        if (IsOver(middle) == true)
                            last = middle;
                        else
                            at = middle;
                    }
                    return at;
                }
                wasOver = isOver == true;
                last = at;
            }
            return double.NaN;
        }

        // what can be stood on at a spot, stairs and floors that are one model with the walls too
        private double SurfaceAt(double x, double z, double limit)
        {
            limit = Math.Min(limit, Cut);
            double built = HighestAt(WideNear(x, z).Concat(tops).Where(i => i.Floor <= limit && !i.IsPlant && !i.IsWeb && !i.IsFlame && i.IsOver(x, z) && !IsCurrent(i) && !IsTwin(i)), x, limit, z), outside = GroundAt(x, z);
            return outside <= limit && !(outside <= built) ? outside : built;
        }

        // the one that is nearest to a height, NaN when it is further away
        private double SurfaceNear(double x, double z, double y, double most)
        {
            double under = SurfaceAt(x, z, y + 0.1), near = under;
            for (double over = y - under <= 0.1 ? double.NaN : SurfaceAt(x, z, y + most); over > y + 0.1; over = SurfaceAt(x, z, over - 0.02))
            {
                if (!(over - y >= y - under))
                    near = over;
            }
            return Math.Abs(near - y) <= most ? near : double.NaN;
        }

        // what one stands on where a line comes down, or up a step from there. NaN when it is too steep
        private double TreadAt(Point3D at, Vector ahead, double step)
        {
            double On(double by, double y) => SurfaceAt(at.X + ahead.X * by, at.Z + ahead.Y * by, y);
            double here = On(0, at.Y + 0.05);
            if (Math.Abs(here - at.Y) <= 0.05 && (Math.Abs(On(0.1, here + 0.12) - here) <= 0.12 || Math.Abs(On(-0.1, here + 0.12) - here) <= 0.12))
                return here;
            double next = On(0.03, at.Y + step);
            return next >= at.Y && Math.Abs(On(0.13, next + 0.12) - next) <= 0.12 ? next : double.NaN;
        }

        // which way a wall looks. When it can't be told it looks at the eye
        private Vector3D NormalAt(MapItem hit, Point3D eye, Vector3D way, double far)
        {
            Vector3D right = Vector3D.CrossProduct(way, new Vector3D(0, 1, 0));
            if (right.Length < 0.01)
                return -way;
            right.Normalize();
            Vector3D up = Vector3D.CrossProduct(right, way);
            Vector3D? To(Vector3D side)
            {
                foreach (double by in new[] { 0.01, -0.01 })
                {
                    Vector3D other = way + side * by;
                    double at = hit != null ? -hit.HitBy(eye, -other, ShownOn(eye, other)) : GroundOn(eye, other, far * 2);
                    Vector3D along = (other * at - way * far) / by;
                    if (along.Length < far * 5)
                        return along;
                }
                return null;
            }
            if (!(To(right) is Vector3D a && To(up) is Vector3D b))
                return -way;
            Vector3D normal = Vector3D.CrossProduct(a, b);
            if (normal.Length == 0)
                return -way;
            normal.Normalize();
            return Vector3D.DotProduct(normal, way) > 0 ? -normal : normal;
        }
    }
}
