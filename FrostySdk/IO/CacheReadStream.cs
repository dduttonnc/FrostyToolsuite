using System;
using System.Collections.Generic;
using System.IO;

namespace FrostySdk.IO
{
    // the cache file read in large blocks, with whole strings handed out at once
    internal class CacheReadStream : Stream
    {
        private readonly FileStream file;
        private readonly byte[] buffer = new byte[1 << 20];
        private readonly Dictionary<string, string> shared = new Dictionary<string, string>();
        private char[] chars = new char[256];
        private string lastShared;
        private long bufferStart;
        private int pos;
        private int end;

        public CacheReadStream(string path, long start = 0)
        {
            file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
            file.Position = start;
            bufferStart = start;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => file.Length;

        public override long Position
        {
            get => bufferStart + pos;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] target, int offset, int count)
        {
            int total = 0;
            while (count > 0)
            {
                if (pos == end && !Fill())
                    break;

                int available = Math.Min(count, end - pos);
                if (available <= 8)
                {
                    for (int i = 0; i < available; i++)
                        target[offset + i] = buffer[pos + i];
                }
                else
                {
                    Buffer.BlockCopy(buffer, pos, target, offset, available);
                }

                pos += available;
                offset += available;
                count -= available;
                total += available;
            }
            return total;
        }

        public string ReadNullTerminatedString()
        {
            int length = ReadChars();
            return new string(chars, 0, length);
        }

        // text that repeats from entry to entry comes back as one shared string
        public string ReadSharedString()
        {
            int length = ReadChars();
            if (lastShared != null && lastShared.Length == length)
            {
                int i = 0;
                while (i < length && lastShared[i] == chars[i])
                    i++;
                if (i == length)
                    return lastShared;
            }

            string text = new string(chars, 0, length);
            if (!shared.TryGetValue(text, out string known))
            {
                shared.Add(text, text);
                known = text;
            }

            lastShared = known;
            return known;
        }

        // the text itself, only good until the next read
        public char[] ReadChars(out int length)
        {
            length = ReadChars();
            return chars;
        }

        private int ReadChars()
        {
            int length = 0;
            while (true)
            {
                if (pos == end && !Fill())
                    break;

                byte b = buffer[pos++];
                if (b == 0)
                    break;

                if (length == chars.Length)
                    Array.Resize(ref chars, length * 2);
                chars[length++] = (char)b;
            }
            return length;
        }

        private bool Fill()
        {
            bufferStart += end;
            pos = 0;
            end = file.Read(buffer, 0, buffer.Length);
            return end > 0;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] source, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                file.Dispose();
            base.Dispose(disposing);
        }
    }
}
