using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using FrostyEditor.Scenery;

namespace FrostyEditor.Windows
{
    // the highlights of the Editor and the Scenery Editor from WhatsNew.txt, and the whole change log one click away
    public partial class WhatsNewPanel : UserControl
    {
        private const double TwoColumns = 640;

        public WhatsNewPanel()
        {
            InitializeComponent();
            FillGroups();
        }

        // a line with a dash is a point, "title: text", any other line starts a group
        private void FillGroups()
        {
            StackPanel group = null;
            foreach (string line in ReadText("WhatsNew.txt").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!line.StartsWith("- "))
                {
                    group = new StackPanel { Margin = new Thickness(0, 0, 24, 8) };
                    group.Children.Add(TextOf(line == "Scenery Editor" ? line + " (SE " + SceneryEditorWindow.BuildNumber + ")" : line, "HeaderFontBrush", 15, 8));
                    groups.Children.Add(group);
                    continue;
                }

                int split = line.IndexOf(": ");
                group.Children.Add(TextOf(line.Substring(2, split - 2), "FontColor", 0, 8));
                TextBlock text = TextOf(line.Substring(split + 2), "SecondaryFontBrush", 0, 1);
                text.FontWeight = FontWeights.Normal;
                group.Children.Add(text);
            }
        }

        private static TextBlock TextOf(string text, string brush, double size, double above)
        {
            TextBlock block = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, above, 0, 0) };
            block.SetResourceReference(TextBlock.ForegroundProperty, brush);
            if (size > 0)
                block.FontSize = size;
            return block;
        }

        private static string ReadText(string file)
        {
            using (StreamReader reader = new StreamReader(Application.GetResourceStream(new Uri("pack://application:,,,/" + file)).Stream))
                return reader.ReadToEnd();
        }

        // side by side where there's room
        private void groups_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool isWide = groups.ActualWidth >= TwoColumns;
            for (int i = 0; i < groups.Children.Count; i++)
            {
                Grid.SetColumn(groups.Children[i], isWide ? i % 2 : 0);
                Grid.SetRow(groups.Children[i], isWide ? i / 2 : i);
                Grid.SetColumnSpan(groups.Children[i], isWide ? 1 : 2);
            }
        }

        private void allLink_Click(object sender, RoutedEventArgs e)
        {
            bool showAll = allView.Visibility != Visibility.Visible;
            if (showAll && changeLogTextBlock.Text.Length == 0)
                changeLogTextBlock.Text = ReadText("EditorChangeLog.txt");
            allView.Visibility = showAll ? Visibility.Visible : Visibility.Collapsed;
            newView.Visibility = showAll ? Visibility.Collapsed : Visibility.Visible;
            titleText.Text = showAll ? "All Changes" : "What's New";
            allText.Text = showAll ? "Back to What's New" : "All Changes";
        }
    }
}
