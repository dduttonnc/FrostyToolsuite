using FrostySdk.Resources;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FrostySdk.Managers.Entries
{
    // [Fork] what the project changes about one file at one moment, for Undo and Redo. The values inside an open ebx asset are in EbxState
    public sealed class EntryState
    {
        private static readonly int[] s_none = new int[0];

        private ModifiedAssetEntry m_modified;
        private byte[] m_objectData;
        private int[] m_addedBundles = s_none;
        private int[] m_removedBundles = s_none;
        private AssetEntry[] m_linked = new AssetEntry[0];
        private string m_type;
        private int m_h32;
        private int m_firstMip = -1;
        private int[] m_addedSuperBundles = s_none;
        private object m_more;

        public AssetEntry Entry { get; private set; }

        // false for a file that the project adds, while it isn't there
        public bool IsListed { get; private set; }

        // the save this state went into, or the last one it was still true at
        public int SavedIn { get; set; }

        public bool IsChanged => m_modified != null || m_addedBundles.Length != 0 || m_removedBundles.Length != 0 || m_linked.Length != 0 || m_more != null;
        public int Changes => m_modified?.Changes ?? 0;
        public object DataObject => m_modified?.DataObject;
        public IEnumerable<AssetEntry> Linked => m_linked;

        private EntryState()
        {
        }

        // the state of a file that the project doesn't change
        public static EntryState GameOf(AssetEntry entry, int savedIn)
        {
            return new EntryState { Entry = entry, IsListed = !entry.IsAdded, m_type = entry is EbxAssetEntry ? entry.Type : null, SavedIn = savedIn };
        }

        public static EntryState Of(AssetEntry entry, bool isListed)
        {
            EntryState state = new EntryState
            {
                Entry = entry,
                IsListed = isListed,
                m_modified = isListed ? CopyOf(entry.ModifiedEntry) : null,
                m_type = entry is EbxAssetEntry ? entry.Type : null
            };
            if (!isListed)
                return state;

            if (state.DataObject is ModifiedResource resource)
                state.m_objectData = resource.Save();
            state.m_addedBundles = Copy(entry.AddedBundles);
            state.m_removedBundles = Copy(entry.RemBundles);
            state.m_linked = entry.LinkedAssets.ToArray();
            state.m_more = entry.GetMoreState();
            if (entry is ChunkAssetEntry chunk)
            {
                state.m_h32 = chunk.H32;
                state.m_firstMip = chunk.FirstMip;
                state.m_addedSuperBundles = Copy(chunk.AddedSuperBundles);
            }
            return state;
        }

        public bool IsSameAs(EntryState other)
        {
            // these two stay behind on a chunk that isn't changed any more
            if (IsChanged && (m_h32 != other.m_h32 || m_firstMip != other.m_firstMip))
                return false;
            return IsListed == other.IsListed && m_type == other.m_type
                && HasSameData(other)
                && HasSameBundles(other) && m_linked.SequenceEqual(other.m_linked)
                && Entry.IsSameMoreState(m_more, other.m_more);
        }

        public bool HasSameBundles(EntryState other)
        {
            return m_addedBundles.SequenceEqual(other.m_addedBundles) && m_removedBundles.SequenceEqual(other.m_removedBundles) && m_addedSuperBundles.SequenceEqual(other.m_addedSuperBundles);
        }

        public bool HasSameData(EntryState other)
        {
            ModifiedAssetEntry a = m_modified, b = other.m_modified;
            if (a == null || b == null)
                return a == b;
            return a.Sha1 == b.Sha1 && (a.Data == b.Data || a.Data != null && b.Data != null && a.Data.SequenceEqual(b.Data))
                && (m_objectData != null ? other.m_objectData != null && m_objectData.SequenceEqual(other.m_objectData) : a.DataObject == b.DataObject)
                && a.Kept == b.Kept && a.OriginalSize == b.OriginalSize
                && (a.ResMeta == b.ResMeta || a.ResMeta != null && b.ResMeta != null && a.ResMeta.SequenceEqual(b.ResMeta))
                && a.LogicalOffset == b.LogicalOffset && a.LogicalSize == b.LogicalSize && a.RangeStart == b.RangeStart && a.RangeEnd == b.RangeEnd && a.FirstMip == b.FirstMip
                && a.IsInline == b.IsInline && a.AddToChunkBundle == b.AddToChunkBundle && a.IsTransientModified == b.IsTransientModified && a.H32 == b.H32
                && a.UserData == b.UserData && a.DependentAssets.SequenceEqual(b.DependentAssets);
        }

        // the caller lists or unlists the file
        public void PutBack(int changes)
        {
            Entry.ClearModifications();
            // a new number, as this isn't the edit that came before it
            if (m_modified != null)
                m_modified.Changes = changes;
            Entry.ModifiedEntry = CopyOf(m_modified);
            if (m_objectData != null)
                Entry.ModifiedEntry.DataObject = ModifiedResource.Read(m_objectData);
            Replace(Entry.AddedBundles, m_addedBundles);
            Replace(Entry.RemBundles, m_removedBundles);
            Replace(Entry.LinkedAssets, m_linked);
            if (Entry is EbxAssetEntry && Entry.Type != m_type)
                Entry.Type = m_type;
            Entry.SetMoreState(m_more);
            if (Entry is ChunkAssetEntry chunk)
            {
                if (IsChanged)
                {
                    chunk.H32 = m_h32;
                    chunk.FirstMip = m_firstMip;
                }
                Replace(chunk.AddedSuperBundles, m_addedSuperBundles);
            }
        }

        public long SizeBeside(EntryState other)
        {
            long size = 500;
            if (m_modified?.Data != null && m_modified.Data != other.m_modified?.Data)
                size += m_modified.Data.Length;
            if (m_modified?.Kept?.Data != null && m_modified.Kept != other.m_modified?.Kept)
                size += m_modified.Kept.Data.Length;
            return size + (m_objectData?.Length ?? 0);
        }

        private static int[] Copy(List<int> list) => list.Count == 0 ? s_none : list.ToArray();

        private static void Replace<T>(List<T> list, T[] values)
        {
            if (list.SequenceEqual(values))
                return;
            list.Clear();
            list.AddRange(values);
        }

        private static ModifiedAssetEntry CopyOf(ModifiedAssetEntry from)
        {
            if (from == null)
                return null;
            return new ModifiedAssetEntry
            {
                Sha1 = from.Sha1,
                Data = from.Data,
                DataObject = from.DataObject,
                Kept = from.Kept,
                OriginalSize = from.OriginalSize,
                ResMeta = from.ResMeta,
                LogicalOffset = from.LogicalOffset,
                LogicalSize = from.LogicalSize,
                RangeStart = from.RangeStart,
                RangeEnd = from.RangeEnd,
                FirstMip = from.FirstMip,
                IsInline = from.IsInline,
                AddToChunkBundle = from.AddToChunkBundle,
                IsTransientModified = from.IsTransientModified,
                H32 = from.H32,
                Changes = from.Changes,
                DependentAssets = new List<Guid>(from.DependentAssets),
                UserData = from.UserData
            };
        }
    }
}
