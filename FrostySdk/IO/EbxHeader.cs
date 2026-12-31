using System;
using System.Collections.Generic;

namespace FrostySdk.IO
{
    // the few values the Editor's index needs from an ebx, without reading the rest of its tables
    internal class EbxHeader
    {
        public Guid FileGuid;
        public string Name;
        // the older formats name the type, the newer ones only give its guid
        public string TypeName;
        public Guid TypeGuid;
        public Guid[] Links;

        // null when the data stops too early or isn't laid out as expected
        public static EbxHeader Read(byte[] data, int length)
        {
            try
            {
                if (length < 64)
                    return null;
                return (ProfilesLibrary.EbxVersion == 6) ? ReadRiff(data, length) : ReadTables(data, length, (ProfilesLibrary.EbxVersion & 1) != 0);
            }
            catch (IndexOutOfRangeException)
            {
                return null;
            }
        }

        // whether the start of the data can be enough
        public static bool IsAtStart => ProfilesLibrary.EbxVersion != 6;

        private static EbxHeader ReadTables(byte[] data, int length, bool typesByGuid)
        {
            uint magic = UInt(data, 0);
            if (magic != (uint)EbxVersion.Version2 && magic != (uint)EbxVersion.Version4)
                return null;

            long stringsOffset = UInt(data, 4);
            long linkCount = UInt(data, 12);
            int instanceCount = UShort(data, 16);
            int typeCount = UShort(data, 22);
            int fieldCount = UShort(data, 24);
            int namesLength = UShort(data, 26);

            long names = 64 + linkCount * 32;
            long types = names + namesLength + fieldCount * 16L;
            long instances = types + typeCount * 16L;
            if (instanceCount == 0 || instances + 2 > length || stringsOffset >= length)
                return null;

            int type = UShort(data, (int)instances);
            if (type >= typeCount)
                return null;

            EbxHeader header = new EbxHeader { FileGuid = ReadGuid(data, 40) };
            if (typesByGuid)
                header.TypeGuid = ReadGuid(data, (int)types + type * 16);
            else
                header.TypeName = FindName(data, (int)names, namesLength, (int)UInt(data, (int)types + type * 16));

            header.Name = ReadString(data, (int)stringsOffset, length);
            if (header.Name == null || (!typesByGuid && header.TypeName == null))
                return null;

            header.Links = ReadLinks(data, 64, (int)linkCount);
            return header;
        }

        private static EbxHeader ReadRiff(byte[] data, int length)
        {
            if (UInt(data, 0) != (uint)EbxVersion.Version6)
                return null;
            uint form = Tag(data, 8);
            if ((form != (uint)RiffEbxSection.EBX && form != (uint)RiffEbxSection.EBXS) || Tag(data, 12) != (uint)RiffEbxSection.EBXD)
                return null;

            long at = 20;
            long objects = (at + 15) & ~15L;
            at += UInt(data, 16);
            at += at & 1;
            if (at + 40 > length || Tag(data, (int)at) != (uint)RiffEbxSection.EFIX)
                return null;

            at += 8;
            EbxHeader header = new EbxHeader { FileGuid = ReadGuid(data, (int)at) };
            at += 16;

            uint typeCount = UInt(data, Check(at, length));
            long types = at + 4;
            at = types + typeCount * 16L;

            uint signatureCount = UInt(data, Check(at, length));
            long signatures = at + 4;
            at = signatures + signatureCount * 4L;

            at += 4;
            uint objectCount = UInt(data, Check(at, length));
            if (objectCount == 0)
                return null;
            int type = UShort(data, Check(objects + UInt(data, Check(at + 4, length)), length));
            if (type >= typeCount)
                return null;
            at += 4 + objectCount * 4L;

            // pointers, then resources
            at += 4 + UInt(data, Check(at, length)) * 4L;
            at += 4 + UInt(data, Check(at, length)) * 4L;

            uint linkCount = UInt(data, Check(at, length));
            long links = at + 4;
            at = links + linkCount * 32L;
            Check(at, length);

            // places of the links, places of the types, then the start of the arrays, boxed values and strings
            at += 4 + UInt(data, Check(at, length)) * 4L;
            at += 4 + UInt(data, Check(at, length)) * 4L;
            long strings = UInt(data, Check(at + 8, length)) + objects;

            header.TypeGuid = ReadGuid(data, Check(types + type * 16L, length));
            if (type < signatureCount)
            {
                byte[] guid = header.TypeGuid.ToByteArray();
                byte[] joined = new byte[16];
                Array.Copy(guid, 4, joined, 0, 12);
                Array.Copy(data, Check(signatures + type * 4L, length), joined, 12, 4);
                header.TypeGuid = new Guid(joined);
            }

            header.Name = ReadString(data, Check(strings, length), length);
            if (header.Name == null)
                return null;

            header.Links = ReadLinks(data, (int)links, (int)linkCount);
            return header;
        }

        private static int Check(long offset, int length)
        {
            if (offset < 0 || offset >= length)
                throw new IndexOutOfRangeException();
            return (int)offset;
        }

        // each linked file once, in the order they are listed
        private static Guid[] ReadLinks(byte[] data, int offset, int count)
        {
            List<Guid> links = new List<Guid>(Math.Min(count, 64));
            HashSet<Guid> seen = (count > 16) ? new HashSet<Guid>() : null;
            for (int i = 0; i < count; i++)
            {
                Guid link = ReadGuid(data, offset + i * 32);
                if ((seen != null) ? seen.Add(link) : !links.Contains(link))
                    links.Add(link);
            }
            return links.ToArray();
        }

        private static string FindName(byte[] data, int offset, int length, int hash)
        {
            int end = offset + length;
            while (offset < end)
            {
                int start = offset;
                int nameHash = 5381;
                byte b;
                while ((b = data[offset++]) != 0)
                    nameHash = (nameHash * 33) ^ b;
                if (nameHash == hash)
                    return ReadString(data, start, offset);
            }
            return null;
        }

        private static string ReadString(byte[] data, int offset, int length)
        {
            int end = Array.IndexOf(data, (byte)0, offset, length - offset);
            if (end < 0)
                return null;

            char[] chars = new char[end - offset];
            for (int i = 0; i < chars.Length; i++)
                chars[i] = (char)data[offset + i];
            return new string(chars);
        }

        private static ushort UShort(byte[] data, int offset) => (ushort)(data[offset] | data[offset + 1] << 8);

        private static uint UInt(byte[] data, int offset) => (uint)(data[offset] | data[offset + 1] << 8 | data[offset + 2] << 16 | data[offset + 3] << 24);

        private static uint Tag(byte[] data, int offset) => (uint)(data[offset] << 24 | data[offset + 1] << 16 | data[offset + 2] << 8 | data[offset + 3]);

        private static Guid ReadGuid(byte[] data, int offset)
        {
            if (offset < 0 || offset + 16 > data.Length)
                throw new IndexOutOfRangeException();
            return new Guid((int)UInt(data, offset), (short)UShort(data, offset + 4), (short)UShort(data, offset + 6),
                data[offset + 8], data[offset + 9], data[offset + 10], data[offset + 11], data[offset + 12], data[offset + 13], data[offset + 14], data[offset + 15]);
        }
    }
}
