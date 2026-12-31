using Frosty.Core;
using Frosty.Core.Controls;
using FrostyCore;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace FrostyEditor.Windows
{
    public class LogLine
    {
        private static readonly Regex Start = new Regex(@"^\[([^\]]+)\]: (?:\[Core\] )?(.*)$");

        public string Raw { get; private set; }
        public string Time { get; private set; }
        public string Text { get; private set; }
        public bool IsWarning { get; private set; }
        public bool IsError { get; private set; }

        // null when it belongs to the line before it
        public static LogLine Read(string raw)
        {
            Match match = Start.Match(raw);
            if (!match.Success)
                return null;
            string text = match.Groups[2].Value;
            return new LogLine
            {
                Raw = raw,
                Time = match.Groups[1].Value,
                IsWarning = text.Contains("(WARNING) "),
                IsError = text.Contains("(ERROR) "),
                Text = text.Replace("(WARNING) ", "Warning: ").Replace("(ERROR) ", "Error: "),
            };
        }

        public void Add(string raw)
        {
            Raw += Environment.NewLine + raw;
            Text += Environment.NewLine + raw;
        }
    }

    // [Fork] the log as a panel of the Unreal layout, with colors and a search
    public partial class LogPanel : UserControl
    {
        private readonly FrostyLogger logger;
        private readonly List<LogLine> lines = new List<LogLine>();
        private readonly ObservableCollection<LogLine> shown = new ObservableCollection<LogLine>();
        private int position;
        private int warnings, errors;
        private int isWaiting;
        private bool followsEnd = true;

        public LogPanel()
        {
            InitializeComponent();
            LineList.ItemsSource = shown;
            LineList.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, Copy_Click));
            LineList.PreviewMouseWheel += LineList_Input;
            LineList.PreviewMouseDown += LineList_Input;
            LineList.PreviewKeyDown += LineList_Input;
            LineList.AddHandler(ScrollBar.ScrollEvent, new RoutedEventHandler(LineList_Input));
            // a panel that was hidden never scrolled
            IsVisibleChanged += (s, e) => ScrollToEnd();
            logger = App.Logger as FrostyLogger;
            if (logger == null)
                return;
            logger.PropertyChanged += Logger_Changed;
            ReadLines();
        }

        public void Stop()
        {
            if (logger != null)
                logger.PropertyChanged -= Logger_Changed;
        }

        // comes from any thread, and often many times in a row
        private void Logger_Changed(object sender, EventArgs e)
        {
            if (Interlocked.Exchange(ref isWaiting, 1) == 0)
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(ReadLines));
        }

        private void ReadLines()
        {
            Interlocked.Exchange(ref isWaiting, 0);
            string added = logger.ReadFrom(ref position);
            if (added.Length == 0)
                return;

            List<LogLine> read = new List<LogLine>();
            foreach (string raw in added.TrimEnd('\r', '\n').Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
            {
                LogLine line = LogLine.Read(raw);
                if (line != null)
                    read.Add(line);
                else if (read.Count > 0)
                    read[read.Count - 1].Add(raw);
            }
            lines.AddRange(read);
            warnings += read.Count(line => line.IsWarning);
            errors += read.Count(line => line.IsError);
            foreach (LogLine line in read.Where(IsShown))
                shown.Add(line);
            ShowCounts();
            ScrollToEnd();
        }

        private bool IsShown(LogLine line)
        {
            bool all = WarningsChip.IsChecked != true && ErrorsChip.IsChecked != true;
            return (all || (WarningsChip.IsChecked == true && line.IsWarning) || (ErrorsChip.IsChecked == true && line.IsError))
                && line.Raw.IndexOf(SearchBox.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void ShowLines()
        {
            shown.Clear();
            foreach (LogLine line in lines.Where(IsShown))
                shown.Add(line);
            followsEnd = true;
            ShowCounts();
            ScrollToEnd();
        }

        private void ShowCounts()
        {
            WarningsText.Text = warnings == 0 ? "Warnings" : "Warnings " + warnings.ToString("N0");
            ErrorsText.Text = errors == 0 ? "Errors" : "Errors " + errors.ToString("N0");
            Nothing.Text = lines.Count == 0 ? "Nothing yet." : WarningsChip.IsChecked == true || ErrorsChip.IsChecked == true ? "Nothing of that kind in the log." : "Nothing in the log has that in it.";
            Nothing.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private ScrollViewer View => VisualTreeHelper.GetChildrenCount(LineList) > 0 ? VisualTreeHelper.GetChild(LineList, 0) as ScrollViewer : null;

        private void ScrollToEnd()
        {
            if (followsEnd && IsVisible && shown.Count > 0)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => View?.ScrollToEnd()));
        }

        private void LineList_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            // the list only guesses the height of rows it hasn't shown, so the end can move after a scroll
            if (e.OriginalSource is ScrollViewer && (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0))
                ScrollToEnd();
        }

        // the list follows new lines until someone scrolls away from the end
        private void LineList_Input(object sender, RoutedEventArgs e)
        {
            followsEnd = false;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => followsEnd = View == null || View.VerticalOffset >= View.ScrollableHeight - 4));
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ShowLines();

        private void Chip_Click(object sender, RoutedEventArgs e) => ShowLines();

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            lines.Clear();
            warnings = errors = 0;
            ShowLines();
        }

        private void LineList_ContextMenuOpening(object sender, ContextMenuEventArgs e) => CopyItem.IsEnabled = LineList.SelectedItems.Count > 0;

        private void Copy_Click(object sender, RoutedEventArgs e) => Copy(shown.Where(new HashSet<LogLine>(LineList.SelectedItems.Cast<LogLine>()).Contains));

        private void CopyAll_Click(object sender, RoutedEventArgs e) => Copy(shown);

        private static void Copy(IEnumerable<LogLine> picked)
        {
            string text = string.Join(Environment.NewLine, picked.Select(line => line.Raw));
            if (text.Length > 0)
                FrostyClipboard.Current.SetText(text);
        }
    }
}
