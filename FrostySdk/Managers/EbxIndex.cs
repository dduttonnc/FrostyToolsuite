using Frosty.Hash;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.IO;

namespace FrostySdk.Managers
{
    // what only the Editor needs about every ebx: its type, guid, name as the game writes it and links.
    // Kept beside the cache, which stays the same for the Editor and the Mod Manager
    internal class EbxIndex
    {
        public const ulong Magic = 0x315845444E495846;
        public const uint Version = 2;

        public enum State : byte
        {
            Read,
            Encrypted,
            Unreadable
        }

        // the name compared with the one in the cache
        public enum NameForm : byte
        {
            Same,
            OtherCase,
            Other
        }

        public struct Item
        {
            public Sha1 Sha1;
            // as in the cache
            public string CacheName;
            public string Name;
            public State State;
            // its guid in braces when the ebx only has that: which name belongs to it is up to the SDK
            public string Type;
            public Guid Guid;
            public Guid[] Links;
        }

        public uint Head;
        public Item[] Items;
        private readonly Dictionary<string, string> typeNames = new Dictionary<string, string>();

        public static string PathFor(FileSystemManager fs) => fs.CacheName + "_ebxindex.cache";

        public void Write(string path)
        {
            Dictionary<string, int> typeIds = new Dictionary<string, int>();
            Dictionary<Guid, int> linkIds = new Dictionary<Guid, int>();
            foreach (Item item in Items)
            {
                if (item.State != State.Read)
                    continue;
                if (!typeIds.ContainsKey(item.Type))
                    typeIds.Add(item.Type, typeIds.Count);
                foreach (Guid link in item.Links)
                {
                    if (!linkIds.ContainsKey(link))
                        linkIds.Add(link, linkIds.Count);
                }
            }

            ulong check = 0;
            MemoryStream body = new MemoryStream();
            using (NativeWriter writer = new NativeWriter(body, true))
            {
                writer.Write(typeIds.Count);
                foreach (string type in typeIds.Keys)
                    writer.WriteNullTerminatedString(type);

                writer.Write(linkIds.Count);
                foreach (Guid link in linkIds.Keys)
                    writer.Write(link);

                writer.Write(Items.Length);
                foreach (Item item in Items)
                {
                    check = Check(check, item.CacheName.Length, item.Sha1);

                    NameForm form = FormOf(item);
                    writer.Write((byte)((int)item.State | ((int)form << 2)));
                    writer.Write((byte)(check >> 56));
                    if (form == NameForm.OtherCase)
                    {
                        byte[] bits = new byte[(item.Name.Length + 7) / 8];
                        for (int i = 0; i < item.Name.Length; i++)
                        {
                            if (item.Name[i] != item.CacheName[i])
                                bits[i / 8] |= (byte)(1 << (i % 8));
                        }
                        writer.Write(bits);
                    }
                    else if (form == NameForm.Other)
                    {
                        writer.WriteNullTerminatedString(item.Name);
                    }

                    if (item.State == State.Read)
                    {
                        writer.Write7BitEncodedInt(typeIds[item.Type]);
                        writer.Write(item.Guid);
                        writer.Write7BitEncodedInt(item.Links.Length);
                        foreach (Guid link in item.Links)
                            writer.Write7BitEncodedInt(linkIds[link]);
                    }
                }
            }

            CacheFolder.Write(path, stream =>
            {
                using (NativeWriter writer = new NativeWriter(stream))
                {
                    writer.Write(Magic);
                    writer.Write(Version);
                    writer.Write(Fnv1.HashString(ProfilesLibrary.ProfileName));
                    writer.Write(Head);
                    writer.Write(check);
                    writer.Write((int)body.Length);
                    writer.Write(Checksum(body.GetBuffer(), (int)body.Length));
                    writer.Write(body.GetBuffer(), 0, (int)body.Length);

                    // only read after a game update, when the cache may be a new one already
                    foreach (Item item in Items)
                    {
                        writer.WriteNullTerminatedString(item.CacheName);
                        writer.Write(item.Sha1);
                    }
                }
            });
        }

        // the names in the cache are mostly the same ones in lower case
        private static NameForm FormOf(Item item)
        {
            if (item.Name == item.CacheName)
                return NameForm.Same;
            if (item.Name.Length != item.CacheName.Length)
                return NameForm.Other;

            for (int i = 0; i < item.Name.Length; i++)
            {
                char upper = (char)(item.Name[i] & ~32);
                if (item.Name[i] != item.CacheName[i] && ((item.Name[i] ^ item.CacheName[i]) != 32 || upper < 'A' || upper > 'Z'))
                    return NameForm.Other;
            }
            return NameForm.OtherCase;
        }

        // the same ebx in the same order give the same number
        public static ulong Check(ulong check, int nameLength, Sha1 sha1)
        {
            unchecked
            {
                return ((check ^ (uint)sha1.GetHashCode()) * 0x100000001B3 ^ (uint)nameLength) * 0x100000001B3;
            }
        }

        public static ulong Checksum(byte[] data, int length)
        {
            unchecked
            {
                ulong sum = (ulong)length;
                int i = 0;
                for (; i + 8 <= length; i += 8)
                    sum = (sum ^ BitConverter.ToUInt64(data, i)) * 0x9E3779B97F4A7C15 + (sum >> 47);
                for (; i < length; i++)
                    sum = (sum ^ data[i]) * 0x9E3779B97F4A7C15 + (sum >> 47);
                return sum;
            }
        }

        public static string TypeName(string type) => type.StartsWith("{") ? TypeLibrary.GetType(new Guid(type))?.Name ?? "" : type;

        public void Apply(ref Item item, EbxAssetEntry entry)
        {
            if (item.State == State.Encrypted)
            {
                entry.Type = "EncryptedAsset";
                return;
            }

            entry.Name = item.Name;
            if (!typeNames.TryGetValue(item.Type, out string type))
            {
                type = TypeName(item.Type);
                typeNames.Add(item.Type, type);
            }
            entry.Type = type;
            entry.Guid = item.Guid;
            entry.DependentAssets.Capacity = item.Links.Length;
            entry.DependentAssets.AddRange(item.Links);
        }
    }
}
