using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FrostyEditor.Docking
{
    // where a dragged panel would go
    public class DockTarget
    {
        public DockSite Site;
        public DockTabs Group;
        public DockSide Side;
        public int Index = -1;
        public Rect Preview;
        public string Text;
    }

    // [Fork] the area of a window that holds panels, with the blue preview over it while one is dragged
    public class DockSite : Grid
    {
        private const double EdgeBand = 28;

        private readonly DockManager manager;
        private readonly Border holder = new Border();
        private readonly Canvas overlay = new Canvas { IsHitTestVisible = false };
        private readonly Border preview = new Border { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(4), Visibility = Visibility.Collapsed };
        private DockNode root;

        public DockWindow Window { get; }
        public bool IsFloating => Window != null;

        public DockNode Root
        {
            get => root;
            set
            {
                if (root != null)
                    root.Site = null;
                root = value;
                holder.Child = null;
                if (root == null)
                    return;
                root.Parent = null;
                root.Site = this;
                (root.View.Parent as Panel)?.Children.Remove(root.View);
                holder.Child = root.View;
            }
        }

        public DockSite(DockManager manager, DockWindow window)
        {
            this.manager = manager;
            Window = window;
            overlay.Children.Add(preview);
            preview.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            Children.Add(holder);
            Children.Add(overlay);
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
        }

        public void Refresh()
        {
            if (root == null)
                return;
            root.Refresh();
            root.View.Visibility = root.IsShown ? Visibility.Visible : Visibility.Collapsed;
        }

        public void ShowPreview(DockTarget target)
        {
            preview.Visibility = target == null ? Visibility.Collapsed : Visibility.Visible;
            if (target == null)
                return;
            if (preview.BorderBrush is SolidColorBrush accent)
                preview.Background = new SolidColorBrush(Color.FromArgb(60, accent.Color.R, accent.Color.G, accent.Color.B));
            Canvas.SetLeft(preview, target.Preview.X);
            Canvas.SetTop(preview, target.Preview.Y);
            preview.Width = Math.Max(2, target.Preview.Width);
            preview.Height = Math.Max(2, target.Preview.Height);
        }

        public DockTarget FindTarget(Point point, DockPiece piece)
        {
            Rect all = new Rect(0, 0, ActualWidth, ActualHeight);
            if (!all.Contains(point))
                return null;
            if (root == null || !root.IsShown)
                return new DockTarget { Site = this, Side = DockSide.Middle, Preview = all, Text = "Here" };

            List<DockTabs> groups = root.Groups.Where(group => group.IsShown).ToList();
            if (groups.Count > 1)
            {
                DockSide edge = SideOf(point, all, EdgeBand, EdgeBand);
                if (edge != DockSide.Middle)
                    return new DockTarget { Site = this, Side = edge, Preview = PartOf(all, edge, 0.25), Text = "Along the " + (edge == DockSide.Left ? "left side" : edge == DockSide.Right ? "right side" : edge == DockSide.Top ? "top" : "bottom") };
            }

            foreach (DockTabs group in groups)
            {
                Rect area = new Rect(group.View.TranslatePoint(new Point(0, 0), this), group.View.RenderSize);
                if (!area.Contains(point))
                    continue;

                double strip = group.IsDocuments ? 0 : group.TabsView.Strip.ActualHeight;
                if (point.Y < area.Y + strip)
                {
                    int index = group.TabsView.IndexAt(point.X - area.X);
                    double x = area.X + group.TabsView.EdgeOf(index);
                    return new DockTarget { Site = this, Group = group, Side = DockSide.Middle, Index = index, Preview = new Rect(Math.Max(0, x - 1), area.Y, 3, strip), Text = "Tab in this row" };
                }

                bool isAlone = group.Shown.Count() == 1 && group.Shown.First() == piece;
                DockSide side = isAlone ? DockSide.Middle : SideOf(point, area, area.Width * 0.22, area.Height * 0.22);
                if (side == DockSide.Middle)
                {
                    if (group.IsDocuments)
                        return null;
                    return new DockTarget { Site = this, Group = group, Side = side, Index = isAlone ? group.Ids.IndexOf(piece.Id) : group.Ids.Count, Preview = area, Text = isAlone ? "Where it was" : "Tab beside " + group.Front.Title };
                }

                string name = group.IsDocuments ? "the open asset" : group.Front.Title;
                string text = side == DockSide.Left ? "Left of " : side == DockSide.Right ? "Right of " : side == DockSide.Top ? "Above " : "Below ";
                return new DockTarget { Site = this, Group = group, Side = side, Preview = PartOf(area, side, group.IsDocuments ? 0.3 : 0.5), Text = text + name };
            }
            return null;
        }

        private static DockSide SideOf(Point point, Rect area, double bandX, double bandY)
        {
            double left = (point.X - area.Left) / bandX, right = (area.Right - point.X) / bandX;
            double top = (point.Y - area.Top) / bandY, bottom = (area.Bottom - point.Y) / bandY;
            double nearest = Math.Min(Math.Min(left, right), Math.Min(top, bottom));
            if (nearest >= 1)
                return DockSide.Middle;
            return nearest == left ? DockSide.Left : nearest == right ? DockSide.Right : nearest == top ? DockSide.Top : DockSide.Bottom;
        }

        private static Rect PartOf(Rect area, DockSide side, double part)
        {
            double width = area.Width * part, height = area.Height * part;
            switch (side)
            {
                case DockSide.Left: return new Rect(area.X, area.Y, width, area.Height);
                case DockSide.Right: return new Rect(area.Right - width, area.Y, width, area.Height);
                case DockSide.Top: return new Rect(area.X, area.Y, area.Width, height);
                default: return new Rect(area.X, area.Bottom - height, area.Width, height);
            }
        }
    }
}
