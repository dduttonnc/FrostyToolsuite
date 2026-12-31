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
using FrostyEditor.Docking;
using FrostySdk;

namespace FrostyEditor.Scenery
{
    // the list behind the Check button, and the same check before a mod is made
    public partial class SceneryEditor
    {
        // the last one that was clicked
        private SceneryCheck.Finding visited;
        private CheckWindow checkWindow;

        private void ConnectCheck()
        {
            ConnectPopup("Check", "CheckList");
            Part<Popup>("CheckList").Opened += (s, e) =>
            {
                CommitTyped();
                Try(() => ListFindings(Check(level), Part<Panel>("CheckRows"), Part<ScrollViewer>("CheckScroller")));
            };
        }

        // in a window of its own, so that it can't be missed
        public void ShowFindings(List<SceneryCheck.Finding> findings)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                Window window = Window.GetWindow(this);
                if (window == null)
                    return;
                // a new window reads the level first, and nothing can be clicked until then
                if (window.OwnedWindows.OfType<FrostyTaskWindow>().FirstOrDefault() is FrostyTaskWindow reading)
                {
                    reading.Closed += (s, e) => ShowFindings(findings);
                    return;
                }
                CloseFindings();
                CheckWindow list = checkWindow = new CheckWindow(() =>
                {
                    if (CommitTyped())
                        Try(() => ListFindings(Check(level), checkWindow.Rows, checkWindow.Scroller));
                }) { Owner = window };
                list.Closed += (s, e) => checkWindow = checkWindow == list ? null : checkWindow;
                ListFindings(findings, list.Rows, list.Scroller);
                list.Show();
                // beside what a click goes to, which is in the middle of the map
                if (PresentationSource.FromVisual(map) != null)
                {
                    Point corner = map.PointToScreen(new Point(map.ActualWidth, 0));
                    DockScreen.MoveTo(list, (int)corner.X - DockScreen.GetBounds(list).Width - 12, (int)corner.Y + 48);
                }
                SceneryEditorWindow.BringToFront(list);
            }));
        }

        public void CloseFindings() => checkWindow?.Close();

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
        public static bool MayExport(out List<SceneryCheck.Finding> findings)
        {
            findings = new List<SceneryCheck.Finding>();
            try
            {
                if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition) || Room.Changed(Level.Skyhold.Rooms()).Count == 0)
                    return true;
                findings = Check(Level.Skyhold);
                if (findings.Count == 0)
                    return true;
                bool isKnown = findings.All(f => Done.Seen.Any(f.IsSame));
                Log(findings, !isKnown);
                if (isKnown)
                    return true;
                Done.Seen.AddRange(findings);
                return AskAbout(findings);
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Scenery Editor: the changes couldn't be checked: {0}", e.GetBaseException().Message);
                return true;
            }
        }

        private static void Log(List<SceneryCheck.Finding> findings, bool isWhole)
        {
            const int Most = 200;
            List<string> lines = new List<string> { string.Join(", ", findings.GroupBy(f => f.Kind).Select(k => k.Key.Name + ": " + k.Count())) };
            if (isWhole)
            {
                lines.AddRange(findings.Take(Most).Select(f => "  " + f.Kind.Name + ": " + f.Name + (f.Name == f.Room.Filename ? "" : " in " + f.Room.Filename)));
                if (findings.Count > Most)
                    lines.Add("  and " + (findings.Count - Most) + " more");
                lines.Add("  The Check button in the Scenery Editor shows them too, and a click there goes to each one");
            }
            App.Logger.Log("Scenery Editor: the check found {0}", string.Join("\n", lines));
        }

        // most findings do no harm, and then it has to sound like that
        private static bool AskAbout(List<SceneryCheck.Finding> findings)
        {
            List<string> Say(bool isHarmless) => findings.Where(f => f.Kind.IsHarmless == isHarmless).GroupBy(f => f.Kind).Select(k => k.Key.Say(k.Count())).ToList();
            List<string> problems = Say(false), harmless = Say(true);
            if (problems.Count == 0)
            {
                string fine = "Your mod is ready to export.\n\n" + string.Join("\n\n", harmless) + "\n\n" + (harmless.Count == 1 ? "This does" : "These do") + " no harm.";
                return FrostyMessageBox.ShowYesNo(fine, MessageTitle, "Export", "Show the List") == MessageBoxResult.Yes;
            }
            string text = "Some of your changes in Skyhold may not work in the game.\n\n" + string.Join("\n\n", problems) + (harmless.Count == 0 ? "" : "\n\nThis does no harm:\n\n" + string.Join("\n\n", harmless));
            return FrostyMessageBox.ShowYesNo(text, MessageTitle, "Show the List", "Export Anyway") == MessageBoxResult.No;
        }

        private void ListFindings(List<SceneryCheck.Finding> findings, Panel list, ScrollViewer scroller)
        {
            Done.Seen.AddRange(findings);
            list.Children.Clear();
            scroller.ScrollToTop();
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
