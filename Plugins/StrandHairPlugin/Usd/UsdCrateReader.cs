using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace StrandHairPlugin
{
    // .usdc, the binary USD that most 3D programs save by default
    internal class UsdCrateReader
    {
        private const string Magic = "PXR-USDC";

        private enum ValueType
        {
            Bool = 1, UChar = 2, Int = 3, UInt = 4, Int64 = 5, UInt64 = 6, Half = 7, Float = 8, Double = 9, String = 10, Token = 11,
            Matrix4d = 15, Quatd = 16, Quatf = 17, Quath = 18, Vec3d = 23, Vec3f = 24, Vec3h = 25,
            TokenVector = 41, Specifier = 42, TimeSamples = 46
        }

        private const int AttributeSpec = 1;
        private const int PrimSpec = 6;
        private const int RootSpec = 7;

        private readonly byte[] m_data;
        private readonly int m_version;
        private string[] m_tokens;
        private int[] m_strings;

        public UsdCrateReader(byte[] data)
        {
            m_data = data;
            m_version = data[8] * 256 + data[9];
        }

        public static bool IsCrate(byte[] data) => data.Length > 88 && Encoding.ASCII.GetString(data, 0, Magic.Length) == Magic;

        private uint GetUInt(int offset) => BitConverter.ToUInt32(m_data, offset);

        private int GetSize(int offset)
        {
            long value = BitConverter.ToInt64(m_data, offset);
            if (value < 0 || value > int.MaxValue)
                throw new InvalidDataException("the file is damaged");
            return (int)value;
        }

        public UsdFile Read()
        {
            if (m_version < 4 || m_version >= 256)
                throw new InvalidDataException("this version of .usdc isn't supported, save it as .usda");

            Dictionary<string, int> sections = new Dictionary<string, int>();
            int toc = GetSize(16);
            for (int i = 0, count = GetSize(toc); i < count; i++)
            {
                int offset = toc + 8 + i * 32;
                sections[Encoding.ASCII.GetString(m_data, offset, 16).TrimEnd('\0')] = GetSize(offset + 16);
            }

            int position = sections["TOKENS"];
            byte[] tokens = Decompress(position + 24, GetSize(position + 16), GetSize(position + 8));
            m_tokens = Encoding.UTF8.GetString(tokens).Split('\0');

            position = sections["STRINGS"];
            m_strings = Enumerable.Range(0, GetSize(position)).Select(i => (int)GetUInt(position + 8 + i * 4)).ToArray();

            position = sections["FIELDS"];
            int fieldCount = GetSize(position);
            position += 8;
            int[] fieldNames = ReadPackedInts(ref position, fieldCount);
            byte[] fieldValues = Decompress(position + 8, GetSize(position), fieldCount * 8);

            position = sections["FIELDSETS"];
            int fieldSetCount = GetSize(position);
            position += 8;
            int[] fieldSets = ReadPackedInts(ref position, fieldSetCount);

            string[] paths = ReadPaths(sections["PATHS"]);

            position = sections["SPECS"];
            int specCount = GetSize(position);
            position += 8;
            int[] specPaths = ReadPackedInts(ref position, specCount);
            int[] specFields = ReadPackedInts(ref position, specCount);
            int[] specTypes = ReadPackedInts(ref position, specCount);

            UsdFile file = new UsdFile();
            Dictionary<string, UsdPrim> prims = new Dictionary<string, UsdPrim> { { "/", file.Root } };
            foreach (int attributes in new[] { 0, 1 })
            {
                foreach (int i in Enumerable.Range(0, specCount).OrderBy(i => paths[specPaths[i]].Length))
                {
                    string path = paths[specPaths[i]];
                    if (specTypes[i] != (attributes == 1 ? AttributeSpec : PrimSpec) && !(attributes == 0 && specTypes[i] == RootSpec))
                        continue;

                    Dictionary<string, ulong> fields = new Dictionary<string, ulong>();
                    for (int f = specFields[i]; f < fieldSets.Length && fieldSets[f] != -1; f++)
                        fields[m_tokens[fieldNames[fieldSets[f]]]] = BitConverter.ToUInt64(fieldValues, fieldSets[f] * 8);

                    if (specTypes[i] == RootSpec)
                        ReadStageData(file, fields);
                    else if (specTypes[i] == PrimSpec)
                        AddPrim(prims, path, fields);
                    else
                        AddAttribute(prims, path, fields);
                }
            }
            return file;
        }

        private void ReadStageData(UsdFile file, Dictionary<string, ulong> fields)
        {
            if (fields.TryGetValue("metersPerUnit", out ulong unit))
                file.MetersPerUnit = ReadValue(unit).Numbers[0];
            if (fields.TryGetValue("upAxis", out ulong axis))
                file.IsZUp = ReadValue(axis).Texts[0] == "Z";
        }

        private void AddPrim(Dictionary<string, UsdPrim> prims, string path, Dictionary<string, ulong> fields)
        {
            int slash = path.LastIndexOf('/');
            // nothing for a prim inside a variant
            if (!prims.TryGetValue(slash <= 0 ? "/" : path.Substring(0, slash), out UsdPrim parent))
                return;

            UsdPrim prim = new UsdPrim { Name = path.Substring(slash + 1), Parent = parent };
            if (fields.TryGetValue("typeName", out ulong type))
                prim.Type = ReadValue(type).Texts.FirstOrDefault() ?? "";
            if (fields.TryGetValue("active", out ulong active))
                prim.IsActive = ReadValue(active).Numbers[0] != 0;
            if (fields.TryGetValue("specifier", out ulong specifier) && ReadValue(specifier).Numbers[0] == 2)
                prim.IsActive = false;
            parent.Children.Add(prim);
            prims[path] = prim;
        }

        private void AddAttribute(Dictionary<string, UsdPrim> prims, string path, Dictionary<string, ulong> fields)
        {
            int dot = path.IndexOf('.');
            if (dot < 0 || !prims.TryGetValue(path.Substring(0, dot), out UsdPrim prim))
                return;

            UsdValue value = null;
            if (fields.TryGetValue("default", out ulong current))
                value = ReadValue(current);
            if (value == null && fields.TryGetValue("timeSamples", out ulong samples))
                value = ReadFirstSample(samples);
            if (value != null)
                prim.Attributes[path.Substring(dot + 1)] = value;
        }

        private string[] ReadPaths(int position)
        {
            string[] paths = new string[GetSize(position)];
            int count = GetSize(position + 8);
            position += 16;
            int[] indices = ReadPackedInts(ref position, count);
            int[] names = ReadPackedInts(ref position, count);
            int[] jumps = ReadPackedInts(ref position, count);

            Stack<KeyValuePair<int, string>> open = new Stack<KeyValuePair<int, string>>();
            open.Push(new KeyValuePair<int, string>(0, null));
            while (open.Count > 0 && count > 0)
            {
                int current = open.Peek().Key;
                string parent = open.Pop().Value;
                while (true)
                {
                    string path = parent == null ? "/" : names[current] < 0
                        ? parent + "." + m_tokens[-names[current]]
                        : (parent == "/" ? "/" : parent + "/") + m_tokens[names[current]];
                    if (paths[indices[current]] != null)
                        throw new InvalidDataException("the file is damaged");
                    paths[indices[current]] = path;

                    int jump = jumps[current];
                    bool hasChild = jump > 0 || jump == -1;
                    bool hasSibling = jump >= 0;
                    if (hasChild && hasSibling)
                        open.Push(new KeyValuePair<int, string>(current + jump, parent));
                    if (!hasChild && !hasSibling)
                        break;
                    if (hasChild)
                        parent = path;
                    current++;
                }
            }
            return paths.Select(p => p ?? "").ToArray();
        }

        private UsdValue ReadFirstSample(ulong value)
        {
            if (GetValueType(value) != ValueType.TimeSamples)
                return null;
            // the distance to the list of times, and after that one the distance to the values
            int times = GetPayload(value);
            int next = times + GetSize(times) + 8;
            int values = next + GetSize(next);
            return GetSize(values) == 0 ? null : ReadValue(BitConverter.ToUInt64(m_data, values + 8));
        }

        private static ValueType GetValueType(ulong value) => (ValueType)((value >> 48) & 0xFF);

        private static int GetPayload(ulong value)
        {
            ulong payload = value & 0xFFFFFFFFFFFF;
            if (payload > int.MaxValue)
                throw new InvalidDataException("the file is too big");
            return (int)payload;
        }

        // null for a kind of value that curves don't need
        private UsdValue ReadValue(ulong value)
        {
            bool isArray = (value >> 63) != 0;
            bool isInlined = (value >> 62 & 1) != 0;
            bool isCompressed = (value >> 61 & 1) != 0;
            ValueType type = GetValueType(value);

            if (type == ValueType.TokenVector)
                return ReadTexts(GetPayload(value) + 8, GetSize(GetPayload(value)), false);

            if (isInlined && !isArray)
                return ReadInlined(type, BitConverter.GetBytes((uint)value));

            int size = GetElementSize(type, out ValueType part, out int parts);
            if (size == 0)
                return null;

            int offset = GetPayload(value);
            int count = 1;
            if (isArray)
            {
                if (offset == 0)
                    return new UsdValue();
                if (m_version < 5)
                    offset += 4;
                count = m_version < 7 ? (int)GetUInt(offset) : GetSize(offset);
                offset += m_version < 7 ? 4 : 8;
                if (isCompressed && count >= 16)
                    return new UsdValue { Numbers = ReadPacked(part, offset, count) };
            }

            if (type == ValueType.Token || type == ValueType.String)
                return ReadTexts(offset, count, type == ValueType.String);
            if ((long)offset + (long)count * parts * size > m_data.Length)
                throw new InvalidDataException("the file is damaged");

            double[] numbers = new double[count * parts];
            for (int i = 0; i < numbers.Length; i++)
                numbers[i] = GetNumber(part, m_data, offset + i * size);
            // the real part comes last in the file
            if (type == ValueType.Quatd || type == ValueType.Quatf || type == ValueType.Quath)
                numbers = Enumerable.Range(0, numbers.Length).Select(i => numbers[i / 4 * 4 + (i + 3) % 4]).ToArray();
            return new UsdValue { Numbers = numbers };
        }

        private UsdValue ReadTexts(int offset, int count, bool isString)
        {
            string[] texts = new string[count];
            for (int i = 0; i < count; i++)
            {
                int index = (int)GetUInt(offset + i * 4);
                texts[i] = m_tokens[isString ? m_strings[index] : index];
            }
            return new UsdValue { Texts = texts };
        }

        private UsdValue ReadInlined(ValueType type, byte[] bytes)
        {
            switch (type)
            {
                case ValueType.Token:
                    return new UsdValue { Texts = new[] { m_tokens[BitConverter.ToInt32(bytes, 0)] } };
                case ValueType.String:
                    return new UsdValue { Texts = new[] { m_tokens[m_strings[BitConverter.ToInt32(bytes, 0)]] } };
                case ValueType.Vec3d:
                case ValueType.Vec3f:
                case ValueType.Vec3h:
                    return new UsdValue { Numbers = bytes.Take(3).Select(b => (double)(sbyte)b).ToArray() };
                case ValueType.Matrix4d:
                    return new UsdValue { Numbers = Enumerable.Range(0, 16).Select(i => i % 5 == 0 ? (double)(sbyte)bytes[i / 5] : 0).ToArray() };
                case ValueType.Double:
                    return new UsdValue { Numbers = new double[] { BitConverter.ToSingle(bytes, 0) } };
                case ValueType.Int64:
                    return new UsdValue { Numbers = new double[] { BitConverter.ToInt32(bytes, 0) } };
                case ValueType.UInt64:
                    return new UsdValue { Numbers = new double[] { BitConverter.ToUInt32(bytes, 0) } };
                case ValueType.Specifier:
                    return new UsdValue { Numbers = new double[] { bytes[0] } };
                default:
                    return GetElementSize(type, out _, out _) == 0 ? null : new UsdValue { Numbers = new[] { GetNumber(type, bytes, 0) } };
            }
        }

        private static int GetElementSize(ValueType type, out ValueType part, out int parts)
        {
            part = type;
            parts = 1;
            switch (type)
            {
                case ValueType.Bool: case ValueType.UChar: return 1;
                case ValueType.Half: return 2;
                case ValueType.Int: case ValueType.UInt: case ValueType.Float: case ValueType.Token: case ValueType.String: return 4;
                case ValueType.Int64: case ValueType.UInt64: case ValueType.Double: return 8;
                case ValueType.Matrix4d: part = ValueType.Double; parts = 16; return 8;
                case ValueType.Quatd: part = ValueType.Double; parts = 4; return 8;
                case ValueType.Quatf: part = ValueType.Float; parts = 4; return 4;
                case ValueType.Quath: part = ValueType.Half; parts = 4; return 2;
                case ValueType.Vec3d: part = ValueType.Double; parts = 3; return 8;
                case ValueType.Vec3f: part = ValueType.Float; parts = 3; return 4;
                case ValueType.Vec3h: part = ValueType.Half; parts = 3; return 2;
                default: return 0;
            }
        }

        private static double GetNumber(ValueType type, byte[] data, int offset)
        {
            switch (type)
            {
                case ValueType.Bool: case ValueType.UChar: return data[offset];
                case ValueType.Half: return Frosty.Core.HalfUtils.Unpack(BitConverter.ToUInt16(data, offset));
                case ValueType.Int: return BitConverter.ToInt32(data, offset);
                case ValueType.UInt: return BitConverter.ToUInt32(data, offset);
                case ValueType.Float: return BitConverter.ToSingle(data, offset);
                case ValueType.Int64: return BitConverter.ToInt64(data, offset);
                case ValueType.UInt64: return BitConverter.ToUInt64(data, offset);
                default: return BitConverter.ToDouble(data, offset);
            }
        }

        private double[] ReadPacked(ValueType type, int offset, int count)
        {
            if (type == ValueType.Int)
                return ReadPackedInts(ref offset, count).Select(i => (double)i).ToArray();
            if (type == ValueType.UInt)
                return ReadPackedInts(ref offset, count).Select(i => (double)(uint)i).ToArray();
            if (type != ValueType.Half && type != ValueType.Float && type != ValueType.Double)
                throw new InvalidDataException("a list in it can't be read, save it as .usda");

            char kind = (char)m_data[offset++];
            // whole numbers only
            if (kind == 'i')
                return ReadPackedInts(ref offset, count).Select(i => (double)i).ToArray();
            if (kind != 't')
                throw new InvalidDataException("the file is damaged");

            int size = GetElementSize(type, out _, out _);
            double[] table = new double[GetUInt(offset)];
            for (int i = 0; i < table.Length; i++)
                table[i] = GetNumber(type, m_data, offset + 4 + i * size);
            offset += 4 + table.Length * size;
            return ReadPackedInts(ref offset, count).Select(i => table[i]).ToArray();
        }

        // differences to the number before, in one, two or four bytes each; the most common one takes none
        private int[] ReadPackedInts(ref int position, int count)
        {
            int size = GetSize(position);
            int codes = 4;
            int next = codes + (count * 2 + 7) / 8;
            byte[] data = Decompress(position + 8, size, next + count * 4);
            position += 8 + size;

            int common = BitConverter.ToInt32(data, 0);
            int[] values = new int[count];
            int value = 0;
            for (int i = 0; i < count; i++)
            {
                switch (data[codes + i / 4] >> i % 4 * 2 & 3)
                {
                    case 0:
                        value += common;
                        break;
                    case 1:
                        value += (sbyte)data[next];
                        next += 1;
                        break;
                    case 2:
                        value += BitConverter.ToInt16(data, next);
                        next += 2;
                        break;
                    default:
                        value += BitConverter.ToInt32(data, next);
                        next += 4;
                        break;
                }
                values[i] = value;
            }
            return values;
        }

        // one or more LZ4 blocks; maxSize can be more than what comes out
        private byte[] Decompress(int offset, int size, int maxSize)
        {
            byte[] result = new byte[maxSize];
            int written = 0;
            int end = offset + size;
            int chunks = m_data[offset++];
            if (chunks == 0)
            {
                DecompressBlock(offset, end, result, ref written);
                return result;
            }
            for (int i = 0; i < chunks; i++)
            {
                int chunk = BitConverter.ToInt32(m_data, offset);
                DecompressBlock(offset + 4, offset + 4 + chunk, result, ref written);
                offset += 4 + chunk;
            }
            return result;
        }

        private void DecompressBlock(int position, int end, byte[] result, ref int written)
        {
            while (position < end)
            {
                int token = m_data[position++];
                int literals = token >> 4;
                if (literals == 15)
                    literals += ReadLength(ref position);
                Buffer.BlockCopy(m_data, position, result, written, literals);
                position += literals;
                written += literals;
                if (position >= end)
                    return;

                int from = written - BitConverter.ToUInt16(m_data, position);
                position += 2;
                int length = token & 15;
                if (length == 15)
                    length += ReadLength(ref position);
                for (length += 4; length > 0; length--)
                    result[written++] = result[from++];
            }
        }

        private int ReadLength(ref int position)
        {
            int length = 0;
            int part;
            do
            {
                part = m_data[position++];
                length += part;
            }
            while (part == 255);
            return length;
        }
    }
}
