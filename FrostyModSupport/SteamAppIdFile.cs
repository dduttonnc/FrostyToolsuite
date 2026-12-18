using System;
using System.IO;

namespace Frosty.ModSupport
{
    // [DAV fix] with steam_appid.txt in the game folder Steam doesn't restart the game,
    // so a Steam in compatibility mode can't pass that mode on and stop Frosty's loader
    internal static class SteamAppIdFile
    {
        private const string FileName = "steam_appid.txt";
        private const string MarkerName = "steam_appid.txt.frosty";

        // returns a line to log, or null if nothing changed
        public static string Apply(string gamePath, string appId, bool enabled)
        {
            string file = Path.Combine(gamePath, FileName);
            string marker = Path.Combine(gamePath, MarkerName);
            try
            {
                bool ours = File.Exists(marker);
                if (!enabled)
                {
                    if (!ours)
                        return null;
                    bool unchanged = !File.Exists(file) || File.ReadAllText(file).Trim() == appId;
                    if (unchanged)
                        File.Delete(file);
                    File.Delete(marker);
                    return unchanged
                        ? "Skip Steam Restart off: removed Frosty's steam_appid.txt from the game folder."
                        : "Skip Steam Restart off: steam_appid.txt in the game folder was changed since Frosty added it; leaving it.";
                }

                if (File.Exists(file))
                {
                    if (File.ReadAllText(file).Trim() != appId)
                        return "Skip Steam Restart: the game folder has another steam_appid.txt; leaving it.";
                    return ours ? "Skip Steam Restart: steam_appid.txt is in place." : "Skip Steam Restart: the game folder already has a steam_appid.txt; leaving it.";
                }

                // marker first, so a failed write never leaves a file that looks like the player's own
                File.WriteAllText(marker, "");
                File.WriteAllText(file, appId);
                return "Skip Steam Restart: added steam_appid.txt to the game folder.";
            }
            catch (Exception ex)
            {
                return "Skip Steam Restart: could not update steam_appid.txt (" + ex.Message + ").";
            }
        }
    }
}
