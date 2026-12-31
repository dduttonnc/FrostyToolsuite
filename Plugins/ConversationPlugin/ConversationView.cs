using Frosty.Core;
using FrostySdk.Ebx;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace ConversationPlugin
{
    public class ConversationRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public object Data { get; internal set; }
        public string Speaker { get; internal set; } = "";
        public string Text { get; internal set; } = "";
        public string FullText { get; internal set; }
        public string Tip => string.IsNullOrWhiteSpace(FullText) ? null : FullText;
        public Brush Color { get; internal set; }
        public int Depth { get; internal set; }
        public bool IsRoot { get; internal set; }
        public bool IsLink { get; internal set; }
        public bool IsDim { get; internal set; }
        public object Target { get; internal set; }
        public bool HasChildren { get; internal set; }
        private bool isOpen;
        public bool IsOpen
        {
            get => isOpen;
            internal set
            {
                if (isOpen == value)
                    return;
                isOpen = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOpen)));
            }
        }
        public double Indent => Depth * 22;
        internal ConversationRow Parent { get; set; }
    }

    // [Fork] the lines of a conversation as one list, for the Unreal layout
    public class ConversationView : INotifyPropertyChanged
    {
        private class ByReference : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }

        private static readonly Brush[] colors = new[] { "#6FA8DC", "#93C47D", "#E5B142", "#C27BA0", "#76C7C0", "#E06666", "#A58AE0", "#F6A35C", "#B8C264", "#9FB0C0" }.Select(ToBrush).ToArray();
        private static readonly Brush noColor = ToBrush("#8D8D8D");

        private readonly Func<object> getRoot;
        private readonly Action<object> showProperties;
        private readonly HashSet<object> closed = new HashSet<object>(new ByReference());
        private readonly Dictionary<string, Brush> speakers = new Dictionary<string, Brush>();
        private List<ConversationRow> all = new List<ConversationRow>();

        public event PropertyChangedEventHandler PropertyChanged;

        public ConversationView(Func<object> getRoot, Action<object> showProperties)
        {
            this.getRoot = getRoot;
            this.showProperties = showProperties;
            ExpandAllCommand = new RelayCommand(o => { closed.Clear(); Show(); });
            CollapseAllCommand = new RelayCommand(o => { closed.Clear(); closed.UnionWith(all.Where(row => row.HasChildren && !row.IsRoot).Select(row => row.Data)); Show(); });
            ToggleCommand = new RelayCommand(o => SetOpen(o as ConversationRow, !(o as ConversationRow)?.IsOpen ?? false));
            GoCommand = new RelayCommand(o => GoToTarget(o as ConversationRow), o => (o as ConversationRow)?.Target != null);
            CopyCommand = new RelayCommand(o => Copy(o as ConversationRow), o => (o as ConversationRow)?.Tip != null);
        }

        public RelayCommand ExpandAllCommand { get; }
        public RelayCommand CollapseAllCommand { get; }
        public RelayCommand ToggleCommand { get; }
        public RelayCommand GoCommand { get; }
        public RelayCommand CopyCommand { get; }

        public List<ConversationRow> Rows { get; private set; } = new List<ConversationRow>();
        public string CountText { get; private set; }
        public string EmptyText { get; private set; }

        private string filter = "";
        public string Filter
        {
            get => filter;
            set { filter = value ?? ""; Show(); }
        }

        private object pickedData;
        // the line picked in the Original layout
        public object PickedData { set => pickedData = value; }
        private bool isShowing;
        private ConversationRow picked;
        public ConversationRow Picked
        {
            get => picked;
            set
            {
                if (isShowing || value == null)
                    return;
                picked = value;
                if (!ReferenceEquals(pickedData, value.Data))
                {
                    pickedData = value.Data;
                    showProperties(value.Data);
                }
            }
        }

        public void Load()
        {
            List<ConversationRow> rows = new List<ConversationRow>();
            object root = getRoot();
            ConversationRow top = new ConversationRow { Data = root, IsRoot = true, Text = "Conversation" };
            rows.Add(top);
            AddChildren(top, rows, new HashSet<object>(new ByReference()) { root });
            all = rows;
            foreach (ConversationRow link in rows.Where(row => row.IsLink))
            {
                ConversationRow target = rows.FirstOrDefault(row => !row.IsLink && ReferenceEquals(row.Data, link.Target));
                link.Speaker = "Link";
                link.IsDim = true;
                link.Text = target == null ? "(nothing linked)" : target.Speaker + ": " + target.Text;
                link.FullText = target?.FullText;
                if (target == null)
                    link.Target = null;
            }
            if (pickedData == null)
                pickedData = root;
            Show();
        }

        private void AddChildren(ConversationRow parent, List<ConversationRow> rows, HashSet<object> seen)
        {
            if (parent.IsLink)
                return;
            foreach (PointerRef reference in ((dynamic)parent.Data).ChildNodes)
            {
                object data = reference.Internal;
                if (data == null)
                    continue;

                ConversationRow row = new ConversationRow { Data = data, Parent = parent, Depth = parent.Depth + 1, IsLink = data.GetType().Name == "ConversationLink" };
                // a line that is in here a second time only points to the first one, so a loop in the data can't go on forever
                if (!seen.Add(data))
                {
                    row.IsLink = true;
                    row.Target = data;
                }
                else if (row.IsLink)
                    row.Target = ((PointerRef)((dynamic)data).LinkedLine).Internal;
                else
                    Read(row);
                parent.HasChildren = true;
                rows.Add(row);
                AddChildren(row, rows, seen);
            }
        }

        private void Read(ConversationRow row)
        {
            dynamic text = ((dynamic)row.Data).TextReference;
            PointerRef speaker = text.Speaker;
            EbxAssetEntry entry = App.AssetManager.GetEbxEntry(speaker.External.FileGuid);
            row.Speaker = entry != null ? entry.Filename : "No-one";
            row.FullText = LocalizedStringDatabase.Current.GetString((uint)text.String.StringId);
            row.Text = string.Join(" ", row.FullText.Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
            if (row.Text.Length == 0)
            {
                row.Text = "(no text)";
                row.IsDim = true;
            }
            if (entry == null)
                row.Color = noColor;
            else if (!speakers.TryGetValue(row.Speaker, out Brush color))
                speakers.Add(row.Speaker, row.Color = colors[speakers.Count % colors.Length]);
            else
                row.Color = color;
        }

        private void Show()
        {
            string[] words = filter.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            HashSet<ConversationRow> hidden = new HashSet<ConversationRow>();
            List<ConversationRow> rows = new List<ConversationRow>();
            foreach (ConversationRow row in all)
            {
                row.IsOpen = words.Length > 0 || !closed.Contains(row.Data);
                if (words.Length > 0)
                {
                    if (!row.IsRoot && words.All(word => (row.Speaker + " " + row.Text).IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0))
                        rows.Add(row);
                    continue;
                }
                if (row.Parent != null && (hidden.Contains(row.Parent) || !row.Parent.IsOpen))
                    hidden.Add(row);
                else
                    rows.Add(row);
            }

            // the closed line takes over when the picked one is inside it
            ConversationRow next = all.FirstOrDefault(row => ReferenceEquals(row.Data, pickedData));
            while (next != null && words.Length == 0 && hidden.Contains(next))
                next = next.Parent;

            isShowing = true;
            picked = null;
            Changed(nameof(Picked));
            // new rows for the list, since the arrows changed
            Rows = rows;
            Changed(nameof(Rows));
            isShowing = false;
            Picked = next ?? all.FirstOrDefault();
            Changed(nameof(Picked));

            int count = all.Count(row => !row.IsRoot && !row.IsLink);
            int found = rows.Count(row => !row.IsRoot);
            CountText = words.Length > 0 ? $"{found:N0} of {count:N0} lines" : count == 1 ? "1 line" : $"{count:N0} lines";
            EmptyText = rows.Count == 0 ? "No line matches" : null;
            Changed(nameof(CountText));
            Changed(nameof(EmptyText));
        }

        public void SetOpen(ConversationRow row, bool isOpen)
        {
            if (row == null || !row.HasChildren || filter.Trim().Length > 0)
                return;
            if (isOpen ? closed.Remove(row.Data) : closed.Add(row.Data))
                Show();
        }

        // true when there was somewhere to go
        public bool GoToTarget(ConversationRow row)
        {
            if (row?.Target == null)
                return false;
            GoTo(row.Target);
            return true;
        }

        public void GoToParent(ConversationRow row)
        {
            if (row?.Parent != null)
                GoTo(row.Parent.Data);
        }

        private void GoTo(object data)
        {
            ConversationRow target = all.FirstOrDefault(row => !row.IsLink && ReferenceEquals(row.Data, data));
            for (ConversationRow parent = target?.Parent; parent != null; parent = parent.Parent)
                closed.Remove(parent.Data);
            if (target == null)
                return;
            filter = "";
            Changed(nameof(Filter));
            pickedData = data;
            showProperties(data);
            Show();
        }

        private static void Copy(ConversationRow row)
        {
            try
            {
                Clipboard.SetDataObject(row.FullText);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                App.Logger.LogWarning("Another program is using the clipboard, try again");
            }
        }

        private static Brush ToBrush(string color)
        {
            Brush brush = (Brush)new BrushConverter().ConvertFromInvariantString(color);
            brush.Freeze();
            return brush;
        }

        private void Changed(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
