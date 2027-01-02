using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace MeshSetPlugin.Resources
{
    // [DAV fix] with ray tracing on, a mesh part without triangles crashes Veilguard: the game asks for 8 GB for it.
    // None of its own meshes has one, so each gets a tiny triangle, a copy of one the mesh shows anyway
    public static class EmptyPartFill
    {
        public class Result
        {
            public byte[] Res;          // null when nothing had to change
            public byte[] Meta;
            public Dictionary<Guid, byte[]> Chunks = new Dictionary<Guid, byte[]>();
            public List<Guid> LodChunks = new List<Guid>();    // all that the mesh uses
            public bool HasCloth;
            public int Filled;
            public int Renumbered;
            public string Problem;      // why a part stays empty

            // by LOD, when its vertices moved: how many it had, and for each one it has now, which of them it is a copy of
            public Dictionary<int, (int Before, int[] From)> Moved = new Dictionary<int, (int, int[])>();
        }

        // thinner than this in metres, and a triangle may count as none
        private const double Thinnest = 0.0001;

        /// <param name="chunkOf">the whole data of one of the mesh's chunks, or null.</param>
        public static Result Run(byte[] res, byte[] meta, Func<Guid, byte[]> chunkOf)
        {
            Result result = new Result();
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
                return result;

            MeshSet meshSet = new MeshSet();
            using (NativeReader reader = new NativeReader(new MemoryStream(res)))
                meshSet.Read(reader, null, new ResAssetEntry { Name = "mesh", ResMeta = (byte[])meta.Clone() }, null);

            result.LodChunks = meshSet.Lods.Select(l => l.ChunkId).Where(c => c != Guid.Empty).Distinct().ToList();
            result.HasCloth = meshSet.Lods.Any(l => l.Sections.Any(s => DepthCopyRepair.FindElement(s.GeometryDeclDesc[0], VertexElementUsage.RegionIds) >= 0));
            bool hasEmpty = meshSet.Lods.Any(l => l.Sections.Any(IsEmpty));
            if (!hasEmpty && !meshSet.Lods.Any(l => l.Sections.Any(s => HasWrongStart(s) || HasOddStart(l, s))))
                return result;

            try
            {
                Correct(res, meta, meshSet, chunkOf, result);
                return result;
            }
            catch (Exception e)
            {
                return new Result { LodChunks = result.LodChunks, Problem = hasEmpty ? e.Message : null };
            }
        }

        private static void Correct(byte[] res, byte[] meta, MeshSet meshSet, Func<Guid, byte[]> chunkOf, Result result)
        {
            if (!DepthCopyRepair.WritesBackUnchanged(res, meta))
                throw new InvalidDataException("it has data Frosty doesn't know");

            for (int i = 0; i < meshSet.Lods.Count; i++)
            {
                MeshSetLod lod = meshSet.Lods[i];
                bool isEmpty = lod.Sections.Any(IsEmpty);
                int wrong = lod.Sections.Count(s => HasWrongStart(s) || HasOddStart(lod, s));
                if (isEmpty || lod.Sections.Any(s => HasOddStart(lod, s)))
                {
                    string problem = LayOut(meshSet.Lods, i, chunkOf, result);
                    if (problem == null)
                    {
                        result.Renumbered += wrong;
                        continue;
                    }
                    if (isEmpty)
                        result.Problem = problem;
                }

                // older Editors left the second start number of an imported part as it was
                foreach (MeshSetSection section in lod.Sections.Where(s => HasWrongStart(s) && !HasOddStart(lod, s)))
                {
                    section.SetPaddedStartIndex(section.StartIndex);
                    result.Renumbered++;
                }
            }

            if (result.Filled == 0 && result.Renumbered == 0)
                return;

            byte[] newRes = meshSet.SaveBytes();
            byte[] newMeta = (byte[])meshSet.ResourceMeta.Clone();
            if (!DepthCopyRepair.WritesBackUnchanged(newRes, newMeta))
                throw new InvalidDataException("the filled mesh didn't come back the same when it was read again");

            result.Res = newRes;
            result.Meta = newMeta;
        }

        /// <summary>The mesh's cloth wrapping with an entry for each vertex it has now, or null when it doesn't fit the mesh.</summary>
        public static byte[] FollowMoved(byte[] wrapping, Result result)
        {
            ClothWrappingData data = ClothWrappingData.Read(wrapping);
            if (data == null || result.Moved.Any(m => m.Key >= data.Lods.Count || data.Lods[m.Key].Count != m.Value.Before))
                return null;

            foreach (KeyValuePair<int, (int Before, int[] From)> moved in result.Moved)
            {
                ClothWrappingData.Lod lod = data.Lods[moved.Key];
                lod.Weights = Pick(lod.Weights, lod.WeightSize, moved.Value.From);
                lod.Indices = Pick(lod.Indices, lod.IndexSize, moved.Value.From);
                lod.Count = moved.Value.From.Length;
            }
            return data.Write();
        }

        private static byte[] Pick(byte[] values, int size, int[] from)
        {
            byte[] picked = new byte[from.Length * size];
            for (int i = 0; i < from.Length; i++)
                Buffer.BlockCopy(values, from[i] * size, picked, i * size, size);
            return picked;
        }

        private static bool IsEmpty(MeshSetSection section) => section.PrimitiveCount == 0;

        private static bool HasWrongStart(MeshSetSection section) => !IsEmpty(section) && section.PaddedStartIndex != section.StartIndex;

        // the game starts every part's 16-bit indices on four bytes, some older Editors didn't
        private static bool HasOddStart(MeshSetLod lod, MeshSetSection section) => !IsEmpty(section) && lod.IndexUnitSize == 16 && (section.StartIndex & 1) != 0;

        // writes the LOD anew with every part filled. Otherwise it says why not, and the LOD is as it was
        private static string LayOut(List<MeshSetLod> lods, int lodIndex, Func<Guid, byte[]> chunkOf, Result result)
        {
            MeshSetLod lod = lods[lodIndex];
            if (lod.ChunkId == Guid.Empty)
                return $"LOD {lodIndex} holds its data inside the mesh";
            if (lods.Count(l => l.ChunkId == lod.ChunkId) != 1)
                return "two LODs share their data";
            byte[] data = chunkOf(lod.ChunkId);
            if (data == null)
                return $"the data of LOD {lodIndex} is missing";

            bool large = lod.IndexUnitSize == 32;
            DepthCopyRepair.LodGeometry geometry = DepthCopyRepair.ReadLod(lod, data, large);
            List<int> empty = Enumerable.Range(0, lod.Sections.Count).Where(i => IsEmpty(lod.Sections[i])).ToList();
            List<int> filled = Enumerable.Range(0, lod.Sections.Count).Except(empty).ToList();

            // every part finds its triangle before anything changes
            Dictionary<(int Part, bool FewBones), uint[]> triangles = new Dictionary<(int, bool), uint[]>();
            Dictionary<int, (int Part, bool FewBones)> donors = new Dictionary<int, (int, bool)>();
            foreach (int i in empty)
            {
                bool fewBones = DepthCopyRepair.FindElement(lod.Sections[i].GeometryDeclDesc[0], VertexElementUsage.BoneWeights2) < 0;
                foreach (int j in filled.Where(j => CanCopy(lod.Sections[j], lod.Sections[i]))
                    .OrderBy(j => Missing(lod.Sections[j], lod.Sections[i])).ThenBy(j => Missing(lod.Sections[i], lod.Sections[j])).ThenByDescending(j => lod.Sections[j].PrimitiveCount))
                {
                    if (!triangles.TryGetValue((j, fewBones), out uint[] triangle))
                        triangles.Add((j, fewBones), triangle = SmallestTriangle(lod.Sections[j], geometry.Vertices[j], geometry.Indices[j], fewBones));
                    if (triangle != null)
                    {
                        donors.Add(i, (j, fewBones));
                        break;
                    }
                }
                if (!donors.ContainsKey(i))
                    return $"LOD {lodIndex} has no part that a triangle can be copied from";
            }

            // where each part's vertices were, counted through the LOD in the order of its data
            int[] first = new int[lod.Sections.Count];
            int before = 0;
            foreach (int i in Enumerable.Range(0, lod.Sections.Count).Where(i => lod.Sections[i].VertexCount != 0).OrderBy(i => lod.Sections[i].VertexOffset))
            {
                first[i] = before;
                before += (int)lod.Sections[i].VertexCount;
            }
            int[] from = Enumerable.Range(0, lod.Sections.Count).SelectMany(i => donors.ContainsKey(i)
                ? triangles[donors[i]].Select(v => first[donors[i].Part] + (int)v)
                : Enumerable.Range(first[i], (int)lod.Sections[i].VertexCount)).ToArray();

            foreach (int i in empty)
            {
                int j = donors[i].Part;
                MeshSetSection section = lod.Sections[i], donor = lod.Sections[j];
                geometry.Vertices[i] = CopyVertices(geometry.Vertices[j], donor.GeometryDeclDesc[0], (int)donor.VertexCount, triangles[donors[i]], section.GeometryDeclDesc[0]);
                geometry.Indices[i] = new List<uint> { 0, 1, 2 };
                section.VertexCount = 3;
                section.PrimitiveCount = 1;
                section.BoundingBox = donor.BoundingBox;
                section.SetBones(donor.BoneList.ToArray());
                section.BonesPerVertex = donors[i].FewBones ? Math.Min(donor.BonesPerVertex, (byte)4) : donor.BonesPerVertex;
                if (lod.PartIndices.Count == lod.Sections.Count)
                    lod.PartIndices[i] = lod.PartIndices[j].ToList();
                result.Filled++;
            }
            result.Chunks[lod.ChunkId] = DepthCopyRepair.WriteLod(lod, geometry, large);
            if (from.Length != before || from.Where((v, i) => v != i).Any())
                result.Moved[lodIndex] = (before, from);
            return null;
        }

        // how many of a part's vertex values the other one doesn't have
        private static int Missing(MeshSetSection from, MeshSetSection to)
        {
            GeometryDeclarationDesc a = from.GeometryDeclDesc[0], b = to.GeometryDeclDesc[0];
            return b.Elements.Take(b.ElementCount).Count(e => !a.Elements.Take(a.ElementCount).Any(o => o.Usage == e.Usage && o.Format == e.Format));
        }

        // colors and the like may be missing, but without its place and bones a vertex ends up anywhere. The second four bones are often 0
        private static bool CanCopy(MeshSetSection from, MeshSetSection to)
        {
            if (from.PrimitiveType != PrimitiveType.PrimitiveType_TriangleList || to.PrimitiveType != PrimitiveType.PrimitiveType_TriangleList)
                return false;
            GeometryDeclarationDesc a = from.GeometryDeclDesc[0], b = to.GeometryDeclDesc[0];
            return new[] { VertexElementUsage.Pos, VertexElementUsage.BoneIndices, VertexElementUsage.BoneWeights, VertexElementUsage.BoneIndices2, VertexElementUsage.BoneWeights2 }.All(usage =>
            {
                int i = DepthCopyRepair.FindElement(a, usage), j = DepthCopyRepair.FindElement(b, usage);
                if (i < 0 || j < 0)
                    return i == j || usage == VertexElementUsage.BoneIndices2 || usage == VertexElementUsage.BoneWeights2;
                return a.Elements[i].Format == b.Elements[j].Format;
            });
        }

        // by its longest edge. With fewBones only one that the second four bones don't move
        private static uint[] SmallestTriangle(MeshSetSection section, byte[] vertices, List<uint> indices, bool fewBones)
        {
            GeometryDeclarationDesc decl = section.GeometryDeclDesc[0];
            float[] positions = DepthCopyRepair.PositionFloats(vertices, decl, (int)section.VertexCount);
            if (positions == null)
                return null;

            int weights = fewBones ? DepthCopyRepair.FindElement(decl, VertexElementUsage.BoneWeights2) : -1;
            Func<uint, bool> hasMoreBones = vertex =>
            {
                GeometryDeclarationDesc.Element element = decl.Elements[weights];
                int at = PlaceOf(decl, element, (int)section.VertexCount, (int)vertex);
                return Enumerable.Range(at, element.Size).Any(b => vertices[b] != 0);
            };

            uint[] best = null;
            double smallest = double.MaxValue;
            for (int i = 0; i + 2 < indices.Count; i += 3)
            {
                uint a = indices[i], b = indices[i + 1], c = indices[i + 2];
                if (Math.Max(a, Math.Max(b, c)) >= section.VertexCount)
                    continue;
                double[] ab = Edge(positions, a, b), ac = Edge(positions, a, c), bc = Edge(positions, b, c);
                double longest = Math.Max(Length(ab), Math.Max(Length(ac), Length(bc)));
                double area = Length(new[] { ab[1] * ac[2] - ab[2] * ac[1], ab[2] * ac[0] - ab[0] * ac[2], ab[0] * ac[1] - ab[1] * ac[0] });
                // false for one with a broken position as well
                if (longest < smallest && area > longest * Thinnest && (weights < 0 || !hasMoreBones(a) && !hasMoreBones(b) && !hasMoreBones(c)))
                {
                    smallest = longest;
                    best = new[] { a, b, c };
                }
            }
            return best;
        }

        private static double[] Edge(float[] positions, uint from, uint to) => new double[]
        {
            (double)positions[to * 3] - positions[from * 3],
            (double)positions[to * 3 + 1] - positions[from * 3 + 1],
            (double)positions[to * 3 + 2] - positions[from * 3 + 2]
        };

        private static double Length(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);

        // what the donor doesn't have in the same format stays 0
        private static byte[] CopyVertices(byte[] source, GeometryDeclarationDesc from, int count, uint[] vertices, GeometryDeclarationDesc to)
        {
            byte[] result = new byte[to.Streams.Take(to.StreamCount).Sum(s => s.VertexStride) * vertices.Length];
            for (int e = 0; e < to.ElementCount; e++)
            {
                GeometryDeclarationDesc.Element target = to.Elements[e];
                int index = DepthCopyRepair.FindElement(from, target.Usage);
                if (index < 0 || from.Elements[index].Format != target.Format)
                    continue;

                for (int v = 0; v < vertices.Length; v++)
                    Buffer.BlockCopy(source, PlaceOf(from, from.Elements[index], count, (int)vertices[v]), result, PlaceOf(to, target, vertices.Length, v), target.Size);
            }
            return result;
        }

        // a part's streams follow each other
        private static int PlaceOf(GeometryDeclarationDesc decl, GeometryDeclarationDesc.Element element, int count, int vertex)
        {
            int start = 0;
            for (int i = 0; i < element.StreamIndex; i++)
                start += decl.Streams[i].VertexStride * count;
            return start + vertex * decl.Streams[element.StreamIndex].VertexStride + element.Offset;
        }
    }
}
