using Frosty.Core;
using Frosty.Core.Windows;
using FrostySdk;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using NAudio.Wave;
using SoundEditorPlugin.Resources;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;

namespace SoundEditorPlugin
{
    public class FrostyNewWaveEditor : FrostySoundDataEditor
    {
        public FrostyNewWaveEditor()
            : base(null)
        {
        }

        public FrostyNewWaveEditor(ILogger inLogger)
            : base(inLogger)
        {
        }

        protected override bool WritesDetails => ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard);

        // sounds shown in a read-only tab, whose properties come from the game's own table
        private static readonly ConditionalWeakTable<object, object> s_originals = new ConditionalWeakTable<object, object>();

        public static bool IsOriginal(object root) => s_originals.TryGetValue(root, out _);

        // the task threads can't read AssetEntry themselves
        private EbxAssetEntry Entry => Dispatcher.Invoke(() => AssetEntry as EbxAssetEntry);

        public static NewWaveResource GetSound(string name, bool original = false)
        {
            byte[] data = GetData(App.AssetManager.GetResEntry(name.ToLower()), original);
            if (data == null)
                return null;

            NewWaveResource sound = new NewWaveResource();
            sound.Read(data);
            return sound;
        }

        public static byte[] GetChunk(Guid id) => GetData(App.AssetManager.GetChunkEntry(id), false);

        private static byte[] GetData(AssetEntry entry, bool original)
        {
            if (entry == null)
                return null;
            Stream stream = original ? App.AssetManager.GetOriginalAsset(entry) : App.AssetManager.GetAsset(entry);
            return stream != null ? NativeReader.ReadInStream(stream) : null;
        }

        protected override List<SoundDataTrack> InitialLoad(FrostyTaskWindow task)
        {
            List<SoundDataTrack> tracks = new List<SoundDataTrack>();
            EbxAssetEntry entry = Entry;
            // a read-only tab shows the game's own sound
            bool original = Dispatcher.Invoke(() => IsReadOnly);
            if (original && !IsOriginal(RootObject))
            {
                s_originals.Add(RootObject, null);
                Dispatcher.Invoke(ReloadProperties);
            }
            NewWaveResource sound = GetSound(entry.Name, original);
            if (sound == null)
            {
                logger.LogError("The sound data of {0} wasn't found", entry.Name);
                return tracks;
            }

            Dictionary<Guid, byte[]> chunks = new Dictionary<Guid, byte[]>();
            NewWaveDecoder decoder = new NewWaveDecoder(sound, id =>
            {
                if (!chunks.TryGetValue(id, out byte[] chunk))
                    chunks[id] = chunk = GetData(App.AssetManager.GetChunkEntry(id), original);
                return chunk;
            });

            int missingCount = 0;
            string language = BatchExporter.LanguageOf(entry);
            for (int i = 0; i < sound.Variations.Count; i++)
            {
                task.Update(status: "Loading track #" + (i + 1), progress: ((i + 1) / (double)sound.Variations.Count) * 100.0d);

                SoundDataTrack track = new SoundDataTrack { Name = "Track #" + (i + 1), VariationIndex = i, Language = language };
                string problem = decoder.Decode(track, out bool missing);
                if (missing)
                {
                    missingCount++;
                    continue;
                }
                if (problem != null)
                {
                    logger.LogError("Track #{0} can't be read: {1}", i + 1, problem);
                    continue;
                }

                FrostySoundWaveEditor.DrawWaveForm(track);
                tracks.Add(track);
            }

            if (missingCount > 0)
                logger.LogWarning("The audio of {0} of {1} tracks isn't in this install", missingCount, sound.Variations.Count);
            return tracks;
        }

        protected override string ImportTrack(int index, string fileName, List<Action> undo)
        {
            // the other games with these sounds haven't been checked yet
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
                return base.ImportTrack(index, fileName, undo);
            if (Dispatcher.Invoke(() => IsReadOnly))
                throw new InvalidDataException("this tab is read-only");

            EbxAssetEntry entry = Entry;
            NewWaveResource sound = GetSound(entry.Name);
            if (sound == null)
                throw new InvalidDataException("this sound has no sound data of its own");

            NewWaveImport import = new NewWaveImport(sound, GetSound(entry.Name, true), index, GetChunk);
            dynamic root = RootObject;
            import.KeepPeak = root.Normalization.ToString() == "SoundWaveNormalization_Peak";
            short[] samples = SoundImport.ReadFile(fileName, import.Channels, import.SampleRate, out int loopStart, out int loopEnd, out bool cutOff, out bool inWavOrder);
            // exports of older Editors are in the game's order and have a plain header
            if (inWavOrder)
                samples = SoundWaveDecoder.SwapChannels(samples, import.Channels, false);
            if (samples.Length == 0)
                throw new InvalidDataException("the file has no audio");

            List<string> notes = new List<string>();
            if (!inWavOrder && import.Channels == 6)
                notes.Add("the file doesn't name its speakers, so its six channels were taken in the game's order");
            int frames = samples.Length / import.Channels;
            if (cutOff)
                notes.Add($"the file is too long and was cut off after {frames / import.SampleRate} seconds");
            if (loopStart >= 0 && loopEnd > loopStart && loopEnd < frames && import.PartCount > 1)
            {
                Array.Resize(ref samples, loopEnd * import.Channels);
                notes.Add($"what comes after the loop in the file ({(frames - loopEnd) / (double)import.SampleRate:0.###} seconds) was left out");
                frames = loopEnd;
            }
            if (loopStart > 0 && import.PartCount < 2)
                notes.Add("this track has no separate loop part in the game, so if it loops, it starts over from the beginning");
            else if (loopStart < 0 && import.PartCount > 1 && import.LoopStart > 0)
            {
                // a file without loop points keeps the loop of the track it replaces
                bool fits = import.LoopStart < frames;
                loopStart = fits ? import.LoopStart : 0;
                notes.Add(fits ? $"the file has no loop point, so the loop starts at {import.LoopStart / (double)import.SampleRate:0.###} seconds, as in the original"
                    : "the file is shorter than the start of the original, so the whole track loops");
            }

            byte[] chunk = import.Replace(samples, Math.Max(0, loopStart));
            byte[] table = sound.SaveBytes();

            Guid chunkId = sound.Chunks[import.ChunkIndex].ChunkId;
            dynamic soundDataChunk = null;
            foreach (dynamic candidate in root.Chunks)
            {
                if (candidate.ChunkId == chunkId)
                    soundDataChunk = candidate;
            }
            if (soundDataChunk == null)
                throw new InvalidDataException("this sound doesn't list its own audio data");
            ChunkAssetEntry chunkEntry = App.AssetManager.GetChunkEntry(chunkId);
            ResAssetEntry resEntry = App.AssetManager.GetResEntry(entry.Name.ToLower());

            Dispatcher?.Invoke(() =>
            {
                SoundImport.KeepEntry(chunkEntry, undo);
                SoundImport.KeepEntry(resEntry, undo);
                SoundImport.KeepEntry(entry, undo);
            });
            SoundImport.KeepValues((object)soundDataChunk, undo, "ChunkSize");
            SoundImport.KeepValues(RootObject, undo, "IsSeekable");

            // the game jumps to each track inside the chunk, which fails on compressed data
            App.AssetManager.ModifyChunkUncompressed(chunkId, chunk);
            App.AssetManager.ModifyRes(resEntry.Name, table, resEntry.ResMeta);
            Dispatcher?.Invoke(() =>
            {
                entry.LinkAsset(chunkEntry);
                entry.LinkAsset(resEntry);
            });

            soundDataChunk.ChunkSize = (uint)chunk.Length;
            root.IsSeekable = false;

            return notes.Count > 0 ? $"Track #{index + 1}: {string.Join("; ", notes)}" : "";
        }
    }
}
