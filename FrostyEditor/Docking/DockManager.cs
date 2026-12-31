using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace FrostyEditor.Docking
{
    // [Fork] every panel of the Unreal layout and where it is. A panel out in its own window, or closed, keeps its place in the main window
    public partial class DockManager
    {
        private readonly Dictionary<string, DockPiece> pieces = new Dictionary<string, DockPiece>();
        private readonly HashSet<string> closed = new HashSet<string>();
        private readonly List<DockWindow> windows = new List<DockWindow>();
        private bool isLoading;

        public DockSite Main { get; }
        public IEnumerable<DockPiece> Pieces => pieces.Values;
        public IReadOnlyList<DockWindow> Windows => windows;
        public IEnumerable<DockSite> Sites => windows.Where(window => window.IsVisible).Select(window => window.Site).Concat(new[] { Main });

        // the window that owns the others, so they come to the front and minimize together
        public Window Owner { get; set; }

        public event EventHandler Changed;
        public event EventHandler<DockWindow> WindowCreated;

        // the main window is closed
        public bool IsOver { get; set; }

        public DockManager()
        {
            Main = new DockSite(this, null);
        }

        public void Add(DockPiece piece)
        {
            if (!pieces.ContainsKey(piece.Id))
                pieces.Add(piece.Id, piece);
        }

        public DockPiece Find(string id) => id != null && pieces.TryGetValue(id, out DockPiece piece) ? piece : null;

        public bool IsOpen(string id) => Find(id) != null && !closed.Contains(id) && GroupOf(id) != null && (!IsApart || WindowOf(id) != null);

        public DockWindow WindowOf(string id) => windows.FirstOrDefault(window => GroupIn(window.Site, id) != null);

        // seen right now, and not behind another tab
        public bool IsInFront(string id) => IsOpen(id) && GroupOf(id) is DockTabs group && group.IsShown && group.Front?.Id == id;

        // like that, and not under another window of the Editor's
        public bool IsSeen(string id)
        {
            DockWindow window = WindowOf(id);
            return IsInFront(id) && (window == null || (window.WindowState != WindowState.Minimized && !windows.Any(other => other != window && other.IsVisible && DockScreen.IsCovering(other, window))));
        }

        public bool IsVisible(DockPiece piece, DockSite site)
        {
            if (site == null || closed.Contains(piece.Id))
                return false;
            return site.IsFloating || (piece.IsFitting && WindowOf(piece.Id) == null);
        }

        private static DockTabs GroupIn(DockSite site, string id) => site.Root?.Groups.FirstOrDefault(group => group.Ids.Contains(id));

        private DockTabs GroupOf(string id) => windows.Select(window => GroupIn(window.Site, id)).FirstOrDefault(group => group != null) ?? GroupIn(Main, id);

        internal void OnChanged()
        {
            if (!isLoading)
                Changed?.Invoke(this, EventArgs.Empty);
        }

        // after an asset was opened, closed or picked: panels with nothing to show step aside
        public void Refresh()
        {
            foreach (DockPiece piece in pieces.Values)
            {
                piece.Refresh();
                if (piece.InCaption && WindowOf(piece.Id) == null)
                    piece.InCaption = false;
            }
            Main.Refresh();
            foreach (DockWindow window in windows)
                window.Refresh();
        }

        public void Pick(DockTabs group, DockPiece piece)
        {
            if (group.Front == piece)
                return;
            if (group.Open != piece.Id)
                group.Before = group.Open;
            group.Open = group.Kept = piece.Id;
            Refresh();
            OnChanged();
        }

        public void Show(string id)
        {
            if (Find(id) == null)
                return;
            closed.Remove(id);
            if (IsApart && WindowOf(id) == null)
                DockByDocuments(id);
            DockTabs group = GroupOf(id) ?? Place(id);
            if (group.Open != id)
                group.Before = group.Open;
            group.Open = group.Kept = id;
            Refresh();
            DockWindow window = WindowOf(id);
            if (window != null)
            {
                window.Show();
                if (window.WindowState == WindowState.Minimized)
                    window.WindowState = WindowState.Normal;
                window.Activate();
            }
            OnChanged();
        }

        public void Close(string id)
        {
            if (Find(id) == null || !closed.Add(id))
                return;
            isBrowserAside &= id != DockNode.Browser;
            Refresh();
            OnChanged();
        }

        // for a button that shows a panel and hides it again. The panel keeps its place and size
        public void Hide(string id)
        {
            closed.UnionWith(AlongWith(id));
            isBrowserAside &= id != DockNode.Browser;
            Refresh();
            OnChanged();
        }

        public void Unhide(string id)
        {
            closed.ExceptWith(AlongWith(id));
            Show(id);
        }

        // back to the tab before this one. Without other tabs the panel hides
        public void StepBack(string id)
        {
            DockTabs group = GroupOf(id);
            DockPiece other = group.Shown.FirstOrDefault(piece => piece.Id == group.Before && piece.Id != id) ?? group.Shown.FirstOrDefault(piece => piece.Id != id);
            if (other != null)
                Pick(group, other);
            else
                Close(id);
        }

        private DockTabs Place(string id)
        {
            DockTabs group = GroupIn(Main, Find(id)?.Neighbor) ?? GroupIn(Main, "log") ?? Main.Root?.Groups.LastOrDefault(item => !item.IsDocuments);
            if (group == null)
            {
                group = new DockTabs(this) { Size = 330 };
                if (Main.Root == null)
                    Main.Root = group;
                else
                    Beside(Main, null, group, DockSide.Right);
            }
            group.Ids.Add(id);
            return group;
        }

        // panels the layout doesn't know, such as those of a new plugin, are tabs behind their neighbor
        private void PlaceNew()
        {
            foreach (DockPiece piece in pieces.Values.Where(piece => !piece.IsDocuments))
            {
                bool isNew = GroupOf(piece.Id) == null;
                if (GroupIn(Main, piece.Id) == null)
                    Place(piece.Id);
                if (isNew && closed.Contains(piece.Neighbor))
                    closed.Add(piece.Id);
                if (IsApart && !closed.Contains(piece.Id) && WindowOf(piece.Id) == null)
                    windows.Select(window => GroupIn(window.Site, piece.Neighbor)).FirstOrDefault(group => group != null)?.Ids.Add(piece.Id);
            }
        }

        private void Remove(string id, bool fromMainToo)
        {
            foreach (DockWindow window in windows.ToList())
                RemoveFrom(window.Site, GroupIn(window.Site, id), id);
            if (fromMainToo)
                RemoveFrom(Main, GroupIn(Main, id), id);
        }

        private void RemoveFrom(DockSite site, DockTabs group, string id)
        {
            if (group == null)
                return;
            group.Ids.Remove(id);
            if (group.Open == id)
                group.Open = group.Ids.FirstOrDefault(other => Find(other) is DockPiece piece && IsVisible(piece, site));
            if (group.Ids.Count > 0)
                return;

            DockSplit split = group.Parent;
            if (split == null)
            {
                site.Root = null;
                return;
            }
            split.Take(group);
            if (split.Items.Count > 1)
                return;

            DockNode last = split.Take(split.Items[0]);
            last.Size = split.Size;
            if (split.Parent != null)
                split.Parent.Swap(split, last);
            else
                site.Root = last;
        }

        public void Dock(string id, DockTarget target)
        {
            DockTabs group = target.Group;
            if (target.Side == DockSide.Middle && group != null)
            {
                int index = target.Index < 0 ? group.Ids.Count : target.Index;
                int old = group.Ids.IndexOf(id);
                if (old >= 0)
                    group.Ids.RemoveAt(old);
                group.Ids.Insert(Math.Min(old >= 0 && index > old ? index - 1 : index, group.Ids.Count), id);

                // its old place in the main window stays while it goes to another window
                foreach (DockSite site in windows.Select(window => window.Site).Concat(target.Site.IsFloating ? new DockSite[0] : new[] { Main }))
                {
                    foreach (DockTabs other in site.Root.Groups.Where(item => item != group && item.Ids.Contains(id)).ToList())
                        RemoveFrom(site, other, id);
                }
                group.Open = group.Kept = id;
            }
            else
            {
                DockTabs added = new DockTabs(this) { Open = id };
                Remove(id, !target.Site.IsFloating);
                added.Ids.Add(id);
                if (target.Site.Root == null)
                    target.Site.Root = added;
                else
                    Beside(target.Site, group?.Ids.Count > 0 ? group : null, added, target.Side == DockSide.Middle ? DockSide.Right : target.Side);
            }
            closed.Remove(id);
            CloseEmptyWindows();
            Refresh();
            OnArranged();
        }

        private void Beside(DockSite site, DockNode node, DockTabs added, DockSide side)
        {
            node = node ?? site.Root;
            bool rows = side == DockSide.Top || side == DockSide.Bottom;
            bool first = side == DockSide.Left || side == DockSide.Top;
            double room = rows ? node.View.ActualHeight : node.View.ActualWidth;
            if (room < 60)
                room = rows ? 600 : 1200;
            bool isEdge = node == site.Root;
            double size = Math.Round(room * (node.HasDocuments || isEdge ? 0.27 : 0.5));

            DockSplit split = node as DockSplit;
            if (split != null && split.Rows == rows && isEdge)
            {
                split.Insert(first ? 0 : split.Items.Count, added);
            }
            else if (node.Parent != null && node.Parent.Rows == rows)
            {
                split = node.Parent;
                split.Insert(split.Items.IndexOf(node) + (first ? 0 : 1), added);
                if (!node.HasDocuments)
                    node.Size = Math.Max(1, room - size);
            }
            else
            {
                DockSplit wrap = new DockSplit(this, rows) { Size = node.Size };
                if (node.Parent != null)
                    node.Parent.Swap(node, wrap);
                else
                    site.Root = wrap;
                node.Size = Math.Max(1, room - size);
                wrap.Insert(0, node);
                wrap.Insert(first ? 0 : 1, added);
            }
            added.Size = size;
        }

        // the window that only has this panel, which moves with it
        internal DockWindow OwnWindow(string id) => WindowOf(id) is DockWindow window && window.Site.Root.Groups.SelectMany(group => group.Ids).Count() == 1 ? window : null;

        // the window for a panel that is held at that point, by the start of its tab or where it was grabbed
        internal Int32Rect PlaceAt(string id, Point at, Vector? grabbed = null)
        {
            double scale = DockScreen.ScaleOf(Owner);
            Point corner = at - (grabbed ?? new Vector(60 * scale, 14 * scale));
            Size size = Find(id).FloatSize;
            Int32Rect was = OwnWindow(id)?.Bounds ?? new Int32Rect(0, 0, (int)(size.Width * scale), (int)(size.Height * scale));
            return new Int32Rect((int)corner.X, (int)corner.Y, was.Width, was.Height);
        }

        internal void Float(string id, DockLanding landing)
        {
            Float(id, landing.Place.Bounds);
            MakeRoom(landing);
        }

        internal void MakeRoom(DockLanding landing)
        {
            if (!landing.IsInsert)
                return;
            foreach (KeyValuePair<DockWindow, DockScreen.Edges> move in landing.Moves.Where(move => windows.Contains(move.Key)))
                move.Key.MoveTo(move.Value.Bounds);
            OnArranged();
        }

        public DockWindow Float(string id, Int32Rect bounds)
        {
            DockPiece piece = Find(id);
            if (piece == null)
                return null;
            if (OwnWindow(id) is DockWindow old)
            {
                old.MoveTo(bounds);
                OnArranged();
                return old;
            }

            Remove(id, false);
            closed.Remove(id);
            CloseEmptyWindows();
            DockWindow window = OpenWindow(new DockTabs(this) { Ids = { id }, Open = id }, DockScreen.OnScreen(bounds), false);
            Refresh();
            window.Activate();
            OnArranged();
            return window;
        }

        // back to the place it had in the main window
        public void DockBack(DockWindow window)
        {
            if (IsApart && window.Site.Root?.HasDocuments == true)
            {
                PullTogether();
                return;
            }
            if (IsApart)
            {
                string open = window.Site.Root?.Groups.FirstOrDefault(group => group.IsShown)?.Front?.Id;
                foreach (string id in window.Site.Root?.Groups.SelectMany(group => group.Ids).ToList() ?? new List<string>())
                {
                    DockByDocuments(id);
                    if (Find(id) == null)
                        RemoveFrom(window.Site, GroupIn(window.Site, id), id);
                }
                CloseEmptyWindows();
                if (GroupOf(open) is DockTabs front)
                    Pick(front, Find(open));
                return;
            }
            foreach (string id in window.Site.Root?.Groups.SelectMany(group => group.Ids).ToList() ?? new List<string>())
            {
                RemoveFrom(window.Site, GroupIn(window.Site, id), id);
                DockTabs group = GroupIn(Main, id) ?? (Find(id) != null ? Place(id) : null);
                if (group != null && !closed.Contains(id))
                    group.Open = id;
            }
            CloseEmptyWindows();
            if (windows.Count == 0)
                IsApart = false;
            Refresh();
            OnChanged();
        }

        // the main window is only a bar then, so the window with the open assets takes the panel, on the side it has in the main window
        private void DockByDocuments(string id)
        {
            DockSite site = WindowOf(DockNode.Documents)?.Site;
            if (site == null || Find(id) == null)
                return;
            bool wasClosed = closed.Contains(id);
            DockTabs usual = GroupIn(Main, id);
            DockTabs group = usual == null ? null : site.Root.Groups.FirstOrDefault(item => !item.IsDocuments && item.Ids.Any(usual.Ids.Contains));
            DockSide side = group == null ? SideInMain(usual) : DockSide.Middle;
            if (group == null && usual?.Parent != null && !usual.Parent.HasDocuments)
            {
                // the panel above or below it in the main window may be here already
                int Row(DockTabs item) => usual.Parent.Items.FindIndex(node => node.Groups.Any(other => other.Ids.Any(item.Ids.Contains)));
                group = site.Root.Groups.FirstOrDefault(item => !item.IsDocuments && Row(item) >= 0);
                if (group != null)
                    side = Row(group) < usual.Parent.Items.IndexOf(usual) ? (usual.Parent.Rows ? DockSide.Bottom : DockSide.Right) : usual.Parent.Rows ? DockSide.Top : DockSide.Left;
            }
            Dock(id, new DockTarget { Site = site, Group = group, Side = side, Index = -1 });
            if (wasClosed)
                Close(id);
        }

        private DockSide SideInMain(DockTabs group)
        {
            for (DockNode node = group; node?.Parent != null; node = node.Parent)
            {
                int documents = node.Parent.Items.FindIndex(item => item.HasDocuments);
                if (documents < 0)
                    continue;
                bool isFirst = node.Parent.Items.IndexOf(node) < documents;
                return node.Parent.Rows ? (isFirst ? DockSide.Top : DockSide.Bottom) : isFirst ? DockSide.Left : DockSide.Right;
            }
            return DockSide.Right;
        }

        private DockWindow OpenWindow(DockNode root, Int32Rect bounds, bool isMaximized)
        {
            DockWindow window = new DockWindow(this, bounds, isMaximized);
            window.Site.Root = root;
            windows.Add(window);
            WindowCreated?.Invoke(this, window);
            return window;
        }

        private void CloseEmptyWindows()
        {
            foreach (DockWindow window in windows.Where(window => window.Site.Root == null).ToList())
            {
                windows.Remove(window);
                window.Discard();
            }
        }

        // the X of a window closes its panels, and they come back in the same window
        internal void CloseWindow(DockWindow window)
        {
            if (window.Site.Root == null || IsOver)
                return;
            if (window.Site.Root.HasDocuments)
            {
                DockBack(window);
                return;
            }
            foreach (DockPiece piece in window.Site.Root.Groups.SelectMany(group => group.Shown).ToList())
                closed.Add(piece.Id);
            Refresh();
            OnChanged();
        }

        private void CloseAllWindows()
        {
            foreach (DockWindow window in windows.ToList())
            {
                windows.Remove(window);
                window.Site.Root = null;
                window.Discard();
            }
        }

        private JArray WindowsToJson() => new JArray(windows.Where(window => window.Site.Root != null).Select(window =>
        {
            Int32Rect bounds = window.Bounds;
            return new JObject { ["bounds"] = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", bounds.X, bounds.Y, bounds.Width, bounds.Height), ["max"] = window.IsFull, ["root"] = window.Site.Root.ToJson() };
        }));

        private void LoadWindows(JArray json)
        {
            foreach (JObject item in json.OfType<JObject>())
            {
                DockNode root = DockNode.FromJson(this, item["root"] as JObject);
                if (root != null && BoundsIn(item) is Int32Rect bounds)
                    OpenWindow(root, DockScreen.OnScreen(bounds), (bool?)item["max"] ?? false);
            }
        }

        public JObject Save()
        {
            return new JObject
            {
                ["main"] = Main.Root?.ToJson(),
                ["closed"] = new JArray(closed.OrderBy(id => id, StringComparer.Ordinal)),
                ["drawer"] = HasDrawer,
                ["aside"] = isBrowserAside,
                ["windows"] = WindowsToJson(),
                ["apart"] = IsApart,
                ["lastApart"] = lastApart,
                ["refit"] = refit,
                ["byHand"] = IsArranged,
                ["taken"] = Taken,
                ["otherwise"] = otherwise
            };
        }

        public void Load(JObject json)
        {
            isLoading = true;
            try
            {
                CloseAllWindows();
                LoadMain(json);
                LoadWindows(json["windows"] as JArray ?? new JArray());
                if (json["lastApart"] == null)
                {
                    refit = lastApart != null;
                    RefitOthers();
                }
                else
                {
                    lastApart = json["lastApart"] as JArray;
                    refit = (bool?)json["refit"] ?? false;
                    isMoved = (bool?)json["byHand"] ?? true;
                    Taken = (string)json["taken"] ?? "";
                    otherwise = json["otherwise"]?.DeepClone() as JObject ?? new JObject();
                }
                IsApart = ((bool?)json["apart"] ?? false) && windows.Count > 0;
                opensAll = !((bool?)json["apart"] ?? false) && lastApart == null;
                PlaceNew();
            }
            finally
            {
                isLoading = false;
            }
            Refresh();
        }

        private void LoadMain(JObject json)
        {
            closed.Clear();
            Main.Root = DockNode.FromJson(this, json["main"] as JObject);
            foreach (string id in (json["closed"] as JArray ?? new JArray()).Select(id => (string)id).Where(id => id != null && id != DockNode.Documents))
                closed.Add(id);
            if (GroupIn(Main, DockNode.Documents) == null && Find(DockNode.Documents) != null)
            {
                DockTabs documents = new DockTabs(this) { Ids = { DockNode.Documents }, Open = DockNode.Documents };
                if (Main.Root == null)
                    Main.Root = documents;
                else
                    Beside(Main, null, documents, DockSide.Right);
            }
            HasDrawer = (bool?)json["drawer"] ?? (closed.Contains(DockNode.Browser) && GroupIn(Main, DockNode.Browser)?.Ids.Contains("log") == true);
            isBrowserAside = (bool?)json["aside"] ?? HasDrawer;
        }

        // the layout is switched off: every panel's content can go back to where it came from
        public void Clear()
        {
            isLoading = true;
            CloseAllWindows();
            Main.Root = null;
            foreach (DockPiece piece in pieces.Values)
            {
                (piece.Host.Parent as Panel)?.Children.Remove(piece.Host);
                piece.Content = null;
                piece.Header = null;
            }
            pieces.Clear();
            closed.Clear();
            ForgetApart();
            IsApart = false;
            isLoading = false;
        }

        public void BringOnScreen()
        {
            foreach (DockWindow window in windows)
                window.BringOnScreen();
        }

        internal void OpenTabMenu(DockTab tab) => OpenMenu(tab, tab.Piece, WindowOf(tab.Piece.Id));

        internal void OpenMenu(UIElement target, DockPiece piece, DockWindow window)
        {
            ContextMenu menu = new ContextMenu { PlacementTarget = target };
            void Add(string text, Action action) 
            {
                MenuItem item = new MenuItem { Header = text };
                item.Click += (s, e) => action();
                menu.Items.Add(item);
            }

            if (window == null && piece != null)
                Add("Move to Its Own Window", () => Float(piece.Id, PlaceAt(piece.Id, tabPoint(target))));
            if (window != null)
            {
                if (window.Site.Root?.HasDocuments != true)
                    Add(IsApart ? "Into the Window with the Open Assets" : "Back into the Main Window", () => DockBack(window));
                List<System.Windows.Forms.Screen> screens = DockScreen.Reachable;
                if (screens.Count > 1)
                {
                    MenuItem move = new MenuItem { Header = "Move to Monitor" };
                    for (int i = 0; i < screens.Count; i++)
                    {
                        System.Drawing.Rectangle area = screens[i].WorkingArea;
                        MenuItem item = new MenuItem { Header = (i + 1) + (screens[i].Primary ? " (main monitor)" : " (" + screens[i].Bounds.Width + " x " + screens[i].Bounds.Height + ")") };
                        item.Click += (s, e) => window.MoveTo(area);
                        move.Items.Add(item);
                    }
                    menu.Items.Add(move);
                }
                Add("Everything Back in One Window", PullTogether);
            }
            if (piece != null && !piece.IsDocuments)
            {
                menu.Items.Add(new Separator());
                Add("Close " + piece.Title, () => Close(piece.Id));
            }
            menu.IsOpen = true;

            Point tabPoint(UIElement element) => element.PointToScreen(new Point(40, 60));
        }
    }
}
