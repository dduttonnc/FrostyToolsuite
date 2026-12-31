using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Windows;
using FrostySdk;

namespace FrostyEditor.Scenery
{
    // the list behind the Check button, and the same check before a mod is made
    public partial class SceneryEditor
    {
        // the last one that was clicked
        private SceneryCheck.Finding visited;

        private void ConnectCheck()
        {
            ConnectPopup("Check", "CheckList");
            Part<Popup>("CheckList").Opened += (s, e) =>
            {
                CommitTyped();
                Try(() => ListFindings(Check(level)));
            };
        }

        public void OpenCheck()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                // a new window reads the level first, and the list would end up behind it
                if (Window.GetWindow(this)?.OwnedWindows.OfType<FrostyTaskWindow>().FirstOrDefault() is FrostyTaskWindow reading)
                {
                    reading.Closed += (s, e) => OpenCheck();
                    return;
                }
                Part<ToggleButton>("Check").IsChecked = true;
                Part<Popup>("CheckList").IsOpen = true;
            }));
        }

        private static List<SceneryCheck.Finding> Check(Level level)
        {
            Cursor cursor = Mouse.OverrideCursor;
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                return SceneryCheck.Run(level, Done.DraftsIn);
            }
            finally
            {
                Mouse.OverrideCursor = cursor;
            }
        }

        // false when the user wants to look at them first. The check itself never stops an export
        public static bool MayExport()
        {
            try
            {
                if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition) || Room.Changed(Level.Skyhold.Rooms()).Count == 0)
                    return true;
                List<SceneryCheck.Finding> findings = Check(Level.Skyhold);
                if (findings.Count == 0)
                    return true;
                string text = string.Join("\n", findings.GroupBy(f => f.Kind).Select(k => k.Key.Name + ": " + k.Count()));
                App.Logger.Log("Scenery Editor: the check found {0}", text.Replace("\n", ", "));
                if (findings.All(f => Done.Seen.Any(f.IsSame)))
                    return true;
                Done.Seen.AddRange(findings);
                return Ask("The check of your changes in Skyhold found this:\n\n" + text + "\n\nDo you want to export the mod anyway? Press No to see the list in the Scenery Editor first.");
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Scenery Editor: the changes couldn't be checked: {0}", e.GetBaseException().Message);
                return true;
            }
        }

        private void ListFindings(List<SceneryCheck.Finding> findings)
        {
            Done.Seen.AddRange(findings);
            Panel list = Part<Panel>("CheckRows");
            list.Children.Clear();
            Part<ScrollViewer>("CheckScroller").ScrollToTop();
            void AddText(string text, string style, double top)
            {
                TextBlock line = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, top, 16, 4) };
                line.SetResourceReference(StyleProperty, style);
                list.Children.Add(line);
            }
            if (findings.Count == 0)
            {
                AddText("Nothing found", "SceneryCheckTitle", 3);
                AddText("The check looks for pieces in the same spot, things that won't show in the game, models a room doesn't have and rooms with missing parts.", "SceneryListHeading", 0);
            }
            foreach (IGrouping<SceneryCheck.Kind, SceneryCheck.Finding> kind in findings.GroupBy(f => f.Kind))
            {
                if (list.Children.Count != 0)
                {
                    Border border = new Border();
                    border.SetResourceReference(StyleProperty, "SceneryListLine");
                    list.Children.Add(border);
                }
                AddText(kind.Key.Name + ": " + kind.Count(), "SceneryCheckTitle", 3);
                AddText(kind.Key.Reason, "SceneryListHeading", 0);
                foreach (SceneryCheck.Finding finding in kind)
                    list.Children.Add(RowFor(finding));
            }
        }

        private RadioButton RowFor(SceneryCheck.Finding finding)
        {
            string friendly = Level.FriendlyName(finding.Room.Filename);
            TextBlock room = new TextBlock { Text = friendly != "" ? friendly : finding.Piece != Guid.Empty ? finding.Room.Filename : "", Opacity = 0.6, Margin = new Thickness(16, 0, 0, 0) };
            DockPanel.SetDock(room, Dock.Right);
            DockPanel words = new DockPanel();
            words.Children.Add(room);
            words.Children.Add(new TextBlock { Text = finding.Name, TextTrimming = TextTrimming.CharacterEllipsis });
            RadioButton row = new RadioButton { Content = words, HorizontalContentAlignment = HorizontalAlignment.Stretch, GroupName = "SceneryFindings", IsChecked = visited?.IsSame(finding) == true, ToolTip = finding.Tip ?? "Goes there" };
            row.SetResourceReference(StyleProperty, "SceneryRowRadio");
            row.Click += (s, e) =>
            {
                Part<Popup>("CheckList").IsOpen = false;
                Try(() => GoTo(finding));
            };
            return row;
        }

        private void GoTo(SceneryCheck.Finding finding)
        {
            if (!LeavePiece())
                return;
            visited = finding;
            isRoomChosen = true;
            if (shownRoom?.Entry != finding.Room)
            {
                map.KeepsView = true;
                PickRow(finding.Room);
            }
            ShowRoom(finding.Piece);
            // after the map has the other room
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Try(() =>
            {
                if (shownRoom?.Entry != finding.Room)
                    return;
                if (editing != null)
                    GoToPicked();
                else
                    map.ShowRoom(true);
            })));
        }
    }
}
