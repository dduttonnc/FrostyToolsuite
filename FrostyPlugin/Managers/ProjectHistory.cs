using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Frosty.Core.Managers
{
    // [Fork] one thing the user did to the project
    public sealed class HistoryStep
    {
        public string Text { get; internal set; }
        public DateTime Time { get; } = DateTime.Now;

        // what it was done to, files that belong to an asset aren't listed
        public IReadOnlyList<AssetEntry> Assets { get; internal set; }

        // more than values changed, as after an import
        public bool HasData => Files.Any(file => !(file.Before.Entry is EbxAssetEntry));
        public bool HasBundles => !BundlesBefore.SequenceEqual(BundlesAfter) || Files.Any(file => !file.Before.HasSameBundles(file.After));
        public bool HasOnlyBundles => Values.Count == 0 && Files.All(file => file.Before.IsListed && file.After.IsListed && file.Before.HasSameData(file.After));

        internal List<FileStep> Files;
        internal List<ValueStep> Values;
        // written again as they were, which also marks them as not saved
        internal List<AssetEntry> Same;
        internal BundleEntry[] BundlesBefore, BundlesAfter;
        internal SuperBundleEntry[] SuperBundlesBefore, SuperBundlesAfter;
        internal long Size;
        internal bool IsTyped;
        internal DateTime LastChange = DateTime.Now;

        internal sealed class FileStep
        {
            public EntryState Before, After;
        }

        // Before is null where nobody knew the values
        internal sealed class ValueStep
        {
            public EbxAsset Asset;
            public EbxState Before, After;
            // the file has another copy after the step
            public bool IsReplaced;
        }
    }

    public sealed class HistoryMove : EventArgs
    {
        public bool IsBack { get; internal set; }
        public List<HistoryStep> Steps { get; } = new List<HistoryStep>();
        public HashSet<AssetEntry> Files { get; } = new HashSet<AssetEntry>();

        // copies that have the values again from before the project changed them
        public HashSet<EbxAsset> Untouched { get; } = new HashSet<EbxAsset>();

        // files the project adds came or went
        public bool IsListChanged { get; internal set; }
    }

    // [Fork] Undo and Redo for everything that changes the project. The files tell when they are touched, and what really changed is found by comparing
    public sealed class ProjectHistory
    {
        private const int MostSteps = 200;
        private const long MostMemory = 512L << 20;
        private const int MostNewValues = 20;
        private static readonly TimeSpan TypingPause = TimeSpan.FromSeconds(2);

        // null where there is no Undo, as in the Mod Manager
        public static ProjectHistory Current { get; private set; }

        private readonly Dispatcher m_dispatcher;
        private readonly DispatcherTimer m_timer;
        private readonly HashSet<AssetEntry> m_touched = new HashSet<AssetEntry>();
        private string m_name;
        private bool m_isMoving;
        private bool m_isTyping;
        private bool m_isTyped = true;

        // the last known state of every file that was changed once
        private readonly Dictionary<AssetEntry, EntryState> m_files = new Dictionary<AssetEntry, EntryState>();
        private readonly ConditionalWeakTable<EbxAsset, StrongBox<EbxState>> m_values = new ConditionalWeakTable<EbxAsset, StrongBox<EbxState>>();
        private BundleEntry[] m_bundles = new BundleEntry[0];
        private SuperBundleEntry[] m_superBundles = new SuperBundleEntry[0];

        private readonly List<HistoryStep> m_steps = new List<HistoryStep>();
        private int m_saves;
        private int m_moves;
        private bool m_hasOtherRevert;

        public IReadOnlyList<HistoryStep> Steps => m_steps;

        // how many of them are done
        public int Position { get; private set; }

        public HistoryStep NextUndo => Position > 0 ? m_steps[Position - 1] : null;
        public HistoryStep NextRedo => Position < m_steps.Count ? m_steps[Position] : null;

        // the list of steps isn't the same any more
        public event EventHandler Changed;
        public event EventHandler<HistoryMove> Moved;

        private ProjectHistory()
        {
            m_dispatcher = Dispatcher.CurrentDispatcher;
            m_timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(250) };
            m_timer.Tick += (s, e) => CloseWhenQuiet();
        }

        public static void Start()
        {
            Current = new ProjectHistory();
            AssetEntry.Touched = Current.Touch;
            AssetManager.EditedRead = asset => Current.Know(asset);
            InputManager.Current.PreProcessInput += (s, e) =>
            {
                RoutedEvent input = e.StagingItem.Input.RoutedEvent;
                if (input == Mouse.PreviewMouseDownEvent || input == Keyboard.PreviewKeyDownEvent && !((KeyEventArgs)e.StagingItem.Input).IsRepeat)
                {
                    Current.CloseWhenFree();
                    Current.m_isTyping = input == Keyboard.PreviewKeyDownEvent && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0;
                }
            };
            // a click into another place first takes over what was typed, and that is a step of its own
            InputManager.Current.PostProcessInput += (s, e) =>
            {
                if (e.StagingItem.Input.RoutedEvent == Mouse.MouseDownEvent)
                    Current.CloseWhenFree();
            };
        }

        // what the open step is called, {0} is the asset. The first name counts, and it's dropped when nothing changes
        public static void Name(string text) => Current?.SetName(text);

        // for changes with an undo of their own, like the Scenery Editor's
        public static IDisposable Skip() => Current != null ? new Skipped(Current) : null;

        // the values an asset has before someone changes it in place
        public void Know(EbxAsset asset)
        {
            if (asset != null)
                m_values.GetValue(asset, a => new StrongBox<EbxState>(EbxState.Of(a)));
        }

        // after another project was opened
        public void Restart()
        {
            lock (m_touched)
            {
                m_touched.Clear();
                m_name = null;
            }
            m_timer.Stop();
            m_steps.Clear();
            Position = 0;
            m_files.Clear();
            m_hasOtherRevert = false;

            AssetManager am = App.AssetManager;
            // an asset of which only the data changed has nothing but its links
            IEnumerable<AssetEntry> changed = am.EnumerateEbx().Concat<AssetEntry>(am.EnumerateRes()).Concat(am.EnumerateChunks()).Where(entry => entry.IsDirectlyModified || entry.LinkedAssets.Count != 0)
                .Concat(am.EnumerateCustomAssets("legacy", true)).Concat(am.EnumerateCustomAssets("fs", true));
            HashSet<AssetEntry> entries = new HashSet<AssetEntry>();
            foreach (AssetEntry entry in changed.ToList())
                AddWithLinked(entries, entry);
            foreach (AssetEntry entry in entries)
            {
                EntryState state = EntryState.Of(entry, true);
                state.SavedIn = entry.IsDirty ? -1 : m_saves;
                m_files[entry] = state;
            }
            m_bundles = am.AddedBundles;
            m_superBundles = am.AddedSuperBundles;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        // right after the project was saved
        public void Saved()
        {
            lock (m_touched)
                m_touched.Clear();
            m_saves++;
            m_hasOtherRevert = false;
            foreach (EntryState state in m_files.Values)
                state.SavedIn = m_saves;
        }

        // the changes since the last step become a step
        public void Close()
        {
            m_dispatcher.VerifyAccess();
            m_timer.Stop();
            bool isTyped = m_isTyped;
            m_isTyped = true;
            HistoryStep step = TakeStep(true, out string name);
            if (step == null)
                return;
            step.IsTyped = isTyped && name == null;
            if (AddToLast(step))
            {
                Changed?.Invoke(this, EventArgs.Empty);
                return;
            }

            m_steps.RemoveRange(Position, m_steps.Count - Position);
            step.Assets = FindAssets(step);
            step.Text = Describe(step, name);
            m_steps.Add(step);
            Position++;
            long size = m_steps.Sum(s => s.Size);
            while (m_steps.Count > MostSteps || size > MostMemory && m_steps.Count > 1)
            {
                size -= m_steps[0].Size;
                m_steps.RemoveAt(0);
                Position--;
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }

        // text that goes into the project letter by letter is one step until there is a pause
        private bool AddToLast(HistoryStep step)
        {
            HistoryStep last = NextUndo;
            if (last == null || Position != m_steps.Count || !last.IsTyped || !step.IsTyped || step.LastChange - last.LastChange > TypingPause)
                return false;
            if (last.Files.Count != step.Files.Count || last.Files.Any(file => step.Files.All(other => other.Before.Entry != file.Before.Entry)))
                return false;
            if (last.Values.Concat(step.Values).Any(values => values.IsReplaced) || step.Values.Any(values => last.Values.All(other => other.Asset != values.Asset)))
                return false;

            last.Size = 0;
            foreach (HistoryStep.FileStep file in last.Files)
            {
                file.After = step.Files.First(other => other.Before.Entry == file.Before.Entry).After;
                last.Size += file.Before.SizeBeside(file.After);
            }
            foreach (HistoryStep.ValueStep values in last.Values)
            {
                values.After = step.Values.FirstOrDefault(other => other.Asset == values.Asset)?.After ?? values.After;
                last.Size += values.After.SizeBeside(values.Before);
            }
            last.Same = last.Same.Union(step.Same).ToList();
            last.BundlesAfter = step.BundlesAfter;
            last.SuperBundlesAfter = step.SuperBundlesAfter;
            last.LastChange = step.LastChange;
            return true;
        }

        public void Undo() => GoTo(Position - 1, true);
        public void Redo() => GoTo(Position + 1, true);
        public void GoTo(int position) => GoTo(position, false);

        private void GoTo(int position, bool isNext)
        {
            int before = Position;
            HistoryStep wanted = !isNext && position > 0 && position <= m_steps.Count ? m_steps[position - 1] : null;
            Close();
            // the step that was just closed is the one to undo
            if (isNext)
                position += position < before ? Position - before : 0;
            else if (wanted != null)
                position = m_steps.IndexOf(wanted) + 1;
            if (position < 0 || position > m_steps.Count || position == Position)
                return;

            HistoryMove move = new HistoryMove { IsBack = position < Position };
            m_isMoving = true;
            try
            {
                while (Position != position)
                {
                    HistoryStep step = move.IsBack ? m_steps[Position - 1] : m_steps[Position];
                    PutBack(step, move);
                    Position += move.IsBack ? -1 : 1;
                    move.Steps.Add(step);
                    move.Files.UnionWith(step.Files.Select(file => file.Before.Entry).Concat(step.Same));
                }
                TellFiles(move.Files);
            }
            finally
            {
                m_isMoving = false;
            }
            Moved?.Invoke(this, move);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void PutBack(HistoryStep step, HistoryMove move)
        {
            bool isBack = move.IsBack;
            AssetManager am = App.AssetManager;
            // what differs from the step by now would be lost, so it goes along
            foreach (HistoryStep.FileStep file in step.Files)
            {
                EntryState now = EntryState.Of(file.Before.Entry, am.IsListed(file.Before.Entry));
                now.SavedIn = -1;
                if (isBack && !now.IsSameAs(file.After))
                    file.After = now;
                else if (!isBack && !now.IsSameAs(file.Before))
                    file.Before = now;
            }

            if (!(isBack ? step.BundlesBefore : step.BundlesAfter).SequenceEqual(am.AddedBundles))
                am.AddedBundles = isBack ? step.BundlesBefore : step.BundlesAfter;
            if (!(isBack ? step.SuperBundlesBefore : step.SuperBundlesAfter).SequenceEqual(am.AddedSuperBundles))
                am.AddedSuperBundles = isBack ? step.SuperBundlesBefore : step.SuperBundlesAfter;
            m_bundles = am.AddedBundles;
            m_superBundles = am.AddedSuperBundles;

            // far from what a few edits count up to, pictures of an older state are known by it
            m_moves += 1000;
            foreach (HistoryStep.FileStep file in step.Files)
            {
                EntryState wanted = isBack ? file.Before : file.After;
                wanted.PutBack(m_moves);
                move.IsListChanged |= am.IsListed(wanted.Entry) != wanted.IsListed;
                am.SetListed(wanted.Entry, wanted.IsListed);
                m_files[wanted.Entry] = wanted;
            }

            foreach (HistoryStep.ValueStep values in step.Values)
            {
                EbxState wanted = isBack ? values.Before : values.After;
                EbxState expected = isBack ? values.After : values.Before;
                EbxState now = EbxState.Of(values.Asset, expected ?? wanted);
                if (isBack)
                    values.After = now;
                else
                    values.Before = now;
                if (wanted == null)
                    continue;
                wanted.PutBack(values.Asset, now);
                m_values.GetOrCreateValue(values.Asset).Value = wanted;
                if (isBack && !values.IsReplaced)
                    move.Untouched.Add(values.Asset);
            }
        }

        private void TellFiles(HashSet<AssetEntry> files)
        {
            foreach (AssetEntry entry in files)
                entry.IsDirty = false;
            foreach (AssetEntry entry in files)
            {
                if (!m_files.TryGetValue(entry, out EntryState state) || !state.IsListed)
                    continue;
                // this tells the ones who listen to the file as well
                if (state.IsChanged && state.SavedIn != m_saves)
                    entry.IsDirty = true;
                else
                    entry.OnModified();
            }
            App.AssetManager.HasUnsavedRevert = m_hasOtherRevert || HasUnsavedRevert();
        }

        private bool HasUnsavedRevert() => m_files.Values.Any(state => !state.IsChanged && state.SavedIn != m_saves);

        private void Touch(AssetEntry entry)
        {
            if (m_isMoving)
                return;
            lock (m_touched)
                m_touched.Add(entry);
            m_isTyped &= m_isTyping && m_dispatcher.CheckAccess();
            Wait();
        }

        private void SetName(string text)
        {
            lock (m_touched)
                m_name = m_name ?? text;
            Wait();
        }

        private void Wait()
        {
            if (m_dispatcher.CheckAccess())
            {
                m_timer.Stop();
                m_timer.Start();
            }
            else if (!m_timer.IsEnabled)
            {
                m_dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(m_timer.Start));
            }
        }

        // a drag is one step
        private void CloseWhenQuiet()
        {
            MouseDevice mouse = InputManager.Current.PrimaryMouseDevice;
            if (mouse.LeftButton == MouseButtonState.Released && mouse.RightButton == MouseButtonState.Released && mouse.MiddleButton == MouseButtonState.Released)
                CloseWhenFree();
        }

        // an import with its windows is one step
        private void CloseWhenFree()
        {
            if (m_timer.IsEnabled && !m_isMoving && !ComponentDispatcher.IsThreadModal)
                Close();
        }

        private static void AddWithLinked(HashSet<AssetEntry> entries, AssetEntry first)
        {
            Stack<AssetEntry> left = new Stack<AssetEntry>();
            left.Push(first);
            while (left.Count > 0)
            {
                AssetEntry entry = left.Pop();
                if (entry == null || !entries.Add(entry))
                    continue;
                foreach (AssetEntry linked in entry.LinkedAssets.ToArray())
                    left.Push(linked);
            }
        }

        // null when nothing is different. From here on the project as it is now is the last known state
        private HistoryStep TakeStep(bool canUndo, out string name)
        {
            List<AssetEntry> touched;
            lock (m_touched)
            {
                touched = m_touched.ToList();
                m_touched.Clear();
                name = m_name;
                m_name = null;
            }

            HashSet<AssetEntry> entries = new HashSet<AssetEntry>();
            foreach (AssetEntry entry in touched)
            {
                AddWithLinked(entries, entry);
                if (m_files.TryGetValue(entry, out EntryState known))
                {
                    foreach (AssetEntry linked in known.Linked)
                        AddWithLinked(entries, linked);
                }
            }

            AssetManager am = App.AssetManager;
            HistoryStep step = new HistoryStep { Files = new List<HistoryStep.FileStep>(), Values = new List<HistoryStep.ValueStep>(), Same = new List<AssetEntry>() };
            bool isUnknown = false;
            int newValues = 0;
            foreach (AssetEntry entry in entries)
            {
                if (!m_files.TryGetValue(entry, out EntryState before))
                    before = EntryState.GameOf(entry, m_saves);
                EntryState after = EntryState.Of(entry, am.IsListed(entry));
                bool isSame = after.IsSameAs(before);

                HistoryStep.ValueStep values = null;
                if (after.DataObject is EbxAsset asset)
                {
                    EbxState known = m_values.TryGetValue(asset, out StrongBox<EbxState> box) ? box.Value : null;
                    // without the values from before only a new copy can be told apart
                    if (known == null && before.DataObject == asset && before.Changes != after.Changes)
                        isUnknown = true;
                    if (known != null || canUndo && newValues++ < MostNewValues)
                    {
                        EbxState now = EbxState.Of(asset, known);
                        if (now != known)
                            values = new HistoryStep.ValueStep { Asset = asset, Before = known, After = now };
                        m_values.GetOrCreateValue(asset).Value = now;
                        isSame &= known == null || now.HasSameValues(known);
                    }
                }
                if (isSame)
                {
                    step.Same.Add(entry);
                    continue;
                }

                after.SavedIn = -1;
                m_files[entry] = after;
                step.Files.Add(new HistoryStep.FileStep { Before = before, After = after });
                step.Size += before.SizeBeside(after);
                if (values != null)
                {
                    step.Values.Add(values);
                    step.Size += values.After.SizeBeside(values.Before);
                }
                // an open tab may still hold the copy that was replaced
                if (before.DataObject is EbxAsset old && old != after.DataObject && m_values.TryGetValue(old, out StrongBox<EbxState> kept))
                    step.Values.Add(new HistoryStep.ValueStep { Asset = old, Before = kept.Value, After = kept.Value, IsReplaced = true });
            }

            step.BundlesBefore = m_bundles;
            step.SuperBundlesBefore = m_superBundles;
            step.BundlesAfter = m_bundles = am.AddedBundles;
            step.SuperBundlesAfter = m_superBundles = am.AddedSuperBundles;
            if (am.HasUnsavedRevert && !HasUnsavedRevert())
                m_hasOtherRevert = true;

            if (isUnknown)
            {
                App.Logger.LogWarning("The last change can't be undone, and neither can the ones before it: a tool changed an asset in a way Undo can't follow.");
                m_steps.Clear();
                Position = 0;
                Changed?.Invoke(this, EventArgs.Empty);
                return null;
            }
            return step.Files.Count > 0 ? step : null;
        }

        private static List<AssetEntry> FindAssets(HistoryStep step)
        {
            HashSet<AssetEntry> linked = new HashSet<AssetEntry>(step.Files.SelectMany(file => file.Before.Linked.Concat(file.After.Linked)));
            List<AssetEntry> found = new List<AssetEntry>();
            foreach (AssetEntry entry in step.Files.Select(file => file.Before.Entry))
            {
                AssetEntry asset = entry is ResAssetEntry ? App.AssetManager.GetEbxEntry(entry.Name) ?? entry : entry;
                if (asset is EbxAssetEntry || !linked.Contains(entry))
                    found.Add(asset);
            }
            return found.Distinct().OrderBy(entry => entry is EbxAssetEntry ? 0 : 1).ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static string Describe(HistoryStep step, string name)
        {
            bool isText = step.Assets.All(asset => asset is ResAssetEntry res && res.ResType == (uint)ResourceType.LocalizedStringResource);
            string what = isText ? "Game Texts" : step.Assets.Count == 1 ? step.Assets[0].Filename : step.Assets.Count.ToString("N0") + " Assets";
            if (name != null)
                return name.Replace("{0}", what);
            if (step.HasOnlyBundles)
                return "Change Bundles of " + what;
            HashSet<AssetEntry> assets = new HashSet<AssetEntry>(step.Assets);
            List<HistoryStep.FileStep> files = step.Files.Where(file => assets.Contains(file.Before.Entry)).ToList();
            if (files.Count == 0)
                files = step.Files;
            return (files.All(file => !file.Before.IsListed) ? "Add " : files.All(file => !file.After.IsListed) ? "Remove " : files.All(file => !file.After.IsChanged) ? "Revert " : "Change ") + what;
        }

        private void DropFor(HashSet<AssetEntry> files)
        {
            m_steps.RemoveRange(Position, m_steps.Count - Position);
            int last = m_steps.FindLastIndex(step => step.Files.Any(file => files.Contains(file.Before.Entry)));
            m_steps.RemoveRange(0, last + 1);
            Position = m_steps.Count;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private sealed class Skipped : IDisposable
        {
            private readonly ProjectHistory m_history;

            public Skipped(ProjectHistory history)
            {
                m_history = history;
                m_history.m_dispatcher.Invoke(m_history.Close);
            }

            public void Dispose() => m_history.m_dispatcher.Invoke(Drop);

            private void Drop()
            {
                m_history.m_timer.Stop();
                HistoryStep step = m_history.TakeStep(false, out _);
                if (step != null)
                    m_history.DropFor(new HashSet<AssetEntry>(step.Files.Select(file => file.Before.Entry)));
            }
        }
    }
}
