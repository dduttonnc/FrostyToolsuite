using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace ChunkResEditorPlugin
{
    // [Fork] the two lists of the Chunk/Res Editor in the Unreal layout
    public class DataRow : ViewModel
    {
        public AssetEntry Entry { get; }
        public string FullName => Entry.Name;
        public string Name => Entry is ChunkAssetEntry ? Entry.Name : Entry.Filename;
        public string Folder => Entry is ChunkAssetEntry ? "" : Entry.Path;
        public string Type => Entry.Type;
        public bool IsModified => Entry.IsModified;
        public string BytesText => Bytes == 0 ? "" : Bytes.ToString("N0");
        public int BundleCount => Entry.Bundles.Count + Entry.AddedBundles.Count;
        public string BundlesText => BundleCount == 0 ? "" : ViewPane<DataRow>.Count(BundleCount, "bundle");

        // a chunk's own size isn't in every game's list
        public long Bytes
        {
            get
            {
                ModifiedAssetEntry changed = Entry.ModifiedEntry;
                if (changed != null && changed.OriginalSize > 0)
                    return changed.OriginalSize;
                return Entry.OriginalSize > 0 ? Entry.OriginalSize : Entry is ChunkAssetEntry chunk && chunk.LogicalSize > 0 ? chunk.LogicalSize : Entry.Size;
            }
        }

        public DataRow(AssetEntry entry) => Entry = entry;
    }

    public class DataBundleRow
    {
        public string Name { get; set; }
        public string Kind { get; set; }
        public bool IsModified { get; set; }
        public BundleEntry Bundle { get; set; }
        public string Tip => Name + (Bundle != null && EditorLinks.ShowBundle != null ? "\r\nDouble-click to open it in the Bundle Editor" : "");
    }

    public class DataPane : ViewPane<DataRow>
    {
        public string Title { get; }
        public bool HasTypes { get; }
        public string FilterTip { get; }
        public string CopyText => HasTypes ? "Copy Name" : "Copy ID";
        public DataBundleRow PickedBundle { get; set; }
        public List<DataBundleRow> BundleRows { get; private set; } = new List<DataBundleRow>();
        public string BundlesTitle { get; private set; } = "In bundles";
        public string BundlesCount => BundleRows.Count == 0 ? "" : BundleRows.Count.ToString("N0");
        public string BundlesEmptyText => Picked == null ? "Pick a row to see its bundles." : BundleRows.Count == 0 ? "In no bundle." : "";

        public ICommand ExportCommand { get; }
        public ICommand ImportCommand { get; }
        public ICommand RevertCommand { get; }
        public ICommand CopyCommand { get; }
        public ICommand OpenBundleCommand { get; }
        public ICommand CopyBundleCommand { get; }

        public DataPane(string title, string what, bool hasTypes, Func<string, Func<DataRow, bool>> search, Action export, Action import, Action revert) : base(what, search)
        {
            Title = title;
            HasTypes = hasTypes;
            FilterTip = hasTypes ? "Words from the name, or a type such as MeshSet" : "A part of the ID";
            IsModified = row => row.IsModified;
            Column(hasTypes ? "Name" : "Id", row => row.Name);
            if (hasTypes)
                Column("Type", row => row.Type);
            Column("Bytes", row => row.Bytes);
            if (!hasTypes)
                Column("In bundles", row => row.BundleCount);

            ExportCommand = new RelayCommand(o => export(), o => Picked != null);
            ImportCommand = new RelayCommand(o => import(), o => Picked != null);
            RevertCommand = new RelayCommand(o => revert(), o => Picked != null && Picked.IsModified);
            CopyCommand = new RelayCommand(o => FrostyClipboard.Current.SetText(Picked.FullName), o => Picked != null);
            OpenBundleCommand = new RelayCommand(o => EditorLinks.ShowBundle(PickedBundle.Bundle), o => PickedBundle?.Bundle != null && EditorLinks.ShowBundle != null);
            CopyBundleCommand = new RelayCommand(o => FrostyClipboard.Current.SetText(PickedBundle.Name), o => PickedBundle != null);
            PickedChanged += ShowBundles;
        }

        public void Load(IEnumerable<AssetEntry> entries) => SetAll(entries.Select(entry => new DataRow(entry)));

        public void Refresh()
        {
            foreach (DataRow row in Rows)
                row.Changed(null);
            if (IsOnlyModified)
                Fill();
            ShowBundles();
            CommandManager.InvalidateRequerySuggested();
        }

        private void ShowBundles()
        {
            BundleRows = Picked == null ? new List<DataBundleRow>() : FindBundles(Picked.Entry).ToList();
            BundlesTitle = Picked?.Entry is ChunkAssetEntry chunk && chunk.FirstMip != -1 ? "In bundles (first mip " + chunk.FirstMip + ")" : "In bundles";
            Changed(nameof(BundleRows));
            Changed(nameof(BundlesTitle));
            Changed(nameof(BundlesCount));
            Changed(nameof(BundlesEmptyText));
        }

        private static IEnumerable<DataBundleRow> FindBundles(AssetEntry entry)
        {
            if (entry is ChunkAssetEntry chunk)
            {
                if (App.FileSystemManager.GetManifestChunk(chunk.Id) != null)
                    yield return new DataBundleRow { Name = "This is a manifest chunk", Kind = "" };
                else
                {
                    foreach (int id in chunk.SuperBundles)
                        yield return new DataBundleRow { Name = App.AssetManager.GetSuperBundle(id).Name, Kind = "Super bundle" };
                }
                foreach (int id in chunk.AddedSuperBundles)
                    yield return new DataBundleRow { Name = App.AssetManager.GetSuperBundle(id).Name, Kind = "Super bundle, added by you", IsModified = true };
            }
            foreach (int id in entry.Bundles)
                yield return MakeRow(App.AssetManager.GetBundleEntry(id), false);
            foreach (int id in entry.AddedBundles)
                yield return MakeRow(App.AssetManager.GetBundleEntry(id), true);
        }

        private static DataBundleRow MakeRow(BundleEntry bundle, bool isAdded) => new DataBundleRow { Name = bundle.Name, Kind = isAdded ? "added by you" : "", IsModified = isAdded, Bundle = bundle };
    }

    public class ChunkResView : ViewModel
    {
        public DataPane Chunks { get; }
        public DataPane Resources { get; }

        public ChunkResView(FrostyChunkResEditor editor)
        {
            Chunks = new DataPane("Chunks", "chunk", false, text => row => row.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0, editor.ExportChunk, editor.ImportChunk, editor.RevertChunk);
            Resources = new DataPane("Resources", "resource", true, SearchResources, editor.ExportRes, editor.ImportRes, editor.RevertRes);
        }

        private static Func<DataRow, bool> SearchResources(string text)
        {
            Func<AssetEntry, bool> matches = FrostyDataExplorer.MakeFilter(text);
            return row => matches(row.Entry) || row.Type.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public void Load()
        {
            Chunks.Load(App.AssetManager.EnumerateChunks());
            Resources.Load(App.AssetManager.EnumerateRes());
        }

        public void Refresh()
        {
            Chunks.Refresh();
            Resources.Refresh();
        }
    }
}
