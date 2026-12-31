using Frosty.Core;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Frosty.ModSupport
{
    // [DAI fix] every area has its own description file with the bundles it loads; when mods change the same one, their lists are combined instead of only the last mod's file being used
    public static class DaiBundleLists
    {
        private const string AreaFileEnd = "/description_win32";

        public static bool Enabled => ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition)
            && Config.Get<bool>(Frosty.Core.Windows.DaiPatchVersionOptionsData.CombineBundleEditsKey, true, ConfigScope.Game);

        public static bool IsAreaFile(string name) => name.EndsWith(AreaFileEnd, StringComparison.OrdinalIgnoreCase);

        internal static EbxAsset Read(byte[] ebx, FileSystemManager fs, string type)
        {
            using (EbxReader reader = EbxReader.CreateReader(new AreaStream(ebx), fs))
            {
                EbxAsset asset = reader.ReadAsset<EbxAsset>();
                if (asset.HasReadErrors)
                    throw new InvalidDataException(asset.ReadErrors[0].TrimEnd('.'));
                if (!asset.IsValid || (type != null && asset.RootObject.GetType().Name != type))
                    throw new InvalidDataException("the file is damaged or isn't a " + (type ?? "readable file"));
                return asset;
            }
        }

        // a damaged file can point past its end, where the reader would keep reading forever
        private sealed class AreaStream : MemoryStream
        {
            public AreaStream(byte[] ebx) : base(ebx) { }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int read = base.Read(buffer, offset, count);
                if (read == 0 && count > 0)
                    throw new InvalidDataException("the file is damaged");
                return read;
            }
        }

        internal static byte[] Write(EbxAsset asset)
        {
            using (EbxBaseWriter writer = EbxBaseWriter.CreateWriter(new MemoryStream()))
            {
                writer.WriteAsset(asset);
                return writer.ToByteArray();
            }
        }

        // adds to the winner what a mod's lists have and the game's don't; the winner's own entries and order stay
        internal static void AddMissing(EbxAsset winner, EbxAsset mod, EbxAsset game, out int bundles, out int superBundles)
        {
            // both lists are read before anything is added, so a damaged file adds nothing
            List<object> newBundles = FindMissing(BundlesOf(winner), BundlesOf(mod), BundlesOf(game), bundle => ((dynamic)bundle).Name.ToString());
            List<object> newSuperBundles = FindMissing(SuperBundlesOf(winner), SuperBundlesOf(mod), SuperBundlesOf(game), name => name.ToString());

            foreach (object bundle in newBundles)
                BundlesOf(winner).Add(bundle);
            foreach (object superBundle in newSuperBundles)
                SuperBundlesOf(winner).Add(superBundle);
            bundles = newBundles.Count;
            superBundles = newSuperBundles.Count;
        }

        private static List<object> FindMissing(IList winner, IList mod, IList game, Func<object, string> nameOf)
        {
            HashSet<string> known = new HashSet<string>(game.Cast<object>().Concat(winner.Cast<object>()).Select(nameOf), StringComparer.OrdinalIgnoreCase);
            return mod.Cast<object>().Where(entry => !string.IsNullOrWhiteSpace(nameOf(entry)) && known.Add(nameOf(entry))).ToList();
        }

        private static IList BundlesOf(EbxAsset asset) => (IList)((dynamic)asset.RootObject).Bundles;
        private static IList SuperBundlesOf(EbxAsset asset) => (IList)((dynamic)asset.RootObject).SuperBundles;

        internal static int CountBundles(EbxAsset asset) => BundlesOf(asset).Count;
    }
}
