using Frosty.Hash;
using FrostySdk.Managers;
using System;
using System.Collections.Generic;
using System.Linq;
using FrostySdk.Managers.Entries;

namespace Frosty.Core.Legacy
{
    public sealed class LegacyFileEntry : AssetEntry
    {
        public class ChunkCollectorInstance
        {
            public ChunkCollectorInstance ModifiedEntry { get; set; }
            public bool IsModified => ModifiedEntry != null;

            public EbxAssetEntry Entry;
            public Guid ChunkId;
            public long Offset;
            public long CompressedOffset;
            public long CompressedSize;
            public long Size;
        }

        public Guid ChunkId
        {
            get
            {
                if (CollectorInstances.Count == 0)
                    return Guid.Empty;

                return CollectorInstances[0].IsModified ? CollectorInstances[0].ModifiedEntry.ChunkId : CollectorInstances[0].ChunkId;
            }
        }

        public int NameHash => Fnv1.HashString(Name);

        public override string AssetType => "legacy";

        public override string Type
        {
            get
            {
                int lastPeriodIndex = Name.LastIndexOf('.');
                return lastPeriodIndex == -1 ? "" : Name.Substring(lastPeriodIndex + 1).ToUpper();
            }
            set { }
        }

        public override string Filename
        {
            get
            {
                int lastPeriodIndex = base.Filename.LastIndexOf('.');
                return lastPeriodIndex == -1 ? base.Filename : base.Filename.Substring(0, lastPeriodIndex);
            }
        }

        public override bool IsModified => CollectorInstances.Count != 0 && CollectorInstances[0].IsModified;

        // [Editor fix] null when its chunk was reverted on its own
        public override bool IsDirty => App.AssetManager.GetChunkEntry(ChunkId)?.IsDirty == true;

        public override void ClearModifications()
        {
            foreach (ChunkCollectorInstance inst in CollectorInstances)
                inst.ModifiedEntry = null;
        }

        // [Fork] for Undo
        public override object GetMoreState() => IsModified ? CollectorInstances.Select(inst => inst.ModifiedEntry).ToArray() : null;

        public override void SetMoreState(object state)
        {
            ChunkCollectorInstance[] edited = state as ChunkCollectorInstance[];
            for (int i = 0; i < CollectorInstances.Count; i++)
                CollectorInstances[i].ModifiedEntry = i < edited?.Length ? edited[i] : null;
        }

        public override bool IsSameMoreState(object a, object b) => a == b || a is ChunkCollectorInstance[] first && b is ChunkCollectorInstance[] second && first.SequenceEqual(second);

        public List<ChunkCollectorInstance> CollectorInstances = new List<ChunkCollectorInstance>();
    }
}
