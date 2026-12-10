using Frosty.Hash;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using System;
using System.IO;
using System.Linq;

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

        // textures an older Editor put on a new chunk go back on the game's chunk; returns how many moved
        public static int MoveToGameChunks()
        {
            if (!IsDai)
                return 0;

            int moved = 0;
            foreach (ResAssetEntry res in App.AssetManager.EnumerateRes((uint)ResourceType.DxTexture, modifiedOnly: true).ToList())
            {
                try
                {
                    if (res.IsAdded || res.ModifiedEntry?.Data == null)
                        continue;

                    byte[] header;
                    using (NativeReader reader = new NativeReader(App.AssetManager.GetRes(res)))
                        header = reader.ReadToEnd();
                    Guid headerId = ReadChunkId(header);
                    ChunkAssetEntry added = res.LinkedAssets.OfType<ChunkAssetEntry>().FirstOrDefault(c => c.Id == headerId);
                    ChunkAssetEntry game = App.AssetManager.GetChunkEntry(GameChunkId(res));
                    if (added == null || !added.IsAdded || !added.HasModifiedData || added.AddedBundles.Count != 0 || game == null || game.IsAdded)
                        continue;

                    // a game chunk edited for another texture, or a chunk something else also uses, stays as it is
                    int nameHash = Fnv1.HashString(res.Name.ToLower());
                    if ((game.ModifiedEntry != null && !res.LinkedAssets.Contains(game)) || (game.H32 != 0 && game.H32 != nameHash) || LinkedElsewhere(res, added) || LinkedElsewhere(res, game))
                        continue;

                    WriteChunkId(header, game.Id);
                    App.AssetManager.ModifyRes(res.ResRid, header, res.ModifiedEntry.ResMeta);

                    ModifiedAssetEntry data = added.ModifiedEntry;
                    res.LinkedAssets.Remove(added);
                    App.AssetManager.RevertAsset(added);
                    game.ModifiedEntry = data;
                    KeepWhole(data, (long)data.LogicalOffset + data.LogicalSize);
                    game.IsDirty = true;
                    res.LinkAsset(game);
                    moved++;
                }
                catch (Exception e)
                {
                    App.Logger.LogWarning("Could not move texture {0} onto the game's chunk: {1}", res.Name, e.Message);
                }
            }
            return moved;
        }

        private static bool LinkedElsewhere(ResAssetEntry owner, ChunkAssetEntry chunk)
        {
            return App.AssetManager.EnumerateRes(modifiedOnly: true).Any(r => r != owner && r.LinkedAssets.Contains(chunk))
                || App.AssetManager.EnumerateEbx(modifiedOnly: true).Any(e => e.LinkedAssets.Contains(chunk));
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
