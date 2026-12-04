using FrostySdk;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace FrostyModManager
{
    // [DAI fix] mods made for another game: say which game, and move strays found in this game's Mods folder
    public static class WrongGameMods
    {
        public static string Error(string modProfile)
        {
            string game = GameNames.Short(modProfile);
            string current = GameNames.Short(ProfilesLibrary.ProfileName);
            if (string.IsNullOrEmpty(modProfile) || !ProfilesLibrary.HasProfile(modProfile))
                return $"Not installed: this mod is for another game ({game}), not {current}.";
            if (Windows.PrelaunchWindow2.IsNotSupported(modProfile))
                return $"Not installed: this mod is for {game}, not {current}. Frosty doesn't support {game}.";

            return $"Not installed: this mod is for {game}, not {current}. Open {game} in Frosty and add it there.";
        }

        public static string DaiModError()
            => $"Not installed: .daimod files are for {GameNames.Short("DragonAgeInquisition")}, not {GameNames.Short(ProfilesLibrary.ProfileName)}. Open {GameNames.Short("DragonAgeInquisition")} in Frosty and add it there.";

        // returns the message to show, or null when nothing was found
        public static string MoveToOwnGame(DirectoryInfo modsDir, IEnumerable<KeyValuePair<string, string>> found)
        {
            List<string> moved = new List<string>();
            List<string> left = new List<string>();
            List<string> setUp = Frosty.Core.Config.GameProfiles;

            foreach (KeyValuePair<string, string> entry in found.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
            {
                string modPath = entry.Key;
                string modProfile = entry.Value;
                string name = Path.GetFileName(modPath);
                string game = GameNames.Short(modProfile);

                if (string.IsNullOrWhiteSpace(modProfile) || modProfile.IndexOfAny(Path.GetInvalidFileNameChars()) != -1 || modProfile.Trim('.').Length == 0)
                {
                    left.Add($"{name}: for {game}, but the game name can't be used as a folder name");
                    continue;
                }

                string targetDir = Path.Combine(modsDir.Parent.FullName, modProfile);
                string baseName = Path.GetFileNameWithoutExtension(modPath);
                List<string> files = new List<string> { modPath };
                files.AddRange(Directory.GetFiles(modsDir.FullName, baseName + "_*.archive"));

                if (files.Any(f => File.Exists(Path.Combine(targetDir, Path.GetFileName(f)))))
                {
                    left.Add($"{name}: for {game}, but a file with the same name is already in its folder");
                    continue;
                }

                try
                {
                    Directory.CreateDirectory(targetDir);
                    foreach (string file in files)
                        File.Move(file, Path.Combine(targetDir, Path.GetFileName(file)));
                    App.Logger.Log($"Moved {name} to {targetDir}: it is for {modProfile}");
                }
                catch (Exception e)
                {
                    left.Add($"{name}: for {game}, but it couldn't be moved ({e.Message})");
                    App.Logger.LogError("Could not move {0} to {1}: {2}", name, targetDir, e.Message);
                    continue;
                }

                if (!ProfilesLibrary.HasProfile(modProfile))
                    moved.Add($"{name}: {game} (a game Frosty doesn't know)");
                else if (Windows.PrelaunchWindow2.IsNotSupported(modProfile))
                    moved.Add($"{name}: {game} (Frosty doesn't support this game)");
                else if (!setUp.Contains(modProfile, StringComparer.OrdinalIgnoreCase))
                    moved.Add($"{name}: {game} (not set up in Frosty yet, it shows up once you add the game)");
                else
                    moved.Add($"{name}: {game}");
            }

            if (moved.Count == 0 && left.Count == 0)
                return null;

            string current = GameNames.Short(ProfilesLibrary.ProfileName);
            StringBuilder text = new StringBuilder();
            if (moved.Count > 0)
            {
                text.Append($"These mods in the {current} Mods folder are for another game, so they were moved to that game's Mods folder. Each one shows up when you open its game in Frosty.\r\n\r\n");
                text.Append(string.Join("\r\n", moved));
                text.Append($"\r\n\r\nMods folder:\r\n{modsDir.Parent.FullName}");
            }
            if (left.Count > 0)
            {
                if (moved.Count > 0)
                    text.Append("\r\n\r\n");
                text.Append($"These mods in the {current} Mods folder are for another game and weren't loaded. Move or delete them:\r\n\r\n");
                text.Append(string.Join("\r\n", left));
                text.Append($"\r\n\r\nFolder:\r\n{modsDir.FullName}");
            }
            return text.ToString();
        }
    }
}
