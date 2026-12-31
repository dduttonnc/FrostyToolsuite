using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace FrostyEditor.Scenery
{
    public enum MapTool
    {
        Pick,
        Move,
        Turn,
        Resize
    }

    // what a drag at the handles does to a thing
    public class PlaceChange
    {
        private static readonly Vector3D Same = new Vector3D(1, 1, 1);

        public Vector3D Way { get; set; }

        // for turning and resizing, this spot stays where it is
        public Point3D Around { get; set; }
        public Vector3D Axis { get; set; }
        public double Degrees { get; set; }

        // how many times as big, along its own axes
        public Vector3D Growth { get; set; } = Same;

        public bool IsNothing => Way.LengthSquared == 0 && Degrees == 0 && Growth == Same;

        public Matrix3D Apply(Matrix3D place)
        {
            if (Growth != Same && place.HasInverse)
            {
                Matrix3D back = place, grown = Matrix3D.Identity;
                back.Invert();
                grown.Scale(Growth);
                grown.Append(place);
                grown.Translate(Around - grown.Transform(back.Transform(Around)));
                place = grown;
            }
            if (Degrees != 0)
                place.RotateAt(new Quaternion(Axis, Degrees), Around);
            place.Translate(Way);
            return place;
        }

        public PieceTransform Apply(PieceTransform old)
        {
            Matrix3D from = old.ToMatrix(), to = Apply(from);
            Triple at = new Triple(Moved(old.Position.X, to.OffsetX - from.OffsetX), Moved(old.Position.Y, to.OffsetY - from.OffsetY), Moved(old.Position.Z, to.OffsetZ - from.OffsetZ));
            PieceTransform changed = (Degrees != 0 ? old.TurnedBy(Axis, Degrees) : old).At(at);
            if (Growth != Same)
                changed.Size = new Triple((float)Math.Round(old.Size.X * Growth.X, 4), (float)Math.Round(old.Size.Y * Growth.Y, 4), (float)Math.Round(old.Size.Z * Growth.Z, 4));
            return changed;
        }

        private static float Moved(float from, double by) => Math.Abs(by) < 0.0005 ? from : (float)Math.Round(from + by, 3);
    }

    // the controls of the Unreal Editor: handles on the picked thing, and its keys
    public partial class RoomMap
    {
        // the axes a drag goes along
        [Flags]
        private enum Handle
        {
            None = 0,
            X = 1,
            Y = 2,
            Z = 4,
            All = 7
        }

        private class Grip
        {
            public Handle Of;

            // one is the dot in the middle, two an arrow, more of them a part of a ring or the corners of a square
            public Point[] Points;
            public bool IsSquare;

            // the far side of a ring, nothing to take hold of
            public bool IsFar;
        }

        // in units of the window
        private const double HandleLength = 90;

        // how much of an axis is still seen when it points at the eye
        private const double ShortestHandle = 15;

        private static readonly string[] AxisNames = { "X", "Y", "Z" };
        private static readonly Brush[] AxisFills = { Frozen(0xF2, 0x55, 0x55), Frozen(0x7F, 0xD1, 0x4A), Frozen(0x4F, 0x9D, 0xFF) };
        private static readonly Brush LitFill = Frozen(0xFF, 0xE0, 0x3C), HandleEdge = Frozen(0x12, 0x15, 0x1C, 0xA0);
        private static readonly Pen EdgeLine = Thick(HandleEdge, 5.5), LitLine = Thick(LitFill, 3), DotLine = Thick(HandleEdge, 1.5), EndLine = Thick(HandleEdge, 3), MarkLine = Thick(Frozen(0xF0, 0xBE, 0x4A), 2.5);
        private static readonly Pen[] AxisLines = AxisFills.Select(f => Thick(f, 2.5)).ToArray(), FarLines = AxisFills.Select(f => Thick(Faint(f), 1)).ToArray();

        private const string UnrealKeys = "Right button: look around, with WASD, Q, E: fly   W, E, R: move, turn, resize   Alt + drag an arrow: copy   Home, End: up or down a floor   F: center on the picked thing";
        private const string UnrealHelpKeys = "Right button\n   with W A S D, Q, E\n   with the mouse wheel\nMouse wheel\nLeft drag\nAlt + left drag\nClick\nW, E, R\nCtrl + `\nAlt, then drag an arrow\nF\nShift + F\nHome, End\nDelete\n\nCtrl + 1 to 9, then 1 to 9\nEscape";
        private const string UnrealHelpWords = "Look around\nFly\nFly faster or slower\nCloser or farther away\nSlide the map\nTurn around the picked thing\nPick a thing\nMove, turn or resize it\nAlong the world or along itself\nDrag a copy of it\nCenter on the picked thing\nBring it to you\nUp or down a floor\nHide an original,\ndelete a copy or added one\nSave this view, come back to it\nLet go of it";
        private const string HandleKeys = "Arrow, square, dot\nShift while you drag\nAlt when you start\nX\nEscape\nHome, End, afterwards\nF, afterwards";
        private const string HandleWords = "One way, two ways, over the floor\nThe camera comes along\nDrags a copy, the old one stays\nSteps on or off\nPut it back where it was\nUp or down a floor\nCenter on the picked thing";

        private bool hasUnrealControls;
        private MapTool tool = MapTool.Move;
        private bool usesOwnAxes;
        private Handle handle, hovered;

        // what the drag does so far, null before it began
        private PlaceChange change;
        private bool isCopying;

        // where the drag began. Again from there when the camera starts or stops to come along
        private Point3D handleSpot;
        private Vector3D[] handleAxes;
        private MapView viewFrom;
        private Point mouseFrom;
        private Vector3D wayFrom, way;
        private bool isFollowed;

        // the hidden mouse can go on forever
        private bool isEndless;

        private double turned, turnedTo;

        // the left button turns the view around something, not the right one
        private bool isOrbiting;
        private Point pivotAt;
        private MouseButton dragButton = MouseButton.Left;
        private bool wasAltUsed;

        public event Action<MapTool> ToolChanged;

        // the picked thing, or a copy of it, was changed with the handles
        public event Action<Func<PieceTransform, PieceTransform>, bool> Reshaped;
        public event Action RemoveAsked;
        public event Action SnapAsked;
        public event Action AxesAsked;

        // faster or slower by one step
        public event Action<int> SpeedAsked;

        public bool HasUnrealControls
        {
            get => hasUnrealControls;
            set
            {
                CancelMove();
                hasUnrealControls = value;
                hovered = Handle.None;
                keptKeys.Of = keptHelp.Of = null;
                InvalidateVisual();
            }
        }

        public MapTool Tool
        {
            get => tool;
            set
            {
                if (tool == value || IsMouseCaptured)
                    return;
                tool = value;
                hovered = Handle.None;
                ToolChanged?.Invoke(value);
                InvalidateVisual();
            }
        }

        // the handles lie along the thing, not along the level
        public bool UsesOwnAxes
        {
            get => usesOwnAxes;
            set
            {
                usesOwnAxes = value;
                InvalidateVisual();
            }
        }

        // whether drags go in steps, and how big they are: meters, degrees and the size
        public bool IsSnapping { get; set; }
        public double MoveSnap { get; set; } = 0.1;
        public double TurnSnap { get; set; } = 10;
        public double SizeSnap { get; set; } = 0.25;

        public bool CanCopy { get; set; }

        private bool ShowsHandles => hasUnrealControls && !isFollowing && tool != MapTool.Pick && CanDrag && current != null && Picked != null;

        private static Pen Thick(Brush brush, double width)
        {
            Pen pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            pen.Freeze();
            return pen;
        }

        private static Brush Faint(Brush of)
        {
            Color color = ((SolidColorBrush)of).Color;
            return Frozen(color.R, color.G, color.B, 0x60);
        }

        #region -- Handles --

        // some models are far away from their own middle
        private static Point3D HandleSpotOf(MapItem item)
        {
            return IsNearPlace(item) ? PlaceOf(item) : MiddleOf(item.Bounds);
        }

        private static bool IsNearPlace(MapItem item)
        {
            Point3D at = PlaceOf(item);
            Rect3D box = item.Bounds;
            double reach = Math.Max(1, Math.Max(box.SizeX, Math.Max(box.SizeY, box.SizeZ)) / 2);
            return Math.Max(Past(at.X, box.X, box.SizeX), Math.Max(Past(at.Y, box.Y, box.SizeY), Past(at.Z, box.Z, box.SizeZ))) <= reach;
        }

        private static Point3D MiddleOf(Rect3D box) => box.Location + new Vector3D(box.SizeX / 2, box.SizeY / 2, box.SizeZ / 2);

        private static Vector3D[] OwnAxes(Matrix3D place) => new[] { new Vector3D(place.M11, place.M12, place.M13), new Vector3D(place.M21, place.M22, place.M23), new Vector3D(place.M31, place.M32, place.M33) };

        // a thing can only be bigger along its own axes
        private Vector3D[] AxesOf(MapItem item)
        {
            Vector3D[] axes = { new Vector3D(1, 0, 0), new Vector3D(0, 1, 0), new Vector3D(0, 0, 1) };
            if (tool != MapTool.Resize && !usesOwnAxes)
                return axes;
            Vector3D[] own = OwnAxes(item.Place);
            for (int i = 0; i < 3; i++)
            {
                if (own[i].Length < 1e-6)
                    continue;
                own[i].Normalize();
                axes[i] = own[i];
            }
            return axes;
        }

        // as long as the handles look
        private static double MetersOf(MapView of, Point3D spot) => HandleLength * of.DepthOf(spot) / of.Scale;

        private static Vector3D ToEye(MapView of, Point3D spot)
        {
            Point at = of.ToScreen(spot);
            Vector3D way = of.Eye != 0 ? of.EyeSpot - spot : of.SpotOf(at, 1) - of.SpotOf(at, 0);
            way.Normalize();
            return way;
        }

        private List<Grip> GripsOf(MapView of, Point3D spot, Vector3D[] axes)
        {
            List<Grip> grips = new List<Grip>();
            double reach = MetersOf(of, spot);
            Point middle = of.ToScreen(spot);
            if (tool == MapTool.Turn)
            {
                for (int i = 0; i < 3; i++)
                    AddRing(grips, of, spot, axes, i, reach);
                return grips;
            }
            Vector[] ways = axes.Select(a => of.ToScreen(spot + a * reach) - middle).ToArray();
            for (int i = 0; i < 3; i++)
            {
                int j = (i + 1) % 3, k = (i + 2) % 3;
                // seen from the side a square is only a line
                if (Math.Abs(Vector.CrossProduct(ways[j], ways[k])) > 0.12 * HandleLength * HandleLength)
                    grips.Add(new Grip { Of = (Handle)(1 << j | 1 << k), IsSquare = true, Points = new[] { (0.25, 0.25), (0.45, 0.25), (0.45, 0.45), (0.25, 0.45) }.Select(c => of.ToScreen(spot + (axes[j] * c.Item1 + axes[k] * c.Item2) * reach)).ToArray() });
            }
            for (int i = 0; i < 3; i++)
            {
                if (ways[i].Length >= ShortestHandle)
                    grips.Add(new Grip { Of = (Handle)(1 << i), Points = new[] { middle, middle + ways[i] } });
            }
            grips.Add(new Grip { Of = Handle.All, Points = new[] { middle } });
            return grips;
        }

        private static void AddRing(List<Grip> grips, MapView of, Point3D spot, Vector3D[] axes, int axis, double reach)
        {
            const int steps = 72;
            Vector3D a = axes[(axis + 1) % 3], b = axes[(axis + 2) % 3], toEye = ToEye(of, spot);
            List<Point> part = new List<Point>();
            bool wasFar = false;
            for (int i = 0; i <= steps; i++)
            {
                double angle = 2 * Math.PI * i / steps;
                Vector3D way = a * Math.Cos(angle) + b * Math.Sin(angle);
                bool isFar = Vector3D.DotProduct(way, toEye) < -0.15;
                Point at = of.ToScreen(spot + way * reach * 0.9);
                part.Add(at);
                if (i != steps && (i == 0 || isFar == wasFar))
                {
                    wasFar = isFar;
                    continue;
                }
                grips.Add(new Grip { Of = (Handle)(1 << axis), Points = part.ToArray(), IsFar = wasFar });
                part = new List<Point> { at };
                wasFar = isFar;
            }
        }

        private Handle HandleAt(Point mouse)
        {
            if (!ShowsHandles)
                return Handle.None;
            MapView shown = Shown;
            Point3D spot = HandleSpotOf(dragged ?? current);
            if (shown.DepthOf(spot) <= shown.Front)
                return Handle.None;
            Handle line = Handle.None, square = Handle.None;
            double nearest = 8;
            foreach (Grip grip in GripsOf(shown, spot, AxesOf(dragged ?? current)).Where(g => !g.IsFar))
            {
                Point[] p = grip.Points;
                if (p.Length == 1)
                {
                    if ((mouse - p[0]).Length <= 9)
                        return grip.Of;
                }
                else if (grip.IsSquare)
                {
                    if (Enumerable.Range(0, 4).Select(i => Vector.CrossProduct(p[(i + 1) % 4] - p[i], mouse - p[i]) > 0).Distinct().Count() == 1)
                        square = grip.Of;
                }
                else
                {
                    double away = Enumerable.Range(0, p.Length - 1).Min(i => AwayFrom(mouse, p[i], p[i + 1]));
                    if (away > nearest)
                        continue;
                    nearest = away;
                    line = grip.Of;
                }
            }
            return square != Handle.None && nearest > 4 ? square : line;
        }

        private static double AwayFrom(Point at, Point from, Point to)
        {
            Vector line = to - from;
            double along = line.LengthSquared > 0 ? Math.Max(0, Math.Min(1, (at - from) * line / line.LengthSquared)) : 0;
            return (at - (from + line * along)).Length;
        }

        private void DrawHandles(DrawingContext context, MapView shown)
        {
            MapItem item = dragged ?? current;
            Point3D spot = handle != Handle.None ? handleSpot + (change?.Way ?? new Vector3D()) : HandleSpotOf(item);
            if (shown.DepthOf(spot) <= shown.Front)
                return;
            Vector3D[] axes = handle != Handle.None ? handleAxes : AxesOf(item);
            Handle lit = handle != Handle.None ? handle : isGrabbed ? Handle.All : hovered;
            foreach (Grip grip in GripsOf(shown, spot, axes))
            {
                int axis = grip.Of == Handle.X ? 0 : grip.Of == Handle.Y ? 1 : 2;
                bool isLit = grip.Of == lit;
                Point[] p = grip.Points;
                if (p.Length == 1)
                {
                    if (tool == MapTool.Resize)
                        context.DrawRectangle(isLit ? LitFill : CurrentLine.Brush, DotLine, new Rect(p[0] - new Vector(6, 6), new Size(12, 12)));
                    else
                        context.DrawEllipse(isLit ? LitFill : CurrentLine.Brush, DotLine, p[0], 6.5, 6.5);
                }
                else if (grip.IsSquare)
                {
                    // like the arrow it doesn't go along
                    int other = (int)Math.Round(Math.Log((int)(Handle.All & ~grip.Of), 2));
                    context.DrawGeometry(isLit ? LitFill : Faint(AxisFills[other]), isLit ? LitLine : FarLines[other], LineThrough(p, true));
                }
                else if (tool == MapTool.Turn)
                {
                    Geometry ring = LineThrough(p, false);
                    if (!grip.IsFar)
                        context.DrawGeometry(null, EdgeLine, ring);
                    context.DrawGeometry(null, isLit ? LitLine : grip.IsFar ? FarLines[axis] : AxisLines[axis], ring);
                }
                else
                    DrawAxis(context, p[0], p[1], axis, isLit);
            }
            if (isGrabbed && isMoving && change != null)
                DrawReadout(context, shown.ToScreen(spot));
        }

        private void DrawAxis(DrawingContext context, Point from, Point to, int axis, bool isLit)
        {
            Brush fill = isLit ? LitFill : AxisFills[axis];
            Vector way = to - from;
            way.Normalize();
            Vector side = new Vector(-way.Y, way.X);
            Geometry end = tool == MapTool.Resize ? LineThrough(new[] { to + (way + side) * 5, to + (way - side) * 5, to - (way + side) * 5, to - (way - side) * 5 }, true)
                : LineThrough(new[] { to + way * 6, to - way * 9 + side * 6.5, to - way * 9 - side * 6.5 }, true);
            context.DrawLine(EdgeLine, from, to);
            context.DrawGeometry(null, EndLine, end);
            context.DrawLine(isLit ? LitLine : AxisLines[axis], from, to - way * 4);
            context.DrawGeometry(fill, null, end);
            FormattedText name = Text(AxisNames[axis], 13, fill), shadow = Text(AxisNames[axis], 13, Back);
            Point at = to + way * 17 - new Vector(name.Width / 2, name.Height / 2);
            context.DrawText(shadow, at + new Vector(1, 1));
            context.DrawText(name, at);
        }

        private static Geometry LineThrough(Point[] points, bool isClosed)
        {
            StreamGeometry line = new StreamGeometry();
            using (StreamGeometryContext to = line.Open())
            {
                to.BeginFigure(points[0], isClosed, isClosed);
                to.PolyLineTo(points.Skip(1).ToList(), true, true);
            }
            line.Freeze();
            return line;
        }

        // how far, by how much or how big, beside the handles
        private void DrawReadout(DrawingContext context, Point at)
        {
            List<string> parts = new List<string>();
            Vector3D[] own = OwnAxes(current.Place);
            double[] growth = { change.Growth.X, change.Growth.Y, change.Growth.Z };
            foreach (int i in AxesIn(handle))
            {
                if (tool == MapTool.Move)
                    parts.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1:+0.00;-0.00;0.00}", AxisNames[i], Vector3D.DotProduct(change.Way, handleAxes[i])));
                else if (tool == MapTool.Resize)
                    parts.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1:0.00}", AxisNames[i], own[i].Length * growth[i]));
                else
                    parts.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1:+0.#;-0.#;0}°", AxisNames[i], change.Degrees));
            }
            FormattedText text = Text(string.Join("   ", parts) + (tool == MapTool.Move ? "  m" : "") + (isCopying ? "   copy" : ""), 14, LitFill);
            Rect box = new Rect(at.X + 22, at.Y + 22, text.Width + 14, text.Height + 6);
            context.DrawRoundedRectangle(HandleEdge, null, box, 4, 4);
            context.DrawText(text, new Point(box.X + 7, box.Y + 3));
        }

        private static IEnumerable<int> AxesIn(Handle of) => Enumerable.Range(0, 3).Where(i => ((int)of & 1 << i) != 0);

        #endregion

        #region -- Dragging the handles --

        // false when there is none at that spot
        private bool TakeHandle(Point mouse)
        {
            Handle at = HandleAt(mouse);
            if (at == Handle.None)
                return false;
            bool copies = wasAltUsed = IsDown(0x12);
            if (copies && !CanCopy)
            {
                Say("This one can't be copied.");
                return true;
            }
            isGrabbed = CaptureMouse();
            if (!isGrabbed)
                return true;
            KeepInside();
            isCopying = copies;
            isMoving = isLifted = wasLifted = isRefused = false;
            carried = new Vector();
            lifted = 0;
            turnedAt = GetCursorPos(out Int32Point point) ? point : (Int32Point?)null;
            viewDown = view;
            if (tool == MapTool.Move && at == Handle.All)
            {
                // the dot in the middle slides it over the floors
                Point3D held = HandleSpotOf(current);
                if (view.Eye != 0)
                    viewDown = view = view.WithMiddleAt(view.DepthOf(held) * view.EyeAway);
                grabHeight = held.Y;
                FindStand();
                reach = held - PlaceOf(current);
                TakeAim(mouse);
                return true;
            }
            handle = at;
            handleSpot = HandleSpotOf(current);
            handleAxes = AxesOf(current);
            way = new Vector3D();
            turned = 0;
            isFollowed = false;
            return true;
        }

        private void DragHandle(Point mouse)
        {
            bool follows = tool == MapTool.Move && IsDown(0x10);
            if (change == null || follows != isFollowed)
            {
                viewFrom = view;
                mouseFrom = change == null ? mouseDown : mouse;
                wayFrom = way;
                turnedTo = AngleAt(mouseFrom);
                isFollowed = follows;
            }
            if (follows && !isEndless)
            {
                isEndless = true;
                jumped = new Vector();
                Cursor = Cursors.None;
            }
            change = tool == MapTool.Move ? MoveTo(mouse) : tool == MapTool.Turn ? TurnBy(mouse) : ResizeBy(mouse);
            if (follows)
            {
                view = viewFrom.MovedBy(way - wayFrom);
                isViewPicked = true;
            }
            MoveBy(new Vector3D());
        }

        private static double Stepped(double value, double step) => Math.Round(value / step) * step;

        private PlaceChange MoveTo(Point mouse)
        {
            Point3D spot = handleSpot + wayFrom;
            int[] axes = AxesIn(handle).ToArray();
            if (axes.Length == 1)
            {
                Vector3D axis = handleAxes[axes[0]];
                way = wayFrom + axis * AlongAxis(viewFrom, spot, axis, mouse);
            }
            else if (isFollowed)
            {
                double bit = MetersOf(viewFrom, spot) / 20;
                Vector a = OnScreen(spot, handleAxes[axes[0]], bit), b = OnScreen(spot, handleAxes[axes[1]], bit), by = mouse - mouseFrom;
                double area = Vector.CrossProduct(a, b);
                // seen from the side there is nothing to go by
                if (Math.Abs(area) > 0.02 * a.Length * b.Length)
                    way = wayFrom + handleAxes[axes[0]] * (Vector.CrossProduct(by, b) / area) + handleAxes[axes[1]] * (Vector.CrossProduct(a, by) / area);
            }
            else
            {
                Vector3D normal = Vector3D.CrossProduct(handleAxes[axes[0]], handleAxes[axes[1]]);
                if (OnPlane(viewFrom, mouseFrom, spot, normal) is Point3D from && OnPlane(viewFrom, mouse, spot, normal) is Point3D to)
                    way = wayFrom + (to - from);
            }
            Vector3D stepped = new Vector3D();
            foreach (int i in axes)
                stepped += handleAxes[i] * Stepped(Vector3D.DotProduct(way, handleAxes[i]), IsSnapping ? MoveSnap : 0.001);
            return new PlaceChange { Way = stepped };
        }

        // how far a meter goes over the window
        private Vector OnScreen(Point3D spot, Vector3D way, double bit) => (viewFrom.ToScreen(spot + way * bit) - viewFrom.ToScreen(spot - way * bit)) / (2 * bit);

        // how many meters along a line through a spot the mouse has gone
        private double AlongAxis(MapView of, Point3D spot, Vector3D axis, Point mouse)
        {
            double bit = MetersOf(of, spot) / 20;
            Vector line = OnScreen(spot, axis, bit);
            double pixels = line.Length;
            if (pixels * bit < 0.2)
                return 0;
            line.Normalize();
            Point middle = of.ToScreen(spot);
            double from = (mouseFrom - middle) * line, to = (mouse - middle) * line;
            // the camera comes along, so it always stays as near
            if (of.Eye == 0 || isFollowed)
                return (to - from) / pixels;
            // further away a pixel is more meters, and before the horizon it has to end
            double depth = of.DepthOf(spot), shrinks = (of.DepthOf(spot + axis) - depth) / depth;
            double At(double pixel) => pixel / Math.Max(pixels - shrinks * pixel, pixels * 0.05);
            return At(to) - At(from);
        }

        // null where the plane can't be seen or is far away
        private static Point3D? OnPlane(MapView of, Point screen, Point3D spot, Vector3D normal)
        {
            Point3D from = of.SpotOf(screen, 0);
            Vector3D line = of.SpotOf(screen, 1) - from;
            double slope = Vector3D.DotProduct(line, normal);
            if (Math.Abs(slope) < 1e-6)
                return null;
            Point3D hit = from + line * (Vector3D.DotProduct(spot - from, normal) / slope);
            double depth = of.DepthOf(hit);
            return depth > of.Front && depth < 20 * of.DepthOf(spot) ? hit : (Point3D?)null;
        }

        // seen from the side a ring is a line, there the angle under the mouse says nothing
        private bool IsRingOpen(Vector3D axis) => Math.Abs(Vector3D.DotProduct(axis, ToEye(viewFrom, handleSpot))) > 0.3;

        private Vector3D TurnAxis => handleAxes[AxesIn(handle).First()];

        // degrees around the axis, NaN right at the middle
        private double AngleAt(Point mouse)
        {
            if (tool != MapTool.Turn)
                return 0;
            Vector3D axis = TurnAxis, a = handleAxes[(AxesIn(handle).First() + 1) % 3], b = Vector3D.CrossProduct(axis, a);
            if (!(OnPlane(viewFrom, mouse, handleSpot, axis) is Point3D at) || (at - handleSpot).Length < 0.05 * MetersOf(viewFrom, handleSpot))
                return double.NaN;
            return Math.Atan2(Vector3D.DotProduct(at - handleSpot, b), Vector3D.DotProduct(at - handleSpot, a)) * 180 / Math.PI;
        }

        private PlaceChange TurnBy(Point mouse)
        {
            Vector3D axis = TurnAxis;
            if (IsRingOpen(axis))
            {
                double angle = AngleAt(mouse);
                if (!double.IsNaN(angle))
                {
                    if (!double.IsNaN(turnedTo))
                        turned += Math.IEEERemainder(angle - turnedTo, 360);
                    turnedTo = angle;
                }
            }
            else
                turned = AlongRing(axis, mouse);
            return new PlaceChange { Around = handleSpot, Axis = axis, Degrees = Stepped(turned, IsSnapping ? TurnSnap : 0.1) % 360 };
        }

        // the ring goes along with the mouse at the spot where it was taken
        private double AlongRing(Vector3D axis, Point mouse)
        {
            double reach = MetersOf(viewFrom, handleSpot) * 0.9;
            Vector3D a = handleAxes[(AxesIn(handle).First() + 1) % 3], b = Vector3D.CrossProduct(axis, a), toEye = ToEye(viewFrom, handleSpot);
            Vector3D taken = Enumerable.Range(0, 72).Select(i => a * Math.Cos(i * Math.PI / 36) + b * Math.Sin(i * Math.PI / 36)).Where(r => Vector3D.DotProduct(r, toEye) >= -0.15)
                .OrderBy(r => (viewFrom.ToScreen(handleSpot + r * reach) - mouseFrom).Length).First();
            Point3D at = handleSpot + taken * reach;
            Vector3D ahead = Vector3D.CrossProduct(axis, taken) * reach * 0.05;
            Vector line = viewFrom.ToScreen(at + ahead) - viewFrom.ToScreen(at - ahead);
            return line.LengthSquared < 0.01 ? 0 : (mouse - mouseFrom) * line / line.LengthSquared * 0.1 * 180 / Math.PI;
        }

        private PlaceChange ResizeBy(Point mouse)
        {
            int[] axes = AxesIn(handle).ToArray();
            Vector by = mouse - mouseFrom;
            double growth;
            if (axes.Length == 3)
                growth = 1 + (by.X - by.Y) / HandleLength;
            else
            {
                Point middle = viewFrom.ToScreen(handleSpot);
                double reach = MetersOf(viewFrom, handleSpot);
                Vector line = axes.Aggregate(new Vector(), (sum, i) => sum + (viewFrom.ToScreen(handleSpot + handleAxes[i] * reach) - middle));
                growth = line.LengthSquared < 1 ? 1 : 1 + by * line / line.LengthSquared;
            }
            // two or three sides keep their proportions
            double size = OwnAxes(current.Place)[axes[0]].Length, step = IsSnapping ? SizeSnap : 0.01;
            growth = size > 0 ? Math.Max(step, Stepped(size * growth, step)) / size : 1;
            return new PlaceChange { Around = handleSpot, Growth = new Vector3D(axes.Contains(0) ? growth : 1, axes.Contains(1) ? growth : 1, axes.Contains(2) ? growth : 1) };
        }

        // the mouse shows up where it was, there the handle still is after the camera came along
        private void LetGoOfHandle()
        {
            handle = Handle.None;
            change = null;
            isCopying = false;
            if (!isEndless)
                return;
            isEndless = false;
            Cursor = Cursors.Cross;
            if (turnedAt is Int32Point at)
                SetCursorPos(at.X, at.Y);
        }

        // like over the ground, but a step at a time when it snaps
        private double Placed(double from, double by) => hasUnrealControls && IsSnapping ? from + Stepped(by, MoveSnap) : Math.Round(from + by, 2);

        // with Alt the view turns around the picked thing, or around what is under the mouse
        private bool TakeOrbit(Point mouse)
        {
            if (!IsDown(0x12))
                return false;
            wasAltUsed = true;
            BeginTurn(mouse);
            isOrbiting = isTurning;
            if (view.Eye == 0)
                return true;
            isPivoting = true;
            MapItem item = dragged ?? current;
            if (item != null && MiddleOf(item.Bounds) is Point3D middle && view.DepthOf(middle) > view.Front)
            {
                view = view.WithMiddleAt(view.DepthOf(middle) * view.EyeAway);
                turnSpot = pivotAt = view.ToScreen(middle);
            }
            else
                TakeHold(mouse);
            viewDown = view;
            return true;
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.ChangedButton != MouseButton.Middle || !hasUnrealControls || IsMouseCaptured || items.Count == 0)
                return;
            e.Handled = true;
            Focus();
            FinishRaise();
            if (Mouse.MiddleButton != MouseButtonState.Pressed)
                return;
            mouseDown = e.GetPosition(this);
            dragButton = MouseButton.Middle;
            Press();
            if (!IsMouseCaptured)
                dragButton = MouseButton.Left;
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.ChangedButton == MouseButton.Middle && dragButton == MouseButton.Middle)
                ReleaseMouseCapture();
        }

        private void HoverHandles(Point mouse)
        {
            Handle at = HandleAt(mouse);
            if (at == hovered)
                return;
            hovered = at;
            InvalidateVisual();
        }

        #endregion

        #region -- Unreal's keys --

        private static readonly HashSet<Key> Letters = new HashSet<Key> { Key.W, Key.A, Key.S, Key.D, Key.Q, Key.E };

        // like there the letters pick a tool, and only fly while the right mouse button is held
        private bool Flies(Key key) => !hasUnrealControls || !Letters.Contains(key) || isTurning && !isOrbiting || isGrabbed && handle == Handle.None;

        // false when it means nothing here
        public bool UseKey(Key key, bool isRepeat)
        {
            if (UseCameraKey(key, isRepeat))
                return true;
            if (IsMouseCaptured && !(hasUnrealControls && isGrabbed && key == Key.X) || items.Count == 0 || IsDown(0x12) || !hasUnrealControls && (IsDown(0x11) || key != Key.Home && key != Key.End))
                return false;
            Action use = null;
            if (IsDown(0x11))
            {
                if (key != Key.OemTilde)
                    return false;
                if (!isRepeat && tool != MapTool.Resize)
                    AxesAsked?.Invoke();
                return true;
            }
            switch (key)
            {
                case Key.Q: use = () => Tool = MapTool.Pick; break;
                case Key.W: use = () => Tool = MapTool.Move; break;
                case Key.E: use = () => Tool = MapTool.Turn; break;
                case Key.R: use = () => Tool = MapTool.Resize; break;
                case Key.Space: use = () => Tool = tool == MapTool.Move ? MapTool.Turn : tool == MapTool.Turn ? MapTool.Resize : MapTool.Move; break;
                case Key.F: use = Keyboard.Modifiers == ModifierKeys.Shift ? BringHere : (Action)LookAtCurrent; break;
                case Key.Home: use = () => ChangeFloor(true); break;
                case Key.End: use = () => ChangeFloor(false); break;
                case Key.X: use = SnapAsked; break;
                case Key.Delete: use = RemoveAsked; break;
            }
            if (use != null && !isRepeat)
                use();
            return use != null;
        }

        // the picked thing in the middle of the map and as big as it fits
        public void LookAtCurrent()
        {
            if (current == null || !isFitted || ActualWidth < 50 || ActualHeight < 50)
                return;
            MapItem item = dragged ?? current;
            ShowLayerOf(item.Place.OffsetX, item.Place.OffsetY, item.Place.OffsetZ);
            Rect3D box = item.Bounds;
            // the part of a well that is under the ground can't be seen
            double x = item.Place.OffsetX, z = item.Place.OffsetZ, floor = StandsOn(x, item.Place.OffsetY, z, item);
            if (floor == GroundAt(x, z) && floor > box.Y && floor < box.Y + box.SizeY)
                box = new Rect3D(box.X, floor, box.Z, box.SizeX, box.Y + box.SizeY - floor, box.SizeZ);
            Point3D middle = MiddleOf(box);
            // its arrows stay in the picture too
            double around = Math.Max(Math.Max(0.5, new Vector3D(box.SizeX, box.SizeY, box.SizeZ).Length / 2), (HandleSpotOf(item) - middle).Length);
            isViewPicked = true;
            wheelSpot = null;
            if (view.Eye != 0)
            {
                view = view.WithMiddleAt(Math.Max(1.5, 1.1 * around / Math.Sin(Math.Min(fieldOfView, 90) * Math.PI / 360)));
                view = view.MovedBy(middle - view.SpotOf(new Point(ActualWidth / 2, ActualHeight / 2), 0));
            }
            else
            {
                view.Scale = Math.Max(MinScale, Math.Min(MaxScale, Math.Min(ActualWidth, ActualHeight) * 0.35 / around));
                view.Center = view.ToLevel(view.ToScreen(middle));
            }
            Redraw(true);
        }

        #endregion
    }
}
