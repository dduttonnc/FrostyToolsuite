using Frosty.Core;
using Frosty.Core.Controls;
using System;
using System.Linq;
using System.Windows.Input;
using TestPlugin.Managers;

namespace TestPlugin.Controls
{
    // [Fork] the InitFS files in the Unreal layout
    public class FsRow : ViewModel
    {
        public FsFileEntry Entry { get; }
        public string Name => Entry.Name;
        public bool IsModified => Entry.IsModified;
        public FsRow(FsFileEntry entry) => Entry = entry;
    }

    public class FsView : ViewPane<FsRow>
    {
        private string text = "";
        public string Text
        {
            get => text;
            set
            {
                if (Picked == null || text == value)
                    return;
                text = value;
                if (InitFSViewer.SaveText(Picked.Entry, text))
                {
                    Picked.Changed(null);
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public string Title => Picked?.Name ?? "Pick a file";
        public bool HasPicked => Picked != null;
        public ICommand RevertCommand { get; }
        public ICommand CopyCommand { get; }

        public FsView() : base("file", words => row => row.Name.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0)
        {
            Column("Name", row => row.Name);
            IsModified = row => row.IsModified;
            SetAll(App.AssetManager.EnumerateCustomAssets("fs").OfType<FsFileEntry>().Select(entry => new FsRow(entry)));
            PickedChanged += ShowText;

            RevertCommand = new RelayCommand(o => Revert(), o => Picked != null && Picked.IsModified);
            CopyCommand = new RelayCommand(o => FrostyClipboard.Current.SetText(Picked.Name), o => Picked != null);
        }

        // the project may have been closed or another one opened since
        public void Refresh()
        {
            foreach (FsRow row in All)
                row.Changed(null);
            if (IsOnlyModified)
                Fill();
            ShowText();
        }

        private void Revert()
        {
            App.AssetManager.RevertAsset(Picked.Entry, suppressOnModify: false);
            Picked.Changed(null);
            if (IsOnlyModified)
                Fill();
            else
                ShowText();
        }

        private void ShowText()
        {
            text = Picked == null ? "" : InitFSViewer.ReadText(Picked.Entry);
            Changed(nameof(Text));
            Changed(nameof(Title));
            Changed(nameof(HasPicked));
        }
    }
}
