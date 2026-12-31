using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Media3D;
using Frosty.Core;
using FrostySdk;
using FrostySdk.Managers.Entries;
using MeshSetPlugin.Resources;

namespace FrostyEditor.Scenery
{
    // the triangles of a model, three corners of three numbers each
    public class ModelShape
    {
        public const int EnoughTriangles = 1200;

        private static readonly int[] BoxCorners = { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };

        public float[] Corners { get; }

        // only the box, for models a few pixels big
        public float[] Rough => rough ?? (rough = Of(Box()).Corners);

        private float[] rough;

        public ModelShape(float[] corners) => Corners = corners;

        // for models without readable triangles
        public static ModelShape Of(Rect3D box)
        {
            return new ModelShape(BoxCorners.SelectMany(c => new[]
            {
                (float)(box.X + ((c & 1) != 0 ? box.SizeX : 0)), (float)(box.Y + ((c & 4) != 0 ? box.SizeY : 0)), (float)(box.Z + ((c & 2) != 0 ? box.SizeZ : 0))
            }).ToArray());
        }

        public Rect3D Box()
        {
            Point3D low = new Point3D(double.MaxValue, double.MaxValue, double.MaxValue), high = new Point3D(double.MinValue, double.MinValue, double.MinValue);
            for (int i = 0; i < Corners.Length; i += 3)
            {
                low = new Point3D(Math.Min(low.X, Corners[i]), Math.Min(low.Y, Corners[i + 1]), Math.Min(low.Z, Corners[i + 2]));
                high = new Point3D(Math.Max(high.X, Corners[i]), Math.Max(high.Y, Corners[i + 1]), Math.Max(high.Z, Corners[i + 2]));
            }
            return new Rect3D(low, (Size3D)(high - low));
        }

        // corners that fall into the same cell of a grid become one, so there are fewer triangles. For when a cell is no bigger than a pixel
        public float[] Simpler(int cells)
        {
            float[] c = Corners;
            Rect3D box = Box();
            double cell = Math.Max(box.SizeX, Math.Max(box.SizeY, box.SizeZ)) / cells;
            if (!(cell > 0))
                return c;
            Point3D middle = box.Location + (Vector3D)box.Size / 2;
            double Out(float x, float y, float z) => Math.Abs(x - middle.X) + Math.Abs(y - middle.Y) + Math.Abs(z - middle.Z);
            int[] cellOf = new int[c.Length / 3];
            // the outermost corner stays, so that neighbors still touch
            Dictionary<int, float[]> kept = new Dictionary<int, float[]>();
            HashSet<int> floors = new HashSet<int>();
            bool isFloor = false;
            for (int i = 0; i < c.Length; i += 3)
            {
                if (i % 9 == 0)
                    isFloor = IsFlat(i);
                // heights are finer, or roofs would get bumps
                int at = (((int)((c[i + 1] - box.Y) / cell * 2) << 8) + (int)((c[i] - box.X) / cell) << 8) + (int)((c[i + 2] - box.Z) / cell);
                cellOf[i / 3] = at;
                if (!kept.TryGetValue(at, out float[] corner))
                    kept[at] = corner = new[] { c[i], c[i + 1], c[i + 2] };
                if (Out(c[i], c[i + 1], c[i + 2]) > Out(corner[0], corner[1], corner[2]))
                {
                    corner[0] = c[i];
                    corner[1] = floors.Contains(at) ? corner[1] : c[i + 1];
                    corner[2] = c[i + 2];
                }
                // a floor keeps its height, or it could end up under another one
                if (isFloor && (floors.Add(at) || c[i + 1] > corner[1]))
                    corner[1] = c[i + 1];
            }
            HashSet<(int, int, int)> known = new HashSet<(int, int, int)>();
            List<float> simpler = new List<float>();
            for (int i = 0; i < cellOf.Length; i += 3)
            {
                int first = Math.Min(cellOf[i], Math.Min(cellOf[i + 1], cellOf[i + 2])), last = Math.Max(cellOf[i], Math.Max(cellOf[i + 1], cellOf[i + 2])), between = cellOf[i] ^ cellOf[i + 1] ^ cellOf[i + 2] ^ first ^ last;
                if (first == between || between == last || !known.Add((first, between, last)))
                    continue;
                for (int corner = i; corner < i + 3; corner++)
                    simpler.AddRange(kept[cellOf[corner]]);
            }
            return simpler.ToArray();
        }

        private bool IsFlat(int i)
        {
            Vector3D way = new Vector3D(Corners[i + 3] - Corners[i], Corners[i + 4] - Corners[i + 1], Corners[i + 5] - Corners[i + 2]), other = new Vector3D(Corners[i + 6] - Corners[i], Corners[i + 7] - Corners[i + 1], Corners[i + 8] - Corners[i + 2]);
            Vector3D up = Vector3D.CrossProduct(way, other);
            return Math.Abs(up.Y) > 0.98 * up.Length;
        }

        public static ModelShape Read(ResAssetEntry mesh, int enough)
        {
            MeshSet meshSet = App.AssetManager.GetResAs<MeshSet>(mesh);
            if (meshSet.Type == MeshType.MeshType_Composite)
                throw new InvalidDataException("made of parts");
            // the versions for far away have fewer triangles, on small things from above nobody sees that
            MeshSetLod lod = SimplestOf(meshSet, enough);
            byte[] data = DataOf(lod);
            List<float> corners = new List<float>(CountOf(lod) * 9);
            foreach (MeshSetSection section in lod.Sections.Where(s => IsShown(lod, s)))
                ReadSection(lod, section, data, corners);
            if (corners.Count == 0)
                throw new InvalidDataException("no triangles");
            return new ModelShape(corners.ToArray());
        }

        internal static MeshSetLod SimplestOf(MeshSet meshSet, int enough) => meshSet.Lods.LastOrDefault(l => CountOf(l) >= enough) ?? meshSet.Lods[0];

        internal static byte[] DataOf(MeshSetLod lod)
        {
            ChunkAssetEntry chunk = App.AssetManager.GetChunkEntry(lod.ChunkId);
            return chunk != null ? PackedFile.ReadAll(chunk) : lod.InlineData;
        }

        internal static bool IsShown(MeshSetLod lod, MeshSetSection section) => (section.PrimitiveType == PrimitiveType.PrimitiveType_TriangleList || section.PrimitiveType == PrimitiveType.PrimitiveType_TrianglePatch) && lod.IsSectionRenderable(section);

        internal static int CountOf(MeshSetLod lod) => lod.Sections.Where(s => IsShown(lod, s)).Sum(s => (int)s.PrimitiveCount);

        private static void ReadSection(MeshSetLod lod, MeshSetSection section, byte[] data, List<float> corners)
        {
            CornerReader reader = new CornerReader(lod, section, data);
            for (long i = 0; i < section.PrimitiveCount * 3; i++)
            {
                int point = reader.PointAt(i);
                for (int axis = 0; axis < 3; axis++)
                    corners.Add(reader.PlaceAt(point, axis));
            }
        }
    }

    // finds the corners of the triangles in the data of a mesh
    internal class CornerReader
    {
        private readonly byte[] data;
        private readonly long firstIndex;
        private readonly bool isShort;
        private readonly long places, spots;
        private readonly int stride, spotStride;
        private readonly bool isHalf, isSpotHalf;

        // whether it says where a texture goes
        public bool HasSpots { get; }

        // a model can have spots for several kinds of textures
        public CornerReader(MeshSetLod lod, MeshSetSection section, byte[] data, VertexElementUsage kind = VertexElementUsage.TexCoord0)
        {
            this.data = data;
            isShort = lod.IndexUnitSize == 16;
            firstIndex = lod.VertexBufferSize + (long)section.StartIndex * (isShort ? 2 : 4);
            GeometryDeclarationDesc layout = section.GeometryDeclDesc[0];
            GeometryDeclarationDesc.Element place = layout.Elements.First(e => e.Usage == VertexElementUsage.Pos);
            isHalf = place.Format == VertexElementFormat.Half3 || place.Format == VertexElementFormat.Half4;
            if (!isHalf && place.Format != VertexElementFormat.Float3 && place.Format != VertexElementFormat.Float4)
                throw new InvalidDataException("points stored as " + place.Format);
            places = StartOf(section, layout, place, out stride);

            GeometryDeclarationDesc.Element spot = layout.Elements.FirstOrDefault(e => e.Usage == kind);
            isSpotHalf = spot.Format == VertexElementFormat.Half2 || spot.Format == VertexElementFormat.Half4;
            HasSpots = isSpotHalf || spot.Format == VertexElementFormat.Float2;
            if (HasSpots)
                spots = StartOf(section, layout, spot, out spotStride);
        }

        private static long StartOf(MeshSetSection section, GeometryDeclarationDesc layout, GeometryDeclarationDesc.Element element, out int stride)
        {
            stride = layout.Streams[element.StreamIndex].VertexStride;
            return section.VertexOffset + element.Offset + layout.Streams.Take(element.StreamIndex).Sum(s => (long)s.VertexStride * section.VertexCount);
        }

        public int PointAt(long corner)
        {
            int at = (int)(firstIndex + corner * (isShort ? 2 : 4));
            return isShort ? BitConverter.ToUInt16(data, at) : (int)BitConverter.ToUInt32(data, at);
        }

        public float PlaceAt(int point, int axis) => At(places + (long)point * stride, axis, isHalf);

        public float SpotAt(int point, int axis) => At(spots + (long)point * spotStride, axis, isSpotHalf);

        private float At(long at, int axis, bool isHalf) => isHalf ? HalfUtils.Unpack(BitConverter.ToUInt16(data, (int)at + axis * 2)) : BitConverter.ToSingle(data, (int)at + axis * 4);
    }
}
