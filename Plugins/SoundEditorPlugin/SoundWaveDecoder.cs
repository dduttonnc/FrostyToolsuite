using FrostySdk.IO;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoundEditorPlugin
{
    // [Fork] reads the tracks of a SoundWaveAsset, for the sound editor and batch export
    public class SoundWaveDecoder
    {
        internal static readonly string[] Codecs =
        {
            null, "Unknown", "PCM 16 Big", "EA-XMA", "XAS Interleaved v1", "EALayer3 Interleaved v1", "EALayer3 Interleaved v2 PCM", "EALayer3 Interleaved v2 Spike",
            null, "EASpeex", "Unknown", "EA-MP3", "EAOpus", "EAAtrac9", "MultiStream Opus", "MultiStream Opus (Uncoupled)"
        };

        private readonly dynamic m_soundWave;
        // where the segments in use start, per chunk; segments no variation uses are skipped
        private readonly Dictionary<int, long[]> m_offsets = new Dictionary<int, long[]>();

        public SoundWaveDecoder(dynamic soundWave)
        {
            m_soundWave = soundWave;
            Dictionary<int, HashSet<long>> offsets = new Dictionary<int, HashSet<long>>();
            foreach (dynamic variation in soundWave.RuntimeVariations)
            {
                int chunk = (int)variation.ChunkIndex;
                if (!offsets.TryGetValue(chunk, out HashSet<long> used))
                    offsets[chunk] = used = new HashSet<long>();

                int first = (int)variation.FirstSegmentIndex;
                int count = (int)variation.SegmentCount;
                for (int i = first; i < first + count && i < soundWave.Segments.Count; i++)
                    used.Add((long)soundWave.Segments[i].SamplesOffset);
            }
            foreach (KeyValuePair<int, HashSet<long>> pair in offsets)
                m_offsets[pair.Key] = pair.Value.OrderBy(o => o).ToArray();
        }

        // fills the track named by its VariationIndex; gives back the segment that doesn't start with a sound header, or -1
        // Samples stays empty for a codec that can't be decoded
        public int Decode(SoundDataTrack track, NativeReader reader, bool fillLengths)
        {
            dynamic variation = m_soundWave.RuntimeVariations[track.VariationIndex];
            int segmentCount = (int)variation.SegmentCount;
            List<short> samples = new List<short>();

            for (int i = 0; i < segmentCount; i++)
            {
                dynamic segment = m_soundWave.Segments[(int)variation.FirstSegmentIndex + i];
                long start = (long)segment.SamplesOffset;
                if (start + 12 > reader.Length)
                    return i;

                reader.Position = start;
                if (reader.ReadUShort() != 0x48)
                    return i;

                reader.ReadUShort(Endian.Big);
                int codec = reader.ReadByte() & 0xF;
                // the sample rate is 18 bits, its top 2 bits share a byte with the channels
                byte channelByte = reader.ReadByte();
                int channels = (channelByte >> 2) + 1;
                int sampleRate = ((channelByte & 3) << 16) | reader.ReadUShort(Endian.Big);
                if (Codecs[codec] != null)
                    track.Codec = Codecs[codec];

                if (i == (int)variation.FirstLoopSegmentIndex && segmentCount > 1)
                    track.LoopStart = (uint)samples.Count;

                // a segment ends at the next segment of the same chunk
                long end = reader.Length;
                foreach (long offset in m_offsets[(int)variation.ChunkIndex])
                {
                    if (offset > start)
                    {
                        end = Math.Min(end, offset);
                        break;
                    }
                }
                reader.Position = start;
                byte[] data = reader.ReadBytes((int)(end - start));

                DecodeSound(data, codec, samples);

                if (i == (int)variation.LastLoopSegmentIndex && segmentCount > 1)
                    track.LoopEnd = (uint)samples.Count;

                track.SampleRate = sampleRate;
                track.ChannelCount = channels;
                if (fillLengths && segment.SegmentLength == 0)
                    segment.SegmentLength = (samples.Count / channels) / (float)sampleRate;
            }

            if (track.ChannelCount > 0 && track.SampleRate > 0)
                track.Duration = (samples.Count / track.ChannelCount) / (double)track.SampleRate;
            track.Samples = samples.ToArray();
            return -1;
        }

        // adds nothing for a codec that can't be decoded
        internal static void DecodeSound(byte[] data, int codec, List<short> samples)
        {
            int before = samples.Count;
            if (codec == 0x2)
                samples.AddRange(Pcm16b.Decode(data));
            else if (codec == 0x4)
                samples.AddRange(XAS.Decode(data));
            else if (codec == 0x5 || codec == 0x6)
                DecodeLayer3(data, samples);

            // the last block of some formats is filled up
            long length = ((data[8] & 0x1F) << 24 | data[9] << 16 | data[10] << 8 | data[11]) * ((data[5] >> 2) + 1L);
            if (length > 0 && samples.Count - before > length)
                samples.RemoveRange(before + (int)length, samples.Count - before - (int)length);
        }

        // more than 2 channels come as several streams, one after the other in small pieces
        private static void DecodeLayer3(byte[] data, List<short> samples)
        {
            SortedDictionary<int, List<short>> streams = new SortedDictionary<int, List<short>>();
            Dictionary<int, int> widths = new Dictionary<int, int>();
            EALayer3Start start = EALayer3Start.Find(data);
            if (start != null)
                data = start.Data;
            EALayer3.Decode(data, data.Length, (short[] piece, int count, EALayer3.StreamInfo info) =>
            {
                if (info.streamIndex == -1)
                    return;
                if (!streams.TryGetValue(info.streamIndex, out List<short> stream))
                    streams[info.streamIndex] = stream = new List<short>();
                stream.AddRange(piece);
                widths[info.streamIndex] = Math.Max(1, info.numChannels);
            });

            foreach (KeyValuePair<int, List<short>> stream in streams)
                start?.Finish(stream.Key, stream.Value, widths[stream.Key]);

            if (streams.Count == 1)
            {
                samples.AddRange(streams.Values.First());
                return;
            }
            if (streams.Count == 0)
                return;

            int frames = streams.Min(s => s.Value.Count / widths[s.Key]);
            for (int frame = 0; frame < frames; frame++)
            {
                foreach (KeyValuePair<int, List<short>> stream in streams)
                {
                    int width = widths[stream.Key];
                    for (int channel = 0; channel < width; channel++)
                        samples.Add(stream.Value[frame * width + channel]);
                }
            }
        }

        // place in a WAV of each channel of a 6-channel sound; the game has front left, center, front right, the two at the back, bass
        private static readonly int[] s_wavPlaces = { 0, 2, 1, 4, 5, 3 };

        public static short[] SwapChannels(short[] samples, int channels, bool toWav)
        {
            if (channels != 6)
                return samples;

            short[] result = new short[samples.Length / 6 * 6];
            for (int i = 0; i < result.Length; i += 6)
            {
                for (int c = 0; c < 6; c++)
                {
                    int wav = i + s_wavPlaces[c];
                    result[toWav ? wav : i + c] = samples[toWav ? i + c : wav];
                }
            }
            return result;
        }

        // 16-bit PCM WAV; the loop is written as a sampler loop, in frames, when it has an end
        // nameSpeakers is for sounds whose channel order is known
        public static byte[] ToWav(short[] samples, int channels, int sampleRate, uint loopStart = 0, uint loopEnd = 0, bool nameSpeakers = false)
        {
            // front and back pair, or 5.1
            int speakers = !nameSpeakers ? 0 : channels == 4 ? 0x33 : channels == 6 ? 0x3F : 0;
            if (speakers != 0)
                samples = SwapChannels(samples, channels, true);
            int formatBytes = speakers != 0 ? 40 : 16;
            int bytes = samples.Length / channels * channels * 2;
            int loopBytes = loopEnd > loopStart ? 68 : 0;
            byte[] wav = new byte[28 + formatBytes + bytes + loopBytes];
            using (BinaryWriter writer = new BinaryWriter(new MemoryStream(wav)))
            {
                writer.Write(0x46464952); // RIFF
                writer.Write(20 + formatBytes + bytes + loopBytes);
                writer.Write(0x45564157); // WAVE
                writer.Write(0x20746D66); // fmt
                writer.Write(formatBytes);
                writer.Write((short)(speakers != 0 ? 0xFFFE : 1));
                writer.Write((short)channels);
                writer.Write(sampleRate);
                writer.Write(sampleRate * channels * 2);
                writer.Write((short)(channels * 2));
                writer.Write((short)16);
                if (speakers != 0)
                {
                    writer.Write((short)22);
                    writer.Write((short)16);
                    writer.Write(speakers);
                    writer.Write(new Guid("00000001-0000-0010-8000-00aa00389b71").ToByteArray()); // PCM
                }
                writer.Write(0x61746164); // data
                writer.Write(bytes);

                if (loopBytes > 0)
                {
                    writer.BaseStream.Position += bytes;
                    writer.Write(0x6C706D73); // smpl
                    writer.Write(loopBytes - 8);
                    writer.Write(0L);
                    writer.Write(1000000000 / sampleRate);
                    writer.Write(60);
                    writer.Write(0L);
                    writer.Write(0);
                    writer.Write(1);
                    writer.Write(0);
                    writer.Write(0L);
                    writer.Write(loopStart);
                    writer.Write(loopEnd - 1);
                    writer.Write(0L);
                }
            }
            Buffer.BlockCopy(samples, 0, wav, 28 + formatBytes, bytes);
            return wav;
        }
    }
}
