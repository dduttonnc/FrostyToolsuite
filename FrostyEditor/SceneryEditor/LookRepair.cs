using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Windows;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // what was added with a build before 28.2 never got the game's clean look, walls have moss and rough stone in the game then
    public static class LookRepair
    {
        private const string Asked = "SceneryLooksAsked";
        private const int MostAsked = 50;

        // asks first. A project once, and one with a clean look somewhere was made with a newer build
        public static bool OfferFor(string project)
        {
            List<string> asked = Config.Get(Asked, new List<string>(), ConfigScope.Game);
            if (asked.Contains(project, StringComparer.OrdinalIgnoreCase))
                return false;
            bool? isDone = Offer(null);
            if (isDone == false && project != "")
                Config.Add(Asked, asked.Concat(new[] { project }).Reverse().Take(MostAsked).Reverse().ToList(), ConfigScope.Game);
            return isDone == true;
        }

        // only what is in the files that an import brought
        public static bool OfferFor(HashSet<string> files) => Offer(files) == true;

        // null when nothing had to be looked at, false when none needs it or the user doesn't want it
        private static bool? Offer(HashSet<string> files)
        {
            try
            {
                Dictionary<EbxAssetEntry, Dictionary<Guid, EbxAssetEntry>> rooms = HideRepair.HasRooms() ? Find(files) : null;
                if (rooms == null)
                    return null;
                int count = rooms.Values.Sum(r => r.Count);
                if (count == 0)
                    return false;
                string text = (count == 1 ? "1 added thing in Skyhold looks" : count + " added things in Skyhold look") + " rougher in the game than the game's own ones around " + (count == 1 ? "it" : "them") + ". Walls have moss and rough stone on them, for example.\n\n"
                    + "Give " + (count == 1 ? "it" : "them") + " the game's clean look now? Nothing moves, and what is solid stays solid. Your project's file only changes when you save.\n\n"
                    + "You can also do this later for each one with \"Clean look\" in the Scenery Editor.";
                if (FrostyMessageBox.Show(text, "Scenery Editor", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                    return false;
                string result = Repair(rooms);
                App.Logger.Log("Scenery Editor: {0}", result.Replace("\n\n", " "));
                FrostyMessageBox.Show(result, "Scenery Editor");
                return true;
            }
            catch (Exception e)
            {
                App.Logger.LogError("Scenery Editor: the look of the added things couldn't be checked: {0}", e);
                return null;
            }
        }

        private static Dictionary<EbxAssetEntry, Dictionary<Guid, EbxAssetEntry>> Find(HashSet<string> files)
        {
            bool isWhole = true;
            Dictionary<EbxAssetEntry, List<Piece>> plain = new Dictionary<EbxAssetEntry, List<Piece>>();
            foreach (EbxAssetEntry entry in Room.Changed(Level.Skyhold.Rooms()))
            {
                try
                {
                    Room room = new Room(Level.Skyhold, entry);
                    if (files == null && room.HasFinishes)
                        return null;
                    plain[entry] = room.PlainPieces().Where(p => files == null || files.Contains(p.File.Name) || files.Contains(p.Room.Name)).ToList();
                }
                catch (Exception e)
                {
                    isWhole = false;
                    App.Logger.LogWarning("Scenery Editor: the look of the added things in {0} couldn't be checked: {1}", entry.Filename, e.GetBaseException().Message);
                }
            }
            if (plain.Values.All(p => p.Count == 0))
                return null;
            Dictionary<EbxAssetEntry, Dictionary<Guid, EbxAssetEntry>> found = new Dictionary<EbxAssetEntry, Dictionary<Guid, EbxAssetEntry>>();
            // reads all of Skyhold the first time
            FrostyTaskWindow.Show("Scenery Editor", "Checking the look of added things", task =>
            {
                foreach (KeyValuePair<EbxAssetEntry, List<Piece>> room in plain)
                {
                    Dictionary<Guid, EbxAssetEntry> finishes = new Dictionary<Guid, EbxAssetEntry>();
                    foreach (Piece piece in room.Value)
                    {
                        try
                        {
                            if (Finishes.For(Level.Skyhold, room.Key, piece) is EbxAssetEntry finish)
                                finishes[piece.Id] = finish;
                        }
                        catch (Exception e)
                        {
                            isWhole = false;
                            App.Logger.LogWarning("Scenery Editor: the look of {0} in {1} couldn't be checked: {2}", piece.Model, room.Key.Filename, e.GetBaseException().Message);
                        }
                    }
                    if (finishes.Count != 0)
                        found[room.Key] = finishes;
                }
            });
            return found.Count != 0 || isWhole ? found : null;
        }

        private static string Repair(Dictionary<EbxAssetEntry, Dictionary<Guid, EbxAssetEntry>> rooms)
        {
            int things = 0, done = 0;
            Dictionary<Room, int> changed = new Dictionary<Room, int>();
            List<string> left = new List<string>();
            void Fail(EbxAssetEntry room, Exception e)
            {
                left.Add(room.Filename);
                App.Logger.LogWarning("Scenery Editor: the added things in {0} couldn't get the clean look: {1}", room.Filename, e.GetBaseException().Message);
            }

            FrostyTaskWindow.Show("Scenery Editor", "Giving them the clean look", task =>
            {
                foreach (KeyValuePair<EbxAssetEntry, Dictionary<Guid, EbxAssetEntry>> entry in rooms)
                {
                    try
                    {
                        Room room = new Room(Level.Skyhold, entry.Key, true);
                        room.SetFinishes(entry.Value);
                        changed[room] = entry.Value.Count;
                    }
                    catch (Exception e)
                    {
                        Fail(entry.Key, e);
                    }
                }
            });
            foreach (KeyValuePair<Room, int> room in changed)
            {
                try
                {
                    HideRepair.Store(room.Key, "Close the tab first.");
                    things += room.Value;
                    done++;
                }
                catch (Exception e)
                {
                    Fail(room.Key.Entry, e);
                }
            }
            string text = done == 0 ? "" : string.Format("{0} in {1} the clean look now. Save your project and export your mod again so that it has the fix too.", things == 1 ? "1 thing" : things + " things", (done == 1 ? "1 room" : done + " rooms") + (things == 1 ? " has" : " have"));
            if (left.Count != 0)
                text += (text != "" ? "\n\n" : "") + "The ones in " + string.Join(", ", left) + " couldn't be changed, the log says why. \"Clean look\" in the Scenery Editor does it for one thing at a time.";
            return text;
        }
    }
}
