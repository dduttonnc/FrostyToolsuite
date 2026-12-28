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

            using (var executor = new SharpSevenZipExtractor(archiveName))
            {
                return executor.Check();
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

        // [Fork] keeps only the first bytes, enough to check a mod's header without holding all of it
        public byte[] DecompressStart(CompressedFileInfo fileInfo, int maxBytes)
        {
            using (var head = new HeadStream(maxBytes))
            using (var executor = new SharpSevenZipExtractor(archiveName))
            {
                executor.ExtractFile(FindByFilename(executor, fileInfo), head);

                return head.ToArray();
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

        private sealed class HeadStream : Stream
        {
            private readonly MemoryStream kept = new MemoryStream();
            private readonly int maxBytes;
            private long length;

            public HeadStream(int maxBytes) { this.maxBytes = maxBytes; }

            public byte[] ToArray() => kept.ToArray();

            public override void Write(byte[] buffer, int offset, int count)
            {
                int keep = (int)Math.Max(0, Math.Min(count, maxBytes - kept.Length));
                if (keep > 0)
                    kept.Write(buffer, offset, keep);
                length += count;
            }

            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => length;
            public override long Position { get => length; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => origin == SeekOrigin.Current && offset == 0 ? length : throw new NotSupportedException();
            public override void SetLength(long value) { }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                    kept.Dispose();
                base.Dispose(disposing);
            }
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
