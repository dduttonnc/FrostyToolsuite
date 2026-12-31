using System;
using System.Collections.Generic;
using System.Linq;
using Edges = FrostyEditor.Docking.DockScreen.Edges;

namespace FrostyEditor.Docking
{
    // a window that lies beside others on a monitor. A fixed one never moves
    internal class DockTile
    {
        public DockWindow Window;
        public Edges At;
        public int MinWidth, MinHeight;
        public bool IsFixed;

        public DockTile Placed(Edges at, bool isFlipped = false) => new DockTile { Window = Window, At = at, MinWidth = isFlipped ? MinHeight : MinWidth, MinHeight = isFlipped ? MinWidth : MinHeight, IsFixed = IsFixed };
    }

    // [Fork] the numbers behind "insert here": makes room for one more window between those on a monitor. Everything is worked out for a place left or right of others, and turned over for one above or below
    internal class DockTiles
    {
        private readonly int gap;
        private readonly Edges area;
        private readonly List<DockTile> tiles;

        public IReadOnlyList<DockTile> All => tiles;

        public DockTiles(Edges area, IEnumerable<DockTile> tiles, int gap)
        {
            this.gap = gap;
            this.area = area;
            this.tiles = tiles.Select(tile => tile.Placed(Cut(tile.At, area))).Where(tile => tile.At.Width > 0 && tile.At.Height > 0).ToList();
            // one that lies over others is no part of the arrangement
            while (true)
            {
                DockTile loose = this.tiles.Select(tile => (tile, count: this.tiles.Count(other => other != tile && IsOver(other.At, tile.At)))).Where(item => item.count > 0)
                    .OrderByDescending(item => item.count).ThenBy(item => (long)item.tile.At.Width * item.tile.At.Height).Select(item => item.tile).FirstOrDefault();
                if (loose == null)
                    break;
                this.tiles.Remove(loose);
            }
        }

        private static Edges Cut(Edges at, Edges area) => new Edges { Left = Math.Max(at.Left, area.Left), Top = Math.Max(at.Top, area.Top), Right = Math.Min(at.Right, area.Right), Bottom = Math.Min(at.Bottom, area.Bottom) };

        public bool IsOver(Edges a, Edges b) => Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left) > 2 * gap && Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top) > 2 * gap;

        private static Edges Flip(Edges at) => new Edges { Left = at.Top, Top = at.Left, Right = at.Bottom, Bottom = at.Right };

        private DockTiles Flipped => new DockTiles(Flip(area), tiles.Select(tile => tile.Placed(Flip(tile.At), true)), gap);

        private static bool IsBesideRow(Edges a, Edges b) => Math.Min(a.Bottom, b.Bottom) > Math.Max(a.Top, b.Top);

        // a new window of about this size along the whole edge of the monitor
        public Dictionary<DockWindow, Edges> AtEdge(DockSide side, Edges? hole, System.Drawing.Point at, System.Drawing.Size wanted, System.Drawing.Size least, out Edges place)
        {
            if (side == DockSide.Top || side == DockSide.Bottom)
                return TurnedBack(Flipped.Insert(side == DockSide.Top ? area.Top : area.Bottom, at.X, true, hole is Edges its ? Flip(its) : (Edges?)null, wanted.Height, least.Height, out place), ref place);
            return Insert(side == DockSide.Left ? area.Left : area.Right, at.Y, true, hole, wanted.Width, least.Width, out place);
        }

        // between the two windows at this point, side by side or one above the other
        public Dictionary<DockWindow, Edges> Between(Edges? hole, System.Drawing.Point at, int reach, System.Drawing.Size wanted, System.Drawing.Size least, out Edges place)
        {
            DockTiles flipped = Flipped;
            int beside = LineAt(at.X, at.Y, reach, out int near), stacked = flipped.LineAt(at.Y, at.X, reach, out int nearStacked);
            place = new Edges();
            if (near > reach && nearStacked > reach)
                return null;
            if (nearStacked < near)
                return TurnedBack(flipped.Insert(stacked, at.X, false, hole is Edges its ? Flip(its) : (Edges?)null, wanted.Height, least.Height, out place), ref place);
            return Insert(beside, at.Y, false, hole, wanted.Width, least.Width, out place);
        }

        private static Dictionary<DockWindow, Edges> TurnedBack(Dictionary<DockWindow, Edges> moves, ref Edges place)
        {
            place = Flip(place);
            return moves?.ToDictionary(move => move.Key, move => Flip(move.Value));
        }

        // the middle of the gap between two windows that is the nearest to the point
        private int LineAt(int x, int y, int reach, out int near)
        {
            int best = 0;
            near = int.MaxValue;
            foreach (DockTile a in tiles)
            {
                foreach (DockTile b in tiles)
                {
                    int space = b.At.Left - a.At.Right;
                    if (space < -gap || space > 3 * gap || (a.IsFixed && b.IsFixed) || y < Math.Max(a.At.Top, b.At.Top) - gap || y >= Math.Min(a.At.Bottom, b.At.Bottom) + gap)
                        continue;
                    int middle = a.At.Right + space / 2, away = Math.Max(0, Math.Abs(x - middle) - Math.Abs(space) / 2);
                    if (away <= reach && away < near)
                    {
                        near = away;
                        best = middle;
                    }
                }
            }
            return best;
        }

        // the hole is where the window came from
        private Dictionary<DockWindow, Edges> Insert(int line, int cross, bool isEdge, Edges? hole, int wanted, int least, out Edges place)
        {
            Dictionary<DockWindow, Edges> moves = Insert(line, cross, isEdge, wanted, least, out place, out bool isTight);
            if (!isTight || hole == null || !(Without(hole.Value) is DockTiles filled))
                return moves;

            Dictionary<DockWindow, Edges> better = filled.Insert(line, cross, isEdge, wanted, least, out Edges there, out isTight);
            if (better == null)
                return moves;
            place = there;
            foreach (DockTile tile in filled.tiles.Where(tile => tile.Window != null && !better.ContainsKey(tile.Window) && tiles.Any(old => old.Window == tile.Window && old.At.Bounds != tile.At.Bounds)))
                better[tile.Window] = tile.At;
            return better;
        }

        private Dictionary<DockWindow, Edges> Insert(int line, int cross, bool isEdge, int wanted, int least, out Edges place, out bool isTight)
        {
            place = new Edges();
            isTight = false;
            if (!FindRoom(line, cross, isEdge, out Edges room))
                return null;

            List<DockTile> before = tiles.Where(tile => IsIn(tile.At, room) && tile.At.Left + tile.At.Right < 2 * line).ToList(), after = tiles.Where(tile => IsIn(tile.At, room) && !before.Contains(tile)).ToList();
            int from = before.Count > 0 ? before.Max(tile => tile.At.Right) : room.Left, to = after.Count > 0 ? after.Min(tile => tile.At.Left) : room.Right;
            int gaps = (before.Count > 0 ? gap : 0) + (after.Count > 0 ? gap : 0);
            List<Piece> left = PiecesOf(before, room.Left, from, false), right = PiecesOf(after, to, room.Right, true);

            // the free places first, the nearest one before the others
            List<Piece> all = left.Concat(right).ToList(), free = all.Where(piece => piece.Spare > 0).OrderBy(piece => piece.Start < line ? line - piece.Start : piece.Start - line).ToList();
            int spare = to - from + free.Sum(piece => piece.Spare) - gaps;
            int part = (int)(room.Width * Math.Max(1.0 / 3, 1.0 / (1 + Depth(before.Concat(after)))));
            int size = Math.Min(Math.Min(wanted, Math.Max(part, spare)), room.Width - gaps);
            isTight = size > spare || size < wanted;

            foreach (int width in new[] { size, (size + least) / 2, least })
            {
                if (width < least || width > size)
                    continue;
                foreach (Piece piece in all)
                    piece.Size = piece.Length;
                int needed = width + gaps - (to - from);
                foreach (Piece piece in free)
                {
                    int taken = Math.Max(0, Math.Min(piece.Spare, needed));
                    piece.Size -= taken;
                    needed -= taken;
                }
                if (needed > 0 && !Shrink(all, before.Concat(after), needed))
                    continue;

                double end = Lay(left, room.Left, out Dictionary<int, int> places), rest = right.Sum(piece => piece.Size);
                Lay(right, end + gaps + width + Math.Max(0, Round(room.Right - rest - end - gaps - width)), out Dictionary<int, int> others);
                // at the right edge it stays there, everywhere else it goes next to what is on its left
                int x = after.Count == 0 && isEdge && line != room.Left ? room.Right - width : before.Count > 0 ? Round(end) + gap : room.Left;
                place = new Edges { Left = x, Top = room.Top, Right = x + width, Bottom = room.Bottom };
                Dictionary<DockWindow, Edges> moves = new Dictionary<DockWindow, Edges>();
                foreach (DockTile tile in before.Concat(after))
                {
                    Edges its = tile.At;
                    its.Left = (before.Contains(tile) ? places : others)[its.Left];
                    its.Right = (before.Contains(tile) ? places : others)[its.Right];
                    if (its.Bounds != tile.At.Bounds)
                        moves[tile.Window] = its;
                }
                return moves;
            }
            return null;
        }

        private static bool IsIn(Edges at, Edges room) => at.Left >= room.Left && at.Right <= room.Right && at.Top >= room.Top && at.Bottom <= room.Bottom;

        // how far the place at this line reaches up and down, and which windows left and right of it can give way
        private bool FindRoom(int line, int cross, bool isEdge, out Edges room)
        {
            room = area;
            bool IsBefore(DockTile tile) => tile.At.Left + tile.At.Right < 2 * line;
            if (!isEdge)
            {
                List<DockTile> beside = tiles.Where(tile => Math.Abs((IsBefore(tile) ? tile.At.Right : tile.At.Left) - line) <= gap).ToList();
                // only those that hang together at this line
                Edges span = new Edges { Top = cross, Bottom = cross + 1 };
                for (bool isGrowing = true; isGrowing;)
                {
                    isGrowing = false;
                    foreach (DockTile tile in beside.Where(tile => tile.At.Top < span.Bottom + 2 * gap && tile.At.Bottom > span.Top - 2 * gap && (tile.At.Top < span.Top || tile.At.Bottom > span.Bottom)))
                    {
                        span.Top = Math.Min(span.Top, tile.At.Top);
                        span.Bottom = Math.Max(span.Bottom, tile.At.Bottom);
                        isGrowing = true;
                        break;
                    }
                }
                room.Top = span.Top;
                room.Bottom = span.Bottom;
            }
            foreach (DockTile tile in tiles.Where(tile => tile.IsFixed || (tile.At.Left < line - gap && tile.At.Right > line + gap)))
            {
                if (tile.At.Bottom <= cross)
                    room.Top = Math.Max(room.Top, tile.At.Bottom + gap);
                else if (tile.At.Top > cross)
                    room.Bottom = Math.Min(room.Bottom, tile.At.Top - gap);
                else if (!tile.IsFixed)
                    return false;
            }
            for (bool isShrinking = true; isShrinking;)
            {
                isShrinking = false;
                foreach (DockTile tile in tiles)
                {
                    if (tile.At.Left >= room.Right || tile.At.Right <= room.Left || tile.At.Top >= room.Bottom || tile.At.Bottom <= room.Top || (IsIn(tile.At, room) && !tile.IsFixed))
                        continue;
                    if (IsBefore(tile))
                        room.Left = Math.Max(room.Left + 1, tile.At.Right + gap);
                    else
                        room.Right = Math.Min(room.Right - 1, tile.At.Left - gap);
                    isShrinking = true;
                }
            }
            return room.Width > 0 && room.Height > 0 && room.Left <= line + gap && room.Right >= line - gap;
        }

        // the part between two edges, of any of the windows
        private class Piece
        {
            public int Start, Length;
            // how much of a free place can go, and what can only shrink along with the windows over it
            public int Spare;
            public bool IsCovered;
            public double Size;
        }

        private List<Piece> PiecesOf(List<DockTile> those, int start, int end, bool isAfter)
        {
            List<int> edges = those.SelectMany(tile => new[] { tile.At.Left, tile.At.Right }).Concat(new[] { start, end }).Distinct().OrderBy(edge => edge).ToList();
            List<Piece> pieces = new List<Piece>();
            for (int i = 0; i + 1 < edges.Count; i++)
            {
                int left = edges[i], right = edges[i + 1];
                bool isEmpty = !those.Any(tile => tile.At.Left < right && tile.At.Right > left);
                bool isGap = those.Any(a => a.At.Right <= left && those.Any(b => b.At.Left >= right && b.At.Left - a.At.Right <= 3 * gap && IsBesideRow(a.At, b.At)));
                bool isOuter = isAfter ? i + 2 == edges.Count : i == 0;
                pieces.Add(new Piece { Start = left, Length = right - left, Spare = isEmpty ? Math.Max(0, right - left - (isOuter ? 0 : gap)) : 0, IsCovered = !isEmpty && !isGap });
            }
            return pieces;
        }

        // all windows give the same share, except those that are at their smallest already
        private static bool Shrink(List<Piece> pieces, IEnumerable<DockTile> those, int needed)
        {
            HashSet<Piece> open = new HashSet<Piece>(pieces.Where(piece => piece.IsCovered));
            double wanted = pieces.Sum(piece => piece.Size) - needed;
            while (open.Count > 0)
            {
                double kept = pieces.Where(piece => !open.Contains(piece)).Sum(piece => piece.Size), share = (wanted - kept) / open.Sum(piece => piece.Length);
                if (share <= 0)
                    return false;
                // the one that needs the most goes first, since others can have the same pieces
                double most = share;
                List<Piece> held = null;
                foreach (DockTile tile in those)
                {
                    List<Piece> its = pieces.Where(piece => piece.Start >= tile.At.Left && piece.Start < tile.At.Right).ToList(), shrinking = its.Where(open.Contains).ToList();
                    if (shrinking.Count == 0)
                        continue;
                    // one more for the rounding
                    double least = (Math.Min(tile.MinWidth + 1, tile.At.Width) - its.Except(shrinking).Sum(piece => piece.Size)) / shrinking.Sum(piece => piece.Length);
                    if (least > most)
                    {
                        most = least;
                        held = shrinking;
                    }
                }
                foreach (Piece piece in held ?? open.ToList())
                {
                    piece.Size = piece.Length * most;
                    open.Remove(piece);
                }
                if (held == null)
                    return true;
            }
            return Math.Abs(pieces.Sum(piece => piece.Size) - wanted) < 1;
        }

        // the same for a number and that number moved by whole pixels
        private static int Round(double number) => (int)Math.Floor(Math.Floor(number * 1024 + 0.5) / 1024 + 0.5);

        // where each edge goes
        private static double Lay(List<Piece> pieces, double at, out Dictionary<int, int> places)
        {
            places = new Dictionary<int, int>();
            foreach (Piece piece in pieces)
            {
                places[piece.Start] = Round(at);
                at += piece.Size;
                places[piece.Start + piece.Length] = Round(at);
            }
            return at;
        }

        // how many are beside each other
        private static int Depth(IEnumerable<DockTile> those)
        {
            List<(DockTile Tile, int Depth)> found = new List<(DockTile, int)>();
            foreach (DockTile tile in those.OrderBy(tile => tile.At.Left))
                found.Add((tile, 1 + found.Where(other => other.Tile.At.Right <= tile.At.Left && IsBesideRow(other.Tile.At, tile.At)).Select(other => other.Depth).DefaultIfEmpty().Max()));
            return found.Select(item => item.Depth).DefaultIfEmpty().Max();
        }

        // the windows along one side of a place that is free now take it over
        private DockTiles Without(Edges hole)
        {
            List<(List<DockTile> Those, DockSide Side, int Length)> found = new List<(List<DockTile>, DockSide, int)>();
            foreach (DockSide side in new[] { DockSide.Left, DockSide.Right, DockSide.Top, DockSide.Bottom })
            {
                bool isRow = side == DockSide.Left || side == DockSide.Right;
                List<DockTile> those = tiles.Where(tile => !tile.IsFixed && IsAt(tile.At, hole, side)).ToList();
                int from = isRow ? hole.Top : hole.Left, to = isRow ? hole.Bottom : hole.Right;
                int first = those.Select(tile => isRow ? tile.At.Top : tile.At.Left).DefaultIfEmpty(int.MaxValue).Min(), last = those.Select(tile => isRow ? tile.At.Bottom : tile.At.Right).DefaultIfEmpty(int.MinValue).Max();
                int covered = those.Sum(tile => (isRow ? tile.At.Height : tile.At.Width) + gap);
                if (those.Count > 0 && Math.Abs(first - from) <= 2 && Math.Abs(last - to) <= 2 && covered >= to - from - gap)
                    found.Add((those, side, to - from));
            }
            if (found.Count == 0 || tiles.Any(tile => IsOver(tile.At, hole)))
                return null;

            (List<DockTile> its, DockSide where, int _) = found.OrderByDescending(item => item.Length).First();
            return new DockTiles(area, tiles.Select(tile =>
            {
                Edges at = tile.At;
                if (its.Contains(tile))
                {
                    if (where == DockSide.Left)
                        at.Right = hole.Right;
                    else if (where == DockSide.Right)
                        at.Left = hole.Left;
                    else if (where == DockSide.Top)
                        at.Bottom = hole.Bottom;
                    else
                        at.Top = hole.Top;
                }
                return tile.Placed(at);
            }), gap);
        }

        private bool IsAt(Edges its, Edges hole, DockSide side)
        {
            bool isRow = side == DockSide.Left || side == DockSide.Right;
            if (isRow ? !IsBesideRow(its, hole) : Math.Min(its.Right, hole.Right) <= Math.Max(its.Left, hole.Left))
                return false;
            int space = side == DockSide.Left ? hole.Left - its.Right : side == DockSide.Right ? its.Left - hole.Right : side == DockSide.Top ? hole.Top - its.Bottom : its.Top - hole.Bottom;
            return Math.Abs(space - gap) <= 2;
        }

        // the windows that share the right border of this one: those with the same right edge, and those across from them
        public static void ShareBorder(List<DockTile> tiles, DockTile moved, int gap, out List<DockTile> same, out List<DockTile> across)
        {
            same = new List<DockTile> { moved };
            across = new List<DockTile>();
            int edge = moved.At.Right;
            for (bool isGrowing = true; isGrowing;)
            {
                List<DockTile> here = same, there = across;
                List<DockTile> more = tiles.Where(tile => !tile.IsFixed && !there.Contains(tile) && !here.Contains(tile) && Math.Abs(tile.At.Left - edge - gap) <= 2 && here.Any(other => IsBesideRow(other.At, tile.At))).ToList();
                across.AddRange(more);
                List<DockTile> others = tiles.Where(tile => !tile.IsFixed && !there.Contains(tile) && !here.Contains(tile) && Math.Abs(tile.At.Right - edge) <= 2 && there.Any(other => IsBesideRow(other.At, tile.At))).ToList();
                same.AddRange(others);
                isGrowing = more.Count + others.Count > 0;
            }
        }
    }
}
