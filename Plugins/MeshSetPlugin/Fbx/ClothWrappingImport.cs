using Frosty.Core;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using MeshSetPlugin.Resources;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MeshSetPlugin
{
    // [DAV fix] a cloth mesh comes with a wrapping res that has one entry per vertex, so an import rebuilds it for the new vertices
    internal class ClothWrappingImport
    {
        private class Wrapping
        {
            public ResAssetEntry Entry;
            public ClothWrappingData Source;
            public List<ClothVertices> Vertices;
            public ClothWrappingData.Lod[] Lods;
        }

        // metres between a cloth vertex and the vertex whose cloth entry it got, past which the Log warns
        private const double FarFromCloth = 0.1;

        private readonly List<Wrapping> m_wrappings = new List<Wrapping>();
        private readonly List<ResAssetEntry> m_entries = new List<ResAssetEntry>();
        private readonly HashSet<MeshSetSection> m_noBlend = new HashSet<MeshSetSection>();
        private readonly ILogger m_logger;
        private bool m_failed;
        private int m_kept;
        private int m_total;

        private ClothWrappingImport(ILogger logger)
        {
            m_logger = logger;
        }

        // null when the mesh has no cloth wrapping
        public static ClothWrappingImport Create(EbxAssetEntry meshEntry, ResAssetEntry meshRes, ILogger logger)
        {
            ClothWrappingImport import = new ClothWrappingImport(logger);
            try
            {
                List<EbxAssetEntry> shared = new List<EbxAssetEntry>();
                import.m_entries.AddRange(FindWrappings(meshEntry, shared));
                if (import.m_entries.Count == 0)
                {
                    return null;
                }

                // the game's own mesh and wrapping are the cleanest pair to copy from, the project's own only when the game's don't fit
                List<ClothVertices> original = null;
                try
                {
                    original = ReadVertices(meshRes, true);
                }
                catch (Exception)
                {
                    // the project's own mesh is tried below
                }
                List<ClothVertices> current = null;
                bool currentRead = false;

                for (int i = 0; i < import.m_entries.Count; i++)
                {
                    ResAssetEntry entry = import.m_entries[i];
                    if (shared[i] != null)
                    {
                        logger.LogWarning("Cloth: {0} is also used by {1}, so it was left as it is and the cloth can break in game. Duplicate the wrapping asset for this mesh and point its cloth blueprint at the copy.", entry.Name, shared[i].Name);

                        // it stays the other mesh's: reverting this mesh must not revert it
                        import.m_entries[i] = null;
                        continue;
                    }

                    ClothWrappingData originalData = entry.IsAdded ? null : ClothWrappingData.Read(ReadAll(App.AssetManager.GetOriginalAsset(entry)));
                    ClothWrappingData currentData = entry.IsAdded || entry.HasModifiedData ? ClothWrappingData.Read(ReadAll(App.AssetManager.GetRes(entry))) : originalData;

                    Wrapping wrapping = new Wrapping { Entry = entry };
                    if (Fits(originalData, original))
                    {
                        wrapping.Source = originalData;
                        wrapping.Vertices = original;
                    }
                    else if (Fits(currentData, original))
                    {
                        wrapping.Source = currentData;
                        wrapping.Vertices = original;
                    }
                    else
                    {
                        if (!currentRead)
                        {
                            currentRead = true;
                            current = original == null || meshRes.IsAdded || meshRes.HasModifiedData ? ReadVertices(meshRes, false) : original;
                        }
                        if (!Fits(currentData, current))
                        {
                            logger.LogWarning("Cloth: {0} doesn't fit this mesh's vertices, so it was left as it is and the cloth can break in game.", entry.Name);
                            continue;
                        }
                        wrapping.Source = currentData;
                        wrapping.Vertices = current;
                    }

                    wrapping.Lods = new ClothWrappingData.Lod[wrapping.Source.Lods.Count];
                    import.m_wrappings.Add(wrapping);
                }
            }
            catch (Exception e)
            {
                import.m_failed = true;
                logger.LogWarning("Cloth: the wrapping of this mesh could not be read ({0}), so it was left as it is and the cloth can break in game.", e.Message);
            }
            return import.m_entries.Count > 0 ? import : null;
        }

        // a part of the section came from an FBX mesh without the BlendWeights colours, so its blend of 0 is not a painted one
        public void NoBlendColours(MeshSetSection section)
        {
            m_noBlend.Add(section);
        }

        // sections and buffers are the LOD's new sections in vertex buffer order; cloth values in the buffers are corrected in place
        public void ProcessLod(int lodIndex, List<MeshSetSection> sections, List<byte[]> buffers)
        {
            if (m_failed || m_wrappings.Count == 0)
            {
                return;
            }

            try
            {
                List<ClothVertices.Block> blocks = new List<ClothVertices.Block>();
                for (int i = 0; i < sections.Count; i++)
                {
                    blocks.Add(new ClothVertices.Block
                    {
                        Data = buffers[i],
                        Offset = 0,
                        Count = (int)sections[i].VertexCount,
                        Decl = sections[i].GeometryDeclDesc[0],
                        NoBlend = m_noBlend.Contains(sections[i])
                    });
                }

                ClothVertices target = ClothVertices.Read(blocks);
                if (target == null)
                {
                    throw new InvalidDataException("vertex positions in a format the cloth code doesn't read");
                }
                float[] painted = (float[])target.Blend.Clone();

                foreach (Wrapping wrapping in m_wrappings)
                {
                    ClothVertices source = wrapping.Vertices[lodIndex];
                    if (source.Count == 0 && target.Count > 0)
                    {
                        throw new InvalidDataException("LOD " + lodIndex + " had no vertices to copy cloth entries from");
                    }

                    int kept;
                    int[] map = ClothWrappingTransfer.Match(source, target, out kept);
                    wrapping.Lods[lodIndex] = ClothWrappingTransfer.Rebuild(wrapping.Source.Lods[lodIndex], source, target, map);

                    if (lodIndex == 0 && wrapping == m_wrappings[0])
                    {
                        m_kept = kept;
                        m_total = target.Count;
                        try
                        {
                            Report(blocks, sections, source, target, map, painted, wrapping.Lods[0].WeightSize == 4);
                        }
                        catch (Exception)
                        {
                            // the rebuilt wrapping is worth more than the hints
                        }
                    }
                }
                target.WriteBack();
            }
            catch (Exception e)
            {
                m_failed = true;
                m_logger.LogWarning("Cloth: the wrapping could not be rebuilt ({0}), so it was left as it is and the cloth can break in game.", e.Message);
            }
        }

        // names the materials painted out of the cloth, and the ones the cloth would pull around from far away
        private void Report(List<ClothVertices.Block> blocks, List<MeshSetSection> sections, ClothVertices source, ClothVertices target, int[] map, float[] painted, bool takesPaint)
        {
            int first = 0;
            for (int s = 0; s < blocks.Count; first += blocks[s].Count, s++)
            {
                bool allPainted = blocks[s].Count > 0 && !blocks[s].NoBlend;
                int wasCloth = 0;
                int far = 0;
                double farthest = 0;
                for (int i = first; i < first + blocks[s].Count; i++)
                {
                    int j = map[i];
                    if (!target.HasBlend[i] || !source.HasBlend[j])
                    {
                        allPainted = false;
                        continue;
                    }
                    if (painted[i] != 0)
                    {
                        allPainted = false;
                    }
                    if (source.Blend[j] * 255.0 >= 2)
                    {
                        wasCloth++;
                    }

                    double x = target.Pos[i * 3] - source.Pos[j * 3];
                    double y = target.Pos[i * 3 + 1] - source.Pos[j * 3 + 1];
                    double z = target.Pos[i * 3 + 2] - source.Pos[j * 3 + 2];
                    double distance = Math.Sqrt(x * x + y * y + z * z);
                    if (target.Blend[i] * 255.0 >= 2 && distance > FarFromCloth)
                    {
                        far++;
                        farthest = Math.Max(farthest, distance);
                    }
                }

                if (allPainted && wasCloth > 0)
                {
                    if (takesPaint)
                    {
                        m_logger.LogWarning("Cloth: {0} has its BlendWeights colours painted black on every vertex, so it now follows the bones and not the cloth.", sections[s].Name);
                    }
                    else
                    {
                        m_logger.LogWarning("Cloth: {0} has its BlendWeights colours painted black, but this mesh's kind of cloth entry doesn't take a repainted blend yet, so it is still cloth.", sections[s].Name);
                    }
                }
                else if (far > 0)
                {
                    string advice = takesPaint ? " If it is meant to be hidden or stiff, paint its BlendWeights colours black in the FBX and it will follow the bones." : "";
                    m_logger.LogWarning("Cloth: {0} of the {1} vertices of {2} sit more than {3:0} cm from the cloth they follow (up to {4:0} cm), so that part can move oddly or spike in game.{5}", far, blocks[s].Count, sections[s].Name, FarFromCloth * 100, farthest * 100, advice);
                }
            }
        }

        // run with the import's other edits, once every LOD went through; never throws, the mesh's own edits are half done by then
        public void Apply(ResAssetEntry meshRes)
        {
            try
            {
                int rebuilt = 0;
                foreach (Wrapping wrapping in m_wrappings)
                {
                    if (m_failed || wrapping.Lods.Contains(null))
                    {
                        continue;
                    }

                    ClothWrappingData data = new ClothWrappingData { FileHeader = wrapping.Source.FileHeader, Trailer = wrapping.Source.Trailer };
                    data.Lods.AddRange(wrapping.Lods);
                    byte[] bytes = data.Write();

                    byte[] now = ReadAll(App.AssetManager.GetRes(wrapping.Entry));
                    if (now == null || !now.SequenceEqual(bytes))
                    {
                        App.AssetManager.ModifyRes(wrapping.Entry.ResRid, bytes);
                    }
                    rebuilt++;
                }

                // reverting the mesh then reverts its wrapping too; a wrapping the project added would be removed by that
                foreach (ResAssetEntry entry in m_entries)
                {
                    if (entry != null && !entry.IsAdded && entry.HasModifiedData)
                    {
                        meshRes.LinkAsset(entry);
                    }
                }

                if (rebuilt > 0)
                {
                    m_logger.Log("Cloth: wrapping rebuilt for the imported mesh (LOD 0: {0} of {1} vertices are ones the old mesh had).", m_kept, m_total);
                }
            }
            catch (Exception e)
            {
                m_logger.LogWarning("Cloth: the rebuilt wrapping could not be saved ({0}), so the cloth can break in game.", e.Message);
            }
        }

        // shared gets, for each wrapping found, another mesh's blueprint that uses it too, or null
        private static List<ResAssetEntry> FindWrappings(EbxAssetEntry meshEntry, List<EbxAssetEntry> shared)
        {
            List<ResAssetEntry> found = new List<ResAssetEntry>();
            List<EbxAssetEntry> assets = new List<EbxAssetEntry>();
            List<EbxAssetEntry> blueprints = new List<EbxAssetEntry>();
            foreach (EbxAssetEntry blueprint in App.AssetManager.EnumerateEbx())
            {
                if (blueprint.Type != "ClothObjectBlueprint")
                {
                    continue;
                }
                blueprints.Add(blueprint);
                if (!blueprint.ContainsDependency(meshEntry.Guid))
                {
                    continue;
                }

                // the blueprint's ClothEntityData names the mesh and its wrapping
                foreach (object obj in App.AssetManager.GetEbx(blueprint).Objects)
                {
                    if (!(obj.GetType().GetProperty("Mesh")?.GetValue(obj) is PointerRef mesh) || !(obj.GetType().GetProperty("ClothWrapping")?.GetValue(obj) is PointerRef wrapping))
                    {
                        continue;
                    }
                    if (mesh.Type != PointerRefType.External || mesh.External.FileGuid != meshEntry.Guid || wrapping.Type != PointerRefType.External)
                    {
                        continue;
                    }
                    Add(found, assets, App.AssetManager.GetEbxEntry(wrapping.External.FileGuid));
                }
            }

            if (found.Count == 0 && meshEntry.Name.EndsWith("_mesh", StringComparison.OrdinalIgnoreCase))
            {
                // every wrapping in the game is named after its mesh
                Add(found, assets, App.AssetManager.GetEbxEntry(meshEntry.Name.Substring(0, meshEntry.Name.Length - 5) + "_ClothWrappingAsset"));
            }

            // a copied mesh whose blueprint still names the first mesh's wrapping would break that mesh's cloth
            foreach (EbxAssetEntry asset in assets)
            {
                shared.Add(blueprints.FirstOrDefault(b => b.ContainsDependency(asset.Guid) && !b.ContainsDependency(meshEntry.Guid)));
            }
            return found;
        }

        private static void Add(List<ResAssetEntry> found, List<EbxAssetEntry> assets, EbxAssetEntry wrappingEntry)
        {
            if (wrappingEntry == null || wrappingEntry.Type != "ClothWrappingAsset")
            {
                return;
            }

            object root = App.AssetManager.GetEbx(wrappingEntry).RootObject;
            if (root.GetType().GetProperty("ClothWrappingAssetResource")?.GetValue(root) is ResourceRef resRef)
            {
                ResAssetEntry resEntry = App.AssetManager.GetResEntry(resRef);
                if (resEntry != null && !found.Contains(resEntry))
                {
                    found.Add(resEntry);
                    assets.Add(wrappingEntry);
                }
            }
        }

        private static bool Fits(ClothWrappingData data, List<ClothVertices> vertices)
        {
            if (data == null || vertices == null || data.Lods.Count != vertices.Count)
            {
                return false;
            }
            for (int i = 0; i < vertices.Count; i++)
            {
                if (data.Lods[i].Count != vertices[i].Count)
                {
                    return false;
                }
            }
            return true;
        }

        // the cloth values of every LOD, from the game's own mesh or from the project's; null when they can't be read
        private static List<ClothVertices> ReadVertices(ResAssetEntry meshRes, bool original)
        {
            MeshSet meshSet;
            if (original)
            {
                Stream stream = App.AssetManager.GetOriginalAsset(meshRes);
                if (stream == null)
                {
                    return null;
                }
                using (NativeReader reader = new NativeReader(stream))
                {
                    meshSet = new MeshSet();
                    meshSet.Read(reader, App.AssetManager, meshRes, null);
                }

                // an import overwrites the res meta that says where vertex data inside the game's res is
                if (meshRes.HasModifiedData && meshSet.Lods.Any(l => l.ChunkId == Guid.Empty))
                {
                    return null;
                }
            }
            else
            {
                meshSet = App.AssetManager.GetResAs<MeshSet>(meshRes);
            }

            List<ClothVertices> lods = new List<ClothVertices>();
            foreach (MeshSetLod lod in meshSet.Lods)
            {
                byte[] data = lod.InlineData;
                if (lod.ChunkId != Guid.Empty)
                {
                    ChunkAssetEntry chunk = App.AssetManager.GetChunkEntry(lod.ChunkId);
                    data = chunk == null ? null : ReadAll(original ? App.AssetManager.GetOriginalAsset(chunk) : App.AssetManager.GetChunk(chunk));
                }
                if (data == null)
                {
                    return null;
                }

                // the wrapping's entries follow the vertex buffer
                List<ClothVertices.Block> blocks = new List<ClothVertices.Block>();
                foreach (MeshSetSection section in lod.Sections.Where(s => s.VertexCount > 0).OrderBy(s => s.VertexOffset))
                {
                    blocks.Add(new ClothVertices.Block { Data = data, Offset = (int)section.VertexOffset, Count = (int)section.VertexCount, Decl = section.GeometryDeclDesc[0] });
                }

                ClothVertices vertices = ClothVertices.Read(blocks);
                if (vertices == null)
                {
                    return null;
                }
                lods.Add(vertices);
            }
            return lods;
        }

        private static byte[] ReadAll(Stream stream)
        {
            if (stream == null)
            {
                return null;
            }
            using (stream)
            using (MemoryStream copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                return copy.ToArray();
            }
        }
    }
}
