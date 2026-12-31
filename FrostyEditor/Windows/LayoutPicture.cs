using Frosty.Controls;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace FrostyEditor.Windows
{
    // [Fork] a small drawing of a layout for the first start setup, in the colors that layout has
    public class LayoutPicture : FrameworkElement
    {
        private const double Wide = 480, High = 270;

        public static readonly DependencyProperty KindProperty = DependencyProperty.Register("Kind", typeof(string), typeof(LayoutPicture), new FrameworkPropertyMetadata("Original", FrameworkPropertyMetadataOptions.AffectsRender));
        public string Kind
        {
            get => (string)GetValue(KindProperty);
            set => SetValue(KindProperty, value);
        }

        private DrawingContext context;
        private ResourceDictionary colors;

        public LayoutPicture()
        {
            Loaded += (s, e) => FrostyThemeManager.ThemeChanged += Theme_Changed;
            Unloaded += (s, e) => FrostyThemeManager.ThemeChanged -= Theme_Changed;
        }

        private void Theme_Changed(object sender, EventArgs e) => InvalidateVisual();

        private Brush Color(string key) => (Brush)colors[key];

        private void Box(double x, double y, double width, double height, string color, double round = 0) => context.DrawRoundedRectangle(Color(color), null, new Rect(x, y, width, height), round, round);

        // text as short lines, each as long as the row makes it
        private void Lines(double x, double y, double width, int count, double step, string color, double inset = 0)
        {
            for (int i = 0; i < count; i++)
                Box(x + (i * 7 % 3) * inset, y + i * step, width * (0.55 + 0.45 * ((i * 5 + 3) % 7) / 6), 2.6, color, 1.3);
        }

        private void Icon(string kind, double x, double y, double size, string color, double line)
        {
            context.PushTransform(new MatrixTransform(size / 24, 0, 0, size / 24, x, y));
            context.DrawGeometry(null, new Pen(Color(color), line * 24 / size), FrostyLineIcon.GetShape(kind));
            context.Pop();
        }

        // the 3D view: the ground, its lines and somebody on it
        private void View(double x, double y, double width, double height, double size)
        {
            context.PushClip(new RectangleGeometry(new Rect(x, y, width, height)));
            Box(x, y, width, height, "ControlHighlight");
            double ground = y + height * 0.52, middle = x + width / 2;
            Box(x, ground, width, height, "ControlBorderBrush");
            Pen pen = new Pen(Color("ControlBorderHoverBrush"), 0.7);
            for (int i = -6; i <= 6; i++)
                context.DrawLine(pen, new Point(middle + i * width * 0.075, ground), new Point(middle + i * width * 0.26, y + height));
            for (int i = 1; i < 5; i++)
                context.DrawLine(pen, new Point(x, ground + height * 0.03 * i * i), new Point(x + width, ground + height * 0.03 * i * i));
            Icon("person-standing", middle - size / 2, y + (height - size) / 2 + 4, size, "HeaderFontBrush", 5);
            context.Pop();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            double scale = Math.Min(ActualWidth / Wide, ActualHeight / High);
            if (scale <= 0)
                return;
            bool isUnreal = Kind == "Unreal";
            colors = GetColors(isUnreal ? SetupWindow.ThemeOf(true) : SetupWindow.ThemeOf(false));
            context = drawing;
            context.PushTransform(new MatrixTransform(scale, 0, 0, scale, (ActualWidth - Wide * scale) / 2, (ActualHeight - High * scale) / 2));
            context.PushClip(new RectangleGeometry(new Rect(0, 0, Wide, High), 4, 4));
            Box(0, 0, Wide, High, "WindowBackground");
            if (isUnreal)
                DrawUnreal();
            else
                DrawOriginal();
            context.Pop();
            context.Pop();
            context = null;
        }

        private void DrawOriginal()
        {
            Box(6, 4, 5, 5, "AccentBrush", 1);
            Lines(15, 5, 120, 1, 1, "SecondaryFontBrush");
            for (int i = 0; i < 6; i++)
                Box(6 + i * 20, 15, 12, 2.6, "SecondaryFontBrush", 1.3);
            Box(0, 22, Wide, 11, "ControlBackground");
            for (int i = 0; i < 6; i++)
                Box(6 + i * 11, 25, 6, 6, "IconBrush", 1);
            Box(82, 25, 26, 6, "SecondaryFontBrush", 1);

            // the folders above the list
            Box(3, 37, 100, 160, "ListBackground");
            Box(3, 37, 42, 9, "ControlBackground");
            Box(7, 40, 28, 2.6, "HeaderFontBrush", 1.3);
            Box(7, 50, 92, 7, "ControlBackground", 1);
            for (int i = 0; i < 13; i++)
                Box(8 + (i > 3 && i < 9 ? 7 : 0), 63 + i * 10, 5, 4, "WarningBrush", 1);
            for (int i = 0; i < 13; i++)
                Box(16 + (i > 3 && i < 9 ? 7 : 0), 64 + i * 10, 24 + i * 7 % 5 * 8, 2.6, "SecondaryFontBrush", 1.3);
            Box(3, 200, 100, 67, "ListBackground");
            Box(3, 200, 100, 8, "ControlBackground");
            Box(3, 219, 100, 8, "AccentSubtleBrush");
            Lines(8, 213, 62, 6, 9.4, "SecondaryFontBrush");

            Box(106, 37, 66, 9, "ControlBackground");
            Box(111, 40, 46, 2.6, "HeaderFontBrush", 1.3);
            Box(106, 46, 230, 9, "ControlBackground");
            for (int i = 0; i < 4; i++)
                Box(111 + i * 30, 49, 20, 2.6, "SecondaryFontBrush", 1.3);
            View(106, 55, 230, 158, 118);

            Box(339, 37, 138, 176, "ListBackground");
            for (int i = 0; i < 4; i++)
                Box(339 + i * 34, 37, 32, 9, i == 0 ? "ControlBackground" : "ListBackground");
            Box(344, 40, 22, 2.6, "HeaderFontBrush", 1.3);
            Rows(339, 50, 138, 16, 10);

            Box(106, 216, 371, 51, "ListBackground");
            Box(106, 216, 26, 8, "ControlBackground");
            Lines(111, 230, 190, 4, 8.5, "SecondaryFontBrush");
        }

        private void DrawUnreal()
        {
            Box(6, 5, 13, 13, "Accent2Brush", 6.5);
            for (int i = 0; i < 6; i++)
                Box(26 + i * 20, 5, 12, 2.6, "SecondaryFontBrush", 1.3);
            for (int i = 0; i < 3; i++)
            {
                if (i == 1)
                    Box(26 + i * 62, 13, 58, 11, "SurfaceBrush", 2);
                Box(32 + i * 62, 17, 38, 2.6, i == 1 ? "HeaderFontBrush" : "SecondaryFontBrush", 1.3);
            }
            Box(0, 24, Wide, 14, "SurfaceBrush");
            for (int i = 0; i < 4; i++)
                Box(7 + i * 11, 28, 6, 6, "IconBrush", 1.5);
            for (int i = 0; i < 4; i++)
                Box(56 + i * 30, 28, 24, 6, "SurfaceAltBrush", 2);
            Box(182, 27, 30, 8, "SuccessBrush", 2);
            Box(217, 28, 34, 6, "SurfaceAltBrush", 2);

            // parts and variations
            Tabs(0, 41, 66, 88, 1);
            for (int i = 0; i < 8; i++)
            {
                Box(4, 55 + i * 9, 4, 4, "SuccessBrush", 1);
                Box(12, 56 + i * 9, 20 + i * 5 % 4 * 7, 2.6, "SecondaryFontBrush", 1.3);
            }
            Tabs(0, 132, 66, 44, 1);
            for (int i = 0; i < 3; i++)
                Box(4 + i * 20, 146, 17, 24, i == 0 ? "AccentBrush" : "SurfaceAltBrush", 2);

            View(69, 41, 298, 135, 104);
            for (int i = 0; i < 4; i++)
                Box(74 + i * 27, 46, 23, 7, "SurfaceBrush", 3.5);

            Tabs(370, 41, 110, 135, 2);
            Rows(370, 55, 110, 11, 10.5);

            // the folders, and the assets as tiles
            Tabs(0, 179, 367, 80, 1);
            for (int i = 0; i < 6; i++)
                Box(5 + (i > 1 ? 6 : 0), 195 + i * 10, 5, 4, "WarningBrush", 1);
            for (int i = 0; i < 6; i++)
                Box(13 + (i > 1 ? 6 : 0), 196 + i * 10, 20 + i * 7 % 5 * 6, 2.6, "SecondaryFontBrush", 1.3);
            string[] kinds = { "person-standing", "image", "box", "person-standing", "audio-lines", "image", "box", "palette", "person-standing" }, lines = { "SuccessBrush", "ErrorBrush", "Accent2Brush", "SuccessBrush", "AccentBrush", "ErrorBrush", "Accent2Brush", "WarningBrush", "SuccessBrush" };
            Box(72, 194, 90, 7, "InputBackgroundBrush", 3.5);
            for (int i = 0; i < 5; i++)
                Box(167 + i * 27, 194, 23, 7, "SurfaceAltBrush", 3.5);
            for (int i = 0; i < 9; i++)
            {
                Box(72 + i * 32.4, 205, 29, 50, "SurfaceAltBrush", 1);
                Icon(kinds[i], 79 + i * 32.4, 211, 15, "IconBrush", 1);
                Box(72 + i * 32.4, 233, 29, 1.6, lines[i]);
                Lines(75 + i * 32.4, 239, 23, 2, 6, "SecondaryFontBrush");
            }
            Tabs(370, 179, 110, 80, 3);
            Lines(376, 196, 80, 7, 8.7, "SecondaryFontBrush", 4);
            Box(6, 263, 40, 2.6, "SecondaryFontBrush", 1.3);
            Box(430, 263, 42, 2.6, "SecondaryFontBrush", 1.3);
        }

        private void Tabs(double x, double y, double width, double height, int count)
        {
            Box(x, y + 10, width, height - 10, "SurfaceBrush");
            for (int i = 0; i < count; i++)
            {
                if (i == 0)
                    Box(x, y, 32, 11, "SurfaceBrush", 2);
                Box(x + 6 + i * 33, y + 4, 20, 2.6, i == 0 ? "HeaderFontBrush" : "SecondaryFontBrush", 1.3);
            }
        }

        // names on the left, values on the right
        private void Rows(double x, double y, double width, int count, double step)
        {
            for (int i = 0; i < count; i++)
            {
                Box(x + 6, y + 3 + i * step, 20 + i * 5 % 4 * 5, 2.6, "SecondaryFontBrush", 1.3);
                Box(x + width * 0.47, y + 0.8 + i * step, width * 0.5, 7, "InputBackgroundBrush", 1);
                if (i * 5 % 3 != 0)
                    Box(x + width * 0.47 + 3, y + 3 + i * step, 9 + i * 7 % 5 * 5, 2.6, "FontColor", 1.3);
            }
        }

        private static readonly Dictionary<string, ResourceDictionary> known = new Dictionary<string, ResourceDictionary>();

        public static ResourceDictionary GetColors(string theme)
        {
            if (!known.TryGetValue(theme, out ResourceDictionary found))
                known[theme] = found = new ResourceDictionary { Source = new Uri("pack://application:,,,/FrostyControls;component/Themes/Colors/" + theme + ".xaml", UriKind.Absolute) };
            return found;
        }
    }
}
