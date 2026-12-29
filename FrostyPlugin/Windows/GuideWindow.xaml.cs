using FrostySdk;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Frosty.Core.Windows
{
    [Flags]
    public enum GuidePrograms
    {
        Editor = 1,
        ModManager = 2,
        Both = Editor | ModManager
    }

    // a help text that ships inside the program, under FrostyPlugin/Guides
    public class Guide
    {
        public string Title { get; private set; }
        public string File { get; private set; }

        // the games it is for, or none for every game
        public ProfileVersion[] Games { get; private set; } = new ProfileVersion[0];

        // about the program itself rather than a game, listed in its own section
        public bool AboutProgram { get; private set; }

        public GuidePrograms Programs { get; private set; } = GuidePrograms.Editor;

        // a guide someone else keeps online opens in the browser instead
        public string Url { get; private set; }

        public string Tip { get; private set; }

        // an extra test of the loaded game, for what a list of games can't say
        public Func<bool> When { get; private set; }

        private const string OnlineTip = "Opens in your browser. Written for J-Lyt's Frosty. The steps work the same in this Frosty, so you don't need to download another one.";

        public static readonly Guide VeilguardSwapLibrary = new Guide { Title = "Making a Custom Swap Library", File = "VeilguardSwapLibrary.txt", Games = new[] { ProfileVersion.DragonAgeTheVeilguard }, Programs = GuidePrograms.Both };

        public static readonly Guide[] All =
        {
            new Guide { Title = "Editing Cloth Meshes", File = "VeilguardCloth.txt", Games = new[] { ProfileVersion.DragonAgeTheVeilguard } },
            new Guide { Title = "Fixing Blurry Outfits", File = "VeilguardBlur.txt", Games = new[] { ProfileVersion.DragonAgeTheVeilguard }, Programs = GuidePrograms.Both },
            VeilguardSwapLibrary,
            new Guide { Title = "Library Mods and Bundles, by Maze (online)", Url = "https://www.nexusmods.com/dragonagetheveilguard/mods/2473", Tip = OnlineTip, Games = new[] { ProfileVersion.DragonAgeTheVeilguard }, Programs = GuidePrograms.Both },
            new Guide { Title = "Beginner's Guide to the Editor, by Gabett (online)", Url = "https://docs.google.com/document/d/1_S15sW7wtlIreNaxkDAQ6O-vTgj27dDHb4W-vMl17XE/edit?tab=t.0", Tip = OnlineTip, Games = new[] { ProfileVersion.DragonAgeTheVeilguard } },
            new Guide { Title = "Replacing Sounds and Voice Lines", File = "ReplacingSounds.txt", When = HasImportableSounds }
        };

        // the sound import takes SoundWaveAsset sounds and Veilguard's; the other games newer than 1.0.6.3's list wait until their audio is looked at
        private static bool HasImportableSounds()
        {
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
            {
                return true;
            }

            if (ProfilesLibrary.DataVersion >= (int)ProfileVersion.Fifa21 || App.AssetManager == null)
            {
                return false;
            }

            Type type = TypeLibrary.GetType("SoundWaveAsset");
            return type != null && type.GetProperty("RuntimeVariations") != null && App.AssetManager.EnumerateEbx("SoundWaveAsset").Any();
        }

        public static IEnumerable<Guide> ForLoadedGame()
        {
            GuidePrograms program = App.IsEditor ? GuidePrograms.Editor : GuidePrograms.ModManager;
            return All.Where(g => (g.Programs & program) != 0 && (g.Games.Length == 0 || ProfilesLibrary.IsLoaded(g.Games)) && (g.When == null || g.When()));
        }
    }

    public partial class GuideWindow
    {
        private static readonly Dictionary<Guide, GuideWindow> s_open = new Dictionary<Guide, GuideWindow>();

        private GuideWindow(Guide guide)
        {
            InitializeComponent();

            Window mainWin = App.WorkWindow;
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

        // Help > Guides: the loaded game's guides, then guides for any game, then the program's own, each under a grey label; false when there are none
        public static bool FillMenu(MenuItem menu, double itemHeight = double.NaN)
        {
            List<Guide> guides = Guide.ForLoadedGame().ToList();
            string game = (ProfilesLibrary.DisplayName ?? "").Replace("\u2122", "").Replace("\u00AE", "").Trim();
            var sections = new[]
            {
                new { Label = game, Guides = guides.Where(g => !g.AboutProgram && g.Games.Length > 0).ToList() },
                new { Label = "All Games", Guides = guides.Where(g => !g.AboutProgram && g.Games.Length == 0).ToList() },
                new { Label = App.IsEditor ? "Editor" : "Mod Manager", Guides = guides.Where(g => g.AboutProgram).ToList() }
            };

            menu.Items.Clear();
            foreach (var section in sections)
            {
                if (section.Guides.Count == 0)
                {
                    continue;
                }

                if (menu.Items.Count > 0)
                {
                    menu.Items.Add(new Separator());
                }
                menu.Items.Add(SectionLabel(section.Label, itemHeight));
                foreach (Guide guide in section.Guides)
                {
                    Guide shown = guide;
                    MenuItem item = new MenuItem { Header = guide.Title, ToolTip = guide.Tip, Height = itemHeight };
                    item.Click += (s, e) => Show(shown);
                    menu.Items.Add(item);
                }
            }
            return guides.Count > 0;
        }

        internal static MenuItem SectionLabel(string text, double height)
        {
            TextBlock header = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold };
            header.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryFontBrush");
            return new MenuItem { Header = header, Height = height, IsHitTestVisible = false, Focusable = false };
        }

        // the window stays open next to the work, one per guide
        public static void Show(Guide guide)
        {
            if (guide.Url != null)
            {
                OpenUrl(guide.Url);
                return;
            }

            GuideWindow window;
            if (s_open.TryGetValue(guide, out window))
            {
                window.Owner = App.WorkWindow;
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

        // "# " title, "## " heading, "- " bullet, "1. " step, "> " note, "![tip](file.png)" picture, a blank line between blocks. `code`, **bold** and [text](https://...) inside a line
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

                if (line.StartsWith("![", StringComparison.Ordinal) && line.EndsWith(")", StringComparison.Ordinal) && line.Contains("]("))
                {
                    int split = line.IndexOf("](", StringComparison.Ordinal);
                    document.Blocks.Add(BuildPicture(line.Substring(2, split - 2), line.Substring(split + 2, line.Length - split - 3)));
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

        // shown at its own size, or smaller to fit the window; a click opens it full size
        private static Block BuildPicture(string tip, string file)
        {
            BitmapImage bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri("pack://application:,,,/FrostyCore;component/Guides/" + file);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();

            Image image = new Image
            {
                Source = bitmap,
                Stretch = Stretch.Uniform,
                MaxWidth = bitmap.PixelWidth,
                MaxHeight = bitmap.PixelHeight,
                HorizontalAlignment = HorizontalAlignment.Left,
                Cursor = Cursors.Hand,
                ToolTip = tip.Length > 0 ? tip + "\nClick to see it full size." : "Click to see it full size."
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            image.MouseLeftButtonUp += (s, e) => ShowFullSize(bitmap, tip);
            return new BlockUIContainer(image) { Margin = new Thickness(0, 4, 0, 12) };
        }

        private static void ShowFullSize(BitmapSource bitmap, string tip)
        {
            Window owner = Application.Current.Windows.OfType<GuideWindow>().FirstOrDefault(w => w.IsActive) ?? App.WorkWindow;
            Window window = new global::Frosty.Controls.FrostyDockableWindow
            {
                Title = tip.Length > 0 ? tip : "Picture",
                ResizeMode = ResizeMode.CanResizeWithGrip,
                Owner = owner,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = Math.Min(bitmap.PixelWidth + 40, SystemParameters.WorkArea.Width * 0.9),
                Height = Math.Min(bitmap.PixelHeight + 60, SystemParameters.WorkArea.Height * 0.9),
                Content = new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = new Image { Source = bitmap, Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }
                }
            };
            window.SetResourceReference(Control.BackgroundProperty, "WindowBackground");
            window.Show();
        }

        private static void AddInlines(Paragraph paragraph, string text)
        {
            int at = 0;
            while (at < text.Length)
            {
                int code = text.IndexOf('`', at);
                int bold = text.IndexOf("**", at, StringComparison.Ordinal);
                int linkMid, linkEnd;
                int link = FindLink(text, at, out linkMid, out linkEnd);

                int next = new[] { code, bold, link }.Where(i => i >= 0).DefaultIfEmpty(-1).Min();
                if (next >= 0 && next == link)
                {
                    if (next > at)
                    {
                        paragraph.Inlines.Add(new Run(text.Substring(at, next - at)));
                    }
                    AddLink(paragraph, text.Substring(link + 1, linkMid - link - 1), text.Substring(linkMid + 2, linkEnd - linkMid - 2));
                    at = linkEnd + 1;
                    continue;
                }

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

        // [text](url), skipping brackets that aren't a link like [0]
        private static int FindLink(string text, int from, out int mid, out int end)
        {
            for (int open = text.IndexOf('[', from); open >= 0; open = text.IndexOf('[', open + 1))
            {
                int close = text.IndexOf(']', open);
                if (close < 0)
                {
                    break;
                }
                end = close + 1 < text.Length && text[close + 1] == '(' ? text.IndexOf(')', close) : -1;
                if (end > 0)
                {
                    mid = close;
                    return open;
                }
            }
            mid = end = -1;
            return -1;
        }

        // only https links open, in the browser
        private static void AddLink(Paragraph paragraph, string text, string url)
        {
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                paragraph.Inlines.Add(new Run(text));
                return;
            }

            Hyperlink hyperlink = new Hyperlink(new Run(text)) { ToolTip = url, TextDecorations = null, FocusVisualStyle = null };
            hyperlink.SetResourceReference(TextElement.ForegroundProperty, "AccentBrush");
            hyperlink.Click += (s, e) => OpenUrl(url);
            paragraph.Inlines.Add(hyperlink);
        }

        internal static void OpenUrl(string url)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                App.Logger.Log("Couldn't open {0} ({1})", url, ex.Message);
            }
        }
    }
}
