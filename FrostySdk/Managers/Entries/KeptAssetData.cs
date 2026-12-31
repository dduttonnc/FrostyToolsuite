using System;
using System.Collections.Generic;

namespace FrostySdk.Managers.Entries
{
    // an imported mod's edit the Editor can't read: locked, saved with the project and written into a mod again as it was
    public sealed class KeptAssetData
    {
        // as the mod stores it: a compressed asset, or a plugin's own edit data
        public byte[] Data;
        public long Size;
        public int Handler;
        public string Reason = "";
        public List<Guid> Dependencies = new List<Guid>();
    }
}
