using SoundEditorPlugin.Resources;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoundEditorPlugin
{
    // [Fork] puts a new track into a NewWaveAsset: the audio into its chunk, the place and length of every part into its table
    public class NewWaveImport
    {
        private readonly NewWaveResource m_sound;
        private readonly Variation m_variation;
        private readonly List<Segment> m_segments;
        private byte[] m_chunk;
        private readonly List<long[]> m_ranges = new List<long[]>();
        private readonly int m_largestBlock;

        public int ChunkIndex { get; }
        public int Channels { get; }
        public int SampleRate { get; }
        public int PartCount => m_segments.Count;
        // where the game's own track starts to loop, in frames; 0 when the whole track repeats or nothing does
        public int LoopStart { get; }
        // sounds with peak normalization are stored at full volume, and PeakSample holds how loud they really are
        public bool KeepPeak { get; set; }

        // original is the game's own table, or null; throws when the track can't be replaced
        public NewWaveImport(NewWaveResource sound, NewWaveResource original, int index, Func<Guid, byte[]> getChunk)
        {
            m_sound = sound;
            m_variation = sound.Variations[index];
            m_segments = NewWaveDecoder.SegmentsOf(sound, m_variation);
            if (m_segments.Count == 0)
                throw new InvalidDataException("this track has no audio");

            // an earlier import may have left out the loop part
            Variation originalVariation = original != null && index < original.Variations.Count ? original.Variations[index] : m_variation;
            List<Segment> originalSegments = NewWaveDecoder.SegmentsOf(original ?? sound, originalVariation);
            for (int i = m_segments.Count; i < originalSegments.Count; i++)
            {
                Segment part = sound.Segments[(int)m_variation.FirstSegmentIndex + i];
                part.SamplesOffset = m_segments[0].SamplesOffset;
                part.SamplesOffsetFlag = m_segments[0].SamplesOffsetFlag;
                m_segments.Add(part);
            }

            uint flag = m_segments[0].SamplesOffsetFlag;
            ChunkIndex = NewWaveDecoder.ChunkOf(m_variation, flag);
            if (ChunkIndex < 0 || ChunkIndex >= sound.Chunks.Count || m_segments.Any(s => s.SamplesOffsetFlag != flag))
                throw new InvalidDataException("the parts of this track aren't stored together");
            m_chunk = getChunk(sound.Chunks[ChunkIndex].ChunkId);
            if (m_chunk == null)
                throw new InvalidDataException("the audio of this track isn't in this install");

            for (int i = 0; i < m_segments.Count; i++)
            {
                long start = m_segments[i].SamplesOffset;
                long end = NewWaveDecoder.SoundEnd(m_chunk, start);
                if (end < 0 || !SoundImport.ReadFormat(m_chunk, start, out int channels, out int sampleRate) || (i > 0 && (channels != Channels || sampleRate != SampleRate)))
                    throw new InvalidDataException("the audio of this track can't be read");

                Channels = channels;
                SampleRate = sampleRate;
                if (!m_ranges.Any(r => r[0] == start))
                    m_ranges.Add(new[] { start, end });
            }
            LoopStart = (int)originalSegments.Take((int)originalVariation.FirstLoopSegmentIndex).Sum(s => Math.Round(s.SegmentLength * (double)SampleRate));
            m_ranges.Sort((a, b) => a[0].CompareTo(b[0]));

            List<Segment> others = OtherSegments();
            if (others.Any(m_segments.Contains))
                throw new InvalidDataException("another track of this sound uses the same parts");
            m_largestBlock = m_ranges.Max(r => SoundImport.LargestBlock(m_chunk, r[0], r[1]));

            // audio that another track plays too stays, and the new track goes to the end of the chunk
            if (others.Any(s => m_ranges.Any(r => s.SamplesOffset >= r[0] && s.SamplesOffset < r[1])))
            {
                Array.Resize(ref m_chunk, (m_chunk.Length + 3) & ~3);
                m_ranges.Clear();
                m_ranges.Add(new long[] { m_chunk.Length, m_chunk.Length });
            }
        }

        // segments of the other tracks with their audio in this chunk
        private List<Segment> OtherSegments()
        {
            return m_sound.Variations.Where(v => !ReferenceEquals(v, m_variation))
                .SelectMany(v => NewWaveDecoder.SegmentsOf(m_sound, v).Where(s => NewWaveDecoder.ChunkOf(v, s.SamplesOffsetFlag) == ChunkIndex))
                .Distinct().ToList();
        }

        // gives back the new chunk; loopStart is in frames, 0 for a track without a start of its own
        public byte[] Replace(short[] samples, int loopStart)
        {
            if (loopStart < 0 || loopStart * (long)Channels >= samples.Length || PartCount < 2)
                loopStart = 0;

            bool streamed = m_segments[0].SamplesOffsetFlag == 3;
            // the game's own plain sounds in memory use the biggest blocks
            int blockFrames = streamed ? SoundImport.BlockFrames(m_largestBlock, Channels) : SoundImport.MaxBlockFrames;

            int split = loopStart * Channels;
            byte[] first = SoundImport.WritePcm16(split > 0 ? samples.Take(split).ToArray() : samples, Channels, SampleRate, blockFrames);
            byte[] second = split > 0 ? SoundImport.WritePcm16(samples.Skip(split).ToArray(), Channels, SampleRate, blockFrames) : new byte[0];

            foreach (Segment segment in OtherSegments())
                segment.SamplesOffset = Moved(segment.SamplesOffset, first.Length + second.Length);

            uint start = (uint)m_ranges[0][0];
            byte[] result;
            using (MemoryStream stream = new MemoryStream())
            {
                stream.Write(m_chunk, 0, (int)start);
                stream.Write(first, 0, first.Length);
                stream.Write(second, 0, second.Length);
                for (int i = 0; i < m_ranges.Count; i++)
                {
                    long next = i + 1 < m_ranges.Count ? m_ranges[i + 1][0] : m_chunk.Length;
                    stream.Write(m_chunk, (int)m_ranges[i][1], (int)(next - m_ranges[i][1]));
                }
                result = stream.ToArray();
            }

            // parts that aren't used anymore point to the first one
            for (int i = 0; i < m_segments.Count; i++)
            {
                bool loop = i == 1 && split > 0;
                m_segments[i].SamplesOffset = loop ? start + (uint)first.Length : start;
                m_segments[i].SegmentLength = (float)(((loop ? samples.Length - split : split > 0 ? split : samples.Length) / Channels) / (double)SampleRate);
            }

            m_variation.SegmentCount = split > 0 ? 2u : 1u;
            m_variation.FirstLoopSegmentIndex = split > 0 ? 1u : 0u;
            m_variation.LastLoopSegmentIndex = split > 0 ? 1u : 0u;
            if (!KeepPeak)
                m_variation.PeakSample = samples.Max(s => Math.Abs((int)s)) / 32768.0f;
            DropSeekTables();
            m_sound.Chunks[ChunkIndex].ChunkSize = (uint)result.Length;
            return result;
        }

        // the game's sounds have a seek table for every track or for none
        private void DropSeekTables()
        {
            foreach (Segment segment in m_sound.Segments)
            {
                segment.SeekTableOffset = 0;
                segment.SeekTableFlag = 0;
            }
            // a streamed track only has its seek table in memory
            foreach (Variation variation in m_sound.Variations)
            {
                if (variation.SegmentCount == 0 || NewWaveDecoder.SegmentsOf(m_sound, variation).Any(s => s.SamplesOffsetFlag != 3))
                    continue;
                variation.HasMemoryChunk = false;
                variation.MemoryChunkIndex = 0;
            }
        }

        private uint Moved(uint offset, int newLength)
        {
            long before = m_ranges.Where(r => r[0] < offset).Sum(r => r[1] - r[0]);
            return (uint)(offset - before + (offset > m_ranges[0][0] ? newLength : 0));
        }
    }
}
