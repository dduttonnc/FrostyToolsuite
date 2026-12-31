using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace FrostyEditor.Scenery
{
    // the list next to Undo and Redo, a click goes to that step
    public partial class SceneryEditor
    {
        private void ConnectUndoList()
        {
            ConnectPopup("Steps", "StepsList");
            Popup popup = Part<Popup>("StepsList");
            Panel list = Part<Panel>("StepRows");
            popup.Opened += (s, e) =>
            {
                CommitNumbers();
                list.Children.Clear();
                IReadOnlyList<Change> steps = Done.Changes;
                for (int i = steps.Count; i >= 0; i--)
                {
                    int position = i;
                    RadioButton row = new RadioButton
                    {
                        Content = new TextBlock { Text = i == 0 ? "Before these changes" : steps[i - 1].Text, TextTrimming = TextTrimming.CharacterEllipsis },
                        ToolTip = i == 0 ? "Takes back all of these" : "In " + steps[i - 1].Room.Filename,
                        IsChecked = i == Done.Position,
                        Opacity = i > Done.Position ? 0.5 : 1
                    };
                    row.SetResourceReference(StyleProperty, "SceneryRowRadio");
                    row.Click += (o, a) =>
                    {
                        popup.IsOpen = false;
                        Try(() => TakeSteps(position));
                    };
                    list.Children.Add(row);
                }
                Part<ScrollViewer>("StepsScroller").ScrollToTop();
            };
        }

        private void TakeSteps(int position)
        {
            Cursor cursor = Mouse.OverrideCursor;
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                TakeSteps(Done.Position > position, Math.Abs(Done.Position - position));
            }
            finally
            {
                Mouse.OverrideCursor = cursor;
            }
        }
    }
}
