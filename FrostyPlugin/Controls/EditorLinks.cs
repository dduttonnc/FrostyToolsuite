using FrostySdk.Managers.Entries;
using System;

namespace Frosty.Core.Controls
{
    // [Fork] lets one plugin open something in the tool of another
    public static class EditorLinks
    {
        public static Action<BundleEntry> ShowBundle { get; set; }

        // in a tab that the next asset doesn't take
        public static Action<AssetEntry> OpenInNewTab { get; set; }

        // the asset that the References and Bundles panels are about. In the Unreal layout the tab in front counts while nothing is picked in the list
        public static Func<EbxAssetEntry> AssetInFront { get; set; }
        public static EbxAssetEntry ShownAsset => App.SelectedAsset ?? AssetInFront?.Invoke();
        public static event Action ShownAssetChanged;
        public static void RaiseShownAssetChanged() => ShownAssetChanged?.Invoke();
    }
}
