using System;
using System.Collections.Generic;
using System.Linq;

namespace Frosty.Core.Controls
{
    // [Fork] what was searched for since the Editor started, newest first. Each place with a search box has its own list
    public static class LastSearches
    {
        private const int Most = 10;
        private static readonly Dictionary<string, List<string>> kept = new Dictionary<string, List<string>>();

        public static void Keep(string place, string text)
        {
            text = (text ?? "").Trim();
            if (text.Length < 2 || IsHalfTyped(text))
                return;
            if (!kept.TryGetValue(place, out List<string> list))
                kept.Add(place, list = new List<string>());
            list.RemoveAll(other => other.Equals(text, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, text);
            if (list.Count > Most)
                list.RemoveAt(Most);
        }

        // "stone type:" or "stone AND" on the way to more
        public static bool IsHalfTyped(string text) => text.EndsWith(":") || new[] { " AND", " OR", " NOT" }.Any(word => text.EndsWith(word, StringComparison.OrdinalIgnoreCase));

        // without what is in the box already
        public static List<string> Of(string place, string now = "")
        {
            return kept.TryGetValue(place, out List<string> list) ? list.Where(text => !text.Equals(now.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() : new List<string>();
        }
    }
}
