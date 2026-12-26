using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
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

            SoundWaveDecoder decoder = new SoundWaveDecoder(soundWave);
            Dictionary<Guid, byte[]> chunks = new Dictionary<Guid, byte[]>();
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

                    dynamic variation = soundWave.RuntimeVariations[i];
                    Guid chunkId = soundWave.Chunks[(int)variation.ChunkIndex].ChunkId;
                    if (!chunks.TryGetValue(chunkId, out byte[] chunk))
                    {
                        ChunkAssetEntry chunkEntry = App.AssetManager.GetChunkEntry(chunkId);
                        System.IO.Stream stream = chunkEntry != null ? App.AssetManager.GetChunk(chunkEntry) : null;
                        chunk = stream != null ? NativeReader.ReadInStream(stream) : null;
                        chunks[chunkId] = chunk;
                    }
                    if (chunk == null)
                    {
                        missing++;
                        continue;
                    }

                    // minutes of music take hundreds of MB while they're decoded
                    if (Seconds(soundWave, variation) > 60)
                    {
                        lock (s_longTrackLock)
                            wav = DecodeTrack(decoder, i, chunk, out problem);
                    }
                    else
                        wav = DecodeTrack(decoder, i, chunk, out problem);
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
    public class NewWaveAssetDefinition : SoundAssetDefinition
    {
        public override FrostyAssetEditor GetEditor(ILogger logger)
        {
            return new FrostyNewWaveEditor(logger);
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
