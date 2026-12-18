using FrostySdk;
using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Frosty.Core
{
    // [DAV fix] Steam passes its own Windows compatibility mode on to a game it restarts,
    // and Frosty's loader files don't load in a game running in that mode
    public static class SteamCompatMode
    {
        // a Steam head, or a newer Steam patch Frosty doesn't know yet
        public static bool IsSteamCopy(string gamePath, uint head)
        {
            return GameVersions.DragonAgeTheVeilguardSteam.Contains((int)head)
                || (gamePath ?? "").IndexOf("\\steamapps\\", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // the compatibility mode Steam runs in, or null if none was found
        public static string Find()
        {
            bool readSteam = false;
            Process[] processes = new Process[0];
            try
            {
                processes = Process.GetProcessesByName("steam");
            }
            catch (Exception)
            {
            }

            foreach (Process steam in processes)
            {
                using (steam)
                {
                    try
                    {
                        if (!ReadEnvironmentVariable(steam.Id, "__COMPAT_LAYER", out string layer))
                            continue;
                        readSteam = true;
                        if (!string.IsNullOrWhiteSpace(layer))
                            return layer.Trim();
                    }
                    catch (Exception)
                    {
                    }
                }
            }

            // a running Steam with no layer wins over a stale registry entry
            if (readSteam)
                return null;

            foreach (RegistryKey hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                try
                {
                    using (RegistryKey key = hive.OpenSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers"))
                    {
                        foreach (string name in key?.GetValueNames() ?? new string[0])
                        {
                            if (Path.GetFileName(name).Equals("steam.exe", StringComparison.OrdinalIgnoreCase) && key.GetValue(name) is string layers)
                            {
                                layers = layers.TrimStart('~', ' ').Trim();
                                if (layers.Length > 0)
                                    return layers;
                            }
                        }
                    }
                }
                catch (Exception)
                {
                }
            }
            return null;
        }

        private const int ProcessQueryLimitedInformation = 0x1000;
        private const int ProcessVmRead = 0x10;

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessBasicInformation
        {
            public IntPtr ExitStatus;
            public IntPtr PebBaseAddress;
            public IntPtr AffinityMask;
            public IntPtr BasePriority;
            public IntPtr UniqueProcessId;
            public IntPtr InheritedFromUniqueProcessId;
        }

        [DllImport("ntdll.dll")]
        private static extern int NtQueryInformationProcess(IntPtr process, int infoClass, ref ProcessBasicInformation info, int length, out int returned);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(int access, bool inherit, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, IntPtr size, out IntPtr read);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        // reads the native (64-bit) environment block, which a 32-bit steam.exe also has
        private static bool ReadEnvironmentVariable(int processId, string variable, out string value)
        {
            value = null;
            if (!Environment.Is64BitProcess)
                return false;

            IntPtr process = OpenProcess(ProcessQueryLimitedInformation | ProcessVmRead, false, processId);
            if (process == IntPtr.Zero)
                return false;

            try
            {
                ProcessBasicInformation info = new ProcessBasicInformation();
                if (NtQueryInformationProcess(process, 0, ref info, Marshal.SizeOf(info), out _) != 0 || info.PebBaseAddress == IntPtr.Zero)
                    return false;

                // PEB.ProcessParameters, then RTL_USER_PROCESS_PARAMETERS.Environment
                IntPtr parameters = ReadPointer(process, info.PebBaseAddress + 0x20);
                IntPtr environment = parameters == IntPtr.Zero ? IntPtr.Zero : ReadPointer(process, parameters + 0x80);
                if (environment == IntPtr.Zero)
                    return false;

                string block = ReadBlock(process, environment);
                if (block.Length == 0)
                    return false;
                string prefix = variable + "=";
                foreach (string entry in block.Split('\0'))
                {
                    if (entry.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        value = entry.Substring(prefix.Length);
                        break;
                    }
                }
                return true;
            }
            finally
            {
                CloseHandle(process);
            }
        }

        private static IntPtr ReadPointer(IntPtr process, IntPtr address)
        {
            byte[] buffer = new byte[8];
            if (!ReadProcessMemory(process, address, buffer, (IntPtr)8, out _))
                return IntPtr.Zero;
            return (IntPtr)BitConverter.ToInt64(buffer, 0);
        }

        // reads page by page up to the double null at the end, so it never reads past the block
        private static string ReadBlock(IntPtr process, IntPtr address)
        {
            StringBuilder text = new StringBuilder();
            long current = address.ToInt64();
            byte[] page = new byte[4096];
            for (int total = 0; total < 256 * 1024;)
            {
                int size = (int)(4096 - (current % 4096));
                if (!ReadProcessMemory(process, (IntPtr)current, page, (IntPtr)size, out IntPtr read) || read.ToInt64() < 2)
                    break;

                int count = (int)read.ToInt64() & ~1;
                text.Append(Encoding.Unicode.GetString(page, 0, count));
                int end = text.ToString().IndexOf("\0\0", StringComparison.Ordinal);
                if (end >= 0)
                    return text.ToString(0, end);

                current += count;
                total += count;
            }
            return text.ToString();
        }
    }
}
