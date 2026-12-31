using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Media.Media3D;

namespace FrostyEditor.Scenery
{
    // where the fixed pieces with collision are: the shape list in the room's Havok data
    public static class PhysicsParts
    {
        private const int HeaderSize = 64;
        private const int PartSize = 64;
        private const int ListInCompound = 0x20;

        private static readonly byte[] Magic = { 0x57, 0xE0, 0xE0, 0x57, 0x10, 0xC0, 0xC0, 0x10 };

        private class Section
        {
            public string Name;
            public int Start;
            public int Types;
            public int Exports;
            public int End;
        }

        // the data holds everything twice, first for 32 and then for 64 bit. The links of both follow behind them
        public static List<Matrix3D> Read(byte[] data)
        {
            List<Matrix3D> parts = new List<Matrix3D>();
            List<int> files = Enumerable.Range(0, Math.Max(0, data.Length - HeaderSize)).Where(i => IsFile(data, i)).ToList();
            if (files.Count == 0 || data[files[0] + 16] != 4)
                return parts;

            int last = files[files.Count - 1];
            int links = last + ReadSections(data, last).Max(s => s.Start + s.End);
            int linksEnd = links + files.Count * 4 + BitConverter.ToInt32(data, links);
            links += files.Count * 4;

            List<Section> sections = ReadSections(data, files[0]);
            Section names = sections.First(s => s.Name.StartsWith("__classnames"));
            Section content = sections.First(s => s.Name == "__data__");
            int begin = files[0] + content.Start;
            for (int at = begin + content.Types; at + 12 <= begin + content.Exports; at += 12)
            {
                int compound = BitConverter.ToInt32(data, at);
                if (compound == -1 || TextAt(data, files[0] + names.Start + BitConverter.ToInt32(data, at + 8)) != "hkpStaticCompoundShape")
                    continue;

                for (; links + 8 <= linksEnd; links += 8)
                {
                    if (BitConverter.ToInt32(data, links) != compound + ListInCompound)
                        continue;
                    int list = begin + BitConverter.ToInt32(data, links + 4);
                    int count = BitConverter.ToInt32(data, begin + compound + ListInCompound + 4);
                    for (int i = 0; i < count; i++)
                        parts.Add(ReadPart(data, list + i * PartSize));
                    break;
                }
                break;
            }
            return parts;
        }

        private static bool IsFile(byte[] data, int at)
        {
            for (int i = 0; i < Magic.Length; i++)
            {
                if (data[at + i] != Magic[i])
                    return false;
            }
            return true;
        }

        private static List<Section> ReadSections(byte[] data, int start)
        {
            int extra = BitConverter.ToUInt16(data, start + 62);
            int at = start + HeaderSize + (BitConverter.ToInt32(data, start + 12) >= 11 && extra != 0xFFFF ? extra : 0);
            int count = BitConverter.ToInt32(data, start + 20);

            List<Section> sections = new List<Section>();
            for (int i = 0; i < count; i++)
            {
                sections.Add(new Section
                {
                    Name = TextAt(data, at),
                    Start = BitConverter.ToInt32(data, at + 20),
                    Types = BitConverter.ToInt32(data, at + 32),
                    Exports = BitConverter.ToInt32(data, at + 36),
                    End = BitConverter.ToInt32(data, at + 44)
                });
                at += data[at + 48] == '_' && data[at + 49] == '_' ? 48 : 64;
            }
            return sections;
        }

        private static string TextAt(byte[] data, int at) => Encoding.ASCII.GetString(data, at, Array.IndexOf(data, (byte)0, at) - at);

        private static Matrix3D ReadPart(byte[] data, int at)
        {
            float F(int i) => BitConverter.ToSingle(data, at + i * 4);
            Matrix3D part = Matrix3D.Identity;
            part.Scale(new Vector3D(F(8), F(9), F(10)));
            part.Rotate(new Quaternion(F(4), F(5), F(6), F(7)));
            part.Translate(new Vector3D(F(0), F(1), F(2)));
            return part;
        }
    }
}
