using Frosty.Core;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;

namespace MeshSetPlugin
{
    // [DAV fix] a hair item holds its card mesh and the strands the game draws instead while Strand Hair is on
    internal static class StrandHairCheck
    {
        private static readonly HashSet<string> s_warned = new HashSet<string>();

        // once per mesh until the Editor is closed
        public static void Warn(ILogger logger, EbxAssetEntry mesh)
        {
            try
            {
                if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard) && !s_warned.Contains(mesh.Name) && HasStrands(mesh))
                {
                    s_warned.Add(mesh.Name);
                    logger.LogWarning("Strand Hair: turn it off in the game's settings (under Geometry) to see this hair in game. With it on, the game draws its own strands instead.");
                }
            }
            catch (Exception)
            {
                // only the hint is lost
            }
        }

        private static bool HasStrands(EbxAssetEntry mesh)
        {
            HashSet<Guid> blueprints = new HashSet<Guid>();
            List<EbxAssetEntry> items = new List<EbxAssetEntry>();
            foreach (EbxAssetEntry entry in App.AssetManager.EnumerateEbx())
            {
                if (entry.Type == "BWHairItemData")
                {
                    items.Add(entry);
                }
                else if (entry.Type == "ClothObjectBlueprint" && entry.ContainsDependency(mesh.Guid))
                {
                    blueprints.Add(entry.Guid);
                }
            }

            foreach (EbxAssetEntry entry in items.Where(i => i.EnumerateDependencies().Any(d => d == mesh.Guid || blueprints.Contains(d))))
            {
                dynamic item = App.AssetManager.GetEbx(entry).RootObject;
                string strands = item.AssetName;
                if (ForcesCards(entry, item) || string.IsNullOrEmpty(strands) || App.AssetManager.GetEbxEntry(strands)?.Type != "StrandHairBindAsset")
                {
                    continue;
                }

                // with a cloth mesh the wrapped one is only the cap under it
                PointerRef cards = item.ClothHairMesh;
                PointerRef wrapped = item.WrapHairMesh;
                if (cards.Type == PointerRefType.External)
                {
                    if (blueprints.Contains(cards.External.FileGuid))
                    {
                        return true;
                    }
                }
                else if (wrapped.Type == PointerRefType.Internal)
                {
                    PointerRef model = ((dynamic)wrapped.Internal).WrappedMesh;
                    if (model.Type == PointerRefType.External && model.External.FileGuid == mesh.Guid)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // the creator can have the cards forced on the item or on one of its variations
        private static bool ForcesCards(EbxAssetEntry entry, dynamic item)
        {
            return (bool)item.ForceCardHair || App.AssetManager.EnumerateEbx("BWHairItemVariation", modifiedOnly: true)
                .Any(v => v.Name.StartsWith(entry.Name + "/", StringComparison.OrdinalIgnoreCase) && (bool)((dynamic)App.AssetManager.GetEbx(v).RootObject).ForceCardHair);
        }
    }
}
