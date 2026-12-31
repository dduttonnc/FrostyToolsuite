using Frosty.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Frosty.Core.Controls
{
    // [Fork] the path of the open folder. What doesn't fit folds into a button at the front, and the open folder always shows
    public class PathRow : Panel
    {
        private readonly Button more;
        private List<KeyValuePair<string, Action>> steps = new List<KeyValuePair<string, Action>>();
        private int folded;

        public PathRow()
        {
            ClipToBounds = true;
            more = MakeButton("\u2026", "The folders above this one", ListFolded);
            Children.Add(more);
        }

        // a name and what a click on it does, from the top down
        public void Show(IEnumerable<KeyValuePair<string, Action>> path)
        {
            steps = path.ToList();
            Children.RemoveRange(1, Children.Count - 1);
            for (int i = 0; i < steps.Count; i++)
            {
                DockPanel step = new DockPanel();
                if (i > 0)
                {
                    FrostyLineIcon arrow = new FrostyLineIcon { Kind = "chevron-right", Width = 12, Height = 12 };
                    arrow.SetResourceReference(FrostyLineIcon.ForegroundProperty, "SecondaryFontBrush");
                    step.Children.Add(arrow);
                }
                step.Children.Add(MakeButton(steps[i].Key, i == 0 ? "Everything in the game" : string.Join("/", steps.Skip(1).Take(i).Select(s => s.Key)), steps[i].Value));
                Children.Add(step);
            }
        }

        private static Button MakeButton(string text, string tip, Action click)
        {
            Button button = new Button { Content = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis }, ToolTip = tip, Height = 24, Padding = new Thickness(6, 0, 6, 0) };
            button.SetResourceReference(StyleProperty, "UnrealButtonStyle");
            button.Click += (s, e) => click();
            return button;
        }

        private void ListFolded()
        {
            ContextMenu list = new ContextMenu { PlacementTarget = more, Placement = PlacementMode.Bottom };
            foreach (KeyValuePair<string, Action> step in steps.Take(folded))
            {
                MenuItem item = new MenuItem { Header = new TextBlock { Text = step.Key } };
                item.Click += (s, e) => step.Value();
                list.Items.Add(item);
            }
            list.IsOpen = true;
        }

        protected override Size MeasureOverride(Size available)
        {
            double height = 0;
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(double.PositiveInfinity, available.Height));
                height = Math.Max(height, child.DesiredSize.Height);
            }
            double all = InternalChildren.Cast<UIElement>().Skip(1).Sum(child => child.DesiredSize.Width);

            folded = 0;
            if (all > available.Width)
            {
                double room = Math.Max(0, available.Width - more.DesiredSize.Width);
                while (folded < steps.Count - 1 && all > room)
                    all -= InternalChildren[++folded].DesiredSize.Width;
                if (all > room)
                    InternalChildren[InternalChildren.Count - 1].Measure(new Size(room, available.Height));
                all += more.DesiredSize.Width;
            }
            return new Size(Math.Min(all, available.Width), height);
        }

        protected override Size ArrangeOverride(Size final)
        {
            double x = 0;
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                UIElement child = InternalChildren[i];
                bool shows = i == 0 ? folded > 0 : i > folded;
                child.Visibility = shows ? Visibility.Visible : Visibility.Hidden;
                child.Arrange(new Rect(shows ? x : 0, 0, child.DesiredSize.Width, final.Height));
                x += shows ? child.DesiredSize.Width : 0;
            }
            return final;
        }
    }
}
