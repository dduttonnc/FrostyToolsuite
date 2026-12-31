using System;
using System.Collections.Generic;
using FrostySdk.Interfaces;
using System.Windows;
using FrostySdk.IO;
using System.IO;
using FrostySdk;
using FrostySdk.Managers;
using FrostySdk.Ebx;
using WaveFormRendererLib;
using System.Drawing.Imaging;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using NAudio.Wave;
using Frosty.Core.Controls;
using Frosty.Core;
using Frosty.Core.Windows;
using FrostySdk.Managers.Entries;
using SoundEditorPlugin.Resources;

namespace SoundEditorPlugin
{
    public class FrostySoundWaveEditor : FrostySoundDataEditor
    {
        public FrostySoundWaveEditor()
            : base(null)
        {
        }

        public FrostySoundWaveEditor(ILogger inLogger)
            : base(inLogger)
        {
        }

        protected override List<SoundDataTrack> InitialLoad(FrostyTaskWindow task)
        {
            List<SoundDataTrack> retVal = new List<SoundDataTrack>();
            dynamic soundWave = RootObject;

            SoundWaveDecoder decoder = new SoundWaveDecoder(soundWave);

            int index = 0;
            int totalCount = soundWave.RuntimeVariations.Count;

            foreach (dynamic runtimeVariation in soundWave.RuntimeVariations)
            {
                task.Update(status: "Loading track #" + (index + 1), progress: ((index + 1) / (double)totalCount) * 100.0d);

                SoundDataTrack track = new SoundDataTrack { Name = "Track #" + (index + 1), VariationIndex = index };
                index++;

                dynamic soundDataChunk = soundWave.Chunks[runtimeVariation.ChunkIndex];
                ChunkAssetEntry chunkEntry = App.AssetManager.GetChunkEntry(soundDataChunk.ChunkId);
                if (chunkEntry == null)
                {
                    continue;
                }

                using (NativeReader reader = new NativeReader(App.AssetManager.GetChunk(chunkEntry)))
                {
                    int badSegment = decoder.Decode(track, reader, true);
                    if (badSegment >= 0)
                    {
                        logger.LogError("Wrong Sample Offset at Variation {0}, Segment {1}", index, badSegment);
                        return retVal;
                    }
                    DrawWaveForm(track);
                    track.SegmentCount = runtimeVariation.SegmentCount;
                }

                retVal.Add(track);
            }

            foreach (dynamic localization in soundWave.Localization)
            {
                for (int i = 0; i < localization.VariationCount; i++)
                {
                    // [Editor fix] the list leaves out tracks whose data is missing
                    int variationIndex = i + (int)localization.FirstVariationIndex;
                    SoundDataTrack track = retVal.Find(t => t.VariationIndex == variationIndex);
                    if (track == null)
                        continue;

                    PointerRef pr = localization.Language;
                    EbxAsset asset = App.AssetManager.GetEbx(App.AssetManager.GetEbxEntry(pr.External.FileGuid));
                    dynamic obj = asset.GetObject(pr.External.ClassGuid);

                    track.Language = obj.__Id;
                }
            }

            return retVal;
        }

        internal static void DrawWaveForm(SoundDataTrack track)
        {
            double startLoopingTime = track.LoopStart == 0 ? 0.0 : track.LoopStart / (double)track.ChannelCount / track.SampleRate;
            double loopingDuration = track.LoopEnd == 0 ? 0.0 : track.LoopEnd / (double)track.ChannelCount / track.SampleRate - startLoopingTime;

            var maxPeakProvider = new MaxPeakProvider();
            var rmsPeakProvider = new RmsPeakProvider(200); // e.g. 200
            var samplingPeakProvider = new SamplingPeakProvider(200); // e.g. 200
            var averagePeakProvider = new AveragePeakProvider(4); // e.g. 4

            var topSpacerColor = System.Drawing.Color.FromArgb(64, 83, 22, 3);
            var soundCloudOrangeTransparentBlocks = new SoundCloudBlockWaveFormSettings(System.Drawing.Color.FromArgb(255, 218, 218, 218), topSpacerColor, System.Drawing.Color.FromArgb(255, 109, 109, 109),
                                                                                        System.Drawing.Color.FromArgb(64, 79, 79, 79))
            {
                Name = "SoundCloud Orange Transparent Blocks",
                PixelsPerPeak = 2,
                SpacerPixels = 1,
                TopSpacerGradientStartColor = topSpacerColor,
                BackgroundColor = System.Drawing.Color.FromArgb(128, 0, 0, 0),
                Width = 800,
                TopHeight = 49,
                BottomHeight = 29,
            };

            try
            {
                var renderer = new WaveFormRenderer();
                var image = renderer.Render(track.Samples, maxPeakProvider, soundCloudOrangeTransparentBlocks);

                using (var ms = new MemoryStream())
                {
                    image.Save(ms, ImageFormat.Png);
                    ms.Seek(0, SeekOrigin.Begin);

                    var bitmapImage = new BitmapImage();
                    bitmapImage.BeginInit();
                    bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                    bitmapImage.StreamSource = ms;
                    bitmapImage.EndInit();

                    var target = new RenderTargetBitmap(bitmapImage.PixelWidth, bitmapImage.PixelHeight, bitmapImage.DpiX, bitmapImage.DpiY, PixelFormats.Pbgra32);
                    var visual = new DrawingVisual();

                    using (var r = visual.RenderOpen())
                    {
                        visual.SetValue(RenderOptions.EdgeModeProperty, EdgeMode.Aliased);
                        r.DrawImage(bitmapImage, new Rect(0, 0, bitmapImage.Width, bitmapImage.Height));

                        if (loopingDuration > 0)
                        {
                            r.DrawLine(new Pen(Brushes.White, 1.0),
                                new Point((int)((startLoopingTime / track.Duration) * soundCloudOrangeTransparentBlocks.Width), soundCloudOrangeTransparentBlocks.TopHeight),
                                new Point((int)((startLoopingTime / track.Duration) * soundCloudOrangeTransparentBlocks.Width), (int)bitmapImage.Height));
                            r.DrawLine(new Pen(Brushes.White, 1.0),
                                new Point((int)(((startLoopingTime + loopingDuration) / track.Duration) * soundCloudOrangeTransparentBlocks.Width), soundCloudOrangeTransparentBlocks.TopHeight),
                                new Point((int)(((startLoopingTime + loopingDuration) / track.Duration) * soundCloudOrangeTransparentBlocks.Width), (int)bitmapImage.Height));
                            r.DrawLine(new Pen(Brushes.White, 1.0),
                                new Point((int)((startLoopingTime / track.Duration) * soundCloudOrangeTransparentBlocks.Width), (int)bitmapImage.Height),
                                new Point((int)(((startLoopingTime + loopingDuration) / track.Duration) * soundCloudOrangeTransparentBlocks.Width), (int)bitmapImage.Height));
                        }
                    }

                    target.Render(visual);
                    target.Freeze();
                    track.WaveForm = target;
                }
            }
            catch (Exception e)
            {
            }
        }
    }

    public class FrostyHarmonySampleBankEditor : FrostySoundDataEditor
    {
        public FrostyHarmonySampleBankEditor()
            : base(null)
        {
        }

        public FrostyHarmonySampleBankEditor(ILogger inLogger)
            : base(inLogger)
        {
        }

        protected override List<SoundDataTrack> InitialLoad(FrostyTaskWindow task)
        {
            List<SoundDataTrack> retVal = new List<SoundDataTrack>();

            dynamic soundWave = RootObject;
            dynamic ramChunk = soundWave.Chunks[soundWave.RamChunkIndex];


            int index = 0;

            ChunkAssetEntry ramChunkEntry = App.AssetManager.GetChunkEntry(ramChunk.ChunkId);


            NativeReader streamChunkReader = null;
            if (soundWave.StreamChunkIndex != 255)
            {
                dynamic streamChunk = soundWave.Chunks[soundWave.StreamChunkIndex];
                ChunkAssetEntry streamChunkEntry = App.AssetManager.GetChunkEntry(streamChunk.ChunkId);
                streamChunkReader = new NativeReader(App.AssetManager.GetChunk(streamChunkEntry));
            }

            using (NativeReader reader = new NativeReader(App.AssetManager.GetChunk(ramChunkEntry)))
            {
                reader.Position = 0x0a;
                int datasetCount = reader.ReadUShort();

                reader.Position = 0x20;
                int dataOffset = reader.ReadInt();

                reader.Position = 0x50;
                List<int> offsets = new List<int>();
                for (int i = 0; i < datasetCount; i++)
                {
                    offsets.Add(reader.ReadInt());
                    reader.Position += 4;
                }

                foreach (int offset in offsets)
                {
                    reader.Position = offset + 0x3c;
                    int blockCount = reader.ReadUShort();
                    reader.Position += 0x0a;

                    int fileOffset = -1;
                    bool streaming = false;

                    for (int i = 0; i < blockCount; i++)
                    {
                        uint blockType = reader.ReadUInt();
                        if (blockType == 0x2e4f4646)
                        {
                            reader.Position += 4;
                            fileOffset = reader.ReadInt();
                            reader.Position += 0x0c;

                            streaming = true;
                        }
                        else if (blockType == 0x2e52414d)
                        {
                            reader.Position += 4;
                            fileOffset = reader.ReadInt() + dataOffset;
                            reader.Position += 0x0c;
                        }
                        else
                        {
                            reader.Position += 0x14;
                        }
                    }

                    if (fileOffset != -1)
                    {
                        NativeReader actualReader = reader;
                        if (streaming)
                            actualReader = streamChunkReader;

                        SoundDataTrack track = new SoundDataTrack { Name = "Track #" + (index++) };

                        actualReader.Position = fileOffset;
                        List<short> decodedSoundBuf = new List<short>();

                        uint headerSize = actualReader.ReadUInt(Endian.Big) & 0x00ffffff;
                        byte codec = actualReader.ReadByte();
                        int channels = (actualReader.ReadByte() >> 2) + 1;
                        ushort sampleRate = actualReader.ReadUShort(Endian.Big);
                        uint sampleCount = actualReader.ReadUInt(Endian.Big) & 0x00ffffff;

                        switch (codec)
                        {
                            case 0x14: track.Codec = "XAS"; break;
                            case 0x15: track.Codec = "EALayer3 v5"; break;
                            case 0x16: track.Codec = "EALayer3 v6"; break;
                            default: track.Codec = "Unknown (" + codec.ToString("x2") + ")"; break;
                        }

                        actualReader.Position = fileOffset;
                        byte[] soundBuf = actualReader.ReadToEnd();
                        double duration = 0.0;

                        if (codec == 0x14)
                        {
                            short[] data = XAS.Decode(soundBuf);
                            decodedSoundBuf.AddRange(data);
                            duration += (data.Length / channels) / (double)sampleRate;
                        }
                        else if (codec == 0x15 || codec == 0x16)
                        {
                            sampleCount = 0;
                            EALayer3.Decode(soundBuf, soundBuf.Length, (short[] data, int count, EALayer3.StreamInfo info) =>
                            {
                                if (info.streamIndex == -1)
                                    return;
                                sampleCount += (uint)data.Length;
                                decodedSoundBuf.AddRange(data);
                            });
                            duration += (sampleCount / channels) / (double)sampleRate;
                        }

                        track.Duration += duration;
                        track.Samples = decodedSoundBuf.ToArray();

                        var maxPeakProvider = new MaxPeakProvider();
                        var rmsPeakProvider = new RmsPeakProvider(200); // e.g. 200
                        var samplingPeakProvider = new SamplingPeakProvider(200); // e.g. 200
                        var averagePeakProvider = new AveragePeakProvider(4); // e.g. 4

                        var topSpacerColor = System.Drawing.Color.FromArgb(64, 83, 22, 3);
                        var soundCloudOrangeTransparentBlocks = new SoundCloudBlockWaveFormSettings(System.Drawing.Color.FromArgb(196, 197, 53, 0), topSpacerColor, System.Drawing.Color.FromArgb(196, 79, 26, 0),
                                                                                                    System.Drawing.Color.FromArgb(64, 79, 79, 79))
                        {
                            Name = "SoundCloud Orange Transparent Blocks",
                            PixelsPerPeak = 2,
                            SpacerPixels = 1,
                            TopSpacerGradientStartColor = topSpacerColor,
                            BackgroundColor = System.Drawing.Color.Transparent,
                            Width = 800,
                            TopHeight = 50,
                            BottomHeight = 30,
                        };

                        try
                        {
                            var renderer = new WaveFormRenderer();
                            var image = renderer.Render(decodedSoundBuf.ToArray(), maxPeakProvider, soundCloudOrangeTransparentBlocks);

                            using (var ms = new MemoryStream())
                            {
                                image.Save(ms, ImageFormat.Png);
                                ms.Seek(0, SeekOrigin.Begin);

                                var bitmapImage = new BitmapImage();
                                bitmapImage.BeginInit();
                                bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                                bitmapImage.StreamSource = ms;
                                bitmapImage.EndInit();

                                var target = new RenderTargetBitmap(bitmapImage.PixelWidth, bitmapImage.PixelHeight, bitmapImage.DpiX, bitmapImage.DpiY, PixelFormats.Pbgra32);
                                var visual = new DrawingVisual();

                                using (var r = visual.RenderOpen())
                                {
                                    r.DrawImage(bitmapImage, new Rect(0, 0, bitmapImage.Width, bitmapImage.Height));
                                }

                                target.Render(visual);
                                target.Freeze();
                                track.WaveForm = target;
                            }
                        }
                        catch (Exception e)
                        {
                        }

                        track.SegmentCount = 1;
                        retVal.Add(track);
                    }
                }
            }

            return retVal;
        }
    }

    public class FrostyOctaneSoundEditor : FrostySoundDataEditor
    {
        public FrostyOctaneSoundEditor()
            : base(null)
        {
        }

        public FrostyOctaneSoundEditor(ILogger inLogger)
            : base(inLogger)
        {
        }

        private static int[] EA_XA_TABLE = 
        {
            0,  240,  460,  392,
            0,    0, -208, -220,
            0,    1,    3,    4,
            7,    8,   10,   11,
            0,   -1,   -3,   -4
        };

        protected override List<SoundDataTrack> InitialLoad(FrostyTaskWindow task)
        {
            dynamic octane = RootObject;
            List<SoundDataTrack> retVal = new List<SoundDataTrack>();

            dynamic soundDataChunkId = octane.Chunks[0].ChunkId;

            SoundDataTrack track = new SoundDataTrack() { ChannelCount = 1, Codec = "XAS Interleaved v0", Name = "Track #1" };
            double startLoopingTime = 0;
            double loopingDuration = 0;
            List<short> decodedSoundBuf = new List<short>();

            MemoryStream file = App.AssetManager.GetChunk(App.AssetManager.GetChunkEntry(soundDataChunkId));
            using (NativeReader reader = new NativeReader(file))
            {
                string magic = reader.ReadSizedString(4);
                uint version = reader.ReadUInt();
                float minrpm = reader.ReadFloat();
                float maxrpm = reader.ReadFloat();
                uint table1Size = reader.ReadUInt();
                uint table2Size = reader.ReadUInt();
                uint sampleCount = reader.ReadUInt();
                track.SampleRate = reader.ReadInt();

                //rpm to sample table
                reader.ReadInt();
                int[] table1 = new int[table1Size];
                for (int i = 0; i < table1Size; i++)
                {
                    table1[i] = reader.ReadInt();
                }

                //sample to sampleloop table
                reader.ReadInt();
                int[] table2 = new int[table2Size];
                for (int i = 0; i < table2Size; i++)
                {
                    table2[i] = reader.ReadInt();
                }

                long pos = reader.Position;
                if (pos != ((table1Size + 1 + table2Size + 1) * 4) + 32)
                {
                    logger.LogError("Wrong offset after Tables");
                    pos = ((table1Size + 1 + table2Size + 1) * 4) + 32;
                }

                for (int block = 0; block < (reader.Length - pos) / 19; block++)
                {
                    short[] blocksamples = new short[32];
                    uint header = reader.ReadUInt(Endian.Little);
                    int coef1 = EA_XA_TABLE[(header & 0x0F) + 0];
                    int coef2 = EA_XA_TABLE[(header & 0x0F) + 4];
                    short hist1 = (short)((header >> 16) & 0xFFF0);
                    short hist2 = (short)((header >> 0) & 0xFFF0);
                    byte shift = (byte)((header >> 16) & 0x0F);
                    blocksamples[0] = hist2;
                    blocksamples[1] = hist1;

                    for (int row = 0; row < 15; row++)
                    {
                        byte b = reader.ReadByte();
                        for (int i = 0; i < 2; i++)
                        {
                            int sample = 0;
                            if (i == 0)
                                sample = (b & 0xF0) >> 4;
                            else if (i == 1)
                                sample = b & 0x0F;

                            if (sample > 7)
                                sample -= 16;

                            int num = hist1 * coef1 + hist2 * coef2;

                            sample = ((sample << (20 - shift)) + num + 128) >> 8;

                            // Clamp sample
                            if (sample > short.MaxValue)
                                sample = short.MaxValue;
                            else if (sample < short.MinValue)
                                sample = short.MinValue;

                            blocksamples[2 + row * 2 + i] = (short)sample;

                            hist2 = hist1;
                            hist1 = (short)sample;
                        }
                    }
                    decodedSoundBuf.AddRange(blocksamples);
                }
                track.Samples = decodedSoundBuf.ToArray();
                track.Duration = decodedSoundBuf.Count / track.SampleRate;
                retVal.Add(track);
            }
            var maxPeakProvider = new MaxPeakProvider();
            var rmsPeakProvider = new RmsPeakProvider(200); // e.g. 200
            var samplingPeakProvider = new SamplingPeakProvider(200); // e.g. 200
            var averagePeakProvider = new AveragePeakProvider(4); // e.g. 4

            var topSpacerColor = System.Drawing.Color.FromArgb(64, 83, 22, 3);
            var soundCloudOrangeTransparentBlocks = new SoundCloudBlockWaveFormSettings(System.Drawing.Color.FromArgb(255, 218, 218, 218), topSpacerColor, System.Drawing.Color.FromArgb(255, 109, 109, 109),
                                                                                        System.Drawing.Color.FromArgb(64, 79, 79, 79))
            {
                Name = "SoundCloud Orange Transparent Blocks",
                PixelsPerPeak = 2,
                SpacerPixels = 1,
                TopSpacerGradientStartColor = topSpacerColor,
                BackgroundColor = System.Drawing.Color.FromArgb(128, 0, 0, 0),
                Width = 800,
                TopHeight = 49,
                BottomHeight = 29,
            };

            try
            {
                var renderer = new WaveFormRenderer();
                var image = renderer.Render(track.Samples, maxPeakProvider, soundCloudOrangeTransparentBlocks);

                using (var ms = new MemoryStream())
                {
                    image.Save(ms, ImageFormat.Png);
                    ms.Seek(0, SeekOrigin.Begin);

                    var bitmapImage = new BitmapImage();
                    bitmapImage.BeginInit();
                    bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                    bitmapImage.StreamSource = ms;
                    bitmapImage.EndInit();

                    var target = new RenderTargetBitmap(bitmapImage.PixelWidth, bitmapImage.PixelHeight, bitmapImage.DpiX, bitmapImage.DpiY, PixelFormats.Pbgra32);
                    var visual = new DrawingVisual();

                    using (var r = visual.RenderOpen())
                    {
                        visual.SetValue(RenderOptions.EdgeModeProperty, EdgeMode.Aliased);
                        r.DrawImage(bitmapImage, new Rect(0, 0, bitmapImage.Width, bitmapImage.Height));

                        if (loopingDuration > 0)
                        {
                            r.DrawLine(new Pen(Brushes.White, 1.0),
                                new Point((int)((startLoopingTime / track.Duration) * soundCloudOrangeTransparentBlocks.Width), soundCloudOrangeTransparentBlocks.TopHeight),
                                new Point((int)((startLoopingTime / track.Duration) * soundCloudOrangeTransparentBlocks.Width), (int)bitmapImage.Height));
                            r.DrawLine(new Pen(Brushes.White, 1.0),
                                new Point((int)(((startLoopingTime + loopingDuration) / track.Duration) * soundCloudOrangeTransparentBlocks.Width), soundCloudOrangeTransparentBlocks.TopHeight),
                                new Point((int)(((startLoopingTime + loopingDuration) / track.Duration) * soundCloudOrangeTransparentBlocks.Width), (int)bitmapImage.Height));
                            r.DrawLine(new Pen(Brushes.White, 1.0),
                                new Point((int)((startLoopingTime / track.Duration) * soundCloudOrangeTransparentBlocks.Width), (int)bitmapImage.Height),
                                new Point((int)(((startLoopingTime + loopingDuration) / track.Duration) * soundCloudOrangeTransparentBlocks.Width), (int)bitmapImage.Height));
                        }
                    }

                    target.Render(visual);
                    target.Freeze();
                    track.WaveForm = target;
                }
            }
            catch (Exception e)
            {
            }

            return retVal;
        }
    }

    public class FrostyImpulseResponseEditor : FrostySoundDataEditor
    {
        public FrostyImpulseResponseEditor()
            : base(null)
        {
        }

        public FrostyImpulseResponseEditor(ILogger inLogger)
            : base(inLogger)
        {
        }
    }
}
