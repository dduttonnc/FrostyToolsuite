using Frosty.Core.Controls;
using Frosty.Core.Windows;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using SharpDX;
using SharpDX.Multimedia;
using SharpDX.XAudio2;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Frosty.Core;
using Frosty.Core.Managers;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using WaveFormatExtensible = SharpDX.Multimedia.WaveFormatExtensible;

namespace SoundEditorPlugin
{
    public static class EALayer3
    {
        public delegate void AudioCallback([MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] short[] data, int count, StreamInfo info);

        [StructLayout(LayoutKind.Sequential)]
        public struct StreamInfo
        {
            public int streamIndex;
            public int numChannels;
            public int sampleRate;
        }

        [DllImport("../thirdparty/ealayer3.dll", EntryPoint = "Decode")]
        private static extern void DecodeNative([MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] byte[] buffer, int length, AudioCallback callback);

        private static readonly object s_lock = new object();

        // [Fork] the library crashes when two threads decode at once
        public static void Decode(byte[] buffer, int length, AudioCallback callback)
        {
            lock (s_lock)
                DecodeNative(buffer, Math.Min(length, SoundLength(buffer)), callback);
        }

        // [Editor fix] ends at the sound's own end block; for some sounds the library crashes on what follows in the chunk
        private static int SoundLength(byte[] buffer)
        {
            int position = 0;
            while (position + 4 <= buffer.Length)
            {
                int size = buffer[position + 1] << 16 | buffer[position + 2] << 8 | buffer[position + 3];
                if (size < 4 || size > buffer.Length - position)
                    break;

                position += size;
                if (buffer[position - size] == 0x45)
                    return position;
            }
            return buffer.Length;
        }
    }

    public static class Pcm16b
    {
        public static short[] Decode(byte[] soundBuffer)
        {
            using (NativeReader reader = new NativeReader(new MemoryStream(soundBuffer)))
            {
                ushort blockType = reader.ReadUShort();
                ushort blockSize = reader.ReadUShort(Endian.Big);
                byte compressionType = reader.ReadByte();

                int channelCount = (reader.ReadByte() >> 2) + 1;
                ushort sampleRate = reader.ReadUShort(Endian.Big);
                int totalSampleCount = reader.ReadInt(Endian.Big) & 0x00ffffff;

                List<short>[] channels = new List<short>[channelCount];
                for (int i = 0; i < channelCount; i++)
                    channels[i] = new List<short>();

                // [Editor fix] stop at the end of the data; reads past it never end and ran out of memory
                while (reader.Position + 8 <= reader.Length)
                {
                    blockType = reader.ReadUShort();
                    blockSize = reader.ReadUShort(Endian.Big);

                    if (blockType == 0x45)
                        break;

                    uint samples = reader.ReadUInt(Endian.Big);
                    long available = (reader.Length - reader.Position) / (2 * channelCount);
                    if (samples > available)
                        samples = (uint)available;

                    for (int i = 0; i < samples; i++)
                    {
                        for (int j = 0; j < channelCount; j++)
                            channels[j].Add(reader.ReadShort(Endian.Big));
                    }
                }

                short[] outBuffer = new short[channels[0].Count * channelCount];
                for (int i = 0; i < channels[0].Count; i++)
                {
                    for (int j = 0; j < channelCount; j++)
                    {
                        outBuffer[(i * channelCount) + j] = channels[j][i];
                    }
                }

                return outBuffer;
            }
        }
    }
    public static class XAS
    {
        public static short[] Decode(byte[] soundBuffer)
        {
            using (NativeReader reader = new NativeReader(new MemoryStream(soundBuffer)))
            {
                ushort blockType = reader.ReadUShort();
                ushort blockSize = reader.ReadUShort(Endian.Big);
                byte compressionType = reader.ReadByte();

                int channelCount = (reader.ReadByte() >> 2) + 1;
                ushort sampleRate = reader.ReadUShort(Endian.Big);
                int totalSampleCount = reader.ReadInt(Endian.Big) & 0x00ffffff;

                List<short>[] channels = new List<short>[channelCount];
                for (int i = 0; i < channelCount; i++)
                    channels[i] = new List<short>();

                // [Editor fix] stop at the end of the data
                while (reader.Position + 8 <= reader.Length)
                {
                    blockType = reader.ReadUShort();
                    blockSize = reader.ReadUShort(Endian.Big);

                    if (blockType == 0x45)
                        break;

                    uint samples = reader.ReadUInt(Endian.Big);

                    byte[] buffer = null;
                    short[] blockBuffer = new short[32];
                    int[] consts1 = new int[4] { 0, 240, 460, 392 };
                    int[] consts2 = new int[4] { 0, 0, -208, -220 };

                    for (int i = 0; i < (blockSize / 76 / channelCount); i++)
                    {
                        for (int j = 0; j < channelCount; j++)
                        {
                            buffer = reader.ReadBytes(76);

                            for (int k = 0; k < 4; k++)
                            {
                                blockBuffer[0] = (short)(buffer[k * 4 + 0] & 0xF0 | buffer[k * 4 + 1] << 8);
                                blockBuffer[1] = (short)(buffer[k * 4 + 2] & 0xF0 | buffer[k * 4 + 3] << 8);

                                int index4 = (int)buffer[k * 4] & 0x0F;
                                int num10 = (int)buffer[k * 4 + 2] & 0x0F;
                                int index5 = 2;

                                while (index5 < 32)
                                {
                                    int num11 = ((int)buffer[12 + k + index5 * 2] & 240) >> 4;
                                    if (num11 > 7)
                                        num11 -= 16;

                                    int num12 = blockBuffer[index5 - 1] * consts1[index4] + blockBuffer[index5 - 2] * consts2[index4];

                                    // [Editor fix] limit the value before the cast, or loud samples flip to the other side
                                    blockBuffer[index5] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, num12 + (num11 << 20 - num10) + 128 >> 8));

                                    int num13 = (int)buffer[12 + k + index5 * 2] & 15;
                                    if (num13 > 7)
                                        num13 -= 16;

                                    int num14 = blockBuffer[index5] * consts1[index4] + blockBuffer[index5 - 1] * consts2[index4];

                                    blockBuffer[index5 + 1] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, num14 + (num13 << 20 - num10) + 128 >> 8));

                                    index5 += 2;
                                }

                                channels[j].AddRange(blockBuffer);
                            }

                            uint sampleSize = (samples < 128) ? samples : 128;
                            samples -= sampleSize;
                        }
                    }
                }

                short[] outBuffer = new short[channels[0].Count * channelCount];
                for (int i = 0; i < channels[0].Count; i++)
                {
                    for (int j = 0; j < channelCount; j++)
                    {
                        outBuffer[(i * channelCount) + j] = channels[j][i];
                    }
                }

                return outBuffer;
            }
        }
    }

    public class SoundDataTrack : INotifyPropertyChanged
    {
        public string Name { get; set; }
        public string Codec { get; set; }
        public double Duration { get; set; }
        public int SegmentCount { get; set; }
        public string Language { get; set; }
        public ImageSource WaveForm { get; set; }
        public int SampleRate { get; set; }
        public int ChannelCount { get; set; }
        public short[] Samples { get; set; }
        public uint LoopStart { get; set; }
        public uint LoopEnd { get; set; }
        public int VariationIndex { get; set; } = -1;
        internal float[] Peaks { get; set; }

        public double Progress { get => progress; set { progress = value; NotifyPropertyChanged(); } }
        private double progress;

        public event PropertyChangedEventHandler PropertyChanged;
        private void NotifyPropertyChanged([CallerMemberName] string propertyName = "")
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class SoundWave : IDisposable
    {
        private const int BufferFrames = 4096;
        private const int BuffersAhead = 3;

        public SoundDataTrack track;
        public event RoutedEventHandler OnFinishedPlaying;
        public long SampleCount => track.Samples.Length;
        public double Progress => FrameCount == 0 ? 0 : CurrentFrame / (double)FrameCount;

        // in seconds
        public double Place => CurrentFrame / (double)track.SampleRate;

        private long FrameCount => SampleCount / track.ChannelCount;
        private long CurrentFrame
        {
            get
            {
                long frame = firstFrame + voice.State.SamplesPlayed;
                long loopStart = track.LoopStart / track.ChannelCount, loopEnd = track.LoopEnd / track.ChannelCount;
                if (loops && loopEnd > loopStart && firstFrame < loopEnd && frame >= loopEnd)
                    frame = loopStart + (frame - loopStart) % (loopEnd - loopStart);
                return Math.Min(frame, FrameCount);
            }
        }

        private readonly object sync = new object();
        private readonly Queue<DataStream> queued = new Queue<DataStream>();
        private readonly SourceVoice voice;
        private readonly long firstFrame;
        private readonly bool loops;
        private long next;
        private bool isClosed;

        public SoundWave(SoundDataTrack inTrack, AudioPlayer player, double seconds = 0)
        {
            track = inTrack;
            loops = track.LoopEnd > track.LoopStart && track.LoopEnd <= SampleCount;
            firstFrame = Math.Max(0, Math.Min((long)(seconds * track.SampleRate), FrameCount - 1));
            next = firstFrame * track.ChannelCount;

            WaveFormatExtensible format = new WaveFormatExtensible(track.SampleRate, 16, track.ChannelCount);
            switch (track.ChannelCount)
            {
                case 2: format.ChannelMask = Speakers.FrontLeft | Speakers.FrontRight; break;
                case 4: format.ChannelMask = Speakers.FrontLeft | Speakers.FrontRight | Speakers.BackLeft | Speakers.BackRight; break;
                case 6: format.ChannelMask = Speakers.FrontLeft | Speakers.FrontRight | Speakers.FrontCenter | Speakers.LowFrequency | Speakers.BackLeft | Speakers.BackRight; break;
                default: format.ChannelMask = 0; break;
            }

            voice = new SourceVoice(player.AudioSystem, format, true);
            voice.SetOutputVoices(new VoiceSendDescriptor(player.OutputVoice));
            voice.BufferEnd += Voice_BufferEnd;

            lock (sync)
            {
                for (int i = 0; i < BuffersAhead; i++)
                    QueueBuffer();
            }

            voice.Start();
        }

        private void Voice_BufferEnd(IntPtr obj)
        {
            bool isDone;
            lock (sync)
            {
                if (isClosed)
                    return;
                if (queued.Count > 0)
                    queued.Dequeue().Dispose();
                QueueBuffer();
                isDone = queued.Count == 0;
            }
            if (isDone)
                OnFinishedPlaying?.Invoke(this, new RoutedEventArgs());
        }

        private void QueueBuffer()
        {
            if (next >= SampleCount)
                return;

            int count = BufferFrames * track.ChannelCount;
            if (!loops || next >= track.LoopEnd)
                count = (int)Math.Min(SampleCount - next, count);
            DataStream data = new DataStream(count * sizeof(short), true, true);
            for (int written = 0; written < count;)
            {
                long end = loops && next < track.LoopEnd ? track.LoopEnd : SampleCount;
                int part = (int)Math.Min(count - written, end - next);
                data.WriteRange(track.Samples, (int)next, part);
                written += part;
                next += part;
                if (loops && next == track.LoopEnd)
                    next = track.LoopStart;
            }

            // the buffer starts at the stream's position
            data.Position = 0;
            queued.Enqueue(data);
            voice.SubmitSourceBuffer(new AudioBuffer { Stream = data, AudioBytes = (int)data.Length, Flags = BufferFlags.None }, null);
        }

        public void Dispose()
        {
            lock (sync)
                isClosed = true;
            try
            {
                voice.Stop();
            }
            catch (SharpDX.SharpDXException)
            {
                // the speaker or headphones are gone
            }
            voice.DestroyVoice();
            voice.Dispose();
            while (queued.Count > 0)
                queued.Dequeue().Dispose();
        }
    }

    public class AudioPlayer : IDisposable
    {
        public XAudio2 AudioSystem { get; }
        public MasteringVoice OutputVoice { get; }
        public double Progress => currentSound?.Progress ?? 0.0;
        public double Place => currentSound?.Place ?? 0.0;
        public bool IsPlaying { get; private set; }
        // the speaker or headphones are gone, a new player finds the next ones
        public bool IsLost { get; private set; }

        private SoundWave currentSound;

        public AudioPlayer()
        {
            AudioSystem = new XAudio2();
            AudioSystem.CriticalError += (s, e) => IsLost = true;
            try
            {
                OutputVoice = new MasteringVoice(AudioSystem, 8);
            }
            catch
            {
                AudioSystem.Dispose();
                throw;
            }
        }

        public void PlaySound(SoundDataTrack track, double seconds = 0)
        {
            SoundDispose();

            IsPlaying = true;
            currentSound = new SoundWave(track, this, seconds);
            currentSound.OnFinishedPlaying += CurrentSound_OnFinishedPlaying;
        }

        private void CurrentSound_OnFinishedPlaying(object sender, RoutedEventArgs e)
        {
            if (sender == currentSound)
                IsPlaying = false;
        }

        public void SoundDispose()
        {
            IsPlaying = false;

            if (currentSound == null)
                return;

            var tmpSound = currentSound;
            currentSound = null;
            tmpSound.Dispose();
        }

        public void Dispose()
        {
            try
            {
                SoundDispose();
            }
            finally
            {
                OutputVoice.Dispose();
                AudioSystem.Dispose();
            }
        }
    }

    [TemplatePart(Name = PART_TracksListBox, Type = typeof(ListView))]
    [TemplatePart(Name = PART_TracksTable, Type = typeof(ListView))]
    [TemplatePart(Name = PART_SoundExportMenuItem, Type = typeof(MenuItem))]
    [TemplatePart(Name = PART_SoundImportMenuItem, Type = typeof(MenuItem))]
    public class FrostySoundDataEditor : FrostyAssetEditor
    {
        private const string PART_TracksListBox = "PART_TracksListBox";
        private const string PART_TracksTable = "PART_TracksTable";
        private const string PART_SoundExportMenuItem = "PART_SoundExportMenuItem";
        private const string PART_SoundImportMenuItem = "PART_SoundImportMenuItem";

        public static readonly DependencyProperty TracksListProperty = DependencyProperty.Register("TracksList", typeof(ObservableCollection<SoundDataTrack>), typeof(FrostySoundDataEditor), new FrameworkPropertyMetadata(null));
        public ObservableCollection<SoundDataTrack> TracksList
        {
            get => (ObservableCollection<SoundDataTrack>)GetValue(TracksListProperty);
            set => SetValue(TracksListProperty, value);
        }

        public static readonly DependencyProperty PlayerProperty = DependencyProperty.Register("Player", typeof(SoundPlayer), typeof(FrostySoundDataEditor), new FrameworkPropertyMetadata(null));
        public SoundPlayer Player
        {
            get => (SoundPlayer)GetValue(PlayerProperty);
            private set => SetValue(PlayerProperty, value);
        }

        public static readonly DependencyProperty CountTextProperty = DependencyProperty.Register("CountText", typeof(string), typeof(FrostySoundDataEditor), new FrameworkPropertyMetadata(""));
        public string CountText
        {
            get => (string)GetValue(CountTextProperty);
            private set => SetValue(CountTextProperty, value);
        }

        // no empty column for sounds without a language
        public static readonly DependencyProperty LanguageWidthProperty = DependencyProperty.Register("LanguageWidth", typeof(GridLength), typeof(FrostySoundDataEditor), new FrameworkPropertyMetadata(new GridLength(0)));
        public GridLength LanguageWidth
        {
            get => (GridLength)GetValue(LanguageWidthProperty);
            private set => SetValue(LanguageWidthProperty, value);
        }

        public bool IsPlaying => Player.IsPlaying;

        public ICommand ExportTrackCommand => new RelayCommand(o => SoundExportMenuItem_Click(this, null));
        public ICommand ImportTrackCommand => new RelayCommand(o => SoundImportMenuItem_Click(this, null));

        // the Original layout has a list of its own, only one of the two is on screen
        private ListView tracksList, tracksTable;
        private ListView tracksListBox => EditorLook.GetIsUnreal(this) ? tracksTable : tracksList;
        private bool bFirstTime = true;

        public FrostySoundDataEditor(ILogger inLogger) 
            : base(inLogger)
        {
            Player = new SoundPlayer(inLogger ?? App.Logger);
        }

        static FrostySoundDataEditor()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostySoundDataEditor), new FrameworkPropertyMetadata(typeof(FrostySoundDataEditor)));
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            tracksList = GetTemplateChild(PART_TracksListBox) as ListView;
            tracksTable = GetTemplateChild(PART_TracksTable) as ListView;
            foreach (ListView list in new[] { tracksList, tracksTable })
            {
                list.SelectionChanged += TracksListBox_SelectionChanged;
                list.MouseDoubleClick += TracksListBox_MouseDoubleClick;
                list.PreviewKeyDown += TracksListBox_PreviewKeyDown;
            }

            MenuItem mi = GetTemplateChild(PART_SoundExportMenuItem) as MenuItem;
            mi.Click += SoundExportMenuItem_Click;
            mi = GetTemplateChild(PART_SoundImportMenuItem) as MenuItem;
            mi.Click += SoundImportMenuItem_Click;
            Loaded += FrostySoundDataEditor_Loaded;

            TracksList = new ObservableCollection<SoundDataTrack>();
            ShowCount();
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != EditorLook.IsUnrealProperty || tracksTable == null)
                return;
            // the picked tracks go along to the other list
            List<object> picked = ((bool)e.NewValue ? tracksList : tracksTable).SelectedItems.Cast<object>().ToList();
            tracksListBox.SelectedItems.Clear();
            foreach (object track in picked)
                tracksListBox.SelectedItems.Add(track);
        }

        private void ShowCount()
        {
            CountText = TracksList.Count == 1 ? "1 track" : TracksList.Count + " tracks";
            LanguageWidth = new GridLength(TracksList.Any(track => !string.IsNullOrEmpty(track.Language)) ? 150 : 0);
        }

        private void TracksListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender == tracksListBox)
                Player.Pick(tracksListBox.SelectedItem as SoundDataTrack);
        }

        private void TracksListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || !((e.OriginalSource as FrameworkElement)?.DataContext is SoundDataTrack track))
                return;
            Player.Play(track, (e.OriginalSource as SoundWaveView)?.PlaceUnder(e) ?? 0);
            e.Handled = true;
        }

        private void TracksListBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None)
                return;
            if (e.Key == Key.Space)
                Player.PlayPause();
            else if (e.Key == Key.Left || e.Key == Key.Right)
                Player.Skip(e.Key == Key.Left ? -1 : 1);
            else
                return;
            e.Handled = true;
        }

        public override void Closed()
        {
            Player.Dispose();
        }

        private void FrostySoundDataEditor_Loaded(object sender, RoutedEventArgs e)
        {
            if (bFirstTime)
            {
                List<SoundDataTrack> tracks = null;
                FrostyTaskWindow.Show("Loading tracks", "", owner =>
                {
                    tracks = InitialLoad(owner);
                });

                // [Editor fix] null when loading failed
                if (tracks != null)
                {
                    foreach (var track in tracks)
                        TracksList.Add(track);
                    ShowCount();
                    tracksListBox.SelectedIndex = TracksList.Count > 0 ? 0 : -1;
                }

                bFirstTime = false;
            }
        }

        protected virtual List<SoundDataTrack> InitialLoad(FrostyTaskWindow task)
        {
            return new List<SoundDataTrack>();
        }

        private void SoundExportMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (!(tracksListBox.SelectedItem is SoundDataTrack track))
                return;

            FrostySaveFileDialog sfd = new FrostySaveFileDialog("Save WAV File", "WAV file (*.wav)|*.wav", "Sound", AssetEntry.Filename);

            if (!sfd.ShowDialog())
                return;

            for (int trackIndex = 0; trackIndex < tracksListBox.SelectedItems.Count; trackIndex++)
            {
                SoundDataTrack indexedTrack = (SoundDataTrack) tracksListBox.SelectedItems[trackIndex];
                String indexedFilename = sfd.FileName.Replace(".wav", " " + trackIndex + ".wav");
                SoundExportMenuItem_Export(indexedTrack, indexedFilename);
                if (FrostyTaskWindow.LastTaskFailed)
                    return;
                logger.Log("Exported {0} to {1}", AssetEntry.Name, indexedFilename);
            }
        }

        // whether an exported file names the loop and the speakers, for a game whose import reads them back
        protected virtual bool WritesDetails => false;

        private void SoundExportMenuItem_Export(SoundDataTrack track, String filename)
        {
            FrostyTaskWindow.Show("Exporting Sound", "", task =>
            {
                bool loop = WritesDetails && track.LoopEnd > 0;
                uint channels = (uint)track.ChannelCount;
                File.WriteAllBytes(filename, SoundWaveDecoder.ToWav(track.Samples, track.ChannelCount, track.SampleRate, loop ? track.LoopStart / channels : 0, loop ? track.LoopEnd / channels : 0, WritesDetails));
            });
        }

        private void SoundImportMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (tracksListBox.SelectedItem == null)
                return;

            FrostyOpenFileDialog ofd = new FrostyOpenFileDialog("Import Sound", "Audio Files (*.mp3; *.wav)|*.mp3; *.wav", "Sound");
            if (ofd.ShowDialog())
            {
                // [Editor fix] the progress window no longer passes errors on, so a failed import is taken back here
                Exception error = null;
                List<Action> undo = new List<Action>();
                FrostyTaskWindow.Show("Importing track", "", (task) =>
                {
                    try
                    {
                        ImportSound(ofd, task, undo);
                    }
                    catch (Exception exp)
                    {
                        error = exp;
                    }
                });
                if (error != null)
                {
                    foreach (Action step in undo)
                        step();
                    logger.LogError("Could not import {0}: {1}. The sound has not been changed.", Path.GetFileName(ofd.FileName), error.Message.Trim().TrimEnd('.'));
                }
            }
        }

        // [Fork] onto one track, or the only one
        public override bool ImportDropped(object over)
        {
            // a tab with the unmodified sound has tracks of its own
            SoundDataTrack track = over is SoundDataTrack hit && TracksList.Contains(hit) ? hit : TracksList.Count == 1 ? TracksList[0] : null;
            if (track == null)
            {
                App.NotificationManager.Show("Drop the file on the track it's for");
                return true;
            }
            tracksListBox.SelectedItems.Clear();
            tracksListBox.SelectedItem = track;
            SoundImportMenuItem_Click(this, null);
            return true;
        }

        private int SelectedVariation()
        {
            int index = 0;
            Dispatcher?.Invoke(() =>
            {
                // [Editor fix] the list leaves out tracks whose data is missing
                SoundDataTrack selected = tracksListBox.SelectedItem as SoundDataTrack;
                index = (selected != null && selected.VariationIndex >= 0) ? selected.VariationIndex : tracksListBox.SelectedIndex;
            });
            return index;
        }

        // [Editor fix] null after an import that did nothing
        protected virtual string ImportTrack(int index, string fileName, List<Action> undo)
        {
            logger.LogError("Importing isn't supported for this kind of sound yet");
            return null;
        }

        private void ImportSound(FrostyOpenFileDialog ofd, FrostyTaskWindow task, List<Action> undo)
        {
            int index = SelectedVariation();
            if (RootObject.GetType().GetProperty("RuntimeVariations") == null)
            {
                ProjectHistory.Name("Import into {0}");
                string note = ImportTrack(index, ofd.FileName, undo);
                if (note == null)
                    return;
                ShowImported(task, undo);
                Dispatcher?.Invoke(ReloadProperties);
                if (note != "")
                    logger.LogWarning(note);
                return;
            }

            dynamic soundWave = RootObject;
            dynamic variation = soundWave.RuntimeVariations[index];
            dynamic soundDataChunk = soundWave.Chunks[variation.ChunkIndex];
            ChunkAssetEntry chunkEntry = App.AssetManager.GetChunkEntry(soundDataChunk.ChunkId);

            // [Editor fix] replace only this variation's bytes and move the later segments of the same chunk
            int firstSegment = (int)variation.FirstSegmentIndex;
            byte[] chunkData;
            using (NativeReader chunkReader = new NativeReader(App.AssetManager.GetChunk(chunkEntry)))
                chunkData = chunkReader.ReadToEnd();

            long start;
            long end;
            HashSet<int> laterSegments;
            if (!SoundImport.FindRange(RootObject, index, chunkData.Length, out start, out end, out laterSegments))
            {
                logger.LogError("Can't import into track #{0}: another track of this sound uses the same audio data", index + 1);
                return;
            }

            // [Editor fix] the new track keeps the channels, sample rate and block size of the one it replaces
            int channels;
            int sampleRate;
            bool knownFormat = SoundImport.ReadFormat(chunkData, start, out channels, out sampleRate);

            short[] samples;
            bool cutOff;
            using (WaveStream stream = SoundImport.Open(ofd.FileName, out _, out _, out _))
            {
                ISampleProvider source = stream as ISampleProvider ?? stream.ToSampleProvider();
                int sourceChannels = source.WaveFormat.Channels;
                if (!knownFormat)
                {
                    // no track header to go by
                    int assetChannels = RootObject.GetType().GetProperty("ChannelCount") != null ? (int)soundWave.ChannelCount : 0;
                    channels = assetChannels > 0 ? assetChannels : sourceChannels;
                    sampleRate = source.WaveFormat.SampleRate <= 0x3FFFF ? source.WaveFormat.SampleRate : 48000;
                }
                if (channels > 64 || (sourceChannels != channels && (sourceChannels > 2 || channels > 2)))
                {
                    logger.LogError("Can't import into track #{0}: the file has {1} channels and the sound has {2}", index + 1, sourceChannels, channels);
                    return;
                }

                samples = SoundImport.Convert(source, channels, sampleRate, out cutOff);
            }

            if (samples.Length == 0)
            {
                logger.LogError("Can't import into track #{0}: the file has no audio", index + 1);
                return;
            }
            if (cutOff)
                logger.LogWarning("The imported sound is too long and was cut off after {0:0} seconds", SoundImport.MaxFrames / (double)sampleRate);

            int largestBlock = Math.Max(SoundImport.LargestBlock(chunkData, 0, chunkData.Length), SoundImport.LargestBlock(chunkData, start, chunkData.Length));
            byte[] resultBuf = SoundImport.WritePcm16(samples, channels, sampleRate, SoundImport.BlockFrames(largestBlock, channels));

            long sizeDiff = resultBuf.Length - (end - start);
            object oldLength = soundWave.Segments[firstSegment].SegmentLength;
            bool wasSeekable = soundWave.Seekable;

            resultBuf = SoundImport.Splice(chunkData, start, end, resultBuf);

            // [Editor fix] nothing is changed before this point, and what changes after it is remembered first
            Dispatcher?.Invoke(() =>
            {
                SoundImport.KeepEntry(chunkEntry, undo);
                SoundImport.KeepEntry(AssetEntry, undo);
            });
            SoundImport.KeepValues(RootObject, undo, "Seekable");
            SoundImport.KeepValues((object)soundDataChunk, undo, "ChunkSize");
            SoundImport.KeepValues((object)variation, undo, "SegmentCount", "FirstLoopSegmentIndex", "LastLoopSegmentIndex");
            foreach (object segment in soundWave.Segments)
                SoundImport.KeepValues(segment, undo, "SamplesOffset", "SeekTableOffset", "SegmentLength");

            // [Editor fix] the game jumps to each track inside the chunk, which fails on compressed data
            ProjectHistory.Name("Import into {0}");
            App.AssetManager.ModifyChunkUncompressed(chunkEntry.Id, resultBuf);

            Dispatcher?.Invoke(() => { (AssetEntry as EbxAssetEntry).LinkAsset(chunkEntry); });

            foreach (int seg in laterSegments)
            {
                object oldOffset = soundWave.Segments[seg].SamplesOffset;
                soundWave.Segments[seg].SamplesOffset = (dynamic)Convert.ChangeType(Convert.ToInt64(oldOffset) + sizeDiff, oldOffset.GetType());
            }
            soundDataChunk.ChunkSize = (uint)resultBuf.Length;

            // disable seekable data, not supported
            soundWave.Seekable = false;
            soundWave.Segments[variation.FirstSegmentIndex].SeekTableOffset = 4294967295;

            // [Editor fix] SegmentLength is the track's length in seconds
            soundWave.Segments[firstSegment].SegmentLength = (dynamic)Convert.ChangeType((samples.Length / channels) / (double)sampleRate, oldLength.GetType());

            variation.SegmentCount = (byte)1;
            variation.FirstLoopSegmentIndex = (byte)0;
            variation.LastLoopSegmentIndex = (byte)0;

            //}
            //else // new chunk code
            //{
            //    Guid chunkId = App.AssetManager.AddChunk(resultBuf);

            //    ChunkAssetEntry newEntry = App.AssetManager.GetChunkEntry(chunkId);
            //    newEntry.AddToBundles(chunkEntry.Bundles);

            //    soundDataChunk = TypeLibrary.CreateObject("SoundDataChunk");
            //    soundDataChunk.ChunkId = chunkId;

            //    soundWave.Chunks.Add(soundDataChunk);

            //    dynamic segment = TypeLibrary.CreateObject("SoundWaveVariationSegment");
            //    segment.SeekTableOffset = 4294967295;
            //    soundWave.Segments.Add(segment);

            //    dynamic variation = TypeLibrary.CreateObject("SoundWaveRuntimeVariation");
            //    variation.FirstSegmentIndex = (ushort)(soundWave.Segments.Count - 1);
            //    variation.SegmentCount = (byte)1;
            //    variation.ChunkIndex = (byte)(soundWave.Chunks.Count - 1);
            //    variation.Weight = (byte)100;
            //    soundWave.RuntimeVariations.Add(variation);
            //}

            ShowImported(task, undo);

            if (wasSeekable)
                logger.LogWarning("Track #{0}: this sound has seek tables, which the import doesn't rewrite. Seeking is now off for the whole sound", index + 1);
        }

        // the lengths and offsets in the properties come from the sound's res, which the import changed
        protected void ReloadProperties()
        {
            if (GetTemplateChild("PART_AssetPropertyGrid") is FrostyPropertyGrid propertyGrid)
            {
                object shown = propertyGrid.Object;
                propertyGrid.Object = null;
                propertyGrid.Object = shown;
            }
        }

        private void ShowImported(FrostyTaskWindow task, List<Action> undo)
        {
            Dispatcher?.Invoke(() => Player.Stop());
            List<SoundDataTrack> tracks = InitialLoad(task);

            Dispatcher?.Invoke(() =>
            {
                // [Editor fix] from here on the tab and the explorer can already show the sound as edited
                List<SoundDataTrack> oldTracks = TracksList.ToList();
                undo.Add(() =>
                {
                    // [Editor fix] it stays true when a handler throws, and later edits would be ignored
                    AssetModified = false;
                    if (!TracksList.SequenceEqual(oldTracks))
                        TracksList = new ObservableCollection<SoundDataTrack>(oldTracks);
                    try
                    {
                        InvokeOnAssetModified();
                    }
                    catch (Exception)
                    {
                    }
                });

                // mark asset as modified
                AssetModified = true;
                InvokeOnAssetModified();

                int picked = tracksListBox.SelectedIndex;
                TracksList.Clear();
                Player.Clear();
                foreach (var track in tracks)
                    TracksList.Add(track);
                if (picked >= 0 && picked < TracksList.Count)
                    tracksListBox.SelectedIndex = picked;
            });
        }
    }
}
