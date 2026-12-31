using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Frosty.Core.Controls
{
    // short names in one font and size, put together from its letters. FormattedText is far slower and only does the names with letters the font lacks
    internal class DrawnText
    {
        private const char Dots = '\u2026';
        private static readonly Dictionary<string, DrawnText> all = new Dictionary<string, DrawnText>();

        private readonly Typeface typeface;
        private readonly GlyphTypeface face;
        private readonly double size;
        private readonly Dictionary<char, KeyValuePair<ushort, double>> letters = new Dictionary<char, KeyValuePair<ushort, double>>();

        public static DrawnText For(Typeface typeface, double size)
        {
            string key = typeface.FontFamily.Source + "|" + size;
            if (!all.TryGetValue(key, out DrawnText text))
                all[key] = text = new DrawnText(typeface, size);
            return text;
        }

        private DrawnText(Typeface typeface, double size)
        {
            this.typeface = typeface;
            this.size = size;
            typeface.TryGetGlyphTypeface(out face);
        }

        // from the top of a line with this height, like a TextBlock with a fixed LineHeight
        public double Baseline(double lineHeight) => lineHeight * typeface.FontFamily.Baseline / typeface.FontFamily.LineSpacing;
        public double Middle(double height) => (height - size * typeface.FontFamily.LineSpacing) / 2 + size * typeface.FontFamily.Baseline;
        public double Below => size * (typeface.FontFamily.LineSpacing - typeface.FontFamily.Baseline);

        // the glyph and its width, no width when the font doesn't have it
        private KeyValuePair<ushort, double> Letter(char letter)
        {
            if (!letters.TryGetValue(letter, out KeyValuePair<ushort, double> found))
                letters[letter] = found = face != null && face.CharacterToGlyphMap.TryGetValue(letter, out ushort glyph) ? new KeyValuePair<ushort, double>(glyph, face.AdvanceWidths[glyph] * size) : new KeyValuePair<ushort, double>(0, -1);
            return found;
        }

        private double Width(char letter)
        {
            double width = Letter(letter).Value;
            return width < 0 ? size * 0.6 : width;
        }

        // how many letters go in a line, up to a space where there is one
        public int Fit(string text, int from, double width)
        {
            int space = -1;
            for (int i = from; i < text.Length; i++)
            {
                width -= Width(text[i]);
                if (width < 0)
                    return Math.Max(1, (text[i] == ' ' ? i : space > 0 ? space : i) - from);
                if (text[i] == ' ')
                    space = i + 1;
            }
            return text.Length - from;
        }

        public void Draw(DrawingContext context, string text, int from, int length, bool isLast, Point place, Brush brush, double width, double dpi)
        {
            while (length > 0 && text[from] == ' ')
            {
                from++;
                length--;
            }
            if (isLast && Fit(text, from, width) < length)
            {
                double room = width - Width(Dots);
                int count = 0;
                while (count < length && (room -= Width(text[from + count])) >= 0)
                    count++;
                text = text.Substring(from, count) + Dots;
                from = 0;
                length = text.Length;
            }
            if (length == 0)
                return;

            place.Y = Math.Round(place.Y * dpi) / dpi;
            ushort[] glyphs = new ushort[length];
            double[] widths = new double[length];
            for (int i = 0; i < length; i++)
            {
                KeyValuePair<ushort, double> letter = Letter(text[from + i]);
                if (letter.Value < 0)
                {
                    FormattedText usual = new FormattedText(text.Substring(from, length), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, brush, dpi) { MaxTextWidth = width, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
                    context.DrawText(usual, new Point(place.X, place.Y - usual.Baseline));
                    return;
                }
                glyphs[i] = letter.Key;
                widths[i] = letter.Value;
            }
            context.DrawGlyphRun(brush, new GlyphRun(face, 0, false, size, (float)dpi, glyphs, place, widths, null, null, null, null, null, null));
        }
    }
}
