using Frosty.Core;
using Frosty.Core.Viewport;
using Frosty.Core.Windows;
using System.IO;
using System.Windows.Media;

namespace RootInstanceEntriesPlugin.MenuExtensions
{
    public class RefreshRootInstanceEntriesMenuExtension : MenuExtension
    {
        internal static ImageSource imageSource = new ImageSourceConverter().ConvertFromString("pack://application:,,,/RefreshMeshVariationsPlugin;component/Images/Refresh.png") as ImageSource;

        public override string TopLevelMenuName => "Tools";
        public override string SubLevelMenuName => null;

        public override string MenuItemName => "Refresh Root Instance Ebx Entries";
        public override ImageSource Icon => imageSource;

        public override RelayCommand MenuItemClicked => new RelayCommand((o) =>
        {
            FrostyTaskWindow.Show("Refreshing Root Instance Ebx Entries", "", (task) =>
            {
                // [Editor fix] the old cache is moved away, or it would only be read again
                string cache = $"{App.FileSystemManager.CacheName}_rootinstances.cache";
                string oldCache = cache + ".old";
                if (File.Exists(cache))
                {
                    File.Delete(oldCache);
                    File.Move(cache, oldCache);
                }

                bool done = false;
                try
                {
                    done = RootInstanceEbxEntryDb.LoadEbxRootInstanceEntries(task);
                }
                finally
                {
                    if (done)
                    {
                        File.Delete(oldCache);
                    }
                    else if (File.Exists(oldCache))
                    {
                        File.Delete(cache);
                        File.Move(oldCache, cache);
                        RootInstanceEbxEntryDb.LoadEbxRootInstanceEntries(task);
                    }
                }
            });
        });
    }
}
