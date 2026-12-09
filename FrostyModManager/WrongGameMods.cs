using Frosty.Controls;
using FrostySdk;
using Microsoft.VisualBasic.FileIO;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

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

        public static void HandleStartup(DirectoryInfo modsDir, IEnumerable<KeyValuePair<string, string>> found)
        {
            List<string> moved = new List<string>();
            List<string> left = new List<string>();
            List<string> duplicateLines = new List<string>();
            List<string> duplicateFiles = new List<string>();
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
                List<string> files = ModFiles(modsDir.FullName, modPath);

                if (files.Any(f => File.Exists(Path.Combine(targetDir, Path.GetFileName(f)))))
                {
                    bool same = files.All(f => SameFile(f, Path.Combine(targetDir, Path.GetFileName(f))));
                    duplicateLines.Add($"{name}: {game} ({(same ? "same file as the one there" : "different from the one there")})");
                    duplicateFiles.AddRange(files);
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

            string current = GameNames.Short(ProfilesLibrary.ProfileName);
            if (moved.Count > 0 || left.Count > 0)
            {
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
                FrostyMessageBox.Show(text.ToString(), "Universal Frosty Mod Manager");
            }

            if (duplicateLines.Count > 0)
                AskDeleteDuplicates(modsDir, current, duplicateLines, duplicateFiles);
        }

        private static void AskDeleteDuplicates(DirectoryInfo modsDir, string current, List<string> lines, List<string> files)
        {
            string text = $"These mods in the {current} Mods folder are for another game, but that game's Mods folder already has a file with the same name:\r\n\r\n"
                + string.Join("\r\n", lines)
                + $"\r\n\r\nDelete them from the {current} Mods folder? They go to the Recycle Bin.\r\n\r\n"
                + $"If you pick No, they stay where they are and aren't loaded. You'll need to move or delete them yourself, and this message shows again each time {current} is opened until you do.\r\n\r\n"
                + $"Folder:\r\n{modsDir.FullName}";

            if (FrostyMessageBox.Show(text, "Universal Frosty Mod Manager", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;

            List<string> failed = new List<string>();
            foreach (string file in files)
            {
                try
                {
                    FileSystem.DeleteFile(file, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    App.Logger.Log($"Deleted {Path.GetFileName(file)}: it is for another game and its game's folder already has it");
                }
                catch (Exception e)
                {
                    failed.Add($"{Path.GetFileName(file)} ({e.Message})");
                }
            }

            if (failed.Count > 0)
                FrostyMessageBox.Show($"These files couldn't be deleted. Close anything using them, or delete them yourself:\r\n\r\n{string.Join("\r\n", failed)}\r\n\r\nFolder:\r\n{modsDir.FullName}", "Universal Frosty Mod Manager");
        }

        // only this mod's own name_NN.archive files, not those of a mod whose name starts the same
        private static List<string> ModFiles(string folder, string modPath)
        {
            string baseName = Path.GetFileNameWithoutExtension(modPath);
            Regex archive = new Regex("^" + Regex.Escape(baseName) + @"_\d+\.archive$", RegexOptions.IgnoreCase);
            List<string> files = new List<string> { modPath };
            files.AddRange(Directory.GetFiles(folder, baseName + "_*.archive").Where(f => archive.IsMatch(Path.GetFileName(f))));
            return files;
        }

        private static bool SameFile(string a, string b)
        {
            try
            {
                FileInfo fa = new FileInfo(a);
                FileInfo fb = new FileInfo(b);
                if (!fb.Exists || fa.Length != fb.Length)
                    return false;

                using (FileStream sa = fa.OpenRead())
                using (FileStream sb = fb.OpenRead())
                {
                    byte[] ba = new byte[1 << 16];
                    byte[] bb = new byte[1 << 16];
                    int read;
                    while ((read = sa.Read(ba, 0, ba.Length)) > 0)
                    {
                        int got = 0;
                        while (got < read)
                        {
                            int n = sb.Read(bb, got, read - got);
                            if (n == 0)
                                return false;
                            got += n;
                        }
                        for (int i = 0; i < read; i++)
                        {
                            if (ba[i] != bb[i])
                                return false;
                        }
                    }
                }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
