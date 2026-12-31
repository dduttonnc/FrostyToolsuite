using Frosty.Hash;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace FrostySdk.Managers
{
    // the index file, read entry by entry along with the cache, which has the same ebx in the same order
    internal sealed class EbxIndexReader
    {
        private readonly string path;
        private readonly byte[] data;
        private readonly long namesStart;
        private readonly ulong expected;
        private readonly string[] types;
        private readonly bool[] resolved;
        private readonly Guid[] links;
        private readonly int start;

        private int pos;
        private int read;
        private int nameLength;
        private ulong check;
        private byte checkPart;

        public uint Head { get; }
        public int Count { get; }

        // of the entry read last
        public EbxIndex.State State { get; private set; }

        // everything read, and it was made from the same ebx
        public bool Fits => read == Count && pos == data.Length && check == expected;

        // null when there is none, or it's damaged or another version's
        public static EbxIndexReader Open(string path)
        {
            try
            {
                return File.Exists(path) ? new EbxIndexReader(path) : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException)
            {
                return null;
            }
        }

        private EbxIndexReader(string inPath)
        {
            path = inPath;
            using (NativeReader reader = new NativeReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)))
            {
                if (reader.Length < 40 || reader.ReadULong() != EbxIndex.Magic || reader.ReadUInt() != EbxIndex.Version || reader.ReadInt() != Fnv1.HashString(ProfilesLibrary.ProfileName))
                    throw new InvalidDataException();

                Head = reader.ReadUInt();
                expected = reader.ReadULong();
                int size = reader.ReadInt();
                ulong checksum = reader.ReadULong();
                if (size < 12 || size > reader.Length - reader.Position)
                    throw new InvalidDataException();

                data = reader.ReadBytes(size);
                namesStart = reader.Position;
                if (data.Length != size || EbxIndex.Checksum(data, size) != checksum)
                    throw new InvalidDataException();
            }

            types = new string[ReadInt()];
            resolved = new bool[types.Length];
            for (int i = 0; i < types.Length; i++)
                types[i] = ReadString();

            links = new Guid[ReadInt()];
            for (int i = 0; i < links.Length; i++)
                links[i] = ReadGuid();

            Count = ReadInt();
            start = pos;
        }

        // reads the entry's name from the cache and adds what the index has; null when the two don't belong together
        public EbxAssetEntry Next(CacheReadStream cache)
        {
            char[] name = cache.ReadChars(out int length);
            try
            {
                byte flags = data[pos++];
                checkPart = data[pos++];
                State = (EbxIndex.State)(flags & 3);
                EbxIndex.NameForm form = (EbxIndex.NameForm)(flags >> 2);
                if (form == EbxIndex.NameForm.OtherCase)
                {
                    for (int i = 0; i < length; i++)
                    {
                        if ((data[pos + i / 8] & (1 << (i % 8))) != 0)
                            name[i] ^= (char)32;
                    }
                    pos += (length + 7) / 8;
                }

                EbxAssetEntry entry = new EbxAssetEntry { Name = (form == EbxIndex.NameForm.Other) ? ReadString() : new string(name, 0, length) };
                if (State == EbxIndex.State.Encrypted)
                {
                    entry.Type = "EncryptedAsset";
                }
                else if (State == EbxIndex.State.Read)
                {
                    entry.Type = TypeName(ReadSmallInt());
                    entry.Guid = ReadGuid();
                    int count = ReadSmallInt();
                    if (count > 0)
                        entry.DependentAssets.Capacity = count;
                    for (int i = 0; i < count; i++)
                        entry.DependentAssets.Add(links[ReadSmallInt()]);
                }
                nameLength = length;
                return entry;
            }
            // the cache has other ebx than this was made from
            catch (Exception e) when (e is IndexOutOfRangeException || e is ArgumentException || e is OutOfMemoryException)
            {
                return null;
            }
        }

        // the sha1 comes after the name in the cache; false when the index was made from other ebx
        public bool Add(Sha1 sha1)
        {
            check = EbxIndex.Check(check, nameLength, sha1);
            read++;
            return (byte)(check >> 56) == checkPart;
        }

        // for the list of what a game update changed, null when the file is damaged
        public List<EbxAssetEntry> ReadEntries()
        {
            try
            {
                pos = start;
                read = 0;
                check = 0;
                List<EbxAssetEntry> entries = new List<EbxAssetEntry>(Count);
                using (CacheReadStream names = new CacheReadStream(path, namesStart))
                using (NativeReader reader = new NativeReader(names))
                {
                    for (int i = 0; i < Count; i++)
                    {
                        EbxAssetEntry entry = Next(names);
                        if (entry == null)
                            return null;
                        entry.Sha1 = reader.ReadSha1();
                        if (!Add(entry.Sha1))
                            return null;
                        if (State != EbxIndex.State.Unreadable)
                            entries.Add(entry);
                    }
                }
                return Fits ? entries : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        // which name belongs to a type's guid is up to the SDK
        private string TypeName(int id)
        {
            if (!resolved[id])
            {
                types[id] = EbxIndex.TypeName(types[id]);
                resolved[id] = true;
            }
            return types[id];
        }

        private int ReadInt()
        {
            pos += 4;
            return BitConverter.ToInt32(data, pos - 4);
        }

        private int ReadSmallInt()
        {
            int value = 0;
            for (int shift = 0; ; shift += 7)
            {
                byte part = data[pos++];
                value |= (part & 127) << shift;
                if (part < 128)
                    return value;
            }
        }

        private Guid ReadGuid()
        {
            int i = pos;
            pos += 16;
            return new Guid(BitConverter.ToInt32(data, i), BitConverter.ToInt16(data, i + 4), BitConverter.ToInt16(data, i + 6),
                data[i + 8], data[i + 9], data[i + 10], data[i + 11], data[i + 12], data[i + 13], data[i + 14], data[i + 15]);
        }

        private string ReadString()
        {
            StringBuilder text = new StringBuilder();
            for (byte b = data[pos++]; b != 0; b = data[pos++])
                text.Append((char)b);
            return text.ToString();
        }
    }
}
