using Frosty.Core;
using FrostySdk.Interfaces;
using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SoundEditorPlugin
{
    // [Fork] plays the tracks of an open sound: pause, skip, drag to a place, volume
    public class SoundPlayer : INotifyPropertyChanged, IDisposable
    {
        private const string VolumeKey = "SoundVolume";
        // the wave form pictures are this wide
        private const double PictureWidth = 800;

        private readonly ILogger logger;
        private readonly DispatcherTimer placeTimer, saveTimer;
        private AudioPlayer audio;
        private SoundDataTrack track, picked;
        private double place;
        private bool isPlaying, isDragging, isMuted;
        private double volume;

        public event PropertyChangedEventHandler PropertyChanged;

        public ICommand PlayPauseCommand { get; }
        public ICommand StopCommand { get; }
        public ICommand BackCommand { get; }
        public ICommand ForwardCommand { get; }
        public ICommand MuteCommand { get; }

        public SoundPlayer(ILogger inLogger)
        {
            logger = inLogger;
            volume = Math.Max(0, Math.Min(Config.Get<float>(VolumeKey, 20.0f), 100));
            PlayPauseCommand = new RelayCommand(o => PlayPause());
            StopCommand = new RelayCommand(o => Stop());
            BackCommand = new RelayCommand(o => Skip(-1));
            ForwardCommand = new RelayCommand(o => Skip(1));
            MuteCommand = new RelayCommand(o => IsMuted = !IsMuted);
            placeTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
            placeTimer.Tick += (s, e) => FollowSound();
            saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            saveTimer.Tick += (s, e) => SaveVolume();
        }

        // the track that plays, or that Play starts
        public SoundDataTrack Track
        {
            get => track;
            private set
            {
                if (track == value)
                    return;
                if (track != null)
                    track.Progress = 0;
                track = value;
                Changed();
                Changed(nameof(Length));
                Changed(nameof(LengthText));
                Changed(nameof(SliderEnd));
                Changed(nameof(CanPlay));
            }
        }

        public bool HasPick => picked != null;
        public bool CanPlay => Length > 0;
        public bool CanStop => isPlaying || place > 0;

        public bool IsPlaying
        {
            get => isPlaying;
            private set
            {
                isPlaying = value;
                placeTimer.IsEnabled = value;
                Changed();
                Changed(nameof(CanStop));
            }
        }

        // both in seconds
        public double Length => LengthOf(track);
        public double SliderEnd => Length > 0 ? Length : 1;
        public double Place
        {
            get => place;
            private set
            {
                place = value;
                if (track != null)
                    track.Progress = Length > 0 ? value / Length * PictureWidth : 0;
                Changed();
                Changed(nameof(PlaceText));
                Changed(nameof(CanStop));
            }
        }

        public string PlaceText => TimeText(place);
        public string LengthText => TimeText(Length);

        private double SkipStep => Length > 30 ? 5 : 1;

        public double Volume
        {
            get => volume;
            set
            {
                volume = Math.Max(0, Math.Min(value, 100));
                isMuted = false;
                SetVolume();
                Config.Add(VolumeKey, (float)volume);
                saveTimer.Stop();
                saveTimer.Start();
                Changed();
                Changed(nameof(IsMuted));
            }
        }

        public bool IsMuted
        {
            get => isMuted;
            set
            {
                isMuted = value;
                SetVolume();
                Changed();
            }
        }

        public static double LengthOf(SoundDataTrack track) => track?.Samples == null || track.SampleRate <= 0 || track.ChannelCount <= 0 ? 0 : track.Samples.Length / track.ChannelCount / (double)track.SampleRate;

        private static string TimeText(double seconds)
        {
            TimeSpan time = TimeSpan.FromSeconds(seconds);
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}.{2}", (int)time.TotalMinutes, time.Seconds, time.Milliseconds / 100);
        }

        // another track picked in the list waits until the one that plays is done
        public void Pick(SoundDataTrack value)
        {
            picked = value;
            Changed(nameof(HasPick));
            if (!isPlaying && picked != null && picked != track)
                Show(picked);
        }

        private void Show(SoundDataTrack value)
        {
            place = 0;
            Track = value;
            Place = 0;
        }

        public void PlayPause()
        {
            if (isPlaying)
                Pause();
            else
                Play();
        }

        public void Play(SoundDataTrack other, double from)
        {
            if (other != track)
            {
                CloseSound();
                Show(other);
            }
            Place = Limit(from);
            Play();
        }

        private void Play()
        {
            if (!CanPlay)
                return;
            try
            {
                if (audio?.IsLost == true)
                    DropAudio();
                if (audio == null)
                    audio = new AudioPlayer();
                SetVolume();
                audio.PlaySound(track, place);
                IsPlaying = true;
            }
            catch (Exception e)
            {
                DropAudio();
                logger?.LogError("Could not play the sound. Windows has to have a speaker or headphones to play it on: {0}", e.Message.Trim());
            }
        }

        private void Pause()
        {
            FollowSound();
            CloseSound();
        }

        public void Stop()
        {
            CloseSound();
            Place = 0;
            if (picked != null && picked != track)
                Show(picked);
        }

        private void CloseSound()
        {
            try
            {
                audio?.SoundDispose();
            }
            catch
            {
                DropAudio();
            }
            if (isPlaying)
                IsPlaying = false;
        }

        // the next Play starts with a new one
        private void DropAudio()
        {
            AudioPlayer old = audio;
            audio = null;
            try
            {
                old?.Dispose();
            }
            catch
            {
                // the device it belonged to is gone
            }
            if (isPlaying)
                IsPlaying = false;
        }

        // all tracks are gone, such as after an import
        public void Clear()
        {
            CloseSound();
            picked = null;
            Changed(nameof(HasPick));
            Show(null);
        }

        private double Limit(double seconds) => Math.Max(0, Math.Min(seconds, Math.Max(0, Length - 0.01)));

        public void Skip(int direction) => Seek(place + direction * SkipStep);

        public void Seek(double seconds)
        {
            isDragging = false;
            Place = Limit(seconds);
            if (isPlaying)
                Play();
        }

        // shows the place under the mouse, the sound jumps there when the button is up
        public void Drag(double seconds)
        {
            isDragging = true;
            Place = Limit(seconds);
        }

        private void FollowSound()
        {
            if (!isPlaying || isDragging)
                return;
            if (audio.IsLost)
            {
                DropAudio();
                logger?.LogWarning("The sound stopped because its speaker or headphones are gone. Play goes on with the ones Windows uses now.");
            }
            else if (audio.IsPlaying)
                Place = Math.Min(audio.Place, Length);
            else
                Stop();
        }

        private void SetVolume() => audio?.OutputVoice.SetVolume(isMuted ? 0 : (float)(volume / 100.0));

        private void SaveVolume()
        {
            saveTimer.Stop();
            Config.Save();
        }

        public void Dispose()
        {
            if (saveTimer.IsEnabled)
                SaveVolume();
            DropAudio();
        }

        private void Changed([CallerMemberName] string name = "") => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    // [Fork] the bar with the place in the sound, to click and to drag
    public class SoundPlaceSlider : Slider
    {
        public static readonly DependencyProperty PlayerProperty = DependencyProperty.Register("Player", typeof(SoundPlayer), typeof(SoundPlaceSlider), new FrameworkPropertyMetadata(null));
        public SoundPlayer Player
        {
            get => (SoundPlayer)GetValue(PlayerProperty);
            set => SetValue(PlayerProperty, value);
        }

        private Track track;

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            track = GetTemplateChild("PART_Track") as Track;
        }

        // Track.ValueFromPoint is off until the thumb has been laid out again
        private double PlaceUnder(MouseEventArgs e)
        {
            double thumb = track.Thumb?.ActualWidth ?? 0, room = track.ActualWidth - thumb;
            return room <= 0 ? 0 : Math.Max(0, Math.Min(1, (e.GetPosition(track).X - thumb / 2) / room)) * Maximum;
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (track == null || Player == null || !CaptureMouse())
                return;
            Focus();
            Player.Drag(PlaceUnder(e));
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (IsMouseCaptured)
                Player.Drag(PlaceUnder(e));
            base.OnMouseMove(e);
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!IsMouseCaptured)
                return;
            ReleaseMouseCapture();
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            Player?.Seek(Player.Place);
        }

        // the slider's own keys would only move the thumb, so none of them gets through
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (Player == null || Keyboard.Modifiers != ModifierKeys.None)
                return;
            if (e.Key == Key.Left || e.Key == Key.Down || e.Key == Key.PageDown)
                Player.Skip(-1);
            else if (e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.PageUp)
                Player.Skip(1);
            else if (e.Key == Key.Home)
                Player.Seek(0);
            else if (e.Key == Key.Space)
                Player.PlayPause();
            else if (e.Key != Key.End)
                return;
            e.Handled = true;
        }
    }

    // [Fork] the wave form of a track, sharp at any width. A click or a drag jumps to that place
    public class SoundWaveView : FrameworkElement
    {
        private const int Bins = 4096;

        public static readonly DependencyProperty TrackProperty = DependencyProperty.Register("Track", typeof(SoundDataTrack), typeof(SoundWaveView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public SoundDataTrack Track
        {
            get => (SoundDataTrack)GetValue(TrackProperty);
            set => SetValue(TrackProperty, value);
        }

        // 0 to 800, as in the pictures
        public static readonly DependencyProperty PlaceProperty = DependencyProperty.Register("Place", typeof(double), typeof(SoundWaveView), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public double Place
        {
            get => (double)GetValue(PlaceProperty);
            set => SetValue(PlaceProperty, value);
        }

        public static readonly DependencyProperty PlayerProperty = DependencyProperty.Register("Player", typeof(SoundPlayer), typeof(SoundWaveView), new FrameworkPropertyMetadata(null));
        public SoundPlayer Player
        {
            get => (SoundPlayer)GetValue(PlayerProperty);
            set => SetValue(PlayerProperty, value);
        }

        private static readonly Brush waveBrush = Frozen(Color.FromRgb(0x5B, 0x7F, 0xFF));
        private static readonly Brush playedBrush = Frozen(Color.FromRgb(0x8A, 0xC8, 0x58));
        private static readonly Brush loopBrush = Frozen(Color.FromArgb(0x26, 0x5B, 0x7F, 0xFF));

        private Geometry shape;
        private short[] shapeSamples;
        private Size shapeSize;

        private static Brush Frozen(Color color)
        {
            Brush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        protected override void OnRender(DrawingContext context)
        {
            context.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            SoundDataTrack track = Track;
            double width = ActualWidth, height = ActualHeight;
            if (width < 4 || height < 4 || SoundPlayer.LengthOf(track) <= 0)
                return;

            if (shape == null || shapeSamples != track.Samples || shapeSize != RenderSize)
            {
                shape = GetShape(track, width, height);
                shapeSamples = track.Samples;
                shapeSize = RenderSize;
            }

            if (track.LoopEnd > track.LoopStart && track.LoopEnd <= track.Samples.Length)
                context.DrawRectangle(loopBrush, null, new Rect(track.LoopStart / (double)track.Samples.Length * width, 0, (track.LoopEnd - track.LoopStart) / (double)track.Samples.Length * width, height));
            context.DrawGeometry(waveBrush, null, shape);

            double at = Place / 800 * width;
            if (at <= 0)
                return;
            context.PushClip(new RectangleGeometry(new Rect(0, 0, at, height)));
            context.DrawGeometry(playedBrush, null, shape);
            context.Pop();
            context.DrawRectangle(playedBrush, null, new Rect(Math.Min(at, width - 2), 0, 2, height));
        }

        private static Geometry GetShape(SoundDataTrack track, double width, double height)
        {
            float[] peaks = track.Peaks ?? (track.Peaks = GetPeaks(track.Samples));
            int bins = peaks.Length / 2, columns = (int)Math.Min(width, bins);
            double middle = height / 2;
            Point[] points = new Point[columns * 2];
            for (int column = 0; column < columns; column++)
            {
                int first = (int)((long)column * bins / columns), last = Math.Max(first + 1, (int)((long)(column + 1) * bins / columns));
                float low = 0, high = 0;
                for (int bin = first; bin < last; bin++)
                {
                    low = Math.Min(low, peaks[bin * 2]);
                    high = Math.Max(high, peaks[bin * 2 + 1]);
                }
                double x = (column + 0.5) * width / columns;
                points[column] = new Point(x, middle - Math.Max(0.5, high * (middle - 1)));
                points[points.Length - 1 - column] = new Point(x, middle - Math.Min(-0.5, low * (middle - 1)));
            }

            StreamGeometry geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(points[0], true, true);
                context.PolyLineTo(points, false, false);
            }
            geometry.Freeze();
            return geometry;
        }

        // the lowest and the highest value of each piece of the sound, all channels together
        private static float[] GetPeaks(short[] samples)
        {
            int bins = Math.Max(1, Math.Min(Bins, samples.Length));
            float[] peaks = new float[bins * 2];
            for (int bin = 0; bin < bins; bin++)
            {
                int end = (int)((long)(bin + 1) * samples.Length / bins);
                short low = 0, high = 0;
                for (int i = (int)((long)bin * samples.Length / bins); i < end; i++)
                {
                    short value = samples[i];
                    if (value < low)
                        low = value;
                    else if (value > high)
                        high = value;
                }
                peaks[bin * 2] = low / 32768f;
                peaks[bin * 2 + 1] = high / 32768f;
            }
            return peaks;
        }

        public double PlaceUnder(MouseEventArgs e) => ActualWidth > 0 ? e.GetPosition(this).X / ActualWidth * SoundPlayer.LengthOf(Track) : 0;

        // on another track a click only picks it
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (Player != null && Player.Track == Track && Keyboard.Modifiers == ModifierKeys.None && e.ClickCount == 1 && CaptureMouse())
            {
                Player.Drag(PlaceUnder(e));
                e.Handled = true;
            }
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (IsMouseCaptured)
                Player.Drag(PlaceUnder(e));
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
                e.Handled = true;
            }
            base.OnMouseLeftButtonUp(e);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            Player?.Seek(Player.Place);
        }
    }
}
