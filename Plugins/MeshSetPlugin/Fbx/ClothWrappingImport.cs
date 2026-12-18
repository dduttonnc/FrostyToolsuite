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

        private class Found
        {
            public ResAssetEntry Res;
            public EbxAssetEntry Asset;
            public EbxAssetEntry Blueprint;
            public Guid Cloth;
            public EbxAssetEntry Shared;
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
                List<Found> found = FindWrappings(meshEntry);
                import.m_entries.AddRange(found.Select(f => f.Res));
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
                    if (found[i].Shared != null)
                    {
                        // [DAV fix] names the blueprint the modder has to change: the copy's, not the game's
                        EbxAssetEntry mine = found[i].Blueprint;
                        EbxAssetEntry other = found[i].Shared;
                        if (mine == null)
                        {
                            logger.LogWarning("Cloth: no cloth blueprint names this mesh. The wrapping {0} was found by its name and is used by {1}, so it was left as it is and the cloth of this mesh can break in game. If {1} is meant for this mesh, set the Mesh of its ClothEntityData to this mesh and import the mesh again.", found[i].Asset.Name, other.Name);
                        }
                        else
                        {
                            bool changeMine = mine.IsAdded || !other.IsAdded;
                            logger.LogWarning("Cloth: the wrapping {0} is also used by {1}, so it was left as it is and the cloth of this mesh can break in game. Duplicate {0}, then open {2}, set the ClothWrapping of its ClothEntityData to the copy and import the mesh again.{3}", found[i].Asset.Name, other.Name, changeMine ? mine.Name : other.Name, changeMine ? " Leave " + other.Name + " as it is." : "");
                        }

                        // it stays the other mesh's: reverting this mesh must not revert it
                        import.m_entries[i] = null;
                        continue;
                    }
                    if (found[i].Asset.IsAdded && !entry.IsAdded)
                    {
                        // [DAV fix] a copied wrapping asset without its own res would overwrite the game mesh's wrapping
                        logger.LogWarning("Cloth: the wrapping {0} is a copy that still uses the game's wrapping res {1}, so it was left as it is and the cloth of this mesh can break in game. Duplicate the game's wrapping asset again under a new name, point the cloth blueprint at that copy and import the mesh again.", found[i].Asset.Name, entry.Name);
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
                        if (Fits(currentData, current))
                        {
                            wrapping.Source = currentData;
                            wrapping.Vertices = current;
                        }
                        else if (!FromGameMesh(wrapping, found[i].Cloth, currentData, current, logger))
                        {
                            string advice = currentData == null || current == null || !entry.IsAdded ? "" : " The game mesh it was made for was not found: point the cloth blueprint at a fresh copy of the game's wrapping asset and import the mesh again.";
                            logger.LogWarning("Cloth: {0} doesn't fit this mesh's vertices, so it was left as it is and the cloth can break in game.{1}", entry.Name, advice);
                            continue;
                        }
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

        // Shared is another mesh's blueprint that uses the wrapping too, or null
        private static List<Found> FindWrappings(EbxAssetEntry meshEntry)
        {
            List<Found> found = new List<Found>();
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

                // the blueprint's ClothEntityData names the mesh, its wrapping and the Cloth asset that simulates it
                foreach (object obj in App.AssetManager.GetEbx(blueprint).Objects)
                {
                    Guid wrapping = External(obj, "ClothWrapping");
                    if (External(obj, "Mesh") != meshEntry.Guid || wrapping == Guid.Empty)
                    {
                        continue;
                    }
                    Add(found, App.AssetManager.GetEbxEntry(wrapping), blueprint, External(obj, "Cloth"));
                }
            }

            if (found.Count == 0 && meshEntry.Name.EndsWith("_mesh", StringComparison.OrdinalIgnoreCase))
            {
                // every wrapping in the game is named after its mesh
                Add(found, App.AssetManager.GetEbxEntry(meshEntry.Name.Substring(0, meshEntry.Name.Length - 5) + "_ClothWrappingAsset"), null, Guid.Empty);
            }

            // a copied mesh whose blueprint still names the first mesh's wrapping would break that mesh's cloth
            foreach (Found item in found)
            {
                item.Shared = blueprints.FirstOrDefault(b => b.ContainsDependency(item.Asset.Guid) && !b.ContainsDependency(meshEntry.Guid));
            }
            return found;
        }

        private static void Add(List<Found> found, EbxAssetEntry wrappingEntry, EbxAssetEntry blueprint, Guid cloth)
        {
            if (wrappingEntry == null || wrappingEntry.Type != "ClothWrappingAsset")
            {
                return;
            }

            ResAssetEntry resEntry = Resource(App.AssetManager.GetEbx(wrappingEntry), "ClothWrappingAssetResource");
            if (resEntry != null && !found.Any(f => f.Res == resEntry))
            {
                found.Add(new Found { Res = resEntry, Asset = wrappingEntry, Blueprint = blueprint, Cloth = cloth });
            }
        }

        // [DAV fix] a copied mesh has no game original, but a game mesh on the same Cloth asset has entries for the same simulation
        private static bool FromGameMesh(Wrapping wrapping, Guid cloth, ClothWrappingData currentData, List<ClothVertices> current, ILogger logger)
        {
            if (currentData == null || current == null)
            {
                return false;
            }

            byte[] currentBytes = currentData.Write();
            List<EbxAssetEntry> blueprints = App.AssetManager.EnumerateEbx().Where(b => b.Type == "ClothObjectBlueprint" && !b.IsAdded).OrderBy(b => b.Name, StringComparer.Ordinal).ToList();

            // a copied Cloth asset is on no game blueprint: then an unchanged copy of a game wrapping still tells which game mesh it was made for
            EbxAssetEntry clothEntry = App.AssetManager.GetEbxEntry(cloth);
            int passes = clothEntry == null || clothEntry.IsAdded ? 2 : 1;

            int best = 0;
            string name = null;
            int top = wrapping.Entry.IsAdded ? 3 : 4;
            for (int pass = 0; pass < passes && best == 0; pass++)
            {
                bool sameCloth = pass == 0;
                foreach (EbxAssetEntry blueprint in blueprints.Where(b => !sameCloth || b.DependentAssets.Contains(cloth)))
                {
                    if (best == top)
                    {
                        break;
                    }
                    try
                    {
                        foreach (object obj in App.AssetManager.GetEbx(blueprint, true).Objects)
                        {
                            EbxAssetEntry mesh = App.AssetManager.GetEbxEntry(External(obj, "Mesh"));
                            EbxAssetEntry asset = App.AssetManager.GetEbxEntry(External(obj, "ClothWrapping"));
                            if (mesh == null || mesh.IsAdded || asset == null || asset.IsAdded || (sameCloth && External(obj, "Cloth") != cloth))
                            {
                                continue;
                            }

                            ResAssetEntry res = Resource(App.AssetManager.GetEbx(asset, true), "ClothWrappingAssetResource");
                            if (res == null || res.IsAdded || (!sameCloth && res != wrapping.Entry && res.OriginalSize != currentBytes.Length))
                            {
                                continue;
                            }

                            // several game meshes can share a Cloth asset: the wrapping itself goes first, then an unchanged copy, then the same counts
                            byte[] bytes = ReadAll(App.AssetManager.GetOriginalAsset(res));
                            ClothWrappingData data = ClothWrappingData.Read(bytes);
                            int score = res == wrapping.Entry ? 4 : bytes != null && currentBytes.SequenceEqual(bytes) ? 3 : SameCounts(data, currentData) ? 2 : 1;
                            if (score <= best || (!sameCloth && score < 3))
                            {
                                continue;
                            }

                            ResAssetEntry meshRes = Resource(App.AssetManager.GetEbx(mesh, true), "MeshSetResource");
                            List<ClothVertices> vertices = meshRes == null || meshRes.IsAdded ? null : ReadVertices(meshRes, true);
                            if (!Fits(data, vertices) || vertices.Count != current.Count)
                            {
                                continue;
                            }

                            best = score;
                            name = mesh.Name;
                            wrapping.Source = data;
                            wrapping.Vertices = vertices;
                        }
                    }
                    catch (Exception)
                    {
                        // the next game mesh is tried
                    }
                }
            }

            if (best >= 3)
            {
                logger.Log("Cloth: {0} didn't fit this mesh's vertices, so its cloth entries are copied from the game mesh {1}.", wrapping.Entry.Name, name);
            }
            else if (best > 0)
            {
                logger.LogWarning("Cloth: {0} didn't fit this mesh's vertices, so its cloth entries are copied from the game mesh {1}, which uses the same Cloth asset. Check the cloth in game.", wrapping.Entry.Name, name);
            }
            return best > 0;
        }

        private static Guid External(object obj, string property)
        {
            return obj.GetType().GetProperty(property)?.GetValue(obj) is PointerRef pointer && pointer.Type == PointerRefType.External ? pointer.External.FileGuid : Guid.Empty;
        }

        private static ResAssetEntry Resource(EbxAsset asset, string property)
        {
            object root = asset.RootObject;
            return root.GetType().GetProperty(property)?.GetValue(root) is ResourceRef resRef ? App.AssetManager.GetResEntry(resRef) : null;
        }

        private static bool SameCounts(ClothWrappingData a, ClothWrappingData b)
        {
            return a != null && b != null && a.Lods.Select(l => l.Count).SequenceEqual(b.Lods.Select(l => l.Count));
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
