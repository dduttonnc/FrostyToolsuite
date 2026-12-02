using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Frosty.Controls
{
    // [DAI fix] Icons option: Original is the Windows icon font, Lucide swaps in ThirdParty\FrostyLucide.ttf (license in ThirdParty\Lucide-LICENSE.txt)
    public static class FrostyIconSet
    {
        public const string Original = "Original";
        public const string Lucide = "Lucide";
        public const string Default = Original;
        public static readonly string[] Names = { Original, Lucide };

        private const string FontFile = "FrostyLucide.ttf";
        private const string FontResourceKey = "IconFontFamily";
        private const string RenderingResourceKey = "IconTextRenderingMode";
        private const double StrokeWidth = 2.2;

        private class Picture
        {
            public string Data;
            public string BrushKey;
            public Picture(string data, string brushKey) { Data = data; BrushKey = brushKey; }
        }

        private const string TriangleAlert = "M21.73,18 L13.73,4 A2 2 0 0 0 10.25,4 L2.25,18 A2 2 0 0 0 4,21 H20 A2 2 0 0 0 21.73,18 M12,9 V13 M12,17 H12.01";
        private const string CircleX = "M22,12 A10 10 0 1 1 2,12 A10 10 0 1 1 22,12 Z M15,9 L9,15 M9,9 L15,15";
        private const string Plus = "M5,12 H19 M12,5 V19";
        private const string FileArchive = "M13.659,22 H18 A2 2 0 0 0 20,20 V8 A2.4 2.4 0 0 0 19.294,6.294 L15.706,2.706 A2.4 2.4 0 0 0 14,2 H6 A2 2 0 0 0 4,4 V15.5 M14,2 V7 A1 1 0 0 0 15,8 H20 M8,12 V11 M8,18 V16 M8,7 V6 M10,20 A2 2 0 1 1 6,20 A2 2 0 1 1 10,20 Z";
        private const string File = "M6,22 A2 2 0 0 1 4,20 V4 A2 2 0 0 1 6,2 H14 A2.4 2.4 0 0 1 15.704,2.706 L19.292,6.294 A2.4 2.4 0 0 1 20,8 V20 A2 2 0 0 1 18,22 Z M14,2 V7 A1 1 0 0 0 15,8 H20";
        private const string Check = "M20,6 L9,17 L4,12";
        private const string Cross = "M18,6 L6,18 M6,6 L18,18";
        private const string ShieldAlert = "M20,13 C20,18 16.5,20.5 12.34,21.95 A1 1 0 0 1 11.67,21.94 C7.5,20.5 4,18 4,13 V6 A1 1 0 0 1 5,5 C7,5 9.5,3.8 11.24,2.28 A1.17 1.17 0 0 1 12.76,2.28 C14.51,3.81 17,5 19,5 A1 1 0 0 1 20,6 Z M12,8 V12 M12,16 H12.01";

        // the small pictures that aren't font glyphs, by file name
        private static readonly Dictionary<string, Picture> pictures = new Dictionary<string, Picture>(StringComparer.OrdinalIgnoreCase)
        {
            { "ModImportWarning.png", new Picture(TriangleAlert, "WarningBrush") },
            { "ModImportWarningApplied.png", new Picture(TriangleAlert, "ErrorBrush") },
            { "ModImportError.png", new Picture(CircleX, "ErrorBrush") },
            { "SecondaryActionAdd.png", new Picture(Plus, "IconBrush") },
            { "ArchiveFileType.png", new Picture(FileArchive, "IconBrush") },
            { "BlankFileType.png", new Picture(File, "IconBrush") },
            { "Tick.png", new Picture(Check, "SuccessBrush") },
            { "Cross.png", new Picture(Cross, "ErrorBrush") },
            { "Warning.png", new Picture(ShieldAlert, "WarningBrush") },
        };

        // resource keys for pictures used as brushes, which FrostyIconTint can't reach
        private static readonly string[][] pictureResources =
        {
            new[] { "ArchiveFileTypeIcon", "ArchiveFileType.png" },
            new[] { "BlankFileTypeIcon", "BlankFileType.png" },
        };

        private static readonly Dictionary<string, ImageSource> drawn = new Dictionary<string, ImageSource>();

        public static string Current { get; private set; } = Original;

        public static bool IsAvailable => System.IO.File.Exists(FontPath);

        private static string FontPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ThirdParty", FontFile);

        public static void Apply(string name)
        {
            Application app = Application.Current;
            if (app == null)
                return;

            if (name != Lucide || !IsAvailable)
                name = Original;
            if (name == Current)
                return;

            if (name == Lucide)
            {
                // unknown glyphs fall back to the Windows icon fonts
                Uri folder = new Uri(Path.GetDirectoryName(FontPath) + Path.DirectorySeparatorChar);
                app.Resources[FontResourceKey] = new FontFamily(folder, "./#Frosty Lucide, Segoe Fluent Icons, Segoe MDL2 Assets");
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
                if (Current == Lucide)
                {
                    foreach (KeyValuePair<string, Picture> picture in pictures)
                        drawn[picture.Key] = Draw(app, picture.Value);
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
            if (Current != Lucide || original == null)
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

        // drawn in the theme's colors, so it is redone when the theme changes
        private static ImageSource Draw(Application app, Picture picture)
        {
            Color color = (app.TryFindResource(picture.BrushKey) as SolidColorBrush)?.Color ?? Colors.White;
            Pen pen = new Pen(new SolidColorBrush(color), StrokeWidth)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };

            DrawingGroup group = new DrawingGroup();
            // keeps the 24 by 24 box, so every icon is the same size
            group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
            group.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse(picture.Data)));

            DrawingImage image = new DrawingImage(group);
            image.Freeze();
            return image;
        }
    }
}
