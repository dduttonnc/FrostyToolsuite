using System;
using System.IO;

namespace FrostySdk.IO
{
    // [DAI fix] one bundle inside a superbundle file, read from disk only where the reader asks
    internal class FileWindowStream : Stream
    {
        private const int BufferSize = 4096;

        private readonly FileStream file;
        private readonly long start;
        private readonly long length;
        private readonly byte[] buffer = new byte[BufferSize];
        private long position;
        private long bufferStart;
        private int bufferLength;

        public FileWindowStream(string path, long offset, long size)
        {
            file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
            start = offset;
            length = size;
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;

        public override long Position
        {
            get => position;
            set => position = value;
        }

        public override int Read(byte[] array, int offset, int count)
        {
            if (position >= length)
                return 0;

            count = (int)Math.Min(count, length - position);
            long inBuffer = position - bufferStart;
            if (inBuffer < 0 || inBuffer + count > bufferLength)
            {
                if (count >= BufferSize)
                {
                    int read = ReadFile(array, offset, count);
                    position += read;
                    return read;
                }

                bufferStart = position;
                bufferLength = ReadFile(buffer, 0, (int)Math.Min(BufferSize, length - position));
                inBuffer = 0;
                count = Math.Min(count, bufferLength);
            }

            Buffer.BlockCopy(buffer, (int)inBuffer, array, offset, count);
            position += count;
            return count;
        }

        private int ReadFile(byte[] array, int offset, int count)
        {
            if (file.Position != start + position)
                file.Position = start + position;

            int total = 0;
            while (total < count)
            {
                int read = file.Read(array, offset + total, count - total);
                if (read == 0)
                    break;
                total += read;
            }
            return total;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            position = (origin == SeekOrigin.Begin) ? offset : (origin == SeekOrigin.Current) ? position + offset : length + offset;
            return position;
        }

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
