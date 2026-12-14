using System;
using System.Collections.Generic;

namespace Frosty.Core
{
    // [DAI fix] one set of choices for a whole batch export
    public class BatchExportSettings
    {
        public string MeshFormat { get; set; } = "fbx";
        public string TextureFormat { get; set; } = "png";
        public bool AlphaTexturesAsTga { get; set; } = true;

        public string FbxVersion { get; set; } = "FBX_2012";
        public string Scale { get; set; } = "Meters";
        public bool FlattenHierarchy { get; set; } = true;
        public bool ExportSingleLod { get; set; } = true;

        // set by the batch exporter: hands a finished file to its writer thread; null writes straight away
        public Action<string, byte[]> WriteFile { get; set; }

        public BatchExportSettings Copy() => (BatchExportSettings)MemberwiseClone();

        public void Write(string path, byte[] data)
        {
            if (WriteFile != null)
                WriteFile(path, data);
            else
                System.IO.File.WriteAllBytes(path, data);
        }
    }

    // experiment: time spent per mesh phase, summed over all threads
    public static class BatchExportTiming
    {
        public static readonly string[] Names = { "ebx+res", "chunks", "waiting for FBX", "FBX setup", "skeleton", "building", "writing file", "of building: vertices", "triangles", "edges+smoothing", "skin+bind pose", "decoding before the lock", "of writing: open file", "export", "close file", "FBX cleanup" };
        public const int Load = 0, Chunks = 1, Wait = 2, Setup = 3, Skeleton = 4, Build = 5, Write = 6, BuildVertices = 7, BuildTriangles = 8, BuildEdges = 9, BuildSkin = 10, Decode = 11, WriteOpen = 12, WriteExport = 13, WriteClose = 14, WriteCleanup = 15;
        private static readonly long[] s_ticks = new long[16];

        // experiment: FBX array compression level, -1 = the library's own setting
        public static int FbxCompressLevel = -1;
        public static bool BulkArrays;
        public static bool DecodeFirst;
        public static string FbxSettingsSeen;

        public static void Add(int phase, System.Diagnostics.Stopwatch watch)
        {
            System.Threading.Interlocked.Add(ref s_ticks[phase], watch.Elapsed.Ticks);
            watch.Restart();
        }

        // for parts of a phase, without restarting the phase's own watch
        public static void AddPart(int phase, System.Diagnostics.Stopwatch part)
        {
            System.Threading.Interlocked.Add(ref s_ticks[phase], part.Elapsed.Ticks);
            part.Restart();
        }

        public static void Reset()
        {
            for (int i = 0; i < s_ticks.Length; i++)
                System.Threading.Interlocked.Exchange(ref s_ticks[i], 0);
            FbxSettingsSeen = null;
        }

        public static string Summary()
        {
            List<string> parts = new List<string>();
            for (int i = 0; i < s_ticks.Length; i++)
                parts.Add($"{Names[i]} {System.TimeSpan.FromTicks(System.Threading.Interlocked.Read(ref s_ticks[i])).TotalSeconds:0.0} s");
            string fbx = "; FBX compression " + (FbxCompressLevel < 0 ? "default" : FbxCompressLevel.ToString());
            if (FbxSettingsSeen != null)
                fbx += " (" + FbxSettingsSeen + ")";
            return string.Join(", ", parts) + fbx;
        }
    }

    // [DAI fix] raw sizes for the rough disk space estimate
    public class BatchExportMeasure
    {
        public long Pixels { get; set; }
        public long DdsBytes { get; set; }
        public long FirstLodBytes { get; set; }
        public long AllLodBytes { get; set; }
    }

    public enum BatchExportStatus
    {
        NotSupported,
        Exported,
        Skipped,
        Failed
    }

    public class BatchExportItemResult
    {
        public BatchExportStatus Status { get; private set; }
        public string Message { get; private set; }
        public List<string> Files { get; } = new List<string>();
        public bool SavedAsFallback { get; private set; }

        private BatchExportItemResult(BatchExportStatus status, string message)
        {
            Status = status;
            Message = message ?? "";
        }

        public static BatchExportItemResult NotSupported() => new BatchExportItemResult(BatchExportStatus.NotSupported, "This kind of asset can't be batch exported yet");
        public static BatchExportItemResult Skipped(string reason) => new BatchExportItemResult(BatchExportStatus.Skipped, reason);
        public static BatchExportItemResult Failed(string reason) => new BatchExportItemResult(BatchExportStatus.Failed, reason);

        public static BatchExportItemResult Exported(IEnumerable<string> files, string note = "")
        {
            BatchExportItemResult result = new BatchExportItemResult(BatchExportStatus.Exported, note);
            result.Files.AddRange(files);
            return result;
        }

        // exported, but not in the chosen format (a texture the converter can't read goes out as DDS)
        public static BatchExportItemResult ExportedAsFallback(IEnumerable<string> files, string note)
        {
            BatchExportItemResult result = Exported(files, note);
            result.SavedAsFallback = true;
            return result;
        }
    }
}
