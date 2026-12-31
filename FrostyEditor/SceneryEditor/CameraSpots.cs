using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Media3D;
using Frosty.Core;

namespace FrostyEditor.Scenery
{
    // a view of the map to come back to
    public class CameraSpot
    {
        public string Name { get; set; } = "";
        public Point3D Eye { get; set; }
        public double Angle { get; set; }
        public double Tilt { get; set; }

        // how far the eye is from the middle of the picture
        public double Away { get; set; }

        // NaN for all of them
        public double Floor { get; set; }

        public override string ToString() => string.Join(";", new[] { Eye.X, Eye.Y, Eye.Z, Angle, Tilt, Away, Floor }.Select(n => Math.Round(n, 3).ToString(CultureInfo.InvariantCulture)).Concat(new[] { Name }));

        public static CameraSpot Read(string text)
        {
            string[] parts = text.Split(new[] { ';' }, 8);
            double[] n = parts.Take(7).Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : double.PositiveInfinity).ToArray();
            return parts.Length != 8 || n.Any(double.IsInfinity) || n.Take(6).Any(double.IsNaN) || n[5] <= 0 ? null
                : new CameraSpot { Eye = new Point3D(n[0], n[1], n[2]), Angle = n[3], Tilt = n[4], Away = n[5], Floor = n[6], Name = parts[7] };
        }

        // X, Y and Z of a typed or pasted line, null when it isn't clear which numbers they are
        public static Point3D? PlaceIn(string text)
        {
            foreach (string number in new[] { @"-?\d+(?:\.\d+)?", @"-?\d+(?:,\d+)?" })
            {
                List<string> found = "XYZ".Select(axis => Regex.Matches(text, @"(?<!\w)" + axis + @"\s*[:=]?\s*(" + number + @")(?![\w.]*\w|,\d)", RegexOptions.IgnoreCase)).Where(m => m.Count == 1).Select(m => m[0].Groups[1].Value).ToList();
                // without the letters
                if (found.Count == 0)
                    found = Regex.Matches(text, @"(?<![\w.-])" + number + @"(?![\w.]*\w)").Cast<Match>().Select(m => m.Value).ToList();
                if (found.Count == 3)
                {
                    double[] n = found.Select(f => double.Parse(f.Replace(',', '.'), CultureInfo.InvariantCulture)).ToArray();
                    return new Point3D(n[0], n[1], n[2]);
                }
            }
            return null;
        }

        public static string TextOf(Point3D spot) => string.Format(CultureInfo.InvariantCulture, "X {0:0.00}  Y {1:0.00}  Z {2:0.00}", spot.X, spot.Y, spot.Z);
    }

    public partial class SceneryEditor
    {
        private const string NeedsPerspective = "That only works with Perspective, not From Above.";

        // by number, 0 is never used
        private readonly CameraSpot[] cameras = new CameraSpot[10];

        // each area has its own
        private string CamerasOption => "SceneryEditorCameras" + level.Name;

        private void ConnectCamera()
        {
            foreach (string line in Config.Get(CamerasOption, "", ConfigScope.Game).Split('|'))
            {
                if (line.Length > 2 && line[0] >= '1' && line[0] <= '9')
                    cameras[line[0] - '0'] = CameraSpot.Read(line.Substring(2));
            }
            ShowCameras();
            Popup views = Part<Popup>("ViewList");
            map.CameraAsked += (number, saves) => Try(() =>
            {
                if (saves)
                    SaveCamera(number);
                else
                    GoToCamera(number);
            });
            map.SpotAsked += () => Try(AskForSpot);
            Part<ButtonBase>("SaveCamera").Click += (s, e) =>
            {
                views.IsOpen = false;
                Try(() => SaveCamera(Array.FindIndex(cameras, 1, c => c == null)));
            };
            Part<ButtonBase>("GoToSpot").Click += (s, e) =>
            {
                views.IsOpen = false;
                Try(AskForSpot);
            };
        }

        private void SaveCamera(int number)
        {
            if (!(map.Camera is CameraSpot camera))
                map.Say(NeedsPerspective);
            else if (number < 1)
                map.Say("All nine camera spots are used. Press Ctrl and a number to replace one, or take one out of the list.");
            else
            {
                camera.Name = Rows.FirstOrDefault(r => r.Entry == RoomOfCamera())?.BestName ?? level.Name;
                StoreCamera(number, camera);
                map.Say("This view is camera spot " + number + " now. Press " + number + " to come back to it.");
            }
        }

        private void StoreCamera(int number, CameraSpot camera)
        {
            cameras[number] = camera;
            Config.Add(CamerasOption, string.Join("|", cameras.Select((c, i) => i + ":" + c).Where((c, i) => cameras[i] != null)), ConfigScope.Game);
            Config.Save();
            ShowCameras();
        }

        private void GoToCamera(int number)
        {
            if (cameras[number] == null)
                map.Say("There is no camera spot " + number + " yet. Ctrl + " + number + " saves the view you have now.");
            else if (!map.ShowFrom(cameras[number]))
                map.Say(NeedsPerspective);
        }

        private void ShowCameras()
        {
            Panel list = Part<Panel>("Cameras");
            list.Children.Clear();
            for (int i = 1; i < cameras.Length; i++)
            {
                if (cameras[i] == null)
                    continue;
                int number = i;
                DockPanel row = new DockPanel();
                Button remove = new Button { Tag = "Close", ToolTip = "Takes this camera spot out of the list" }, go = new Button { Content = cameras[i].Name, Tag = i.ToString(), ToolTip = "Goes back to this view (" + i + ")" };
                remove.SetResourceReference(StyleProperty, "SceneryFlat");
                go.SetResourceReference(StyleProperty, "SceneryRowButton");
                DockPanel.SetDock(remove, Dock.Right);
                remove.Click += (s, e) => Try(() => StoreCamera(number, null));
                go.Click += (s, e) =>
                {
                    Part<Popup>("ViewList").IsOpen = false;
                    Try(() => GoToCamera(number));
                };
                row.Children.Add(remove);
                row.Children.Add(go);
                list.Children.Add(row);
            }
        }

        private void CopySpot(Point3D spot)
        {
            try
            {
                Clipboard.SetText(CameraSpot.TextOf(spot));
            }
            catch (ExternalException)
            {
                map.Say("Another program is using the clipboard right now. Try it again.");
            }
        }

        private void AskForSpot()
        {
            if (map.Camera == null)
            {
                map.Say(NeedsPerspective);
                return;
            }
            SpotWindow window = new SpotWindow(spot => map.IsNearLevel(spot) ? null : "That is far away from " + level.Name + ".") { Owner = Window.GetWindow(this) };
            isAsking = true;
            bool isAsked;
            try
            {
                isAsked = window.ShowDialog() == true;
            }
            finally
            {
                isAsking = false;
            }
            map.Focus();
            if (!isAsked)
                return;
            map.ShowSpot(window.Spot);
            string room = Rows.FirstOrDefault(r => r.Entry == RoomAt(window.Spot))?.BestName;
            map.Say(CameraSpot.TextOf(window.Spot) + (room != null ? ", " + room : "") + ". The mark goes away with the next click on the map.");
        }
    }
}
