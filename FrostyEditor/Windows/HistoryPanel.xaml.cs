using Frosty.Core.Managers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace FrostyEditor.Windows
{
    public class HistoryRow
    {
        // the last one that is done there, null is before the first one
        public HistoryStep Step { get; set; }
        public string Text { get; set; }
        public string Time { get; set; }
        public string Tip { get; set; }
        public bool IsDone { get; set; }
        public bool IsCurrent { get; set; }
    }

    // [Fork] the steps for Undo and Redo as a list, a click goes to one
    public partial class HistoryPanel : UserControl
    {
        private const int MostNames = 15;

        public Action Undo { get; set; }
        public Action Redo { get; set; }
        public Action<int> GoTo { get; set; }

        public HistoryPanel()
        {
            InitializeComponent();
        }

        public void Fill(ProjectHistory history)
        {
            List<HistoryRow> rows = new List<HistoryRow>();
            if (history.Steps.Count > 0)
                rows.Add(new HistoryRow { Text = "Before these steps", Tip = "Takes back every step below", IsDone = true, IsCurrent = history.Position == 0 });
            foreach (HistoryStep step in history.Steps)
            {
                int position = rows.Count;
                rows.Add(new HistoryRow
                {
                    Step = step, Text = step.Text, Time = step.Time.ToString("t"), Tip = TipOf(step), IsDone = position <= history.Position, IsCurrent = position == history.Position
                });
            }
            List.ItemsSource = rows;
            if (rows.Count > 0)
            {
                List.SelectedIndex = history.Position;
                List.ScrollIntoView(rows[history.Position]);
            }
            CountText.Text = history.Steps.Count == 0 ? "" : $"{history.Steps.Count:N0} {(history.Steps.Count == 1 ? "step" : "steps")}";
            UndoButton.IsEnabled = history.NextUndo != null;
            RedoButton.IsEnabled = history.NextRedo != null;
            Nothing.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static string TipOf(HistoryStep step)
        {
            List<string> lines = new List<string> { step.Text };
            lines.AddRange(step.Assets.Take(MostNames).Select(asset => asset.Name));
            if (step.Assets.Count > MostNames)
                lines.Add($"and {step.Assets.Count - MostNames:N0} more");
            return string.Join("\n", lines);
        }

        private void Go(HistoryRow row)
        {
            List<HistoryStep> steps = ProjectHistory.Current.Steps.ToList();
            int position = row?.Step == null ? 0 : steps.IndexOf(row.Step) + 1;
            if (row != null && (row.Step == null || position > 0) && position != ProjectHistory.Current.Position)
                GoTo(position);
        }

        // the click first takes over a value that was being typed, which adds a row and moves the others
        private void List_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            HistoryRow row = (List.ContainerFromElement((DependencyObject)e.OriginalSource) as ListBoxItem)?.DataContext as HistoryRow;
            if (row != null)
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => Go(row)));
        }

        private void List_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;
            e.Handled = true;
            Go(List.SelectedItem as HistoryRow);
        }

        private void Undo_Click(object sender, RoutedEventArgs e) => Undo();

        private void Redo_Click(object sender, RoutedEventArgs e) => Redo();
    }
}
