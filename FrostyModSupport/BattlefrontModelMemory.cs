using Frosty.Core;
using Frosty.Core.Windows;
using FrostySdk;
using FrostySdk.IO;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Frosty.ModSupport
{
    // [SWBF2 fix] big character packs don't fit in the memory the game sets aside for models and freeze its loading screen
    public static class BattlefrontModelMemory
    {
        public const int PoolSize = 999999;

        private static readonly string[] s_files = { "Scripts/Game.cfg", "Scripts/UserOptions/Options/Graphics.lua" };
        private static readonly Regex s_setting = new Regex(@"(MeshStreaming\.PoolSize[ \t]+)(\d+)", RegexOptions.IgnoreCase);

        public static bool Enabled => ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII)
            && Config.Get<bool>(BattlefrontOptionsData.ModelMemoryKey, false, ConfigScope.Game);

        // the game file's size and date are part of it, so a replaced one is noticed
        public static string Marker(string basePath)
        {
            FileInfo fi = new FileInfo(Path.Combine(basePath, "Data", "initfs_Win32"));
            return " more model memory" + (fi.Exists ? " " + fi.Length + " " + fi.LastWriteTimeUtc.Ticks : "");
        }

        // runs on the files the mods left, and never lowers a number a mod or the player's own game file already has
        public static void Raise(string name, DbObject fileStub)
        {
            if (!s_files.Contains(name, StringComparer.OrdinalIgnoreCase))
                return;

            DbObject file = fileStub?.GetValue<DbObject>("$file");
            byte[] payload = file?.GetValue<byte[]>("payload");
            if (payload == null)
            {
                App.Logger.LogWarning("More Model Memory: {0} can't be read, so it is left unchanged", name);
                return;
            }

            // one byte per letter, so the rest of the file stays as it is
            Encoding encoding = Encoding.GetEncoding(28591);
            int raised = 0, kept = 0;
            string text = s_setting.Replace(encoding.GetString(payload), match =>
            {
                if (!long.TryParse(match.Groups[2].Value, out long size) || size >= PoolSize)
                {
                    kept++;
                    return match.Value;
                }
                raised++;
                return match.Groups[1].Value + PoolSize;
            });

            if (raised > 0)
                file.SetValue("payload", encoding.GetBytes(text));
            if (raised + kept == 0)
                App.Logger.LogWarning("More Model Memory: no memory setting found in {0}, so it is left unchanged", name);
            else
                App.Logger.Log("More Model Memory: {0}, {1} values raised, {2} already high enough", name, raised, kept);
        }
    }
}
