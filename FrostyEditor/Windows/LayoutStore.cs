using FrostyEditor.Docking;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace FrostyEditor.Windows
{
    // [Fork] arrangements of the Unreal layout's panels: the built-in ones, the ones saved under a name, and the last one per set of monitors
    public class LayoutStore
    {
        public const string DefaultName = "Default";
        public static readonly string[] BuiltIn = { DefaultName, "Meshes and Textures", "Data and Properties", "Big View, Browser in the Drawer", "Like the Classic Editor" };

        // what each of them is for, shown beside its name
        public static readonly string[] About =
        {
            "Assets below, Parts on the left, Details on the right",
            "A bigger view, Parts under Details",
            "Assets on the left, a wide Details panel",
            "Ctrl+Space slides the assets up",
            "Assets on the left, Log below"
        };

        private static string FilePath => Path.Combine(Frosty.Core.App.GlobalSettingsPath, "editor_layouts.json");

        private JObject data = new JObject();
        private bool isUnreadable, isUnsaved;

        public LayoutStore()
        {
            Read(true);
        }

        // also before every change, since a second Editor writes to the same file
        private void Read(bool isStart)
        {
            if (isUnsaved)
                return;
            try
            {
                if (File.Exists(FilePath))
                    data = JObject.Parse(File.ReadAllText(FilePath));
                isUnreadable = false;
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                isUnreadable = true;
                if (isStart)
                    App.Logger?.LogWarning("The saved panel layouts can't be read, so the default one is used: {0}", ex.Message);
            }
        }

        private JObject Section(string name)
        {
            if (!(data[name] is JObject section))
                data[name] = section = new JObject();
            return section;
        }

        public IEnumerable<string> SavedNames => Section("saved").Properties().Select(property => property.Name).OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase);

        public JObject GetSaved(string name) => Section("saved")[name] as JObject;

        public void SetSaved(string name, JObject layout)
        {
            Read(false);
            if (layout == null)
                Section("saved").Remove(name);
            else
                Section("saved")[name] = layout.DeepClone();
            Write();
        }

        // how the panels were left with the monitors that are connected now
        public JObject GetLast() => Section("last")[DockScreen.Arrangement] as JObject;

        // the same with the monitors from before
        public JObject GetNewest()
        {
            JObject last = Section("last");
            return last[(string)data["newest"] ?? ""] as JObject ?? last.Properties().LastOrDefault()?.Value as JObject;
        }

        public void SetLast(string name, JObject layout)
        {
            Read(false);
            JObject last = (JObject)layout.DeepClone();
            last["name"] = name;
            Section("last")[DockScreen.Arrangement] = last;
            data["newest"] = DockScreen.Arrangement;
            Write();
        }

        private void Write()
        {
            isUnsaved = true;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                if (isUnreadable && File.Exists(FilePath))
                    File.Copy(FilePath, FilePath + ".bak", true);
                string temporary = FilePath + ".tmp";
                File.WriteAllText(temporary, data.ToString(Formatting.Indented));
                if (File.Exists(FilePath))
                    File.Replace(temporary, FilePath, null);
                else
                    File.Move(temporary, FilePath);
                isUnreadable = isUnsaved = false;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                App.Logger?.LogWarning("The panel layout can't be saved: {0}", ex.Message);
            }
        }

        // drawn for 2560 by 1440 and fitted to the window
        public static JObject Build(string name, Size area)
        {
            double wide = Math.Max(0.62, Math.Min(1.35, area.Width / 2560)), high = Math.Max(0.62, Math.Min(1.35, area.Height / 1330));
            double left = Math.Round(330 * wide), right = Math.Round(560 * wide), bottom = Math.Max(364, Math.Round(440 * high)), rest = Math.Max(300, area.Width - right);

            JObject docs = Tabs(100, DockNode.Documents);
            JObject main;
            bool hasDrawer = false;
            switch (name)
            {
                case "Meshes and Textures":
                    main = Split("rows", 100,
                        Split("columns", 900, docs, Split("rows", right, Tabs(620, "details", "scene"), Tabs(380, "parts", "variations"))),
                        Split("columns", bottom, Tabs(rest, "cb"), Tabs(right, "refs", "bundles", "changes", "log", "bookmarks")));
                    break;
                case "Data and Properties":
                    main = Split("columns", 100,
                        Tabs(Math.Round(560 * wide), "cb"),
                        Split("rows", 900, docs, Tabs(Math.Round(300 * high), "refs", "bundles", "changes", "log", "bookmarks")),
                        Split("rows", Math.Round(640 * wide), Tabs(700, "details", "scene"), Tabs(300, "parts", "variations")));
                    break;
                case "Big View, Browser in the Drawer":
                    main = Split("columns", 100,
                        Split("rows", left, Tabs(430, "parts"), Tabs(570, "variations")),
                        docs,
                        Split("rows", right, Tabs(620, "details", "scene"), Tabs(380, "refs", "bundles", "changes", "log", "bookmarks", "cb")));
                    hasDrawer = true;
                    break;
                case "Like the Classic Editor":
                    main = Split("columns", 100,
                        Tabs(Math.Round(480 * wide), "cb"),
                        Split("rows", 900,
                            Split("columns", 900, docs, Tabs(Math.Round(640 * wide), "details", "variations", "parts", "scene")),
                            Tabs(Math.Round(300 * high), "log", "bookmarks", "changes", "bundles", "refs")));
                    break;
                default:
                    main = Split("rows", 100,
                        Split("columns", 900, Split("rows", left, Tabs(430, "parts"), Tabs(570, "variations")), docs, Tabs(right, "details", "scene")),
                        Split("columns", bottom, Tabs(rest, "cb"), Tabs(right, "refs", "bundles", "changes", "log", "bookmarks")));
                    break;
            }
            return new JObject { ["main"] = main, ["closed"] = hasDrawer ? new JArray("cb") : new JArray(), ["drawer"] = hasDrawer, ["windows"] = new JArray(), ["apart"] = false };
        }

        private static JObject Tabs(double size, params string[] ids) => new JObject { ["tabs"] = new JArray(ids), ["open"] = ids[0], ["size"] = size };

        private static JObject Split(string direction, double size, params JObject[] items) => new JObject { ["split"] = direction, ["items"] = new JArray(items), ["size"] = size };

        // every panel in its own window, from left to right: find an asset, open it, change it. The main monitor looks the same with any number of others,
        // which have what helps with that and what is often empty. Places are parts of a monitor: left, top, width, height
        public static IEnumerable<KeyValuePair<string[], Int32Rect>> Spread(List<System.Drawing.Rectangle> screens, int barHeight, double scale)
        {
            double bar = Math.Min(0.2, barHeight / (double)screens[0].Height), below = 1 - bar;
            // on a small monitor they need more than their usual share
            double find = Math.Max(0.24, Math.Min(0.3, 420 * scale / screens[0].Width)), change = Math.Max(0.24, Math.Min(0.28, 400 * scale / screens[0].Width));

            KeyValuePair<string[], Int32Rect> At(int monitor, double x, double y, double width, double height, params string[] ids)
            {
                System.Drawing.Rectangle area = screens[monitor];
                const int gap = 4;
                int left = area.X + (int)Math.Round(area.Width * x) + gap, top = area.Y + (int)Math.Round(area.Height * y) + gap;
                int right = area.X + (int)Math.Round(area.Width * (x + width)) - gap, bottom = area.Y + (int)Math.Round(area.Height * (y + height)) - gap;
                return new KeyValuePair<string[], Int32Rect>(ids, new Int32Rect(left, top, right - left, bottom - top));
            }

            yield return At(0, 0, bar, find, below, "cb");
            // Details is empty for assets without a viewer, Bundles isn't
            if (screens.Count == 1)
            {
                double low = Math.Max(below * 0.25, Math.Min(below * 0.36, 230 * scale / screens[0].Height)), high = below - low;
                yield return At(0, find, bar, 1 - find - change, high, DockNode.Documents);
                yield return At(0, 1 - change, bar, change, high, "details", "parts", "variations", "scene", "bundles");
                yield return At(0, find, bar + high, 1 - find, low, "refs", "changes", "log", "bookmarks");
                yield break;
            }

            yield return At(0, find, bar, 1 - find - change, below, DockNode.Documents);
            yield return At(0, 1 - change, bar, change, below, "details", "bundles");
            bool hasThird = screens.Count > 2;
            double rows = hasThird ? 1 : 0.62;
            yield return At(1, 0, 0, 0.31, 1, "refs", "changes");
            yield return At(1, 0.31, 0, 0.23, rows, "parts");
            yield return At(1, 0.54, 0, 0.23, rows, "variations");
            yield return At(1, 0.77, 0, 0.23, rows, "scene");
            yield return hasThird ? At(2, 0, 0, 0.66, 1, "log") : At(1, 0.31, rows, 0.46, 1 - rows, "log");
            yield return hasThird ? At(2, 0.66, 0, 0.34, 1, "bookmarks") : At(1, 0.77, rows, 0.23, 1 - rows, "bookmarks");
        }
    }
}
