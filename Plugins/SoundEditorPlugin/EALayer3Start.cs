using System;
using System.Collections.Generic;

namespace SoundEditorPlugin
{
    // [Editor fix] ealayer3.dll leaves out a frame (1152 samples, 576 below 32 kHz) of a sound whose first two granules carry plain samples
    // the sound is decoded without them, with a silent frame in front, and the plain samples go back in afterwards
    public class EALayer3Start
    {
        private const int GranuleFrames = 576;
        private const int HeadFrames = GranuleFrames * 2;

        private readonly List<short[]> m_heads = new List<short[]>();

        public byte[] Data { get; private set; }
        public int FrameCount { get; private set; }

        // null when the sound doesn't start this way
        public static EALayer3Start Find(byte[] sound)
        {
            if (sound.Length < 16 || sound[0] != 0x48 || (sound[4] & 0xF) != 6)
                return null;

            int channels = (sound[5] >> 2) + 1;
            int streams = (channels + 1) / 2;
            int position = Size(sound, 0);
            byte[][] first = new byte[streams][];
            int[] granules = new int[streams];
            EALayer3Start start = new EALayer3Start { FrameCount = (sound[8] & 0x1F) << 24 | sound[9] << 16 | sound[10] << 8 | sound[11] };
            List<byte> blocks = new List<byte>();

            int stream = 0;
            int plain = 0;
            while (plain < streams * 2)
            {
                int size = position + 8 <= sound.Length && sound[position] == 0x44 ? Size(sound, position) : 0;
                if (size < 8 || position + size > sound.Length)
                    return null;

                List<byte> block = new List<byte>();
                int granule = position + 8;
                while (granule + 7 <= position + size)
                {
                    int length = (sound[granule] & 0xF) << 8 | sound[granule + 1];
                    if (length < 7 || granule + length > position + size)
                        return null;

                    if (plain < streams * 2)
                    {
                        int width = (sound[granule] & 0x40) != 0 ? 2 : 1;
                        int samples = HeadFrames * width;
                        // plain samples from the first one on, a whole granule of them
                        int info = sound[granule + 2] << 24 | sound[granule + 3] << 16 | sound[granule + 4] << 8 | sound[granule + 5];
                        if ((sound[granule] & 0x80) == 0 || (info >> 10 & 0x3FFFFF) != GranuleFrames || length < samples + 9)
                            return null;

                        if (plain < streams)
                        {
                            first[stream] = new[] { (byte)(sound[granule] & 0x40), sound[granule + 6] };
                            start.m_heads.Add(new short[HeadFrames * width]);
                        }
                        start.ReadHead(sound, granule + length - samples, start.m_heads[stream], width, plain / streams);

                        int rest = length - samples - 4;
                        block.Add((byte)(sound[granule] & 0x40 | rest >> 8));
                        block.Add((byte)rest);
                        Add(block, sound, granule + 6, rest - 2);
                        plain++;
                    }
                    else if ((sound[granule] & 0x80) != 0)
                        return null;
                    else
                        Add(block, sound, granule, length);

                    granules[stream]++;
                    stream = (stream + 1) % streams;
                    granule += length;
                }
                AddBlock(blocks, block, sound[position + 4] << 24 | sound[position + 5] << 16 | sound[position + 6] << 8 | sound[position + 7]);
                position += size;
            }

            int restStart = position;
            while (position + 8 <= sound.Length && sound[position] == 0x44)
            {
                int size = Size(sound, position);
                if (size < 8 || position + size > sound.Length)
                    return null;
                for (int granule = position + 8; granule + 7 <= position + size;)
                {
                    int length = (sound[granule] & 0xF) << 8 | sound[granule + 1];
                    if (length < 7 || granule + length > position + size || (sound[granule] & 0x80) != 0)
                        return null;
                    granules[stream]++;
                    stream = (stream + 1) % streams;
                    granule += length;
                }
                position += size;
            }

            List<byte> data = new List<byte>(position + 256);
            Add(data, sound, 0, Size(sound, 0));
            // MPEG 1 has two granules in a frame, the lower sample rates one
            bool pairs = first[0][1] >> 6 == 3;
            AddSilence(data, first, 0, pairs);
            if (pairs)
                AddSilence(data, first, 1, pairs);
            data.AddRange(blocks);
            Add(data, sound, restStart, position - restStart);
            // the library only gives back whole frames
            if (pairs && granules[0] % 2 != 0)
                AddSilence(data, first, 1, pairs);
            data.AddRange(new byte[] { 0x45, 0, 0, 4 });
            start.Data = data.ToArray();
            return start;
        }

        // puts the plain samples over the start of a decoded stream and cuts it to the length of the sound
        public void Finish(int stream, List<short> samples, int width)
        {
            if (stream >= m_heads.Count || m_heads[stream].Length != HeadFrames * width)
                return;

            short[] head = m_heads[stream];
            for (int i = 0; i < head.Length && i < samples.Count; i++)
                samples[i] = head[i];
            int length = FrameCount * width;
            if (length > 0 && samples.Count > length)
                samples.RemoveRange(length, samples.Count - length);
        }

        private void ReadHead(byte[] sound, int position, short[] head, int width, int granule)
        {
            // one channel after the other
            for (int channel = 0; channel < width; channel++)
            {
                for (int i = 0; i < GranuleFrames; i++, position += 2)
                    head[(granule * GranuleFrames + i) * width + channel] = (short)(sound[position] << 8 | sound[position + 1]);
            }
        }

        private static void AddSilence(List<byte> data, byte[][] first, int index, bool pairs)
        {
            List<byte> block = new List<byte>();
            foreach (byte[] stream in first)
            {
                int width = stream[0] != 0 ? 2 : 1;
                byte[] granule = new byte[(25 + index * 4 * width + (pairs ? 59 : 63) * width + 7) / 8];
                granule[0] = stream[0];
                granule[1] = (byte)granule.Length;
                granule[2] = stream[1];
                granule[3] = (byte)(index << 7);
                block.AddRange(granule);
            }
            AddBlock(data, block, GranuleFrames);
        }

        private static void AddBlock(List<byte> data, List<byte> content, int frames)
        {
            int size = content.Count + 8;
            data.AddRange(new byte[] { 0x44, (byte)(size >> 16), (byte)(size >> 8), (byte)size, (byte)(frames >> 24), (byte)(frames >> 16), (byte)(frames >> 8), (byte)frames });
            data.AddRange(content);
        }

        private static void Add(List<byte> data, byte[] source, int offset, int count)
        {
            data.AddRange(new ArraySegment<byte>(source, offset, count));
        }

        private static int Size(byte[] data, int position)
        {
            return data[position + 1] << 16 | data[position + 2] << 8 | data[position + 3];
        }
    }
}
