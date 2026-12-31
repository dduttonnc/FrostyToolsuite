using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Windows;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

namespace LocalizedStringPlugin
{
    // [Fork] the strings in the Unreal layout, with the text of the picked one open for typing
    public class StringRow : ViewModel
    {
        public uint Id { get; }
        public string IdText { get; }
        public string Text { get; private set; }
        public string OneLine => string.Join(" ", Text.Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
        public bool IsModified { get; private set; }

        public StringRow(uint id, bool isModified)
        {
            Id = id;
            IdText = id.ToString("X8");
            Text = LocalizedStringDatabase.Current.GetString(id) ?? "";
            IsModified = isModified;
        }

        public void Refresh() => Refresh(LocalizedStringDatabase.Current.isStringEdited(Id));

        public void Refresh(bool isModified)
        {
            string text = LocalizedStringDatabase.Current.GetString(Id) ?? "";
            if (text == Text && isModified == IsModified)
                return;
            Text = text;
            IsModified = isModified;
            Changed(null);
        }
    }

    public class StringView : ViewPane<StringRow>
    {
        private static string copied;

        private StringRow shown;
        private string typed = "";
        // counts as soon as the box loses the focus or something else is picked
        public string Typed
        {
            get => typed;
            set
            {
                typed = value ?? "";
                Changed();
            }
        }

        public string Title => Picked == null ? "Pick a string" : "String " + Picked.IdText;
        public bool HasPicked => Picked != null;
        public string[] Kinds { get; } = { "All strings", "Only modified strings", "Only unmodified strings" };

        private int kindIndex;
        public int KindIndex
        {
            get => IsOnlyModified ? kindIndex : 0;
            set
            {
                kindIndex = value;
                IsModified = row => row.IsModified == (kindIndex == 1);
                if (IsOnlyModified == (kindIndex != 0))
                    Fill();
                else
                    IsOnlyModified = kindIndex != 0;
                Changed();
            }
        }

        // the strings of the picked kind, for the lists that are exported
        public List<uint> Ids => All.Where(row => !IsOnlyModified || IsModified(row)).Select(row => row.Id).OrderBy(id => id).ToList();

        public ICommand RevertCommand { get; }
        public ICommand CopyCommand { get; }
        public ICommand CopyIdCommand { get; }
        public ICommand PasteCommand { get; }

        public StringView() : base("string", Search)
        {
            Column("ID", row => row.IdText).Column("Text", row => row.OneLine);
            PickedChanged += ShowPicked;

            RevertCommand = new RelayCommand(o => Revert(), o => Picked != null && Picked.IsModified);
            CopyCommand = new RelayCommand(o => copied = Typed, o => Picked != null);
            CopyIdCommand = new RelayCommand(o => FrostyClipboard.Current.SetText(Picked.IdText), o => Picked != null);
            PasteCommand = new RelayCommand(o =>
            {
                Typed = copied;
                Commit();
            }, o => Picked != null && copied != null);
        }

        // a part of the text, a part of the hex ID, or the whole ID as a decimal number
        private static Func<StringRow, bool> Search(string text)
        {
            string hex = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text.Substring(2) : text;
            bool isNumber = uint.TryParse(text, NumberStyles.None, null, out uint id);
            return row => row.Text.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 || row.IdText.IndexOf(hex, StringComparison.OrdinalIgnoreCase) >= 0 || isNumber && row.Id == id;
        }

        public void Load()
        {
            Commit();
            uint? before = Picked?.Id;
            List<StringRow> rows = new List<StringRow>();
            FrostyTaskWindow.Show("Loading strings", "", (task) =>
            {
                HashSet<uint> modified = new HashSet<uint>(LocalizedStringDatabase.Current.EnumerateModifiedStrings());
                rows = LocalizedStringDatabase.Current.EnumerateStrings().Distinct().Select(id => new StringRow(id, modified.Contains(id))).ToList();
            });
            SetAll(rows);
            if (before != null)
                Picked = Rows.Find(row => row.Id == before);
        }

        // the strings may have changed elsewhere, such as in another tab
        public void Refresh()
        {
            Commit();
            HashSet<uint> modified = new HashSet<uint>(LocalizedStringDatabase.Current.EnumerateModifiedStrings());
            foreach (StringRow row in All)
                row.Refresh(modified.Contains(row.Id));
            // before Fill, which may pick another string and would save the old text over the new one
            if (shown != null)
                Typed = shown.Text;
            if (IsOnlyModified)
                Fill();
        }

        public void Commit()
        {
            if (shown == null || typed == shown.Text)
                return;

            // the game's own strings have single line ends
            string text = shown.Text.Contains("\r\n") ? typed : typed.Replace("\r\n", "\n");
            if (text != shown.Text)
                LocalizedStringDatabase.Current.SetString(shown.Id, text);
            shown.Refresh();
            if (shown == Picked)
                Typed = shown.Text;
            CommandManager.InvalidateRequerySuggested();
        }

        private void Revert()
        {
            LocalizedStringDatabase.Current.RevertString(Picked.Id);
            Picked.Refresh();
            Typed = Picked.Text;
            if (IsOnlyModified)
                Fill();
            CommandManager.InvalidateRequerySuggested();
        }

        private void ShowPicked()
        {
            Commit();
            shown = Picked;
            Typed = shown?.Text;
            Changed(nameof(Title));
            Changed(nameof(HasPicked));
        }
    }
}
