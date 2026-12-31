using Frosty.Controls;
using Frosty.Core.Windows;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Edges = FrostyEditor.Docking.DockScreen.Edges;
using Screen = System.Windows.Forms.Screen;

namespace FrostyEditor.Docking
{
    // where a dragged window ends up, and where the others go for it when it is put between them
    internal class DockLanding
    {
        public Edges Place;
        public Dictionary<DockWindow, Edges> Moves;

        public bool IsInsert => Moves != null;
    }

    // [Fork] floating windows stick to each other, with a small gap, and to the edges of the monitors. They can take over the height or width of their neighbor
    internal static class DockSnap
    {
        private const int Gap = DockManager.WindowGap;
        private const double Near = 24, Reach = 40, EdgeReach = 16, TopReach = 4, LineReach = 12;

        private static bool IsShift => (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        // Alt leaves it out, Shift turns the matching around for this one time
        public static bool IsOn => (Keyboard.Modifiers & ModifierKeys.Alt) == 0 && (IsShift || EditorOptionsData.GetSnapping() != EditorOptionsData.SnapOff);
        private static bool IsMatching => IsOn && IsShift != (EditorOptionsData.GetSnapping() == EditorOptionsData.SnapAndMatch);

        // Alt only placed the panel, so letting go of it later doesn't open the menu
        public static void LetGo(Window moved)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Alt) == 0)
                return;
            Window window = Keyboard.FocusedElement is DependencyObject focused ? Window.GetWindow(focused) ?? moved : moved;
            window.PreviewKeyUp += Swallow;

            void Swallow(object sender, KeyEventArgs e)
            {
                window.PreviewKeyUp -= Swallow;
                e.Handled |= e.Key == Key.System;
            }
        }

        private static List<Window> Others(Window moved) => Application.Current.Windows.OfType<FrostyWindow>()
            .Where(window => window != moved && window.IsVisible && window.WindowState == WindowState.Normal && (window is DockWindow || window.ShowInTaskbar)).ToList<Window>();

        public static Edges Move(Window moved, Edges now, double scale)
        {
            if (!IsOn)
                return now;
            FindPlaces(Others(moved), now, scale, out List<int> lefts, out List<int> rights, out List<int> tops, out List<int> bottoms);
            int near = (int)Math.Round(Near * scale);
            int x = Smaller(Nearest(lefts, now.Left, near), Nearest(rights, now.Right, near)), y = Smaller(Nearest(tops, now.Top, near), Nearest(bottoms, now.Bottom, near));
            now.Left += x;
            now.Right += x;
            now.Top += y;
            now.Bottom += y;
            return now;
        }

        // edge is what WM_SIZING moves. The windows that come along are no place to snap to
        public static Edges Resize(Window moved, IEnumerable<Window> along, Edges now, double scale, int edge)
        {
            if (!IsOn)
                return now;
            FindPlaces(Others(moved).Except(along).ToList(), now, scale, out List<int> lefts, out List<int> rights, out List<int> tops, out List<int> bottoms);
            int near = (int)Math.Round(Near / 2 * scale);
            if (edge == 1 || edge == 4 || edge == 7)
                now.Left += Smaller(Nearest(lefts, now.Left, near), int.MaxValue);
            if (edge == 2 || edge == 5 || edge == 8)
                now.Right += Smaller(Nearest(rights, now.Right, near), int.MaxValue);
            if (edge == 3 || edge == 4 || edge == 5)
                now.Top += Smaller(Nearest(tops, now.Top, near), int.MaxValue);
            if (edge == 6 || edge == 7 || edge == 8)
                now.Bottom += Smaller(Nearest(bottoms, now.Bottom, near), int.MaxValue);
            return now;
        }

        // the hole is where it came from
        public static DockLanding Land(Window moved, Edges now, Edges? hole, double scale, bool canInsert = true)
        {
            return (IsOn && canInsert ? Insert(moved, now, hole, scale) : null) ?? new DockLanding { Place = IsMatching ? Match(moved, now, scale) : now };
        }

        // with the mouse at an edge of the monitor or between two windows. Also when it is put over the ones at the edge
        private static DockLanding Insert(Window moved, Edges now, Edges? hole, double scale)
        {
            Point cursor = DockScreen.Cursor;
            System.Drawing.Point at = new System.Drawing.Point((int)cursor.X, (int)cursor.Y);
            Screen screen = Screen.FromPoint(at);
            if (!DockScreen.Reachable.Contains(screen) || !(TilesOn(screen, moved, out Edges area) is DockTiles tiles))
                return null;

            // the scale of the monitor it goes to
            double by = scale;
            scale = tiles.All.Where(tile => tile.Window != null).Select(tile => DockScreen.ScaleOf(tile.Window)).DefaultIfEmpty(scale).First();
            by = scale / by;
            System.Drawing.Size wanted = new System.Drawing.Size((int)Math.Round(now.Width * by), (int)Math.Round(now.Height * by)), least = new System.Drawing.Size((int)Math.Ceiling(180 * scale), (int)Math.Ceiling(90 * scale));
            Dictionary<DockWindow, Edges> moves = null;
            Edges place = area;
            DockSide side = EdgeAt(at, area, scale);
            if (side == DockSide.Top && tiles.All.Count == 0)
                moves = new Dictionary<DockWindow, Edges>();
            else if (side != DockSide.Middle)
                moves = tiles.AtEdge(side, hole, at, wanted, least, out place);
            if (moves == null)
                moves = tiles.Between(hole, at, (int)(LineReach * scale), wanted, least, out place);
            if (moves == null && (side = EdgeUnder(now, area, tiles)) != DockSide.Middle)
                moves = tiles.AtEdge(side, hole, at, wanted, least, out place);
            return moves == null ? null : new DockLanding { Place = place, Moves = moves };
        }

        // null where the Editor or the Scenery Editor fills the monitor: panels only lie over it there
        private static DockTiles TilesOn(Screen screen, Window moved, out Edges area)
        {
            area = new Edges(new Int32Rect(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height));
            List<FrostyWindow> full = Application.Current.Windows.OfType<FrostyWindow>().Where(window => window != moved && window.IsVisible && window.WindowState == WindowState.Maximized && DockScreen.ScreenOf(window).Equals(screen)).ToList();
            if (full.Any(window => !(window is DockWindow) && window.ShowInTaskbar))
                return null;
            if (full.OfType<DockWindow>().FirstOrDefault() is DockWindow only)
                return new DockTiles(area, new[] { TileOf(only, area) }, Gap);

            int top = 0, bottom = 0;
            List<DockTile> tiles = new List<DockTile>();
            foreach (Window other in Others(moved).Where(window => DockScreen.ScreenOf(window).Equals(screen)))
            {
                Edges its = DockScreen.GetEdges(other);
                if (other is DockWindow panels)
                    tiles.Add(TileOf(panels, its));
                else if (IsBar(other) && its.Top <= area.Top + 2 * Gap)
                {
                    area.Top = its.Bottom;
                    top = Gap;
                }
                else if (IsBar(other) && its.Bottom >= area.Bottom - 2 * Gap)
                {
                    area.Bottom = its.Top;
                    bottom = Gap;
                }
                else
                    tiles.Add(new DockTile { At = its, IsFixed = true });
            }
            // as far from the edges as the others
            int Away(Func<Edges, int> space, int usual) => tiles.Select(tile => space(tile.At)).Where(away => away >= 0 && away <= 2 * Gap).DefaultIfEmpty(usual).Min();
            Edges all = area;
            area = new Edges { Left = all.Left + Away(at => at.Left - all.Left, 0), Top = all.Top + Away(at => at.Top - all.Top, top), Right = all.Right - Away(at => all.Right - at.Right, 0), Bottom = all.Bottom - Away(at => all.Bottom - at.Bottom, bottom) };
            return new DockTiles(area, tiles, Gap);
        }

        public static DockTile TileOf(DockWindow window, Edges at)
        {
            double scale = DockScreen.ScaleOf(window);
            return new DockTile { Window = window, At = at, MinWidth = (int)Math.Ceiling(window.MinWidth * scale), MinHeight = (int)Math.Ceiling(window.MinHeight * scale) };
        }

        // the Editor while every panel has a window: only the bar with the menus
        private static bool IsBar(Window window) => !(window is DockWindow) && window.MaxHeight < 400;

        private static DockSide EdgeAt(System.Drawing.Point at, Edges area, double scale)
        {
            // a title bar at the top is close to the edge anyway, so the mouse has to go all the way up
            (DockSide side, double away)[] edges =
            {
                (DockSide.Left, (at.X - area.Left) / EdgeReach), (DockSide.Right, (area.Right - 1 - at.X) / EdgeReach),
                (DockSide.Top, (at.Y - area.Top) / TopReach), (DockSide.Bottom, (area.Bottom - 1 - at.Y) / EdgeReach)
            };
            (DockSide nearest, double least) = edges.OrderBy(edge => Math.Max(0, edge.away)).First();
            return least < scale ? nearest : DockSide.Middle;
        }

        // the edge of the monitor that it reaches, over a window that is there already
        private static DockSide EdgeUnder(Edges now, Edges area, DockTiles tiles)
        {
            List<Edges> under = tiles.All.Select(tile => tile.At).Where(at => tiles.IsOver(at, now)).ToList();
            bool left = now.Left <= area.Left && under.Any(at => at.Left <= area.Left + 2 * Gap), right = now.Right >= area.Right && under.Any(at => at.Right >= area.Right - 2 * Gap);
            bool top = now.Top <= area.Top && under.Any(at => at.Top <= area.Top + 2 * Gap), bottom = now.Bottom >= area.Bottom && under.Any(at => at.Bottom >= area.Bottom - 2 * Gap);
            bool isSide = left != right, isStack = top != bottom;
            if (isSide && (!isStack || now.Height >= now.Width))
                return left ? DockSide.Left : DockSide.Right;
            return isStack ? top ? DockSide.Top : DockSide.Bottom : DockSide.Middle;
        }

        // beside another window it gets its height, above or below it its width. In a corner between two it fills the room there
        private static Edges Match(Window moved, Edges now, double scale)
        {
            Edges? side = null, stack = null;
            double sideShare = 0, stackShare = 0;
            Screen screen = DockScreen.ScreenOf(now.Bounds);
            foreach (Window other in Others(moved))
            {
                // the bar with the menus is no size for a panel, and neither is one on the next monitor
                if (IsBar(other) || !DockScreen.ScreenOf(other).Equals(screen))
                    continue;
                Edges its = DockScreen.GetEdges(other);
                double high = (Math.Min(its.Bottom, now.Bottom) - Math.Max(its.Top, now.Top)) / (double)Math.Min(its.Height, now.Height);
                double wide = (Math.Min(its.Right, now.Right) - Math.Max(its.Left, now.Left)) / (double)Math.Min(its.Width, now.Width);
                if ((now.Left == its.Right + Gap || now.Right == its.Left - Gap) && high > sideShare)
                {
                    sideShare = high;
                    side = its;
                }
                if ((now.Top == its.Bottom + Gap || now.Bottom == its.Top - Gap) && wide > stackShare)
                {
                    stackShare = wide;
                    stack = its;
                }
            }

            Edges wanted = now;
            if (stack is Edges above)
            {
                wanted.Left = above.Left;
                wanted.Right = above.Right;
            }
            if (side is Edges beside)
            {
                bool isBelow = stack != null && now.Top == stack.Value.Bottom + Gap, isAbove = stack != null && !isBelow;
                int top = isBelow ? now.Top : beside.Top, bottom = isAbove ? now.Bottom : beside.Bottom;
                if (bottom - top >= 120 * scale)
                {
                    wanted.Top = top;
                    wanted.Bottom = bottom;
                }
            }
            return Fill(moved, now, wanted, side != null, stack != null, scale);
        }

        // it stops at the next window or at the edge of the monitor on all four sides, and takes a gap that is small next to it
        private static Edges Fill(Window moved, Edges now, Edges wanted, bool hasHeight, bool hasWidth, double scale)
        {
            FindPlaces(Others(moved), now, scale, out List<int> lefts, out List<int> rights, out List<int> tops, out List<int> bottoms);
            bool left = lefts.Contains(now.Left), right = rights.Contains(now.Right), top = tops.Contains(now.Top), bottom = bottoms.Contains(now.Bottom);
            if (!left && !right && !top && !bottom)
                return now;

            Edges area = new Edges(DockScreen.AreaOf(now.Bounds)), place = wanted;
            List<Edges> others = Others(moved).Select(DockScreen.GetEdges).ToList();
            int width = (int)(180 * scale), height = (int)(90 * scale);
            bool IsBig(Edges edges) => edges.Width >= width && edges.Height >= height;
            place.Left = Math.Max(place.Left, area.Left);
            place.Top = Math.Max(place.Top, area.Top);
            place.Right = Math.Min(place.Right, area.Right);
            place.Bottom = Math.Min(place.Bottom, area.Bottom);
            if (!IsBig(place))
                return now;

            long Kept(Edges its) => (long)Math.Max(0, Math.Min(its.Right, now.Right) - Math.Max(its.Left, now.Left)) * Math.Max(0, Math.Min(its.Bottom, now.Bottom) - Math.Max(its.Top, now.Top));
            bool IsUnder(Edges its) => its.Left < place.Right && its.Right > place.Left && its.Top < place.Bottom && its.Bottom > place.Top;
            for (int i = 0; i <= others.Count; i++)
            {
                if (!others.Any(IsUnder))
                    break;
                Edges its = others.First(IsUnder);
                Edges fromLeft = place, fromTop = place, fromRight = place, fromBottom = place;
                fromLeft.Left = its.Right + Gap;
                fromTop.Top = its.Bottom + Gap;
                fromRight.Right = its.Left - Gap;
                fromBottom.Bottom = its.Top - Gap;
                // the side that it snapped with stays where it is, and as much as possible of where it was held
                List<(Edges Edges, bool IsHeld)> cuts = new[] { (fromLeft, left), (fromTop, top), (fromRight, right), (fromBottom, bottom) }.Where(cut => IsBig(cut.Item1)).ToList();
                if (cuts.Count == 0 || i == others.Count)
                    return now;
                place = cuts.OrderBy(cut => cut.IsHeld).ThenByDescending(cut => Kept(cut.Edges)).First().Edges;
            }

            if (!hasWidth)
            {
                List<Edges> beside = others.Where(its => its.Top < place.Bottom && its.Bottom > place.Top).ToList();
                int from = beside.Where(its => its.Right <= place.Left).Select(its => its.Right + Gap).Concat(new[] { area.Left }).Max(), to = beside.Where(its => its.Left >= place.Right).Select(its => its.Left - Gap).Concat(new[] { area.Right }).Min();
                int half = place.Width / 2;
                if (place.Left > from && place.Left - from <= half)
                    place.Left = from;
                if (place.Right < to && to - place.Right <= half)
                    place.Right = to;
            }
            if (!hasHeight)
            {
                List<Edges> over = others.Where(its => its.Left < place.Right && its.Right > place.Left).ToList();
                int from = over.Where(its => its.Bottom <= place.Top).Select(its => its.Bottom + Gap).Concat(new[] { area.Top }).Max(), to = over.Where(its => its.Top >= place.Bottom).Select(its => its.Top - Gap).Concat(new[] { area.Bottom }).Min();
                int half = place.Height / 2;
                if (place.Top > from && place.Top - from <= half)
                    place.Top = from;
                if (place.Bottom < to && to - place.Bottom <= half)
                    place.Bottom = to;
            }
            return place;
        }

        private static void FindPlaces(List<Window> others, Edges now, double scale, out List<int> lefts, out List<int> rights, out List<int> tops, out List<int> bottoms)
        {
            int reach = (int)Math.Round(Reach * scale);
            List<System.Drawing.Rectangle> areas = System.Windows.Forms.Screen.AllScreens.Select(screen => screen.WorkingArea).ToList();
            lefts = areas.Select(area => area.Left).ToList();
            rights = areas.Select(area => area.Right).ToList();
            tops = areas.Select(area => area.Top).ToList();
            bottoms = areas.Select(area => area.Bottom).ToList();
            foreach (Window other in others)
            {
                Edges its = DockScreen.GetEdges(other);
                if (its.Top < now.Bottom + reach && its.Bottom > now.Top - reach)
                {
                    lefts.AddRange(new[] { its.Left, its.Right + Gap });
                    rights.AddRange(new[] { its.Right, its.Left - Gap });
                }
                if (its.Left < now.Right + reach && its.Right > now.Left - reach)
                {
                    tops.AddRange(new[] { its.Top, its.Bottom + Gap });
                    bottoms.AddRange(new[] { its.Bottom, its.Top - Gap });
                }
            }
        }

        private static int Nearest(List<int> places, int at, int near)
        {
            int best = int.MaxValue;
            foreach (int place in places)
            {
                if (Math.Abs(place - at) < near && (best == int.MaxValue || Math.Abs(place - at) < Math.Abs(best)))
                    best = place - at;
            }
            return best;
        }

        private static int Smaller(int a, int b)
        {
            if (a == int.MaxValue && b == int.MaxValue)
                return 0;
            return b == int.MaxValue || (a != int.MaxValue && Math.Abs(a) <= Math.Abs(b)) ? a : b;
        }
    }

    // [Fork] the one or two borders of a panel that are pulled with the mouse
    internal class DockBorders
    {
        private readonly Edges started;
        private readonly List<DockBorder> borders;
        private readonly Dictionary<DockWindow, Int32Rect> shown = new Dictionary<DockWindow, Int32Rect>();

        public IEnumerable<Window> Along => borders.SelectMany(border => border.Along);

        public DockBorders(DockWindow window, IEnumerable<DockSide> sides)
        {
            started = DockScreen.GetEdges(window);
            borders = sides.Select(side => new DockBorder(window, side)).ToList();
            foreach (DockWindow other in Along)
                other.IsSizedAlong = true;
        }

        public void LetGo()
        {
            foreach (DockWindow other in Along)
            {
                other.IsSizedAlong = false;
                DockScreen.RefreshFrame(other);
            }
        }

        // where the pulled panel goes. The others go along, or back when it is pulled alone
        public Edges Pull(Edges now, bool isAlone)
        {
            Dictionary<DockWindow, Edges> places = new Dictionary<DockWindow, Edges>();
            foreach (DockBorder border in borders)
                now = border.Pull(now, isAlone, places);
            foreach (KeyValuePair<DockWindow, Edges> place in places)
            {
                if (!shown.TryGetValue(place.Key, out Int32Rect old) || old != place.Value.Bounds)
                    DockScreen.SetBounds(place.Key, shown[place.Key] = place.Value.Bounds);
            }
            return now;
        }

        public void Reset() => Pull(started, true);
    }

    // a border and the panels that share it: those across give way, those with the same edge come along. Worked out for a right border, and turned around for the others
    internal class DockBorder
    {
        private readonly DockSide side;
        private readonly DockTile moved;
        private readonly List<DockTile> same, across;

        public IEnumerable<Window> Along => same.Concat(across).Where(tile => tile != moved).Select(tile => tile.Window);

        public DockBorder(DockWindow window, DockSide side)
        {
            this.side = side;
            // panels at both sides of the line between two monitors are as close as neighbors
            Screen screen = DockScreen.ScreenOf(window);
            List<DockTile> tiles = Application.Current.Windows.OfType<DockWindow>().Where(other => other == window || other.IsVisible && other.WindowState == WindowState.Normal && DockScreen.ScreenOf(other).Equals(screen))
                .Select(other => DockSnap.TileOf(other, DockScreen.GetEdges(other))).Select(tile => tile.Placed(Turn(tile.At), side == DockSide.Top || side == DockSide.Bottom)).ToList();
            moved = tiles.First(tile => tile.Window == window);
            tiles.Remove(moved);
            DockTiles.ShareBorder(tiles, moved, DockManager.WindowGap, out same, out across);
        }

        private Edges Turn(Edges at)
        {
            if (side == DockSide.Top || side == DockSide.Bottom)
                at = new Edges { Left = at.Top, Top = at.Left, Right = at.Bottom, Bottom = at.Right };
            return side == DockSide.Left || side == DockSide.Top ? new Edges { Left = -at.Right, Top = at.Top, Right = -at.Left, Bottom = at.Bottom } : at;
        }

        private Edges TurnBack(Edges at)
        {
            if (side == DockSide.Left || side == DockSide.Top)
                at = new Edges { Left = -at.Right, Top = at.Top, Right = -at.Left, Bottom = at.Bottom };
            return side == DockSide.Top || side == DockSide.Bottom ? new Edges { Left = at.Top, Top = at.Left, Right = at.Bottom, Bottom = at.Right } : at;
        }

        // the border stops where one of them would get too small
        public Edges Pull(Edges now, bool isAlone, Dictionary<DockWindow, Edges> places)
        {
            if (across.Count == 0)
                return now;
            Edges at = Turn(now);
            int edge = moved.At.Right;
            if (!isAlone)
            {
                int most = across.Min(tile => tile.At.Right - tile.MinWidth) - DockManager.WindowGap, least = same.Max(tile => tile.At.Left + tile.MinWidth);
                at.Right = edge = Math.Max(Math.Min(edge, least), Math.Min(Math.Max(edge, most), at.Right));
            }
            foreach (DockTile tile in same.Concat(across).Where(tile => tile != moved))
            {
                Edges its = places.TryGetValue(tile.Window, out Edges other) ? Turn(other) : tile.At;
                if (same.Contains(tile))
                    its.Right += edge - moved.At.Right;
                else
                    its.Left += edge - moved.At.Right;
                places[tile.Window] = TurnBack(its);
            }
            return TurnBack(at);
        }
    }

    // where a panel lands when it is let go. The mouse goes through it
    internal class DockOutline : Window
    {
        private readonly Border box = new Border { CornerRadius = new CornerRadius(4) };
        private Int32Rect shown;
        private Color? color;

        public DockOutline()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            IsHitTestVisible = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ResizeMode = ResizeMode.NoResize;
            Left = -10000;
            Top = -10000;
            Width = 10;
            Height = 10;
            box.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            Content = box;
            SourceInitialized += (s, e) => DockScreen.LetMouseThrough(this);
        }

        public void ShowAt(Edges? edges, bool isInsert)
        {
            if (edges == null)
            {
                if (IsVisible)
                    Hide();
                return;
            }
            box.BorderThickness = new Thickness(isInsert ? 3 : 2);
            if (Application.Current.TryFindResource("AccentBrush") is SolidColorBrush accent)
            {
                Color wanted = Color.FromArgb((byte)(isInsert ? 110 : 40), accent.Color.R, accent.Color.G, accent.Color.B);
                // each new one draws all of it again, which can be a whole monitor
                if (color != wanted)
                    box.Background = new SolidColorBrush((color = wanted).Value);
            }
            if (!IsVisible)
                Show();
            if (shown != edges.Value.Bounds)
                DockScreen.SetBounds(this, shown = edges.Value.Bounds);
        }
    }
}
