using System.IO;
using System.Linq;

namespace FrostyModManager
{
    public static class PackHelper
    {
        public const string BlankPackFolder = "Unnamed";

        public static string CleanPackName(this string packName)
        {
            // [DAI fix] characters a folder name can't have are dropped too, and a blank or dots-only name gets a folder of its own instead of ModData itself
            char[] invalid = Path.GetInvalidFileNameChars();
            packName = new string((packName ?? "").Where(c => !char.IsWhiteSpace(c) && !invalid.Contains(c)).ToArray()).TrimEnd('.');
            if (packName.Length == 0)
                return BlankPackFolder;

            if (!char.IsUpper(packName[0]))
            {
                packName = char.ToUpper(packName[0]) + packName.Substring(1);
            }

            return packName;
        }
    }
}
