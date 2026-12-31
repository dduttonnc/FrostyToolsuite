using Frosty.Core.Windows;
using FrostySdk;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Frosty.Core.Controls
{
    // [Fork] the Detailed progress view while a game loads: finished steps with their times, the current one and what the CPU threads work on
    public class LoadDetailsPanel : Grid
    {
        private const int MostThreadLines = 32;
        // enough for every step of a start with a finished cache
        private const int FewestLines = 7;

        private const string Building = "Building the cache";
        private const string Indexing = "Indexing";

        // how a message of the loading code starts, and its step; an empty one only ends the step before
        private static readonly string[,] names =
        {
            { "Loading catalogs", "Reading the catalogs" },
            { "Loading Data ", Building },
            { "Loading data", Building },
            { "Saving cache", "Saving the cache" },
            { "Loading complete", "" },
            { "Initial load - Indexing data", Indexing },
            { "Initial load - Saving the index", "Saving the index" },
            { "Initial load - Indexing complete", "" },
        };

        private readonly bool isDetailed = ModManagerOptionsData.IsDetailedProgressView();
        private readonly TextBlock text = new TextBlock { Padding = new Thickness(30, 6, 8, 4), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly List<string> done = new List<string>();
        private readonly Stopwatch watch = Stopwatch.StartNew();
        private readonly Stopwatch total = Stopwatch.StartNew();
        private string step = "Opening the game's files";
        private string state = "";
        private string threads = "";
        private int lines = FewestLines;

        public LoadDetailsPanel()
        {
            if (!isDetailed)
            {
                Visibility = Visibility.Collapsed;
                return;
            }

            text.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryFontBrush");
            Children.Add(text);
            // never shrinks, also when a line comes out taller than an empty one
            SizeChanged += (s, e) => MinHeight = Math.Max(MinHeight, e.NewSize.Height);
            timer.Tick += (s, e) => Show();
            Loaded += (s, e) => timer.Start();
            Unloaded += (s, e) => timer.Stop();
            Show();
        }

        // from any thread
        public void Log(string message)
        {
            int end = message.IndexOfAny("(:0123456789".ToCharArray());
            string name = (end > 0) ? message.Substring(0, end).Trim() : message;
            string newState = "";
            if (message.EndsWith(".cache)"))
                name = "Reading the cache";
            else
            {
                for (int i = 0; i < names.GetLength(0); i++)
                {
                    if (!message.StartsWith(names[i, 0]))
                        continue;
                    name = names[i, 1];
                    if (name == Building && message.Contains("/"))
                        newState = message.Substring(names[i, 0].Length).Split(' ')[0].Replace("/", " of ");
                    else if (name == Indexing)
                        newState = message.Substring(names[i, 0].Length).Trim(' ', '(', ')');
                    break;
                }
            }

            lock (done)
            {
                state = newState;
                if (name == step)
                    return;

                Begin(name);

                // room for the most lines from the start, so the window keeps one height: a line per CPU thread, below this step or two later
                if (name == Building || name == Indexing)
                    lines = Math.Max(lines, done.Count + (name == Building ? 3 : 1) + Math.Min(WorkerPool.MaxThreads, MostThreadLines));
            }
        }

        // the same steps and times for the log, also in the Simple view
        public string Finish()
        {
            lock (done)
            {
                Begin("");
                return $"Starting took {total.Elapsed.TotalSeconds:0.0}s: " + string.Join(", ", done.Select(d => d.Replace("  (", " ").TrimEnd(')')));
            }
        }

        private void Begin(string name)
        {
            double seconds = watch.Elapsed.TotalSeconds;
            if (step != "" && seconds >= 0.05)
                done.Add($"{step}  ({seconds:0.0}s)");
            step = name;
            threads = "";
            watch.Restart();
        }

        public void LogThreads(string list)
        {
            lock (done)
                threads = list;
        }

        private void Show()
        {
            lock (done)
            {
                List<string> shown = new List<string>(done);
                if (step != "")
                    shown.Add($"{step}  ({(state != "" ? state + ", " : "")}{watch.Elapsed.TotalSeconds:0.0}s)");
                if (threads != "")
                    shown.AddRange(threads.Split('\n').Select(t => "    " + t));

                lines = Math.Max(lines, shown.Count);
                shown.AddRange(Enumerable.Repeat(" ", lines - shown.Count));
                text.Text = string.Join("\n", shown);
            }
        }
    }
}
