using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Frosty.Controls;
using Frosty.Core;

namespace FrostyEditor
{
    // [Fork] old plugins that clash with a feature the Editor now has itself
    internal static class ReplacedPlugins
    {
        // assembly or file name, and what to use instead
        private static readonly Dictionary<string, string> s_replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ProjectMerger", "Importing projects is now built in: File > Import Project..." },
            { "FrostyProjectMerger", "Importing projects is now built in: File > Import Project..." },
            { "EbxXmlImportPlugin", "XML import is now built in: right-click an asset > Import, then pick the file type XML File (from Export)" },
        };

        private static readonly SortedDictionary<string, string> s_skipped = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static bool Skip(string path)
        {
            if (!s_replacements.TryGetValue(Path.GetFileNameWithoutExtension(path), out string replacement)
                && !s_replacements.TryGetValue(GetAssemblyName(path), out replacement))
                return false;

            string fileName = Path.GetFileName(path);
            s_skipped[fileName] = replacement;
            App.Logger.LogWarning("{0} wasn't loaded. {1}", fileName, replacement);
            return true;
        }

        // the box shows once for each plugin, the log says it at every start
        public static void ShowMessage()
        {
            string[] shown = Config.Get("ReplacedPluginsShown", "").Split('|');
            if (s_skipped.Keys.All(name => shown.Contains(name, StringComparer.OrdinalIgnoreCase)))
                return;

            Config.Add("ReplacedPluginsShown", string.Join("|", shown.Union(s_skipped.Keys, StringComparer.OrdinalIgnoreCase).Where(name => name != "")));
            try
            {
                Config.Save();
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Could not save the settings: {0}", e.Message);
            }

            string list = string.Join("\n\n", s_skipped.Select(plugin => $"{plugin.Key} wasn't loaded.\n{plugin.Value}"));
            FrostyMessageBox.Show($"{list}\n\nNothing was deleted. You can take the file out of the Plugins folder.", "Universal Frosty Editor");
        }

        private static string GetAssemblyName(string path)
        {
            try
            {
                return AssemblyName.GetAssemblyName(path).Name;
            }
            catch (Exception)
            {
                return "";
            }
        }
    }
}
