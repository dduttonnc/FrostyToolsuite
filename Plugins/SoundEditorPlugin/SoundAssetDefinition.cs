using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using SoundEditorPlugin.Resources;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace SoundEditorPlugin
{
    public class SoundWaveAssetOverride : BaseTypeOverride
    {
//#if FROSTY_DEVELOPER
        public BaseFieldOverride Chunks { get; set; }
        public BaseFieldOverride RuntimeVariations { get; set; }
        public BaseFieldOverride Segments { get; set; }
        public BaseFieldOverride Localization { get; set; }
        public BaseFieldOverride SubtitleStringIds { get; set; }
        public BaseFieldOverride Subtitles { get; set; }
//#else
        //[IsHidden]
        //public BaseFieldOverride Chunks { get; set; }
        //[IsHidden]
        //public BaseFieldOverride RuntimeVariations { get; set; }
        //[IsHidden]
        //public BaseFieldOverride Segments { get; set; }
        //[IsHidden]
        //public BaseFieldOverride Localization { get; set; }
        //[IsHidden]
        //public BaseFieldOverride SubtitleStringIds { get; set; }
        //[IsHidden]
        //public BaseFieldOverride Subtitles { get; set; }
//#endif
    }

    public class SoundAssetDefinition : AssetDefinition
    {
        protected static ImageSource imageSource = new ImageSourceConverter().ConvertFromString("pack://application:,,,/SoundEditorPlugin;component/Images/SoundFileType.png") as ImageSource;
        public override ImageSource GetIcon()
        {
            return imageSource;
        }
    }

    public class SoundWaveAssetDefinition : SoundAssetDefinition
    {
        public override string[] EditorImports => new[] { "wav", "mp3" };

        public override FrostyAssetEditor GetEditor(ILogger logger)
        {
            return new FrostySoundWaveEditor(logger);
        }

        // [Fork] batch export, one WAV per track
        public override BatchExportItemResult BatchExport(EbxAssetEntry entry, string basePath, BatchExportSettings settings)
        {
            EbxAsset asset = App.AssetManager.GetEbx(entry);
            if (asset == null)
                return BatchExportItemResult.Failed("its data wasn't found");

            dynamic soundWave = asset.RootObject;
            int trackCount = soundWave.RuntimeVariations.Count;
            if (trackCount == 0)
                return BatchExportItemResult.Skipped("it has no tracks");

            HashSet<int> otherLanguages = TracksInOtherLanguages(soundWave, settings.VoiceLanguage, out bool noneMatched);
            SoundWaveDecoder decoder = new SoundWaveDecoder(soundWave);
            Dictionary<Guid, byte[]> chunks = new Dictionary<Guid, byte[]>();
            return ExportTracks(entry, basePath, settings, trackCount, otherLanguages, noneMatched, i => Seconds(soundWave, soundWave.RuntimeVariations[i]), (int i, out string problem, out bool isMissing) =>
            {
                problem = null;
                dynamic variation = soundWave.RuntimeVariations[i];
                byte[] chunk = ReadChunk(soundWave.Chunks[(int)variation.ChunkIndex].ChunkId, chunks);
                isMissing = chunk == null;
                return isMissing ? null : DecodeTrack(decoder, i, chunk, out problem);
            });
        }

        // null for a track that can't be decoded, or whose audio isn't in this install
        protected delegate byte[] TrackReader(int index, out string problem, out bool isMissing);

        protected static BatchExportItemResult ExportTracks(EbxAssetEntry entry, string basePath, BatchExportSettings settings, int trackCount, HashSet<int> otherLanguages, bool noneMatched, Func<int, double> seconds, TrackReader readTrack)
        {
            // a crash inside the decoder closes the Editor, so the name is in the diagnostic log first
            FrostySdk.DiagnosticLog.Detail($"Batch export: decoding {entry.Name} ({trackCount} tracks)");
            FrostySdk.DiagnosticLog.Flush();
            List<string> files = new List<string>();
            List<string> notes = new List<string>();
            List<int> failed = new List<int>();
            string firstProblem = null;
            int wanted = 0;
            int missing = 0;
            int existing = 0;
            bool stopped = false;

            for (int i = 0; i < trackCount; i++)
            {
                if (otherLanguages.Contains(i))
                    continue;

                wanted++;
                string path = BatchExporter.TrackPath(basePath, i + 1, trackCount);
                if (settings.SkipExisting && BatchExporter.IsFinishedFile(path))
                {
                    existing++;
                    continue;
                }

                if (settings.ShouldStop())
                {
                    wanted--;
                    stopped = true;
                    break;
                }

                byte[] wav = null;
                string problem = null;
                try
                {
                    if (path.Length > BatchExporter.MaxPath)
                        throw new System.IO.PathTooLongException("path too long for Windows, pick a shorter export folder");

                    bool isMissing;
                    // minutes of music take hundreds of MB while they're decoded
                    if (seconds(i) > 60)
                    {
                        lock (s_longTrackLock)
                            wav = readTrack(i, out problem, out isMissing);
                    }
                    else
                        wav = readTrack(i, out problem, out isMissing);
                    if (isMissing)
                    {
                        missing++;
                        continue;
                    }
                }
                catch (Exception e)
                {
                    problem = e.Message;
                }

                if (problem != null)
                {
                    failed.Add(i + 1);
                    firstProblem = firstProblem ?? problem;
                    continue;
                }

                settings.Write(path, wav);
                files.Add(path);
            }

            if (failed.Count > 0)
                notes.Add($"{failed.Count} of {trackCount} tracks failed (track {string.Join(", ", failed.Take(10))}{(failed.Count > 10 ? " ..." : "")}): {firstProblem}");
            if (missing > 0)
                notes.Add(missing == wanted && !stopped ? "its audio isn't in this install, likely a language pack that isn't installed" : $"the audio of {missing} tracks isn't in this install");
            if (existing > 0)
                notes.Add(existing == wanted && !stopped ? "already there" : $"{existing} of {wanted} files were already there");
            if (otherLanguages.Count > 0)
                notes.Add($"{otherLanguages.Count} tracks in other languages left out");
            if (noneMatched)
                notes.Add($"no track is marked as {settings.VoiceLanguage}, so every language is exported");
            if (stopped)
                notes.Add("stopped before its last track");
            string note = string.Join("; ", notes);

            // a sound with some bad tracks keeps the good ones
            if (files.Count > 0)
                return BatchExportItemResult.Exported(files, note);
            return failed.Count > 0 ? BatchExportItemResult.Failed(note) : BatchExportItemResult.Skipped(note);
        }

        private static readonly object s_longTrackLock = new object();

        protected static byte[] ReadChunk(Guid id, Dictionary<Guid, byte[]> chunks)
        {
            if (!chunks.TryGetValue(id, out byte[] chunk))
            {
                ChunkAssetEntry entry = App.AssetManager.GetChunkEntry(id);
                System.IO.Stream stream = entry != null ? App.AssetManager.GetChunk(entry) : null;
                chunks[id] = chunk = stream != null ? NativeReader.ReadInStream(stream) : null;
            }
            return chunk;
        }

        private static byte[] DecodeTrack(SoundWaveDecoder decoder, int index, byte[] chunk, out string problem)
        {
            problem = null;
            SoundDataTrack track = new SoundDataTrack { VariationIndex = index };
            using (NativeReader reader = new NativeReader(new System.IO.MemoryStream(chunk)))
            {
                if (decoder.Decode(track, reader, false) >= 0)
                    problem = "its audio doesn't start with a sound header";
                else if (track.Samples.Length == 0)
                    problem = "it can't be decoded (" + (track.Codec ?? "unknown format") + ")";
            }
            return problem == null ? SoundWaveDecoder.ToWav(track.Samples, track.ChannelCount, track.SampleRate) : null;
        }

        private static double Seconds(dynamic soundWave, dynamic variation)
        {
            double seconds = 0;
            for (int i = 0; i < variation.SegmentCount; i++)
                seconds += (double)soundWave.Segments[(int)variation.FirstSegmentIndex + i].SegmentLength;
            return seconds;
        }

        // most voice sounds hold one language, but a few hold them all; empty when none of them is the wanted one
        private static HashSet<int> TracksInOtherLanguages(dynamic soundWave, string language, out bool noneMatched)
        {
            noneMatched = false;
            HashSet<int> others = new HashSet<int>();
            if (language == null || soundWave.Localization.Count < 2)
                return others;

            HashSet<int> wanted = new HashSet<int>();
            foreach (dynamic localization in soundWave.Localization)
            {
                PointerRef pointer = localization.Language;
                EbxAssetEntry entry = App.AssetManager.GetEbxEntry(pointer.External.FileGuid);
                dynamic languageObject = entry != null ? App.AssetManager.GetEbx(entry)?.GetObject(pointer.External.ClassGuid) : null;
                string name = languageObject != null ? (string)languageObject.__Id.ToString() : "";
                HashSet<int> tracks = name.IndexOf(language, StringComparison.OrdinalIgnoreCase) >= 0 ? wanted : others;
                for (int i = 0; i < localization.VariationCount; i++)
                    tracks.Add(i + (int)localization.FirstVariationIndex);
            }
            if (wanted.Count == 0)
            {
                noneMatched = true;
                others.Clear();
            }
            others.ExceptWith(wanted);
            return others;
        }

        public override BatchExportMeasure MeasureForBatchExport(EbxAssetEntry entry)
        {
            dynamic soundWave = App.AssetManager.GetEbx(entry).RootObject;
            double seconds = 0;
            foreach (dynamic variation in soundWave.RuntimeVariations)
            {
                if (App.AssetManager.GetChunkEntry(soundWave.Chunks[(int)variation.ChunkIndex].ChunkId) == null)
                    continue;
                seconds += Seconds(soundWave, variation);
            }
            // nearly every sound is 48 kHz
            return new BatchExportMeasure { WavBytes = (long)(seconds * 48000) * 2 * Math.Max(1, (int)soundWave.ChannelCount) + 2048L * soundWave.RuntimeVariations.Count };
        }
    }
    public class NewWaveAssetDefinition : SoundWaveAssetDefinition
    {
        public override FrostyAssetEditor GetEditor(ILogger logger)
        {
            return new FrostyNewWaveEditor(logger);
        }

        public override BatchExportItemResult BatchExport(EbxAssetEntry entry, string basePath, BatchExportSettings settings)
        {
            NewWaveResource sound = FrostyNewWaveEditor.GetSound(entry.Name);
            if (sound == null)
                return BatchExportItemResult.Failed("its data wasn't found");
            if (sound.Variations.Count == 0)
                return BatchExportItemResult.Skipped("it has no tracks");

            Dictionary<Guid, byte[]> chunks = new Dictionary<Guid, byte[]>();
            NewWaveDecoder decoder = new NewWaveDecoder(sound, id => ReadChunk(id, chunks));
            return ExportTracks(entry, basePath, settings, sound.Variations.Count, new HashSet<int>(), false, i => Seconds(sound, i), (int i, out string problem, out bool isMissing) =>
            {
                SoundDataTrack track = new SoundDataTrack { VariationIndex = i };
                problem = decoder.Decode(track, out isMissing);
                return problem != null ? null : SoundWaveDecoder.ToWav(track.Samples, track.ChannelCount, track.SampleRate, track.LoopStart / (uint)track.ChannelCount, track.LoopEnd / (uint)track.ChannelCount, true);
            });
        }

        private static double Seconds(NewWaveResource sound, int index)
        {
            return NewWaveDecoder.SegmentsOf(sound, sound.Variations[index]).Sum(s => (double)s.SegmentLength);
        }

        public override BatchExportMeasure MeasureForBatchExport(EbxAssetEntry entry)
        {
            NewWaveResource sound = FrostyNewWaveEditor.GetSound(entry.Name);
            if (sound == null)
                return null;

            dynamic root = App.AssetManager.GetEbx(entry).RootObject;
            double seconds = 0;
            for (int i = 0; i < sound.Variations.Count; i++)
            {
                Segment first = NewWaveDecoder.SegmentsOf(sound, sound.Variations[i]).FirstOrDefault();
                int chunk = first != null ? NewWaveDecoder.ChunkOf(sound.Variations[i], first.SamplesOffsetFlag) : -1;
                if (chunk >= 0 && App.AssetManager.GetChunkEntry(sound.Chunks[chunk].ChunkId) != null)
                    seconds += Seconds(sound, i);
            }
            // nearly every sound is 48 kHz
            return new BatchExportMeasure { WavBytes = (long)(seconds * 48000) * 2 * Math.Max(1, (int)root.ChannelCount) + 2048L * sound.Variations.Count };
        }
    }
    public class HarmonySampleBankAssetDefinition : SoundAssetDefinition
    {
        public override FrostyAssetEditor GetEditor(ILogger logger)
        {
            return new FrostyHarmonySampleBankEditor(logger);
        }
    }
    public class OctaneAssetDefinition : SoundAssetDefinition
    {
        public override FrostyAssetEditor GetEditor(ILogger logger)
        {
            return new FrostyOctaneSoundEditor(logger);
        }
    }
    public class ImpulseResponseAssetDefinition : SoundAssetDefinition
    {
        public override FrostyAssetEditor GetEditor(ILogger logger)
        {
            return new FrostyImpulseResponseEditor(logger);
        }
    }
}
