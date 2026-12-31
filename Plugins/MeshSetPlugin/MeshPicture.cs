using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Viewport;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using MeshSetPlugin.Resources;
using SharpDX;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Matrix = SharpDX.Matrix;

namespace MeshSetPlugin
{
    // [Fork] draws a model for its tile. The processor does it, so it neither needs the graphics card nor holds up the 3D view
    internal class MeshPicture
    {
        // a smaller LOD looks the same at this size
        private const int EnoughTriangles = 4000;
        private const int UsualSize = 256;
        // about 40 degrees, sharper edges stay sharp
        private const float SharpEdge = 0.77f;

        // a texture with its smaller sizes, in linear light
        private class Surface
        {
            public readonly List<float[]> Colors = new List<float[]>();
            public readonly List<int> Widths = new List<int>(), Heights = new List<int>();
            public bool HasHoles;
        }

        // the parts of one outfit use the same textures, so they are kept for the models after this one
        private class SharedSurface
        {
            public Surface Surface;
            public PictureOrder Order;
            public bool IsMade;
            public long Bytes, Used;
        }

        private const long MostShared = 256L << 20;
        private const int KeepFor = 20000;
        private static readonly Dictionary<Tuple<EbxAssetEntry, int, bool>, SharedSurface> shared = new Dictionary<Tuple<EbxAssetEntry, int, bool>, SharedSurface>();
        private static readonly Timer forget = new Timer(s => Forget());
        private static long sharedBytes, sharedClock;

        private class Paint
        {
            public Surface Color, Mask;
            public Vector4[] Tints;
            public Vector3 Flat = new Vector3(0.27f, 0.28f, 0.30f);
            public bool IsCutOut, IsGlass;
            // lifts what lies flat on another part
            public float Lift;
            public Vector3 Gain = Vector3.One;
            // Dead Space, one paint for each row of the palette
            public Surface Palette;
            public Paint[] Rows;
            public float Tiling = 1;
            public HashSet<Guid> Textures = new HashSet<Guid>();
        }

        private readonly PictureOrder order;
        private readonly Dictionary<Guid, Surface> surfaces = new Dictionary<Guid, Surface>();
        // textures that need more than the usual size
        private readonly Dictionary<Guid, int> sizes = new Dictionary<Guid, int>();
        private readonly List<Vector3> points = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        // three for each triangle, and one paint
        private readonly List<int> corners = new List<int>();
        private readonly List<Paint> paints = new List<Paint>();

        private MeshPicture(PictureOrder order) => this.order = order;

        // null when there is nothing to draw
        public static BitmapSource Make(EbxAssetEntry entry, PictureOrder order) => new MeshPicture(order).Make(entry);

        private BitmapSource Make(EbxAssetEntry entry)
        {
            EbxAsset asset = App.AssetManager.GetEbx(entry);
            ulong resRid = ((dynamic)asset.RootObject).MeshSetResource;
            ResAssetEntry resEntry = App.AssetManager.GetResEntry(resRid);
            MeshSet meshSet = resEntry != null ? App.AssetManager.GetResAs<MeshSet>(resEntry) : null;
            if (meshSet == null)
                return null;
            if (!resEntry.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase))
                order.Uses(resEntry);

            if (!MeshVariationDb.IsLoaded)
                MeshVariationDb.LoadVariations(null);
            MeshMaterialCollection materials = new MeshMaterialCollection(asset, new PointerRef());
            FollowPresets(asset);

            MeshSetLod lod = null;
            foreach (MeshSetLod next in meshSet.Lods)
            {
                if (lod == null || TrianglesOf(next) >= EnoughTriangles)
                    lod = next;
            }
            if (lod == null)
                return null;
            ReadLod(lod, materials);
            if (WantsSharper())
            {
                points.Clear();
                uvs.Clear();
                corners.Clear();
                paints.Clear();
                ReadLod(lod, materials);
            }
            return corners.Count > 0 ? Draw(meshSet.Type == MeshType.MeshType_Skinned) : null;
        }

        // a foot can use a small corner of a texture that is for the whole body
        private bool WantsSharper()
        {
            if (corners.Count == 0)
                return false;
            Bounds(out Vector3 least, out Vector3 most);
            Vector3 extent = most - least;
            double zoom = order.Size * 0.94 / Math.Max(Math.Max(extent.X, Math.Max(extent.Y, extent.Z)), 1e-6f);
            Dictionary<Paint, double> shown = new Dictionary<Paint, double>(), used = new Dictionary<Paint, double>();
            for (int i = 0; i < corners.Count; i += 3)
            {
                if (paints[i / 3].Color == null)
                    continue;
                int a = corners[i], b = corners[i + 1], c = corners[i + 2];
                shown.TryGetValue(paints[i / 3], out double pixels);
                shown[paints[i / 3]] = pixels + Vector3.Cross(points[b] - points[a], points[c] - points[a]).Length() * zoom * zoom;
                used.TryGetValue(paints[i / 3], out double share);
                used[paints[i / 3]] = share + UvArea(uvs[a], uvs[b], uvs[c]);
            }
            foreach (Paint paint in shown.Keys)
            {
                // one color for all of it
                if (used[paint] < 1e-6)
                    continue;
                double wanted = Math.Sqrt(shown[paint] / used[paint]);
                int size = wanted > UsualSize * 2.6 ? UsualSize * 4 : wanted > UsualSize * 1.3 ? UsualSize * 2 : UsualSize;
                foreach (Guid texture in paint.Textures)
                {
                    // without one, or smaller than that anyway
                    if (!surfaces.TryGetValue(texture, out Surface surface) || surface == null || Math.Max(surface.Widths[0], surface.Heights[0]) < UsualSize)
                        continue;
                    if (size > UsualSize && (!sizes.TryGetValue(texture, out int now) || now < size))
                        sizes[texture] = size;
                }
            }
            foreach (Guid texture in sizes.Keys)
                surfaces.Remove(texture);
            return sizes.Count > 0;
        }

        private void Bounds(out Vector3 least, out Vector3 most)
        {
            least = new Vector3(float.MaxValue);
            most = new Vector3(float.MinValue);
            foreach (int i in corners)
            {
                least = Vector3.Min(least, points[i]);
                most = Vector3.Max(most, points[i]);
            }
        }

        private static float UvArea(Vector2 a, Vector2 b, Vector2 c) => Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));

        private static long TrianglesOf(MeshSetLod lod) => lod.Sections.Where(lod.IsSectionRenderable).Sum(s => (long)s.PrimitiveCount);

        // the materials can come from a preset, and that from another one
        private void FollowPresets(EbxAsset asset)
        {
            foreach (PointerRef material in ((dynamic)asset.RootObject).Materials)
            {
                PointerRef shader = ((dynamic)material.Internal).Shader.Shader;
                while (shader.Type == PointerRefType.External)
                {
                    EbxAssetEntry entry = App.AssetManager.GetEbxEntry(shader.External.FileGuid);
                    if (entry == null || !TypeLibrary.IsSubClassOf(entry.Type, "SurfaceShaderPreset") || order.Has(entry))
                        break;
                    order.Uses(entry);
                    shader = ((dynamic)App.AssetManager.GetEbx(entry).RootObject).ShaderPreset.Shader;
                }
            }
        }

        #region -- Reading the model --
        private void ReadLod(MeshSetLod lod, MeshMaterialCollection materials)
        {
            ChunkAssetEntry chunk = lod.ChunkId != Guid.Empty ? App.AssetManager.GetChunkEntry(lod.ChunkId) : null;
            byte[] data = lod.InlineData;
            if (chunk != null)
            {
                order.Uses(chunk);
                data = PackedFile.ReadAll(chunk);
            }
            if (data == null)
                return;

            List<MeshSetSection> sections = lod.Sections.Where(s => lod.IsSectionRenderable(s) && s.PrimitiveCount > 0).ToList();
            // models that only throw a shadow
            if (sections.Count == 0)
                sections = lod.Sections;
            List<Paint> bySection = sections.Select(s => PaintOf(s, s.MaterialId >= 0 && s.MaterialId < materials.Count ? materials[s.MaterialId] : null)).ToList();
            // see-through parts go over the others
            foreach (int i in Enumerable.Range(0, sections.Count).OrderBy(s => bySection[s]?.IsGlass == true))
            {
                if (bySection[i] != null)
                    ReadSection(lod, sections[i], data, bySection[i]);
            }
        }

        private void ReadSection(MeshSetLod lod, MeshSetSection section, byte[] data, Paint paint)
        {
            int count = (int)section.VertexCount, first = points.Count;
            Vector3[] position = new Vector3[count];
            Vector2[] uv = new Vector2[count], rows = paint.Palette != null ? new Vector2[count] : null;
            GeometryDeclarationDesc layout = section.GeometryDeclDesc[0];
            long at = section.VertexOffset;
            for (int stream = 0; stream < layout.Streams.Length; stream++)
            {
                int stride = layout.Streams[stream].VertexStride;
                if (stride == 0)
                    continue;
                if (at + (long)stride * count > data.Length)
                    return;
                foreach (GeometryDeclarationDesc.Element element in layout.Elements)
                {
                    if (element.StreamIndex != stream || element.Offset + element.Size > stride)
                        continue;
                    int from = (int)at + element.Offset;
                    if (element.Usage == VertexElementUsage.Pos)
                        ReadPositions(data, from, stride, element.Format, position);
                    else if (element.Usage == VertexElementUsage.TexCoord0)
                        ReadUvs(data, from, stride, element.Format, uv);
                    else if (element.Usage == VertexElementUsage.TexCoord2 && rows != null)
                        ReadUvs(data, from, stride, element.Format, rows);
                }
                at += (long)stride * count;
            }
            if (lod.Type == MeshType.MeshType_Composite && lod.PartTransforms.Count > 0)
                PlaceParts(lod, section, data, position);

            // Dead Space has the number of the paint in the whole part of one of the two
            if (rows != null && !layout.Elements.Any(e => e.Usage == VertexElementUsage.TexCoord2))
                rows = uv;

            points.AddRange(position);
            uvs.AddRange(paint.Tiling == 1 ? uv : uv.Select(t => t * paint.Tiling));
            bool isWide = lod.IndexUnitSize == 32;
            long indices = lod.VertexBufferSize + (long)section.StartIndex * (isWide ? 4 : 2);
            bool isStrip = section.PrimitiveType == PrimitiveType.PrimitiveType_TriangleStrip;
            if (!isStrip && section.PrimitiveType != PrimitiveType.PrimitiveType_TriangleList && section.PrimitiveType != PrimitiveType.PrimitiveType_TrianglePatch)
                return;

            int IndexAt(long i)
            {
                long place = indices + i * (isWide ? 4 : 2);
                return place + (isWide ? 4 : 2) > data.Length ? -1 : isWide ? BitConverter.ToInt32(data, (int)place) : BitConverter.ToUInt16(data, (int)place);
            }

            for (long i = 0; i < section.PrimitiveCount; i++)
            {
                long start = isStrip ? i : i * 3;
                int a = IndexAt(start), b = IndexAt(start + 1), c = IndexAt(start + 2);
                // swarms and the like have their points made by the shader
                if (a < 0 || b < 0 || c < 0 || a >= count || b >= count || c >= count || a == b || b == c || a == c || !IsPlace(position[a]) || !IsPlace(position[b]) || !IsPlace(position[c]))
                    continue;
                corners.Add(first + a);
                corners.Add(first + (isStrip && (i & 1) == 1 ? c : b));
                corners.Add(first + (isStrip && (i & 1) == 1 ? b : c));
                paints.Add(rows == null ? paint : RowOf(paint, DeadSpaceMaterial.GetPaletteRow((rows[a].Y + rows[b].Y + rows[c].Y) / 3)));
            }
        }

        private static bool IsPlace(Vector3 point) => Math.Abs(point.X) < 1e6f && Math.Abs(point.Y) < 1e6f && Math.Abs(point.Z) < 1e6f;

        private static void ReadPositions(byte[] data, int at, int stride, VertexElementFormat format, Vector3[] position)
        {
            bool isFull = format == VertexElementFormat.Float3 || format == VertexElementFormat.Float4;
            if (!isFull && format != VertexElementFormat.Half3 && format != VertexElementFormat.Half4)
                return;
            for (int i = 0; i < position.Length; i++, at += stride)
            {
                position[i] = isFull ? new Vector3(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8))
                    : new Vector3(HalfAt(data, at), HalfAt(data, at + 2), HalfAt(data, at + 4));
            }
        }

        private static void ReadUvs(byte[] data, int at, int stride, VertexElementFormat format, Vector2[] uv)
        {
            for (int i = 0; i < uv.Length; i++, at += stride)
            {
                switch (format)
                {
                    case VertexElementFormat.Float2: uv[i] = new Vector2(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4)); break;
                    case VertexElementFormat.Half2: uv[i] = new Vector2(HalfAt(data, at), HalfAt(data, at + 2)); break;
                    case VertexElementFormat.Short2N: uv[i] = new Vector2(BitConverter.ToInt16(data, at) / 32767f, BitConverter.ToInt16(data, at + 2) / 32767f); break;
                    case VertexElementFormat.UShort2N: uv[i] = new Vector2(BitConverter.ToUInt16(data, at) / 65535f, BitConverter.ToUInt16(data, at + 2) / 65535f); break;
                    default: return;
                }
                // a broken one would only make the texture hard to find
                if (!(Math.Abs(uv[i].X) < 1e4f && Math.Abs(uv[i].Y) < 1e4f))
                    uv[i] = Vector2.Zero;
            }
        }

        private static float HalfAt(byte[] data, int at) => HalfUtils.Unpack(BitConverter.ToUInt16(data, at));

        // each point of a composite mesh belongs to one part, the last of its four bones says which
        private static void PlaceParts(MeshSetLod lod, MeshSetSection section, byte[] data, Vector3[] position)
        {
            Matrix[] parts = lod.PartTransforms.Select(t => SharpDXUtils.FromLinearTransform(t)).ToArray();
            GeometryDeclarationDesc layout = section.GeometryDeclDesc[0];
            long at = section.VertexOffset;
            for (int stream = 0; stream < layout.Streams.Length; stream++)
            {
                int stride = layout.Streams[stream].VertexStride;
                foreach (GeometryDeclarationDesc.Element element in layout.Elements)
                {
                    if (element.Usage != VertexElementUsage.BoneIndices || element.StreamIndex != stream || element.Offset + element.Size > stride)
                        continue;
                    bool isWide = element.Size == 8;
                    for (int i = 0; i < position.Length; i++)
                    {
                        long place = at + (long)i * stride + element.Offset;
                        int part = isWide ? BitConverter.ToUInt16(data, (int)place + 6) : data[place + 3];
                        if (part < parts.Length)
                            position[i] = Vector3.TransformCoordinate(position[i], parts[part]);
                    }
                    return;
                }
                at += (long)stride * position.Length;
            }
        }
        #endregion

        #region -- Colors --
        private static readonly string[] hiddenParts = { "occlusion", "tearline", "eyewet", "eyeshadow", "shadowproxy", "shadowcaster" };
        private static readonly string[] cutOuts = { "alpha", "hair", "beard", "brow", "lash", "canopy", "foliage", "leaf", "leaves", "masked", "fringe", "fur", "feather", "grass", "vine", "web", "plant", "ivy", "opacity", "decal", "transparent" };

        // null for shells that only darken what's under them
        private Paint PaintOf(MeshSetSection section, MeshMaterial material)
        {
            Paint paint = new Paint();
            if (material == null)
                return paint;
            EbxAssetEntry shader = material.Shader.Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(material.Shader.External.FileGuid) : null;
            string names = ((section.Name ?? "") + " " + (shader?.Filename ?? "")).ToLowerInvariant();
            if (hiddenParts.Any(names.Contains) || DeadSpaceMaterials.IsHiddenAtFirst(shader))
                return null;

            EbxAssetEntry texture = MaterialColors.TextureOf(material, section.Name);
            paint.Color = Load(paint, texture, true);
            string file = texture?.Filename.ToLowerInvariant() ?? "";
            paint.IsCutOut = paint.Color?.HasHoles == true && (cutOuts.Any(names.Contains) || cutOuts.Any(file.Contains) || file.EndsWith("_da"));
            paint.IsGlass = paint.Color == null && (names.Contains("glass") || names.Contains("transparent") || names.Contains("refract"));
            paint.Lift = names.Contains("decal") ? 0.004f : 0;

            Dictionary<string, Vector4> values = new Dictionary<string, Vector4>(StringComparer.OrdinalIgnoreCase);
            foreach (dynamic parameter in material.VectorParameters)
                values[(string)parameter.ParameterName] = SharpDXUtils.FromVec4(parameter.Value);
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition, ProfileVersion.MassEffectAndromeda))
                AddTints(paint, material, values);
            AddHairColor(paint, values, names);
            if (paint.Color != null && ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
                AddDeadSpace(paint, material, names);
            return paint;
        }

        private void AddDeadSpace(Paint paint, MeshMaterial material, string names)
        {
            DeadSpaceMaterial found = DeadSpaceMaterials.Get(material);
            paint.Palette = Load(paint, App.AssetManager.GetEbxEntry(found.Palette), false);
            paint.Rows = new Paint[DeadSpaceMaterials.PaletteRows];
            paint.Tiling = found.Tiling;

            // the alpha of the colors is something else there, and hair has its shape in the green of another texture
            paint.IsCutOut = false;
            if (!names.Contains("hair") && !names.Contains("beard") && !names.Contains("brow"))
                return;
            foreach (dynamic parameter in material.TextureParameters)
            {
                PointerRef value = parameter.Value;
                if ((string)parameter.ParameterName != "TSD_TextureSet_03" || value.Type != PointerRefType.External)
                    continue;
                Surface shape = Load(paint, App.AssetManager.GetEbxEntry(value.External.FileGuid), false);
                if (shape == null)
                    return;
                paint.Color = WithShape(paint.Color, shape);
                paint.IsCutOut = true;
            }
        }

        private static Surface WithShape(Surface surface, Surface shape)
        {
            Surface cut = new Surface { HasHoles = surface.HasHoles };
            cut.Widths.AddRange(surface.Widths);
            cut.Heights.AddRange(surface.Heights);
            cut.Colors.AddRange(surface.Colors.Select(level => (float[])level.Clone()));
            for (int level = 0; level < cut.Colors.Count; level++)
            {
                int width = cut.Widths[level], height = cut.Heights[level], from = Math.Min(level, shape.Colors.Count - 1);
                for (int i = 0; i < width * height; i++)
                    cut.Colors[level][i * 4 + 3] = Sample(shape, from, (i % width + 0.5f) / width, (i / width + 0.5f) / height).Y;
            }
            return cut;
        }

        private static Paint RowOf(Paint paint, int row)
        {
            if (paint.Rows[row] != null)
                return paint.Rows[row];
            Vector4 color = Sample(paint.Palette, 0, 0.5f, (row + 0.5f) / DeadSpaceMaterials.PaletteRows) * DeadSpaceMaterials.PaletteGain;
            // the 3D view multiplies the colors as they are stored, here they are in linear light
            return paint.Rows[row] = new Paint { Color = paint.Color, Gain = new Vector3(Linear(color.X), Linear(color.Y), Linear(color.Z)), IsCutOut = paint.IsCutOut, Lift = paint.Lift, Textures = paint.Textures };
        }

        private static float Linear(float stored) => (float)Math.Pow(Math.Max(0, stored), 2.2);

        // the same as the 3D view does with them
        private void AddTints(Paint paint, MeshMaterial material, Dictionary<string, Vector4> values)
        {
            Vector4[] tints = { Vector4.One, Vector4.One, Vector4.One, Vector4.One };
            string[][] names =
            {
                new[] { "Tint_Color_A", "Tint_01", "TintColor1", "OverridableTint1" }, new[] { "Tint_Color_B", "Tint_02", "TintColor2", "OverridableTint2" },
                new[] { "Tint_Color_C", "Tint_03", "TintColor3", "OverridableTint3" }, new[] { "TintColor4", "OverridableTint4" }
            };
            bool isTinted = false;
            for (int i = 0; i < 4; i++)
            {
                foreach (string name in names[i])
                {
                    if (!values.TryGetValue(name, out Vector4 tint))
                        continue;
                    tints[i] = new Vector4(tint.X, tint.Y, tint.Z, 1);
                    isTinted = true;
                }
            }
            if (!isTinted || paint.Color == null)
                return;
            bool isAndromeda = ProfilesLibrary.IsLoaded(ProfileVersion.MassEffectAndromeda);
            if (isAndromeda)
                tints[3] = Vector4.Zero;
            else if (values.TryGetValue("TintWeights", out Vector4 weights) || values.TryGetValue("OverridableTintWeights", out weights))
            {
                for (int i = 0; i < 4; i++)
                    tints[i].W = weights[i];
            }

            foreach (dynamic parameter in material.TextureParameters)
            {
                string name = parameter.ParameterName;
                PointerRef value = parameter.Value;
                if (value.Type != PointerRefType.External || name.IndexOf("tint", StringComparison.OrdinalIgnoreCase) < 0 || name.IndexOf("detail", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                paint.Mask = Load(paint, App.AssetManager.GetEbxEntry(value.External.FileGuid), false);
                paint.Tints = tints;
                if (paint.Mask != null)
                    return;
            }
        }

        // hair cards are gray, the color of the hair is a value beside them
        private static void AddHairColor(Paint paint, Dictionary<string, Vector4> values, string names)
        {
            foreach (string name in new[] { "hairColor", "CardHairColorMidtone", "LashColor" })
            {
                if (!values.TryGetValue(name, out Vector4 color) || name == "LashColor" && !names.Contains("lash"))
                    continue;
                paint.Flat = paint.Gain = new Vector3(color.X, color.Y, color.Z);
                return;
            }
        }

        private static readonly float[] linear = Enumerable.Range(0, 256).Select(i => i <= 10 ? i / 255f / 12.92f : (float)Math.Pow((i / 255.0 + 0.055) / 1.055, 2.4)).ToArray();

        private Surface Load(Paint paint, EbxAssetEntry texture, bool isColor)
        {
            if (texture == null)
                return null;
            paint.Textures.Add(texture.Guid);
            if (surfaces.TryGetValue(texture.Guid, out Surface surface))
                return surface;
            surface = Share(texture, sizes.TryGetValue(texture.Guid, out int size) ? size : UsualSize, isColor, out PictureOrder own);
            order.Uses(own);
            return surfaces[texture.Guid] = surface;
        }

        private static Surface Share(EbxAssetEntry texture, int size, bool isColor, out PictureOrder own)
        {
            Tuple<EbxAssetEntry, int, bool> key = Tuple.Create(texture, size, isColor);
            SharedSurface found;
            lock (shared)
            {
                if (shared.TryGetValue(key, out found) && found.IsMade && !found.Order.IsCurrent)
                {
                    sharedBytes -= found.Bytes;
                    found = null;
                }
                if (found == null)
                    shared[key] = found = new SharedSurface();
                found.Used = ++sharedClock;
                forget.Change(KeepFor, Timeout.Infinite);
            }
            // a second thread that needs it waits for the first one
            lock (found)
            {
                if (!found.IsMade)
                {
                    found.Order = new PictureOrder(size, true);
                    found.Order.Uses(texture);
                    found.Surface = MakeSurface(texture, isColor, found.Order);
                    found.IsMade = true;
                    Keep(key, found);
                }
                own = found.Order;
                return found.Surface;
            }
        }

        private static void Keep(Tuple<EbxAssetEntry, int, bool> key, SharedSurface made)
        {
            lock (shared)
            {
                // thrown out while it was made
                if (!shared.TryGetValue(key, out SharedSurface now) || now != made)
                    return;
                made.Bytes = made.Surface?.Colors.Sum(c => c.Length * 4L) ?? 0;
                sharedBytes += made.Bytes;
                foreach (KeyValuePair<Tuple<EbxAssetEntry, int, bool>, SharedSurface> old in shared.Where(s => s.Value.Bytes > 0 && s.Value != made).OrderBy(s => s.Value.Used).ToList())
                {
                    if (sharedBytes <= MostShared)
                        break;
                    shared.Remove(old.Key);
                    sharedBytes -= old.Value.Bytes;
                }
            }
        }

        private static void Forget()
        {
            lock (shared)
            {
                shared.Clear();
                sharedBytes = 0;
            }
        }

        private static Surface MakeSurface(EbxAssetEntry texture, bool isColor, PictureOrder order)
        {
            BitmapSource picture = App.PluginManager.GetAssetDefinition(texture.Type)?.GetPicture(texture, order);
            if (picture == null)
                return null;

            int width = picture.PixelWidth, height = picture.PixelHeight;
            byte[] pixels = new byte[width * height * 4];
            new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, width * 4, 0);
            float[] colors = new float[pixels.Length];
            int holes = 0;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                for (int k = 0; k < 3; k++)
                    colors[i + k] = isColor ? linear[pixels[i + 2 - k]] : pixels[i + 2 - k] / 255f;
                colors[i + 3] = pixels[i + 3] / 255f;
                if (pixels[i + 3] < 64)
                    holes++;
            }
            // all of it see-through means that the alpha is for something else
            Surface surface = new Surface { HasHoles = holes > pixels.Length / 400 && holes < pixels.Length / 4 * 0.98 };
            surface.Colors.Add(colors);
            surface.Widths.Add(width);
            surface.Heights.Add(height);
            while (width > 1 || height > 1)
            {
                int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
                float[] smaller = new float[w * h * 4];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int x1 = Math.Min(x * 2 + 1, width - 1), y0 = Math.Min(y * 2, height - 1) * width, y1 = Math.Min(y * 2 + 1, height - 1) * width, x0 = Math.Min(x * 2, width - 1);
                        for (int k = 0; k < 4; k++)
                            smaller[(y * w + x) * 4 + k] = (colors[(y0 + x0) * 4 + k] + colors[(y0 + x1) * 4 + k] + colors[(y1 + x0) * 4 + k] + colors[(y1 + x1) * 4 + k]) / 4;
                    }
                }
                surface.Colors.Add(colors = smaller);
                surface.Widths.Add(width = w);
                surface.Heights.Add(height = h);
            }
            return surface;
        }

        // between four pixels, repeated at the edges
        private static Vector4 Sample(Surface surface, int level, float u, float v)
        {
            float[] colors = surface.Colors[level];
            int width = surface.Widths[level], height = surface.Heights[level];
            float x = (u - (float)Math.Floor(u)) * width - 0.5f, y = (v - (float)Math.Floor(v)) * height - 0.5f;
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            float fx = x - x0, fy = y - y0;
            int x1 = x0 + 1 >= width ? 0 : x0 + 1, y1 = y0 + 1 >= height ? 0 : y0 + 1;
            if (x0 < 0)
                x0 = width - 1;
            if (y0 < 0)
                y0 = height - 1;
            int a = (y0 * width + x0) * 4, b = (y0 * width + x1) * 4, c = (y1 * width + x0) * 4, d = (y1 * width + x1) * 4;
            float wa = (1 - fx) * (1 - fy), wb = fx * (1 - fy), wc = (1 - fx) * fy, wd = fx * fy;
            return new Vector4(colors[a] * wa + colors[b] * wb + colors[c] * wc + colors[d] * wd, colors[a + 1] * wa + colors[b + 1] * wb + colors[c + 1] * wc + colors[d + 1] * wd,
                colors[a + 2] * wa + colors[b + 2] * wb + colors[c + 2] * wc + colors[d + 2] * wd, colors[a + 3] * wa + colors[b + 3] * wb + colors[c + 3] * wc + colors[d + 3] * wd);
        }

        private static int LevelOf(Surface surface, float uvArea, float area)
        {
            double pixels = uvArea * surface.Widths[0] * surface.Heights[0];
            return Math.Max(0, Math.Min(surface.Colors.Count - 1, (int)Math.Round(0.5 * Math.Log(Math.Max(pixels / area, 1), 2) - 0.25)));
        }
        #endregion

        #region -- Drawing --
        private BitmapSource Draw(bool isSkinned)
        {
            Bounds(out Vector3 least, out Vector3 most);
            Vector3[] normals = MakeNormals(least, most, out Vector3 facing);
            Matrix view = Matrix.Translation((least + most) / -2) * ViewOf(most - least, facing, isSkinned);

            int size = order.Size, side = size * 2;
            Vector3[] seen = new Vector3[points.Count];
            Vector3 low = new Vector3(float.MaxValue), high = new Vector3(float.MinValue);
            foreach (int i in corners)
            {
                seen[i] = Vector3.TransformCoordinate(points[i], view);
                low = Vector3.Min(low, seen[i]);
                high = Vector3.Max(high, seen[i]);
            }
            float zoom = side * 0.94f / Math.Max(Math.Max(high.X - low.X, high.Y - low.Y), 1e-6f), deep = high.Z - low.Z;
            for (int i = 0; i < seen.Length; i++)
                seen[i] = new Vector3((seen[i].X - (low.X + high.X) / 2) * zoom + side / 2f, side / 2f - (seen[i].Y - (low.Y + high.Y) / 2) * zoom, seen[i].Z);

            Vector4[] colors = new Vector4[side * side];
            float[] depth = new float[side * side];
            for (int i = 0; i < depth.Length; i++)
                depth[i] = float.MinValue;
            for (int i = 0; i < corners.Count; i += 3)
                DrawTriangle(i, seen, normals, view, side, deep, colors, depth);
            return Finish(colors, size);
        }

        private void DrawTriangle(int i, Vector3[] seen, Vector3[] normals, Matrix view, int side, float deep, Vector4[] colors, float[] depth)
        {
            int ia = corners[i], ib = corners[i + 1], ic = corners[i + 2];
            Vector3 a = seen[ia], b = seen[ib], c = seen[ic];
            float area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            if (Math.Abs(area) < 1e-4f)
                return;
            int x0 = Math.Max(0, (int)Math.Min(a.X, Math.Min(b.X, c.X))), x1 = Math.Min(side - 1, (int)Math.Max(a.X, Math.Max(b.X, c.X)) + 1);
            int y0 = Math.Max(0, (int)Math.Min(a.Y, Math.Min(b.Y, c.Y))), y1 = Math.Min(side - 1, (int)Math.Max(a.Y, Math.Max(b.Y, c.Y)) + 1);

            Paint paint = paints[i / 3];
            Vector2 ta = uvs[ia], tb = uvs[ib], tc = uvs[ic];
            float uvArea = UvArea(ta, tb, tc);
            int level = paint.Color != null ? LevelOf(paint.Color, uvArea, Math.Abs(area)) : 0, maskLevel = paint.Mask != null ? LevelOf(paint.Mask, uvArea, Math.Abs(area)) : 0;
            Vector3 na = Vector3.TransformNormal(normals[i], view), nb = Vector3.TransformNormal(normals[i + 1], view), nc = Vector3.TransformNormal(normals[i + 2], view);
            float lift = paint.Lift * deep;

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f - a.X, py = y + 0.5f - a.Y;
                    float wb = (px * (c.Y - a.Y) - py * (c.X - a.X)) / area, wc = ((b.X - a.X) * py - (b.Y - a.Y) * px) / area, wa = 1 - wb - wc;
                    if (wa < 0 || wb < 0 || wc < 0)
                        continue;
                    float z = wa * a.Z + wb * b.Z + wc * c.Z + lift;
                    int at = y * side + x;
                    if (z <= depth[at])
                        continue;

                    Vector3 color = paint.Flat;
                    if (paint.Color != null)
                    {
                        float u = wa * ta.X + wb * tb.X + wc * tc.X, v = wa * ta.Y + wb * tb.Y + wc * tc.Y;
                        Vector4 texel = Sample(paint.Color, level, u, v);
                        if (paint.IsCutOut && texel.W < 0.35f)
                            continue;
                        color = Vector3.Min(new Vector3(texel.X, texel.Y, texel.Z) * paint.Gain, Vector3.One);
                        if (paint.Mask != null)
                            color *= TintAt(paint, Sample(paint.Mask, maskLevel, u, v));
                    }

                    Vector3 normal = wa * na + wb * nb + wc * nc;
                    // the inside of a thing is lit like its outside
                    if (normal.Z < 0)
                        normal = -normal;
                    normal.Normalize();
                    color *= LightOn(normal);
                    if (paint.IsGlass)
                    {
                        Vector4 under = colors[at];
                        colors[at] = Vector4.Lerp(under, new Vector4(color * 1.4f, 1), under.W > 0 ? 0.25f : 0.6f);
                        continue;
                    }
                    depth[at] = z;
                    colors[at] = new Vector4(color, 1);
                }
            }
        }

        private static Vector3 TintAt(Paint paint, Vector4 mask)
        {
            Vector3 tint = Vector3.Zero;
            float left = 1;
            for (int i = 0; i < 4; i++)
            {
                float share = mask[i] * paint.Tints[i].W;
                tint += new Vector3(paint.Tints[i].X, paint.Tints[i].Y, paint.Tints[i].Z) * share;
                left -= share;
            }
            return tint + new Vector3(Math.Max(0, left));
        }

        private static readonly Vector3 mainLight = Vector3.Normalize(new Vector3(-0.45f, 0.6f, 0.66f)), otherLight = Vector3.Normalize(new Vector3(0.8f, 0.1f, 0.5f));

        private static float LightOn(Vector3 normal) => 0.28f + 0.12f * normal.Y + 0.85f * Math.Max(0, Vector3.Dot(normal, mainLight)) + 0.18f * Math.Max(0, Vector3.Dot(normal, otherLight));

        // one normal for each corner. Facing is the side that most of the model looks to
        private Vector3[] MakeNormals(Vector3 least, Vector3 most, out Vector3 facing)
        {
            // points at the same place count as one, whatever texture they have
            float grid = 8191 / Math.Max(Vector3.Distance(least, most), 1e-6f);
            Dictionary<long, int> places = new Dictionary<long, int>();
            int[] placeOf = new int[corners.Count];
            for (int i = 0; i < corners.Count; i++)
            {
                Vector3 point = (points[corners[i]] - least) * grid;
                long key = (long)Math.Round(point.X) << 40 | (long)Math.Round(point.Y) << 20 | (long)Math.Round(point.Z);
                if (!places.TryGetValue(key, out placeOf[i]))
                    places[key] = placeOf[i] = places.Count;
            }

            facing = Vector3.Zero;
            Vector3[] faces = new Vector3[corners.Count / 3], ways = new Vector3[faces.Length];
            int[] starts = new int[places.Count + 1];
            for (int i = 0; i < faces.Length; i++)
            {
                Vector3 a = points[corners[i * 3]];
                faces[i] = Vector3.Cross(points[corners[i * 3 + 1]] - a, points[corners[i * 3 + 2]] - a);
                ways[i] = Vector3.Normalize(faces[i]);
                facing += faces[i];
                for (int k = 0; k < 3; k++)
                    starts[placeOf[i * 3 + k] + 1]++;
            }
            for (int i = 1; i < starts.Length; i++)
                starts[i] += starts[i - 1];
            int[] around = new int[corners.Count], filled = new int[places.Count];
            for (int i = 0; i < corners.Count; i++)
                around[starts[placeOf[i]] + filled[placeOf[i]]++] = i / 3;

            Vector3[] normals = new Vector3[corners.Count];
            for (int i = 0; i < corners.Count; i++)
            {
                int from = starts[placeOf[i]], to = starts[placeOf[i] + 1];
                // the tip of a round roof has hundreds
                int step = 1 + (to - from) / 64;
                Vector3 own = ways[i / 3], sum = Vector3.Zero;
                for (int k = from; k < to; k += step)
                {
                    if (Vector3.Dot(own, ways[around[k]]) > SharpEdge)
                        sum += faces[around[k]];
                }
                normals[i] = sum.LengthSquared() > 1e-20f ? Vector3.Normalize(sum) : own;
            }
            return normals;
        }

        private static Matrix ViewOf(Vector3 extent, Vector3 facing, bool isSkinned)
        {
            float turn = 0.55f, tilt = 0.28f, wide = Math.Max(extent.X, extent.Z), thin = Math.Min(extent.X, extent.Z);
            // floors and rugs from above, walls and signs from their broad side
            if (extent.Y < wide * 0.12f)
                tilt = 0.8f;
            else if (!isSkinned && thin < wide * 0.25f)
            {
                bool isAlongZ = extent.Z > extent.X;
                float side = isAlongZ ? facing.X : facing.Z;
                turn = 0.4f + (isAlongZ ? (float)Math.PI / 2 : 0) + (side < 0 ? (float)Math.PI : 0);
            }
            return Matrix.RotationY(-turn) * Matrix.RotationX(tilt);
        }

        private BitmapSource Finish(Vector4[] colors, int size)
        {
            // dark models would only be a dark spot. What is bright on them stays as it is
            List<float> bright = new List<float>();
            foreach (Vector4 color in colors)
            {
                if (color.W > 0)
                    bright.Add((color.X * 0.21f + color.Y * 0.72f + color.Z * 0.07f) / color.W);
            }
            // effects can be a few specks
            if (bright.Count < colors.Length / 500)
                return null;
            bright.Sort();
            float gain = Math.Max(1, Math.Min(3.5f, Math.Min((float)Math.Sqrt(0.14f / Math.Max(bright.Average(), 1e-4f)), 0.55f / Math.Max(bright[bright.Count * 19 / 20], 1e-4f))));

            byte[] pixels = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int at = (y * 2 * size + x) * 2;
                    Vector4 color = (colors[at] + colors[at + 1] + colors[at + size * 2] + colors[at + size * 2 + 1]) / 4;
                    if (color.W <= 0)
                        continue;
                    int to = (y * size + x) * 4;
                    for (int k = 0; k < 3; k++)
                    {
                        float value = color[2 - k] / color.W * gain;
                        // very bright parts keep some shape
                        value = value < 0.5f ? value : 1 - 0.25f / value;
                        pixels[to + k] = (byte)((value <= 0.0031308f ? value * 12.92f : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055) * color.W * 255 + 0.5);
                    }
                    pixels[to + 3] = (byte)(color.W * 255 + 0.5f);
                }
            }
            return BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, size * 4);
        }
        #endregion
    }
}
