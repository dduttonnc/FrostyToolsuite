using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace FrostyEditor.Docking
{
    public enum DockSide
    {
        Middle,
        Left,
        Right,
        Top,
        Bottom
    }

    // [Fork] a window's panels: splits with tab groups in them. Each node keeps its view, so nothing is loaded again when panels come and go
    public abstract class DockNode
    {
        public const string Documents = "docs", Browser = "cb";

        private DockSite site;

        public DockSplit Parent { get; internal set; }

        // the window area the node is in, kept by the topmost node
        public DockSite Site
        {
            get => Parent != null ? Parent.Site : site;
            internal set => site = value;
        }

        // pixels when the documents are in the same split, else a share
        public double Size { get; set; } = 300;

        public abstract FrameworkElement View { get; }
        public abstract bool IsShown { get; }
        public abstract IEnumerable<DockTabs> Groups { get; }
        public abstract Size MinSize { get; }
        public abstract JObject ToJson();
        public abstract void Refresh();

        public bool HasDocuments => Groups.Any(group => group.IsDocuments);

        public static DockNode FromJson(DockManager manager, JObject json)
        {
            DockNode node;
            if (json?["split"] != null)
            {
                DockSplit split = new DockSplit(manager, (string)json["split"] == "rows");
                foreach (JToken item in json["items"] as JArray ?? new JArray())
                {
                    if (FromJson(manager, item as JObject) is DockNode child)
                        split.Insert(split.Items.Count, child);
                }
                if (split.Items.Count == 0)
                    return null;
                node = split.Items.Count == 1 ? split.Take(split.Items[0]) : split;
            }
            else if (json?["tabs"] is JArray tabs)
            {
                DockTabs group = new DockTabs(manager);
                foreach (string id in tabs.Select(tab => (string)tab).Where(id => !string.IsNullOrEmpty(id)))
                    group.Ids.Add(id);
                if (group.Ids.Count == 0)
                    return null;
                group.Open = (string)json["open"] ?? group.Ids[0];
                node = group;
            }
            else
            {
                return null;
            }

            double size = (double?)json["size"] ?? 300;
            node.Size = size > 0 && size < 100000 ? size : 300;
            return node;
        }
    }

    public class DockTabs : DockNode
    {
        private readonly DockManager manager;
        private readonly DockTabsView view;

        public List<string> Ids { get; } = new List<string>();
        public string Open { get; set; }

        // the tab that was picked before that one
        public string Before { get; set; }
        public bool IsDocuments => Ids.Contains(Documents);

        public override FrameworkElement View => view;
        public DockTabsView TabsView => view;
        public override IEnumerable<DockTabs> Groups => new[] { this };
        public IEnumerable<DockPiece> Shown => Ids.Select(manager.Find).Where(piece => piece != null && manager.IsVisible(piece, Site));
        public override bool IsShown => Shown.Any();

        // the tab that was picked by hand while it had nothing to show, so it stays in front
        public string Kept { get; set; }

        // the picked tab, or the first one when that one has stepped aside or has nothing to show
        public DockPiece Front
        {
            get
            {
                DockPiece picked = Shown.FirstOrDefault(piece => piece.Id == Open) ?? Shown.FirstOrDefault();
                return picked == null || picked.IsFitting || Kept == picked.Id ? picked : Shown.FirstOrDefault(piece => piece.IsFitting) ?? picked;
            }
        }

        public override Size MinSize
        {
            get
            {
                DockPiece front = Front;
                return front == null ? new Size(0, 0) : new Size(front.MinWidth, front.MinHeight + (IsDocuments ? 0 : 29));
            }
        }

        public DockTabs(DockManager manager)
        {
            this.manager = manager;
            view = new DockTabsView(manager, this);
        }

        public override void Refresh()
        {
            if (manager.Find(Open)?.IsFitting != false)
                Kept = null;
            view.Refresh();
        }

        public override JObject ToJson() => new JObject { ["tabs"] = new JArray(Ids), ["open"] = Open, ["size"] = Math.Round(Size, 3) };
    }

    public class DockSplit : DockNode
    {
        private const double Gap = 4;

        // [Editor fix] shares out the space it is given before it is measured. Doing it after the size changed could go back and forth by a pixel for a minute, at 125% scaling
        private class SplitGrid : Grid
        {
            public Action<Size> SpaceGiven;

            protected override Size MeasureOverride(Size constraint)
            {
                SpaceGiven(constraint);
                return base.MeasureOverride(constraint);
            }
        }

        private readonly DockManager manager;
        private readonly SplitGrid view = new SplitGrid();
        private readonly List<GridSplitter> splitters = new List<GridSplitter>();
        private double space;

        // rows are on top of each other, columns side by side
        public bool Rows { get; }
        public List<DockNode> Items { get; } = new List<DockNode>();

        public override FrameworkElement View => view;
        public override bool IsShown => Items.Any(item => item.IsShown);
        public override IEnumerable<DockTabs> Groups => Items.SelectMany(item => item.Groups);

        public override Size MinSize
        {
            get
            {
                double along = 0, across = 0;
                foreach (Size size in Items.Where(item => item.IsShown).Select(item => item.MinSize))
                {
                    along += (Rows ? size.Height : size.Width) + (along > 0 ? Gap : 0);
                    across = Math.Max(across, Rows ? size.Width : size.Height);
                }
                return Rows ? new Size(across, along) : new Size(along, across);
            }
        }

        public DockSplit(DockManager manager, bool rows)
        {
            this.manager = manager;
            Rows = rows;
            view.SpaceGiven = size =>
            {
                double given = Rows ? size.Height : size.Width;
                if (given == space || double.IsInfinity(given))
                    return;
                space = given;
                Arrange();
            };
        }

        public void Insert(int index, DockNode node)
        {
            node.Parent = this;
            Items.Insert(index, node);
            view.Children.Add(node.View);
        }

        public DockNode Take(DockNode node)
        {
            Items.Remove(node);
            view.Children.Remove(node.View);
            node.Parent = null;
            return node;
        }

        public void Swap(DockNode old, DockNode replacement)
        {
            int index = Items.IndexOf(old);
            replacement.Size = old.Size;
            Take(old);
            Insert(index, replacement);
        }

        public override void Refresh()
        {
            foreach (DockNode item in Items)
                item.Refresh();
            Arrange();
        }

        private void Arrange()
        {
            List<DockNode> shown = Items.Where(item => item.IsShown).ToList();
            DockNode filler = shown.FirstOrDefault(item => item.HasDocuments);
            double room = space - Gap * Math.Max(0, shown.Count - 1);
            double shrink = 1;
            if (filler != null && room > 0)
            {
                // the documents always keep about a third of a small window
                Size least = filler.MinSize;
                double fixedSizes = shown.Where(item => item != filler).Sum(item => item.Size);
                double free = Math.Max(room * 0.2, room - Math.Max(room * 0.34, Rows ? least.Height : least.Width));
                shrink = fixedSizes > free ? free / fixedSizes : 1;
            }

            view.RowDefinitions.Clear();
            view.ColumnDefinitions.Clear();
            foreach (GridSplitter splitter in splitters)
                splitter.Visibility = Visibility.Collapsed;
            foreach (DockNode item in Items)
                item.View.Visibility = shown.Contains(item) ? Visibility.Visible : Visibility.Collapsed;

            for (int i = 0; i < shown.Count; i++)
            {
                DockNode item = shown[i];
                if (i > 0)
                {
                    AddDefinition(new GridLength(Gap), 0);
                    Place(GetSplitter(i - 1), i * 2 - 1);
                }

                Size least = item.MinSize;
                double min = Math.Min(Rows ? least.Height : least.Width, room > 0 ? Math.Floor(room / shown.Count) : double.MaxValue);
                bool isStar = filler == null || item == filler;
                AddDefinition(isStar ? new GridLength(filler == null ? Math.Max(1, item.Size) : 1, GridUnitType.Star) : new GridLength(Math.Max(min, Math.Floor(item.Size * shrink))), min);
                Place(item.View, i * 2);
            }
        }

        private void AddDefinition(GridLength length, double min)
        {
            if (Rows)
                view.RowDefinitions.Add(new RowDefinition { Height = length, MinHeight = min });
            else
                view.ColumnDefinitions.Add(new ColumnDefinition { Width = length, MinWidth = min });
        }

        private void Place(FrameworkElement element, int index)
        {
            Grid.SetRow(element, Rows ? index : 0);
            Grid.SetColumn(element, Rows ? 0 : index);
        }

        private GridSplitter GetSplitter(int index)
        {
            while (splitters.Count <= index)
            {
                GridSplitter splitter = new GridSplitter
                {
                    ResizeDirection = Rows ? GridResizeDirection.Rows : GridResizeDirection.Columns,
                    ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Cursor = Rows ? System.Windows.Input.Cursors.SizeNS : System.Windows.Input.Cursors.SizeWE
                };
                splitter.SetResourceReference(FrameworkElement.StyleProperty, "DockSplitterStyle");
                splitter.DragCompleted += Splitter_DragCompleted;
                splitters.Add(splitter);
                view.Children.Add(splitter);
            }
            splitters[index].Visibility = Visibility.Visible;
            return splitters[index];
        }

        private void Splitter_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            foreach (DockNode item in Items.Where(item => item.IsShown))
                item.Size = Math.Max(1, Rows ? item.View.ActualHeight : item.View.ActualWidth);
            Arrange();
            manager.OnArranged();
        }

        public override JObject ToJson() => new JObject { ["split"] = Rows ? "rows" : "columns", ["items"] = new JArray(Items.Select(item => item.ToJson())), ["size"] = Math.Round(Size, 3) };
    }
}
