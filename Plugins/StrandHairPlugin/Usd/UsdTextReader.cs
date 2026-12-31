using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace StrandHairPlugin
{
    // .usda, as far as a file with curves needs it
    internal class UsdTextReader
    {
        private readonly string m_text;
        private int m_position;

        public UsdTextReader(byte[] data)
        {
            m_text = Encoding.UTF8.GetString(data).TrimStart('\uFEFF');
        }

        public UsdFile Read()
        {
            if (!m_text.StartsWith("#usda"))
                throw new InvalidDataException("it isn't a USD file");

            UsdFile file = new UsdFile();
            SkipSpace();
            if (Peek() == '(')
                ReadStageData(file);
            ReadBody(file.Root);
            return file;
        }

        private char Peek() => m_position < m_text.Length ? m_text[m_position] : '\0';

        private Exception Error(string what)
        {
            int line = 1;
            for (int i = 0; i < m_position && i < m_text.Length; i++)
            {
                if (m_text[i] == '\n')
                    line++;
            }
            return new InvalidDataException("line " + line + ": " + what);
        }

        private void SkipSpace()
        {
            while (m_position < m_text.Length)
            {
                char c = m_text[m_position];
                if (c == '#')
                {
                    while (m_position < m_text.Length && m_text[m_position] != '\n')
                        m_position++;
                }
                else if (char.IsWhiteSpace(c) || c == ';' || c == ',')
                    m_position++;
                else
                    return;
            }
        }

        private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == ':' || c == '.' || c == '-' || c == '+' || c == '|';

        private string ReadWord()
        {
            int start = m_position;
            while (m_position < m_text.Length && IsWordChar(m_text[m_position]))
                m_position++;
            // an array type like float3[]
            if (m_position > start && m_position + 1 < m_text.Length && m_text[m_position] == '[' && m_text[m_position + 1] == ']')
                m_position += 2;
            if (m_position == start)
                throw Error("something unexpected (" + Peek() + ")");
            return m_text.Substring(start, m_position - start);
        }

        private string ReadString()
        {
            char quote = Peek();
            string end = string.CompareOrdinal(m_text, m_position, new string(quote, 3), 0, 3) == 0 ? new string(quote, 3) : quote.ToString();
            m_position += end.Length;
            int start = m_position;
            while (m_position < m_text.Length && string.CompareOrdinal(m_text, m_position, end, 0, end.Length) != 0)
                m_position += m_text[m_position] == '\\' ? 2 : 1;
            if (m_position >= m_text.Length)
                throw Error("a text has no end");
            string value = m_text.Substring(start, m_position - start);
            m_position += end.Length;
            return value;
        }

        // past a bracket and all that's in it
        private void SkipBlock()
        {
            int depth = 0;
            do
            {
                char c = Peek();
                if (c == '"' || c == '\'')
                {
                    ReadString();
                    continue;
                }
                if (c == '\0')
                    throw Error("a bracket isn't closed");
                if (c == '#')
                {
                    SkipSpace();
                    continue;
                }
                if (c == '(' || c == '[' || c == '{')
                    depth++;
                else if (c == ')' || c == ']' || c == '}')
                    depth--;
                m_position++;
            }
            while (depth > 0);
        }

        private void ReadStageData(UsdFile file)
        {
            m_position++;
            for (SkipSpace(); Peek() != ')'; SkipSpace())
            {
                if (Peek() == '"' || Peek() == '\'')
                {
                    ReadString();
                    continue;
                }
                string name = ReadPropertyName(out _);
                UsdValue value = ReadValue();
                if (name == "metersPerUnit" && value.Numbers.Length == 1)
                    file.MetersPerUnit = value.Numbers[0];
                else if (name == "upAxis" && value.Texts.Length == 1)
                    file.IsZUp = value.Texts[0] == "Z";
            }
            m_position++;
        }

        // the last word before the equals sign
        private string ReadPropertyName(out bool hasValue)
        {
            string name = "";
            hasValue = false;
            while (true)
            {
                while (Peek() == ' ' || Peek() == '\t')
                    m_position++;
                char c = Peek();
                if (c == '=')
                {
                    m_position++;
                    SkipSpace();
                    hasValue = true;
                    return name;
                }
                if (c == '\r' || c == '\n' || c == '(' || c == ';' || c == '\0' || c == '}' || c == ')')
                    return name;
                name = ReadWord();
            }
        }

        private void ReadBody(UsdPrim prim)
        {
            for (SkipSpace(); Peek() != '}' && Peek() != '\0'; SkipSpace())
            {
                int start = m_position;
                string word = ReadWord();
                if (word == "def" || word == "over" || word == "class")
                {
                    ReadPrim(prim, word == "class");
                    continue;
                }
                if (word == "variantSet")
                {
                    while (Peek() != '{')
                    {
                        if (Peek() == '\0')
                            throw Error("a variant set isn't complete");
                        m_position++;
                    }
                    SkipBlock();
                    continue;
                }

                m_position = start;
                string name = ReadPropertyName(out bool hasValue);
                if (hasValue)
                {
                    const string samples = ".timeSamples";
                    if (name.EndsWith(samples))
                        prim.Attributes[name.Substring(0, name.Length - samples.Length)] = ReadFirstSample();
                    else
                        prim.Attributes[name] = ReadValue();
                }
                SkipSpace();
                if (Peek() == '(')
                    SkipBlock();
            }
        }

        private void ReadPrim(UsdPrim parent, bool isHidden)
        {
            UsdPrim prim = new UsdPrim { Parent = parent, IsActive = !isHidden };
            SkipSpace();
            if (Peek() != '"')
            {
                prim.Type = ReadWord();
                SkipSpace();
            }
            prim.Name = ReadString();
            SkipSpace();
            if (Peek() == '(')
            {
                int start = m_position;
                SkipBlock();
                if (m_text.Substring(start, m_position - start).Contains("active = false"))
                    prim.IsActive = false;
                SkipSpace();
            }
            if (Peek() != '{')
                throw Error("\"" + prim.Name + "\" has no content");
            m_position++;
            ReadBody(prim);
            if (Peek() != '}')
                throw Error("the file isn't complete");
            m_position++;
            parent.Children.Add(prim);
        }

        // an animated value: { time: value, ... }
        private UsdValue ReadFirstSample()
        {
            if (Peek() != '{')
                throw Error("an animated value isn't complete");
            int start = m_position;
            m_position++;
            UsdValue value = new UsdValue();
            SkipSpace();
            if (Peek() != '}')
            {
                while (Peek() != ':')
                {
                    if (Peek() == '\0')
                        throw Error("an animated value isn't complete");
                    m_position++;
                }
                m_position++;
                SkipSpace();
                value = ReadValue();
            }
            m_position = start;
            SkipBlock();
            return value;
        }

        private UsdValue ReadValue()
        {
            List<double> numbers = new List<double>();
            List<string> texts = new List<string>();
            char first = Peek();
            if (first == '{')
                SkipBlock();
            else if (first != '[' && first != '(')
                ReadSingle(numbers, texts);
            else
            {
                int depth = 0;
                do
                {
                    SkipSpace();
                    char c = Peek();
                    if (c == '[' || c == '(')
                    {
                        depth++;
                        m_position++;
                    }
                    else if (c == ']' || c == ')')
                    {
                        depth--;
                        m_position++;
                    }
                    else if (c == '\0')
                        throw Error("a list isn't complete");
                    else
                        ReadSingle(numbers, texts);
                }
                while (depth > 0);
            }
            return new UsdValue { Numbers = numbers.ToArray(), Texts = texts.ToArray() };
        }

        private void ReadSingle(List<double> numbers, List<string> texts)
        {
            char c = Peek();
            if (c == '"' || c == '\'')
            {
                texts.Add(ReadString());
                return;
            }
            if (c == '<' || c == '@')
            {
                int end = m_text.IndexOf(c == '<' ? '>' : '@', m_position + 1);
                if (end < 0)
                    throw Error("a link isn't complete");
                m_position = end + 1;
                return;
            }

            string word = ReadWord();
            if (double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                numbers.Add(number);
            else if (word == "nan" || word.EndsWith("inf"))
                numbers.Add(double.NaN);
            else
                texts.Add(word);
        }
    }
}
