using System;
using System.Collections.Generic;
using System.IO;
using SharpSevenZip;
using System.Linq;

namespace FrostyModManager.Compression
{
    public class SharpSevenZipDecompressor : IDecompressor
    {
        private string archiveName;

        public bool OpenArchive(string filename)
        {
            archiveName = filename;

            if (!File.Exists(archiveName))
            {
                return false;
            }

            // [Fork] only the file list: testing it all took as long as unpacking, and unpacking finds damage too
            try
            {
                using (var executor = new SharpSevenZipExtractor(archiveName))
                    return executor.ArchiveFileData != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // [Fork] all in one pass, as a solid archive is unpacked from its start for every single file
        public void DecompressFiles(ICollection<CompressedFileInfo> files, string folder, Action<int> progress)
        {
            HashSet<string> names = new HashSet<string>(files.Select(x => x.FullName));
            using (var executor = new SharpSevenZipExtractor(archiveName))
            {
                executor.PreserveDirectoryStructure = false;
                executor.Extracting += (s, e) => progress(e.PercentDone);
                executor.ExtractFiles(folder, executor.ArchiveFileData.Where(x => !x.IsDirectory && names.Contains(x.FileName.Replace('/', '\\'))).Select(x => x.Index).ToArray());
            }

            // the date it was added, not the one in the archive
            foreach (CompressedFileInfo file in files)
            {
                string path = Path.Combine(folder, file.Filename);
                File.SetCreationTime(path, DateTime.Now);
                File.SetLastWriteTime(path, DateTime.Now);
            }
        }

        // [Fork] streams to disk, so files over 2 GB fit
        public void DecompressToFile(CompressedFileInfo fileInfo, string filename)
        {
            using (var executor = new SharpSevenZipExtractor(archiveName))
            {
                string name = FindByFilename(executor, fileInfo);
                try
                {
                    using (FileStream fs = new FileStream(filename, FileMode.Create, FileAccess.Write))
                        executor.ExtractFile(name, fs);
                }
                catch
                {
                    // a cut-off mod would still pass the header check
                    File.Delete(filename);
                    throw;
                }
            }
        }

        public byte[] DecompressToMemory(CompressedFileInfo fileInfo)
        {
            using (var ms = new MemoryStream())
            using (var executor = new SharpSevenZipExtractor(archiveName))
            {
                executor.ExtractFile(FindByFilename(executor, fileInfo), ms);

                return ms.ToArray();
            }
        }

        private string FindByFilename(SharpSevenZipExtractor executor, CompressedFileInfo fileInfo)
        {
            var fileData = executor.ArchiveFileData.FirstOrDefault(x => {
                var fi = new CompressedFileInfo(x.FileName, x.Size, x.Size);

                return fi.Filename == fileInfo.Filename;
            });

            if (fileData == null)
            {
                string ext = Path.GetExtension(archiveName).Replace(".", "");
                throw new ArgumentException($"Compressed {ext} file '{fileInfo.Filename}' could not be found in archive file '{archiveName}'.");
            }

            return fileData.FileName;
        }

        // [Fork] streams to disk and matches the full path, so same-named files in different folders stay apart
        public void ExtractToFile(CompressedFileInfo fileInfo, string filename)
        {
            using (var executor = new SharpSevenZipExtractor(archiveName))
            {
                var fileData = executor.ArchiveFileData.FirstOrDefault(x => !x.IsDirectory && x.FileName.Replace('/', '\\') == fileInfo.FullName);
                if (fileData == null)
                    throw new ArgumentException($"'{fileInfo.FullName}' could not be found in archive file '{archiveName}'.");

                using (FileStream fs = new FileStream(filename, FileMode.Create, FileAccess.Write))
                    executor.ExtractFile(fileData.Index, fs);
            }
        }

        public IEnumerable<CompressedFileInfo> EnumerateFiles()
        {
            using (var executor = new SharpSevenZipExtractor(archiveName))
            {
                return executor.ArchiveFileData.Where(x => !x.IsDirectory).Select(x => new CompressedFileInfo(x.FileName, x.Size, x.Size));
            }
        }
    }
}
