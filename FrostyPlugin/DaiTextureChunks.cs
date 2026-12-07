using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using System;
using System.IO;

namespace Frosty.Core
{
    // [DAI fix] DAI textures keep the game's own chunk id and stay whole, as DAI Mod Manager writes them.
    // A new chunk id or a chunk split at the first streamed mip shows garbage on Low and Very Low texture quality.
    public static class DaiTextureChunks
    {
        public static bool IsDai => ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition);

        // texture header: chunk id at 28
        public static Guid ReadChunkId(byte[] header)
        {
            if (header == null || header.Length < 44)
                return Guid.Empty;
            byte[] id = new byte[16];
            Array.Copy(header, 28, id, 0, 16);
            return new Guid(id);
        }

        public static void WriteChunkId(byte[] header, Guid id)
        {
            Array.Copy(id.ToByteArray(), 0, header, 28, 16);
        }

        // the chunk the game's own copy of this texture uses
        public static Guid GameChunkId(ResAssetEntry res)
        {
            if (res == null || res.ResType != (uint)ResourceType.DxTexture)
                return Guid.Empty;
            try
            {
                using (Stream stream = App.AssetManager.GetOriginalAsset(res))
                {
                    if (stream == null)
                        return Guid.Empty;
                    using (NativeReader reader = new NativeReader(stream))
                        return ReadChunkId(reader.ReadBytes((int)Math.Min(reader.Length, 128)));
                }
            }
            catch (Exception)
            {
                return Guid.Empty;
            }
        }

        public static void KeepWhole(ModifiedAssetEntry modified, long uncompressedSize)
        {
            modified.LogicalOffset = 0;
            modified.LogicalSize = (uint)uncompressedSize;
            modified.RangeStart = 0;
            modified.RangeEnd = (uint)modified.Data.Length;
            modified.FirstMip = 0;
        }
    }
}
