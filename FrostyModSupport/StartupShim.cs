using System;
using System.IO;
using System.Security.Cryptography;

namespace Frosty.ModSupport
{
    // [DAV fix] drop a version.dll proxy into the game folder so Frosty's signature
    // bypass loads before the game validates mod data. The game imports version.dll at startup;
    // some Windows 10 setups loaded CryptBase.dll too late and the game rejected the mods.
    internal static class StartupShim
    {
        private const string ProxyName = "version.dll";
        private const string MarkerName = "version.dll.frosty";

        // returns a line to log, or null if nothing changed
        public static string Apply(string gamePath, string thirdPartyDir, bool enabled)
        {
            string dest = Path.Combine(gamePath, ProxyName);
            string marker = Path.Combine(gamePath, MarkerName);
            string source = Path.Combine(thirdPartyDir, "FrostyStartup", ProxyName);
            try
            {
                if (!enabled)
                    return Remove(dest, marker);

                if (!File.Exists(source))
                    return "Early mod loader: the bundled version.dll is missing from the Frosty folder; using the standard loader.";

                if (IsLinkOrDirectory(dest))
                    return "Early mod loader: another file occupies version.dll in the game folder; leaving it and using the standard loader.";

                string ourHash = HashFile(source);
                if (File.Exists(dest))
                {
                    string destHash = HashFile(dest);
                    if (destHash == ourHash)
                    {
                        WriteMarker(marker, ourHash);
                        return "Early mod loader: version.dll is installed and up to date.";
                    }
                    if (!IsOurs(marker, destHash))
                        return "Early mod loader: another tool's version.dll is already in the game folder; leaving it and using the standard loader.";
                }

                File.Copy(source, dest, true);
                WriteMarker(marker, ourHash);
                return "Early mod loader: version.dll installed.";
            }
            catch (Exception ex)
            {
                return "Early mod loader: could not install version.dll (" + ex.Message + "); using the standard loader.";
            }
        }

        private static string Remove(string dest, string marker)
        {
            try
            {
                if (File.Exists(dest) && !IsLinkOrDirectory(dest) && IsOurs(marker, HashFile(dest)))
                {
                    File.Delete(dest);
                    if (File.Exists(marker))
                        File.Delete(marker);
                    return "Early mod loader off: removed Frosty's version.dll from the game folder.";
                }
            }
            catch (Exception ex)
            {
                return "Early mod loader off: could not remove version.dll (" + ex.Message + ").";
            }
            return null;
        }

        private static bool IsOurs(string marker, string destHash)
        {
            try { return File.Exists(marker) && File.ReadAllText(marker).Trim() == destHash; }
            catch { return false; }
        }

        private static void WriteMarker(string marker, string hash)
        {
            try { File.WriteAllText(marker, hash); }
            catch { }
        }

        private static bool IsLinkOrDirectory(string path)
        {
            try
            {
                FileAttributes a = File.GetAttributes(path);
                return (a & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        private static string HashFile(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
        }
    }
}
