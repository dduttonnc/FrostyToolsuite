using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Frosty.Core;
using Frosty.Core.Managers;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // a file before and after a change. Null is the game's own
    public class FileChange
    {
        private readonly EbxAsset before;
        private readonly EbxAsset after;
        private readonly byte[] beforeHash;
        private readonly byte[] afterHash;

        public EbxAssetEntry Entry { get; }

        public FileChange(EbxAssetEntry entry, EbxAsset inBefore, EbxAsset inAfter, byte[] afterData)
        {
            Entry = entry;
            before = inBefore;
            after = inAfter;
            beforeHash = before != null ? HashOf(before) : null;
            afterHash = HashOf(afterData);
        }

        // false once something else changed the file. A tab changes it in place, so what is in it counts too
        public bool CanGo(bool back)
        {
            if (Entry.IsLocked)
                return false;
            EbxAsset now = Entry.ModifiedEntry?.DataObject as EbxAsset;
            return now == (back ? after : before) && (now == null || HashOf(now).SequenceEqual(back ? afterHash : beforeHash));
        }

        public void Go(bool back)
        {
            EbxAsset wanted = back ? before : after;
            using (ProjectHistory.Skip())
            {
                if (wanted != null)
                    App.AssetManager.ModifyEbx(Entry.Name, wanted);
                else
                    App.AssetManager.RevertAsset(Entry, Entry.AddedBundles.Count != 0);
            }
        }

        private byte[] HashOf(EbxAsset asset) => HashOf(RoomFile.Write(Entry, asset, EbxWriteFlags.None));

        private static byte[] HashOf(byte[] data)
        {
            using (SHA1 hash = SHA1.Create())
                return hash.ComputeHash(data);
        }
    }

    // one step for Undo, with the piece it was about
    public class Change
    {
        public EbxAssetEntry Room { get; set; }
        public Guid Id { get; set; }

        // null where it isn't in the project
        public Piece Before { get; set; }
        public Piece After { get; set; }
        public List<FileChange> Files { get; set; }

        // a second piece that changed in the same step
        public Change Also { get; set; }

        // a few words for the list of steps
        public string Text
        {
            get
            {
                string name = (After ?? Before)?.Model ?? "";
                if (IsAsInGame(After))
                    return (Before?.IsGames == true || Before?.From != null ? "Put back " : "Remove ") + name;
                if (Before == null && After.From == null && !After.IsGames)
                    return "Add " + name;
                if ((Before ?? After.From) is Piece was && was.ModelPath != After.ModelPath)
                    return "Swap " + was.Model + " for " + name;
                // what it stands for is hidden, that is no change of its own
                if (Before == null ? After.Shown != PieceShown.Always : !After.HasSameStory(Before))
                    return After.Shown == PieceShown.Never ? "Hide " + name
                        : After.Shown == PieceShown.Always ? "Show " + name
                        : (After.Shown == PieceShown.UntilStep ? "Hide " : "Show ") + name + " from " + After.Step?.Name;
                // of what it stands for only the place is known
                if (Before == null)
                    return (After.From == null || Differ(After.From.Transform.Position, After.Transform.Position) ? "Move " : "Change ") + name;
                PieceTransform a = Before.Transform, b = After.Transform;
                List<string> done = new List<string>();
                if (Differ(a.Position, b.Position))
                    done.Add("move");
                if (Differ(a.Rotation, b.Rotation))
                    done.Add("turn");
                if (Differ(a.Size, b.Size))
                    done.Add("resize");
                if (done.Count == 0)
                    return Before.Finish != After.Finish ? (After.Finish != null ? "Clean look for " : "Plain look for ") + name : "Change " + name;
                string text = string.Join(" and ", done);
                return char.ToUpperInvariant(text[0]) + text.Substring(1) + " " + name;
            }
        }

        private static bool IsAsInGame(Piece piece) => piece == null || piece.IsGames && piece.Shown == PieceShown.Always && !piece.IsMoved;

        private static bool Differ(Triple a, Triple b) => Math.Abs(a.X - b.X) > 0.0005 || Math.Abs(a.Y - b.Y) > 0.0005 || Math.Abs(a.Z - b.Z) > 0.0005;
    }

    // what was changed in the open project, and what of it isn't saved yet. Stays when the window closes
    public class History
    {
        private const int MostSteps = 50;

        private static History current;

        private readonly object project;
        private readonly List<Change> changes = new List<Change>();
        private int position;
        private int savedPosition;

        // unsaved pieces whose steps are gone, the way they were saved
        private readonly Dictionary<Guid, Change> older = new Dictionary<Guid, Change>();
        private readonly Dictionary<EbxAssetEntry, List<Piece>> drafts = new Dictionary<EbxAssetEntry, List<Piece>>();

        public IReadOnlyList<Change> Changes => changes;

        // how many of them are done
        public int Position => position;

        public Change LastDone => position > 0 ? changes[position - 1] : null;
        public bool IsDone(Change change) => changes.IndexOf(change, 0, position) != -1;
        public Change NextUndone => position < changes.Count ? changes[position] : null;

        // what the check found and an export doesn't ask about again
        public List<SceneryCheck.Finding> Seen { get; } = new List<SceneryCheck.Finding>();

        private History(object inProject)
        {
            project = inProject;
        }

        public static History Of(object project)
        {
            if (current?.project != project)
                current = new History(project);
            return current;
        }

        // new pieces without a model, they aren't in the project yet
        public List<Piece> DraftsIn(EbxAssetEntry room)
        {
            if (!drafts.TryGetValue(room, out List<Piece> found))
                drafts[room] = found = new List<Piece>();
            return found;
        }

        public void Add(Change change)
        {
            if (savedPosition > position)
                KeepSaved();
            changes.RemoveRange(position, changes.Count - position);
            changes.Add(change);
            position++;
            if (changes.Count <= MostSteps)
                return;
            if (savedPosition == 0)
                KeepSaved(1);
            changes.RemoveAt(0);
            position--;
            savedPosition--;
        }

        public void Move(bool back) => position += back ? -1 : 1;

        public void MarkSaved()
        {
            older.Clear();
            savedPosition = position;
        }

        // the steps don't fit the files any more
        public void DropSteps()
        {
            KeepSaved();
            changes.Clear();
            position = savedPosition = 0;
        }

        // every piece touched since the project was saved, the way it was then
        public Dictionary<Guid, Change> SavedPieces()
        {
            Dictionary<Guid, Change> saved = new Dictionary<Guid, Change>(older);
            for (int i = savedPosition; i < position; i++)
                Keep(saved, changes[i], changes[i].Before);
            for (int i = savedPosition - 1; i >= position; i--)
                Keep(saved, changes[i], changes[i].After);
            return saved;
        }

        private void KeepSaved(int steps = MostSteps)
        {
            for (int i = savedPosition; i < Math.Min(position, savedPosition + steps); i++)
                Keep(older, changes[i], changes[i].Before);
            for (int i = savedPosition - 1; i >= position; i--)
                Keep(older, changes[i], changes[i].After);
            savedPosition = savedPosition > position ? position : Math.Min(position, savedPosition + steps);
        }

        private static void Keep(Dictionary<Guid, Change> saved, Change change, Piece state)
        {
            void KeepOne(Guid id, EbxAssetEntry room, Piece saw)
            {
                if (!saved.ContainsKey(id))
                    saved[id] = new Change { Room = room ?? change.Room, Id = id, Before = saw?.Id == id ? saw : null };
            }

            if (change.Also != null)
                Keep(saved, change.Also, state == change.Before ? change.Also.Before : change.Also.After);
            KeepOne(change.Id, (change.After ?? change.Before)?.Room, state);
            // a hidden thing that gets a story step goes on as a copy with another id, and so does one that goes into another room
            foreach (Piece piece in new[] { change.Before, change.After }.Where(p => p != null))
            {
                KeepOne(piece.Id, piece.Room, state);
                if (piece.From != null)
                    KeepOne(piece.From.Id, piece.From.Room, state?.From);
            }
        }
    }
}
