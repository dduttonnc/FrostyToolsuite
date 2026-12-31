using FrostySdk;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace FrostyEditor.Windows
{
    // [Fork] looks for installed games, as the Mod Manager does: the registry, the Steam libraries and the Epic launcher
    internal static class GameFinder
    {
        // profile and folder of each game
        public static Dictionary<string, string> Find()
        {
            Dictionary<string, string> found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey("SOFTWARE\\WOW6432Node"))
            {
                if (key != null)
                    LookInKey(key, found);
            }
            foreach (string folder in LauncherFolders())
                LookInFolder(folder, found);
            return found;
        }

        // one unreadable key or folder doesn't stop the whole scan
        private static void LookInKey(RegistryKey key, Dictionary<string, string> found)
        {
            foreach (string name in key.GetSubKeyNames())
            {
                try
                {
                    using (RegistryKey child = key.OpenSubKey(name))
                    {
                        if (child != null)
                            LookInKey(child, found);
                    }
                }
                catch (Exception)
                {
                }
            }

            if (key.GetValue("Install Dir") is string folder && folder.Length > 0)
                LookInFolder(folder, found);
        }

        private static void LookInFolder(string folder, Dictionary<string, string> found)
        {
            try
            {
                if (!Directory.Exists(folder))
                    return;
                foreach (string file in Directory.EnumerateFiles(folder, "*.exe"))
                {
                    string profile = Path.GetFileNameWithoutExtension(file);
                    // the 2008 Dead Space has the same exe name as the remake
                    if (!found.ContainsKey(profile) && ProfilesLibrary.HasProfile(profile) && File.Exists(Path.Combine(folder, "Data", "layout.toc")))
                        found.Add(profile, folder);
                }
            }
            catch (Exception e)
            {
                App.Logger.Log("Scan: couldn't look in {0} ({1})", folder, e.Message);
            }
        }

        private static List<string> LauncherFolders()
        {
            List<string> folders = new List<string>();
            foreach (string library in SteamLibraries())
            {
                try
                {
                    string common = Path.Combine(library, "steamapps", "common");
                    if (Directory.Exists(common))
                        folders.AddRange(Directory.EnumerateDirectories(common));
                }
                catch (Exception e)
                {
                    App.Logger.Log("Scan: couldn't read the Steam library {0} ({1})", library, e.Message);
                }
            }

            try
            {
                string manifests = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
                if (Directory.Exists(manifests))
                {
                    foreach (string item in Directory.EnumerateFiles(manifests, "*.item"))
                    {
                        try
                        {
                            string location = JObject.Parse(File.ReadAllText(item))["InstallLocation"]?.ToString();
                            if (!string.IsNullOrEmpty(location))
                                folders.Add(location);
                        }
                        catch (Exception e)
                        {
                            App.Logger.Log("Scan: couldn't read the Epic manifest {0} ({1})", Path.GetFileName(item), e.Message);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                App.Logger.Log("Scan: couldn't read the Epic manifests ({0})", e.Message);
            }
            return folders;
        }

        private static IEnumerable<string> SteamLibraries()
        {
            List<string> libraries = new List<string>();
            // [Linux fix] under Proton the registry only knows Proton's own Steam folder, not the real libraries
            if (WineSupport.IsWine)
                libraries.AddRange(WineSupport.SteamLibraries());

            try
            {
                string steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (string.IsNullOrEmpty(steam))
                    steam = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
                if (!string.IsNullOrEmpty(steam))
                {
                    steam = steam.Replace('/', '\\');
                    libraries.Add(steam);

                    // newer files list each library as "path", older ones as "1", "2"...
                    string list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(list))
                        libraries.AddRange(Regex.Matches(File.ReadAllText(list), "\"(?:path|\\d+)\"\\s+\"([A-Za-z]:\\\\[^\"]*)\"").Cast<Match>().Select(match => match.Groups[1].Value.Replace("\\\\", "\\")));
                }
            }
            catch (Exception e)
            {
                App.Logger.Log("Scan: couldn't read the Steam library list ({0})", e.Message);
            }
            return libraries.Distinct(StringComparer.OrdinalIgnoreCase);
        }
    }
}
