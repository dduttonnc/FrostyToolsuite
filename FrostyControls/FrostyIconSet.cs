using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Frosty.Controls
{
    // [Fork] Icons option: each set is a font in ThirdParty (Frosty<set>.ttf, license in <set>-LICENSE.txt), Original is the Windows icon font
    public static class FrostyIconSet
    {
        public const string Original = "Original";
        public const string Lucide = "Lucide";
        public const string Default = Lucide;
        public static readonly string[] Names = { Lucide, "Tabler", "Phosphor", "Material", "Ionicons", Original };

        private const string FontResourceKey = "IconFontFamily";
        private const string RenderingResourceKey = "IconTextRenderingMode";

        private class Picture
        {
            public int Glyph;
            public string BrushKey;
            public Picture(int glyph, string brushKey) { Glyph = glyph; BrushKey = brushKey; }
        }

        // the small pictures that aren't font glyphs, by file name, with the glyph that replaces each
        private static readonly Dictionary<string, Picture> pictures = new Dictionary<string, Picture>(StringComparer.OrdinalIgnoreCase)
        {
            { "ModImportWarning.png", new Picture(0xE7BA, "WarningBrush") },
            { "ModImportWarningApplied.png", new Picture(0xE7BA, "ErrorBrush") },
            { "ModImportError.png", new Picture(0xF102, "ErrorBrush") },
            { "SecondaryActionAdd.png", new Picture(0xE710, "IconBrush") },
            { "ArchiveFileType.png", new Picture(0xF103, "IconBrush") },
            { "BlankFileType.png", new Picture(0xF104, "IconBrush") },
            { "Tick.png", new Picture(0xE73E, "SuccessBrush") },
            { "Cross.png", new Picture(0xE711, "ErrorBrush") },
            { "Warning.png", new Picture(0xF105, "WarningBrush") },
        };

        // resource keys for pictures used as brushes, which FrostyIconTint can't reach
        private static readonly string[][] pictureResources =
        {
            new[] { "ArchiveFileTypeIcon", "ArchiveFileType.png" },
            new[] { "BlankFileTypeIcon", "BlankFileType.png" },
        };

        private static readonly Dictionary<string, ImageSource> drawn = new Dictionary<string, ImageSource>();

        public static string Current { get; private set; } = Original;

        private static string FontPath(string name)
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ThirdParty", "Frosty" + name + ".ttf");
        }

        public static void Apply(string name)
        {
            Application app = Application.Current;
            if (app == null)
                return;

            // an unknown set or a missing font file leaves the original icons
            if (Array.IndexOf(Names, name) < 0 || (name != Original && !File.Exists(FontPath(name))))
                name = Original;
            if (name == Current)
                return;

            if (name != Original)
            {
                // unknown glyphs fall back to the Windows icon fonts
                Uri folder = new Uri(Path.GetDirectoryName(FontPath(name)) + Path.DirectorySeparatorChar);
                app.Resources[FontResourceKey] = new FontFamily(folder, "./#Frosty " + name + ", Segoe Fluent Icons, Segoe MDL2 Assets");
                app.Resources[RenderingResourceKey] = TextRenderingMode.Auto;
            }
            else
            {
                app.Resources.Remove(FontResourceKey);
                app.Resources.Remove(RenderingResourceKey);
            }

            Current = name;
            Refresh();
        }

        // called when the icon set or the theme changes
        internal static void Refresh()
        {
            Application app = Application.Current;
            if (app == null)
                return;

            lock (drawn)
            {
                drawn.Clear();
                GlyphTypeface font = (Current != Original && !FrostyThemeManager.HasLook) ? LoadFont(FontPath(Current)) : null;
                if (font != null)
                {
                    foreach (KeyValuePair<string, Picture> picture in pictures)
                    {
                        ImageSource image = Draw(app, font, picture.Value);
                        if (image != null)
                            drawn[picture.Key] = image;
                    }
                }
            }

            foreach (string[] resource in pictureResources)
            {
                ImageSource image = Find(resource[1]);
                if (image != null)
                    app.Resources[resource[0]] = image;
                else
                    app.Resources.Remove(resource[0]);
            }

            FrostyIconTint.Refresh();
        }

        // null when the picture has no icon in the current set
        internal static ImageSource Replace(ImageSource original)
        {
            if (Current == Original || original == null)
                return null;

            string name = FileNameOf(original);
            return (name != null) ? Find(name) : null;
        }

        private static string FileNameOf(ImageSource source)
        {
            try
            {
                // a picture loaded from a file or a resource knows its address
                string uri = (source as BitmapImage)?.UriSource?.ToString() ?? (source as BitmapFrame)?.Decoder?.ToString() ?? source.ToString();
                if (string.IsNullOrEmpty(uri) || !uri.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    return null;

                int slash = uri.LastIndexOfAny(new[] { '/', '\\' });
                return uri.Substring(slash + 1);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static ImageSource Find(string fileName)
        {
            lock (drawn)
                return drawn.TryGetValue(fileName, out ImageSource image) ? image : null;
        }

        private static GlyphTypeface LoadFont(string path)
        {
            try
            {
                return new GlyphTypeface(new Uri(path));
            }
            catch (Exception)
            {
                return null;
            }
        }

        // drawn in the theme's colors, so it is redone when the theme changes. null keeps the original picture
        private static ImageSource Draw(Application app, GlyphTypeface font, Picture picture)
        {
            try
            {
                if (!font.CharacterToGlyphMap.TryGetValue(picture.Glyph, out ushort index))
                    return null;

                // the outline sits on the baseline, which is the bottom of the 24 by 24 box
                Geometry outline = font.GetGlyphOutline(index, 24, 24).Clone();
                outline.Transform = new TranslateTransform(0, 24);

                Color color = (app.TryFindResource(picture.BrushKey) as SolidColorBrush)?.Color ?? Colors.White;
                DrawingGroup group = new DrawingGroup();
                // keeps the 24 by 24 box, so every icon is the same size
                group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
                group.Children.Add(new GeometryDrawing(new SolidColorBrush(color), null, outline));

                DrawingImage image = new DrawingImage(group);
                image.Freeze();
                return image;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
