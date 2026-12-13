using Microsoft.Win32.SafeHandles;
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Frosty.Core
{
    // [DAI fix] asks Windows whether a drive has a seek penalty (a spinning disk), to pre-tick Slow storage
    public static class DriveSpeed
    {
        private const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
        private const int StorageDeviceSeekPenaltyProperty = 7;
        private const int PropertyStandardQuery = 0;
        private const uint FILE_SHARE_READ = 1;
        private const uint FILE_SHARE_WRITE = 2;
        private const uint OPEN_EXISTING = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct STORAGE_PROPERTY_QUERY
        {
            public int PropertyId;
            public int QueryType;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 1)]
            public byte[] AdditionalParameters;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DEVICE_SEEK_PENALTY_DESCRIPTOR
        {
            public uint Version;
            public uint Size;
            [MarshalAs(UnmanagedType.U1)]
            public bool IncursSeekPenalty;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle hDevice, uint dwIoControlCode, ref STORAGE_PROPERTY_QUERY lpInBuffer, int nInBufferSize, out DEVICE_SEEK_PENALTY_DESCRIPTOR lpOutBuffer, int nOutBufferSize, out int lpBytesReturned, IntPtr lpOverlapped);

        // the drive letter ("D:") of a path, or null for network and unfinished paths
        public static string DriveOf(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path))
                    return null;

                string root = Path.GetPathRoot(Path.GetFullPath(path));
                if (root.Length < 2 || root[1] != ':')
                    return null;
                return root.Substring(0, 2).ToUpperInvariant();
            }
            catch (Exception)
            {
                return null;
            }
        }

        // true for an SSD, false for a spinning disk, null when Windows can't tell (network drives, spanned volumes)
        public static bool? IsFast(string path)
        {
            try
            {
                string drive = DriveOf(path);
                if (drive == null)
                    return null;

                using (SafeFileHandle handle = CreateFile(@"\\.\" + drive, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (handle.IsInvalid)
                        return null;

                    STORAGE_PROPERTY_QUERY query = new STORAGE_PROPERTY_QUERY
                    {
                        PropertyId = StorageDeviceSeekPenaltyProperty,
                        QueryType = PropertyStandardQuery,
                        AdditionalParameters = new byte[1]
                    };
                    if (!DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY, ref query, Marshal.SizeOf(query), out DEVICE_SEEK_PENALTY_DESCRIPTOR result, Marshal.SizeOf(typeof(DEVICE_SEEK_PENALTY_DESCRIPTOR)), out int returned, IntPtr.Zero))
                        return null;
                    if (returned < 9)
                        return null;

                    return !result.IncursSeekPenalty;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
