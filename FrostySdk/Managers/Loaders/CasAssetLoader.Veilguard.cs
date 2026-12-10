using FrostySdk.BaseProfile;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace FrostySdk.Managers
{
    public partial class AssetManager
    {
        internal partial class CasAssetLoader
        {
            // [DAV fix] same result as Load, but the asset lists are read straight from the bundle bytes on the worker threads
            private void LoadVeilguard(AssetManager parent, BinarySbDataHelper helper)
            {
                CultureInfo culture = CultureInfo.CurrentCulture;
                uint salt = BaseBinarySb.GetSalt();

                List<SuperBundleInfo> sbInfos = new List<SuperBundleInfo>(parent.m_fileSystem.EnumerateSuperBundleInfos());
                LoadPipeline<PreparedSuperBundle, VeilguardBundle> pipeline = new LoadPipeline<PreparedSuperBundle, VeilguardBundle>(parent, sbInfos.ConvertAll(sbInfo => sbInfo.Name),
                    i => ReadTocs(parent, sbInfos[i], i),
                    sb => sb.Bundles.Count,
                    (sb, start, count) =>
                    {
                        using (CasFile casFile = new CasFile(parent))
                            return ReadBundles(parent, sb.Bundles, start, count, data => VeilguardBundle.Parse(parent, data, culture, salt, casFile));
                    });
                int sbCount = pipeline.Count;
                VeilguardAdder adder = new VeilguardAdder(parent, helper);

                for (int sbIndex = 0; sbIndex < sbCount; sbIndex++)
                {
                    string sbName = pipeline.Name(sbIndex);
                    parent.m_superBundles.Add(new SuperBundleEntry() { Name = sbName });

                    PreparedSuperBundle sb = pipeline.WaitToc(sbIndex);
                    long tocStart = LoadTimings.Now;
                    AddTocChunks(parent, sb);
                    LoadTimings.Add(LoadTimings.Step.TocChunks, tocStart);

                    parent.WriteToLog("Loading Data {0}/{1} (up to {2} at once): {3}", sbIndex + 1, sbCount, WorkerPool.MaxThreads, sbName);
                    parent.WriteToLog("progress:{0}", sbIndex * 100.0 / sbCount);

                    int added = 0;
                    while (added < sb.Bundles.Count)
                    {
                        pipeline.UpdateList(sbIndex, added, sb.Bundles.Count);
                        VeilguardBundle[] parsed = pipeline.WaitBatch(sbIndex, added);

                        for (int i = 0; i < parsed.Length; i++)
                        {
                            parent.m_bundles.Add(new BundleEntry { Name = sb.Bundles[added + i].Name, SuperBundleId = sbIndex });
                            adder.Add(parsed[i], parent.m_bundles.Count - 1);
                        }

                        added += parsed.Length;
                        parent.WriteToLog("progress:{0}", (sbIndex + added / (double)sb.Bundles.Count) * 100.0 / sbCount);
                    }
                }
            }

            // the cas file a batch read last stays open, since bundles next to each other mostly share one
            private class CasFile : IDisposable
            {
                private readonly AssetManager parent;
                private string path;
                private FileStream stream;

                public CasFile(AssetManager inParent)
                {
                    parent = inParent;
                }

                public byte[] Read(string casPath, int offset, int size)
                {
                    if (casPath != path)
                    {
                        Dispose();
                        stream = new FileStream(parent.m_fileSystem.ResolvePath(casPath), FileMode.Open, FileAccess.Read, FileShare.Read);
                        path = casPath;
                    }

                    byte[] buffer = new byte[size];
                    stream.Position = offset;
                    int total = 0;
                    while (total < size)
                    {
                        int read = stream.Read(buffer, total, size - total);
                        if (read == 0)
                            break;
                        total += read;
                    }
                    return buffer;
                }

                public void Dispose()
                {
                    stream?.Dispose();
                    stream = null;
                    path = null;
                }
            }

            private class VeilguardBundle
            {
                // read the old way when the layout isn't the usual one
                public DbObject Fallback;

                public int EbxCount;
                public int ResCount;
                public int ChunkCount;
                public string[] EbxNames;
                public string[] ResNames;
                public Guid[] ChunkIds;

                // one per asset, in ebx, res, chunk order
                public int[] Offsets;
                public int[] Sizes;
                public int[] Locations;

                private byte[] blob;
                private bool littleEndian;
                private int sha1s;
                private int ebxTable;
                private int resTable;
                private int resTypes;
                private int resMetas;
                private int resRids;
                private int chunkTable;

                [ThreadStatic]
                private static char[] nameChars;

                public static VeilguardBundle Parse(AssetManager parent, byte[] data, CultureInfo culture, uint salt, CasFile casFile)
                {
                    try
                    {
                        VeilguardBundle bundle = new VeilguardBundle();
                        if (bundle.Read(parent, data, culture, salt, casFile))
                            return bundle;
                    }
                    catch (Exception)
                    {
                        // anything unexpected is left to the old reader, which reports it the way it always did
                    }

                    return new VeilguardBundle { Fallback = ParseBundle(parent, data) };
                }

                public Sha1 Sha1(int index, byte[] scratch)
                {
                    Buffer.BlockCopy(blob, sha1s + 20 * index, scratch, 0, 20);
                    return new Sha1(scratch);
                }

                public uint EbxOriginalSize(int index) => Field(ebxTable + 8 * index + 4);

                public uint ResOriginalSize(int index) => Field(resTable + 8 * index + 4);

                public uint ResType(int index) => Field(resTypes + 4 * index);

                public byte[] ResMeta(int index)
                {
                    byte[] meta = new byte[0x10];
                    Buffer.BlockCopy(blob, resMetas + 0x10 * index, meta, 0, 0x10);
                    return meta;
                }

                public long ResRid(int index)
                {
                    int pos = resRids + 8 * index;
                    return littleEndian ? (long)Field(pos + 4) << 32 | Field(pos) : (long)Field(pos) << 32 | Field(pos + 4);
                }

                public uint LogicalOffset(int index) => Field(chunkTable + 24 * index + 16);

                public uint LogicalSize(int index) => Field(chunkTable + 24 * index + 20);

                // the bundle's own numbers are in the byte order its header was written in
                private uint Field(long pos)
                {
                    return littleEndian
                        ? (uint)(blob[pos] | blob[pos + 1] << 8 | blob[pos + 2] << 16 | blob[pos + 3] << 24)
                        : UInt(blob, pos);
                }

                private bool Read(AssetManager parent, byte[] data, CultureInfo culture, uint salt, CasFile casFile)
                {
                    if (IsObfuscated(data))
                        return false;

                    int bundleOffset = (int)UInt(data, 0);
                    int bundleSize = (int)UInt(data, 4);
                    LocationReader locations = new LocationReader(data, UInt(data, 8), UInt(data, 12), UInt(data, 16));

                    // the bundle sits in this data or in a cas file, then the first location is the bundle's own
                    long start = bundleOffset;
                    blob = data;
                    if (bundleOffset == 0 && bundleSize == 0)
                    {
                        locations.Next(out int offset, out int size, out int location);
                        string path = parent.m_fileSystem.GetFilePath((location >> 8) & 0xFF, location & 0xFF, (location & 0x10000) != 0);
                        blob = casFile.Read(path, offset, size);
                        start = 0;
                        if (IsObfuscated(blob))
                            return false;
                    }
                    else if (bundleOffset < 0)
                    {
                        return false;
                    }

                    uint size32 = UInt(blob, start);
                    if (size32 < 0x20)
                        return false;

                    // same order as the old reader: big endian first, then little
                    uint magic = Field(start + 4) ^ salt;
                    if (!BaseBinarySb.IsValidMagic((BaseBinarySb.Magic)magic))
                    {
                        littleEndian = true;
                        magic = Field(start + 4) ^ salt;
                    }
                    if (magic != (uint)BaseBinarySb.Magic.Standard)
                        return false;

                    uint totalCount = Field(start + 8);
                    uint ebxCount = Field(start + 12);
                    uint resCount = Field(start + 16);
                    uint chunkCount = Field(start + 20);
                    uint stringsOffset = Field(start + 24) - 0x20;

                    // the old reader copies what follows the header and counts every offset from there
                    long buffer = start + 0x24;
                    long end = buffer + (size32 - 0x20);
                    long count = (long)ebxCount + resCount + chunkCount;
                    long pos = buffer + 20L * totalCount;
                    long ebxPos = pos;
                    long resPos = ebxPos + 8L * ebxCount;
                    long resTypePos = resPos + 8L * resCount;
                    long resMetaPos = resTypePos + 4L * resCount;
                    long resRidPos = resMetaPos + 0x10L * resCount;
                    long chunkPos = resRidPos + 8L * resCount;
                    if (end > blob.Length || count > totalCount || chunkPos + 24L * chunkCount > end)
                        return false;

                    sha1s = (int)buffer;
                    ebxTable = (int)ebxPos;
                    resTable = (int)resPos;
                    resTypes = (int)resTypePos;
                    resMetas = (int)resMetaPos;
                    resRids = (int)resRidPos;
                    chunkTable = (int)chunkPos;
                    EbxCount = (int)ebxCount;
                    ResCount = (int)resCount;
                    ChunkCount = (int)chunkCount;

                    EbxNames = new string[EbxCount];
                    for (int i = 0; i < EbxCount; i++)
                    {
                        string name = ReadName(blob, buffer + (uint)(stringsOffset + Field(ebxTable + 8 * i)), end, culture);
                        if (name == null)
                            return false;
                        EbxNames[i] = name;
                    }

                    ResNames = new string[ResCount];
                    for (int i = 0; i < ResCount; i++)
                    {
                        string name = ReadName(blob, buffer + (uint)(stringsOffset + Field(resTable + 8 * i)), end, null);
                        if (name == null)
                            return false;
                        ResNames[i] = name;
                    }

                    ChunkIds = new Guid[ChunkCount];
                    for (int i = 0; i < ChunkCount; i++)
                    {
                        int p = chunkTable + 24 * i;
                        short b = littleEndian ? (short)(blob[p + 4] | blob[p + 5] << 8) : (short)(blob[p + 4] << 8 | blob[p + 5]);
                        short c = littleEndian ? (short)(blob[p + 6] | blob[p + 7] << 8) : (short)(blob[p + 6] << 8 | blob[p + 7]);
                        ChunkIds[i] = new Guid((int)Field(p), b, c, blob[p + 8], blob[p + 9], blob[p + 10], blob[p + 11], blob[p + 12], blob[p + 13], blob[p + 14], blob[p + 15]);
                    }

                    Offsets = new int[count];
                    Sizes = new int[count];
                    Locations = new int[count];
                    for (int i = 0; i < count; i++)
                        locations.Next(out Offsets[i], out Sizes[i], out Locations[i]);

                    return true;
                }

                // null when the name runs past the end of the data
                private static string ReadName(byte[] blob, long pos, long end, CultureInfo lowerCulture)
                {
                    char[] chars = nameChars ?? (nameChars = new char[256]);
                    int length = 0;
                    bool plainLower = true;

                    while (true)
                    {
                        if (pos >= end)
                            return null;

                        byte b = blob[pos++];
                        if (b == 0)
                            break;

                        if (length == chars.Length)
                        {
                            Array.Resize(ref chars, chars.Length * 2);
                            nameChars = chars;
                        }

                        if (b >= 0x80 || (b >= 'A' && b <= 'Z'))
                            plainLower = false;
                        chars[length++] = (char)b;
                    }

                    string name = new string(chars, 0, length);
                    return (lowerCulture == null || plainLower) ? name : name.ToLower(lowerCulture);
                }

                // the two headers the deobfuscator would act on
                private static bool IsObfuscated(byte[] data)
                {
                    uint magic = (uint)(data[0] | data[1] << 8 | data[2] << 16 | data[3] << 24);
                    return magic == 0x01CED100 || magic == 0x03CED100;
                }

                private static uint UInt(byte[] data, long pos) => (uint)(data[pos] << 24 | data[pos + 1] << 16 | data[pos + 2] << 8 | data[pos + 3]);

                // where each asset's data is: a flag says when the cas file changes, then offset and size
                private struct LocationReader
                {
                    private readonly byte[] data;
                    private readonly long flags;
                    private readonly uint total;
                    private long pos;
                    private uint index;
                    private int location;

                    public LocationReader(byte[] inData, uint locationOffset, uint totalCount, uint dataOffset)
                    {
                        data = inData;
                        flags = locationOffset;
                        total = totalCount;
                        pos = dataOffset;
                        index = 0;
                        location = 0;
                    }

                    public void Next(out int offset, out int size, out int outLocation)
                    {
                        if (index >= total)
                            throw new InvalidDataException();

                        if (data[flags + index++] == 1)
                        {
                            location = (data[pos + 1] == 1 ? 0x10000 : 0) | data[pos + 2] << 8 | data[pos + 3];
                            pos += 4;
                        }

                        offset = (int)UInt(data, pos);
                        size = (int)UInt(data, pos + 4);
                        outLocation = location;
                        pos += 8;
                    }
                }
            }

            // the loading thread's part: look each asset up once and add it
            private class VeilguardAdder
            {
                private readonly AssetManager parent;
                private readonly BinarySbDataHelper helper;
                // an exact name seen before skips the slower lookup in the asset list
                private readonly Dictionary<string, EbxAssetEntry> ebxByName = new Dictionary<string, EbxAssetEntry>();
                private readonly Dictionary<int, string> casPaths = new Dictionary<int, string>();
                private readonly byte[] sha1 = new byte[20];

                public VeilguardAdder(AssetManager inParent, BinarySbDataHelper inHelper)
                {
                    parent = inParent;
                    helper = inHelper;
                }

                public void Add(VeilguardBundle bundle, int bundleId)
                {
                    if (bundle.Fallback != null)
                    {
                        parent.ProcessBundleEbx(bundle.Fallback, bundleId, helper);
                        parent.ProcessBundleRes(bundle.Fallback, bundleId, helper);
                        parent.ProcessBundleChunks(bundle.Fallback, bundleId, helper);
                        return;
                    }

                    long start = LoadTimings.Now;
                    AddEbx(bundle, bundleId);
                    LoadTimings.Add(LoadTimings.Step.AddEbx, start);

                    start = LoadTimings.Now;
                    AddRes(bundle, bundleId);
                    LoadTimings.Add(LoadTimings.Step.AddRes, start);

                    start = LoadTimings.Now;
                    AddChunks(bundle, bundleId);
                    LoadTimings.Add(LoadTimings.Step.AddChunks, start);
                }

                private void AddEbx(VeilguardBundle bundle, int bundleId)
                {
                    for (int i = 0; i < bundle.EbxCount; i++)
                    {
                        string name = bundle.EbxNames[i];
                        if (!ebxByName.TryGetValue(name, out EbxAssetEntry entry))
                        {
                            if (!parent.m_ebxList.TryGetValue(name, out entry))
                            {
                                entry = new EbxAssetEntry
                                {
                                    Name = name,
                                    Sha1 = bundle.Sha1(i, sha1),
                                    Size = bundle.Sizes[i],
                                    OriginalSize = bundle.EbxOriginalSize(i),
                                    Location = AssetDataLocation.CasNonIndexed,
                                    ExtraData = new AssetExtraData { DataOffset = bundle.Offsets[i], CasPath = CasPath(bundle.Locations[i]) }
                                };
                                entry.BaseSha1 = parent.m_resourceManager.GetBaseSha1(entry.Sha1);
                                parent.m_ebxList.Add(name, entry);
                            }
                            ebxByName.Add(name, entry);
                        }

                        entry.Bundles.Add(bundleId);
                    }
                }

                private void AddRes(VeilguardBundle bundle, int bundleId)
                {
                    for (int i = 0; i < bundle.ResCount; i++)
                    {
                        uint resType = bundle.ResType(i);
                        if (ProfilesLibrary.IsResTypeIgnored((ResourceType)resType))
                            continue;

                        string name = bundle.ResNames[i];
                        if (!parent.m_resList.TryGetValue(name, out ResAssetEntry entry))
                        {
                            int index = bundle.EbxCount + i;
                            entry = new ResAssetEntry
                            {
                                Name = name,
                                Sha1 = bundle.Sha1(index, sha1),
                                Size = bundle.Sizes[index],
                                OriginalSize = bundle.ResOriginalSize(i),
                                ResRid = (ulong)bundle.ResRid(i),
                                ResType = resType,
                                ResMeta = bundle.ResMeta(i),
                                Location = AssetDataLocation.CasNonIndexed,
                                ExtraData = new AssetExtraData { DataOffset = bundle.Offsets[index], CasPath = CasPath(bundle.Locations[index]) }
                            };
                            entry.BaseSha1 = parent.m_resourceManager.GetBaseSha1(entry.Sha1);

                            parent.m_resList.Add(name, entry);
                            if (entry.ResRid != 0)
                                parent.m_resRidList.Add(entry.ResRid, entry);
                        }

                        entry.Bundles.Add(bundleId);
                    }
                }

                private void AddChunks(VeilguardBundle bundle, int bundleId)
                {
                    for (int i = 0; i < bundle.ChunkCount; i++)
                    {
                        Guid id = bundle.ChunkIds[i];
                        int index = bundle.EbxCount + bundle.ResCount + i;
                        if (!parent.m_chunkList.TryGetValue(id, out ChunkAssetEntry entry))
                        {
                            entry = new ChunkAssetEntry
                            {
                                Id = id,
                                Sha1 = bundle.Sha1(index, sha1),
                                Size = bundle.Sizes[index],
                                LogicalOffset = bundle.LogicalOffset(i),
                                LogicalSize = bundle.LogicalSize(i),
                                Location = AssetDataLocation.CasNonIndexed,
                                ExtraData = new AssetExtraData { DataOffset = bundle.Offsets[index], CasPath = CasPath(bundle.Locations[index]) }
                            };
                            parent.m_chunkList.Add(id, entry);
                        }

                        // a chunk first seen in a toc gets its sizes from the first bundle that has it
                        if (entry.Size == 0)
                        {
                            entry.Size = bundle.Sizes[index];
                            entry.LogicalOffset = bundle.LogicalOffset(i);
                            entry.LogicalSize = bundle.LogicalSize(i);
                            entry.RangeStart = 0;
                            entry.RangeEnd = 0;
                            entry.BundledSize = 0;
                            entry.IsInline = false;
                        }
                        else if (entry.LogicalSize == 0)
                        {
                            entry.LogicalOffset = bundle.LogicalOffset(i);
                            entry.LogicalSize = bundle.LogicalSize(i);
                            entry.RangeStart = 0;
                            entry.RangeEnd = 0;
                            entry.BundledSize = 0;
                        }

                        entry.Bundles.Add(bundleId);
                    }
                }

                // one shared text per cas file instead of a new one for every asset
                private string CasPath(int location)
                {
                    if (!casPaths.TryGetValue(location, out string path))
                    {
                        path = parent.m_fileSystem.GetFilePath((location >> 8) & 0xFF, location & 0xFF, (location & 0x10000) != 0);
                        casPaths.Add(location, path);
                    }
                    return path;
                }
            }
        }
    }
}
