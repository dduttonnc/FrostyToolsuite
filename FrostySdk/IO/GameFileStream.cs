using System;
using System.IO;

namespace FrostySdk.IO
{
    // [Fork] a game file opened for reading, opened again when its drive stops answering
    public class GameFileStream : Stream
    {
        private readonly string path;
        private readonly int bufferSize;
        private long length;
        private FileStream file;

        public GameFileStream(string inPath, int inBufferSize = 4096)
        {
            path = inPath;
            bufferSize = inBufferSize;
            file = GameDrive.Retry(path, Open);
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;

        public override long Position
        {
            get => file.Position;
            set => file.Position = value;
        }

        public override int Read(byte[] array, int offset, int count)
        {
            long start = file.Position;
            try
            {
                return file.Read(array, offset, count);
            }
            catch (IOException e) when (GameDrive.ShouldRetry(e, path))
            {
                return ReadAgain(start, array, offset, count, e);
            }
        }

        private int ReadAgain(long start, byte[] array, int offset, int count, IOException error) => GameDrive.TryAgain(path, () =>
        {
            FileStream again = Open();
            again.Position = start;
            file.Dispose();
            file = again;
            return file.Read(array, offset, count);
        }, error);

        private FileStream Open()
        {
            FileStream opened = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize);
            try
            {
                length = opened.Length;
                return opened;
            }
            catch
            {
                opened.Dispose();
                throw;
            }
        }

        public override long Seek(long offset, SeekOrigin origin) => file.Seek(offset, origin);
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] array, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                file.Dispose();
            base.Dispose(disposing);
        }
    }
}
