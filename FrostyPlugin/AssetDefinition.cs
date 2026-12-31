using Frosty.Controls;
using Frosty.Core.Attributes;
using Frosty.Core.Controls;
using Frosty.Core.Managers;
using FrostySdk;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FrostySdk.Managers.Entries;
using FrostySdk.Ebx;

namespace Frosty.Core
{
    /// <summary>
    /// Represents an extension and description pair that is combined to make a valid export filter
    /// </summary>
    public struct AssetExportType
    {
        /// <summary>
        /// Gets the extension.
        /// </summary>
        /// <returns>The extension.</returns>
        public string Extension { get; private set; }

        /// <summary>
        /// Gets the description.
        /// </summary>
        /// <returns>The description.</returns>
        public string Description { get; private set; }

        /// <summary>
        /// Gets a valid filter string using the combination of the description and extension variables
        /// </summary>
        /// <returns>A valid filter string</returns>
        public string FilterString => Description + " (*." + Extension + ")|*." + Extension;

        /// <summary>
        /// Initializes a new instance of the <see cref="AssetExportType"/> struct with the extension and description.
        /// </summary>
        public AssetExportType(string ext, string desc)
        {
            Extension = ext;
            Description = desc;
        }
    }

    /// <summary>
    /// Represents an extension and description pair that is combined to make a valid import filter
    /// </summary>
    public struct AssetImportType
    {
        /// <summary>
        /// Gets the extension.
        /// </summary>
        /// <returns>The extension.</returns>
        public string Extension { get; private set; }

        /// <summary>
        /// Gets the description.
        /// </summary>
        /// <returns>The description.</returns>
        public string Description { get; private set; }

        /// <summary>
        /// Gets a valid filter string using the combination of the description and extension variables
        /// </summary>
        /// <returns>A valid filter string</returns>
        public string FilterString => Description + " (*." + Extension + ")|*." + Extension;

        /// <summary>
        /// Initializes a new instance of the <see cref="AssetImportType"/> struct with the extension and description.
        /// </summary>
        public AssetImportType(string ext, string desc)
        {
            Extension = ext;
            Description = desc;
        }
    }

    /// <summary>
    /// Describes editor related functionality for a specified asset type. Classes that derive from this class
    /// can set the icon that will be used, override the existing editor and define import/export methods, used in conjunction with the
    /// <see cref="RegisterAssetDefinitionAttribute"/> class to register asset types to specific <see cref="AssetDefinition"/> derivatives.
    /// </summary>
    public class AssetDefinition
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="AssetDefinition"/> class.
        /// </summary>
        public AssetDefinition()
        {
        }

        /// <summary>
        /// When implemented in a derived class, allows the asset definition to provide a list of valid types for exporting an asset.
        /// </summary>
        /// <param name="exportTypes">A list of <see cref="AssetExportType"/> to be populated.</param>
        public virtual void GetSupportedExportTypes(List<AssetExportType> exportTypes)
        {
            exportTypes.Add(new AssetExportType("bin", "Binary File"));
            exportTypes.Add(new AssetExportType("xml", "XML File"));
            exportTypes.Add(new AssetExportType("yaml", "YAML File"));
        }

        /// <summary>
        /// When impemented in a derived class, allows the asset definition to provide a list of valid types for importing an asset.
        /// </summary>
        /// <param name="importTypes">A list of <see cref="AssetImportType"/> to be populated.</param>
        public virtual void GetSupportedImportTypes(List<AssetImportType> importTypes)
        {
            importTypes.Add(new AssetImportType("bin", "Binary File (Data Only)"));
            importTypes.Add(new AssetImportType("bin", "Binary File"));
            // [Fork] reads back what Export > XML File writes
            importTypes.Add(new AssetImportType("xml", "XML File (from Export)"));
        }

        // [Fork] the files that the Import button of the asset's own editor takes, for dropping one on the asset
        public virtual string[] EditorImports => new string[0];

        /// <summary>
        /// When implemented in a derived class, returns a custom editor that is used to edit the asset defined by the asset definition. Must inherit from <see cref="FrostyAssetEditor"/>.
        /// </summary>
        /// <param name="logger">An <see cref="ILogger"/> that represents the logging interface to use.</param>
        /// <returns>A custom editor that is used to edit the asset defined by the asset definition. Must inherit from <see cref="FrostyAssetEditor"/>.</returns>
        public virtual FrostyAssetEditor GetEditor(ILogger logger)
        {
            return null;
        }

        /// <summary>
        /// When implemented in a derived class, returns an <see cref="ImageSource"/> that represents a generic icon for this asset type
        /// </summary>
        /// <returns>An <see cref="ImageSource"/> that represents a generic icon for this asset type</returns>
        public virtual ImageSource GetIcon()
        {
            return null;
        }

        /// <summary>
        /// When implemented in a derived class, returns an <see cref="ImageSource"/> that represents an icon for the specified asset, the width and height parameters define a best size to use
        /// for the resulting icon (However these values can be PositiveInfinity meaning no size information available).
        /// </summary>
        /// <param name="entry">The <see cref="AssetEntry"/> this icon will represent.</param>
        /// <param name="width">A double representing the estimated width to use (can be PositiveInfinity).</param>
        /// <param name="height">A double representing the estimated height to use (can be PositiveInfinity).</param>
        /// <returns>An <see cref="ImageSource"/> that represents an icon for the specified asset.</returns>
        public virtual ImageSource GetIcon(AssetEntry entry, double width = double.PositiveInfinity, double height = double.PositiveInfinity)
        {
            return GetIcon();
        }

        // [Fork] a small picture of the asset itself for the tiles of the Content Browser. Called on another thread, null for none
        public virtual BitmapSource GetPicture(AssetEntry entry, PictureOrder order) => null;

        // [Fork] above 0 for pictures that take a while. They are kept on disk until the plugin returns another number, since it draws them in another way
        public virtual int PictureVersion => 0;

        // [Fork] 0 while what the picture shows is as the game has it, for changes in assets that only the plugin knows. Asked at every drawing
        public virtual int GetPictureState(AssetEntry entry) => 0;

        // [Fork] true when the editor can show the game's version next to this changed asset. Called on another thread
        public virtual bool CanCompare(AssetEntry entry) => false;

        /// <summary>
        /// When implemented in a derived class, performs the actual export of the asset, providing the filter type and path to export to.
        /// </summary>
        /// <param name="entry">The <see cref="AssetEntry"/> to export.</param>
        /// <param name="path">A string representing the path and filename to export to.</param>
        /// <param name="filterType">A string representing the chosen filter type to export as.</param>
        /// <returns>True if export was successful, False otherwise.</returns>
        public virtual bool Export(EbxAssetEntry entry, string path, string filterType)
        {
            if (filterType == "xml")
            {
                ExportToXml(entry, path);
                return true;
            }

            if (filterType == "yaml")
            {
                ExportToYaml(entry, path);
                return true;
            }

            if (filterType == "bin")
            {
                return ExportToBin(entry, path);
            }
            return false;
        }

        // [Fork] batch export: no windows, basePath has no extension, the result lists every file written
        public virtual BatchExportItemResult BatchExport(EbxAssetEntry entry, string basePath, BatchExportSettings settings)
        {
            return BatchExportItemResult.NotSupported();
        }

        // [Fork] batch export of the asset's own data, which works for every type
        public BatchExportItemResult BatchExportEbx(EbxAssetEntry entry, string basePath, BatchExportSettings settings)
        {
            string path = basePath + "." + settings.EbxFormat;
            string note = "";
            byte[] data;
            if (settings.EbxFormat == "bin")
            {
                if (App.PluginManager.GetCustomHandler(entry.Type) != null)
                    return BatchExportItemResult.Skipped("this type can't be saved as BIN, only as XML or YAML");

                data = EbxToBin(entry, out string problem);
                if (data == null)
                    return BatchExportItemResult.Failed(problem);
            }
            else
            {
                EbxAsset asset = App.AssetManager.GetEbx(entry);
                if (asset == null)
                    return BatchExportItemResult.Failed("its data wasn't found");
                if (asset.HasReadErrors)
                    note = "not read completely (" + asset.ReadErrors[0].TrimEnd('.') + ")";
                data = EbxToText(asset, settings.EbxFormat);
            }

            settings.Write(path, data);
            return BatchExportItemResult.Exported(new[] { path }, note);
        }

        // [Fork] the asset as XML or YAML, the same text a single export writes
        public static byte[] EbxToText(EbxAsset asset, string format)
        {
            int tabSize = Config.Get<int>("ExportTabSize", 2);
            bool exportOffsets = Config.Get<bool>("ExportWithOffsets", false);
            using (MemoryStream stream = new MemoryStream())
            {
                if (format == "yaml")
                {
                    using (EbxYamlWriter writer = new EbxYamlWriter(asset, stream, App.AssetManager, tabSize, exportOffsets, true))
                        writer.WriteObjects();
                }
                else
                {
                    using (EbxXmlWriter writer = new EbxXmlWriter(asset, stream, App.AssetManager, tabSize, exportOffsets, true))
                        writer.WriteObjects();
                }
                return stream.ToArray();
            }
        }

        // [Fork] sizes for the batch export estimate, read without loading the asset's big data; null when unknown
        public virtual BatchExportMeasure MeasureForBatchExport(EbxAssetEntry entry)
        {
            return null;
        }

        /// <summary>
        /// When implemented in a derived class, performs the actual import of the asset, providing the filter type and path to import from.
        /// </summary>
        /// <param name="entry">The <see cref="AssetEntry"/> to import the data to.</param>
        /// <param name="path">A string representing the path and filename to import from.</param>
        /// <param name="filterType">The chosen <see cref="AssetImportType"/> to import as.</param>
        /// <returns>True if import was successful, False otherwise.</returns>
        public virtual bool Import(EbxAssetEntry entry, string path, AssetImportType filterType)
        {
            if (filterType.Extension == "bin")
            {
                return ImportFromBin(entry, path, filterType.Description.Contains("Data Only"));
            }
            if (filterType.Extension == "xml")
            {
                return ImportFromXml(entry, path);
            }
            return false;
        }

        // exports the asset to xml
        private void ExportToXml(EbxAssetEntry entry, string path)
        {
            EbxAsset asset = App.AssetManager.GetEbx(entry) ?? throw new InvalidDataException("Its data was not found");
            int tabSize = Config.Get<int>("ExportTabSize", 2);
            bool exportOffsets = Config.Get<bool>("ExportWithOffsets", false);
            using (EbxXmlWriter writer = new EbxXmlWriter(asset, new FileStream(path, FileMode.Create), App.AssetManager, tabSize, exportOffsets))
                writer.WriteObjects();
        }

        // exports the asset to yaml
        private void ExportToYaml(EbxAssetEntry entry, string path)
        {
            EbxAsset asset = App.AssetManager.GetEbx(entry) ?? throw new InvalidDataException("Its data was not found");
            int tabSize = Config.Get<int>("ExportTabSize", 2);
            bool exportOffsets = Config.Get<bool>("ExportWithOffsets", false);
            using (EbxYamlWriter writer = new EbxYamlWriter(asset, new FileStream(path, FileMode.Create), App.AssetManager, tabSize, exportOffsets))
                writer.WriteObjects();
        }

        // exports the asset as raw ebx
        private bool ExportToBin(EbxAssetEntry entry, string path)
        {
            if (App.PluginManager.GetCustomHandler(entry.Type) != null)
            {
                App.Logger.LogError("Cannot Export asset with handler to .bin");
                return false;
            }

            byte[] data = EbxToBin(entry, out string problem);
            if (data == null)
            {
                App.Logger.LogError("{0} can't be exported to .bin: {1}", entry.Name, problem);
                return false;
            }
            File.WriteAllBytes(path, data);
            return true;
        }

        // [Fork] the asset as raw ebx with any edits in it; null and the reason when that isn't possible
        private static byte[] EbxToBin(EbxAssetEntry entry, out string problem)
        {
            problem = null;
            if (ProfilesLibrary.EnableExecution && entry.HasModifiedData)
            {
                EbxWriteFlags flags = EbxWriteFlags.None;
                if (ProfilesLibrary.EbxVersion == 6)
                {
                    flags |= EbxWriteFlags.DoNotSort;
                }

                EbxAsset ebx = App.AssetManager.GetEbx(entry);
                if (ebx.HasReadErrors)
                {
                    problem = "it was not read completely (" + ebx.ReadErrors[0].TrimEnd('.') + ")";
                    return null;
                }

                using (EbxBaseWriter writer = EbxBaseWriter.CreateWriter(new MemoryStream(), flags))
                {
                    writer.WriteAsset(ebx, App.AssetManager.GetAsset(entry));
                    return writer.ToByteArray();
                }
            }

            // [Fork] GetEbxStream fails on an asset that only counts as modified because of a linked one
            Stream asset = entry.HasModifiedData ? App.AssetManager.GetEbxStream(entry) : App.AssetManager.GetAsset(entry);
            if (asset == null)
            {
                problem = "its data wasn't found";
                return null;
            }
            return NativeReader.ReadInStream(asset);
        }

        // [Fork] imports an XML export, changing only the values that differ
        private bool ImportFromXml(EbxAssetEntry entry, string path)
        {
            if (App.PluginManager.GetCustomHandler(entry.Type) != null)
            {
                App.Logger.LogError("Cannot Import .xml into asset with handler");
                return false;
            }

            byte[] xml;
            try
            {
                xml = File.ReadAllBytes(path);
            }
            catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
            {
                App.Logger.LogError("Couldn't read {0}: {1}", path, ex.Message);
                return false;
            }

            // [Fork] an asset already changed in this project is changed in place; otherwise a fresh copy is changed and kept only if it all worked
            bool wasModified = entry.ModifiedEntry?.DataObject is EbxAsset;
            EbxAsset asset = App.AssetManager.GetEbx(entry);
            if (asset == null)
            {
                App.Logger.LogError("XML import: couldn't load {0} from the game, nothing was changed.", entry.Name);
                return false;
            }
            EbxXmlReader reader = new EbxXmlReader(App.AssetManager);
            try
            {
                using (MemoryStream ms = new MemoryStream(xml))
                    reader.Apply(asset, ms);

                if (reader.ChangedValues == 0 && reader.AddedObjects == 0)
                {
                    App.Logger.Log("XML import: {0} already matches the file, nothing to change", entry.Name);
                    return false;
                }

                // same clean-up an edit in the Editor does: drops objects nothing points at, recounts dependencies
                asset.Update();
                ProjectHistory.Name("Import into {0}");
                App.AssetManager.ModifyEbx(entry.Name, asset);
            }
            catch (InvalidDataException ex)
            {
                App.Logger.LogError("XML import into {0} stopped, nothing was changed. {1}", entry.Name, ex.Message);
                FrostyMessageBox.Show("Nothing was imported.\n\n" + ex.Message, "Import XML");
                return false;
            }
            catch (System.Exception ex)
            {
                string state = wasModified ? "The asset may be partly changed: check it, or right-click it and Revert." : "Nothing was changed.";
                App.Logger.LogError("XML import into {0} failed: {1} {2}", entry.Name, ex.Message, state);
                FrostyMessageBox.Show("The import failed: " + ex.Message + "\n\n" + state, "Import XML");
                return false;
            }

            App.Logger.Log("XML import: {0} values changed, {1} objects added", reader.ChangedValues, reader.AddedObjects);
            return true;
        }

        // imports the asset from a raw ebx bin
        private bool ImportFromBin(EbxAssetEntry entry, string path, bool dataOnly = true)
        {
            if (App.PluginManager.GetCustomHandler(entry.Type) != null)
            {
                App.Logger.LogError("Cannot Import .bin into asset with handler");
                return false;
            }
            
            try
            {
                byte[] data = File.ReadAllBytes(path);
                // [Editor fix] the readers don't notice that the end is missing, or never finish; the header has the full size
                uint magic = data.Length < 12 ? 0 : System.BitConverter.ToUInt32(data, 0);
                long size = 0;
                if (magic == 0x46464952)
                    size = 8L + System.BitConverter.ToUInt32(data, 4);
                else if (magic == 0x0FB2D1CE || magic == 0x0FB4D1CE)
                    size = (long)System.BitConverter.ToUInt32(data, 4) + System.BitConverter.ToUInt32(data, 8);
                if (size > data.Length)
                    throw new InvalidDataException("The end of the file is missing.");

                using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystemManager, true))
                {
                    // [Editor fix] any file was taken, and the asset could then not be opened or saved anymore
                    EbxAsset newAsset = reader.ReadAsset<EbxAsset>();
                    if (!newAsset.IsValid)
                        throw new InvalidDataException("The file is not a binary ebx file.");
                    if (newAsset.HasReadErrors)
                        throw new InvalidDataException("The file could not be read completely (" + newAsset.ReadErrors[0].TrimEnd('.') + ").");
                    System.Type wanted = TypeLibrary.GetType(entry.Type);
                    System.Type found = newAsset.RootObject.GetType();
                    if (wanted != null && found.Name != wanted.Name
                        && FrostyMessageBox.Show(string.Format("The file is of type {0}, but {1} is of type {2}. Import it anyway?", found.Name, entry.Filename, wanted.Name), "Import", System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes)
                        return false;

                    if (dataOnly)
                    {
                        // use guids from original asset
                        EbxAsset origAsset = App.AssetManager.GetEbx(entry);
                        dynamic rootObj = newAsset.RootObject;
                        newAsset.SetFileGuid(origAsset.FileGuid);
                        rootObj.SetInstanceGuid(new AssetClassGuid(origAsset.RootInstanceGuid, -1));
                    }
                    ProjectHistory.Name("Import into {0}");
                    App.AssetManager.ModifyEbx(entry.Name, newAsset);
                }
            }
            catch (System.Exception ex)
            {
                string reason = (ex is InvalidDataException) ? ex.Message : "The file could not be read: " + ex.Message;
                App.Logger.LogError("Binary import into {0} stopped, nothing was changed. {1}", entry.Name, reason);
                FrostyMessageBox.Show("Nothing was imported.\n\n" + reason, "Import Binary");
                return false;
            }
            return true;
        }
    }
}
