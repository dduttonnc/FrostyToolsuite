using SoundEditorPlugin.Resources;
using System;
using System.Collections.Generic;

namespace SoundEditorPlugin
{
    // [Fork] reads the tracks of a NewWaveAsset, for the sound editor and batch export
    public class NewWaveDecoder
    {
        private readonly NewWaveResource m_sound;
        private readonly Func<Guid, byte[]> m_getChunk;

        // getChunk gives null for data this install doesn't have
        public NewWaveDecoder(NewWaveResource sound, Func<Guid, byte[]> getChunk)
        {
            m_sound = sound;
            m_getChunk = getChunk;
        }

        // the chunk that holds a segment's audio, or its seek table; -1 when there is none
        public static int ChunkOf(Variation variation, uint flag)
        {
            if (flag == 1 && variation.HasMemoryChunk)
                return (int)variation.MemoryChunkIndex;
            return flag == 3 && variation.HasStreamChunk ? (int)variation.StreamChunkIndex : -1;
        }

        public static List<Segment> SegmentsOf(NewWaveResource sound, Variation variation)
        {
            int first = (int)variation.FirstSegmentIndex;
            int count = (int)variation.SegmentCount;
            return first + count <= sound.Segments.Count ? sound.Segments.GetRange(first, count) : new List<Segment>();
        }

        // where the sound that starts here ends, its end block included; -1 when there is no whole sound
        public static long SoundEnd(byte[] chunk, long start)
        {
            if (start + 12 > chunk.Length || chunk[start] != 0x48)
                return -1;

            long position = start;
            while (position + 4 <= chunk.Length)
            {
                int type = chunk[position];
                int size = chunk[position + 1] << 16 | chunk[position + 2] << 8 | chunk[position + 3];
                if (size < 4 || size > chunk.Length - position || (type != 0x44 && type != 0x45 && position != start))
                    return -1;

                position += size;
                if (type == 0x45)
                    return position;
            }
            return -1;
        }

        // fills the track named by its VariationIndex; gives back what is wrong, or null
        public string Decode(SoundDataTrack track, out bool missing)
        {
            missing = false;
            Variation variation = m_sound.Variations[track.VariationIndex];
            List<Segment> segments = SegmentsOf(m_sound, variation);
            List<short> samples = new List<short>();

            for (int i = 0; i < segments.Count; i++)
            {
                int index = ChunkOf(variation, segments[i].SamplesOffsetFlag);
                if (index < 0 || index >= m_sound.Chunks.Count)
                    return "its table names no audio data";

                byte[] chunk = m_getChunk(m_sound.Chunks[index].ChunkId);
                if (chunk == null)
                {
                    missing = true;
                    return "its audio isn't in this install";
                }

                long start = segments[i].SamplesOffset;
                long end = SoundEnd(chunk, start);
                if (end < 0)
                    return "its audio doesn't start with a sound header";

                byte[] data = new byte[end - start];
                Buffer.BlockCopy(chunk, (int)start, data, 0, data.Length);
                int codec = data[4] & 0xF;
                SoundImport.ReadFormat(data, 0, out int channels, out int sampleRate);
                if (i > 0 && (channels != track.ChannelCount || sampleRate != track.SampleRate))
                    return "its parts have different formats";

                track.Codec = SoundWaveDecoder.Codecs[codec] ?? track.Codec;
                track.ChannelCount = channels;
                track.SampleRate = sampleRate;

                if (i == variation.FirstLoopSegmentIndex && segments.Count > 1)
                    track.LoopStart = (uint)samples.Count;

                SoundWaveDecoder.DecodeSound(data, codec, samples);

                if (i == variation.LastLoopSegmentIndex && segments.Count > 1)
                    track.LoopEnd = (uint)samples.Count;
            }

            track.SegmentCount = segments.Count;
            if (samples.Count == 0)
                return "it can't be decoded (" + (track.Codec ?? "unknown format") + ")";

            track.Duration = (samples.Count / track.ChannelCount) / (double)track.SampleRate;
            track.Samples = samples.ToArray();
            return null;
        }
    }
}
