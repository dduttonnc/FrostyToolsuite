using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Input;

namespace DelayLoadBundlePlugin
{
    // [Fork] the bundles in the Unreal layout
    public class DelayView : ViewPane<DelayLoadBundle>
    {
        public ICommand CopyCommand { get; }
        public ICommand CopyNameCommand { get; }
        public ICommand FindCommand { get; }

        public DelayView(IEnumerable<DelayLoadBundle> bundles) : base("bundle", Search)
        {
            Column("Hash", row => row.Hash).Column("Bundle", row => row.Name);
            SetAll(bundles);

            CopyCommand = new RelayCommand(o => FrostyClipboard.Current.SetText(Picked.Hash.ToString()), o => Picked != null);
            CopyNameCommand = new RelayCommand(o => FrostyClipboard.Current.SetText(Picked.Name), o => Picked != null);
            FindCommand = new RelayCommand(o => Find(Picked), o => Picked != null);
        }

        private static Func<DelayLoadBundle, bool> Search(string text)
        {
            bool isHex = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            bool isHash = uint.TryParse(isHex ? text.Substring(2) : text, isHex ? NumberStyles.HexNumber : NumberStyles.None, null, out uint hash);
            return row => isHash && row.Hash == hash || (row.Name ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static void Find(DelayLoadBundle bundle)
        {
            EbxAssetEntry entry = App.AssetManager.GetEbxEntry(bundle.Name);
            if (entry != null)
                App.EditorWindow.DataExplorer.SelectAsset(entry);
            else
                App.NotificationManager.Show(bundle.Name + " isn't an asset of the game");
        }
    }
}
