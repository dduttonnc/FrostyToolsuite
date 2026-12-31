using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace FrostyEditor.Windows
{
    // [Fork] looks through all assets for Find Anything, on a thread of its own. What it goes through is a copy, so the Editor can add and remove assets meanwhile
    public class AssetFinder
    {
        public class Result
        {
            public List<AssetEntry> Assets = new List<AssetEntry>();
            public List<AssetEntry> Files = new List<AssetEntry>();
            public List<string> Folders = new List<string>();
            public int AssetCount, FileCount;
        }

        private const int MostAssets = 9, MostFiles = 4, MostFolders = 3;
        private readonly AssetEntry[] assets, files;
        private readonly string[] folders;
        private readonly HashSet<AssetEntry> changed;

        public AssetFinder(IEnumerable<AssetEntry> assets, IEnumerable<AssetEntry> files, IEnumerable<string> folders)
        {
            this.assets = assets.ToArray();
            this.files = files.ToArray();
            this.folders = folders.ToArray();
            changed = new HashSet<AssetEntry>(this.assets.Concat(this.files).Where(entry => entry.IsModified));
        }

        // a GUID alone finds its asset, also with the part of the object behind it
        public static string Read(string text)
        {
            text = text.Trim();
            return Guid.TryParse(text.Split('/')[0], out Guid id) ? "id:" + id : text;
        }

        public Result Find(string text, Func<AssetEntry, bool> matches, CancellationToken stop)
        {
            string[] words = FindWords.OfNames(text);
            Result result = new Result();
            result.AssetCount = Collect(assets, matches, words, MostAssets, result.Assets, stop);
            result.FileCount = Collect(files, matches, words, MostFiles, result.Files, stop);
            if (words.Length > 0 && words.Length == FindWords.Split(text).Length)
                result.Folders = FindFolders(words, stop);
            return result;
        }

        private int Collect(AssetEntry[] from, Func<AssetEntry, bool> matches, string[] words, int most, List<AssetEntry> best, CancellationToken stop)
        {
            string whole = string.Join("_", words);
            List<int> ranks = new List<int>();
            int count = 0;
            for (int i = 0; i < from.Length; i++)
            {
                if ((i & 1023) == 0)
                    stop.ThrowIfCancellationRequested();
                AssetEntry entry = from[i];
                if (entry.Name == null || !matches(entry))
                    continue;
                count++;

                string name = entry.Filename;
                int rank = RankOf(entry, name, words, whole);
                int at = best.Count;
                while (at > 0 && IsBefore(rank, name, ranks[at - 1], best[at - 1].Filename))
                    at--;
                if (at >= most)
                    continue;
                best.Insert(at, entry);
                ranks.Insert(at, rank);
                if (best.Count > most)
                {
                    best.RemoveAt(most);
                    ranks.RemoveAt(most);
                }
            }
            return count;
        }

        // the smaller the better. How well the name fits comes first, then what the project changes, then meshes, then textures
        private int RankOf(AssetEntry entry, string name, string[] words, string whole)
        {
            int rank = 0;
            if (words.Length > 0 && (name.Equals(whole, StringComparison.OrdinalIgnoreCase) || entry.Name.Equals(words[0], StringComparison.OrdinalIgnoreCase)))
                rank = -1;
            foreach (string word in words)
                rank += FindWords.Place(name, word) ?? 4;
            string type = entry.Type ?? "";
            return rank * 8 + (changed.Contains(entry) ? 0 : 4) + (type.EndsWith("MeshAsset") ? 0 : type == "TextureAsset" ? 1 : 2);
        }

        private static bool IsBefore(int rank, string name, int otherRank, string other)
        {
            if (rank != otherRank)
                return rank < otherRank;
            if (name.Length != other.Length)
                return name.Length < other.Length;
            return string.CompareOrdinal(name, other) < 0;
        }

        // one of the words has to be in the folder's own name, else everything below it would be there too
        private List<string> FindFolders(string[] words, CancellationToken stop)
        {
            List<KeyValuePair<int, string>> found = new List<KeyValuePair<int, string>>();
            foreach (string folder in folders)
            {
                if (words.Any(word => folder.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0))
                    continue;
                string name = folder.Substring(folder.LastIndexOf('/') + 1);
                int[] places = words.Select(word => FindWords.Place(name, word) ?? 4).ToArray();
                if (places.All(place => place == 4))
                    continue;
                bool isWhole = name.Equals(string.Join("_", words), StringComparison.OrdinalIgnoreCase);
                found.Add(new KeyValuePair<int, string>(isWhole ? -1 : places.Sum(), folder));
            }
            stop.ThrowIfCancellationRequested();
            return found.OrderBy(folder => folder.Key).ThenBy(folder => folder.Value.Length).ThenBy(folder => folder.Value, StringComparer.OrdinalIgnoreCase).Take(MostFolders).Select(folder => folder.Value).ToList();
        }
    }
}
