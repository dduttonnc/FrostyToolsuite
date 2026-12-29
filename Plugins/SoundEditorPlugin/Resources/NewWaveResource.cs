using Frosty.Core;
using FrostySdk;
using FrostySdk.Attributes;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Resources;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FrostySdk.Managers.Entries;

namespace SoundEditorPlugin.Resources
{
    #region EbxData
    [EbxClassMeta(EbxFieldType.Struct)]
    public class Variation
    {
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint VariationId { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint FirstSubtitleIndex { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint SubtitleCount { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint MemoryChunkIndex { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint StreamChunkIndex { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint FirstSegmentIndex { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint SegmentCount { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint FirstLoopSegmentIndex { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint LastLoopSegmentIndex { get; set; }
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float PeakSample { get; set; }

        [IsHidden]
        public bool HasMemoryChunk { get; set; }
        [IsHidden]
        public bool HasStreamChunk { get; set; }
    }
    [EbxClassMeta(EbxFieldType.Struct)]
    public class Segment
    {
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint SamplesOffset { get; set; }
        [EbxFieldMeta(EbxFieldType.Int32)]
        public uint SamplesOffsetFlag { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint SeekTableOffset { get; set; }
        [EbxFieldMeta(EbxFieldType.Int32)]
        public uint SeekTableFlag { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public float SegmentLength { get; set; }
    }
    [EbxClassMeta(EbxFieldType.Struct)]
    public class Chunk
    {
        [EbxFieldMeta(EbxFieldType.Guid)]
        public Guid ChunkId { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint ChunkSize { get; set; }
    }
    [EbxClassMeta(EbxFieldType.Struct)]
    public class Persistence
    {
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint SelectionParameterCount { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint RequiredVariationCount { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint DesiredVariationCount { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint Speed { get; set; }
        [DisplayName("2C40720C")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown00 { get; set; }
        [DisplayName("B355F9DD")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown01 { get; set; }
        [DisplayName("E230EDBE")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown02 { get; set; }
        [DisplayName("20AFEB30")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown03 { get; set; }
        [DisplayName("804D52B0")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown04 { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint WaterDepth { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint Material { get; set; }
        [DisplayName("1FFFFB8F")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown07 { get; set; }
        [DisplayName("E6CC1A67")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown08 { get; set; }
        [DisplayName("E8A87023")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown09 { get; set; }
        [DisplayName("FBB4809F")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown10 { get; set; }
        [DisplayName("7CCE9E8F")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown11 { get; set; }
        [DisplayName("8F3AEF43")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown12 { get; set; }
        [DisplayName("F6595120")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown13 { get; set; }
        [DisplayName("1B45F0F4")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown14 { get; set; }
        [DisplayName("37301D85")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown15 { get; set; }
        [DisplayName("7D4505A4")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown16 { get; set; }
        [DisplayName("C092D707")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown17 { get; set; }
        [DisplayName("E49FA414")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint unknown18 { get; set; }
    }
    [EbxClassMeta(EbxFieldType.Struct)]
    public class Subtitle
    {
        [EbxFieldMeta(EbxFieldType.CString)]
        public CString StringId { get; set; }
        [EbxFieldMeta(EbxFieldType.Float32)]
        public float Time { get; set; }
        [EbxFieldMeta(EbxFieldType.Int32)]
        public int AdditionalSubtitleInfoType { get; set; }
    }
    [EbxClassMeta(EbxFieldType.Struct)]
    public class Selection
    {
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint VariationId { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint VariationIndex { get; set; }
        [DisplayName("80268F2E")]
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public int unkown { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public int PreDelay { get; set; }
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool IsDay { get; set; }
    }
    [EbxClassMeta(EbxFieldType.Struct)]
    public class SelectionParameter
    {
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint ParameterId { get; set; }
        [EbxFieldMeta(EbxFieldType.UInt32)]
        public uint ParameterIndex { get; set; }
    }
    #endregion

    // [Fork] read and written through SoundBank, which leaves everything that wasn't changed as the game has it
    public class NewWaveResource : Resource
    {
        public List<Variation> Variations { get; set; } = new List<Variation>();
        public List<Chunk> Chunks { get; set; } = new List<Chunk>();
        public List<Segment> Segments { get; set; } = new List<Segment>();
        public List<SelectionParameter> SelectionParameters { get; set; } = new List<SelectionParameter>();
        public List<Selection> Selections { get; set; } = new List<Selection>();
        public List<Subtitle> Subtitles { get; set; } = new List<Subtitle>();
        public List<Persistence> Persistences { get; set; } = new List<Persistence>();

        private SoundBank m_bank;

        public override void Read(NativeReader reader, AssetManager am, ResAssetEntry entry, ModifiedResource modifiedData)
        {
            base.Read(reader, am, entry, modifiedData);
            Read(reader.ReadToEnd());
        }

        public void Read(byte[] data)
        {
            m_bank = new SoundBank(data);

            Fill("SelectionParameters", SelectionParameters, new Dictionary<string, Action<SelectionParameter, uint>>
            {
                ["ParameterIndex"] = (p, v) => p.ParameterIndex = v,
                ["ParameterId"] = (p, v) => p.ParameterId = v
            });
            Fill("Selection", Selections, new Dictionary<string, Action<Selection, uint>>
            {
                ["VariationId"] = (s, v) => s.VariationId = v,
                ["VariationIndex"] = (s, v) => s.VariationIndex = v,
                ["IsDay"] = (s, v) => s.IsDay = v != 0,
                ["PreDelay"] = (s, v) => s.PreDelay = (int)v,
                ["80268F2E"] = (s, v) => s.unkown = (int)v
            });
            Fill("Variations", Variations, new Dictionary<string, Action<Variation, uint>>
            {
                ["VariationId"] = (r, v) => r.VariationId = v,
                ["StreamChunkIndex"] = (r, v) => { r.StreamChunkIndex = v >> 1; r.HasStreamChunk = v != 0; },
                ["MemoryChunkIndex"] = (r, v) => { r.MemoryChunkIndex = v >> 1; r.HasMemoryChunk = v != 0; },
                ["FirstSegmentIndex"] = (r, v) => r.FirstSegmentIndex = v,
                ["FirstLoopSegmentIndex"] = (r, v) => r.FirstLoopSegmentIndex = v,
                ["LastLoopSegmentIndex"] = (r, v) => r.LastLoopSegmentIndex = v,
                ["SegmentCount"] = (r, v) => r.SegmentCount = v,
                ["SubtitleCount"] = (r, v) => r.SubtitleCount = v,
                ["FirstSubtitleIndex"] = (r, v) => r.FirstSubtitleIndex = v,
                ["PeakSample"] = (r, v) => r.PeakSample = ToFloat(v)
            });
            Fill("Segments", Segments, new Dictionary<string, Action<Segment, uint>>
            {
                ["Duration"] = (s, v) => s.SegmentLength = ToFloat(v),
                ["SeekTableOffset"] = (s, v) => { s.SeekTableFlag = v & 3; s.SeekTableOffset = v & ~3u; },
                ["SamplesOffset"] = (s, v) => { s.SamplesOffsetFlag = v & 3; s.SamplesOffset = v & ~3u; }
            });
            Fill("Chunks", Chunks, new Dictionary<string, Action<Chunk, uint>> { ["ChunkSize"] = (c, v) => c.ChunkSize = v });
            Guid[] ids = m_bank.GetGuids("Chunks", "ChunkId");
            for (int i = 0; i < Chunks.Count; i++)
                Chunks[i].ChunkId = ids[i];

            Fill("Subtitles", Subtitles, new Dictionary<string, Action<Subtitle, uint>>
            {
                ["Time"] = (s, v) => s.Time = ToFloat(v),
                ["AdditionalSubtitleInfoType"] = (s, v) => s.AdditionalSubtitleInfoType = (int)v
            });
            string[] stringIds = m_bank.GetStrings("Subtitles", "StringId");
            for (int i = 0; stringIds != null && i < Subtitles.Count; i++)
                Subtitles[i].StringId = stringIds[i];

            Fill("Persistence", Persistences, new Dictionary<string, Action<Persistence, uint>>
            {
                ["SelectionParameterCount"] = (p, v) => p.SelectionParameterCount = v,
                ["RequiredVariationCount"] = (p, v) => p.RequiredVariationCount = v,
                ["DesiredVariationCount"] = (p, v) => p.DesiredVariationCount = v,
                ["Speed"] = (p, v) => p.Speed = v,
                ["2C40720C"] = (p, v) => p.unknown00 = v,
                ["B355F9DD"] = (p, v) => p.unknown01 = v,
                ["E230EDBE"] = (p, v) => p.unknown02 = v,
                ["20AFEB30"] = (p, v) => p.unknown03 = v,
                ["804D52B0"] = (p, v) => p.unknown04 = v,
                ["WaterDepth"] = (p, v) => p.WaterDepth = v,
                ["Material"] = (p, v) => p.Material = v,
                ["1FFFFB8F"] = (p, v) => p.unknown07 = v,
                ["E6CC1A67"] = (p, v) => p.unknown08 = v,
                ["E8A87023"] = (p, v) => p.unknown09 = v,
                ["FBB4809F"] = (p, v) => p.unknown10 = v,
                ["7CCE9E8F"] = (p, v) => p.unknown11 = v,
                ["8F3AEF43"] = (p, v) => p.unknown12 = v,
                ["F6595120"] = (p, v) => p.unknown13 = v,
                ["1B45F0F4"] = (p, v) => p.unknown14 = v,
                ["37301D85"] = (p, v) => p.unknown15 = v,
                ["7D4505A4"] = (p, v) => p.unknown16 = v,
                ["C092D707"] = (p, v) => p.unknown17 = v,
                ["E49FA414"] = (p, v) => p.unknown18 = v
            });
        }

        // saves the audio side: variations, segments and chunk sizes
        public override byte[] SaveBytes()
        {
            Store("Variations", "StreamChunkIndex", Variations.Select(v => v.HasStreamChunk ? v.StreamChunkIndex << 1 | 1 : 0));
            Store("Variations", "MemoryChunkIndex", Variations.Select(v => v.HasMemoryChunk ? v.MemoryChunkIndex << 1 | 1 : 0));
            Store("Variations", "FirstSegmentIndex", Variations.Select(v => v.FirstSegmentIndex));
            Store("Variations", "FirstLoopSegmentIndex", Variations.Select(v => v.FirstLoopSegmentIndex));
            Store("Variations", "LastLoopSegmentIndex", Variations.Select(v => v.LastLoopSegmentIndex));
            Store("Variations", "SegmentCount", Variations.Select(v => v.SegmentCount));
            Store("Variations", "PeakSample", Variations.Select(v => ToBits(v.PeakSample)));
            Store("Segments", "Duration", Segments.Select(s => ToBits(s.SegmentLength)));
            Store("Segments", "SeekTableOffset", Segments.Select(s => s.SeekTableOffset | s.SeekTableFlag));
            Store("Segments", "SamplesOffset", Segments.Select(s => s.SamplesOffset | s.SamplesOffsetFlag));
            Store("Chunks", "ChunkSize", Chunks.Select(c => c.ChunkSize));
            return m_bank.ToArray();
        }

        private void Store(string set, string column, IEnumerable<uint> values)
        {
            if (m_bank.Get(set, column) != null)
                m_bank.SetUInts(set, column, values.ToArray());
        }

        private void Fill<T>(string set, List<T> rows, Dictionary<string, Action<T, uint>> columns) where T : new()
        {
            rows.Clear();
            int count = m_bank.RowCount(set);
            for (int i = 0; i < count; i++)
                rows.Add(new T());

            foreach (KeyValuePair<string, Action<T, uint>> column in columns)
            {
                // a column without a known name goes by its hash
                uint name = column.Key.Length == 8 && uint.TryParse(column.Key, NumberStyles.HexNumber, null, out uint hash) ? hash : SoundBank.Hash(column.Key);
                ulong[] values = m_bank.Get(set, name);
                for (int i = 0; values != null && i < count; i++)
                    column.Value(rows[i], (uint)values[i]);
            }
        }

        private static float ToFloat(uint bits) => BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
        private static uint ToBits(float value) => BitConverter.ToUInt32(BitConverter.GetBytes(value), 0);
    }

    public class NewWaveAssetOverride : BaseTypeOverride
    {
        [FieldIndex(0)]
        public BaseFieldOverride Chunks { get; set; }

        [EbxFieldMeta(EbxFieldType.Struct)]
        [FieldIndex(10)]
        public List<Variation> RuntimeVariations { get; set; }

        [EbxFieldMeta(EbxFieldType.Struct)]
        [FieldIndex(11)]
        public List<Selection> Selection { get; set; }

        [EbxFieldMeta(EbxFieldType.Struct)]
        [FieldIndex(12)]
        public List<SelectionParameter> SelectionParameters { get; set; }

        [EbxFieldMeta(EbxFieldType.Struct)]
        [FieldIndex(16)]
        public List<Segment> Segments { get; set; }

        [EbxFieldMeta(EbxFieldType.Struct)]
        [FieldIndex(17)]
        public List<Persistence> Persistence { get; set; }

        public override void Load()
        {
            dynamic og = Original;
            NewWaveResource res = FrostyNewWaveEditor.GetSound((string)og.Name, FrostyNewWaveEditor.IsOriginal((object)Original));
            // a duplicated sound has no res of its own
            if (res == null)
                return;
            SelectionParameters = res.SelectionParameters;
            Selection = res.Selections;
            RuntimeVariations = res.Variations;
            Segments = res.Segments;
            Persistence = res.Persistences;
        }
    }
    public class LocalizedWaveAssetOverride : BaseTypeOverride
    {
        [FieldIndex(0)]
        public BaseFieldOverride Chunks { get; set; }

        [EbxFieldMeta(EbxFieldType.Struct)]
        [FieldIndex(10)]
        public List<Variation> RuntimeVariations { get; set; }

        [EbxFieldMeta(EbxFieldType.Struct)]
        [FieldIndex(11)]
        public List<Selection> Selection { get; set; }

        [EbxFieldMeta(EbxFieldType.Struct)]
        [FieldIndex(12)]
        public List<SelectionParameter> SelectionParameters { get; set; }

        [EbxFieldMeta(EbxFieldType.Struct)]
        [FieldIndex(16)]
        public List<Segment> Segments { get; set; }

        [EbxFieldMeta(EbxFieldType.Struct)]
        [FieldIndex(17)]
        public List<Persistence> Persistence { get; set; }

        [EbxFieldMeta(EbxFieldType.Struct)]
        [FieldIndex(18)]
        public List<Subtitle> Subtitles { get; set; }

        public override void Load()
        {
            dynamic og = Original;
            NewWaveResource res = FrostyNewWaveEditor.GetSound((string)og.Name, FrostyNewWaveEditor.IsOriginal((object)Original));
            // a duplicated sound has no res of its own
            if (res == null)
                return;
            SelectionParameters = res.SelectionParameters;
            Selection = res.Selections;
            RuntimeVariations = res.Variations;
            Segments = res.Segments;
            Subtitles = res.Subtitles;
            Persistence = res.Persistences;
        }
    }
}
