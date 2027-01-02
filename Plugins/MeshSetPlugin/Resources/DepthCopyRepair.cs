using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace MeshSetPlugin.Resources
{
    // [DAV fix] Veilguard draws a part's depth and shadow from a copy of it that sits in a depth-only section.
    // The game only ever pairs a shader with the depth layouts it ships for it, and under a pair it never ships
    // the part writes no depth at all: it smears or fades with upscaling and frame generation on, and the body
    // paint over it goes with it. This gives every material the depth copy the game ships for the shaders it is
    // linked to, built from the visible section itself.
    public static class DepthCopyRepair
    {
        // one LOD's geometry, one entry per section of that LOD: the section's streams back to back, and its indices
        public class LodGeometry
        {
            public List<byte[]> Vertices = new List<byte[]>();
            public List<List<uint>> Indices = new List<List<uint>>();
        }

        public class MeshPlan
        {
            public string LeftAlone;
            public List<string> Log = new List<string>();
            public int CopiesPerLod;
            public int SectionsAdded;

            internal int SectionCount;
            internal List<int> Visible = new List<int>();
            internal List<int> Depth = new List<int>();
            internal List<Copy>[] Copies;
            internal IDictionary<int, List<Guid>> Shaders;
        }

        internal class Copy
        {
            public int Visible;
            public int Place = -1;          // the depth section it takes over, -1 when it is a new one
            public int Template;
            public GeometryDeclarationDesc Decl;
            public string Layout;
            public long Hash;
        }

        // what a depth copy carries, in the order the game's own depth layouts list it
        private static readonly VertexElementUsage[] s_depthElements =
        {
            VertexElementUsage.Pos,
            VertexElementUsage.BoneIndices,
            VertexElementUsage.BoneIndices2,
            VertexElementUsage.BoneWeights,
            VertexElementUsage.BoneWeights2,
            VertexElementUsage.TexCoord0
        };

        /// <summary>
        /// True when writing the mesh out untouched gives the stored bytes back exactly. A mesh that fails this is
        /// one the writer does not hold completely, so the repair leaves it alone rather than risk mangling it.
        /// </summary>
        public static bool WritesBackUnchanged(byte[] res, byte[] meta)
        {
            // the writer puts the LOD offsets in the first twelve bytes of the meta, so a shorter one is not ours
            if (res == null || meta == null || meta.Length < 12)
            {
                return false;
            }

            ResAssetEntry entry = new ResAssetEntry { Name = "probe", ResMeta = (byte[])meta.Clone() };
            MeshSet probe = new MeshSet();
            using (NativeReader reader = new NativeReader(new MemoryStream(res)))
            {
                probe.Read(reader, null, entry, null);
            }

            byte[] written = probe.SaveBytes();
            if (written.Length != res.Length)
            {
                return false;
            }

            for (int i = 0; i < written.Length; i++)
            {
                if (written[i] != res[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < meta.Length; i++)
            {
                if (probe.ResourceMeta[i] != meta[i])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Works out what each material's depth copy has to look like, and says why the mesh is left alone when
        /// it can't be done safely. Call it before the mesh is changed; <see cref="RebuildLod"/> then does the work.
        /// </summary>
        /// <param name="shadersByMaterial">every shader each material is drawn with: the mesh's own and every database link.</param>
        /// <param name="restoreEmptied">also fill depth copies that hold nothing, which a creator may have emptied on purpose.</param>
        public static MeshPlan Plan(MeshSet meshSet, IDictionary<int, List<Guid>> shadersByMaterial, bool restoreEmptied)
        {
            MeshPlan plan = new MeshPlan();
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
            {
                plan.LeftAlone = "only Veilguard meshes are built this way";
                return plan;
            }

            if (meshSet.Lods.Count == 0 || meshSet.Lods[0].Sections.Count == 0)
            {
                plan.LeftAlone = "the mesh has no sections";
                return plan;
            }

            MeshSetLod firstLod = meshSet.Lods[0];
            plan.SectionCount = firstLod.Sections.Count;
            // the draw lists hold section indexes as single bytes, and the copies come on top of what is there
            if (plan.SectionCount > 127)
            {
                plan.LeftAlone = $"the mesh has {plan.SectionCount} sections";
                return plan;
            }

            // the draw lists say what a section is for, and every LOD has to use its sections the same way
            int[] kinds = null;
            foreach (MeshSetLod lod in meshSet.Lods)
            {
                if (lod.CategorySubsetIndices.Count < 5)
                {
                    plan.LeftAlone = "the mesh does not have the five draw lists";
                    return plan;
                }

                if (lod.Sections.Count != plan.SectionCount)
                {
                    plan.LeftAlone = "its LODs do not hold the same sections";
                    return plan;
                }

                int[] lodKinds = new int[plan.SectionCount];
                for (int i = 0; i < plan.SectionCount; i++)
                {
                    if (lod.Sections[i].MaterialId != firstLod.Sections[i].MaterialId)
                    {
                        plan.LeftAlone = "its LODs do not hold the same sections";
                        return plan;
                    }

                    bool drawn = InList(lod, 0, i) || InList(lod, 1, i) || InList(lod, 2, i);
                    bool depth = InList(lod, 3, i) || InList(lod, 4, i);
                    if (drawn && depth)
                    {
                        plan.LeftAlone = $"section {i} is drawn and used as a depth copy at once";
                        return plan;
                    }

                    if (!drawn && !depth)
                    {
                        plan.LeftAlone = $"section {i} is in no draw list";
                        return plan;
                    }

                    if (depth && InList(lod, 3, i) != InList(lod, 4, i))
                    {
                        plan.LeftAlone = $"section {i} is in one depth list but not the other";
                        return plan;
                    }

                    lodKinds[i] = drawn ? 0 : 1;
                }

                if (kinds == null)
                {
                    kinds = lodKinds;
                }
                else if (!lodKinds.SequenceEqual(kinds))
                {
                    plan.LeftAlone = "its LODs use their sections differently";
                    return plan;
                }
            }

            for (int i = 0; i < plan.SectionCount; i++)
            {
                (kinds[i] == 0 ? plan.Visible : plan.Depth).Add(i);
            }

            if (plan.Depth.Count == 0)
            {
                plan.LeftAlone = "the mesh has no depth-only section";
                return plan;
            }

            if (plan.Visible.Count == 0)
            {
                plan.LeftAlone = "the mesh has no drawn section";
                return plan;
            }

            // a LOD that holds its data inside the mesh cannot be read back the way the game wrote it
            HashSet<Guid> lodChunks = new HashSet<Guid>();
            foreach (MeshSetLod inlineLod in meshSet.Lods)
            {
                if (inlineLod.ChunkId == Guid.Empty)
                {
                    plan.LeftAlone = "one of its LODs holds its data inside the mesh";
                    return plan;
                }

                // two LODs sharing one chunk would have to write the same data twice
                if (!lodChunks.Add(inlineLod.ChunkId))
                {
                    plan.LeftAlone = "two of its LODs share one chunk";
                    return plan;
                }
            }

            // every depth section has to end up holding a copy: the game ships none that is empty or in no list
            Dictionary<int, int> drawnPerMaterial = new Dictionary<int, int>();
            foreach (int i in plan.Visible)
            {
                int material = firstLod.Sections[i].MaterialId;
                drawnPerMaterial.TryGetValue(material, out int count);
                drawnPerMaterial[material] = count + 1;
            }

            foreach (int i in plan.Depth)
            {
                int material = firstLod.Sections[i].MaterialId;
                drawnPerMaterial.TryGetValue(material, out int left);
                if (left == 0)
                {
                    plan.LeftAlone = $"material {material} has more depth copies than drawn sections";
                    return plan;
                }

                drawnPerMaterial[material] = left - 1;
            }

            foreach (MeshSetLod lod in meshSet.Lods)
            {
                foreach (int i in plan.Visible)
                {
                    if (lod.Sections[i].VertexCount > 0 && lod.Sections[i].BoneList.Count == 0)
                    {
                        plan.LeftAlone = $"section {i} has vertices and no bones";
                        return plan;
                    }
                }
            }

            // an emptied one that went through a mod has a single triangle (EmptyPartFill)
            if (!restoreEmptied && !meshSet.Lods.Any(lod => plan.Depth.Any(i => lod.Sections[i].PrimitiveCount > 1)))
            {
                plan.LeftAlone = "its depth copies hold nothing, which may be on purpose";
                return plan;
            }

            // a material whose shaders all want texture coordinates in depth gets them, the rest go without
            Dictionary<int, bool> wantTexCoords = new Dictionary<int, bool>();
            foreach (int i in plan.Visible)
            {
                int material = firstLod.Sections[i].MaterialId;
                if (wantTexCoords.ContainsKey(material))
                {
                    continue;
                }

                if (!shadersByMaterial.TryGetValue(material, out List<Guid> shaders) || shaders.Count == 0)
                {
                    plan.LeftAlone = $"material {material} has no shader the repair could read";
                    return plan;
                }

                foreach (Guid shader in shaders)
                {
                    if (!ShippedDepthLayouts.Knows(shader))
                    {
                        plan.LeftAlone = $"material {material} is linked to a shader the game never draws with a depth copy ({shader})";
                        return plan;
                    }
                }

                bool texCoords = shaders.Any(ShippedDepthLayouts.NeedsTexCoords);
                wantTexCoords.Add(material, texCoords);
                plan.Log.Add($"material {material}: depth copy {(texCoords ? "with" : "without")} texture coordinates ({string.Join(", ", shaders.Select(s => ShippedDepthLayouts.NameOf(s)))})");
            }

            plan.Copies = new List<Copy>[meshSet.Lods.Count];
            for (int lodIndex = 0; lodIndex < meshSet.Lods.Count; lodIndex++)
            {
                MeshSetLod lod = meshSet.Lods[lodIndex];
                List<Copy> copies = new List<Copy>();
                List<int> taken = new List<int>();

                foreach (int i in plan.Visible)
                {
                    MeshSetSection visible = lod.Sections[i];
                    Copy copy = new Copy { Visible = i };

                    if (!BuildDepthDecl(visible.GeometryDeclDesc[0], wantTexCoords[visible.MaterialId], out copy.Decl, out string problem))
                    {
                        plan.LeftAlone = $"LOD {lodIndex} section {i}: {problem}";
                        return plan;
                    }

                    copy.Layout = LayoutSignature(copy.Decl);
                    foreach (Guid shader in shadersByMaterial[visible.MaterialId])
                    {
                        if (!ShippedDepthLayouts.Ships(shader, copy.Layout))
                        {
                            plan.LeftAlone = $"the game never draws {ShippedDepthLayouts.NameOf(shader)} with a depth copy of {copy.Layout}";
                            return plan;
                        }
                    }

                    // the copy takes over the depth section of its material, the first one still free
                    foreach (int d in plan.Depth)
                    {
                        if (!taken.Contains(d) && lod.Sections[d].MaterialId == visible.MaterialId)
                        {
                            copy.Place = d;
                            taken.Add(d);
                            break;
                        }
                    }

                    // the undecoded fields and the hash come from a depth section the mesh already has, one with
                    // the same layout where there is one: in the game a hash goes with one layout inside a mesh
                    int sameLayout = -1;
                    foreach (int d in plan.Depth)
                    {
                        if (LayoutSignature(lod.Sections[d].GeometryDeclDesc[0]) == copy.Layout)
                        {
                            sameLayout = d;
                            break;
                        }
                    }

                    copy.Template = sameLayout >= 0 ? sameLayout : copy.Place >= 0 ? copy.Place : plan.Depth[0];
                    copy.Hash = lod.Sections[copy.Template].DepthLayoutHash;
                    copies.Add(copy);
                }

                plan.Copies[lodIndex] = copies;
            }

            plan.Shaders = shadersByMaterial;
            plan.CopiesPerLod = plan.Copies[0].Count;
            plan.SectionsAdded = plan.Copies[0].Count(c => c.Place < 0);
            return plan;
        }

        /// <summary>
        /// Rebuilds one LOD to the plan: every drawn section keeps its place and its geometry, each gets a depth
        /// copy of itself, and copies that have no depth section to take over are added at the end.
        /// </summary>
        public static void RebuildLod(MeshPlan plan, MeshSet meshSet, int lodIndex, LodGeometry geometry)
        {
            if (plan.LeftAlone != null)
            {
                throw new InvalidOperationException("the mesh is left alone: " + plan.LeftAlone);
            }

            MeshSetLod lod = meshSet.Lods[lodIndex];
            List<Copy> copies = plan.Copies[lodIndex];
            if (lod.Sections.Count != plan.SectionCount || geometry.Vertices.Count != plan.SectionCount || geometry.Indices.Count != plan.SectionCount)
            {
                throw new InvalidOperationException($"LOD {lodIndex} does not hold the sections the plan was made for");
            }

            MeshSetSection[] built = new MeshSetSection[copies.Count];
            byte[][] builtVertices = new byte[copies.Count][];
            for (int c = 0; c < copies.Count; c++)
            {
                Copy copy = copies[c];
                MeshSetSection visible = lod.Sections[copy.Visible];
                MeshSetSection section = lod.Sections[copy.Template].Clone();

                section.SetGeometryDecl(copy.Decl);
                section.MaterialId = visible.MaterialId;
                section.SetBones(visible.BoneList);
                section.RawBonesPerVertex = (byte)(visible.RawBonesPerVertex & 0x0F);
                // the ratio scales the UVs, so a copy without them carries the 1.0 the game's own copies carry
                bool hasTexCoords = FindElement(copy.Decl, VertexElementUsage.TexCoord0) >= 0;
                section.TexCoordRatios.Clear();
                section.TexCoordRatios.AddRange(hasTexCoords
                    ? visible.TexCoordRatios
                    : Enumerable.Repeat(1.0f, visible.TexCoordRatios.Count));
                // the part's area, which the game keeps per section, follows the section the copy is of
                Buffer.BlockCopy(visible.UnknownBytesSection, 8, section.UnknownBytesSection, 8, 4);
                section.DepthLayoutHash = copy.Hash;
                section.VertexCount = visible.VertexCount;
                section.PrimitiveCount = visible.PrimitiveCount;

                builtVertices[c] = Gather(geometry.Vertices[copy.Visible], visible.GeometryDeclDesc[0], (int)visible.VertexCount, copy.Decl);
                section.BoundingBox = FitBox(visible.BoundingBox, builtVertices[c], copy.Decl, (int)visible.VertexCount);
                built[c] = section;
            }

            List<MeshSetSection> sections = new List<MeshSetSection>();
            List<byte[]> vertices = new List<byte[]>();
            List<List<uint>> indices = new List<List<uint>>();
            int[] copyIndex = new int[copies.Count];

            for (int i = 0; i < plan.SectionCount; i++)
            {
                int c = copies.FindIndex(x => x.Place == i);
                if (plan.Depth.Contains(i) && c >= 0)
                {
                    copyIndex[c] = sections.Count;
                    sections.Add(built[c]);
                    vertices.Add(builtVertices[c]);
                    indices.Add(new List<uint>(geometry.Indices[copies[c].Visible]));
                }
                else if (plan.Depth.Contains(i))
                {
                    // Plan only lets a mesh through when every depth section is claimed, so this is a guard:
                    // an emptied section is also out of both depth lists, and Plan refuses such a mesh next time
                    // nothing to hold any more, emptied the way the importer empties a section
                    MeshSetSection empty = lod.Sections[i].Clone();
                    empty.VertexCount = 0;
                    empty.PrimitiveCount = 0;
                    empty.VertexOffset = 0;
                    empty.StartIndex = 0;
                    empty.SetPaddedStartIndex(0);
                    sections.Add(empty);
                    vertices.Add(new byte[0]);
                    indices.Add(new List<uint>());
                }
                else
                {
                    sections.Add(lod.Sections[i]);
                    vertices.Add(geometry.Vertices[i]);
                    indices.Add(geometry.Indices[i]);
                }
            }

            for (int c = 0; c < copies.Count; c++)
            {
                if (copies[c].Place >= 0)
                {
                    continue;
                }

                copyIndex[c] = sections.Count;
                sections.Add(built[c]);
                vertices.Add(builtVertices[c]);
                indices.Add(new List<uint>(geometry.Indices[copies[c].Visible]));
            }

            // the depth lists hold the copies in the order their sections are drawn in, as the game orders them
            List<byte> depthList = new List<byte>();
            for (int category = 0; category < 3; category++)
            {
                foreach (byte drawn in lod.CategorySubsetIndices[category])
                {
                    int c = copies.FindIndex(x => x.Visible == drawn);
                    if (c >= 0 && !depthList.Contains((byte)copyIndex[c]))
                    {
                        depthList.Add((byte)copyIndex[c]);
                    }
                }
            }

            lod.Sections.Clear();
            lod.Sections.AddRange(sections);
            lod.CategorySubsetIndices[3] = new List<byte>(depthList);
            lod.CategorySubsetIndices[4] = new List<byte>(depthList);
            geometry.Vertices = vertices;
            geometry.Indices = indices;
        }

        /// <summary>
        /// True when every drawn part of this LOD already has its geometry in a depth copy the game ships for the
        /// shaders that part is linked to, several parts in one copy included. Such a mesh is left exactly as it is.
        /// </summary>
        public static bool AlreadyFits(MeshPlan plan, MeshSet meshSet, int lodIndex, LodGeometry geometry)
        {
            if (plan.LeftAlone != null || plan.Shaders == null || lodIndex < 0 || lodIndex >= meshSet.Lods.Count)
            {
                return false;
            }

            MeshSetLod lod = meshSet.Lods[lodIndex];
            if (lod.Sections.Count != plan.SectionCount || geometry.Vertices.Count != plan.SectionCount)
            {
                return false;
            }

            // the copies that draw at all, and that the game ships for the shaders of their own material: what
            // a copy holds is drawn with its own material's shader, whichever part the geometry came from
            Dictionary<int, Dictionary<long, List<int>>> held = new Dictionary<int, Dictionary<long, List<int>>>();
            Dictionary<int, float[]> positionsOf = new Dictionary<int, float[]>();
            foreach (int d in plan.Depth)
            {
                MeshSetSection copy = lod.Sections[d];
                float[] positions = copy.PrimitiveCount == 0
                    ? null
                    : PositionFloats(geometry.Vertices[d], copy.GeometryDeclDesc[0], (int)copy.VertexCount);
                string layout = LayoutSignature(copy.GeometryDeclDesc[0]);
                if (positions == null || !plan.Shaders.TryGetValue(copy.MaterialId, out List<Guid> shaders)
                    || shaders.Count == 0 || !shaders.All(shader => ShippedDepthLayouts.Ships(shader, layout)))
                {
                    continue;
                }

                positionsOf.Add(d, positions);
                held.Add(d, Index(positions));
            }

            foreach (int i in plan.Visible)
            {
                MeshSetSection visible = lod.Sections[i];
                if (visible.VertexCount == 0)
                {
                    continue;
                }

                float[] positions = PositionFloats(geometry.Vertices[i], visible.GeometryDeclDesc[0], (int)visible.VertexCount);
                if (positions == null)
                {
                    return false;
                }

                bool found = false;
                foreach (KeyValuePair<int, Dictionary<long, List<int>>> copy in held)
                {
                    if (Holds(copy.Value, positionsOf[copy.Key], positions))
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    return false;
                }
            }

            return true;
        }

        // metres a vertex may be out and still count as the same one: the rounding an older import left behind
        private const float SamePlace = 0.001f;

        // the cell a position falls in, so looking a vertex up does not walk the whole copy
        private const float Cell = 0.02f;

        private static Dictionary<long, List<int>> Index(float[] positions)
        {
            Dictionary<long, List<int>> index = new Dictionary<long, List<int>>();
            for (int v = 0; v * 3 + 2 < positions.Length; v++)
            {
                long key;
                if (!CellKey(positions, v * 3, 0, 0, 0, out key))
                {
                    continue;
                }

                if (!index.TryGetValue(key, out List<int> here))
                {
                    index.Add(key, here = new List<int>());
                }

                here.Add(v * 3);
            }

            return index;
        }

        private static bool CellKey(float[] positions, int at, int dx, int dy, int dz, out long key)
        {
            key = 0;
            for (int axis = 0; axis < 3; axis++)
            {
                float value = positions[at + axis];
                if (float.IsNaN(value) || float.IsInfinity(value) || Math.Abs(value) > 10000.0f)
                {
                    return false;
                }
            }

            long x = (long)Math.Floor(positions[at] / Cell) + dx;
            long y = (long)Math.Floor(positions[at + 1] / Cell) + dy;
            long z = (long)Math.Floor(positions[at + 2] / Cell) + dz;
            key = ((x & 0xFFFFF) << 40) | ((y & 0xFFFFF) << 20) | (z & 0xFFFFF);
            return true;
        }

        // true when every vertex of the part is somewhere in the copy: the game's shared copies hold the parts
        // whole but not always in one run, not always in the part's own order, and often welded, so a copy with
        // fewer vertices than the part can still hold every one of its places
        private static bool Holds(Dictionary<long, List<int>> index, float[] copy, float[] part)
        {
            if (part.Length == 0 || copy.Length == 0)
            {
                return false;
            }

            for (int at = 0; at + 2 < part.Length; at += 3)
            {
                bool found = false;
                for (int dx = -1; dx <= 1 && !found; dx++)
                {
                    for (int dy = -1; dy <= 1 && !found; dy++)
                    {
                        for (int dz = -1; dz <= 1 && !found; dz++)
                        {
                            if (!CellKey(part, at, dx, dy, dz, out long key) || !index.TryGetValue(key, out List<int> here))
                            {
                                continue;
                            }

                            foreach (int other in here)
                            {
                                if (Same(copy, other, part, at))
                                {
                                    found = true;
                                    break;
                                }
                            }
                        }
                    }
                }

                if (!found)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool Same(float[] copy, int at, float[] part, int to)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                float a = copy[at + axis];
                float b = part[to + axis];
                if (float.IsNaN(a) || float.IsNaN(b) || float.IsInfinity(a) || float.IsInfinity(b)
                    || Math.Abs(a - b) > SamePlace + 0.002f * Math.Abs(b))
                {
                    return false;
                }
            }

            return true;
        }

        // the section's positions as numbers, three to a vertex
        internal static float[] PositionFloats(byte[] block, GeometryDeclarationDesc decl, int vertexCount)
        {
            int index = FindElement(decl, VertexElementUsage.Pos);
            if (index < 0 || vertexCount == 0)
            {
                return null;
            }

            GeometryDeclarationDesc.Element element = decl.Elements[index];
            bool half = element.Format == VertexElementFormat.Half3 || element.Format == VertexElementFormat.Half4;
            if (!half && element.Format != VertexElementFormat.Float3 && element.Format != VertexElementFormat.Float4)
            {
                return null;
            }

            long start = 0;
            for (int i = 0; i < element.StreamIndex; i++)
            {
                start += (long)decl.Streams[i].VertexStride * vertexCount;
            }

            int stride = decl.Streams[element.StreamIndex].VertexStride;
            int size = half ? 6 : 12;
            if (start + (long)(vertexCount - 1) * stride + element.Offset + size > block.Length)
            {
                return null;
            }

            float[] positions = new float[vertexCount * 3];
            for (int v = 0; v < vertexCount; v++)
            {
                long at = start + (long)v * stride + element.Offset;
                for (int axis = 0; axis < 3; axis++)
                {
                    positions[v * 3 + axis] = half
                        ? HalfToFloat(BitConverter.ToUInt16(block, (int)(at + axis * 2)))
                        : BitConverter.ToSingle(block, (int)(at + axis * 4));
                }
            }

            return positions;
        }

        private static float HalfToFloat(ushort value)
        {
            int exponent = (value >> 10) & 0x1F;
            int mantissa = value & 0x3FF;
            float result;
            if (exponent == 0)
            {
                result = mantissa * (float)Math.Pow(2, -24);
            }
            else if (exponent == 0x1F)
            {
                result = mantissa == 0 ? float.PositiveInfinity : float.NaN;
            }
            else
            {
                result = (1.0f + mantissa / 1024.0f) * (float)Math.Pow(2, exponent - 15);
            }

            return (value & 0x8000) != 0 ? -result : result;
        }

        /// <summary>Reads a LOD's chunk back into each section's vertices and indexes, for a mesh that is already built.</summary>
        public static LodGeometry ReadLod(MeshSetLod lod, byte[] chunk, bool largeIndexBuffer)
        {
            LodGeometry geometry = new LodGeometry();
            int indexSize = largeIndexBuffer ? 4 : 2;
            for (int i = 0; i < lod.Sections.Count; i++)
            {
                MeshSetSection section = lod.Sections[i];
                GeometryDeclarationDesc decl = section.GeometryDeclDesc[0];
                int stride = 0;
                for (int stream = 0; stream < decl.StreamCount; stream++)
                {
                    stride += decl.Streams[stream].VertexStride;
                }

                int count = (int)section.PrimitiveCount * 3;
                long vertexAt = section.VertexOffset;
                long vertexLength = (long)section.VertexCount * stride;
                long indexAt = lod.VertexBufferSize + (long)section.StartIndex * indexSize;
                if (vertexAt + vertexLength > chunk.Length || indexAt + (long)count * indexSize > chunk.Length)
                {
                    throw new InvalidDataException($"section {i} reaches past the data of its LOD");
                }

                byte[] vertices = new byte[vertexLength];
                Buffer.BlockCopy(chunk, (int)vertexAt, vertices, 0, (int)vertexLength);

                List<uint> indices = new List<uint>(count);
                for (int k = 0; k < count; k++)
                {
                    indices.Add(indexSize == 2
                        ? BitConverter.ToUInt16(chunk, (int)(indexAt + k * 2))
                        : BitConverter.ToUInt32(chunk, (int)(indexAt + k * 4)));
                }

                geometry.Vertices.Add(vertices);
                geometry.Indices.Add(indices);
            }

            return geometry;
        }

        /// <summary>Writes a LOD's chunk and gives every section its place in it. The caller sets the index format.</summary>
        public static byte[] WriteLod(MeshSetLod lod, LodGeometry geometry, bool largeIndexBuffer)
        {
            using (NativeWriter writer = new NativeWriter(new MemoryStream()))
            {
                for (int i = 0; i < lod.Sections.Count; i++)
                {
                    lod.Sections[i].VertexOffset = lod.Sections[i].VertexCount == 0 ? 0 : (uint)writer.Position;
                    writer.Write(geometry.Vertices[i]);
                }

                writer.WritePadding(0x10);
                lod.VertexBufferSize = (uint)writer.Position;

                uint startIndex = 0;
                for (int i = 0; i < lod.Sections.Count; i++)
                {
                    bool empty = lod.Sections[i].PrimitiveCount == 0;
                    lod.Sections[i].StartIndex = empty ? 0 : startIndex;
                    lod.Sections[i].SetPaddedStartIndex(empty ? 0 : startIndex);

                    foreach (uint index in geometry.Indices[i])
                    {
                        if (largeIndexBuffer)
                        {
                            writer.Write(index);
                        }
                        else
                        {
                            writer.Write((ushort)index);
                        }
                    }

                    startIndex += (uint)geometry.Indices[i].Count;

                    // Veilguard wants each section's 16-bit range to start on four bytes
                    if (!largeIndexBuffer && (startIndex & 1) != 0 && i < lod.Sections.Count - 1)
                    {
                        writer.Write((ushort)0);
                        startIndex++;
                    }
                }

                writer.WritePadding(0x10);
                lod.IndexBufferSize = (uint)(writer.Position - lod.VertexBufferSize);
                return writer.ToByteArray();
            }
        }

        // the writer keys a section's name by this number, which the reader counts through all the LODs
        public static void RenumberSections(MeshSet meshSet)
        {
            int index = 0;
            foreach (MeshSetLod lod in meshSet.Lods)
            {
                foreach (MeshSetSection section in lod.Sections)
                {
                    section.SectionIndex = index++;
                }
            }
        }

        private static bool InList(MeshSetLod lod, int category, int section)
        {
            return lod.CategorySubsetIndices[category].Contains((byte)section);
        }

        internal static int FindElement(GeometryDeclarationDesc decl, VertexElementUsage usage)
        {
            for (int i = 0; i < decl.ElementCount; i++)
            {
                if (decl.Elements[i].Usage == usage)
                {
                    return i;
                }
            }

            return -1;
        }

        private static string LayoutSignature(GeometryDeclarationDesc decl)
        {
            StringBuilder signature = new StringBuilder();
            for (int i = 0; i < decl.ElementCount; i++)
            {
                if (i > 0)
                {
                    signature.Append(' ');
                }
                signature.Append(decl.Elements[i].Usage).Append('/').Append(decl.Elements[i].Format);
            }

            return signature.ToString();
        }

        // a depth copy's layout: what the drawn section has, each element alone at the start of its own stream
        private static bool BuildDepthDecl(GeometryDeclarationDesc visible, bool withTexCoords, out GeometryDeclarationDesc decl, out string problem)
        {
            decl = new GeometryDeclarationDesc
            {
                Elements = new GeometryDeclarationDesc.Element[GeometryDeclarationDesc.MaxElements],
                Streams = new GeometryDeclarationDesc.Stream[GeometryDeclarationDesc.MaxStreams]
            };
            problem = null;

            for (int i = 0; i < decl.Elements.Length; i++)
            {
                decl.Elements[i].Offset = 0xFF;
            }

            int slot = 0;
            foreach (VertexElementUsage usage in s_depthElements)
            {
                if (usage == VertexElementUsage.TexCoord0 && !withTexCoords)
                {
                    continue;
                }

                int source = FindElement(visible, usage);
                if (source < 0)
                {
                    if (usage == VertexElementUsage.Pos || usage == VertexElementUsage.BoneIndices
                        || (usage == VertexElementUsage.TexCoord0 && withTexCoords))
                    {
                        problem = $"the drawn section has no {usage}";
                        return false;
                    }

                    continue;
                }

                if (slot >= decl.Streams.Length)
                {
                    problem = "a depth copy of it would need too many streams";
                    return false;
                }

                GeometryDeclarationDesc.Element element = visible.Elements[source];
                element.Offset = 0;
                element.StreamIndex = (byte)slot;
                decl.Elements[slot] = element;
                decl.Streams[slot].VertexStride = (byte)element.Size;
                decl.Streams[slot].Classification = visible.Streams[visible.Elements[source].StreamIndex].Classification;
                slot++;
            }

            decl.ElementCount = (byte)slot;
            decl.StreamCount = (byte)slot;
            return true;
        }

        // the copy's vertices, element by element, out of the drawn section's own
        private static byte[] Gather(byte[] source, GeometryDeclarationDesc from, int vertexCount, GeometryDeclarationDesc to)
        {
            long[] streamStart = new long[from.StreamCount];
            long offset = 0;
            for (int i = 0; i < from.StreamCount; i++)
            {
                streamStart[i] = offset;
                offset += (long)from.Streams[i].VertexStride * vertexCount;
            }

            if (source.Length < offset)
            {
                throw new InvalidOperationException("the drawn section holds fewer vertices than it says");
            }

            int stride = 0;
            for (int i = 0; i < to.StreamCount; i++)
            {
                stride += to.Streams[i].VertexStride;
            }

            byte[] result = new byte[(long)vertexCount * stride];
            int write = 0;
            for (int e = 0; e < to.ElementCount; e++)
            {
                GeometryDeclarationDesc.Element target = to.Elements[e];
                int index = FindElement(from, target.Usage);
                if (index < 0 || from.Elements[index].Format != target.Format)
                {
                    throw new InvalidOperationException($"the drawn section has no {target.Usage} in the same format");
                }

                GeometryDeclarationDesc.Element element = from.Elements[index];
                int sourceStride = from.Streams[element.StreamIndex].VertexStride;
                long read = streamStart[element.StreamIndex] + element.Offset;
                int size = target.Size;
                for (int v = 0; v < vertexCount; v++)
                {
                    Buffer.BlockCopy(source, (int)(read + (long)v * sourceStride), result, write, size);
                    write += size;
                }
            }

            return result;
        }

        // the box around the copy's own vertices, as the importer writes it; a packed position keeps the drawn
        // section's box instead
        private static AxisAlignedBox FitBox(AxisAlignedBox fallback, byte[] block, GeometryDeclarationDesc decl, int vertexCount)
        {
            int element = FindElement(decl, VertexElementUsage.Pos);
            if (vertexCount == 0 || element < 0 || decl.Elements[element].Format != VertexElementFormat.Float3 || decl.Elements[element].Offset != 0)
            {
                return fallback;
            }

            long start = 0;
            for (int i = 0; i < decl.Elements[element].StreamIndex; i++)
            {
                start += (long)decl.Streams[i].VertexStride * vertexCount;
            }

            int stride = decl.Streams[decl.Elements[element].StreamIndex].VertexStride;
            float[] min = { float.MaxValue, float.MaxValue, float.MaxValue };
            float[] max = { float.MinValue, float.MinValue, float.MinValue };
            for (int v = 0; v < vertexCount; v++)
            {
                for (int axis = 0; axis < 3; axis++)
                {
                    float value = BitConverter.ToSingle(block, (int)(start + (long)v * stride + axis * 4));
                    if (float.IsNaN(value) || float.IsInfinity(value))
                    {
                        return fallback;
                    }

                    min[axis] = Math.Min(min[axis], value);
                    max[axis] = Math.Max(max[axis], value);
                }
            }

            AxisAlignedBox box = fallback;
            box.min.x = min[0];
            box.min.y = min[1];
            box.min.z = min[2];
            box.max.x = max[0];
            box.max.y = max[1];
            box.max.z = max[2];
            return box;
        }
    }
}
