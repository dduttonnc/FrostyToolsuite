using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;
using Frosty.Core;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // where the player has to be for the game to have a room loaded, from the level's own files
    public class LoadAreas
    {
        private class Area
        {
            public Point[] Corners;
            public double Bottom;
            public double Top;

            public bool IsOver(Point3D spot)
            {
                bool isIn = false;
                for (int i = 0, j = Corners.Length - 1; i < Corners.Length; j = i++)
                {
                    Point a = Corners[i], b = Corners[j];
                    if (a.Y > spot.Z != b.Y > spot.Z && spot.X < (b.X - a.X) * (spot.Z - a.Y) / (b.Y - a.Y) + a.X)
                        isIn = !isIn;
                }
                return isIn;
            }

            public double AwayFrom(double height) => Math.Max(0, Math.Max(Bottom - height, height - Top));
        }

        private static readonly Dictionary<Level, LoadAreas> Known = new Dictionary<Level, LoadAreas>();

        private readonly HashSet<Area> all = new HashSet<Area>();

        // the rooms that aren't in here come with the story or an upgrade. No list = always loaded
        private readonly Dictionary<string, HashSet<Area>> byRoom = new Dictionary<string, HashSet<Area>>(StringComparer.OrdinalIgnoreCase);

        // only a part of these areas at some story steps
        private readonly HashSet<string> sometimes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static LoadAreas Of(Level level)
        {
            if (!Known.TryGetValue(level, out LoadAreas areas))
            {
                Known[level] = areas = new LoadAreas();
                try
                {
                    areas.Read(level);
                }
                catch (Exception e)
                {
                    areas.all.Clear();
                    areas.byRoom.Clear();
                    App.Logger.LogWarning("Scenery Editor: when the game loads which room isn't known: {0}", e.Message);
                }
            }
            return areas;
        }

        private void Read(Level level)
        {
            Dictionary<Guid, object> objects = new Dictionary<Guid, object>();
            List<object> links = new List<object>();
            Queue<string> rooms = new Queue<string>();
            foreach (string name in level.AlwaysLoaded)
            {
                byRoom[name] = null;
                foreach (EbxAsset file in FilesOf(level, name))
                {
                    links.AddRange(((IEnumerable<object>)Enumerable.Cast<object>(((dynamic)file.RootObject).LinkConnections)));
                    foreach (object obj in file.Objects.Where(o => RoomFile.IdOf(o) != Guid.Empty))
                        objects[RoomFile.IdOf(obj)] = obj;
                }
            }

            // a trigger links to the areas it watches and to the rooms it loads
            Dictionary<Guid, HashSet<Area>> areasOf = new Dictionary<Guid, HashSet<Area>>();
            Dictionary<string, List<Guid>> triggersOf = new Dictionary<string, List<Guid>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<Guid, Area> known = new Dictionary<Guid, Area>();
            foreach (dynamic link in links)
            {
                Guid from = IdOf(link.Source), to = IdOf(link.Target);
                if (!objects.TryGetValue(from, out object trigger) || !trigger.GetType().Name.EndsWith("StreamingTriggerEntityData") || !objects.TryGetValue(to, out object target))
                    continue;
                if (target.GetType().Name == "SubWorldReferenceObjectData")
                {
                    string room = NameOf(target);
                    if (!triggersOf.TryGetValue(room, out List<Guid> triggers))
                        triggersOf[room] = triggers = new List<Guid>();
                    triggers.Add(from);
                }
                else if (target.GetType().Name == "VolumeVectorShapeData")
                {
                    if (!known.TryGetValue(to, out Area area))
                        known[to] = area = ReadArea(target);
                    if (!areasOf.TryGetValue(from, out HashSet<Area> areas))
                        areasOf[from] = areas = new HashSet<Area>();
                    areas.Add(area);
                }
            }
            foreach (KeyValuePair<string, List<Guid>> room in triggersOf)
            {
                HashSet<Area> areas = new HashSet<Area>(room.Value.Where(areasOf.ContainsKey).SelectMany(t => areasOf[t]));
                if (areas.Count == 0)
                    continue;
                byRoom[room.Key] = areas;
                all.UnionWith(areas);
                rooms.Enqueue(room.Key);
            }

            // a room inside another one can only be there together with it
            foreach (object obj in objects.Values)
                AddInner(obj, null, rooms);
            while (rooms.Count != 0)
            {
                string outer = rooms.Dequeue();
                foreach (object obj in FilesOf(level, outer).SelectMany(f => f.Objects))
                    AddInner(obj, outer, rooms);
            }
        }

        private void AddInner(object obj, string outer, Queue<string> rooms)
        {
            if (obj.GetType().Name != "SubWorldReferenceObjectData" || !NameOf(obj).StartsWith("art_", StringComparison.OrdinalIgnoreCase) || byRoom.ContainsKey(NameOf(obj)))
                return;
            bool isAlways = ((dynamic)obj).AutoLoad;
            if (!isAlways && outer == null)
                return;
            string room = NameOf(obj);
            byRoom[room] = outer != null ? byRoom[outer] : null;
            if (!isAlways || outer != null && sometimes.Contains(outer))
                sometimes.Add(room);
            rooms.Enqueue(room);
        }

        private static string NameOf(object subWorld)
        {
            string bundle = ((object)((dynamic)subWorld).BundleName).ToString();
            return bundle.Substring(bundle.LastIndexOf('/') + 1);
        }

        private static Guid IdOf(PointerRef pointer) => pointer.Type == PointerRefType.External ? pointer.External.ClassGuid : pointer.Type == PointerRefType.Internal ? RoomFile.IdOf(pointer.Internal) : Guid.Empty;

        // a room and its layers the way the game has them
        private static IEnumerable<EbxAsset> FilesOf(Level level, string room)
        {
            EbxAsset root = FileOf(App.AssetManager.GetEbxEntry(level.Path + room));
            if (root == null)
                yield break;
            yield return root;
            foreach (dynamic obj in root.Objects.Where(o => o.GetType().Name == "WorldPartReferenceObjectData"))
            {
                PointerRef blueprint = obj.Blueprint;
                EbxAsset layer = blueprint.Type == PointerRefType.External ? FileOf(App.AssetManager.GetEbxEntry(blueprint.External.FileGuid)) : null;
                if (layer != null)
                    yield return layer;
            }
        }

        private static EbxAsset FileOf(EbxAssetEntry entry)
        {
            try
            {
                EbxAsset file = entry != null ? App.AssetManager.GetEbx(entry, true) : null;
                return file?.IsValid == true ? file : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Area ReadArea(dynamic shape)
        {
            List<Point> corners = new List<Point>();
            double bottom = double.MaxValue;
            foreach (dynamic point in shape.Points)
            {
                corners.Add(new Point(point.x, point.z));
                bottom = Math.Min(bottom, point.y);
            }
            return new Area { Corners = corners.ToArray(), Bottom = bottom, Top = bottom + (float)shape.Height };
        }

        // what is high up on a wall belongs to the area below it
        private List<Area> At(Point3D spot)
        {
            List<Area> over = all.Where(a => a.IsOver(spot)).ToList();
            double nearest = over.Count != 0 ? Math.Max(1, over.Min(a => a.AwayFrom(spot.Y))) : 0;
            return over.Where(a => a.AwayFrom(spot.Y) <= nearest).ToList();
        }

        private bool IsLoaded(string room, List<Area> at) => at.Count == 0 || !byRoom.TryGetValue(room, out HashSet<Area> areas) || areas == null || at.Any(areas.Contains);

        // for someone who stands there. True when it isn't known
        public bool IsLoaded(string room, Point3D spot) => IsLoaded(room, At(spot));

        // whether other things than its own can go into a room
        public bool IsSteady(string room) => byRoom.ContainsKey(room) && !sometimes.Contains(room);

        public bool IsAlwaysLoaded(string room) => byRoom.TryGetValue(room, out HashSet<Area> areas) && areas == null && !sometimes.Contains(room);

        public const int Places = 17;

        // from how many places around a spot the game has a room loaded, only counting where it has the other room too. 0 when it hasn't at the spot itself
        public int Coverage(string room, Point3D spot, string of)
        {
            if (!IsLoaded(room, spot))
                return 0;
            int count = 1;
            foreach (double away in new[] { 8.0, 20.0 })
            {
                for (int i = 0; i < 8; i++)
                {
                    List<Area> at = At(spot + new Vector3D(Math.Cos(i * Math.PI / 4), 0, Math.Sin(i * Math.PI / 4)) * away);
                    if ((of == null || at.Count != 0 && IsLoaded(of, at)) && IsLoaded(room, at))
                        count++;
                }
            }
            return count;
        }
    }
}
