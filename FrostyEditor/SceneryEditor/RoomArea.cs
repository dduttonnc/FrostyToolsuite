using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;

namespace FrostyEditor.Scenery
{
    // the limits of a room from above, a box that is turned like most of the things in it
    public class RoomArea
    {
        public double Angle { get; }

        // in the level, X and Z
        public Point[] Corners { get; }

        private readonly Rect box;

        public RoomArea(IReadOnlyCollection<MapItem> things)
        {
            box = BoxAt(things, 0);
            // to the nearest 5 degrees, walls can stand a tiny bit off
            IGrouping<double, double> most = things.Select(TurnOf).GroupBy(t => Math.Round(t / 5) * 5 % 90).OrderByDescending(g => g.Count()).First();
            double angle = most.OrderBy(t => t).ElementAt(most.Count() / 2);
            if (most.Key != 0)
            {
                Rect turned = BoxAt(things, angle);
                double bigger = turned.Width * turned.Height / Math.Max(0.01, box.Width * box.Height);
                if (bigger < 0.9 || bigger < 1.1 && most.Count() > things.Count / 2)
                {
                    box = turned;
                    Angle = angle;
                }
            }
            Corners = new[] { box.TopLeft, box.TopRight, box.BottomRight, box.BottomLeft }.Select(p => (Point)MapView.Turn((Vector)p, Angle)).ToArray();
        }

        // 0 to 90 degrees, a thing turned by a quarter fits the same walls
        private static double TurnOf(MapItem thing) => (Math.Atan2(thing.Place.M13, thing.Place.M11) * 180 / Math.PI + 360) % 90;

        private static Rect BoxAt(IEnumerable<MapItem> things, double angle)
        {
            Rect box = Rect.Empty;
            foreach (Point corner in things.SelectMany(t => t.Outline))
                box.Union((Point)MapView.Turn((Vector)corner, -angle));
            return box;
        }

        public bool Contains(double x, double z) => box.Contains((Point)MapView.Turn(new Vector(x, z), -Angle));

        // whether something in this upright box can be in the room
        public bool Touches(Rect3D thing)
        {
            double halfX = thing.SizeX / 2, halfZ = thing.SizeZ / 2, sin = Math.Abs(Math.Sin(Angle * Math.PI / 180)), cos = Math.Abs(Math.Cos(Angle * Math.PI / 180));
            Vector middle = MapView.Turn(new Vector(thing.X + halfX, thing.Z + halfZ), -Angle);
            double wide = halfX * cos + halfZ * sin, high = halfX * sin + halfZ * cos;
            return middle.X - wide < box.Right && middle.X + wide > box.Left && middle.Y - high < box.Bottom && middle.Y + high > box.Top;
        }
    }
}
