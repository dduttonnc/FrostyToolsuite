using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Frosty.Core;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // something the user has to know or do first, shown as it is
    public class PieceException : Exception
    {
        public PieceException(string message)
            : base(message)
        {
        }
    }

    // one ebx file of a room. For editing it holds a copy, the project only changes with the FileChange
    public class RoomFile
    {
        private static readonly Dictionary<string, bool> LossByName = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        // of the game's own files, reading them again for every change takes long
        private static readonly Dictionary<EbxAssetEntry, Dictionary<uint, object>> OwnObjects = new Dictionary<EbxAssetEntry, Dictionary<uint, object>>();
        private static readonly Dictionary<EbxAssetEntry, byte[]> OwnData = new Dictionary<EbxAssetEntry, byte[]>();

        public EbxAssetEntry Entry { get; }
        public EbxAsset Asset { get; }
        public bool IsChanged { get; private set; }

        public dynamic Root => Asset.RootObject;
        public bool CanChange => Asset.IsValid && !Asset.HasReadErrors && !Entry.IsLocked;

        // the asset is the one of the project when none is given
        public RoomFile(EbxAssetEntry entry, bool forEditing, EbxAsset asset = null)
        {
            Entry = entry;
            // the project's own copy only gets read here, so Undo doesn't have to know it
            Asset = asset ?? entry.ModifiedEntry?.DataObject as EbxAsset ?? App.AssetManager.GetEbx(entry);
            if (forEditing && Entry.HasModifiedData && CanChange)
                Asset = Read(Write(Entry, Asset, EbxWriteFlags.IncludeTransient));
        }

        // call before the first edit
        public void Change()
        {
            if (!CanChange)
                throw new PieceException(Entry.Filename + " can't be read completely, so it is left alone. Nothing was changed.");
            IsChanged = true;
        }

        // neither Frosty nor the game know ShaderParameters on objects, but a layer that has them filled is only used when no other is there
        public bool LosesLinks()
        {
            if (Entry.IsAdded)
                return false;
            if (!LossByName.TryGetValue(Entry.Name, out bool loses))
            {
                EbxAsset original = App.AssetManager.GetEbx(Entry, true);
                HashSet<Guid> links = new HashSet<Guid>(original.Dependencies);
                original.Update();
                links.ExceptWith(original.Dependencies);
                LossByName[Entry.Name] = loses = links.Count != 0;
            }
            return loses;
        }

        public static Guid IdOf(object obj) => ((AssetClassGuid)((dynamic)obj).GetInstanceGuid()).ExportedGuid;

        public object Find(Guid id) => Asset.Objects.FirstOrDefault(o => IdOf(o) == id);

        public PointerRef LinkTo(object obj) => new PointerRef(new EbxImportReference { FileGuid = Asset.FileGuid, ClassGuid = IdOf(obj) });

        public static bool HasSaveId(object obj) => obj.GetType().GetProperty("StableSaveId") != null;
        public static uint SaveIdOf(object obj) => HasSaveId(obj) ? (uint)((dynamic)obj).StableSaveId : 0;

        // true for what a project put in, false for the game's own objects
        public bool IsAdded(object obj)
        {
            if (!HasSaveId(obj) || !Entry.HasModifiedData && !IsChanged)
                return false;
            return Entry.IsAdded || !ReadOwn().ContainsKey(SaveIdOf(obj));
        }

        // the same object the way the game has it, only to read
        public object OwnOf(object obj)
        {
            return !Entry.IsAdded && (Entry.HasModifiedData || IsChanged) && ReadOwn().TryGetValue(SaveIdOf(obj), out object own) ? own : obj;
        }

        private Dictionary<uint, object> ReadOwn()
        {
            if (!OwnObjects.TryGetValue(Entry, out Dictionary<uint, object> own))
            {
                OwnObjects[Entry] = own = new Dictionary<uint, object>();
                foreach (object obj in App.AssetManager.GetEbx(Entry, true).Objects.Where(HasSaveId))
                    own[SaveIdOf(obj)] = obj;
            }
            return own;
        }

        public void Put(object obj)
        {
            Change();
            Asset.AddObject((dynamic)obj);
            Root.Objects.Add(new PointerRef(obj));
        }

        public void Take(object obj)
        {
            Change();
            for (int i = Root.Objects.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(((PointerRef)Root.Objects[i]).Internal, obj))
                    Root.Objects.RemoveAt(i);
            }
            while (Asset.Objects.Contains(obj))
                Asset.RemoveObject(obj);
        }

        public FileChange PrepareSave()
        {
            byte[] data = Finish(out bool isOwn);
            return new FileChange(Entry, Entry.ModifiedEntry?.DataObject as EbxAsset, isOwn ? null : Asset, data);
        }

        // isOwn when it ends up like the game's own file
        public byte[] Finish(out bool isOwn)
        {
            Asset.Update();
            byte[] data = Write(Entry, Asset, EbxWriteFlags.None);
            isOwn = IsLikeOriginal(data);
            return data;
        }

        // what the project holds while it is written to a mod, null for the game's own
        public ModifiedAssetEntry ForMod()
        {
            Finish(out bool isOwn);
            return isOwn ? null : new ModifiedAssetEntry { DataObject = Asset, DependentAssets = Asset.Dependencies.ToList(), IsTransientModified = Asset.TransientEdit, UserData = Entry.ModifiedEntry?.UserData ?? "" };
        }

        // everything taken out again: the file leaves the project too
        private bool IsLikeOriginal(byte[] data)
        {
            if (Entry.IsAdded || Entry.AddedBundles.Count != 0 || Entry.LinkedAssets.Count != 0)
                return false;
            if (!OwnData.TryGetValue(Entry, out byte[] own))
            {
                EbxAsset original = App.AssetManager.GetEbx(Entry, true);
                original.Update();
                OwnData[Entry] = own = Write(Entry, original, EbxWriteFlags.None);
            }
            return own.SequenceEqual(data);
        }

        public static byte[] Write(EbxAssetEntry entry, EbxAsset asset, EbxWriteFlags flags)
        {
            using (EbxBaseWriter writer = EbxBaseWriter.CreateProjectWriter(new MemoryStream(), flags))
            {
                writer.WriteAsset(asset, App.AssetManager.GetAsset(entry));
                return writer.ToByteArray();
            }
        }

        private static EbxAsset Read(byte[] data)
        {
            using (EbxReader reader = EbxReader.CreateProjectReader(new MemoryStream(data), Frosty.Core.App.FileSystemManager))
                return reader.ReadAsset<EbxAsset>();
        }
    }
}
