using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FrostySdk.Managers.Entries;

namespace SoundEditorPlugin
{
    // [Editor fix] turns an imported file into a track laid out like the sound it replaces
    public static class SoundImport
    {
        // the sound editors read sample counts as 24 bits
        public const int MaxFrames = 0x00ffffff;

        private const int MaxBlockFrames = 0x2600;
        private const int MinBlockFrames = 256;
        private const int FallbackBlockFrames = 1024;

        // channels and sample rate of the track that starts at offset
        public static bool ReadFormat(byte[] chunk, long offset, out int channels, out int sampleRate)
        {
            channels = 0;
            sampleRate = 0;
            if (offset < 0 || offset + 12 > chunk.Length || chunk[offset] != 0x48)
                return false;

            uint info = ReadUInt(chunk, offset + 4);
            channels = (int)((info >> 18) & 0x3F) + 1;
            sampleRate = (int)(info & 0x3FFFF);
            return sampleRate > 0;
        }

        // size of the biggest data block between start and end
        public static int LargestBlock(byte[] chunk, long start, long end)
        {
            int largest = 0;
            long pos = Math.Max(0, start);
            end = Math.Min(end, chunk.Length);
            while (pos + 4 <= end)
            {
                uint header = ReadUInt(chunk, pos);
                uint type = header >> 24;
                int size = (int)(header & 0xFFFFFF);
                if (size < 4 || (type != 0x48 && type != 0x44 && type != 0x45))
                    break;
                if (type == 0x44 && size > largest)
                    largest = size;
                pos += size;
            }
            return largest;
        }

        // byte range of a variation's audio in its chunk, and the segments of the same chunk that come after it
        // false when another variation uses the same segments
        public static bool FindRange(dynamic soundWave, int index, long chunkLength, out long start, out long end, out HashSet<int> laterSegments)
        {
            dynamic variation = soundWave.RuntimeVariations[index];
            int firstSegment = (int)variation.FirstSegmentIndex;
            int ownCount = (int)variation.SegmentCount;

            start = Math.Min((long)soundWave.Segments[firstSegment].SamplesOffset, chunkLength);
            end = chunkLength;
            laterSegments = new HashSet<int>();
            foreach (dynamic other in soundWave.RuntimeVariations)
            {
                if ((int)other.ChunkIndex != (int)variation.ChunkIndex || object.ReferenceEquals((object)other, (object)variation))
                    continue;

                int otherFirst = (int)other.FirstSegmentIndex;
                int otherCount = (int)other.SegmentCount;
                if (otherFirst < firstSegment + ownCount && firstSegment < otherFirst + otherCount)
                    return false;

                for (int seg = otherFirst; seg < otherFirst + otherCount && seg < soundWave.Segments.Count; seg++)
                {
                    long offset = (long)soundWave.Segments[seg].SamplesOffset;
                    if (offset > start)
                    {
                        laterSegments.Add(seg);
                        end = Math.Min(end, offset);
                    }
                }
            }
            end = Math.Min(end, chunkLength);
            return true;
        }

        // the chunk with the bytes from start to end replaced by the new track
        public static byte[] Splice(byte[] chunk, long start, long end, byte[] track)
        {
            byte[] result = new byte[start + track.Length + (chunk.Length - end)];
            Buffer.BlockCopy(chunk, 0, result, 0, (int)start);
            Buffer.BlockCopy(track, 0, result, (int)start, track.Length);
            Buffer.BlockCopy(chunk, (int)end, result, (int)start + track.Length, (int)(chunk.Length - end));
            return result;
        }

        // frames per block, sized so a block is no bigger than the ones the sound already has
        public static int BlockFrames(int largestBlock, int channels)
        {
            if (largestBlock <= 0)
                return FallbackBlockFrames;

            int frames = (largestBlock - 8) / (2 * channels);
            return Math.Max(MinBlockFrames, Math.Min(MaxBlockFrames, frames));
        }

        // reads the whole source as 16-bit samples with the wanted channels and sample rate
        public static short[] Convert(ISampleProvider source, int channels, int sampleRate, out bool cutOff)
        {
            cutOff = false;

            ISampleProvider provider = source;
            int sourceChannels = provider.WaveFormat.Channels;
            if (sourceChannels != channels)
            {
                if (sourceChannels == 1 && channels == 2)
                    provider = new MonoToStereoSampleProvider(provider);
                else if (sourceChannels == 2 && channels == 1)
                    provider = new StereoToMonoSampleProvider(provider) { LeftVolume = 0.5f, RightVolume = 0.5f };
                else
                    throw new InvalidDataException(string.Format("The file has {0} channels and the sound needs {1}", sourceChannels, channels));
            }
            if (provider.WaveFormat.SampleRate != sampleRate)
                provider = new WdlResamplingSampleProvider(provider, sampleRate);

            List<short> samples = new List<short>();
            float[] buffer = new float[4096 * channels];
            while (true)
            {
                int read = provider.Read(buffer, 0, buffer.Length);
                read -= read % channels;
                if (read <= 0)
                    break;

                int room = (MaxFrames - samples.Count / channels) * channels;
                if (read > room)
                {
                    read = room;
                    cutOff = true;
                }

                for (int i = 0; i < read; i++)
                {
                    float sample = buffer[i] * 32767.0f;
                    if (sample > short.MaxValue)
                        sample = short.MaxValue;
                    else if (sample < short.MinValue)
                        sample = short.MinValue;
                    samples.Add((short)sample);
                }

                if (cutOff)
                    break;
            }
            return samples.ToArray();
        }

        // 16-bit PCM track: header block, data blocks, end block padded to 4 bytes
        public static byte[] WritePcm16(short[] samples, int channels, int sampleRate, int blockFrames)
        {
            int frames = samples.Length / channels;
            using (MemoryStream ms = new MemoryStream())
            {
                WriteUInt(ms, 0x4800000c);
                WriteUInt(ms, 0x12000000 | (uint)((channels - 1) << 18) | (uint)(sampleRate & 0x3FFFF));
                WriteUInt(ms, 0x40000000 | (uint)frames);

                for (int frame = 0; frame < frames; frame += blockFrames)
                {
                    int count = Math.Min(blockFrames, frames - frame);
                    WriteUInt(ms, 0x44000000 | (uint)(8 + count * 2 * channels));
                    WriteUInt(ms, (uint)count);

                    int last = (frame + count) * channels;
                    for (int i = frame * channels; i < last; i++)
                    {
                        ms.WriteByte((byte)(samples[i] >> 8));
                        ms.WriteByte((byte)samples[i]);
                    }
                }

                // the game's own tracks start on 4 bytes, the padding sits inside the end block
                int padding = (int)((4 - (ms.Length & 3)) & 3);
                WriteUInt(ms, 0x45000004 + (uint)padding);
                for (int i = 0; i < padding; i++)
                    ms.WriteByte(0);

                return ms.ToArray();
            }
        }

        // [Editor fix] adds the step that puts an entry back as it is now, for an import that fails
        public static void KeepEntry(AssetEntry entry, List<Action> undo)
        {
            ModifiedAssetEntry modified = entry.ModifiedEntry;
            FieldInfo[] fields = typeof(ModifiedAssetEntry).GetFields();
            object[] values = modified == null ? null : fields.Select(f => f.GetValue(modified)).ToArray();
            List<Guid> dependencies = modified == null ? null : new List<Guid>(modified.DependentAssets);

            // [Editor fix] IsDirty also counts the linked assets, only the entry's own flag is wanted
            List<AssetEntry> links = entry.LinkedAssets;
            entry.LinkedAssets = new List<AssetEntry>();
            bool dirty = entry.IsDirty;
            entry.LinkedAssets = links;
            List<AssetEntry> oldLinks = new List<AssetEntry>(links);

            undo.Add(() =>
            {
                if (modified != null)
                {
                    for (int i = 0; i < fields.Length; i++)
                        fields[i].SetValue(modified, values[i]);
                    modified.DependentAssets.Clear();
                    modified.DependentAssets.AddRange(dependencies);
                }
                entry.ModifiedEntry = modified;
                links.Clear();
                links.AddRange(oldLinks);
                entry.IsDirty = dirty;
            });
        }

        public static void KeepValues(object obj, List<Action> undo, params string[] names)
        {
            foreach (string name in names)
            {
                PropertyInfo property = obj.GetType().GetProperty(name);
                if (property == null)
                    continue;

                object value = property.GetValue(obj);
                undo.Add(() => property.SetValue(obj, value));
            }
        }

        private static uint ReadUInt(byte[] data, long offset)
        {
            return (uint)(data[offset] << 24 | data[offset + 1] << 16 | data[offset + 2] << 8 | data[offset + 3]);
        }

        private static void WriteUInt(Stream stream, uint value)
        {
            stream.WriteByte((byte)(value >> 24));
            stream.WriteByte((byte)(value >> 16));
            stream.WriteByte((byte)(value >> 8));
            stream.WriteByte((byte)value);
        }
    }
}
