using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FrostyEditor.Windows
{
    // [Fork] frame of the Unreal layout: toolbar, tabs, panels and status row. MainWindow.Unreal.cs fills it
    public partial class UnrealLayout : UserControl
    {
        private readonly Dictionary<TextBlock, double> hidden = new Dictionary<TextBlock, double>();

        public UnrealLayout()
        {
            InitializeComponent();
            ToolsHost.SizeChanged += (s, e) => FitTools();
            Tools.SizeChanged += (s, e) => FitTools();
        }

        private const double FindWidth = 290, LeastFindWidth = 130, FindIconWidth = 37;

        // in a narrow window the search field shrinks to its icon, then the buttons give up their texts, one after the other, so Launch and Options stay in reach
        private void FitTools()
        {
            List<TextBlock> texts = GetTexts().Where(text => ((UIElement)text.Parent).IsVisible).ToList();
            double needed = Tools.Margin.Left + Tools.Margin.Right + Tools.Children.Cast<UIElement>().Where(child => child != FindButton).Sum(child => child.DesiredSize.Width) + texts.Where(hidden.ContainsKey).Sum(text => hidden[text]);
            double room = ToolsHost.ActualWidth - needed - FindButton.Margin.Left - FindButton.Margin.Right;
            FindButton.Width = room < LeastFindWidth ? FindIconWidth : Math.Min(FindWidth, room);
            FindText.Visibility = room < LeastFindWidth ? Visibility.Collapsed : Visibility.Visible;
            FindKeys.Visibility = room < LeastFindWidth + 40 ? Visibility.Collapsed : Visibility.Visible;
            needed += FindButton.Width + FindButton.Margin.Left + FindButton.Margin.Right;
            foreach (TextBlock text in texts)
            {
                bool isHidden = hidden.TryGetValue(text, out double width);
                if (needed > ToolsHost.ActualWidth)
                {
                    if (!isHidden)
                        hidden[text] = width = text.DesiredSize.Width;
                    text.SetCurrentValue(VisibilityProperty, Visibility.Collapsed);
                    needed -= width;
                }
                else if (isHidden)
                {
                    hidden.Remove(text);
                    text.SetCurrentValue(VisibilityProperty, Visibility.Visible);
                }
            }
        }

        private IEnumerable<TextBlock> GetTexts()
        {
            foreach (Button button in new[] { ImportProjectButton, ImportButton, ExportButton, RevertButton, BundleButton, SceneryButton, ExportModButton })
                yield return ((Panel)button.Content).Children.OfType<TextBlock>().First();

            // a plugin's button without an icon keeps its text
            foreach (ItemsControl items in new[] { AssetToolItems, PluginToolItems })
            {
                foreach (object item in items.Items)
                {
                    if (items.ItemContainerGenerator.ContainerFromItem(item) is ContentPresenter holder && VisualTreeHelper.GetChildrenCount(holder) > 0
                        && holder.ContentTemplate?.FindName("text", holder) is TextBlock text && text.Text.Length > 0
                        && holder.ContentTemplate.FindName("icon", holder) is Image icon && icon.Source != null)
                        yield return text;
                }
            }
        }
    }
}
