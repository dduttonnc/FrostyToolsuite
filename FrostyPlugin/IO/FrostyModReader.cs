using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.IO;
using System.IO;

namespace Frosty.Core.IO
{
    public sealed class FrostyModReader : NativeReader
    {
        public bool IsValid { get; } = false;
        public int GameVersion { get; }
        public uint Version { get; }
        // [Fork] kept so a mod for another game can be named
        public string ProfileName { get; }

        private readonly long dataOffset;
        private readonly int dataCount;

        public FrostyModReader(Stream inStream)
            : base(inStream)
        {
            ulong magic = Length < 8 ? 0 : ReadULong();
            if (magic != FrostyMod.Magic)
                return;

            Version = ReadUInt();
            if (Version > FrostyMod.Version)
                return;

            dataOffset = ReadLong();
            dataCount = ReadInt();

            ProfileName = ReadSizedString(ReadByte());
            if (ProfileName.ToLowerInvariant() != ProfilesLibrary.ProfileName.ToLowerInvariant())
                return;

            GameVersion = ReadInt();
            IsValid = true;
        }

        public FrostyModDetails ReadModDetails()
        {
            return new FrostyModDetails(
                ReadNullTerminatedString(),
                ReadNullTerminatedString(),
                ReadNullTerminatedString(),
                ReadNullTerminatedString(),
                ReadNullTerminatedString(),
                Version >= 5 ? ReadNullTerminatedString() : "",
                Version >= 7 ? ReadNullTerminatedString() : ""
                );
        }

        public BaseModResource[] ReadResources()
        {
            int count = ReadInt();
            BaseModResource[] resources = new BaseModResource[count];

            for (int i = 0; i < count; i++)
            {
                ModResourceType type = (ModResourceType)ReadByte();
                switch (type)
                {
                    case ModResourceType.Embedded: resources[i] = new EmbeddedResource(); break;
                    case ModResourceType.Ebx: resources[i] = new EbxResource(); break;
                    case ModResourceType.Res: resources[i] = new ResResource(); break;
                    case ModResourceType.Chunk: resources[i] = new ChunkResource(); break;
                    case ModResourceType.Bundle: resources[i] = new BundleResource(); break;
                    case ModResourceType.FsFile: resources[i] = new FsFileResource(); break;
                }

                resources[i].Read(this);
            }

            return resources;
        }

        public byte[] GetResourceData(BaseModResource resource)
        {
            if (resource.ResourceIndex == -1)
                return null;

            Position = dataOffset + (resource.ResourceIndex * 16);

            long offset = ReadLong();
            long size = ReadLong();

            Position = dataOffset + (dataCount * 16) + offset;
            return ReadBytes((int)size);
        }

        // [Fork] true when the file ends before the data of its last resource does
        public bool IsCutOff()
        {
            if (dataCount <= 0)
                return false;

            Position = dataOffset + (dataCount - 1) * 16L;
            long offset = ReadLong();
            long size = ReadLong();
            return dataOffset + dataCount * 16L + offset + size > Length;
        }

        // [Fork] past the end the last byte used to repeat, so a text in a cut-off mod had no end
        protected override void FillBuffer(int numBytes)
        {
            if (stream.Read(buffer, 0, numBytes) < numBytes)
                throw new InvalidDataException("it is cut off or damaged");
        }
    }

    // [Fork] for mods of the old format; stops when a file that is no mod or is cut off has nothing left to read
    public sealed class OldFrostyModReader : DbReader
    {
        private int readsPastEnd;

        public OldFrostyModReader(Stream inStream)
            : base(inStream, null)
        {
        }

        protected override void FillBuffer(int numBytes)
        {
            if (stream.Read(buffer, 0, numBytes) == 0 && ++readsPastEnd > 64)
                throw new InvalidDataException("it is cut off or damaged");
        }
    }
}
