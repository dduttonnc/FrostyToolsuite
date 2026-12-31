using FrostySdk.Managers.Entries;

namespace Frosty.Core.Mod
{
    // [Fork] a handler that can put single edits on top of a mod's own full version of the file, so neither mod is left out
    public interface IFullVersionHandler
    {
        // called in load order, data is the full version as the mod stores it (compressed)
        object LoadFullVersion(object existing, ResAssetEntry fullEntry, byte[] data);
    }
}
