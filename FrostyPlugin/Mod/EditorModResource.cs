using Frosty.Core.IO;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;

namespace Frosty.Core.Mod
{
    public class EditorModResource : BaseModResource
    {
        internal EditorModResource()
        {
        }

        public EditorModResource(AssetEntry entry)
            : base(entry)
        {
        }

        // [Fork] a locked asset's data goes out as the imported mod had it
        protected void WriteKept(AssetEntry entry, FrostyModWriter.Manifest manifest)
        {
            KeptAssetData kept = entry.ModifiedEntry.Kept;
            sha1 = Utils.GenerateSha1(kept.Data);
            resourceIndex = manifest.Add(sha1, kept.Data);
            size = kept.Size;
            handlerHash = kept.Handler;
            userData = entry.ModifiedEntry.UserData;
        }

        public virtual void Write(NativeWriter writer)
        {
            writer.Write((byte)Type);
            writer.Write(resourceIndex);
            writer.WriteNullTerminatedString(name);

            if (resourceIndex != -1)
            {
                writer.Write(sha1);
                writer.Write(size);
                writer.Write(flags);
                writer.Write(handlerHash);
                writer.WriteNullTerminatedString(userData);
            }

            writer.Write(bundlesToAdd.Count);
            foreach (int bname in bundlesToAdd)
                writer.Write(bname);
        }
    }
}
