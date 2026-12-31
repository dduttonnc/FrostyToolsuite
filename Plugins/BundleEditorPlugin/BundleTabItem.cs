using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Managers;
using FrostySdk.Managers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using FrostySdk.Managers.Entries;
using System.Windows.Input;

namespace BundleEditPlugin
{
    // [Fork] a row of the Unreal layout
    public class BundleRow
    {
        public string Name { get; set; }
        public string Kind { get; set; }
        public bool IsAdded { get; set; }
    }

    [TemplatePart(Name = PART_BundlesSelected, Type = typeof(TextBox))]
    [TemplatePart(Name = PART_BundlesList, Type = typeof(TextBox))]
    public class BundleTabItem : FrostyTabItem
    {
        private const string PART_BundlesSelected = "PART_BundlesSelected";
        private const string PART_BundlesList = "PART_BundlesList";

        private TextBlock bundlesSelectedTextBlock;
        private TextBox bundlesListTextBox;

        private TabControl miscTabControl;

        static BundleTabItem()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(BundleTabItem), new FrameworkPropertyMetadata(typeof(BundleTabItem)));
        }

        #region -- Unreal layout --
        public static readonly DependencyProperty EntryProperty = DependencyProperty.Register("Entry", typeof(EbxAssetEntry), typeof(BundleTabItem), new FrameworkPropertyMetadata(null));
        public EbxAssetEntry Entry
        {
            get => (EbxAssetEntry)GetValue(EntryProperty);
            set => SetValue(EntryProperty, value);
        }

        public static readonly DependencyProperty RowsProperty = DependencyProperty.Register("Rows", typeof(IList<BundleRow>), typeof(BundleTabItem), new FrameworkPropertyMetadata(null));
        public IList<BundleRow> Rows
        {
            get => (IList<BundleRow>)GetValue(RowsProperty);
            set => SetValue(RowsProperty, value);
        }

        public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register("EmptyText", typeof(string), typeof(BundleTabItem), new FrameworkPropertyMetadata(""));
        public string EmptyText
        {
            get => (string)GetValue(EmptyTextProperty);
            set => SetValue(EmptyTextProperty, value);
        }

        public ICommand OpenBundleEditorCommand { get; } = new RelayCommand(o => App.EditorWindow.OpenEditor("Bundle Editor", new BundleEditor()));
        public ICommand CopyCommand { get; }
        public ICommand CopyAllCommand { get; }

        private void FillRows(EbxAssetEntry entry)
        {
            Entry = entry;
            Rows = entry == null ? new List<BundleRow>() : entry.Bundles.Select(id => MakeRow(id, false)).Concat(entry.AddedBundles.Select(id => MakeRow(id, true))).ToList();
            EmptyText = entry == null ? "Pick an asset to see its bundles." : Rows.Count == 0 ? "This asset is in no bundle." : "";
        }

        private static BundleRow MakeRow(int id, bool isAdded)
        {
            BundleEntry bundle = App.AssetManager.GetBundleEntry(id);
            return new BundleRow { Name = bundle.Name, Kind = isAdded ? "added by you" : KindName(bundle.Type), IsAdded = isAdded };
        }

        private static string KindName(BundleType type)
        {
            switch (type)
            {
                case BundleType.SharedBundle: return "Shared";
                case BundleType.SubLevel: return "Level";
                case BundleType.BlueprintBundle: return "Blueprint";
                default: return "";
            }
        }

        internal static void Copy(string text)
        {
            try
            {
                Clipboard.SetDataObject(text ?? "");
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                App.Logger.LogWarning("Another program is using the clipboard, nothing was copied.");
            }
        }

        private static event Action BundlesChanged;
        internal static void RefreshAll() => BundlesChanged?.Invoke();
        #endregion

        public BundleTabItem()
        {
            BundlesChanged += Refresh;
            if (ProjectHistory.Current != null)
                ProjectHistory.Current.Moved += (s, move) => Refresh();
            EditorLinks.ShownAssetChanged += Refresh;
            CopyCommand = new RelayCommand(o => Copy((o as BundleRow)?.Name));
            CopyAllCommand = new RelayCommand(o => Copy(string.Join("\r\n", (Rows ?? new List<BundleRow>()).Select(row => row.Name))));
        }

        private void Refresh()
        {
            if (bundlesListTextBox != null)
                RefreshBundles(EditorLinks.ShownAsset);
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            bundlesSelectedTextBlock = GetTemplateChild(PART_BundlesSelected) as TextBlock;
            bundlesListTextBox = GetTemplateChild(PART_BundlesList) as TextBox;

            App.EditorWindow.DataExplorer.SelectionChanged += dataExplorer_SelectionChanged;
            App.EditorWindow.MiscTabControl.SelectionChanged += miscTabControl_SelectionChanged;

            miscTabControl = App.EditorWindow.MiscTabControl;

            // [Editor fix] the asset was already selected, so the tab stayed empty until the next one
            RefreshBundles(EditorLinks.ShownAsset);
        }

        private void dataExplorer_SelectionChanged(object sender, RoutedEventArgs e)
        {
            EbxAssetEntry selectedEntry = EditorLinks.ShownAsset;

            RefreshBundles(selectedEntry);
        }

        private void miscTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            EbxAssetEntry selectedEntry = EditorLinks.ShownAsset;

            RefreshBundles(selectedEntry);
        }

        public void RefreshBundles(EbxAssetEntry entry)
        {
            FillRows(entry);

            // TODO: Figure out how to get tab item ref
            //if (!bundleTabItem.IsSelected)
            //    return;

            if (entry == null)
            {
                bundlesSelectedTextBlock.Text = "No asset selected";
                bundlesListTextBox.Text = "";
                return;
            }

            StringBuilder sb1 = new StringBuilder();
            StringBuilder sb2 = new StringBuilder();

            foreach (int bundleId in entry.Bundles)
                sb1.AppendLine(App.AssetManager.GetBundleEntry(bundleId).Name);
            foreach (int bundleId in entry.AddedBundles)
                sb2.AppendLine(App.AssetManager.GetBundleEntry(bundleId).Name);

            bundlesSelectedTextBlock.Text = "Bundles for " + entry.Filename;
            bundlesListTextBox.Text = sb1.ToString();
            if (sb2.Length > 0)
                bundlesListTextBox.Text += "\r\nAdded to bundles:\r\n" + sb2.ToString();
        }
    }
}
