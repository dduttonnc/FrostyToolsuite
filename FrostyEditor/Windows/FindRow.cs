using Frosty.Core.Controls;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace FrostyEditor.Windows
{
    // [Fork] one result of Find Anything, or the title of a group
    public class FindRow
    {
        public string Text { get; set; }
        public string Note { get; set; } = "";
        public string Keys { get; set; } = "";
        public string Tip { get; set; }
        public string Icon { get; set; }
        public Brush Color { get; set; }
        public ImageSource Picture { get; set; }
        public AssetEntry Entry { get; set; }
        public bool IsTitle { get; set; }

        // found by these words too, though the row doesn't show them
        public string More { get; set; } = "";

        // the name under which the recent ones are kept, null for a row that isn't worth it
        public string Key { get; set; }

        // a last search, which goes back into the box
        public string Search { get; set; }

        public Action Run { get; set; }
        public Action Locate { get; set; }

        public static FindRow Title(string text) => new FindRow { Text = text, IsTitle = true };

        public static FindRow Of(AssetEntry entry, Action run, Action locate)
        {
            return new FindRow { Text = entry.Filename, Note = entry.Path, Keys = AssetKind.Of(entry.Type).Name, Entry = entry, Tip = entry.Name, Key = "asset:" + entry.Name, Run = run, Locate = locate };
        }

        // the smaller the better, null when a word is missing
        public int? Rank(string[] words)
        {
            int rank = 0;
            foreach (string word in words)
            {
                int? own = FindWords.Place(Text, word);
                if (own != null)
                    rank += own.Value;
                else if (FindWords.Place(Note, word) != null)
                    rank += 4;
                else if (FindWords.Place(More, word) != null)
                    rank += 12;
                else
                    return null;
            }
            return rank;
        }
    }

    public class FindGroup
    {
        public string Name { get; }
        public int Most { get; }
        public List<FindRow> Rows { get; } = new List<FindRow>();

        public FindGroup(string name, int most)
        {
            Name = name;
            Most = most;
        }

        public IEnumerable<FindRow> Find(string[] words)
        {
            return Rows.Select(row => new { row, rank = row.Rank(words) }).Where(found => found.rank != null).OrderBy(found => found.rank).Select(found => found.row).Take(Most);
        }
    }

    public static class FindWords
    {
        private static readonly string[] Between = { "AND", "OR", "NOT" };
        private static readonly string[] InName = { "contains", "startswith", "endswith" };

        // 0 at the start of the text, 1 at the start of a word, 2 inside of one
        public static int? Place(string text, string word)
        {
            int at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (at <= 0)
                return at < 0 ? (int?)null : 0;
            for (; at > 0; at = text.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase))
            {
                if (!char.IsLetterOrDigit(text[at - 1]))
                    return 1;
            }
            return 2;
        }

        public static string[] Split(string text) => text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        // the ones of a search in the Content Browser's way that are part of a name
        public static string[] OfNames(string text)
        {
            List<string> found = new List<string>();
            string[] words = Split(text);
            for (int i = 0; i < words.Length; i++)
            {
                string[] parts = words[i].Split(new[] { ':' }, 2);
                bool isNot = i > 0 && words[i - 1].Equals("NOT", StringComparison.OrdinalIgnoreCase);
                if (isNot || Between.Contains(words[i], StringComparer.OrdinalIgnoreCase) || (parts.Length > 1 && !InName.Contains(parts[0], StringComparer.OrdinalIgnoreCase)))
                    continue;
                if (parts[parts.Length - 1] != "")
                    found.Add(parts[parts.Length - 1]);
            }
            return found.ToArray();
        }
    }

    // [Fork] a text with the searched words in it marked
    public class FindText : TextBlock
    {
        public static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(string), typeof(FindText), new PropertyMetadata("", (o, e) => ((FindText)o).Mark()));
        public string Shown { get => (string)GetValue(ShownProperty); set => SetValue(ShownProperty, value); }

        public static readonly DependencyProperty WordsProperty = DependencyProperty.Register("Words", typeof(IReadOnlyList<string>), typeof(FindText), new PropertyMetadata(null, (o, e) => ((FindText)o).Mark()));
        public IReadOnlyList<string> Words { get => (IReadOnlyList<string>)GetValue(WordsProperty); set => SetValue(WordsProperty, value); }

        private void Mark()
        {
            string text = Shown ?? "";
            bool[] marked = new bool[text.Length];
            foreach (string word in Words ?? new string[0])
            {
                for (int at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(word, at + word.Length, StringComparison.OrdinalIgnoreCase))
                {
                    for (int i = at; i < at + word.Length; i++)
                        marked[i] = true;
                }
            }

            Inlines.Clear();
            for (int from = 0, to; from < text.Length; from = to)
            {
                for (to = from + 1; to < text.Length && marked[to] == marked[from]; to++) { }
                Run run = new Run(text.Substring(from, to - from));
                if (marked[from])
                    run.FontWeight = FontWeights.Bold;
                Inlines.Add(run);
            }
        }
    }
}
