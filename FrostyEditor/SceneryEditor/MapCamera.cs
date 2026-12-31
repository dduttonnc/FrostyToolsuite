using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace FrostyEditor.Scenery
{
    // camera spots to come back to, and going to a spot by its numbers
    public partial class RoomMap
    {
        private const double PersonHeight = 1.8;

        // the spot somebody asked for, until the next click
        private Point3D? marked;

        // 1 to 9, true to save the view there
        public event Action<int, bool> CameraAsked;
        public event Action SpotAsked;

        // null without perspective
        public CameraSpot Camera => items.Count == 0 || view.Eye == 0 || view.Scale == 0 ? null
            : new CameraSpot { Eye = view.EyeSpot, Angle = view.Angle, Tilt = view.Tilt, Away = view.EyeAway, Floor = isAll || land != null ? double.NaN : height };

        private bool UseCameraKey(Key key, bool isRepeat)
        {
            if (key >= Key.NumPad1 && key <= Key.NumPad9)
                key = Key.D1 + (key - Key.NumPad1);
            bool isControl = Keyboard.Modifiers == ModifierKeys.Control, isSpot = key == Key.G && isControl;
            if (!isSpot && (key < Key.D1 || key > Key.D9) || !isControl && Keyboard.Modifiers != ModifierKeys.None || IsMouseCaptured || items.Count == 0)
                return false;
            if (isRepeat)
                return true;
            if (isSpot)
                SpotAsked?.Invoke();
            else
                CameraAsked?.Invoke(key - Key.D0, isControl);
            return true;
        }

        public bool ShowFrom(CameraSpot spot)
        {
            if (Camera == null || IsMouseCaptured)
                return false;
            FinishRaise();
            StopWalking();
            if (double.IsNaN(spot.Floor))
                ShowLayer(layers.DefaultIfEmpty(height).Last(), true);
            else
                ShowLayer(spot.Floor, false);
            // only somebody who flies can look up
            isWalking = spot.Tilt > MostTilt;
            LookFrom(spot.Angle, spot.Tilt, spot.Away);
            view = view.MovedBy(spot.Eye - view.EyeSpot);
            ShowMoved();
            return true;
        }

        public bool IsNearLevel(Point3D spot) => AwayFromCastle(spot).Length < 300;

        // from a few meters away, on a side where no wall is in between
        public bool ShowSpot(Point3D spot)
        {
            if (Camera == null || IsMouseCaptured)
                return false;
            FinishRaise();
            StopWalking();
            ShowLayerOf(spot.X, spot.Y, spot.Z);
            Point3D middle = spot + new Vector3D(0, PersonHeight / 2, 0);
            double angle = view.Angle, tilt = Math.Max(55, Math.Min(75, view.Tilt)), free = 0;
            foreach (double by in new[] { 0, 45, -45, 90, -90, 135, -135, 180 })
            {
                LookFrom(view.Angle, tilt, 1);
                MapView turned = view.TurnedTo(angle + by, tilt, null);
                Vector3D back = turned.EyeSpot - turned.SpotOf(new Point(ActualWidth / 2, ActualHeight / 2), 0);
                back.Normalize();
                double far = 6.5;
                FirstHit(middle, back, ref far);
                if (far <= free + 0.5)
                    continue;
                free = far;
                view = turned;
                if (far > 4)
                    break;
            }
            LookFrom(view.Angle, tilt, Math.Max(1, free - 0.4));
            view = view.MovedBy(middle - view.SpotOf(new Point(ActualWidth / 2, ActualHeight / 2), 0));
            marked = spot;
            ShowMoved();
            return true;
        }

        private void LookFrom(double angle, double tilt, double away)
        {
            view.Angle = angle % 360;
            view.Tilt = Math.Max(0, Math.Min(MostTilt, tilt));
            view.Scale = view.Eye / Math.Max(0.3, Math.Min(2000, away));
        }

        private void ShowMoved()
        {
            isViewPicked = true;
            wheelSpot = null;
            Turned?.Invoke();
            Redraw(true);
            FollowMouse(Mouse.GetPosition(this));
        }

        // a ring on the floor and a line as high as a person
        private void DrawMarked(DrawingContext context, MapView shown)
        {
            if (!(marked is Point3D spot) || !(shown.DepthOf(spot) > shown.Front) || !(shown.DepthOf(spot + new Vector3D(0, PersonHeight, 0)) > shown.Front))
                return;
            Point top = shown.ToScreen(spot + new Vector3D(0, PersonHeight, 0)), foot = shown.ToScreen(spot);
            StreamGeometry ring = new StreamGeometry();
            using (StreamGeometryContext line = ring.Open())
            {
                List<Point> points = Enumerable.Range(0, 24).Select(i => i * Math.PI / 12).Select(a => shown.ToScreen(spot + new Vector3D(0.4 * Math.Cos(a), 0, 0.4 * Math.Sin(a)))).ToList();
                line.BeginFigure(points[0], false, true);
                line.PolyLineTo(points.Skip(1).ToList(), true, true);
            }
            foreach (Pen pen in new[] { EdgeLine, MarkLine })
            {
                context.DrawGeometry(null, pen, ring);
                context.DrawLine(pen, foot, top);
            }
            context.DrawEllipse(UnsavedFill, DotLine, top, 5, 5);
        }
    }
}
