using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Viewport;
using FrostySdk.Attributes;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using FrostySdk.Resources;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using D3D11 = SharpDX.Direct3D11;

namespace TexturePlugin
{
    [EbxClassMeta(EbxFieldType.Struct)]
    public class FrostyTextureSettingsItem
    {
        [IsReadOnly]
        public CString Filename { get; set; }
    }
    public enum FrostyTextureCubeFace
    {
        PositiveX,
        NegativeX,
        PositiveY,
        NegativeY,
        PositiveZ,
        NegativeZ,
    }
    [IsExpandedByDefault]
    [DisplayName("Texture Cube Face")]
    [EbxClassMeta(EbxFieldType.Struct)]
    public class FrostyTextureCubeItem : FrostyTextureSettingsItem
    {
        public FrostyTextureCubeFace Face { get; set; }
        public override string ToString()
        {
            string faceString = "";
            switch (Face)
            {
                case FrostyTextureCubeFace.PositiveX: faceString = "X+"; break;
                case FrostyTextureCubeFace.NegativeX: faceString = "X-"; break;
                case FrostyTextureCubeFace.PositiveY: faceString = "Y+"; break;
                case FrostyTextureCubeFace.NegativeY: faceString = "Y-"; break;
                case FrostyTextureCubeFace.PositiveZ: faceString = "Z+"; break;
                case FrostyTextureCubeFace.NegativeZ: faceString = "Z-"; break;
            }
            return "Cube Face (" + faceString + "): " + Filename;
        }
    }
    [IsExpandedByDefault]
    [DisplayName("Texture Array Slice")]
    [EbxClassMeta(EbxFieldType.Struct)]
    public class FrostyTextureArrayItem : FrostyTextureSettingsItem
    {
        public int Slice { get; set; }
        public override string ToString()
        {
            return "Array Slice (" + Slice + "): " + Filename;
        }
    }

    public class FrostyTextureImportSettings
    {
        [FixedSizeArray]
        [IsExpandedByDefault]
        [EbxFieldMeta(EbxFieldType.Array, arrayType: EbxFieldType.Struct)]
        public List<FrostyTextureSettingsItem> Textures { get; set; } = new List<FrostyTextureSettingsItem>();
    }

    public class TextureExporter
    {
        public void Export(Texture textureAsset, string filename, string filterType)
        {
            ExportFiles(textureAsset, filename, filterType);
        }

        // [Fork] same as Export, and lists the files written (cube and array textures write several)
        public List<string> ExportFiles(Texture textureAsset, string filename, string filterType)
        {
            List<string> written = new List<string> { filename };
            byte[] ddsData = WriteToDDS(textureAsset);

            if (filterType == "*.dds")
            {
                // just save out as plain old DDS
                using (NativeWriter writer = new NativeWriter(new FileStream(filename, FileMode.Create)))
                    writer.Write(ddsData);
            }
            else
            {
                ImageFormat format = ImageFormat.DDS;
                if (filterType == "*.png") format = ImageFormat.PNG;
                else if (filterType == "*.tga") format = ImageFormat.TGA;
                else if (filterType == "*.hdr") format = ImageFormat.HDR;

                // convert to relevant image type
                if (textureAsset.Type == TextureType.TT_2d)
                {
                    BlobData blob = new BlobData();
                    FrostyTextureEditor.ConvertDDSToImage(ddsData, ddsData.Length, format, ref blob);
                    try
                    {
                        if (!HasData(blob))
                            throw new InvalidOperationException(CantConvert(textureAsset, format));
                        using (NativeWriter writer = new NativeWriter(new FileStream(filename, FileMode.Create)))
                            writer.Write(blob.Data);
                    }
                    finally
                    {
                        FrostyTextureEditor.ReleaseBlob(blob);
                    }
                }
                else
                {
                    int numSlices = 0;
                    string[] filenames = null;

                    if (textureAsset.Type == TextureType.TT_Cube)
                    {
                        numSlices = 6;
                        filenames = new string[6] { "px", "nx", "py", "ny", "pz", "nz" };

                        FileInfo fi = new FileInfo(filename);
                        for (int i = 0; i < numSlices; i++)
                            filenames[i] = $"{fi.FullName.Replace(fi.Extension, "")}_{filenames[i]}{fi.Extension}";
                    }
                    else
                    {
                        numSlices = SliceImages(textureAsset);
                        filenames = new string[numSlices];

                        FileInfo fi = new FileInfo(filename);
                        for (int i = 0; i < numSlices; i++)
                            filenames[i] = $"{fi.FullName.Replace(fi.Extension, "")}_{i:D3}{fi.Extension}";
                    }

                    BlobData[] blobs = ConvertSlices(ddsData, format, textureAsset, numSlices);
                    written = new List<string>();
                    try
                    {
                        if (!HasData(blobs[0]))
                            throw new InvalidOperationException(CantConvert(textureAsset, format));

                        for (int i = 0; i < numSlices; i++)
                        {
                            if (!HasData(blobs[i]))
                                continue;
                            using (NativeWriter writer = new NativeWriter(new FileStream(filenames[i], FileMode.Create)))
                                writer.Write(blobs[i].Data);
                            written.Add(filenames[i]);
                        }
                    }
                    finally
                    {
                        foreach (BlobData blob in blobs)
                            FrostyTextureEditor.ReleaseBlob(blob);
                    }
                }
            }
            return written;
        }

        // [Fork] batch export: the same files ExportFiles writes, kept in memory for the writer thread
        public List<KeyValuePair<string, byte[]>> ExportToMemory(Texture textureAsset, string filename, string filterType)
        {
            List<KeyValuePair<string, byte[]>> files = new List<KeyValuePair<string, byte[]>>();
            byte[] ddsData = WriteToDDS(textureAsset);

            if (filterType == "*.dds")
            {
                files.Add(new KeyValuePair<string, byte[]>(filename, ddsData));
                return files;
            }

            ImageFormat format = ImageFormat.DDS;
            if (filterType == "*.png") format = ImageFormat.PNG;
            else if (filterType == "*.tga") format = ImageFormat.TGA;
            else if (filterType == "*.hdr") format = ImageFormat.HDR;

            if (textureAsset.Type == TextureType.TT_2d)
            {
                BlobData blob = new BlobData();
                FrostyTextureEditor.ConvertDDSToImage(ddsData, ddsData.Length, format, ref blob);
                try
                {
                    if (HasData(blob))
                        files.Add(new KeyValuePair<string, byte[]>(filename, blob.Data));
                }
                finally
                {
                    FrostyTextureEditor.ReleaseBlob(blob);
                }
                return files;
            }

            string[] filenames = SliceFileNames(textureAsset, filename);
            BlobData[] blobs = ConvertSlices(ddsData, format, textureAsset, filenames.Length);
            try
            {
                // the converter empties the first entry when it fails partway
                if (!HasData(blobs[0]))
                    return files;

                for (int i = 0; i < filenames.Length; i++)
                {
                    if (HasData(blobs[i]))
                        files.Add(new KeyValuePair<string, byte[]>(filenames[i], blobs[i].Data));
                }
            }
            finally
            {
                foreach (BlobData blob in blobs)
                    FrostyTextureEditor.ReleaseBlob(blob);
            }
            return files;
        }

        private static readonly object s_slicesLock = new object();

        // [Fork] dxtex fills one entry per DDS image (6 for a cube, the depth for 3D and arrays) whatever count it's given, so the buffer fits the most; multi-image calls run one at a time
        private static BlobData[] ConvertSlices(byte[] ddsData, ImageFormat format, Texture textureAsset, int wanted)
        {
            int images = Math.Max(Math.Max(wanted, 6), Math.Max((int)textureAsset.Depth, (int)textureAsset.SliceCount));
            BlobData[] blobs = new BlobData[images];
            lock (s_slicesLock)
                FrostyTextureEditor.ConvertDDSToImages(ddsData, ddsData.Length, format, ref blobs, images);
            return blobs;
        }

        // the converter leaves an entry empty when it fails or the DDS has fewer images
        private static bool HasData(BlobData blob) => blob.Size > 0;

        private static string CantConvert(Texture textureAsset, ImageFormat format) =>
            $"The texture converter can't turn this texture ({textureAsset.PixelFormat}) into {format}. Export it as DDS instead.";

        // same names as ExportFiles gives cube faces and array slices
        private static string[] SliceFileNames(Texture textureAsset, string filename)
        {
            FileInfo fi = new FileInfo(filename);
            string stem = fi.FullName.Replace(fi.Extension, "");
            if (textureAsset.Type == TextureType.TT_Cube)
                return new[] { "px", "nx", "py", "ny", "pz", "nz" }.Select(face => $"{stem}_{face}{fi.Extension}").ToArray();

            return Enumerable.Range(0, SliceImages(textureAsset)).Select(i => $"{stem}_{i:D3}{fi.Extension}").ToArray();
        }

        // [Fork] the DDS from WriteToDDS holds Depth images for 3D and array textures, which can be more than SliceCount
        public static int SliceImages(Texture textureAsset)
        {
            if (textureAsset.Type == TextureType.TT_3d || textureAsset.Type == TextureType.TT_2dArray)
                return Math.Max(textureAsset.Depth, textureAsset.SliceCount);
            return textureAsset.SliceCount;
        }

        // [Fork] a 2D texture as an image file in memory, or null when the converter gives nothing back
        public byte[] ConvertToImage(Texture textureAsset, ImageFormat format)
        {
            byte[] ddsData = WriteToDDS(textureAsset);
            BlobData blob = new BlobData();
            FrostyTextureEditor.ConvertDDSToImage(ddsData, ddsData.Length, format, ref blob);
            try
            {
                return blob.Data;
            }
            catch (ArgumentException)
            {
                return null;
            }
            finally
            {
                FrostyTextureEditor.ReleaseBlob(blob);
            }
        }

        // [Fork] a small picture without the alpha, which mostly isn't for see-through parts. Only the small sizes in the file are unpacked
        public BitmapSource MakePicture(ResAssetEntry entry, PictureOrder order)
        {
            int size = order.Size;
            Texture texture = Texture.ReadHeader(App.AssetManager, entry);
            ChunkAssetEntry chunk = App.AssetManager.GetChunkEntry(texture.ChunkId);
            if (chunk == null)
                return null;
            order.Uses(chunk);
            // of a volume the middle slice, of the others the first one. In the file each size has all its slices
            bool isVolume = texture.Type == TextureType.TT_3d;
            int slices = Math.Max(1, texture.Type == TextureType.TT_Cube ? 6 : texture.Type == TextureType.TT_CubeArray ? texture.Depth * texture.SliceCount : texture.Depth);

            PackedFile file = new PackedFile(chunk);
            int mip = 0, width = texture.Width, height = texture.Height;
            // the file can lack the biggest ones
            long at = 0, missing = Math.Max(0, texture.ChunkSize - file.Length);
            while (!isVolume && mip < texture.MipCount - 1 && (Math.Max(width, height) > size || at < missing))
            {
                at += texture.MipSizes[mip++] * slices;
                width = Math.Max(1, width / 2);
                height = Math.Max(1, height / 2);
            }
            at -= missing;
            int length = (int)texture.MipSizes[mip];
            if (isVolume)
            {
                length /= slices;
                at += slices / 2 * length;
            }
            if (at < 0 || at + length > file.Length)
                return null;

            byte[] pixels = new byte[length];
            Array.Copy(file.Read(at, out int start), at - start, pixels, 0, pixels.Length);
            BitmapSource image = null;
            using (Texture small = new Texture(TextureType.TT_2d, texture.PixelFormat, (ushort)width, (ushort)height))
            {
                small.SetData(pixels);
                small.CalculateMipData(1, 0, false, (uint)pixels.Length);
                small.MipSizes[0] = (uint)pixels.Length;
                small.Flags = texture.Flags;
                // a PNG has the same pixels, but takes many times as long to pack and unpack
                if (texture.PixelFormat.StartsWith("BC7") || texture.PixelFormat.StartsWith("BC1") || texture.PixelFormat.StartsWith("BC3"))
                    image = FromTga(ConvertToImage(small, ImageFormat.TGA), width, height);
                if (image == null)
                {
                    byte[] png = ConvertToImage(small, ImageFormat.PNG);
                    if (png == null)
                        return null;
                    image = BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                    image = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
                }
            }
            // without small mips it comes in full size
            double by = size / (double)Math.Max(width, height);
            if (by < 1)
            {
                image = new TransformedBitmap(image, new ScaleTransform(Math.Max(1, Math.Round(width * by)) / width, Math.Max(1, Math.Round(height * by)) / height));
                width = image.PixelWidth;
                height = image.PixelHeight;
            }
            byte[] colors = new byte[width * height * 4];
            image.CopyPixels(colors, width * 4, 0);
            // gray like in the texture view
            if (TextureUtils.IsOneChannel(texture.PixelFormat))
            {
                for (int i = 0; i < colors.Length; i += 4)
                    colors[i] = colors[i + 1] = colors[i + 2];
            }
            // the icon says more than one slice that is all dark, like the stored light of a room
            if (slices > 1 && !HasSteps(colors, 0) && !HasSteps(colors, 1) && !HasSteps(colors, 2))
                return null;
            // icons can be one color, with their shape only in the alpha
            PixelFormat format = order.WithAlpha ? PixelFormats.Bgra32 : HasSteps(colors, 0) || HasSteps(colors, 1) || HasSteps(colors, 2) || !HasSteps(colors, 3) ? PixelFormats.Bgr32 : PixelFormats.Bgra32;
            return BitmapSource.Create(width, height, 96, 96, format, null, colors, width * 4);
        }

        // null when it isn't a plain one with 32 bits, from the top down
        private static BitmapSource FromTga(byte[] tga, int width, int height)
        {
            if (tga == null || tga.Length < 18 || tga[1] != 0 || tga[2] != 2 || tga[16] != 32 || (tga[17] & 0x30) != 0x20 || (tga[12] | tga[13] << 8) != width || (tga[14] | tga[15] << 8) != height)
                return null;
            int start = 18 + tga[0], length = width * height * 4;
            if (tga.Length < start + length)
                return null;
            byte[] colors = new byte[length];
            Buffer.BlockCopy(tga, start, colors, 0, length);
            return BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, colors, width * 4);
        }

        private static bool HasSteps(byte[] colors, int channel)
        {
            byte least = 255, most = 0;
            for (int i = channel; i < colors.Length; i += 4)
            {
                least = Math.Min(least, colors[i]);
                most = Math.Max(most, colors[i]);
            }
            return most - least > 16;
        }

        private static readonly HashSet<string> s_noAlphaFormats = new HashSet<string>
        {
            "BC1_SRGB", "BC1_UNORM", "NormalDXT1", "NormalDXN", "BC4_UNORM", "BC5_UNORM", "BC6U_FLOAT", "BC6S_FLOAT", "R16_UNORM",
            "R8_UNORM", "R9G9B9E5F", "R9G9B9E5_FLOAT", "L8", "L16"
        };

        // [Fork] pixel formats with no alpha channel at all
        public static bool MayHaveAlpha(string pixelFormat) => !s_noAlphaFormats.Contains(pixelFormat);

        // [Fork] true when any pixel of a TGA file is less than fully opaque, null when the layout isn't one this reads
        public static bool? TgaUsesAlpha(byte[] tga)
        {
            if (tga == null || tga.Length < 18)
                return null;

            int idLength = tga[0];
            int colorMapType = tga[1];
            int imageType = tga[2];
            int colorMapLength = tga[5] | (tga[6] << 8);
            int colorMapEntryBits = tga[7];
            int width = tga[12] | (tga[13] << 8);
            int height = tga[14] | (tga[15] << 8);
            int bits = tga[16];
            int alphaBits = tga[17] & 0x0F;

            bool rle = imageType == 10 || imageType == 11;
            int baseType = rle ? imageType - 8 : imageType;
            if (colorMapType != 0 || (baseType != 2 && baseType != 3))
                return null;
            if (bits == 24 || (baseType == 3 && bits == 8) || (bits == 16 && alphaBits == 0))
                return false;
            if (bits != 32 && !(bits == 16 && baseType == 2))
                return null;

            int bpp = bits / 8;
            long pixels = (long)width * height;
            int pos = 18 + idLength + colorMapLength * ((colorMapEntryBits + 7) / 8);

            long done = 0;
            while (done < pixels)
            {
                int count = 1;
                bool repeat = false;
                if (rle)
                {
                    if (pos >= tga.Length)
                        return null;
                    count = (tga[pos] & 0x7F) + 1;
                    repeat = (tga[pos] & 0x80) != 0;
                    pos++;
                }

                int stored = repeat ? 1 : count;
                if (pos + (long)stored * bpp > tga.Length)
                    return null;

                for (int i = 0; i < stored; i++)
                {
                    bool opaque = bits == 32 ? tga[pos + 3] == 0xFF : (tga[pos + 1] & 0x80) != 0;
                    if (!opaque)
                        return true;
                    pos += bpp;
                }
                done += count;
            }
            return false;
        }

        private byte[] WriteToDDS(Texture textureAsset)
        {
            TextureUtils.DDSHeader header = new TextureUtils.DDSHeader
            {
                dwHeight = textureAsset.Height,
                dwWidth = textureAsset.Width,
                dwPitchOrLinearSize = (int)textureAsset.MipSizes[0],
                dwMipMapCount = textureAsset.MipCount
            };

            if (textureAsset.MipCount > 1)
            {
                header.dwFlags |= TextureUtils.DDSFlags.MipMapCount;
                header.dwCaps |= TextureUtils.DDSCaps.MipMap | TextureUtils.DDSCaps.Complex;
            }

            switch (textureAsset.Type)
            {
                case TextureType.TT_2d:
                    header.ExtendedHeader.resourceDimension = D3D11.ResourceDimension.Texture2D;
                    header.ExtendedHeader.arraySize = 1;
                    break;
                case TextureType.TT_2dArray:
                    header.ExtendedHeader.resourceDimension = D3D11.ResourceDimension.Texture2D;
                    header.ExtendedHeader.arraySize = textureAsset.Depth;
                    break;
                case TextureType.TT_Cube:
                    header.dwCaps2 = TextureUtils.DDSCaps2.CubeMap | TextureUtils.DDSCaps2.CubeMapAllFaces;
                    header.ExtendedHeader.resourceDimension = D3D11.ResourceDimension.Texture2D;
                    header.ExtendedHeader.arraySize = 1;
                    header.ExtendedHeader.miscFlag = 4;
                    break;
                case TextureType.TT_3d:
                    header.dwFlags |= TextureUtils.DDSFlags.Depth;
                    header.dwCaps2 |= TextureUtils.DDSCaps2.Volume;
                    header.dwDepth = textureAsset.Depth;
                    header.ExtendedHeader.resourceDimension = D3D11.ResourceDimension.Texture3D;
                    header.ExtendedHeader.arraySize = 1;
                    break;
            }

            // handle DAI old legacy SRGB flag
            string pixelFormat = textureAsset.PixelFormat;
            if (pixelFormat.StartsWith("BC") && textureAsset.Flags.HasFlag(TextureFlags.SrgbGamma))
                pixelFormat = pixelFormat.Replace("UNORM", "SRGB");

            switch (pixelFormat)
            {
                //case "DXT1": header.ddspf.dwFourCC = 0x31545844; break;
                case "NormalDXT1": header.ddspf.dwFourCC = 0x31545844; break;
                case "NormalDXN": header.ddspf.dwFourCC = 0x32495441; break;
                //case "DXT1A": header.ddspf.dwFourCC = 0x31545844; break;
                case "BC1A_SRGB": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC1_UNorm_SRgb; break;
                case "BC1A_UNORM": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC1_UNorm; break;
                case "BC1_SRGB": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC1_UNorm_SRgb; break;
                case "BC1_UNORM": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC1_UNorm; break;
                //case "DXT3": header.ddspf.dwFourCC = 0x33545844; break;
                case "BC2_SRGB": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC2_UNorm_SRgb; break;
                case "BC2_UNORM": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC2_UNorm; break;
                case "BC3_SRGB": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC3_UNorm_SRgb; break;
                case "BC3A_SRGB": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC3_UNorm_SRgb; break;
                case "BC3_UNORM": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC3_UNorm; break;
                case "BC3A_UNORM": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC3_UNorm; break;
                case "BC4_UNORM": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC4_UNorm; break;
                //case "DXT5": header.ddspf.dwFourCC = 0x35545844; break;
                //case "DXT5A": header.ddspf.dwFourCC = 0x31495441; break;
                case "BC5_UNORM": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC5_UNorm; break;
                case "BC6U_FLOAT": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC6H_Uf16; break;
                case "BC7": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC7_UNorm; break;
                case "BC7_SRGB": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC7_UNorm_SRgb; break;
                case "BC7_UNORM": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.BC7_UNorm; break;
                case "R8_UNORM": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R8_UNorm; break;
                case "R16G16B16A16_FLOAT": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R16G16B16A16_Float; break;
                case "ARGB32F": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R32G32B32A32_Float; break;
                case "R32G32B32A32_FLOAT": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R32G32B32A32_Float; break;
                case "R9G9B9E5F": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R9G9B9E5_Sharedexp; break;
                case "R9G9B9E5_FLOAT": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R9G9B9E5_Sharedexp; break;
                case "R8G8B8A8_UNORM": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R8G8B8A8_UNorm; break;
                case "R8G8B8A8_SRGB": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R8G8B8A8_UNorm_SRgb; break;
                case "R10G10B10A2_UNORM": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R10G10B10A2_UNorm; break;
                case "L8": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R8_UNorm; break;
                case "L16": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R16_UNorm; break;
                case "D16_UNORM": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R16_UNorm; break;
                case "ARGB8888": header.HasExtendedHeader = true; header.ExtendedHeader.dxgiFormat = SharpDX.DXGI.Format.R8G8B8A8_UNorm; break;
                default:
                    header.ExtendedHeader.dxgiFormat = TextureUtils.ToFileFormat(textureAsset.PixelFormat);
                    header.HasExtendedHeader = header.ExtendedHeader.dxgiFormat != SharpDX.DXGI.Format.Unknown;
                    break;
            }

            if (header.HasExtendedHeader)
            {
                header.ddspf.dwFourCC = 0x30315844;
            }

            MemoryStream srcStream = textureAsset.Data as MemoryStream;
            srcStream.Position = 0;

            byte[] buf = null;
            using (NativeWriter writer = new NativeWriter(new MemoryStream()))
            {
                header.Write(writer);

                if (textureAsset.Type == TextureType.TT_Cube || textureAsset.Type == TextureType.TT_2dArray)
                {
                    int sliceCount = 6;
                    if (textureAsset.Type == TextureType.TT_2dArray)
                        sliceCount = textureAsset.Depth;

                    // Need to rejig order of faces and mips
                    uint[] mipOffsets = new uint[textureAsset.MipCount];
                    for (int i = 0; i < textureAsset.MipCount - 1; i++)
                        mipOffsets[i + 1] = mipOffsets[i] + (uint)(textureAsset.MipSizes[i] * sliceCount);

                    byte[] tmpBuf = new byte[textureAsset.MipSizes[0]];

                    for (int slice = 0; slice < sliceCount; slice++)
                    {
                        for (int mip = 0; mip < textureAsset.MipCount; mip++)
                        {
                            int mipSize = (int)textureAsset.MipSizes[mip];

                            srcStream.Position = mipOffsets[mip] + (mipSize * slice);
                            srcStream.Read(tmpBuf, 0, mipSize);
                            writer.Write(tmpBuf, 0, mipSize);
                        }
                    }
                }
                else
                {
                    // 2d/3d/1d/etc.
                    writer.Write(srcStream.ToArray());
                }

                buf = ((MemoryStream)writer.BaseStream).GetBuffer();
            }

            return buf;
        }
    }
}
