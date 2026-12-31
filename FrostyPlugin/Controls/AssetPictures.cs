using Frosty.Core.Viewport;
using Frosty.Core.Windows;
using FrostySdk;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Frosty.Core.Controls
{
    // [Fork] the pictures on the tiles of the Content Browser, made by threads of their own while the list stays quick
    internal static class AssetPictures
    {
        private const long MostBytes = 192L << 20;
        private const int Small = 128, Big = 256;

        private class Made
        {
            public BitmapSource Picture;
            public int Size, State, SourceState;
            public IReadOnlyList<AssetEntry> Sources;
            public long Bytes, Used;
            // an error can be over later, a type without a picture stays without one
            public DateTime Again = DateTime.MaxValue;
        }

        private class Order
        {
            public AssetEntry Entry;
            public AssetDefinition Definition;
            // the same asset can be in the Content Browser and in My Changes
            public readonly HashSet<AssetTile> Tiles = new HashSet<AssetTile>();
            public int Size, State;
        }

        private static readonly object sync = new object();
        private static readonly Dictionary<AssetEntry, Made> made = new Dictionary<AssetEntry, Made>();
        private static readonly Dictionary<AssetEntry, Order> waiting = new Dictionary<AssetEntry, Order>();
        // threads of its own for what is quick, like textures and pictures from the disk, so that it doesn't wait for models
        private static readonly Queue<Order> quick = new Queue<Order>(), slow = new Queue<Order>();
        private static long bytes, clock;
        private static bool isRunning;

        // null while there is none, after a change the old one for the moment that the new one takes. The tile is drawn again when it's done
        public static BitmapSource Find(AssetTile tile, AssetDefinition definition, double pixels)
        {
            AssetEntry entry = tile.Entry;
            int size = pixels > Small * 1.25 ? Big : Small;
            lock (sync)
            {
                int state;
                BitmapSource old = null;
                made.TryGetValue(entry, out Made found);
                try
                {
                    state = StateOf(entry, definition);
                    if (found != null && (found.State != state || found.Again < DateTime.UtcNow || found.SourceState != PictureOrder.StateOf(found.Sources)))
                    {
                        old = found.Picture;
                        found = null;
                    }
                }
                // an import is adding to its list right now
                catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
                {
                    return null;
                }
                if (found != null)
                {
                    found.Used = ++clock;
                    if (found.Size >= size || found.Picture == null)
                        return found.Picture;
                }

                if (!waiting.TryGetValue(entry, out Order order))
                {
                    waiting[entry] = order = new Order { Entry = entry, Definition = definition };
                    quick.Enqueue(order);
                    Monitor.PulseAll(sync);
                }
                order.Tiles.Add(tile);
                order.Size = Math.Max(order.Size, size);
                order.State = state;
                if (!isRunning)
                {
                    isRunning = true;
                    // two, because a sky can take seconds
                    for (int i = 0; i < 2; i++)
                        Start(quick, "Tile pictures");
                    for (int i = Math.Max(1, Math.Min(8, Environment.ProcessorCount / 2)); i > 0; i--)
                        Start(slow, "Tile pictures " + i);
                }
                return found?.Picture ?? old;
            }
        }

        private static int StateOf(AssetEntry entry, AssetDefinition definition) => PictureOrder.StateOf(entry) * 31 + definition.GetPictureState(entry);

        private static void Start(Queue<Order> orders, string name) => new Thread(() => Work(orders)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = name }.Start();

        private static void Work(Queue<Order> orders)
        {
            while (true)
            {
                Order order;
                int size, state;
                lock (sync)
                {
                    // an import, or a project that loads, changes the lists of all assets
                    while (orders.Count == 0 || FrostyTaskWindow.IsRunning)
                        Monitor.Wait(sync, orders.Count == 0 ? Timeout.Infinite : 100);
                    order = orders.Dequeue();
                    size = order.Size;
                    state = order.State;
                    // scrolled away again
                    if (order.Tiles.All(tile => tile.Shown != order.Entry))
                    {
                        waiting.Remove(order.Entry);
                        continue;
                    }
                }

                bool isKept = order.Definition.PictureVersion > 0;
                PictureOrder plan = new PictureOrder(isKept ? Big : size);
                BitmapSource picture = null;
                DateTime again = DateTime.MaxValue;
                try
                {
                    if (orders == quick && isKept)
                    {
                        picture = Follow() && state == 0 ? ReadKept(order, size, ref plan) : null;
                        if (picture == null)
                        {
                            lock (sync)
                            {
                                slow.Enqueue(order);
                                Monitor.PulseAll(sync);
                            }
                            continue;
                        }
                    }
                    else
                    {
                        picture = order.Definition.GetPicture(order.Entry, plan);
                        if (isKept && picture != null)
                        {
                            if (state == 0 && plan.State == 0)
                                Keep(order, picture, plan);
                            picture = PictureFile.Shrink(picture, size);
                        }
                    }
                    picture?.Freeze();
                }
                catch (Exception e)
                {
                    picture = null;
                    again = DateTime.UtcNow.AddSeconds(30);
                    DiagnosticLog.Detail($"No picture for {order.Entry.Name}: {e.Message}");
                }

                List<AssetTile> tiles;
                bool isNew = picture != null;
                lock (sync)
                {
                    waiting.Remove(order.Entry);
                    tiles = order.Tiles.Where(tile => tile.Shown == order.Entry).ToList();
                    if (made.TryGetValue(order.Entry, out Made old))
                    {
                        bytes -= old.Bytes;
                        isNew |= old.Picture != null;
                    }
                    Made now = new Made
                    {
                        Picture = picture, Size = size, State = state, Sources = plan.Sources, SourceState = plan.State, Again = again, Used = ++clock,
                        Bytes = picture == null ? 200 : picture.PixelWidth * picture.PixelHeight * 4L
                    };
                    made[order.Entry] = now;
                    bytes += now.Bytes;
                    if (bytes > MostBytes)
                        DropOldest();
                }
                foreach (AssetTile tile in tiles)
                {
                    if (isNew)
                        tile.Dispatcher.BeginInvoke(DispatcherPriority.Render, (Action)tile.InvalidateVisual);
                }
            }
        }

        // false when an edit is changing one of the databases right now
        private static bool Follow()
        {
            try
            {
                MeshVariationDb.FollowProject();
                return true;
            }
            catch (Exception e)
            {
                DiagnosticLog.Detail($"The changed variations can't be read: {e.Message}");
                return false;
            }
        }

        // null when it was never made, or when something it's made of isn't as the game has it anymore
        private static BitmapSource ReadKept(Order order, int size, ref PictureOrder plan)
        {
            if (!(order.Entry is EbxAssetEntry entry))
                return null;
            BitmapSource picture = PictureFile.Read(entry.Guid, order.Definition.PictureVersion, size, out Guid[] sources);
            if (picture == null)
                return null;
            foreach (Guid id in sources)
            {
                AssetEntry source = (AssetEntry)App.AssetManager.GetEbxEntry(id) ?? App.AssetManager.GetChunkEntry(id);
                if (source == null)
                    return null;
                plan.Uses(source);
            }
            if (plan.State == 0)
                return picture;
            plan = new PictureOrder(Big);
            return null;
        }

        private static void Keep(Order order, BitmapSource picture, PictureOrder plan)
        {
            if (!(order.Entry is EbxAssetEntry entry) || plan.Sources.Any(s => !(s is EbxAssetEntry) && !(s is ChunkAssetEntry)))
                return;
            try
            {
                // in Dead Space the picture can already have a change that wasn't looked for yet
                if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
                    MeshVariationDb.FollowProject(true);
                if (FrostyTaskWindow.IsRunning || StateOf(entry, order.Definition) != 0 || PictureOrder.StateOf(plan.Sources) != 0)
                    return;
                PictureFile.Write(entry.Guid, order.Definition.PictureVersion, picture, plan.Sources.Select(s => s is ChunkAssetEntry chunk ? chunk.Id : ((EbxAssetEntry)s).Guid));
            }
            // a full disk only means that it's drawn again the next time
            catch (Exception e)
            {
                DiagnosticLog.Detail($"The picture of {entry.Name} isn't kept: {e.Message}");
            }
        }

        private static void DropOldest()
        {
            foreach (KeyValuePair<AssetEntry, Made> old in made.OrderBy(m => m.Value.Used).Take(made.Count / 3).ToList())
            {
                made.Remove(old.Key);
                bytes -= old.Value.Bytes;
            }
        }
    }
}
