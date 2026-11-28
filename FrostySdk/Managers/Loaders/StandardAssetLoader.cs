using FrostySdk.IO;
using System.Collections.Generic;
using System.IO;
using FrostySdk.Managers.Entries;

namespace FrostySdk.Managers
{
    public partial class AssetManager
    {
        internal class StandardAssetLoader : IAssetLoader
        {
            private class SuperBundleToc
            {
                public string Name;
                public DbObject Toc;
                public List<DbObject> Bundles = new List<DbObject>();
            }

            // [MEA fix] tocs and bundles are parsed ahead on the worker pool, added here in the original order
            public void Load(AssetManager parent, BinarySbDataHelper helper)
            {
                List<string> superBundleNames = new List<string>();
                foreach (string superBundleName in parent.m_fileSystem.SuperBundles)
                {
                    if (parent.m_fileSystem.ResolvePath(string.Format("{0}.toc", superBundleName)) != "")
                        superBundleNames.Add(superBundleName);
                }

                LoadPipeline<SuperBundleToc> pipeline = new LoadPipeline<SuperBundleToc>(parent, superBundleNames,
                    i => ReadToc(parent, superBundleNames[i]),
                    sb => sb.Bundles.Count,
                    (sb, start, count) => ReadBundles(parent, sb, start, count));
                int sbCount = pipeline.Count;

                for (int sbIndex = 0; sbIndex < sbCount; sbIndex++)
                {
                    string superBundleName = pipeline.Name(sbIndex);
                    SuperBundleToc sb = pipeline.WaitToc(sbIndex);

                    // [MEA fix] add the superbundle first, so its toc chunks get its own index (was the previous one's)
                    parent.m_superBundles.Add(new SuperBundleEntry() { Name = superBundleName });
                    parent.ProcessTocChunks(sb.Toc, string.Format("{0}.toc", superBundleName), helper, false);

                    parent.WriteToLog("Loading Data {0}/{1} (up to {2} at once): {3}", sbIndex + 1, sbCount, WorkerPool.MaxThreads, superBundleName);
                    parent.WriteToLog("progress:{0}", sbIndex * 100.0 / sbCount);

                    int added = 0;
                    while (added < sb.Bundles.Count)
                    {
                        pipeline.UpdateList(sbIndex, added, sb.Bundles.Count);
                        DbObject[] parsed = pipeline.WaitBatch(sbIndex, added);

                        for (int i = 0; i < parsed.Length; i++)
                        {
                            string bundleName = sb.Bundles[added + i].GetValue<string>("id").ToLower();

                            // add new bundle entry
                            parent.m_bundles.Add(new BundleEntry { Name = bundleName, SuperBundleId = parent.m_superBundles.Count - 1 });
                            int bundleId = parent.m_bundles.Count - 1;

                            // process assets
                            parent.ProcessBundleEbx(parsed[i], bundleId, helper);
                            parent.ProcessBundleRes(parsed[i], bundleId, helper);
                            parent.ProcessBundleChunks(parsed[i], bundleId, helper);
                        }

                        added += parsed.Length;
                        parent.WriteToLog("progress:{0}", (sbIndex + added / (double)sb.Bundles.Count) * 100.0 / sbCount);
                    }
                }
            }

            private static SuperBundleToc ReadToc(AssetManager parent, string superBundleName)
            {
                SuperBundleToc sb = new SuperBundleToc { Name = superBundleName };

                string path = parent.m_fileSystem.ResolvePath(string.Format("{0}.toc", superBundleName));
                using (DbReader reader = new DbReader(new FileStream(path, FileMode.Open, FileAccess.Read), parent.m_fileSystem.CreateDeobfuscator()))
                    sb.Toc = reader.ReadDbObject();

                foreach (DbObject bundle in sb.Toc.GetValue<DbObject>("bundles"))
                    sb.Bundles.Add(bundle);
                return sb;
            }

            private static DbObject[] ReadBundles(AssetManager parent, SuperBundleToc sb, int start, int count)
            {
                DbObject[] parsed = new DbObject[count];
                using (NativeReader sbReader = new NativeReader(new FileStream(parent.m_fileSystem.ResolvePath(string.Format("{0}.sb", sb.Name)), FileMode.Open, FileAccess.Read)))
                {
                    for (int i = 0; i < count; i++)
                    {
                        DbObject bundle = sb.Bundles[start + i];
                        long offset = bundle.GetValue<long>("offset");
                        long size = bundle.GetValue<long>("size");

                        using (DbReader reader = new DbReader(sbReader.CreateViewStream(offset, size), parent.m_fileSystem.CreateDeobfuscator()))
                            parsed[i] = reader.ReadDbObject();
                    }
                }
                return parsed;
            }
        }
    }
}
