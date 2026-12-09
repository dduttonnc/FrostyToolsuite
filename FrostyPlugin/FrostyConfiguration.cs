using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Diagnostics;
using System.Drawing;

namespace Frosty.Core
{
    public class FrostyConfiguration
    {
        public ImageSource Thumbnail { get; private set; }

        public string GamePath { get; }
        public string ProfileName { get; }
        public string GameName { get; private set; }
        public string Platform { get; }
        public bool NotSupported { get; set; }
        // [GW2 fix] set by the Mod Manager for games that use anti-cheat
        public bool AntiCheat { get; set; }
        public string ListName => NotSupported ? GameName + " (Not Supported)" : AntiCheat ? GameName + " (Anti-cheat)" : GameName;

        public string Location => Platform != null ? Platform + " \u00B7 " + GamePath : GamePath;

        public FrostyConfiguration()
        {
            Thumbnail = new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyCore;component/Images/Warning.png") as ImageSource;
        }

        public FrostyConfiguration(string profile) : this()
        {
            ProfileName = profile;
            GamePath = Config.Get<string>("GamePath", "", ConfigScope.Game, profile);

            FileVersionInfo vi = FileVersionInfo.GetVersionInfo(System.IO.Path.Combine(GamePath, ProfileName) + ".exe");
            GameName = FrostySdk.ProfilesLibrary.AddYear(profile, string.IsNullOrWhiteSpace(vi.ProductName) ? profile : vi.ProductName);
            Platform = FindPlatform(GamePath);

            // Try to extract the icon
            try
            {
                Icon sysicon = Icon.ExtractAssociatedIcon(System.IO.Path.Combine(GamePath, ProfileName) + ".exe");
                Thumbnail = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                    sysicon.Handle,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                sysicon.Dispose();
            }
            catch
            {

            }
        }

        // [DAI fix] Steam and Epic copies of EA games can have __Installer too, so they're checked first
        private static string FindPlatform(string gamePath)
        {
            try
            {
                if (Directory.Exists(Path.Combine(gamePath, ".egstore")))
                    return "Epic Games";
                if (gamePath.IndexOf("\\steamapps\\", StringComparison.OrdinalIgnoreCase) != -1 || File.Exists(Path.Combine(gamePath, "steam_appid.txt")))
                    return "Steam";
                if (Directory.Exists(Path.Combine(gamePath, "__Installer")))
                    return "EA app";
            }
            catch (Exception)
            {
            }
            return null;
        }
    }
}
