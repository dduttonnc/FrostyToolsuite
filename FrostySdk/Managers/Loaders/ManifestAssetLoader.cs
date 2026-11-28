using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;

namespace FrostySdk.Managers
{
    public partial class AssetManager
    {
        internal class ManifestAssetLoader : IAssetLoader
        {
            private const int GroupSize = 32;

            public void Load(AssetManager parent, BinarySbDataHelper helper)
            {
                // SWBF2 reads all data from a manifest
                parent.WriteToLog("Loading data from manifest");

                // @todo: Get proper superbundle names
                parent.m_superBundles.Add(new SuperBundleEntry { Name = "<none>" });

                // [SWBF2 fix] bundles are parsed ahead on the worker pool a group at a time, added here in manifest order
                int total = parent.m_fileSystem.ManifestBundleCount;
                List<string> groups = new List<string>();
                for (int first = 0; first < total; first += GroupSize)
                    groups.Add(string.Format("Bundles {0}-{1}", first + 1, Math.Min(first + GroupSize, total)));

                LoadPipeline<int> pipeline = new LoadPipeline<int>(parent, groups,
                    i => i * GroupSize,
                    first => Math.Min(GroupSize, total - first),
                    (first, start, count) => parent.m_fileSystem.ReadManifestBundles(first + start, count),
                    8);

                for (int group = 0; group < pipeline.Count; group++)
                {
                    int first = pipeline.WaitToc(group);
                    int groupCount = Math.Min(GroupSize, total - first);

                    int added = 0;
                    while (added < groupCount)
                    {
                        parent.WriteToLog("Loading Data {0}/{1} (up to {2} at once): manifest bundles", first + added, total, WorkerPool.MaxThreads);
                        parent.WriteToLog("progress:{0}", (first + added) * 100.0 / total);
                        pipeline.UpdateList(group, added, groupCount);

                        DbObject[] parsed = pipeline.WaitBatch(group, added);
                        foreach (DbObject bundle in parsed)
                        {
                            if (bundle == null)
                                continue;

                            BundleEntry be = new BundleEntry { Name = bundle.GetValue<string>("name"), SuperBundleId = 0 };
                            parent.m_bundles.Add(be);

                            // process assets
                            parent.ProcessBundleEbx(bundle, parent.m_bundles.Count - 1, helper);
                            parent.ProcessBundleRes(bundle, parent.m_bundles.Count - 1, helper);
                            parent.ProcessBundleChunks(bundle, parent.m_bundles.Count - 1, helper);
                        }

                        added += parsed.Length;
                    }
                }

                foreach (ChunkAssetEntry entry in parent.m_fileSystem.ProcessManifestChunks())
                {
                    if (!parent.m_chunkList.ContainsKey(entry.Id))
                    {
                        parent.m_chunkList.Add(entry.Id, entry);
                    }
                    else
                    {
                        parent.m_chunkList[entry.Id].SuperBundles.AddRange(entry.SuperBundles);
                    }
                }
            }
        }
    }
}
