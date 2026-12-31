using System;
using System.Collections.Generic;
using System.Linq;
using Frosty.Core;
using FrostySdk;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // things hidden from the start with a build before 28.1 could stay in the game, so a project or mod made with one is fixed when it comes into the Editor
    public static class HideRepair
    {
        // only changes the open project, its file stays as it is until the user saves. Gives back what to tell the user, null when there was nothing to do
        public static string Run()
        {
            try
            {
                return HasRooms() ? Repair() : null;
            }
            catch (Exception e)
            {
                App.Logger.LogError("Scenery Editor: the hidden things couldn't be checked: {0}", e);
                return null;
            }
        }

        internal static bool HasRooms() => ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition) && App.AssetManager.EnumerateEbx("WorldPartData", true).Any(e => Level.Skyhold.IsInside(e.Name));

        internal static void Store(Room room, string whenOpen)
        {
            List<FileChange> files = room.Prepare();
            string open = SceneryEditor.OpenTabs().Intersect(files.Select(f => f.Entry.Name)).FirstOrDefault();
            if (open != null)
                throw new PieceException(open + " is open in a tab. " + whenOpen);
            SceneryEditor.Go(files, false);
        }

        private static string Repair()
        {
            int things = 0, rooms = 0;
            List<string> left = new List<string>();
            foreach (EbxAssetEntry entry in Room.Changed(Level.Skyhold.Rooms()))
            {
                int count = 0;
                try
                {
                    count = new Room(Level.Skyhold, entry).OldHides;
                    if (count == 0)
                        continue;
                    Room room = new Room(Level.Skyhold, entry, true);
                    room.RepairHides();
                    Store(room, "It is fixed the next time you open the project.");
                    things += count;
                    rooms++;
                }
                catch (Exception e)
                {
                    if (count != 0)
                        left.Add(entry.Filename);
                    App.Logger.LogWarning("Scenery Editor: the hidden things in {0} couldn't be {1}: {2}", entry.Filename, count != 0 ? "fixed" : "checked", e.GetBaseException().Message);
                }
            }
            if (rooms == 0 && left.Count == 0)
                return null;

            string text = "Things hidden with an older Scenery Editor could still show up in the game.";
            if (rooms != 0)
                text += string.Format(" {0} of them in {1} {2} fixed now. Save your project and export your mod again so that it has the fix too.", things, rooms == 1 ? "1 room" : rooms + " rooms", things == 1 ? "is" : "are");
            if (left.Count != 0)
                text += "\n\nThe ones in " + string.Join(", ", left) + " couldn't be fixed, the log says why.";
            App.Logger.Log("Scenery Editor: {0}", text.Replace("\n\n", " "));
            return text;
        }
    }
}
