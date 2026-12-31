using Frosty.Controls;
using Frosty.Core.Controls;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FrostyEditor.Windows
{
    // [Fork] turns the properties beside an asset's viewer into panels of the Unreal layout, for older plugins too
    public class EditorPanels
    {
        private const string PropertyGridName = "PART_AssetPropertyGrid";
        private static readonly Dictionary<string, string> tabPanels = new Dictionary<string, string>
        {
            { "Properties", "details" }, { "Variations", "variations" }, { "Mesh", "parts" }, { "Scene", "scene" }
        };

        private readonly ControlMover mover = new ControlMover();

        public FrostyAssetEditor Editor { get; }
        public Dictionary<string, FrameworkElement> Panels { get; } = new Dictionary<string, FrameworkElement>();

        private EditorPanels(FrostyAssetEditor editor)
        {
            Editor = editor;
        }

        public static EditorPanels Take(FrostyAssetEditor editor)
        {
            EditorPanels panels = new EditorPanels(editor);
            editor.ApplyTemplate();
            if (VisualTreeHelper.GetChildrenCount(editor) == 0 || !(VisualTreeHelper.GetChild(editor, 0) is Grid root) || root.ColumnDefinitions.Count < 2)
                return panels;
            if (!(editor.Template?.FindName(PropertyGridName, editor) is FrostyPropertyGrid grid))
                return panels;

            FrameworkElement side = root.Children.OfType<FrameworkElement>().FirstOrDefault(child => Holds(child, grid));
            if (side == null || Grid.GetColumnSpan(side) != 1 || !root.Children.OfType<FrameworkElement>().Any(child => child != side && !(child is GridSplitter) && Grid.GetColumn(child) != Grid.GetColumn(side)))
                return panels;

            int column = Grid.GetColumn(side);
            FrostyTabControl tabs = Descendants(side).OfType<FrostyTabControl>().FirstOrDefault(control => control.Items.OfType<FrostyTabItem>().Any(item => Holds(item.Content as DependencyObject, grid)));
            bool isAll = true;
            if (tabs != null)
            {
                foreach (FrostyTabItem item in tabs.Items.OfType<FrostyTabItem>().ToList())
                {
                    if (item.Header is string header && tabPanels.TryGetValue(header, out string id) && item.Content is FrameworkElement content && !panels.Panels.ContainsKey(id))
                    {
                        panels.Add(id, panels.mover.TakeContent(item, content));
                        panels.mover.Set(item, UIElement.VisibilityProperty, Visibility.Collapsed);
                    }
                    else
                    {
                        isAll = false;
                    }
                }
                if (!isAll)
                    tabs.SelectedItem = tabs.Items.OfType<FrostyTabItem>().FirstOrDefault(item => item.Visibility == Visibility.Visible);
            }
            else
            {
                panels.Add("details", panels.mover.Take((side as FrostyDockablePanel)?.Content as FrameworkElement ?? side));
            }

            // the viewer gets the room, unless a plugin added a tab of its own there
            if (isAll)
            {
                foreach (FrameworkElement child in root.Children)
                {
                    if (child == side || child is GridSplitter)
                        panels.mover.Set(child, UIElement.VisibilityProperty, Visibility.Collapsed);
                }
                panels.mover.Set(root.ColumnDefinitions[column], ColumnDefinition.MinWidthProperty, 0.0);
                panels.mover.Set(root.ColumnDefinitions[column], ColumnDefinition.WidthProperty, new GridLength(0));
            }
            return panels;
        }

        private void Add(string id, FrameworkElement content)
        {
            FrostyAssetPanel panel = new FrostyAssetPanel(Editor) { Child = content };
            EditorLook.SetIsUnreal(panel, true);
            Panels.Add(id, panel);
        }

        public void GiveBack()
        {
            foreach (FrameworkElement panel in Panels.Values)
                ControlMover.Detach(panel);
            Panels.Clear();
            mover.Restore();
        }

        private static bool Holds(DependencyObject parent, DependencyObject element)
        {
            for (DependencyObject at = element; at != null; at = LogicalTreeHelper.GetParent(at))
            {
                if (at == parent)
                    return true;
            }
            return false;
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            foreach (DependencyObject child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
            {
                yield return child;
                foreach (DependencyObject inner in Descendants(child))
                    yield return inner;
            }
        }
    }
}
