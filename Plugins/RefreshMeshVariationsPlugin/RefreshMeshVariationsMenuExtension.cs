using Frosty.Core;
using Frosty.Core.Viewport;
using Frosty.Core.Windows;
using FrostySdk;
using System;
using System.IO;
using System.Windows.Media;

namespace RefreshMeshVariationsPlugin
{
    public class RefreshMeshVariationsMenuExtension : MenuExtension
    {
        internal static ImageSource imageSource = new ImageSourceConverter().ConvertFromString("pack://application:,,,/RefreshMeshVariationsPlugin;component/Images/Refresh.png") as ImageSource;

        public override string TopLevelMenuName => "Tools";
        public override string SubLevelMenuName => null;

        public override string MenuItemName => "Refresh MeshVariations";
        public override ImageSource Icon => imageSource;

        public override RelayCommand MenuItemClicked => new RelayCommand((o) =>
        {
            FrostyTaskWindow.Show("Refreshing Variations", "", (task) =>
            {
                // [Editor fix] the old cache is moved away, or it would only be read again
                string cache = AppDomain.CurrentDomain.BaseDirectory + @"\Caches\" + ProfilesLibrary.CacheName + "_mvdb.cache";
                string oldCache = cache + ".old";
                if (File.Exists(cache))
                {
                    File.Delete(oldCache);
                    File.Move(cache, oldCache);
                }

                try
                {
                    MeshVariationDb.LoadVariations(task);
                }
                catch
                {
                    if (File.Exists(oldCache))
                    {
                        File.Delete(cache);
                        File.Move(oldCache, cache);
                        MeshVariationDb.LoadVariations(task);
                    }
                    throw;
                }
                // a full disk leaves no new one
                if (!File.Exists(cache) && File.Exists(oldCache))
                    File.Move(oldCache, cache);
                File.Delete(oldCache);
            });
        });
    }
}
