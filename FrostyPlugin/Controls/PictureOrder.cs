using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Frosty.Core.Controls
{
    // [Fork] what the picture of an asset is for. It also takes down which other assets went into it, so that it's made again after one of them changes
    public class PictureOrder
    {
        private readonly List<AssetEntry> sources = new List<AssetEntry>();
        private readonly List<int> states = new List<int>();

        // the longer side in pixels
        public int Size { get; }

        // for a texture that goes on a model
        public bool WithAlpha { get; }

        internal IReadOnlyList<AssetEntry> Sources => sources;

        // 0 while all sources are as the game has them
        internal int State { get; private set; }

        // false once one of the sources was changed after it was read
        public bool IsCurrent => State == StateOf(sources);

        public PictureOrder(int size, bool withAlpha = false)
        {
            Size = size;
            WithAlpha = withAlpha;
        }

        public bool Has(AssetEntry entry) => sources.Contains(entry);

        // call it before the asset is read
        public void Uses(AssetEntry entry)
        {
            if (entry != null)
                Add(entry, StateOf(entry));
        }

        // for a picture that is made with the one of another asset, with the states from when that one was read
        public void Uses(PictureOrder other)
        {
            for (int i = 0; i < other.sources.Count; i++)
                Add(other.sources[i], other.states[i]);
        }

        private void Add(AssetEntry entry, int state)
        {
            int known = sources.IndexOf(entry);
            // changed between two reads, so the picture is a mix and never counts as current
            if (known < 0 || states[known] != state)
                State = Join(State, state);
            if (known < 0)
            {
                sources.Add(entry);
                states.Add(state);
            }
        }

        public static int StateOf(IEnumerable<AssetEntry> entries)
        {
            int state = 0;
            foreach (AssetEntry entry in entries)
                state = Join(state, StateOf(entry));
            return state;
        }

        private static int Join(int state, int next) => state == 0 && next == 0 ? 0 : state * 31 + next | 1;

        // another number after an import, 0 for what the game has
        internal static int StateOf(AssetEntry entry, int depth = 0)
        {
            int state = 0;
            if (depth <= 3 && (entry.IsModified || entry.IsAdded))
            {
                ModifiedAssetEntry change = entry.ModifiedEntry;
                state = (RuntimeHelpers.GetHashCode(change) * 31 + RuntimeHelpers.GetHashCode(change?.Data)) * 31 + (change?.Changes ?? 0);
                foreach (AssetEntry linked in entry.LinkedAssets)
                    state = state * 31 + StateOf(linked, depth + 1);
                state |= 1;
            }
            // the Chunk/Res Editor and some mods change the resource without a link to it
            if (depth == 0 && entry is EbxAssetEntry && App.AssetManager.GetResEntry(entry.Name) is ResAssetEntry res && res.IsModified)
                state = Join(state, StateOf(res, 1));
            return state;
        }
    }
}
