using Frosty.Core;
using FrostySdk;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Frosty.ModSupport
{
    // [Fork] a full drive closed Frosty in the middle of a build
    public static class DiskSpace
    {
        public const string OptionKey = "MinFreeSpaceGB";
        public const int DefaultMinimum = 10;

        public static long Minimum
        {
            get
            {
                // the Editor has no such option
                if (App.IsEditor)
                    return 0;
                if (!int.TryParse(Config.Get<string>(OptionKey, ""), out int gb) || gb < 0)
                    gb = DefaultMinimum;
                return gb * 1024L * 1024 * 1024;
            }
        }

        // null when Windows can't tell; the folder doesn't have to exist yet
        public static long? Free(string path)
        {
            try
            {
                string folder = Path.GetFullPath(path);
                while (folder != null && !Directory.Exists(folder))
                    folder = Path.GetDirectoryName(folder);
                if (folder == null)
                    return null;
                return GetDiskFreeSpaceEx(folder.TrimEnd('\\') + "\\", out ulong free, out _, out _) ? (long)Math.Min(free, long.MaxValue) : (long?)null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                return null;
            }
        }

        // Windows errors: disk full, 39 and 112
        public static bool IsFull(Exception e)
        {
            if (e is AggregateException all)
                return all.Flatten().InnerExceptions.Any(IsFull);
            return (e is IOException && ((e.HResult & 0xFFFF) == 112 || (e.HResult & 0xFFFF) == 39)) || (e?.InnerException != null && IsFull(e.InnerException));
        }

        // files that deleting the folder gives back; links into the game don't count (hard links under Wine)
        public static long SizeOf(string folder)
        {
            long size = 0;
            try
            {
                foreach (FileSystemInfo item in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                {
                    if (item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        continue;
                    if (!(item is FileInfo file))
                        size += SizeOf(item.FullName);
                    else if (!WineSupport.IsWine || FrostyModExecutor.GetLinkCount(file.FullName) <= 1)
                        size += file.Length;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
            return size;
        }

        public static string Text(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024)
                return $"{bytes / (1024.0 * 1024 * 1024):0.0} GB";
            return $"{Math.Max(0, bytes) / (1024 * 1024)} MB";
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetDiskFreeSpaceEx(string lpDirectoryName, out ulong lpFreeBytesAvailable, out ulong lpTotalNumberOfBytes, out ulong lpTotalNumberOfFreeBytes);
    }

    public class LowDiskSpaceException : IOException
    {
        public LowDiskSpaceException(string message) : base(message, unchecked((int)0x80070070))
        {
        }
    }
}
