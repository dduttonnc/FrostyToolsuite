using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace FrostyEditor.Scenery
{
    // what one picture of the map took, in milliseconds
    public class DrawTime
    {
        public string By;
        public double Total, Prepare, Card, Wait, Show;

        // parts of Prepare: finding what is in sight, its textures and how simple each model can be, what is drawn together, where each thing is, and telling the card
        public double Cull, Look, Batch, Place, Calls;

        // parts of Wait: until the card was done, and until the window could take the picture
        public double WaitForCard, WaitForWindow;

        // the map moved, and this picture was asked for right after the last one
        public bool IsMoving, GoesOn;
        public int Things;
        public long Triangles;

        internal double At, Gap;
        // how often each kind of memory cleanup ran so far
        internal int[] Collections;
    }

    // how fast the map is drawn, for the numbers on it and for a log file
    public class DrawSpeed
    {
        public const int Columns = 7;

        private const double Seconds = 3;
        private const double Slow = 30;
        private const double LongGap = 25;
        private const int MostLog = 500000;

        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly DispatcherTimer end = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        private readonly Func<string> about;

        // while the map moves: the last few seconds, and all since it began
        private readonly Queue<DrawTime> recent = new Queue<DrawTime>();
        private readonly List<DrawTime> movement = new List<DrawTime>();
        private DrawTime last;
        private double shownAt = double.MinValue;

        // for all windows since the Editor was started
        private static Task writing = Task.CompletedTask;
        private static int logged;

        // the numbers as text, a new one each time they change
        public IReadOnlyList<string[]> Rows { get; private set; } = new List<string[]>();

        public string PerSecond { get; private set; } = "-";

        public event Action Changed;

        // about says what is on the map
        public DrawSpeed(Func<string> about)
        {
            this.about = about;
            end.Tick += (s, e) =>
            {
                if (last != null && clock.Elapsed.TotalMilliseconds - last.At < Math.Max(400, last.Total * 2))
                    return;
                end.Stop();
                Refresh();
                Changed?.Invoke();
                Log();
            };
        }

        public void Add(DrawTime time)
        {
            time.At = clock.Elapsed.TotalMilliseconds;
            time.Collections = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) };
            time.Gap = time.GoesOn && time.IsMoving && last?.IsMoving == true ? time.At - last.At : double.NaN;
            last = time;
            if (time.IsMoving)
            {
                recent.Enqueue(time);
                movement.Add(time);
            }
            while (recent.Count != 0 && time.At - recent.Peek().At > Seconds * 1000)
                recent.Dequeue();
            // all the time nobody could read them
            if (time.At - shownAt > 200)
                Refresh();
            end.Start();
        }

        private void Refresh()
        {
            if (last == null)
                return;
            shownAt = last.At;
            List<DrawTime> now = recent.Where(t => last.At - t.At < 250).DefaultIfEmpty(last).ToList(), all = recent.ToList();
            Rows = new List<string[]>
            {
                new[] { last.By + " ms", "total", "prepare", "card", "wait", "show", "FPS" },
                Row("now", now, v => v.Average(), g => g.Average()),
                Row("average", all, v => v.Average(), g => g.Average()),
                Row("low", all, v => v.Min(), g => g.Max()),
                Row("high", all, v => v.Max(), g => g.Min())
            };
            PerSecond = Rows[2][Columns - 1];
        }

        private static string[] Row(string name, List<DrawTime> of, Func<IEnumerable<double>, double> pick, Func<IEnumerable<double>, double> pickGap)
        {
            // nothing has moved yet
            if (of.Count == 0)
                return new[] { name }.Concat(Enumerable.Repeat("-", Columns - 1)).ToArray();
            string Text(Func<DrawTime, double> part) => pick(of.Select(part)).ToString("0.0", CultureInfo.InvariantCulture);
            List<double> gaps = of.Select(t => t.Gap).Where(g => !double.IsNaN(g)).ToList();
            bool isCard = of[0].Card > 0 || of[0].Show > 0;
            return new[]
            {
                name, Text(t => t.Total), Text(t => t.Prepare), isCard ? Text(t => t.Card) : "-", Text(t => t.Wait), isCard ? Text(t => t.Show) : "-",
                gaps.Count != 0 ? (1000 / pickGap(gaps)).ToString("0", CultureInfo.InvariantCulture) : "-"
            };
        }

        #region -- Log --

        private static string LogPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SceneryEditorSpeed.log");

        // a movement that is over, and the pictures in it that took long
        private void Log()
        {
            List<DrawTime> all = movement.ToList();
            movement.Clear();
            if (all.Count < 5 || logged > MostLog)
                return;
            List<double> gaps = all.Select(t => t.Gap).Where(g => !double.IsNaN(g)).ToList();
            List<string> lines = new List<string>
            {
                "",
                Say("{0:HH:mm:ss}  {1} pictures in {2:0.0} s{3}, {4}", DateTime.Now, all.Count, (all.Last().At - all[0].At) / 1000, gaps.Count != 0 ? Say(", {0:0} FPS, longest gap {1:0} ms", 1000 / gaps.Average(), gaps.Max()) : "", all.Last().By),
                "  " + about() + Say(", {0} things, {1:0.0} million triangles", all.Last().Things, all.Last().Triangles / 1e6),
                "  average (low to high): " + string.Join(", ", new[]
                {
                    Range("total", all, t => t.Total), Range("prepare", all, t => t.Prepare), Range("card", all, t => t.Card), Range("wait", all, t => t.Wait), Range("show", all, t => t.Show)
                }) + ", garbage collections " + Cleanups(all[0], all.Last())
            };
            int most = 40;
            if (all.Any(t => t.Calls > 0))
            {
                lines.Add("  prepare is: " + string.Join(", ", new[]
                {
                    Range("cull", all, t => t.Cull), Range("look", all, t => t.Look), Range("batch", all, t => t.Batch), Range("place", all, t => t.Place), Range("calls", all, t => t.Calls)
                }));
                most++;
            }
            for (int i = 1; i < all.Count && lines.Count < most; i++)
            {
                DrawTime t = all[i];
                if (t.Total > Slow || t.Gap > LongGap)
                    lines.Add(Say("  slow, {0:0.00} s in: total {1:0.0}, prepare {2:0.0}, card {3:0.0}, wait {4:0.0} (card {5:0.0}, window {6:0.0}), show {7:0.0}, {8:0} ms after the last one{9}",
                        (t.At - all[0].At) / 1000, t.Total, t.Prepare, t.Card, t.Wait, t.WaitForCard, t.WaitForWindow, t.Show, t.At - all[i - 1].At, t.Collections.SequenceEqual(all[i - 1].Collections) ? "" : ", garbage collections " + Cleanups(all[i - 1], t)));
            }
            Write(string.Join(Environment.NewLine, lines) + Environment.NewLine);
        }

        // how long a click on a room took, times since the click
        public static void LogRoom(string room, int rows, double read, double listed, double mapped, double shown)
        {
            if (logged <= MostLog)
                Write(Say("{0:HH:mm:ss}  {1} with {2} rows: read after {3:0} ms, listed after {4:0}, on the map after {5:0}, all of it to see after {6:0}", DateTime.Now, room, rows, read, listed, mapped, shown) + Environment.NewLine);
        }

        // small, medium and full ones
        private static string Cleanups(DrawTime from, DrawTime to) => string.Join(" / ", to.Collections.Zip(from.Collections, (a, b) => a - b));

        private static string Range(string name, List<DrawTime> of, Func<DrawTime, double> part) => Say("{0} {1:0.0} ({2:0.0} to {3:0.0})", name, of.Average(part), of.Min(part), of.Max(part));

        private static string Say(string text, params object[] parts) => string.Format(CultureInfo.InvariantCulture, text, parts);

        // the first one starts the file again
        private static void Write(string text)
        {
            bool isFirst = logged == 0;
            if (isFirst)
                text = "Scenery Editor " + SceneryEditorWindow.BuildName + ", how fast the map is drawn. All times in milliseconds, " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + Environment.NewLine + text;
            logged += text.Length;
            writing = writing.ContinueWith(t =>
            {
                try
                {
                    if (isFirst)
                        File.WriteAllText(LogPath, text);
                    else
                        File.AppendAllText(LogPath, text);
                }
                catch (Exception)
                {
                    // the folder can't be written to, it is only a log
                }
            });
        }

        #endregion
    }
}
