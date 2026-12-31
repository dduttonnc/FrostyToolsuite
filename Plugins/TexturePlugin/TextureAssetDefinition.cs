using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Resources;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FrostySdk.Managers.Entries;

namespace TexturePlugin
{
    public class TextureAssetDefinition : AssetDefinition
    {
        private static ImageSource imageSource = new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyCore;component/Images/Assets/ImageFileType.png") as ImageSource;

        public TextureAssetDefinition()
        {
        }

        public override void GetSupportedExportTypes(List<AssetExportType> exportTypes)
        {
            exportTypes.Add(new AssetExportType("png", "Portable Network Graphics"));
            exportTypes.Add(new AssetExportType("tga", "Truevision TGA"));
            exportTypes.Add(new AssetExportType("hdr", "High Dynamic Range"));
            exportTypes.Add(new AssetExportType("dds", "Direct Draw Surface"));

            base.GetSupportedExportTypes(exportTypes);
        }

        public override ImageSource GetIcon()
        {
            return imageSource;
        }

        public override bool Export(EbxAssetEntry entry, string path, string filterType)
        {
            if (!base.Export(entry, path, filterType))
            {
                if (filterType == "png" || filterType == "tga" || filterType == "hdr" || filterType == "dds")
                {
                    EbxAsset asset = App.AssetManager.GetEbx(entry);
                    dynamic textureAsset = (dynamic)asset.RootObject;

                    ResAssetEntry resEntry = App.AssetManager.GetResEntry(textureAsset.Resource);
                    Texture texture = App.AssetManager.GetResAs<Texture>(resEntry);

                    TextureExporter exporter = new TextureExporter();
                    try
                    {
                        exporter.Export(texture, path, "*." + filterType);
                    }
                    catch (System.InvalidOperationException ex)
                    {
                        Frosty.Controls.FrostyMessageBox.Show(ex.Message, "Frosty Editor", System.Windows.MessageBoxButton.OK);
                        return false;
                    }
                    return true;
                }
            }

            return false;
        }

        public override BitmapSource GetPicture(AssetEntry entry, PictureOrder order)
        {
            ResAssetEntry resEntry = entry.IsModified ? null : App.AssetManager.GetResEntry(entry.Name);
            if (resEntry == null || resEntry.ResType != (uint)ResourceType.Texture && resEntry.ResType != (uint)ResourceType.DxTexture)
            {
                dynamic textureAsset = App.AssetManager.GetEbx((EbxAssetEntry)entry).RootObject;
                resEntry = App.AssetManager.GetResEntry(textureAsset.Resource);
            }
            if (resEntry == null)
                return null;
            if (!resEntry.Name.Equals(entry.Name, System.StringComparison.OrdinalIgnoreCase))
                order.Uses(resEntry);
            return new TextureExporter().MakePicture(resEntry, order);
        }

        public override bool CanCompare(AssetEntry entry) => !entry.IsAdded && !entry.IsLocked && (entry.LinkedAssets.Any(linked => linked.IsDataChanged) || App.AssetManager.GetResEntry(entry.Name)?.IsDataChanged == true);

        // [Fork] skies and shadow textures take over 1 GB each while they are converted
        private const long BigTexturePixels = 4096L * 4096L;
        private static readonly SemaphoreSlim s_bigTextureSlots = new SemaphoreSlim(2);

        // [Fork] batch export; with the alpha option on, a 2D texture whose pixels use alpha goes out as TGA
        public override BatchExportItemResult BatchExport(EbxAssetEntry entry, string basePath, BatchExportSettings settings)
        {
            string format = settings.TextureFormat;
            if (format != "png" && format != "tga" && format != "hdr" && format != "dds")
            {
                return BatchExportItemResult.NotSupported();
            }

            EbxAsset asset = App.AssetManager.GetEbx(entry);
            dynamic textureAsset = (dynamic)asset.RootObject;
            ResAssetEntry resEntry = App.AssetManager.GetResEntry(textureAsset.Resource);
            if (resEntry == null)
            {
                return BatchExportItemResult.Failed("its texture data wasn't found");
            }
            Texture texture = App.AssetManager.GetResAs<Texture>(resEntry);
            if (texture?.Data == null)
            {
                return BatchExportItemResult.Failed("its pixel data wasn't found");
            }

            long slices = texture.Type == TextureType.TT_Cube ? 6 : texture.Type == TextureType.TT_2d ? 1 : TextureExporter.SliceImages(texture);
            if ((long)texture.Width * texture.Height * slices <= BigTexturePixels)
            {
                return ConvertForBatch(entry, texture, basePath, format, settings);
            }

            s_bigTextureSlots.Wait();
            try
            {
                return settings.ShouldStop() ? BatchExportItemResult.Skipped("stopped before it was exported") : ConvertForBatch(entry, texture, basePath, format, settings);
            }
            finally
            {
                s_bigTextureSlots.Release();
            }
        }

        private static BatchExportItemResult ConvertForBatch(EbxAssetEntry entry, Texture texture, string basePath, string format, BatchExportSettings settings)
        {
            TextureExporter exporter = new TextureExporter();
            string note = "";
            if (settings.AlphaTexturesAsTga && (format == "png" || format == "hdr") && texture.Type == TextureType.TT_2d && TextureExporter.MayHaveAlpha(texture.PixelFormat))
            {
                byte[] tga = exporter.ConvertToImage(texture, ImageFormat.TGA);
                bool? usesAlpha = TextureExporter.TgaUsesAlpha(tga);
                if (tga != null && usesAlpha != false)
                {
                    string tgaPath = basePath + ".tga";
                    settings.Write(tgaPath, tga);
                    return BatchExportItemResult.Exported(new[] { tgaPath }, usesAlpha == true
                        ? "uses alpha (" + texture.PixelFormat + "), saved as TGA"
                        : "saved as TGA to be safe, couldn't read its alpha (" + texture.PixelFormat + ")");
                }
                if (tga == null)
                {
                    note = "couldn't check its alpha (" + texture.PixelFormat + ")";
                }
            }

            // written to the diagnostic log before the native converter runs, so a crash in it can be traced to the texture
            if (texture.Type != TextureType.TT_2d && format != "dds")
            {
                FrostySdk.DiagnosticLog.Detail($"Batch export: converting {entry.Name} ({texture.Type}, depth {texture.Depth}, {texture.SliceCount} slices, {texture.PixelFormat})");
                FrostySdk.DiagnosticLog.Flush();
            }

            List<string> files = new List<string>();
            foreach (KeyValuePair<string, byte[]> file in exporter.ExportToMemory(texture, basePath + "." + format, "*." + format))
            {
                settings.Write(file.Key, file.Value);
                files.Add(file.Key);
            }
            if (files.Count == 0 && format != "dds")
            {
                // the converter can't read some formats (Enlighten lighting data and the like), so those keep the game's own format
                string ddsPath = basePath + ".dds";
                foreach (KeyValuePair<string, byte[]> file in exporter.ExportToMemory(texture, ddsPath, "*.dds"))
                {
                    settings.Write(file.Key, file.Value);
                    files.Add(file.Key);
                }
                if (files.Count > 0)
                {
                    return BatchExportItemResult.ExportedAsFallback(files, "the converter can't turn " + texture.PixelFormat + " (" + texture.Type + ") into " + format.ToUpperInvariant() + ", saved as DDS");
                }
            }
            if (files.Count == 0)
            {
                return BatchExportItemResult.Failed("the converter gave back no images (" + texture.Type + ", " + texture.PixelFormat + ")");
            }
            return BatchExportItemResult.Exported(files, note);
        }

        public override BatchExportMeasure MeasureForBatchExport(EbxAssetEntry entry)
        {
            dynamic textureAsset = App.AssetManager.GetEbx(entry).RootObject;
            ResAssetEntry resEntry = App.AssetManager.GetResEntry(textureAsset.Resource);
            Texture texture = resEntry != null ? Texture.ReadHeader(App.AssetManager, resEntry) : null;
            if (texture == null)
            {
                return null;
            }

            long slices = texture.Type == TextureType.TT_Cube ? 6 : texture.Type == TextureType.TT_2d ? 1 : TextureExporter.SliceImages(texture);
            long dds = texture.ChunkSize;
            if (dds == 0)
            {
                // 3D mip sizes already cover the whole volume
                long ddsSlices = texture.Type == TextureType.TT_Cube ? 6 : texture.Type == TextureType.TT_2dArray ? texture.Depth : 1;
                for (int i = 0; i < texture.MipCount && i < texture.MipSizes.Length; i++)
                {
                    dds += texture.MipSizes[i] * ddsSlices;
                }
            }
            return new BatchExportMeasure { Pixels = (long)texture.Width * texture.Height * slices, DdsBytes = dds + 148 };
        }

        public override string[] EditorImports => new[] { "png", "tga", "hdr", "dds" };

        public override FrostyAssetEditor GetEditor(ILogger logger)
        {
            return new FrostyTextureEditor(logger);
        }
    }
}
