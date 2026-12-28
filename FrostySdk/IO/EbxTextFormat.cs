using System;
using System.Globalization;
using System.Text;

namespace FrostySdk.IO
{
    // [Fork] number and text rules shared by the ebx XML/YAML writers and the XML reader
    public static class EbxTextFormat
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public static string FormatFloat(float value)
        {
            if (BitConverter.ToInt32(BitConverter.GetBytes(value), 0) == unchecked((int)0x80000000))
                return "-0";

            string text = value.ToString(Invariant);
            if (float.IsNaN(value) || float.Parse(text, NumberStyles.Float, Invariant) != value)
                text = value.ToString("G9", Invariant);
            return text;
        }

        public static string FormatDouble(double value)
        {
            if (BitConverter.DoubleToInt64Bits(value) == long.MinValue)
                return "-0";

            string text = value.ToString(Invariant);
            if (double.IsNaN(value) || double.Parse(text, NumberStyles.Float, Invariant) != value)
                text = value.ToString("G17", Invariant);
            return text;
        }

        public static string FormatValue(object value)
        {
            switch (value)
            {
                case float f: return FormatFloat(f);
                case double d: return FormatDouble(d);
                case IFormattable formattable: return formattable.ToString(null, Invariant);
                default: return value.ToString();
            }
        }

        public static bool TryParseFloat(string text, out float value)
        {
            bool ok = TryParseDouble(text, out double d, out bool negativeZero);
            value = negativeZero ? BitConverter.ToSingle(BitConverter.GetBytes(unchecked((int)0x80000000)), 0) : (float)d;
            if (ok && !negativeZero && !double.IsInfinity(d) && !double.IsNaN(d))
            {
                // parse as float directly so values written with 9 digits come back bit for bit
                ok = float.TryParse(Normalize(text), NumberStyles.Float, Invariant, out value);
            }
            return ok;
        }

        public static bool TryParseDouble(string text, out double value)
        {
            bool ok = TryParseDouble(text, out value, out bool negativeZero);
            if (negativeZero)
                value = BitConverter.Int64BitsToDouble(long.MinValue);
            return ok;
        }

        private static bool TryParseDouble(string text, out double value, out bool negativeZero)
        {
            negativeZero = false;
            string s = Normalize(text);

            switch (s)
            {
                case "NaN": value = double.NaN; return true;
                case "Infinity": case "+Infinity": value = double.PositiveInfinity; return true;
                case "-Infinity": value = double.NegativeInfinity; return true;
            }

            if (!double.TryParse(s, NumberStyles.Float, Invariant, out value))
                return false;

            negativeZero = value == 0 && s.StartsWith("-");
            return true;
        }

        // exports made on PCs set to another number format: decimal comma, U+2212 minus, ∞
        private static string Normalize(string text)
        {
            string s = text.Trim().Replace('\u2212', '-');
            if (s.IndexOf(',') >= 0 && s.IndexOf('.') < 0)
                s = s.Replace(',', '.');
            if (s == "\u221E" || s == "+\u221E") return "Infinity";
            if (s == "-\u221E") return "-Infinity";
            return s;
        }

        public static string EscapeXmlText(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text ?? "";

            StringBuilder sb = null;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                string replacement = null;
                switch (c)
                {
                    case '&': replacement = "&amp;"; break;
                    case '<': replacement = "&lt;"; break;
                    case '>': replacement = "&gt;"; break;
                    case '\t':
                    case '\n':
                        break;
                    default:
                        // \r would be turned into \n by any XML reader, other control characters aren't allowed as text
                        if (c < 0x20 || c == 0xFFFE || c == 0xFFFF)
                            replacement = "&#x" + ((int)c).ToString("X") + ";";
                        break;
                }

                if (replacement != null)
                {
                    if (sb == null)
                        sb = new StringBuilder(text, 0, i, text.Length + 16);
                    sb.Append(replacement);
                }
                else
                {
                    sb?.Append(c);
                }
            }
            return sb?.ToString() ?? text;
        }
    }
}
