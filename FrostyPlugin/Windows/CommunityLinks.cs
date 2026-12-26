using Frosty.Controls;
using FrostySdk;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Frosty.Core.Windows
{
    // [Fork] Help > Resources: links that modding communities keep for their game, one text file each in CommunityLinks
    public class CommunityLinks
    {
        private class Link
        {
            public string Title;
            public string Url;
            public string Section;
        }

        private const string FolderName = "CommunityLinks";
        private const int MaxFileSize = 64 * 1024;
        private const int MaxLinks = 100;
        private const int MaxTitle = 80;
        private const int MaxUrl = 500;
        private const int MaxLogged = 10;

        private readonly string m_file;
        private readonly List<string> m_games = new List<string>();
        private readonly List<Link> m_links = new List<Link>();
        private string m_community;

        private CommunityLinks(string path)
        {
            m_file = Path.GetFileName(path);
            m_community = Path.GetFileNameWithoutExtension(path);
        }

        // fills the menu with the loaded game's links; false when there are none
        public static bool FillMenu(MenuItem menu, double itemHeight = double.NaN)
        {
            menu.Items.Clear();
            foreach (CommunityLinks file in ForLoadedGame())
            {
                if (menu.Items.Count > 0)
                {
                    menu.Items.Add(new Separator());
                }
                menu.Items.Add(GuideWindow.SectionLabel(file.m_community, itemHeight));

                Dictionary<string, MenuItem> sections = new Dictionary<string, MenuItem>(StringComparer.OrdinalIgnoreCase);
                foreach (Link link in file.m_links)
                {
                    MenuItem parent = menu;
                    if (link.Section != null && !sections.TryGetValue(link.Section, out parent))
                    {
                        parent = new MenuItem { Header = MenuText(link.Section), Height = itemHeight };
                        sections.Add(link.Section, parent);
                        menu.Items.Add(parent);
                    }

                    Link opened = link;
                    CommunityLinks source = file;
                    MenuItem item = new MenuItem { Header = MenuText(link.Title), Height = itemHeight };
                    item.Click += (s, e) => source.Open(opened);
                    parent.Items.Add(item);
                }
            }
            return menu.Items.Count > 0;
        }

        private static List<CommunityLinks> ForLoadedGame()
        {
            List<CommunityLinks> found = new List<CommunityLinks>();
            try
            {
                string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FolderName);
                if (!Directory.Exists(folder))
                {
                    return found;
                }

                HashSet<string> loaded = GameKeys(ProfilesLibrary.ProfileName);
                foreach (string path in Directory.GetFiles(folder).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    // a name with an underscore is the example, or a file someone switched off
                    if (Path.GetFileName(path).StartsWith("_", StringComparison.Ordinal) || !Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    CommunityLinks file = new CommunityLinks(path);
                    try
                    {
                        if (file.Read(path, loaded))
                        {
                            found.Add(file);
                        }
                    }
                    catch (Exception ex)
                    {
                        App.Logger.LogWarning("Couldn't read {0} ({1})", file.m_file, ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                App.Logger.LogWarning("Couldn't read the {0} folder ({1})", FolderName, ex.Message);
            }
            return found;
        }

        // the names a file can use for a game: Frosty's own name for it or the full title, without spaces, symbols and capitals
        private static HashSet<string> GameKeys(string profile)
        {
            return new HashSet<string> { GameKey(profile), GameKey(ProfilesLibrary.FindDisplayName(profile)) };
        }

        private static string GameKey(string name)
        {
            return new string((name ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }

        private bool Read(string path, HashSet<string> loaded)
        {
            if (new FileInfo(path).Length > MaxFileSize)
            {
                App.Logger.LogWarning("{0} was skipped: a links file can't be bigger than {1} KB", m_file, MaxFileSize / 1024);
                return false;
            }

            string[] lines = ReadText(path).Replace("\r\n", "\n").Split('\r', '\n');
            List<string> problems = new List<string>();
            string section = null;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = Clean(lines[i]);
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                string value;
                if (TryField(line, "Game", out value))
                {
                    m_games.Add(value);
                }
                else if (TryField(line, "Community", out value))
                {
                    m_community = value.Length > 0 ? Shorten(value) : m_community;
                }
                else if (!line.Contains("|") && line[0] == '[' && line[line.Length - 1] == ']')
                {
                    section = Shorten(line.Substring(1, line.Length - 2).Trim());
                    section = section.Length > 0 ? section : null;
                }
                else
                {
                    string problem = AddLink(line, section);
                    if (problem != null)
                    {
                        problems.Add(string.Format("{0}, line {1} was skipped: {2}", m_file, i + 1, problem));
                    }
                }
            }

            HashSet<string> known = new HashSet<string>(ProfilesLibrary.ProfileKeys.SelectMany(GameKeys));
            foreach (string game in m_games.Where(g => !known.Contains(GameKey(g))).Take(MaxLogged))
            {
                App.Logger.LogWarning("{0}: Frosty has no game called '{1}'", m_file, game);
            }
            if (m_games.Count == 0)
            {
                App.Logger.LogWarning("{0} was skipped: it has no 'Game:' line", m_file);
            }
            if (!m_games.Any(g => loaded.Contains(GameKey(g))))
            {
                return false;
            }

            foreach (string problem in problems.Take(MaxLogged))
            {
                App.Logger.LogWarning("{0}", problem);
            }
            if (problems.Count > MaxLogged)
            {
                App.Logger.LogWarning("{0}: {1} more lines were skipped", m_file, problems.Count - MaxLogged);
            }
            return m_links.Count > 0;
        }

        // older versions of Notepad don't save as UTF-8
        private static string ReadText(string path)
        {
            try
            {
                return File.ReadAllText(path, new UTF8Encoding(false, true));
            }
            catch (DecoderFallbackException)
            {
                return File.ReadAllText(path, Encoding.Default);
            }
        }

        // "name: value", but not a link whose title starts that way
        private static bool TryField(string line, string name, out string value)
        {
            int colon = line.IndexOf(':');
            bool found = colon > 0 && !line.Contains("://") && line.Substring(0, colon).Trim().Equals(name, StringComparison.OrdinalIgnoreCase);
            value = found ? line.Substring(colon + 1).Trim() : null;
            return found;
        }

        // "Title | https://address"; returns what is wrong with the line, or null
        private string AddLink(string line, string section)
        {
            int split = line.LastIndexOf('|');
            if (split < 0)
            {
                return "a link needs a name, a | and an address";
            }

            string title = Shorten(line.Substring(0, split).Trim());
            if (title.Length == 0)
            {
                return "the link has no name";
            }

            string url = SafeUrl(line.Substring(split + 1).Trim());
            if (url == null)
            {
                return "the address has to be a normal web address that starts with https://, without spaces and up to " + MaxUrl + " characters";
            }

            if (m_links.Count >= MaxLinks)
            {
                return "a file can have " + MaxLinks + " links at most";
            }

            m_links.Add(new Link { Title = title, Url = url, Section = section });
            return null;
        }

        // the address in plain ASCII, exactly as it is shown and opened, or null when it isn't an ordinary https page
        private static string SafeUrl(string text)
        {
            Uri uri;
            if (text.Any(char.IsWhiteSpace) || text.Contains("\\") || !TryPageUri(text, out uri))
            {
                return null;
            }

            try
            {
                // IdnHost spells look-alike letters out as xn--, and throws on a name it can't
                string url = "https://" + uri.IdnHost.ToLowerInvariant() + uri.PathAndQuery + uri.Fragment;
                return url.Length <= MaxUrl && url.All(c => c > ' ' && c < 127 && c != '"') && TryPageUri(url, out uri) ? url : null;
            }
            catch (UriFormatException)
            {
                return null;
            }
        }

        private static bool TryPageUri(string text, out Uri uri)
        {
            // a name before an @ makes an address look like another site's
            return Uri.TryCreate(text, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps
                && uri.UserInfo.Length == 0 && uri.IsDefaultPort && uri.HostNameType == UriHostNameType.Dns
                && uri.Host.Contains(".") && !uri.Host.EndsWith(".", StringComparison.Ordinal);
        }

        // without control characters, line breaks and the invisible ones that turn text around
        private static string Clean(string text)
        {
            return new string(text.Where(c => c == '\t' || !IsHidden(c)).ToArray()).Trim();
        }

        private static bool IsHidden(char c)
        {
            UnicodeCategory category = char.GetUnicodeCategory(c);
            return category == UnicodeCategory.Control || category == UnicodeCategory.Format
                || category == UnicodeCategory.LineSeparator || category == UnicodeCategory.ParagraphSeparator;
        }

        private static string Shorten(string text)
        {
            return text.Length > MaxTitle ? text.Substring(0, MaxTitle - 3).TrimEnd() + "..." : text;
        }

        // a single _ in a menu marks the shortcut letter
        private static string MenuText(string text)
        {
            return text.Replace("_", "__");
        }

        private void Open(Link link)
        {
            StringBuilder text = new StringBuilder();
            text.Append("Open this page in your browser?\r\n\r\n");
            text.Append(link.Url);
            text.Append("\r\n\r\nThis link comes from ").Append(m_community).Append(" (").Append(m_file).Append("), not from Frosty. Only open it if you trust the site.");
            if (FrostyMessageBox.Show(text.ToString(), link.Title, MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                GuideWindow.OpenUrl(link.Url);
            }
        }
    }
}
