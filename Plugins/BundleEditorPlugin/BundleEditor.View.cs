using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk.Interfaces;
using FrostySdk;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace BundleEditPlugin
{
    // [Fork] the Bundle Editor of the Unreal layout works on the same marks as the Original one
    public partial class BundleEditor
    {
        private BundleView view;
        public BundleView View => view ?? (view = new BundleView(this));

        private ListBox viewBundlesList;
        private bool showsView;
        private bool isConnected;

        private static readonly List<BundleEditor> opened = new List<BundleEditor>();

        // from another tool: the open Bundle Editor, or a new one, shows this bundle
        internal static void ShowBundle(BundleEntry bundle)
        {
            BundleEditor editor = opened.LastOrDefault();
            if (editor?.Parent is TabItem tab)
                tab.IsSelected = true;
            else
                App.EditorWindow.OpenEditor("Bundle Editor", editor = new BundleEditor());
            editor.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => editor.PickBundle(bundle)));
        }

        private void PickBundle(BundleEntry bundle)
        {
            if (showsView)
            {
                View.Pick(bundle.Type, bundle);
                return;
            }
            bundleTypeComboBox.SelectedIndex = BundleView.IndexOf(bundle.Type);
            bundlesListBox.Items.Filter = null;
            bundleFilterTextBox.Text = "";
            bundlesListBox.SelectedItem = bundle;
            bundlesListBox.ScrollIntoView(bundle);
        }

        public override void Closed()
        {
            opened.Remove(this);
            base.Closed();
        }

        // a tab that comes to the front reads the bundles anyway
        public override void Reload()
        {
            if (!IsLoaded || bundlesListBox == null)
                return;
            if (showsView)
                View.Show();
            else
                RefreshExplorer();
        }

        private void ConnectView()
        {
            viewBundlesList = GetTemplateChild("viewBundles") as ListBox;
            if (isConnected)
                return;
            isConnected = true;
            opened.Add(this);
            Loaded += (o, e) => ShowView();
            Unloaded += (o, e) =>
            {
                if (!IsLoaded)
                    View.Hide();
            };
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == EditorLook.IsUnrealProperty && isConnected)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                {
                    if (EditorLook.GetIsUnreal(this) != showsView)
                        ShowView();
                }));
            }
        }

        // what is picked and marked goes along when the layout changes
        private void ShowView()
        {
            if (!IsLoaded || bundlesListBox == null)
                return;

            bool isUnreal = EditorLook.GetIsUnreal(this);
            if (isUnreal)
            {
                View.Show();
                if (!showsView)
                    View.Pick(selectedBundleType, bundlesListBox.SelectedItem as BundleEntry);
            }
            else if (showsView)
            {
                View.Hide();
                bundleTypeComboBox.SelectedIndex = View.KindIndex;
                bundlesListBox.Items.Filter = null;
                bundleFilterTextBox.Text = "";
                bundlesListBox.SelectedItem = View.Picked?.Bundle;
                if (bundlesListBox.SelectedItem != null)
                    bundlesListBox.ScrollIntoView(bundlesListBox.SelectedItem);
                RefreshExplorer();
                RefreshMarkedList();
            }
            showsView = isUnreal;
        }

        internal void ShowPicked()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (View.Picked != null)
                    viewBundlesList?.ScrollIntoView(View.Picked);
            }));
        }

        private static string KeyOf(IEnumerable<string> types, string type)
        {
            return types.Contains(type) ? type : types.FirstOrDefault(key => TypeLibrary.IsSubClassOf(type, key)) ?? "null";
        }

        internal bool AddTo(EbxAssetEntry entry, BundleEntry bundle, int id)
        {
            if (entry.Bundles.Contains(id) || entry.AddedBundles.Contains(id))
                return false;
            addToBundleExtensions[KeyOf(addToBundleExtensions.Keys, entry.Type)].AddToBundle(entry, bundle);
            return true;
        }

        internal bool RemoveFrom(EbxAssetEntry entry, BundleEntry bundle, int id)
        {
            if (!entry.AddedBundles.Contains(id))
                return false;
            removeFromBundleExtensions[KeyOf(removeFromBundleExtensions.Keys, entry.Type)].RemoveFromBundle(entry, bundle);
            return true;
        }
    }

    public class BundleLinkAction : StartupAction
    {
        public override Action<ILogger> Action => logger => EditorLinks.ShowBundle = BundleEditor.ShowBundle;
    }
}
