using Frosty.Controls;
using Frosty.Core;
using FrostySdk.Interfaces;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;

namespace MeshSetPlugin
{
    // [Editor fix] everything still goes to the Log, and the warnings also go in one box after the import or export
    internal class MeshImportReport : ILogger
    {
        private const int MaxLines = 6;
        private const int MinLength = 100;
        private const int MaxLength = 240;

        private readonly ILogger m_logger;
        private readonly List<string> m_warnings = new List<string>();
        private readonly List<string> m_errors = new List<string>();

        public MeshImportReport(ILogger inLogger)
        {
            m_logger = inLogger;
        }

        public void Log(string text, params object[] vars)
        {
            m_logger.Log(text, vars);
        }

        public void LogWarning(string text, params object[] vars)
        {
            m_logger.LogWarning(text, vars);
            lock (m_warnings)
            {
                m_warnings.Add(string.Format(text, vars));
            }
        }

        public void LogError(string text, params object[] vars)
        {
            m_logger.LogError(text, vars);
            lock (m_warnings)
            {
                m_errors.Add(string.Format(text, vars));
            }
        }

        public void Clear()
        {
            m_warnings.Clear();
            m_errors.Clear();
        }

        public void Show()
        {
            if (m_errors.Count > 0)
            {
                FrostyMessageBox.Show(string.Join("\r\n\r\n", m_errors) + "\r\n\r\nThe Log has the details.", "Frosty Editor");
                return;
            }

            // [DAI fix] the 63 bone limit has its own boxes
            List<string> warnings = m_warnings.Where(w => !Regex.IsMatch(w, @"^LOD \d+: .+ uses \d+ bones")).ToList();
            if (warnings.Count == 0 || !Config.Get<bool>("MeshSetImportShowWarnings", true))
            {
                return;
            }

            bool dontShow = false;
            FrostyMessageBox.Show(WarningText(warnings), "Frosty Editor", MessageBoxButton.OK, ref dontShow);
            if (dontShow)
            {
                Config.Add("MeshSetImportShowWarnings", false);
                Config.Save();
            }
        }

        // an export only warns about the skeleton
        public void ShowExport()
        {
            if (m_warnings.Count == 0 || !Config.Get<bool>("MeshSetExportShowWarnings", true))
            {
                return;
            }

            bool dontShow = false;
            FrostyMessageBox.Show("The mesh was exported, with 1 thing to check. The Log has it too.\r\n\r\n- " + m_warnings[0], "Frosty Editor", MessageBoxButton.OK, ref dontShow);
            if (dontShow)
            {
                Config.Add("MeshSetExportShowWarnings", false);
                Config.Save();
            }
        }

        // a wrong skeleton does the most damage, so it comes first and in full, then the strand hair
        internal static string WarningText(List<string> warnings)
        {
            // asset names without their folders are enough here
            List<string> all = warnings.Select(w => Regex.Replace(w, @"(?:[\w.-]+/){2,}", "")).ToList();
            List<string> lines = all.Where(w => w.StartsWith("Skeleton:"))
                .Concat(all.Where(w => w.StartsWith("Strand Hair:")))
                .Concat(all.Where(w => !w.StartsWith("Skeleton:") && !w.StartsWith("Strand Hair:")).Select(Shorten)).ToList();

            string text = "The mesh was imported, with " + (lines.Count == 1 ? "1 thing" : lines.Count + " things") + " to check. The Log has the details.\r\n\r\n- "
                + string.Join("\r\n\r\n- ", lines.Take(MaxLines));
            return lines.Count <= MaxLines ? text : text + "\r\n\r\nAnd " + (lines.Count - MaxLines) + " more in the Log.";
        }

        // the first sentence, or more while they are short; the box doesn't scroll
        private static string Shorten(string text)
        {
            int brackets = 0;
            for (int i = 0; i < text.Length - 2 && i < MaxLength; i++)
            {
                if (text[i] == '(')
                {
                    brackets++;
                }
                else if (text[i] == ')')
                {
                    brackets--;
                }
                else if (i >= MinLength && brackets == 0 && text[i] == '.' && text[i + 1] == ' ' && char.IsUpper(text[i + 2]))
                {
                    return text.Substring(0, i + 1);
                }
            }
            return text.Length <= MaxLength ? text : text.Substring(0, MaxLength).TrimEnd() + "...";
        }
    }
}
