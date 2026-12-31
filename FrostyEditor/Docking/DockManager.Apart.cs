using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using Rectangle = System.Drawing.Rectangle;

namespace FrostyEditor.Docking
{
    // every panel out in windows over the monitors, and an arrangement of the main window carried over to them
    public partial class DockManager
    {
        internal const int WindowGap = 8;

        private class WindowPlace
        {
            public List<string> Ids;
            public string Open;
            public Int32Rect Bounds;
        }

        private JArray lastApart;
        // another arrangement was picked since then
        private bool refit;
        // the same two for when the Scenery Editor was on another monitor, or on none. Only what was arranged by hand
        private JObject otherwise = new JObject();
        // the next time the panels go out, the closed ones come along
        private bool opensAll = true;
        private bool isMoved;
        // the Content Browser was put away for the drawer, and not closed by hand
        private bool isBrowserAside;

        // changed by hand since the panels were spread
        public bool IsArranged => isMoved || (IsApart && windows.Any(window => window.IsVisible && window.IsFull));

        // the monitors that the Scenery Editor had to itself when the panels were spread
        public string Taken { get; private set; } = "";

        // the panels are spread over the monitors, and the main window is only the bar with the menus
        public bool IsApart { get; private set; }

        // the Content Browser has no place in the main window and slides up from the status row
        public bool HasDrawer { get; private set; }

        // where the windows were the last time, else at these places. With fit the panels go together as they do in the main window, drawn for that size
        public void PullApart(IEnumerable<KeyValuePair<string[], Int32Rect>> places, Size drawn, bool fit, string taken)
        {
            // arranged while the Scenery Editor was open, so there is nothing to go back to
            bool stays = taken.Length == 0 && Taken.Length > 0 && otherwise[taken] == null && IsArranged;
            if (stays && IsApart)
            {
                Taken = taken;
                OnChanged();
                return;
            }

            isLoading = true;
            if (taken != Taken && !stays)
            {
                if (IsApart)
                    lastApart = WindowsToJson();
                PickLast(taken);
            }
            Taken = taken;
            if (IsLost(lastApart))
                ForgetLast();
            if (lastApart != null && !refit)
            {
                CloseAllWindows();
                LoadWindows(lastApart);
                if (HasDrawer && isBrowserAside && AreaOf(DockNode.Browser) != AreaOf(DockNode.Documents))
                    closed.ExceptWith(AlongWith(DockNode.Browser));
            }
            else
            {
                List<WindowPlace> wanted = places.Select(place => new WindowPlace { Ids = place.Key.ToList(), Open = place.Key[0], Bounds = place.Value }).ToList();
                if (lastApart != null)
                    wanted = PlacesIn(lastApart);
                if (fit || lastApart != null)
                    wanted = Fit(wanted, drawn);
                else if (opensAll)
                    closed.ExceptWith(wanted.SelectMany(place => place.Ids));
                if (lastApart == null)
                    isMoved = false;
                MoveWindows(wanted);
            }
            ForgetLast();
            opensAll = false;
            IsApart = true;
            PlaceNew();
            isLoading = false;
            Refresh();
            OnChanged();
        }

        // another arrangement while every panel has a window: each stays on its monitor, in the room the panels take up there now
        public void Rearrange(JObject json, Size drawn)
        {
            isLoading = true;
            List<WindowPlace> now = windows.Where(window => window.Site.Root != null).Select(window => new WindowPlace
            {
                Ids = window.Site.Root.Groups.SelectMany(group => group.Ids).ToList(),
                Bounds = window.IsFull ? DockScreen.AreaOf(window.Bounds) : window.Bounds
            }).ToList();
            LoadMain(json);
            ForgetLast();
            RefitOthers();
            PlaceNew();
            MoveWindows(Fit(now, drawn));
            isLoading = false;
            Refresh();
            OnChanged();
        }

        public void PullTogether()
        {
            if (IsApart)
            {
                lastApart = WindowsToJson();
                isMoved = IsArranged;
            }
            CloseAllWindows();
            IsApart = false;
            if (HasDrawer)
                PutAside(AlongWith(DockNode.Browser));
            Refresh();
            OnChanged();
        }

        // panels on a monitor that is gone, or that the mouse can't get to
        public static bool IsLost(JArray windows) => windows?.OfType<JObject>().Any(window => BoundsIn(window) is Int32Rect bounds && !DockScreen.IsReachable(bounds)) == true;

        // are any of them, or of the ones from the last time, on these monitors
        public bool IsOn(List<System.Windows.Forms.Screen> screens) =>
            (IsApart ? windows.Where(window => window.IsVisible).Select(window => window.Bounds) : PlacesIn(lastApart ?? new JArray()).Select(place => place.Bounds)).Any(bounds => screens.Contains(DockScreen.ScreenOf(bounds)));

        public bool HasLast => lastApart != null;

        public void ForgetApart(bool opensClosed = true)
        {
            ForgetLast();
            otherwise = new JObject();
            isMoved = false;
            opensAll |= opensClosed;
        }

        // the places that belong to this state of the Scenery Editor
        private void PickLast(string taken)
        {
            JObject there = otherwise[taken] as JObject;
            otherwise.Remove(Taken);
            otherwise.Remove(taken);
            if (IsArranged && lastApart != null)
                otherwise[Taken] = new JObject { ["windows"] = lastApart, ["refit"] = refit };
            lastApart = there?["windows"] as JArray;
            refit = (bool?)there?["refit"] ?? false;
            isMoved = lastApart != null;
            Taken = taken;
        }

        // the panels go out to where they were in this one, which was saved with the monitors that are connected again
        public bool Recall(JObject json, bool isOtherLayout, string taken)
        {
            bool wasApart = (bool?)json["apart"] ?? false, byHand = (bool?)json["byHand"] ?? true;
            if (isOtherLayout && !byHand)
                return false;
            if (!(json[wasApart ? "windows" : "lastApart"] is JArray places) || places.Count == 0)
                return false;
            lastApart = places;
            refit = isOtherLayout || (!wasApart && ((bool?)json["refit"] ?? false));
            otherwise = json["otherwise"]?.DeepClone() as JObject ?? new JObject();
            if (isOtherLayout)
                RefitOthers();
            isMoved = byHand;
            Taken = (string)json["taken"] ?? "";
            if (Taken != taken)
                PickLast(taken);
            return lastApart != null;
        }

        // a layout with the places for another state of the Scenery Editor gets the ones for this state, before its windows open
        public static JObject For(JObject layout, string taken)
        {
            string was = (string)layout["taken"] ?? "";
            if (was == taken || !((bool?)layout["apart"] ?? false) || !(layout["otherwise"]?[taken] is JObject there) || ((bool?)there["refit"] ?? false))
                return layout;
            layout = (JObject)layout.DeepClone();
            JObject others = (JObject)layout["otherwise"];
            others.Remove(taken);
            if ((bool?)layout["byHand"] ?? true)
                others[was] = new JObject { ["windows"] = layout["windows"], ["refit"] = false };
            layout["windows"] = there["windows"];
            layout["byHand"] = true;
            layout["taken"] = taken;
            return layout;
        }

        internal void OnArranged()
        {
            isMoved |= !isLoading && IsApart;
            OnChanged();
        }

        private void PutAside(IEnumerable<string> browser)
        {
            isBrowserAside |= !closed.Contains(DockNode.Browser);
            closed.UnionWith(browser);
        }

        private void ForgetLast()
        {
            lastApart = null;
            refit = false;
        }

        private void RefitOthers()
        {
            foreach (JProperty other in otherwise.Properties())
                other.Value["refit"] = true;
        }

        private static List<WindowPlace> PlacesIn(JArray json) => json.OfType<JObject>().Select(item => new WindowPlace
        {
            Ids = item.SelectTokens("root..tabs[*]").Select(id => (string)id).ToList(),
            Bounds = BoundsIn(item) is Int32Rect bounds ? ((bool?)item["max"] ?? false ? DockScreen.AreaOf(bounds) : bounds) : new Int32Rect()
        }).Where(place => place.Bounds.Width > 0).ToList();

        // as they were saved
        private static Int32Rect? BoundsIn(JObject window)
        {
            int[] numbers = ((string)window["bounds"] ?? "").Split(',').Select(part => int.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) ? number : -99999).ToArray();
            if (numbers.Length != 4 || numbers.Contains(-99999) || numbers[2] < 60 || numbers[3] < 40)
                return null;
            return new Int32Rect(numbers[0], numbers[1], numbers[2], numbers[3]);
        }

        // the panel and those that only belong to it, such as the Legacy Explorer behind the Content Browser
        private IEnumerable<string> AlongWith(string id) => pieces.Values.Where(piece => piece.Id == id || (piece.Neighbor == id && GroupOf(piece.Id) == GroupOf(id))).Select(piece => piece.Id).ToList();

        private Int32Rect AreaOf(string id) => WindowOf(id) is DockWindow window ? DockScreen.AreaOf(window.Bounds) : new Int32Rect();

        private void MoveWindows(List<WindowPlace> places)
        {
            // windows that are open already only move to their new place
            List<DockWindow> spare = windows.ToList();
            DockWindow Take(Func<DockWindow, bool> fits)
            {
                DockWindow window = spare.FirstOrDefault(fits);
                spare.Remove(window);
                return window;
            }

            places = places.Where(place => place.Ids.RemoveAll(id => Find(id) == null) >= 0 && place.Ids.Count > 0).ToList();
            List<DockWindow> chosen = places.Select(place => Take(window => GroupIn(window.Site, place.Ids[0]) != null)).ToList();
            for (int i = 0; i < places.Count; i++)
            {
                DockWindow window = chosen[i] ?? Take(other => true);
                DockTabs group = window?.Site.Root as DockTabs;
                if (group == null || !group.Ids.SequenceEqual(places[i].Ids))
                {
                    group = new DockTabs(this);
                    group.Ids.AddRange(places[i].Ids);
                }
                group.Open = group.Ids.Contains(places[i].Open) ? places[i].Open : group.Ids[0];
                if (window == null)
                {
                    OpenWindow(group, places[i].Bounds, false);
                    continue;
                }
                if (window.Site.Root != group)
                    window.Site.Root = group;
                window.MoveTo(places[i].Bounds);
            }
            foreach (DockWindow window in spare)
            {
                windows.Remove(window);
                window.Site.Root = null;
                window.Discard();
            }
        }

        private List<WindowPlace> Fit(List<WindowPlace> now, Size drawn)
        {
            List<WindowPlace> result = new List<WindowPlace>();
            foreach (IGrouping<Int32Rect, WindowPlace> monitor in now.GroupBy(place => DockScreen.AreaOf(place.Bounds)))
            {
                Rectangle room = monitor.Select(place => new Rectangle(place.Bounds.X, place.Bounds.Y, place.Bounds.Width, place.Bounds.Height)).Aggregate(Rectangle.Union);
                room.Intersect(new Rectangle(monitor.Key.X, monitor.Key.Y, monitor.Key.Width, monitor.Key.Height));
                Rectangle above = new Rectangle(room.X, room.Y + (int)(room.Height * 0.54), room.Width, room.Height - (int)(room.Height * 0.54));
                HashSet<string> here = new HashSet<string>(monitor.SelectMany(place => place.Ids).Where(id => Find(id) != null));
                // Bundles goes behind Details, unless it has the panels here that are next to it in the main window
                bool isBehind = here.Contains(DockNode.Documents) && here.Contains("details") && !closed.Contains("details") && here.Contains("bundles") && GroupIn(Main, "bundles")?.Ids.Count(here.Contains) == 1;
                if (isBehind)
                    here.Remove("bundles");

                if (HasDrawer && here.Contains(DockNode.Browser))
                {
                    List<string> browser = AlongWith(DockNode.Browser).Where(here.Contains).ToList();
                    here.ExceptWith(browser);
                    Rectangle its = room;
                    if (here.Contains(DockNode.Documents))
                    {
                        // like the drawer: closed, and over the lower part of the open assets when it is asked for
                        PutAside(browser);
                        its = above;
                    }
                    else if (closed.Contains(DockNode.Browser) && !isBrowserAside)
                    {
                        its = above;
                    }
                    else
                    {
                        closed.ExceptWith(browser);
                        if (here.Any(id => !closed.Contains(id)))
                        {
                            its.Width = (int)(room.Width * 0.7);
                            room = Rectangle.FromLTRB(its.Right + WindowGap, room.Top, room.Right, room.Bottom);
                        }
                    }
                    result.Add(PlaceOf(browser, DockNode.Browser, its));
                }

                if (here.Any(id => !closed.Contains(id)))
                    Fit(Main.Root, drawn, room, here, result);
                // panels that are closed as a group come up there
                foreach (DockTabs group in Main.Root.Groups)
                {
                    List<string> left = group.Ids.Where(id => here.Contains(id) && !result.Any(place => place.Ids.Contains(id))).ToList();
                    if (left.Count > 0)
                        result.Add(PlaceOf(left, group.Open, above));
                }
                if (isBehind)
                    result.Find(place => place.Ids.Contains("details")).Ids.Add("bundles");
            }
            return result;
        }

        private static WindowPlace PlaceOf(List<string> ids, string open, Rectangle room) => new WindowPlace { Ids = ids, Open = open, Bounds = new Int32Rect(room.X, room.Y, Math.Max(180, room.Width), Math.Max(90, room.Height)) };

        private void Fit(DockNode node, Size drawn, Rectangle room, HashSet<string> here, List<WindowPlace> result)
        {
            if (node is DockTabs group)
            {
                List<string> ids = group.Ids.Where(here.Contains).ToList();
                result.Add(PlaceOf(ids, ids.Contains(group.Open) && !closed.Contains(group.Open) ? group.Open : ids.First(id => !closed.Contains(id)), room));
                return;
            }

            DockSplit split = (DockSplit)node;
            bool IsOpenIn(DockNode item, string only) => item.Groups.SelectMany(part => part.Ids).Any(id => here.Contains(id) && !closed.Contains(id) && (only == null || id == only));
            List<DockNode> items = split.Items.Where(item => IsOpenIn(item, null)).ToList();
            DockNode filler = items.FirstOrDefault(item => IsOpenIn(item, DockNode.Documents)) ?? items.FirstOrDefault(item => IsOpenIn(item, DockNode.Browser));

            // the part of the main window each has there
            double length = Math.Max(1, split.Rows ? drawn.Height : drawn.Width);
            double sizes = split.Items.Where(item => !item.HasDocuments).Sum(item => item.Size);
            double PartOf(DockNode item)
            {
                if (!split.HasDocuments)
                    return item.Size / sizes;
                return item.HasDocuments ? Math.Max(0.34, 1 - sizes / length) : item.Size / length;
            }

            double[] parts = items.Select(PartOf).ToArray(), shares = parts.ToArray();
            for (int i = 0; i < items.Count; i++)
            {
                // without the open assets there is little in what was around them
                if (items[i].HasDocuments && items[i] != filler && filler != null)
                    shares[i] = Math.Min(0.3, shares[i]);
            }
            int fills = items.IndexOf(filler);
            if (fills >= 0)
            {
                double others = shares.Where((share, i) => i != fills).Sum(), shrink = others > 0.6 ? 0.6 / others : 1;
                shares = shares.Select(share => share * shrink).ToArray();
                shares[fills] = 1 - others * shrink;
            }
            double all = shares.Sum(), before = 0;

            int space = (split.Rows ? room.Height : room.Width) - WindowGap * (items.Count - 1);
            for (int i = 0; i < items.Count; i++)
            {
                int start = (int)Math.Round(space * before / all) + WindowGap * i;
                before += shares[i];
                int size = (int)Math.Round(space * before / all) + WindowGap * i - start;
                Rectangle its = split.Rows ? new Rectangle(room.X, room.Y + start, room.Width, size) : new Rectangle(room.X + start, room.Y, size, room.Height);
                Fit(items[i], split.Rows ? new Size(drawn.Width, length * parts[i]) : new Size(length * parts[i], drawn.Height), its, here, result);
            }
        }
    }
}
