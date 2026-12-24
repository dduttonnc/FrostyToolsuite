using System.IO;
using System.Linq;
using System.Text;
using FrostySdk;

namespace FrostyModManager
{
    public static class PackHelper
    {
        public const string BlankPackFolder = "Unnamed";

        public static string CleanPackName(this string packName)
        {
            // [Fork] characters a folder name can't have are dropped too, and a blank or dots-only name gets a folder of its own instead of ModData itself
            char[] invalid = Path.GetInvalidFileNameChars();
            packName = new string((packName ?? "").Where(c => !char.IsWhiteSpace(c) && !invalid.Contains(c)).ToArray()).TrimEnd('.');
            if (packName.Length == 0)
                return BlankPackFolder;

            if (!char.IsUpper(packName[0]))
            {
                packName = char.ToUpper(packName[0]) + packName.Substring(1);
            }

            return packName.All(c => c < 128) ? packName : PlainLetters(packName);
        }

        // [Fork] DAI and MEA close at start when -dataPath has a letter like é; the number keeps Café apart from Cafe
        private static string PlainLetters(string packName)
        {
            string plain = new string(packName.Normalize(NormalizationForm.FormD).Where(c => c < 128).ToArray()).TrimEnd('.');
            uint number = (uint)Utils.HashString(packName.Normalize().ToUpperInvariant());
            return (plain.Length == 0 ? "Pack" : plain) + "-" + number.ToString("x8");
        }
    }
}
