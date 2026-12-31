using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Managers;
using Frosty.Core.Windows;
using FrostySdk;
using FrostySdk.Attributes;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StrandHairPlugin
{
    public enum StrandShape
    {
        Smooth,
        Straight
    }

    public class StrandHairExportSettings
    {
        [DisplayName("Strands")]
        [Description("Smooth curves run through the same points as straight ones, and come closer to how the game draws them.")]
        public StrandShape Shape { get; set; }
    }

    public class StrandHairAssetDefinition : AssetDefinition
    {
        private const string UsdDescription = "USD Curves";

        // the most that the game's own hair uses
        private const int MaxSteps = 30;

        private static readonly ImageSource s_icon = new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyCore;component/Images/Assets/BlankFileType.png") as ImageSource;

        public override ImageSource GetIcon()
        {
            return s_icon;
        }

        // drawn like a mesh's own, so it goes with that version
        public override int PictureVersion => App.PluginManager.GetAssetDefinition("SkinnedMeshAsset")?.PictureVersion ?? 0;

        // the picture of the mesh that the game shows for the same hair while Strand Hair is off
        public override BitmapSource GetPicture(AssetEntry entry, PictureOrder order)
        {
            EbxAssetEntry mesh = GetMesh((EbxAssetEntry)entry, order);
            if (mesh == null)
                return null;
            order.Uses(mesh);
            return App.PluginManager.GetAssetDefinition(mesh.Type)?.GetPicture(mesh, order);
        }

        private static EbxAssetEntry GetMesh(EbxAssetEntry hair, PictureOrder order)
        {
            HashSet<string> binds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<EbxAssetEntry> items = new List<EbxAssetEntry>();
            foreach (EbxAssetEntry entry in App.AssetManager.EnumerateEbx())
            {
                if (entry.Type == "BWHairItemData")
                    items.Add(entry);
                // also one that an edit took away from this hair
                else if (entry.Type == "StrandHairBindAsset" && (entry.ContainsDependency(hair.Guid) || entry.DependentAssets.Contains(hair.Guid)))
                {
                    order.Uses(entry);
                    if (entry.ContainsDependency(hair.Guid))
                        binds.Add(entry.Name);
                }
            }
            if (binds.Count == 0)
                return null;

            // an item names its strands only in its data, and nearly always lies next to them. The shorter name is the plain hair, not one character's version of it
            foreach (EbxAssetEntry entry in items.OrderByDescending(i => GetShared(i.Name, hair.Name)).ThenBy(i => i.Name.Length))
            {
                order.Uses(entry);
                dynamic item = App.AssetManager.GetEbx(entry)?.RootObject;
                if (item == null || !binds.Contains((string)item.AssetName ?? ""))
                    continue;
                EbxAssetEntry mesh = GetMesh((PointerRef)item.ClothHairMesh, (PointerRef)item.WrapHairMesh, order);
                if (mesh != null)
                    return mesh;
            }
            return null;
        }

        // with a cloth mesh the wrapped one is only the cap under it
        private static EbxAssetEntry GetMesh(PointerRef cloth, PointerRef wrapped, PictureOrder order)
        {
            if (cloth.Type == PointerRefType.External)
            {
                EbxAssetEntry blueprint = App.AssetManager.GetEbxEntry(cloth.External.FileGuid);
                order.Uses(blueprint);
                return blueprint?.EnumerateDependencies().Select(d => App.AssetManager.GetEbxEntry(d)).FirstOrDefault(IsMesh);
            }
            if (wrapped.Type != PointerRefType.Internal)
                return null;
            PointerRef model = ((dynamic)wrapped.Internal).WrappedMesh;
            EbxAssetEntry mesh = model.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(model.External.FileGuid) : null;
            return IsMesh(mesh) ? mesh : null;
        }

        private static bool IsMesh(EbxAssetEntry entry) => entry != null && TypeLibrary.IsSubClassOf(entry.Type, "MeshAsset");

        private static int GetShared(string a, string b)
        {
            int count = 0;
            while (count < a.Length && count < b.Length && char.ToLowerInvariant(a[count]) == char.ToLowerInvariant(b[count]))
                count++;
            return count;
        }

        public override void GetSupportedExportTypes(List<AssetExportType> exportTypes)
        {
            exportTypes.Add(new AssetExportType("usda", UsdDescription));
            exportTypes.Add(new AssetExportType("obj", "Wavefront OBJ, lines only"));
            base.GetSupportedExportTypes(exportTypes);
        }

        public override void GetSupportedImportTypes(List<AssetImportType> importTypes)
        {
            importTypes.Add(new AssetImportType("usda;*.usdc;*.usd", UsdDescription));
            base.GetSupportedImportTypes(importTypes);
        }

        public override bool Export(EbxAssetEntry entry, string path, string filterType)
        {
            if (filterType != "usda" && filterType != "obj")
                return base.Export(entry, path, filterType);

            StrandHairExportSettings settings = new StrandHairExportSettings();
            if (filterType == "usda")
            {
                settings.Shape = Config.Get("StrandHairExportStraight", false, ConfigScope.Game) ? StrandShape.Straight : StrandShape.Smooth;
                if (FrostyImportExportBox.Show("Strand Hair Export Settings", FrostyImportExportType.Export, settings) != MessageBoxResult.OK)
                    return false;
                Config.Add("StrandHairExportStraight", settings.Shape == StrandShape.Straight, ConfigScope.Game);
                Config.Save();
            }

            FrostyTaskWindow.Show("Exporting Strand Hair", "", task =>
            {
                StrandHair hair = Load(entry, false, out EbxAsset asset);
                string name = (GetOwner(entry, asset.RootObject) ?? entry).Filename;
                using (FileStream stream = new FileStream(path, FileMode.Create))
                {
                    if (filterType == "obj")
                        StrandHairFile.WriteObj(hair, stream);
                    else
                        StrandHairFile.WriteUsd(hair, name, settings.Shape == StrandShape.Straight, stream);
                }
                App.Logger.Log("{0}: {1}", entry.Filename, StrandHairFile.Describe(hair));
            });
            return !FrostyTaskWindow.LastTaskFailed;
        }

        public override bool Import(EbxAssetEntry entry, string path, AssetImportType filterType)
        {
            if (filterType.Description != UsdDescription)
                return base.Import(entry, path, filterType);

            ProjectHistory.Name("Import into {0}");
            string problem = null;
            FrostyTaskWindow.Show("Importing Strand Hair", "", task =>
            {
                try
                {
                    ImportCurves(entry, path);
                }
                catch (InvalidDataException ex)
                {
                    problem = ex.Message;
                }
            });
            if (problem != null)
            {
                App.Logger.LogError("{0} can't be imported into {1}: {2}", Path.GetFileName(path), entry.Filename, problem);
                FrostyMessageBox.Show(Path.GetFileName(path) + " can't be imported: " + problem + ".\n\nNothing was changed.", "Universal Frosty Editor");
                return false;
            }
            return !FrostyTaskWindow.LastTaskFailed;
        }

        // the game's own version, or the current one for what only the project has
        private static byte[] ReadRes(ulong rid, bool original)
        {
            ResAssetEntry entry = App.AssetManager.GetResEntry(rid) ?? throw new InvalidDataException("its strand data wasn't found");
            using (Stream stream = (original ? App.AssetManager.GetOriginalAsset(entry) : null) ?? App.AssetManager.GetRes(entry) ?? throw new InvalidDataException("its strand data wasn't found"))
            using (MemoryStream data = new MemoryStream())
            {
                stream.CopyTo(data);
                return data.ToArray();
            }
        }

        private static StrandHair Load(EbxAssetEntry entry, bool original, out EbxAsset asset)
        {
            asset = App.AssetManager.GetEbx(entry) ?? throw new InvalidDataException("its data wasn't found");
            dynamic root = asset.RootObject;
            dynamic first = root.FirstRenderPoint;
            byte[] gameSet = original ? null : ReadRes((ulong)root.StrandHairSetResource, true);
            return new StrandHair(ReadRes((ulong)root.StrandHairAssetResource, original), ReadRes((ulong)root.StrandHairSetResource, original),
                new Vec(first.x, first.y, first.z), (int)root.RodSimPointCount, gameSet) { Swings = GetSwings(root) };
        }

        private static void ImportCurves(EbxAssetEntry entry, string path)
        {
            StrandHair hair = Load(entry, true, out EbxAsset asset);
            dynamic root = asset.RootObject;
            ResAssetEntry hairRes = App.AssetManager.GetResEntry((ulong)root.StrandHairAssetResource);
            ResAssetEntry setRes = App.AssetManager.GetResEntry((ulong)root.StrandHairSetResource);
            List<ResAssetEntry> bindRes = GetBinds(entry);
            if (hairRes.IsLocked || setRes.IsLocked || bindRes.Any(r => r.IsLocked))
                throw new InvalidDataException("its strand data comes from an imported mod and is locked");
            if (entry.IsAdded || hairRes.IsAdded || setRes.IsAdded)
                throw new InvalidDataException("it's a duplicate, and only the game's own hairs can take strands. Import into the hair it was made from instead");
            CheckOwner(entry, root);

            StrandHairImport import = StrandHairImport.Read(path, hair, entry.Filename, () => Load(entry, false, out _));
            StrandHairChange change = hair.Rebuild(import.Points, import.Removed);
            byte[][] binds = bindRes.Select(r => StrandHairBind.Change(ReadRes(r.ResRid, true), hair, change)).ToArray();

            // each import starts from the game's hair, so what the last one set goes back first
            CopyShape((App.AssetManager.GetEbx(entry, true) ?? throw new InvalidDataException("its data wasn't found")).RootObject, root);
            SetShape(root, change);

            App.AssetManager.ModifyRes(hairRes.Name, change.HairData, hairRes.ResMeta);
            App.AssetManager.ModifyRes(setRes.Name, change.SetData, setRes.ResMeta);
            App.AssetManager.ModifyEbx(entry.Name, asset);
            entry.LinkAsset(hairRes);
            entry.LinkAsset(setRes);
            for (int i = 0; i < binds.Length; i++)
            {
                if (binds[i].SequenceEqual(ReadRes(bindRes[i].ResRid, false)))
                    continue;
                App.AssetManager.ModifyRes(bindRes[i].Name, binds[i], bindRes[i].ResMeta);
                entry.LinkAsset(bindRes[i]);
            }
            UpdateCopies(entry, root);
            if (import.RemovedCount > 0 && binds.Length == 0)
                App.Logger.LogWarning("{0}: nothing in the game puts this hair on a head yet, so the strands that aren't in the file may still show", entry.Filename);
            Report(entry, import);
            foreach (dynamic attachment in root.Attachments)
            {
                if (attachment.Internal == null || !change.LostGuidePoints.Contains((int)attachment.Internal.StrandRefPointIndex))
                    continue;
                App.Logger.LogWarning("{0}: a bead or hair tie sat on hair that is hidden now. The game still draws it", entry.Filename);
                break;
            }
        }

        private static bool HasStrandsOf(dynamic root, dynamic other)
        {
            // a .bin of any type can be imported into a hair
            if (root == null || other == null || root.GetType() != other.GetType())
                return false;
            return (ulong)root.StrandHairAssetResource == (ulong)other.StrandHairAssetResource && (ulong)root.StrandHairSetResource == (ulong)other.StrandHairSetResource;
        }

        // the game's hair that the strands belong to. A duplicate or an asset that another hair was imported into has none of its own
        private static EbxAssetEntry GetOwner(EbxAssetEntry entry, dynamic root)
        {
            foreach (EbxAssetEntry hair in new[] { entry }.Concat(App.AssetManager.EnumerateEbx("StrandHairAsset")).Where(e => !e.IsAdded))
            {
                if (HasStrandsOf(root, App.AssetManager.GetEbx(hair, true)?.RootObject))
                    return hair;
            }
            return null;
        }

        private static void CheckOwner(EbxAssetEntry entry, dynamic root)
        {
            EbxAssetEntry owner = GetOwner(entry, root);
            if (owner == entry)
                return;
            string name = "\"" + entry.Filename + "\"";
            if (owner == null)
                throw new InvalidDataException(name + " doesn't use its own strands now. Revert it first");
            string other = "\"" + owner.Filename + "\"";
            if (GetOwner(owner, App.AssetManager.GetEbx(owner)?.RootObject) != owner)
                throw new InvalidDataException(name + " holds a copy of " + other + " now, and " + other + " one of another hair. Revert " + other + " and import into that one");
            throw new InvalidDataException(name + " holds a copy of " + other + " now. Import into that one, and the copy changes with it. Or revert " + name + " to change the strands of its own");
        }

        // a duplicate, or an asset that another one was imported into, shows the same strands and needs what goes with them
        private static void UpdateCopies(EbxAssetEntry source, dynamic root)
        {
            foreach (EbxAssetEntry entry in App.AssetManager.EnumerateEbx("StrandHairAsset").Where(e => e != source && (e.IsAdded || e.HasModifiedData) && !e.IsLocked).ToArray())
            {
                EbxAsset asset = App.AssetManager.GetEbx(entry);
                if (asset == null || !HasStrandsOf(asset.RootObject, root))
                    continue;
                CopyShape(root, asset.RootObject);
                App.AssetManager.ModifyEbx(entry.Name, asset);
                App.Logger.Log("{0} uses the same strands as {1} and got the same settings", entry.Filename, source.Filename);
            }
        }

        // the data that holds the hair to a head, two of them when two heads share it
        private static List<ResAssetEntry> GetBinds(EbxAssetEntry entry)
        {
            List<ResAssetEntry> result = new List<ResAssetEntry>();
            foreach (EbxAssetEntry bind in App.AssetManager.EnumerateEbx().Where(e => e.Type == "StrandHairBindAsset" && e.ContainsDependency(entry.Guid)))
            {
                dynamic root = App.AssetManager.GetEbx(bind)?.RootObject ?? throw new InvalidDataException("\"" + bind.Filename + "\", which holds it to the head, can't be read");
                result.Add(App.AssetManager.GetResEntry((ulong)root.StrandHairBindAssetResource) ?? throw new InvalidDataException("the data that holds it to the head wasn't found"));
            }
            return result;
        }

        private static void CopyShape(dynamic from, dynamic to)
        {
            SetVec(to.SkinOnlyGridCenter, new Vec(from.SkinOnlyGridCenter.x, from.SkinOnlyGridCenter.y, from.SkinOnlyGridCenter.z));
            SetVec(to.SkinOnlyGridSize, new Vec(from.SkinOnlyGridSize.x, from.SkinOnlyGridSize.y, from.SkinOnlyGridSize.z));
            to.DisplacementGridLength = from.DisplacementGridLength;
            for (int i = 0; i < Math.Min(from.StrandGroups.Count, to.StrandGroups.Count); i++)
            {
                if (from.StrandGroups[i].Internal == null || to.StrandGroups[i].Internal == null)
                    continue;
                to.StrandGroups[i].Internal.MaxSegmentLength = from.StrandGroups[i].Internal.MaxSegmentLength;
                if (GetSimulation(from.StrandGroups[i].Internal) is object game && GetSimulation(to.StrandGroups[i].Internal) is object own)
                    ((dynamic)own).DefaultIterationCount = ((dynamic)game).DefaultIterationCount;
            }
        }

        private static object GetSimulation(dynamic group)
        {
            object data = group?.MetaData.Internal;
            return data?.GetType().GetProperty("SimParams")?.GetValue(data);
        }

        private static string[] GetSwings(dynamic root)
        {
            string[] result = new string[root.StrandGroups.Count];
            for (int i = 0; i < result.Length; i++)
                result[i] = GetSimulation(root.StrandGroups[i].Internal) is object simulation ? Describe(simulation) : "";
            return result;
        }

        // without the steps, which an import evens out
        private static string Describe(object value)
        {
            Type type = value.GetType();
            return type.IsPrimitive || type.IsEnum ? Convert.ToString(value, CultureInfo.InvariantCulture)
                : string.Join(" ", type.GetProperties().Where(p => p.Name != "DefaultIterationCount").Select(p => Describe(p.GetValue(value))));
        }

        private static void SetShape(dynamic root, StrandHairChange change)
        {
            if (change.HasFixedStrands)
            {
                SetVec(root.SkinOnlyGridCenter, change.GridCenter);
                SetVec(root.SkinOnlyGridSize, change.GridSize);
            }
            // several braids can share their settings, and the longest one decides
            List<object> raised = new List<object>();
            foreach (KeyValuePair<int, double> scale in change.SegmentScales.OrderByDescending(s => s.Value))
            {
                dynamic group = scale.Key < root.StrandGroups.Count ? root.StrandGroups[scale.Key].Internal : null;
                if (group == null)
                    continue;
                group.MaxSegmentLength *= (float)scale.Value;
                // a braid with longer pieces jumps around unless it's calculated in more steps
                object settings = group.MetaData.Internal;
                if (scale.Value > 1.01 && change.Rods.Contains(scale.Key) && GetSimulation(group) is object simulation && !raised.Any(r => ReferenceEquals(r, settings)))
                {
                    raised.Add(settings);
                    uint steps = ((dynamic)simulation).DefaultIterationCount;
                    ((dynamic)simulation).DefaultIterationCount = Math.Max(steps, (uint)Math.Min(MaxSteps, Math.Ceiling(steps * scale.Value * scale.Value)));
                }
            }
            foreach (KeyValuePair<int, int> rod in change.SameRods.Where(r => Math.Max(r.Key, r.Value) < root.StrandGroups.Count))
            {
                if (GetSimulation(root.StrandGroups[rod.Key].Internal) is object own && GetSimulation(root.StrandGroups[rod.Value].Internal) is object other)
                    ((dynamic)own).DefaultIterationCount = Math.Max(((dynamic)own).DefaultIterationCount, ((dynamic)other).DefaultIterationCount);
            }
            if (change.HasMovingStrands)
            {
                dynamic center = root.DisplacementGridCenter;
                Vec middle = new Vec(center.x, center.y, center.z);
                Vec low = middle - change.MovingMin;
                Vec high = change.MovingMax - middle;
                double reach = new[] { low.X, low.Y, low.Z, high.X, high.Y, high.Z }.Max() * 2;
                if (reach > root.DisplacementGridLength)
                    root.DisplacementGridLength = (float)reach;
            }
        }

        private static void SetVec(dynamic target, Vec value)
        {
            target.x = (float)value.X;
            target.y = (float)value.Y;
            target.z = (float)value.Z;
        }

        private static void Report(EbxAssetEntry entry, StrandHairImport import)
        {
            foreach (string note in import.Notes)
                App.Logger.LogWarning("{0}: {1}", entry.Filename, note);
            if (import.RemovedCount > 0)
                App.Logger.Log("{0}: {1} strands that aren't in the file are hidden", entry.Filename, import.RemovedCount);
            if (import.ResampledCount > 0)
                App.Logger.Log("{0}: {1} strands had another number of points and got the game's number again", entry.Filename, import.ResampledCount);
            if (import.NewCount > 0)
                App.Logger.LogWarning("{0}: {1} new curves were left out, only strands the hair already has can be changed", entry.Filename, import.NewCount);
            if (import.MovedRootCount > 0)
                App.Logger.LogWarning("{0}: {1} strands start more than 5 mm from where they did. The game keeps drawing them from their old spot on the head", entry.Filename, import.MovedRootCount);
        }
    }
}
