using Frosty.Core.Mod;
using FrostySdk;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace FrostyModManager
{
    // [DAI fix] DAI Mod Manager's Patch.daimod converted by an older Frosty: it only removes game files, so it is never applied
    public static class DaiOfficialPatch
    {
        public const string Title = "Official Patch";
        public const string Author = "Bioware";
        public const string FolderName = "Blocked";
        private const string Converted = "(Converted from .daimod)";
        private const string GameFolder = "DragonAgeInquisition";
        private const int HeaderBytes = 4096;

        public const string Reason = "It's DAI Mod Manager's copy of the official game patch, not a mod. Applying it removes thousands of game files and can break the game. Frosty reads the patch from the game folder and doesn't need it.";
        public const string Warning = "This is DAI Mod Manager's copy of the official game patch, not a mod, so it can't be applied. Remove it with Uninstall Mod(s).";

        public static bool Is(IFrostyMod mod)
        {
            return mod is FrostyMod && ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition) && Matches(mod.ModDetails?.Title, mod.ModDetails?.Author, mod.ModDetails?.Description);
        }

        private static bool Matches(string title, string author, string description)
        {
            return title == Title && author == Author && description != null && description.StartsWith(Converted);
        }

        // title, author and description sit at the start of a mod file, so the first few KB are enough
        public static bool IsFile(Stream stream)
        {
            byte[] buffer = new byte[HeaderBytes];
            int read = 0;
            int count;
            while (read < buffer.Length && (count = stream.Read(buffer, read, buffer.Length - read)) > 0)
                read += count;

            string header = Encoding.UTF8.GetString(buffer, 0, read);
            return header.Contains(GameFolder) && header.Contains(Title) && header.Contains(Author) && header.Contains(Converted);
        }

        public static bool IsFile(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return IsFile(stream);
        }

        public static bool IsGameFolder(string folderName) => string.Equals(folderName, GameFolder, StringComparison.OrdinalIgnoreCase);

        // the .fbmod and its numbered .archive files
        public static bool IsPartOf(string fileName, string modFileName)
        {
            string baseName = Path.GetFileNameWithoutExtension(modFileName);
            return string.Equals(fileName, modFileName, StringComparison.OrdinalIgnoreCase)
                || (fileName.StartsWith(baseName + "_", StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(".archive", StringComparison.OrdinalIgnoreCase));
        }

        public static string Folder(string modsDir) => Path.Combine(modsDir, FolderName);

        private static List<string> Parts(string modPath)
        {
            string modFileName = Path.GetFileName(modPath);
            return Directory.GetFiles(Path.GetDirectoryName(modPath)).Where(f => IsPartOf(Path.GetFileName(f), modFileName)).ToList();
        }

        public static void Delete(string modPath)
        {
            foreach (string file in Parts(modPath))
                File.Delete(file);
        }

        public static string MoveAside(string modPath)
        {
            string folder = Folder(Path.GetDirectoryName(modPath));
            Directory.CreateDirectory(folder);

            foreach (string file in Parts(modPath))
            {
                string target = Path.Combine(folder, Path.GetFileName(file));
                if (File.Exists(target))
                    File.Delete(target);
                File.Move(file, target);
            }
            return folder;
        }

        public static bool IsMovedAside(string modsDir, string modFileName) => File.Exists(Path.Combine(Folder(modsDir), modFileName));
    }
}
