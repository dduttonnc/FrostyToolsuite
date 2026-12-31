using Frosty.Core;
using FrostyEditor.Docking;
using FrostyEditor.Windows;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace FrostyEditor.Tours
{
    // [Fork] takes someone through the stops of a tour. The Editor can be used the whole time
    internal class TourGuide
    {
        private const string SeenKey = "ToursSeen";

        private static TourGuide current;

        private readonly MainWindow main;
        private readonly Func<List<Tour>> getTours;
        private readonly bool showsBefore;
        private readonly List<string> waiting;
        private readonly TourWindow card = new TourWindow();
        private readonly Dictionary<Window, TourShade> shades = new Dictionary<Window, TourShade>();
        private readonly DispatcherTimer timer;

        private Tour tour;
        private int at, way;
        private List<FrameworkElement> parts = new List<FrameworkElement>();
        private Int32Rect shownPlace, shownWindow;
        private Size shownSize;
        private DateTime started;
        private bool isSeeking, isAtEnd, isTried, isOver, isMoving, isCovered;

        public static bool IsRunning => current != null;

        public static IEnumerable<string> Seen => Config.Get<string>(SeenKey, "").Split(',').Where(id => id != "");

        private TourStop Stop => tour.Stops[at];

        private TourGuide(MainWindow main, Func<List<Tour>> getTours, IEnumerable<string> ids, bool showsBefore)
        {
            this.main = main;
            this.getTours = getTours;
            this.showsBefore = showsBefore;
            waiting = ids.ToList();
            timer = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Normal, (s, e) => Check(), main.Dispatcher) { IsEnabled = false };
            card.Owner = main;
            card.Asked += Go;
            card.TourPicked += other => Start(other);
            card.Closed += (s, e) => Finish();
            card.SizeChanged += (s, e) => Place(false);
            main.LocationChanged += Main_Moved;
        }

        // one or more tours, one after the other
        public static void Start(MainWindow main, Func<List<Tour>> getTours, IEnumerable<string> ids, bool showsBefore)
        {
            End();
            TourGuide guide = new TourGuide(main, getTours, ids, showsBefore);
            current = guide;
            if (!guide.StartNext())
                guide.Finish();
        }

        public static void End() => current?.Finish();

        private bool StartNext()
        {
            while (waiting.Count > 0)
            {
                string id = waiting[0];
                waiting.RemoveAt(0);
                Tour next = getTours().FirstOrDefault(other => other.Id == id);
                if (next == null || next.Stops.Count == 0)
                    continue;
                Start(next);
                return true;
            }
            return false;
        }

        private void Start(Tour next)
        {
            Leave();
            // the parts are looked up anew, a list can be from before a change
            tour = getTours().FirstOrDefault(other => other.Id == next.Id) ?? next;
            waiting.Remove(tour.Id);
            isAtEnd = false;
            way = 1;
            Come(0);
        }

        // 1 is the next stop, -1 the one before and 0 the end
        private void Go(int step)
        {
            if (step == 0)
            {
                Finish();
                return;
            }
            if (isAtEnd)
            {
                if (step > 0)
                    Finish();
                else
                {
                    isAtEnd = false;
                    way = -1;
                    Come(tour.Stops.Count - 1);
                }
                return;
            }
            if (isSeeking || at + step < 0)
                return;
            Leave();
            way = step;
            if (at + step < tour.Stops.Count)
                Come(at + step);
            else
                Complete();
        }

        private void Come(int stop)
        {
            at = stop;
            isTried = false;
            parts = new List<FrameworkElement>();
            isSeeking = true;
            started = DateTime.Now;
            timer.Start();
            try
            {
                Stop.Open?.Invoke();
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("The guided tour could not open {0}: {1}", Stop.Title, e.Message);
            }
            if (isOver || !isSeeking)
                return;
            card.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Check));
        }

        private void Leave()
        {
            if (tour == null || isAtEnd || at >= tour.Stops.Count)
                return;
            isSeeking = false;
            try
            {
                Stop.Leave?.Invoke();
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("The guided tour could not put {0} away: {1}", Stop.Title, e.Message);
            }
        }

        private void Complete()
        {
            if (!Seen.Contains(tour.Id))
                Notices.Remember(SeenKey, string.Join(",", Seen.Concat(new[] { tour.Id })));
            if (StartNext())
                return;
            isAtEnd = true;
            parts = new List<FrameworkElement>();
            card.ShowEnd(tour, getTours().Where(other => !Seen.Contains(other.Id)).ToList());
            Present();
        }

        private static bool IsThere(FrameworkElement part) => part.IsVisible && part.ActualWidth > 0 && PresentationSource.FromVisual(part) != null && Window.GetWindow(part)?.WindowState != WindowState.Minimized;

        private List<FrameworkElement> FindParts()
        {
            List<FrameworkElement> found = Stop.Find().Where(part => part != null && IsThere(part)).ToList();
            return found.Where(part => Window.GetWindow(part) == Window.GetWindow(found[0])).ToList();
        }

        // follows the place while panels move, and waits for one that is still loading
        private void Check()
        {
            if (isOver || tour == null || isMoving)
                return;

            // a window that has to be answered first, or one that shows how far something is
            if (!card.IsVisible && ComponentDispatcher.IsThreadModal)
            {
                started = DateTime.Now;
                return;
            }

            if (isAtEnd)
            {
                Place(false);
                return;
            }

            if (parts.Count == 0 || !parts.All(IsThere))
                parts = FindParts();

            if (isSeeking)
            {
                double waited = (DateTime.Now - started).TotalSeconds;
                if (parts.Count == 0 && waited < Stop.Seconds)
                {
                    if (waited < 0.4)
                        return;
                    card.Show(tour, at, tour.Stops.Count, Stop, false, false);
                    card.ShowWaiting("One moment, this is still opening...");
                    if (!card.IsVisible)
                        Present();
                    return;
                }
                isSeeking = false;
                if (parts.Count == 0)
                {
                    Skip();
                    return;
                }
                card.Show(tour, at, tour.Stops.Count, Stop, showsBefore, at == tour.Stops.Count - 1 && waiting.Count == 0);
                Present();
                return;
            }

            if (!isTried && Stop.IsTried != null && Stop.IsTried())
            {
                isTried = true;
                card.ShowTried(Stop, true);
            }
            Place(false);
        }

        // without the place there is nothing to say about it
        private void Skip()
        {
            Leave();
            tour.Stops.RemoveAt(at);
            int next = way > 0 ? at : at - 1;
            if (tour.Stops.Count == 0)
                Finish();
            else if (next < 0)
            {
                way = 1;
                Come(0);
            }
            else if (next < tour.Stops.Count)
                Come(next);
            else
                Complete();
        }

        private void Present()
        {
            shownPlace = new Int32Rect(int.MinValue, 0, 0, 0);
            Window owner = isAtEnd && card.Owner.IsVisible ? card.Owner
                : parts.Count > 0 && Window.GetWindow(parts[0]) is Scenery.SceneryEditorWindow scenery ? (Window)scenery : main;
            if (card.Owner != owner)
                card.Owner = owner;
            if (!card.IsVisible)
                card.Show();
            Place(true);
            // the drawer takes it for its search first
            card.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (!isOver)
                    card.TakeFocus();
            }));
        }

        private void Place(bool isNew)
        {
            if (isOver || isMoving || isSeeking && parts.Count == 0 && !card.IsVisible)
                return;

            Window window = parts.Count > 0 && IsThere(parts[0]) ? Window.GetWindow(parts[0]) : isAtEnd ? card.Owner : null;
            ShadeWindows(window);
            Int32Rect place = new Int32Rect(), around;
            Rect area = Rect.Empty;
            if (window != null && shades.TryGetValue(window, out TourShade shade))
            {
                foreach (FrameworkElement part in parts.Where(IsThere))
                    area.Union(part.TransformToVisual(shade).TransformBounds(new Rect(part.RenderSize)));
                area.Intersect(new Rect(shade.RenderSize));
                if (!area.IsEmpty)
                {
                    Point first = shade.PointToScreen(area.TopLeft), last = shade.PointToScreen(area.BottomRight);
                    place = new Int32Rect((int)first.X, (int)first.Y, Math.Max(1, (int)(last.X - first.X)), Math.Max(1, (int)(last.Y - first.Y)));
                }
            }
            foreach (KeyValuePair<Window, TourShade> pair in shades)
                pair.Value.Show(pair.Key == window ? area : Rect.Empty, isNew);

            if (!card.IsVisible)
                return;
            if (isCovered && Mouse.LeftButton == MouseButtonState.Released)
            {
                isCovered = false;
                DockScreen.BringToTop(card);
            }
            if (card.IsPutAside && !isNew)
                return;
            around = DockScreen.GetBounds(window ?? main);
            Size size = card.RenderSize;
            if (place == shownPlace && around == shownWindow && size == shownSize)
                return;
            // a place that is gone for a moment leaves the text where it is
            if (place.Width == 0 && !isNew && !isAtEnd)
                return;
            shownPlace = place;
            shownWindow = around;
            isMoving = true;
            if (place.Width == 0)
                card.PutInMiddle(around);
            else
                card.PutNextTo(place, around);
            isMoving = false;
            shownSize = card.RenderSize;
        }

        // every window of the Editor gets darker, the Scenery Editor only when the tour is about it
        private void ShadeWindows(Window target)
        {
            HashSet<Window> wanted = new HashSet<Window>(main.TourWindows.Where(window => window.IsVisible));
            if (target != null)
                wanted.Add(target);
            foreach (Window window in shades.Keys.Where(window => !wanted.Contains(window)).ToList())
            {
                shades[window].Remove();
                shades.Remove(window);
                window.Activated -= Window_Activated;
            }
            foreach (Window window in wanted.Where(window => !shades.ContainsKey(window)))
            {
                TourShade shade = TourShade.Over(window);
                if (shade == null)
                    continue;
                shades.Add(window, shade);
                isCovered = true;
                window.Activated += Window_Activated;
                shade.UpdateLayout();
            }
        }

        // a panel that was clicked would cover the text
        private void Window_Activated(object sender, EventArgs e) => card.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (!isOver && card.IsVisible)
                DockScreen.BringToTop(card);
        }));

        private void Main_Moved(object sender, EventArgs e) => Place(false);

        private void Finish()
        {
            if (isOver)
                return;
            isOver = true;
            timer.Stop();
            Leave();
            foreach (KeyValuePair<Window, TourShade> pair in shades)
            {
                pair.Value.Remove();
                pair.Key.Activated -= Window_Activated;
            }
            shades.Clear();
            main.LocationChanged -= Main_Moved;
            if (current == this)
                current = null;
            if (card.IsLoaded)
                card.Close();
        }
    }
}
