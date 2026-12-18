using FrostySdk;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Frosty.Core.Windows
{
    // a help text that ships inside the program, under FrostyPlugin/Guides
    public class Guide
    {
        public string Title { get; private set; }
        public string File { get; private set; }

        // the games it is for, or none for every game
        public ProfileVersion[] Games { get; private set; } = new ProfileVersion[0];

        public static readonly Guide[] All =
        {
            new Guide { Title = "Veilguard: Editing Cloth Meshes", File = "VeilguardCloth.txt", Games = new[] { ProfileVersion.DragonAgeTheVeilguard } }
        };

        public static IEnumerable<Guide> ForLoadedGame()
        {
            return All.Where(g => g.Games.Length == 0 || ProfilesLibrary.IsLoaded(g.Games));
        }
    }

    public partial class GuideWindow
    {
        private static readonly Dictionary<Guide, GuideWindow> s_open = new Dictionary<Guide, GuideWindow>();

        private GuideWindow(Guide guide)
        {
            InitializeComponent();

            Window mainWin = Application.Current.MainWindow;
            if (mainWin != null && mainWin != this)
            {
                Icon = mainWin.Icon;
                Owner = mainWin;
            }
            Title = guide.Title;

            string text;
            Uri uri = new Uri("pack://application:,,,/FrostyCore;component/Guides/" + guide.File);
            using (StreamReader reader = new StreamReader(Application.GetResourceStream(uri).Stream))
            {
                text = reader.ReadToEnd();
            }
            viewer.Document = Build(text);
        }

        // the window stays open next to the work, one per guide
        public static void Show(Guide guide)
        {
            GuideWindow window;
            if (s_open.TryGetValue(guide, out window))
            {
                if (window.WindowState == WindowState.Minimized)
                {
                    window.WindowState = WindowState.Normal;
                }
                window.Activate();
                return;
            }

            window = new GuideWindow(guide);
            window.Closed += (s, e) => s_open.Remove(guide);
            window.Show();
            s_open[guide] = window;
        }

        // "# " title, "## " heading, "- " bullet, "1. " step, "> " note, a blank line between blocks. `code` and **bold** inside a line
        private static FlowDocument Build(string text)
        {
            FlowDocument document = new FlowDocument
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13.5,
                PagePadding = new Thickness(22, 14, 22, 18),
                TextAlignment = TextAlignment.Left,
                IsHyphenationEnabled = false
            };
            document.SetResourceReference(FlowDocument.ForegroundProperty, "FontColor");

            List list = null;
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                string line = raw.TrimEnd();
                int dot = line.IndexOf(". ", StringComparison.Ordinal);
                int number = 0;
                bool step = dot > 0 && dot <= 2 && char.IsDigit(line[0]) && int.TryParse(line.Substring(0, dot), out number);
                bool bullet = line.StartsWith("- ", StringComparison.Ordinal);
                if (bullet || step)
                {
                    TextMarkerStyle marker = bullet ? TextMarkerStyle.Disc : TextMarkerStyle.Decimal;
                    if (list == null || list.MarkerStyle != marker)
                    {
                        list = new List { MarkerStyle = marker, StartIndex = step ? Math.Max(1, number) : 1, Margin = new Thickness(0, 2, 0, 8), Padding = new Thickness(26, 0, 0, 0) };
                        document.Blocks.Add(list);
                    }
                    Paragraph item = new Paragraph { Margin = new Thickness(0, 2, 0, 2), LineHeight = 20 };
                    AddInlines(item, line.Substring(bullet ? 2 : dot + 2));
                    list.ListItems.Add(new ListItem(item));
                    continue;
                }

                list = null;
                if (line.Length == 0)
                {
                    continue;
                }

                Paragraph paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 8), LineHeight = 20 };
                if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    paragraph.FontSize = 16;
                    paragraph.FontWeight = FontWeights.SemiBold;
                    paragraph.Margin = new Thickness(0, 16, 0, 6);
                    paragraph.SetResourceReference(TextElement.ForegroundProperty, "AccentBrush");
                    AddInlines(paragraph, line.Substring(3));
                }
                else if (line.StartsWith("# ", StringComparison.Ordinal))
                {
                    paragraph.FontSize = 22;
                    paragraph.FontWeight = FontWeights.SemiBold;
                    paragraph.LineHeight = 30;
                    paragraph.Margin = new Thickness(0, 0, 0, 10);
                    paragraph.SetResourceReference(TextElement.ForegroundProperty, "HeaderFontBrush");
                    AddInlines(paragraph, line.Substring(2));
                }
                else if (line.StartsWith("> ", StringComparison.Ordinal))
                {
                    paragraph.Padding = new Thickness(12, 8, 12, 8);
                    paragraph.Margin = new Thickness(0, 4, 0, 12);
                    paragraph.BorderThickness = new Thickness(3, 0, 0, 0);
                    paragraph.SetResourceReference(Block.BackgroundProperty, "AccentSubtleBrush");
                    paragraph.SetResourceReference(Block.BorderBrushProperty, "AccentBrush");
                    AddInlines(paragraph, line.Substring(2));
                }
                else
                {
                    AddInlines(paragraph, line);
                }
                document.Blocks.Add(paragraph);
            }
            return document;
        }

        private static void AddInlines(Paragraph paragraph, string text)
        {
            int at = 0;
            while (at < text.Length)
            {
                int code = text.IndexOf('`', at);
                int bold = text.IndexOf("**", at, StringComparison.Ordinal);
                int next = code >= 0 && (bold < 0 || code < bold) ? code : bold;
                string mark = next == code ? "`" : "**";
                int end = next < 0 ? -1 : text.IndexOf(mark, next + mark.Length, StringComparison.Ordinal);
                if (end < 0)
                {
                    paragraph.Inlines.Add(new Run(text.Substring(at)));
                    return;
                }

                if (next > at)
                {
                    paragraph.Inlines.Add(new Run(text.Substring(at, next - at)));
                }
                Run run = new Run(text.Substring(next + mark.Length, end - next - mark.Length));
                if (mark == "`")
                {
                    run.FontFamily = new FontFamily("Consolas");
                    run.SetResourceReference(TextElement.ForegroundProperty, "HeaderFontBrush");
                }
                else
                {
                    run.FontWeight = FontWeights.SemiBold;
                }
                paragraph.Inlines.Add(run);
                at = end + mark.Length;
            }
        }
    }
}
