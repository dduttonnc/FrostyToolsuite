using FrostySdk;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Frosty.Core.Controls
{
    // [Fork] keeps the pictures that take a while, one file for each game
    internal static class PictureFile
    {
        private const uint Mark = 0x31504654;
        private const int HeadSize = 28;
        private const long MostBytes = 1L << 30;

        private struct Place
        {
            public long At;
            public int Length, Version;
            public uint Check;
        }

        private static readonly Dictionary<Guid, Place> places = new Dictionary<Guid, Place>();
        private static FileStream file;
        private static bool isOpen;

        // null when it isn't there. Sources gets the assets it was made of
        public static BitmapSource Read(Guid id, int version, int size, out Guid[] sources)
        {
            try
            {
                return ReadPlace(id, version, size, out sources);
            }
            catch (Exception e)
            {
                DiagnosticLog.Detail($"A kept picture can't be read: {e.Message}");
                lock (places)
                    places.Remove(id);
                sources = null;
                return null;
            }
        }

        private static BitmapSource ReadPlace(Guid id, int version, int size, out Guid[] sources)
        {
            sources = null;
            byte[] data;
            lock (places)
            {
                Open();
                if (file == null || !places.TryGetValue(id, out Place place) || place.Version != version)
                    return null;
                data = new byte[place.Length];
                file.Position = place.At;
                if (file.Read(data, 0, data.Length) != data.Length || CheckOf(data) != place.Check)
                {
                    places.Remove(id);
                    return null;
                }
            }

            using (BinaryReader reader = new BinaryReader(new MemoryStream(data)))
            {
                sources = Enumerable.Range(0, reader.ReadUInt16()).Select(i => new Guid(reader.ReadBytes(16))).ToArray();
                BitmapSource image = BitmapFrame.Create(new MemoryStream(reader.ReadBytes(reader.ReadInt32())), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                image = new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0);
                int width = image.PixelWidth, height = image.PixelHeight;
                byte[] colors = new byte[width * height * 4];
                image.CopyPixels(colors, width * 4, 0);
                using (DeflateStream shape = new DeflateStream(reader.BaseStream, CompressionMode.Decompress))
                {
                    byte[] row = new byte[width];
                    for (int i = 0; i < colors.Length; i += width * 4)
                    {
                        for (int got = 0, more; got < width; got += more)
                        {
                            if ((more = shape.Read(row, got, width - got)) == 0)
                                throw new InvalidDataException("the picture is cut off");
                        }
                        for (int x = 0; x < width; x++)
                        {
                            int at = i + x * 4;
                            colors[at] = Math.Min(colors[at], row[x]);
                            colors[at + 1] = Math.Min(colors[at + 1], row[x]);
                            colors[at + 2] = Math.Min(colors[at + 2], row[x]);
                            colors[at + 3] = row[x];
                        }
                    }
                }
                return Shrink(BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, colors, width * 4), size);
            }
        }

        public static void Write(Guid id, int version, BitmapSource picture, IEnumerable<Guid> sources)
        {
            int width = picture.PixelWidth, height = picture.PixelHeight;
            byte[] colors = new byte[width * height * 4], shape = new byte[width * height];
            new FormatConvertedBitmap(picture, PixelFormats.Pbgra32, null, 0).CopyPixels(colors, width * 4, 0);
            for (int i = 0; i < shape.Length; i++)
                shape[i] = colors[i * 4 + 3];

            // a JPG has no alpha. With both on their own it's a fifth of a PNG
            MemoryStream image = new MemoryStream();
            JpegBitmapEncoder encoder = new JpegBitmapEncoder { QualityLevel = 88 };
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, colors, width * 4)));
            encoder.Save(image);

            MemoryStream data = new MemoryStream();
            BinaryWriter writer = new BinaryWriter(data);
            List<Guid> all = sources.Distinct().ToList();
            writer.Write((ushort)all.Count);
            all.ForEach(s => writer.Write(s.ToByteArray()));
            writer.Write((int)image.Length);
            writer.Write(image.ToArray());
            writer.Flush();
            using (DeflateStream packed = new DeflateStream(data, CompressionLevel.Optimal, true))
                packed.Write(shape, 0, shape.Length);

            lock (places)
            {
                Open();
                if (file == null || !file.CanWrite || file.Length > MostBytes)
                    return;
                byte[] bytes = data.ToArray();
                Place place = new Place { At = file.Length + HeadSize, Length = bytes.Length, Version = version, Check = CheckOf(bytes) };
                MemoryStream record = new MemoryStream();
                writer = new BinaryWriter(record);
                writer.Write(id.ToByteArray());
                writer.Write(version);
                writer.Write(place.Length);
                writer.Write(place.Check);
                writer.Write(bytes);
                file.Position = file.Length;
                file.Write(record.GetBuffer(), 0, (int)record.Length);
                file.Flush();
                places[id] = place;
            }
        }

        public static BitmapSource Shrink(BitmapSource picture, int size)
        {
            while (Math.Max(picture.PixelWidth, picture.PixelHeight) >= size * 2)
                picture = Halve(picture);
            double by = size / (double)Math.Max(picture.PixelWidth, picture.PixelHeight);
            return by < 1 ? new CachedBitmap(new TransformedBitmap(picture, new ScaleTransform(by, by)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad) : picture;
        }

        private static BitmapSource Halve(BitmapSource picture)
        {
            int width = picture.PixelWidth, height = picture.PixelHeight, w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
            byte[] colors = new byte[width * height * 4], smaller = new byte[w * h * 4];
            new FormatConvertedBitmap(picture, PixelFormats.Pbgra32, null, 0).CopyPixels(colors, width * 4, 0);
            for (int y = 0; y < h; y++)
            {
                int above = Math.Min(y * 2, height - 1) * width * 4, below = Math.Min(y * 2 + 1, height - 1) * width * 4;
                for (int x = 0; x < w * 4; x++)
                {
                    int left = Math.Min(x / 4 * 2, width - 1) * 4 + x % 4, right = Math.Min(x / 4 * 2 + 1, width - 1) * 4 + x % 4;
                    smaller[y * w * 4 + x] = (byte)((colors[above + left] + colors[above + right] + colors[below + left] + colors[below + right] + 2) / 4);
                }
            }
            return BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, smaller, w * 4);
        }

        private static void Open()
        {
            if (isOpen)
                return;
            isOpen = true;
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Caches", ProfilesLibrary.CacheName + "_pictures.dat");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // another Editor in this folder writes it
                try
                {
                    file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                }
                catch (Exception e2) when (e2 is IOException || e2 is UnauthorizedAccessException)
                {
                    return;
                }
            }

            BinaryReader reader = new BinaryReader(file);
            uint game = App.FileSystemManager.Head;
            // a game update can change what is in it, and a full one starts over
            if (file.Length < 8 || file.Length > MostBytes || reader.ReadUInt32() != Mark || reader.ReadUInt32() != game)
            {
                if (!file.CanWrite)
                {
                    file.Dispose();
                    file = null;
                    return;
                }
                file.SetLength(0);
                BinaryWriter writer = new BinaryWriter(file);
                writer.Write(Mark);
                writer.Write(game);
                writer.Flush();
            }

            long at = 8;
            while (at + HeadSize <= file.Length)
            {
                file.Position = at;
                Guid id = new Guid(reader.ReadBytes(16));
                Place place = new Place { Version = reader.ReadInt32(), Length = reader.ReadInt32(), Check = reader.ReadUInt32(), At = at + HeadSize };
                if (place.Length <= 0 || place.At + place.Length > file.Length)
                    break;
                places[id] = place;
                at = place.At + place.Length;
            }
            // what was cut off when the Editor was ended while it wrote
            if (at < file.Length && file.CanWrite)
                file.SetLength(at);
        }

        private static uint CheckOf(byte[] data)
        {
            uint check = 2166136261;
            foreach (byte value in data)
                check = (check ^ value) * 16777619;
            return check;
        }
    }
}
