using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;

namespace BundleEditPlugin
{
    // [Fork] the Bundle Editor's three lists in the Unreal layout
    public class BundleViewRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void Changed([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        protected readonly BundleView view;
        private bool isMarked;
        public bool IsMarked
        {
            get => isMarked;
            set
            {
                if (isMarked == value)
                    return;
                isMarked = value;
                view.Mark(this, value);
                Changed();
            }
        }

        protected BundleViewRow(BundleView view, bool isMarked)
        {
            this.view = view;
            this.isMarked = isMarked;
        }

        public void ShowMark(bool value)
        {
            isMarked = value;
            Changed(nameof(IsMarked));
        }
    }

    public class BundleViewBundle : BundleViewRow
    {
        public BundleEntry Bundle { get; }
        public int Id { get; }
        public string FullName => Bundle.Name;
        public string Name { get; }
        public string Folder { get; }

        private int count;
        public int Count
        {
            get => count;
            set
            {
                count = value;
                Changed();
            }
        }

        public BundleViewBundle(BundleView view, BundleEntry bundle, int id, bool isMarked) : base(view, isMarked)
        {
            Bundle = bundle;
            Id = id;
            int cut = bundle.Name.LastIndexOf('/');
            Name = bundle.Name.Substring(cut + 1);
            Folder = cut > 0 ? bundle.Name.Substring(0, cut) : "";
        }
    }

    public class BundleViewAsset : BundleViewRow
    {
        public EbxAssetEntry Entry { get; }
        public bool IsAdded { get; }
        public string Kind => IsAdded ? "added by you" : AssetKind.Of(Entry.Type).Name;

        public BundleViewAsset(BundleView view, EbxAssetEntry entry, bool isAdded, bool isMarked) : base(view, isMarked)
        {
            Entry = entry;
            IsAdded = isAdded;
        }
    }

    public class BundleView : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        private void Changed([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        private static readonly BundleType[] types = { BundleType.SubLevel, BundleType.BlueprintBundle, BundleType.SharedBundle };

        private readonly BundleEditor editor;
        private List<BundleViewBundle> all = new List<BundleViewBundle>();
        private List<EbxAssetEntry> targets = new List<EbxAssetEntry>();
        private FrostyDataExplorer explorer;

        public string[] Kinds { get; } = { "SubLevel Bundles", "Blueprint Bundles", "Shared Bundles" };
        public List<BundleViewBundle> Bundles { get; private set; }
        public List<BundleViewAsset> Assets { get; private set; }
        public List<BundleViewAsset> MarkedAssets { get; private set; } = new List<BundleViewAsset>();
        public List<BundleViewBundle> MarkedBundles { get; private set; } = new List<BundleViewBundle>();

        private int kindIndex = 2;
        public int KindIndex
        {
            get => kindIndex;
            set
            {
                if (value < 0 || kindIndex == value)
                    return;
                kindIndex = value;
                Changed();
                FillBundles();
            }
        }

        private string bundleFilter = "";
        public string BundleFilter
        {
            get => bundleFilter;
            set
            {
                bundleFilter = value ?? "";
                Changed();
                FillBundles();
            }
        }

        private string assetFilter = "";
        public string AssetFilter
        {
            get => assetFilter;
            set
            {
                assetFilter = value ?? "";
                Changed();
                FillAssets();
            }
        }

        private BundleViewBundle picked;
        public BundleViewBundle Picked
        {
            get => picked;
            set
            {
                // the list lets go of its row while a filter hides it
                if (value == null || picked == value)
                    return;
                picked = value;
                Changed();
                FillAssets();
                ShowTexts();
            }
        }

        private BundleViewAsset pickedAsset;
        public BundleViewAsset PickedAsset
        {
            get => pickedAsset;
            set
            {
                pickedAsset = value;
                Changed();
            }
        }

        public string BundlesText => Count(Bundles?.Count ?? 0, "bundle") + ", " + MarkedBundles.Count.ToString("N0") + " marked";
        public string BundlesEmptyText => Bundles == null || Bundles.Count > 0 ? "" : BundleFilter.Trim() != "" ? "No bundle matches." : "This game has no bundles of this kind.";
        public string AssetsTitle => "2. In " + (Picked?.Name ?? "the picked bundle");
        public string AssetsEmptyText => Picked == null ? "Pick a bundle on the left to see what is in it. The box in front of a row marks it for the buttons on the right." : Assets != null && Assets.Count > 0 ? "" : AssetFilter.Trim() != "" ? "Nothing in this bundle matches." : "This bundle is empty.";
        public string WhereText => Picked == null ? "" : (Assets == null ? "" : Count(Assets.Count, "asset") + ", ") + "in " + App.AssetManager.GetSuperBundle(Picked.Bundle.SuperBundleId).Name;
        public string WhereTip => Picked == null ? null : Picked.FullName + "\r\nSuper bundle: " + App.AssetManager.GetSuperBundle(Picked.Bundle.SuperBundleId).Name + (Picked.Bundle.Type == BundleType.SharedBundle || Picked.Bundle.Blueprint == null ? "" : "\r\nBlueprint: " + Picked.Bundle.Blueprint.Name);
        public string TargetText => targets.Count == 0 ? "the picked asset" : targets.Count == 1 ? targets[0].Filename : targets.Count.ToString("N0") + " picked assets";
        public string TargetTip => targets.Count == 0 ? "Pick an asset in the Content Browser first" : targets.Count == 1 ? targets[0].Name + "\r\nIt is the one picked in the Content Browser" : "The assets picked in the Content Browser:\r\n" + string.Join("\r\n", targets.Take(12).Select(entry => entry.Name)) + (targets.Count > 12 ? "\r\n..." : "");
        public string AddMarkedText => "Add " + MarkedAssets.Count.ToString("N0") + " Marked";
        public string RemoveMarkedText => "Remove " + MarkedAssets.Count.ToString("N0") + " Marked";
        public string AddAllText => "Add " + Count(MarkedAssets.Count, "asset") + " to " + Count(MarkedBundles.Count, "bundle");
        public string MarkedAssetsEmptyText => MarkedAssets.Count > 0 ? "" : "Tick assets in the middle list, or pick them in the Content Browser and press Mark Picked.";
        public string MarkedBundlesEmptyText => MarkedBundles.Count > 0 ? "" : "Tick bundles in the first list.";

        public ICommand MarkTargetCommand { get; }
        public ICommand MarkBundlesOfTargetCommand { get; }
        public ICommand ClearAssetsCommand { get; }
        public ICommand ClearBundlesCommand { get; }
        public ICommand AddTargetCommand { get; }
        public ICommand AddMarkedCommand { get; }
        public ICommand RemoveMarkedCommand { get; }
        public ICommand RemovePickedCommand { get; }
        public ICommand AddAllCommand { get; }
        public ICommand RemoveAllCommand { get; }
        public ICommand AddTargetToMarkedCommand { get; }
        public ICommand RemoveTargetFromMarkedCommand { get; }
        public ICommand MarkRowCommand { get; }
        public ICommand OpenCommand { get; }
        public ICommand FindCommand { get; }
        public ICommand ShowBundleCommand { get; }
        public ICommand CopyCommand { get; }

        public BundleView(BundleEditor editor)
        {
            this.editor = editor;

            MarkTargetCommand = new RelayCommand(o => MarkEntries(targets), o => targets.Count > 0);
            MarkBundlesOfTargetCommand = new RelayCommand(o => MarkBundlesOf(targets), o => targets.Count > 0);
            ClearAssetsCommand = new RelayCommand(o => { editor.MarkedAssets.Clear(); ShowMarks(); }, o => MarkedAssets.Count > 0);
            ClearBundlesCommand = new RelayCommand(o => { editor.MarkedBundles.Clear(); ShowMarks(); }, o => MarkedBundles.Count > 0);

            AddTargetCommand = new RelayCommand(o => Change(targets, One(Picked), true), o => targets.Count > 0 && Picked != null);
            AddMarkedCommand = new RelayCommand(o => Change(editor.MarkedAssets, One(Picked), true), o => MarkedAssets.Count > 0 && Picked != null);
            RemoveMarkedCommand = new RelayCommand(o => Change(editor.MarkedAssets, One(Picked), false), o => MarkedAssets.Count > 0 && Picked != null);
            RemovePickedCommand = new RelayCommand(o => Change(new[] { PickedAsset.Entry }, One(Picked), false), o => PickedAsset != null && PickedAsset.IsAdded && Picked != null);
            AddAllCommand = new RelayCommand(o => Change(editor.MarkedAssets, MarkedBundles, true), o => MarkedAssets.Count > 0 && MarkedBundles.Count > 0);
            RemoveAllCommand = new RelayCommand(o => Change(editor.MarkedAssets, MarkedBundles, false), o => MarkedAssets.Count > 0 && MarkedBundles.Count > 0);
            AddTargetToMarkedCommand = new RelayCommand(o => Change(targets, MarkedBundles, true), o => targets.Count > 0 && MarkedBundles.Count > 0);
            RemoveTargetFromMarkedCommand = new RelayCommand(o => Change(targets, MarkedBundles, false), o => targets.Count > 0 && MarkedBundles.Count > 0);

            MarkRowCommand = new RelayCommand(o =>
            {
                if (o is BundleViewRow row)
                    row.IsMarked = !row.IsMarked;
            });
            OpenCommand = new RelayCommand(o =>
            {
                if (o is BundleViewAsset row)
                    App.EditorWindow.OpenAsset(row.Entry);
            });
            FindCommand = new RelayCommand(o =>
            {
                if (o is BundleViewAsset row)
                    App.EditorWindow.DataExplorer.SelectAsset(row.Entry);
            });
            ShowBundleCommand = new RelayCommand(o =>
            {
                if (o is BundleViewBundle row)
                    Pick(row.Bundle);
            });
            CopyCommand = new RelayCommand(o => BundleTabItem.Copy((o as BundleViewAsset)?.Entry.Name ?? (o as BundleViewBundle)?.FullName));
        }

        private static string Count(int count, string what) => count.ToString("N0") + " " + what + (count == 1 ? "" : "s");
        private static IEnumerable<BundleViewBundle> One(BundleViewBundle bundle) => new[] { bundle };

        // called when the tab comes to the front, since other tools change bundles too
        public void Show()
        {
            Hide();
            explorer = App.EditorWindow.DataExplorer;
            explorer.SelectionChanged += Explorer_SelectionChanged;
            targets = ReadTargets();

            all = App.AssetManager.EnumerateBundles().Select((bundle, id) => new BundleViewBundle(this, bundle, id, editor.MarkedBundles.Contains(bundle))).ToList();
            CountAssets();
            BundleEntry before = picked?.Bundle;
            picked = before == null ? null : all.FirstOrDefault(row => row.Bundle == before);
            FillBundles();
            Changed(nameof(Picked));
            FillAssets();
            ShowMarks();
        }

        public void Hide()
        {
            if (explorer != null)
                explorer.SelectionChanged -= Explorer_SelectionChanged;
            explorer = null;
        }

        public BundleType PickedType => types[KindIndex];
        public void Pick(BundleType type, BundleEntry bundle)
        {
            kindIndex = IndexOf(type);
            Changed(nameof(KindIndex));
            if (bundle != null)
                Pick(bundle);
            else
                FillBundles();
        }

        internal static int IndexOf(BundleType type) => Array.IndexOf(types, type);

        private void Pick(BundleEntry bundle)
        {
            BundleViewBundle row = all.FirstOrDefault(other => other.Bundle == bundle);
            if (row == null)
                return;
            if (IndexOf(bundle.Type) >= 0)
                kindIndex = IndexOf(bundle.Type);
            bundleFilter = "";
            Changed(nameof(KindIndex));
            Changed(nameof(BundleFilter));
            FillBundles();
            Picked = row;
            editor.ShowPicked();
        }

        private void Explorer_SelectionChanged(object sender, RoutedEventArgs e)
        {
            targets = ReadTargets();
            ShowTexts();
        }

        private static List<EbxAssetEntry> ReadTargets()
        {
            FrostyDataExplorer source = App.EditorWindow.DataExplorer;
            List<EbxAssetEntry> found = source.GetSelectedListAssets().OfType<EbxAssetEntry>().ToList();
            if (found.Count < 2)
                found = source.SelectedAsset is EbxAssetEntry entry ? new List<EbxAssetEntry> { entry } : new List<EbxAssetEntry>();
            return found;
        }

        private void CountAssets()
        {
            int[] counts = new int[all.Count];
            foreach (EbxAssetEntry entry in App.AssetManager.EnumerateEbx())
            {
                foreach (int id in entry.Bundles.Concat(entry.AddedBundles))
                {
                    if (id >= 0 && id < counts.Length)
                        counts[id]++;
                }
            }
            foreach (BundleViewBundle row in all)
                row.Count = counts[row.Id];
        }

        private void FillBundles()
        {
            string[] words = BundleFilter.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Bundles = all.Where(row => row.Bundle.Type == PickedType && words.All(word => row.FullName.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)).OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.Folder, StringComparer.OrdinalIgnoreCase).ToList();
            // the list forgets its row when it gets new ones, so it is told again
            BundleViewBundle before = picked;
            picked = null;
            Changed(nameof(Bundles));
            Changed(nameof(Picked));
            picked = before;
            Changed(nameof(Picked));
            Changed(nameof(BundlesText));
            Changed(nameof(BundlesEmptyText));
        }

        private void FillAssets()
        {
            EbxAssetEntry before = PickedAsset?.Entry;
            Assets = null;
            if (Picked != null)
            {
                Func<AssetEntry, bool> matches = FrostyDataExplorer.MakeFilter(AssetFilter);
                HashSet<EbxAssetEntry> marked = new HashSet<EbxAssetEntry>(editor.MarkedAssets);
                Assets = App.AssetManager.EnumerateEbx(Picked.Bundle).Where(entry => matches(entry)).OrderBy(entry => entry.Filename, StringComparer.OrdinalIgnoreCase).Select(entry => new BundleViewAsset(this, entry, entry.AddedBundles.Contains(Picked.Id), marked.Contains(entry))).ToList();
            }
            Changed(nameof(Assets));
            PickedAsset = before == null ? null : Assets?.FirstOrDefault(row => row.Entry == before);
            Changed(nameof(AssetsEmptyText));
            Changed(nameof(WhereText));
        }

        private void ShowTexts()
        {
            foreach (string name in new[] { nameof(BundlesText), nameof(AssetsTitle), nameof(AssetsEmptyText), nameof(WhereText), nameof(WhereTip), nameof(TargetText), nameof(TargetTip), nameof(AddMarkedText), nameof(RemoveMarkedText), nameof(AddAllText), nameof(MarkedAssetsEmptyText), nameof(MarkedBundlesEmptyText) })
                Changed(name);
            CommandManager.InvalidateRequerySuggested();
        }

        public void Mark(BundleViewRow row, bool isMarked)
        {
            if (row is BundleViewAsset asset)
            {
                editor.MarkedAssets.Remove(asset.Entry);
                if (isMarked)
                    editor.MarkedAssets.Add(asset.Entry);
            }
            else if (row is BundleViewBundle bundle)
            {
                editor.MarkedBundles.Remove(bundle.Bundle);
                if (isMarked)
                    editor.MarkedBundles.Add(bundle.Bundle);
            }
            ShowMarks();
        }

        private void MarkEntries(IEnumerable<EbxAssetEntry> entries)
        {
            editor.MarkedAssets.AddRange(entries.Except(editor.MarkedAssets).ToList());
            ShowMarks();
        }

        private void MarkBundlesOf(IEnumerable<EbxAssetEntry> entries)
        {
            List<BundleEntry> bundles = entries.SelectMany(entry => entry.EnumerateBundles()).Distinct().Select(id => App.AssetManager.GetBundleEntry(id)).ToList();
            if (bundles.Count == 0)
                App.NotificationManager.Show(TargetText + " is in no bundle");
            editor.MarkedBundles.AddRange(bundles.Except(editor.MarkedBundles).ToList());
            ShowMarks();
        }

        private void ShowMarks()
        {
            HashSet<BundleEntry> bundles = new HashSet<BundleEntry>(editor.MarkedBundles);
            HashSet<EbxAssetEntry> assets = new HashSet<EbxAssetEntry>(editor.MarkedAssets);
            foreach (BundleViewBundle row in all.Where(row => row.IsMarked != bundles.Contains(row.Bundle)))
                row.ShowMark(!row.IsMarked);
            foreach (BundleViewAsset row in (Assets ?? new List<BundleViewAsset>()).Where(row => row.IsMarked != assets.Contains(row.Entry)))
                row.ShowMark(!row.IsMarked);

            MarkedBundles = all.Where(row => row.IsMarked).OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ToList();
            MarkedAssets = editor.MarkedAssets.OrderBy(entry => entry.Filename, StringComparer.OrdinalIgnoreCase).Select(entry => new BundleViewAsset(this, entry, false, true)).ToList();
            Changed(nameof(MarkedBundles));
            Changed(nameof(MarkedAssets));
            ShowTexts();
        }

        private void Change(IEnumerable<EbxAssetEntry> entries, IEnumerable<BundleViewBundle> bundles, bool isAdd)
        {
            List<EbxAssetEntry> what = entries.ToList();
            List<BundleViewBundle> where = bundles.ToList();
            int done = what.Sum(entry => where.Count(row => isAdd ? editor.AddTo(entry, row.Bundle, row.Id) : editor.RemoveFrom(entry, row.Bundle, row.Id)));
            int left = what.Count * where.Count - done;

            string whatText = what.Count == 1 ? what[0].Filename : Count(what.Count, "asset"), whereText = where.Count == 1 ? where[0].Name : Count(where.Count, "bundle");
            string text;
            if (isAdd)
                text = done == 0 ? "Nothing to add, " + whatText + (what.Count == 1 ? " is" : " are") + " already in " + whereText : "Added " + whatText + " to " + whereText + (left == 0 ? "" : " (" + left.ToString("N0") + " of " + (done + left).ToString("N0") + " were there already)");
            else
                text = done == 0 ? "Nothing removed. Only an asset that your project added to a bundle can be taken out of it" : "Removed " + whatText + " from " + whereText + (left == 0 ? "" : " (" + left.ToString("N0") + " of " + (done + left).ToString("N0") + " were not added by your project)");
            App.Logger.Log(text);
            App.NotificationManager.Show(text);

            CountAssets();
            FillAssets();
            ShowTexts();
            App.EditorWindow.DataExplorer.RefreshItems();
            BundleTabItem.RefreshAll();
        }
    }
}
