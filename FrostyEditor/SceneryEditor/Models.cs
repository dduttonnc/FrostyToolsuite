using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Frosty.Core;
using Frosty.Hash;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // which models are in memory while the player is in a room. Others would be invisible, or worse
    public static class Models
    {
        public static List<EbxAssetEntry> For(Level level, EbxAssetEntry room)
        {
            HashSet<int> loaded = LoadedBundles(level, room);
            return App.AssetManager.EnumerateEbx("ObjectBlueprint").Where(e => IsLoaded(e, loaded) && MeshOf(e) is EbxAssetEntry mesh && IsLoaded(mesh, loaded)).ToList();
        }

        // the rooms a model can be added to
        public class Reach
        {
            public bool IsEverywhere;
            public List<EbxAssetEntry> Rooms = new List<EbxAssetEntry>();

            public bool Has(EbxAssetEntry room) => IsEverywhere || Rooms.Contains(room);
        }

        public static Dictionary<EbxAssetEntry, Reach> In(Level level)
        {
            HashSet<int> always = LoadedBundles(level, null);
            Dictionary<int, EbxAssetEntry> own = new Dictionary<int, EbxAssetEntry>();
            foreach (EbxAssetEntry room in level.Rooms())
                own[BundleOf(room.Name)] = room;
            own.Remove(-1);
            Dictionary<EbxAssetEntry, Reach> models = new Dictionary<EbxAssetEntry, Reach>();
            foreach (EbxAssetEntry model in App.AssetManager.EnumerateEbx("ObjectBlueprint"))
            {
                List<int> bundles = model.EnumerateBundles().ToList();
                if (!bundles.Any(b => always.Contains(b) || own.ContainsKey(b)) || !(MeshOf(model) is EbxAssetEntry mesh))
                    continue;
                HashSet<int> meshBundles = new HashSet<int>(mesh.EnumerateBundles());
                bool isAlways = bundles.Any(always.Contains), isMeshAlways = meshBundles.Overlaps(always);
                Reach reach = new Reach { IsEverywhere = isAlways && isMeshAlways };
                if (!reach.IsEverywhere)
                    reach.Rooms = own.Where(r => (isAlways || bundles.Contains(r.Key)) && (isMeshAlways || meshBundles.Contains(r.Key))).Select(r => r.Value).ToList();
                if (reach.IsEverywhere || reach.Rooms.Count != 0)
                    models[model] = reach;
            }
            return models;
        }

        public static EbxAssetEntry MeshOf(EbxAssetEntry model)
        {
            EbxAssetEntry mesh = App.AssetManager.GetEbxEntry(model.Name + "_mesh");
            return mesh?.Type == "RigidMeshAsset" ? mesh : null;
        }

        // trees and bushes too, they can't be pieces
        public static EbxAssetEntry ShownMeshOf(EbxAssetEntry model)
        {
            EbxAssetEntry mesh = App.AssetManager.GetEbxEntry(model.Name + "_mesh");
            return mesh?.Type == "RigidMeshAsset" || mesh?.Type == "SkinnedMeshAsset" ? mesh : null;
        }

        private static bool IsLoaded(EbxAssetEntry entry, HashSet<int> bundles) => entry.EnumerateBundles().Any(bundles.Contains);

        // the link a piece needs to the model
        public static PointerRef LinkTo(Level level, EbxAssetEntry room, EbxAssetEntry model)
        {
            HashSet<int> loaded = LoadedBundles(level, room);
            EbxAssetEntry mesh = MeshOf(model);
            if (mesh == null || !IsLoaded(model, loaded) || !IsLoaded(mesh, loaded))
                throw new PieceException(model.Filename + " isn't loaded in this room, so the game couldn't show it.");

            EbxAsset asset = App.AssetManager.GetEbx(model);
            PointerRef entity = asset != null && asset.IsValid ? ((dynamic)asset.RootObject).Object : new PointerRef();
            if (entity.Type != PointerRefType.Internal || entity.Internal.GetType().Name != "StaticModelEntityData")
                throw new PieceException(model.Filename + " isn't a plain model, so it can't be used as a piece.");
            return new PointerRef(new EbxImportReference { FileGuid = asset.FileGuid, ClassGuid = asset.RootInstanceGuid });
        }

        public static bool IsUsable(Level level, EbxAssetEntry room, EbxAssetEntry model, EbxAssetEntry variation)
        {
            HashSet<int> loaded = LoadedBundles(level, room);
            return model != null && MeshOf(model) is EbxAssetEntry mesh && IsLoaded(model, loaded) && IsLoaded(mesh, loaded) && (variation == null || IsLoaded(variation, loaded));
        }

        private static Dictionary<uint, EbxAssetEntry> variations;

        // a look can be duplicated or removed at any time
        public static void ForgetVariations() => variations = null;

        // fixed things only have the hash of the name
        public static EbxAssetEntry VariationOf(uint hash)
        {
            if (hash == 0)
                return null;
            if (variations == null)
            {
                variations = new Dictionary<uint, EbxAssetEntry>();
                foreach (EbxAssetEntry entry in App.AssetManager.EnumerateEbx("ObjectVariation"))
                    variations[HashOf(entry)] = entry;
            }
            return variations.TryGetValue(hash, out EbxAssetEntry found) ? found : throw new PieceException("Frosty doesn't know the special look of this one, so it can't be moved.");
        }

        // the special look of a loose thing, null without one
        public static EbxAssetEntry LookOf(object obj)
        {
            PointerRef variation = obj.GetType().GetProperty("ObjectVariation")?.GetValue(obj) as PointerRef? ?? new PointerRef();
            return variation.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(variation.External.FileGuid) : null;
        }

        public static uint HashOf(EbxAssetEntry variation) => variation != null ? (uint)Fnv1.HashString(variation.Name.ToLower()) : 0;

        public static PointerRef LinkToVariation(Level level, EbxAssetEntry room, EbxAssetEntry variation)
        {
            if (variation == null)
                return new PointerRef();
            if (!IsLoaded(variation, LoadedBundles(level, room)))
                throw new PieceException(variation.Filename + " isn't loaded in this room, so the game couldn't show it.");
            EbxAsset asset = App.AssetManager.GetEbx(variation);
            if (asset == null || !asset.IsValid)
                throw new PieceException(variation.Filename + " can't be read, so its look can't be used.");
            return new PointerRef(new EbxImportReference { FileGuid = asset.FileGuid, ClassGuid = asset.RootInstanceGuid });
        }

        public static bool IsLoadedIn(Level level, EbxAssetEntry room, EbxAssetEntry entry) => entry != null && IsLoaded(entry, LoadedBundles(level, room));

        public static PointerRef LinkToRoot(EbxAssetEntry entry)
        {
            EbxAsset asset = App.AssetManager.GetEbx(entry);
            return new PointerRef(new EbxImportReference { FileGuid = asset.FileGuid, ClassGuid = asset.RootInstanceGuid });
        }

        // a fixed group links what is inside the model's file, with the file itself the game crashes
        public static PointerRef LinkToBody(EbxAssetEntry model, out PointerRef mesh)
        {
            EbxAsset asset = App.AssetManager.GetEbx(model);
            object body = ((PointerRef)((dynamic)asset.RootObject).Object).Internal;
            mesh = ((dynamic)body).Mesh;
            return new PointerRef(new EbxImportReference { FileGuid = asset.FileGuid, ClassGuid = RoomFile.IdOf(body) });
        }

        private static HashSet<int> LoadedBundles(Level level, EbxAssetEntry room)
        {
            return new HashSet<int>(level.AlwaysLoaded.Select(name => level.Path + name).Concat(room != null ? new[] { room.Name } : new string[0]).Select(BundleOf).Where(id => id != -1));
        }

        private static int BundleOf(string name) => App.AssetManager.GetBundleId("win32/" + name.ToLower());

        #region -- Materials --

        public static string MaterialsOf(EbxAssetEntry room) => room.Name + "/meshvariationdb_win32";

        // every room has a list with the materials of the models in it, a model that is new there needs its entry
        public static void AddMaterials(Level level, RoomFile database, EbxAssetEntry model)
        {
            Guid mesh = MeshOf(model).Guid;
            if (((IEnumerable<dynamic>)Enumerable.Cast<dynamic>(database.Root.Entries)).Any(e => IsFor(e, mesh) && HasNoVariation(e)))
                return;

            dynamic entry = PlainFor(level, mesh) ?? throw new PieceException("No room of " + level.Name + " has the materials of " + model.Filename + ", so it can't be used here.");
            database.Change();
            database.Root.Entries.Insert(PlaceFor(database.Root.Entries, entry), entry);
        }

        // the entry from any room that has it
        private static object PlainFor(Level level, Guid mesh)
        {
            foreach (EbxAssetEntry other in App.AssetManager.EnumerateEbx("MeshVariationDatabase").Where(e => level.IsInside(e.Name) && e.DependentAssets.Contains(mesh)))
            {
                foreach (dynamic entry in ((dynamic)App.AssetManager.GetEbx(other, true).RootObject).Entries)
                {
                    if (IsFor(entry, mesh) && IsPlain(entry))
                        return entry;
                }
            }
            return null;
        }

        // whether the room has the model's materials or can get them. Those of a special look have to be there already
        public static bool HasMaterials(Level level, RoomFile database, EbxAssetEntry model, EbxAssetEntry variation)
        {
            Guid mesh = MeshOf(model).Guid;
            uint look = HashOf(variation);
            bool Has(object entries) => Enumerable.Cast<dynamic>((IEnumerable)entries).Any(e => IsFor(e, mesh) && (uint)e.VariationAssetNameHash == look);
            if (Has(database.Root.Entries))
                return true;
            return variation == null ? PlainFor(level, mesh) != null : level.AlwaysLoaded.Select(name => App.AssetManager.GetEbxEntry(level.Path + name + "/meshvariationdb_win32"))
                .Any(e => e != null && Has(((dynamic)App.AssetManager.GetEbx(e, true).RootObject).Entries));
        }

        // the meshes and looks a list has the materials of
        public static IEnumerable<KeyValuePair<Guid, uint>> Listed(EbxAsset database)
        {
            foreach (dynamic entry in ((dynamic)database.RootObject).Entries)
            {
                if (((PointerRef)entry.Mesh).Type == PointerRefType.External)
                    yield return new KeyValuePair<Guid, uint>(((PointerRef)entry.Mesh).External.FileGuid, (uint)entry.VariationAssetNameHash);
            }
        }

        // the entry goes when nothing in the room uses the mesh any more
        public static void RemoveMaterials(RoomFile database, EbxAssetEntry meshAsset)
        {
            Guid mesh = meshAsset.Guid;
            foreach (dynamic entry in ((dynamic)App.AssetManager.GetEbx(database.Entry, true).RootObject).Entries)
            {
                if (IsFor(entry, mesh) && HasNoVariation(entry))
                    return;
            }

            for (int i = database.Root.Entries.Count - 1; i >= 0; i--)
            {
                if (!IsFor(database.Root.Entries[i], mesh) || !HasNoVariation(database.Root.Entries[i]))
                    continue;
                database.Change();
                database.Root.Entries.RemoveAt(i);
            }
        }

        private static bool IsFor(dynamic entry, Guid mesh) => ((PointerRef)entry.Mesh).Type == PointerRefType.External && ((PointerRef)entry.Mesh).External.FileGuid == mesh;

        private static bool HasNoVariation(dynamic entry) => (uint)entry.VariationAssetNameHash == 0;

        private static bool IsPlain(dynamic entry)
        {
            if (!HasNoVariation(entry))
                return false;
            foreach (dynamic material in entry.Materials)
            {
                if (((PointerRef)material.Material).Type != PointerRefType.External || ((PointerRef)material.MaterialVariation).Type != PointerRefType.Null)
                    return false;
            }
            return true;
        }

        // the game keeps the list sorted by the bytes of the mesh id
        private static int PlaceFor(dynamic entries, dynamic entry)
        {
            string key = KeyOf(entry);
            int place = 0;
            while (place < entries.Count && string.CompareOrdinal(KeyOf(entries[place]), key) < 0)
                place++;
            return place;
        }

        private static string KeyOf(dynamic entry) => BitConverter.ToString(((PointerRef)entry.Mesh).External.ClassGuid.ToByteArray());

        #endregion
    }
}
