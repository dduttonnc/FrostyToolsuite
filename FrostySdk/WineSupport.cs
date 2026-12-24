using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace FrostySdk
{
    // [Linux fix] Proton 10 makes no Windows links and Wine deletes the target of a deleted Linux file link: file links are hard links, folder links Linux ones
    public static class WineSupport
    {
        private static readonly Lazy<string> s_version = new Lazy<string>(ReadVersion);

        public static bool IsWine => s_version.Value != null;
        public static string Version => s_version.Value;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string moduleName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, BestFitMapping = false)]
        private static extern IntPtr GetProcAddress(IntPtr module, string procName);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetProcessHeap();

        [DllImport("kernel32.dll")]
        private static extern bool HeapFree(IntPtr heap, uint flags, IntPtr memory);

        [DllImport("kernel32.dll", EntryPoint = "wine_get_unix_file_name", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr WineGetUnixFileName(string dosPath);

        [DllImport("kernel32.dll", EntryPoint = "wine_get_dos_file_name", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr WineGetDosFileName(byte[] unixPath);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcessW(string applicationName, StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes,
            bool inheritHandles, uint creationFlags, IntPtr environment, string currentDirectory, ref StartupInfo startupInfo, out ProcessInformation processInformation);

        [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateHardLinkNative(string fileName, string existingFileName, IntPtr securityAttributes);

        [DllImport("kernel32.dll")]
        private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll")]
        private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry entry);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry entry);

        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);

        [DllImport("kernel32.dll")]
        private static extern bool TerminateProcess(IntPtr process, uint exitCode);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr WineGetVersion();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void WineGetHostVersion(out IntPtr sysName, out IntPtr release);

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfo
        {
            public int cb;
            public IntPtr reserved, desktop, title;
            public int x, y, xSize, ySize, xCountChars, yCountChars, fillAttribute, flags;
            public short showWindow, reserved2Size;
            public IntPtr reserved2, stdInput, stdOutput, stdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInformation
        {
            public IntPtr process, thread;
            public int processId, threadId;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessEntry
        {
            public uint size, usage, processId;
            public IntPtr defaultHeapId;
            public uint moduleId, threads, parentProcessId;
            public int priority;
            public uint flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string exeFile;
        }

        private const uint CreateNoWindow = 0x08000000;
        private const uint SnapProcess = 0x00000002;
        private const uint ProcessTerminate = 0x0001;

        private static string ReadVersion()
        {
            try
            {
                IntPtr proc = GetProcAddress(GetModuleHandleW("ntdll.dll"), "wine_get_version");
                if (proc == IntPtr.Zero)
                    return null;
                IntPtr text = Marshal.GetDelegateForFunctionPointer<WineGetVersion>(proc)();
                return text == IntPtr.Zero ? "(unknown version)" : Marshal.PtrToStringAnsi(text);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string Describe()
        {
            string host = "Linux";
            try
            {
                IntPtr proc = GetProcAddress(GetModuleHandleW("ntdll.dll"), "wine_get_host_version");
                if (proc != IntPtr.Zero)
                {
                    Marshal.GetDelegateForFunctionPointer<WineGetHostVersion>(proc)(out IntPtr sysName, out IntPtr release);
                    host = $"{Marshal.PtrToStringAnsi(sysName)} {Marshal.PtrToStringAnsi(release)}";
                }
            }
            catch (Exception)
            {
            }

            string proton = null;
            try
            {
                string compatData = Environment.GetEnvironmentVariable("STEAM_COMPAT_DATA_PATH");
                string versionFile = string.IsNullOrEmpty(compatData) ? null : ToWindowsPath(compatData.TrimEnd('/') + "/version");
                if (versionFile != null && File.Exists(versionFile))
                    proton = File.ReadAllText(versionFile).Trim();
                else if (!string.IsNullOrEmpty(compatData))
                    proton = "unknown version";
            }
            catch (Exception)
            {
            }

            bool steamDeck = Environment.GetEnvironmentVariable("SteamDeck") == "1";
            return $"Linux: running on {host} through Wine {Version}"
                + (proton != null ? $", Proton {proton}" : ", not started by Steam (no Proton found)")
                + (steamDeck ? ", Steam Deck" : "")
                + ". ModData links to the game's files are hard links, folder links are Linux symbolic links.";
        }

        // [Linux fix] Proton's Xalia gamepad helper freezes Frosty's Installation Report. Only the copy in Frosty's own Proton session is closed
        public static string EndXalia()
        {
            if (!IsWine || Environment.GetEnvironmentVariable("FROSTY_KEEP_XALIA") == "1")
                return null;

            int found = 0, ended = 0;
            try
            {
                IntPtr snapshot = CreateToolhelp32Snapshot(SnapProcess, 0);
                if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))
                    return null;

                ProcessEntry entry = new ProcessEntry { size = (uint)Marshal.SizeOf(typeof(ProcessEntry)) };
                for (bool more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
                {
                    if (!string.Equals(entry.exeFile, "xalia.exe", StringComparison.OrdinalIgnoreCase))
                        continue;

                    found++;
                    IntPtr process = OpenProcess(ProcessTerminate, false, entry.processId);
                    if (process == IntPtr.Zero)
                        continue;
                    if (TerminateProcess(process, 0))
                        ended++;
                    CloseHandle(process);
                }
                CloseHandle(snapshot);
            }
            catch (Exception)
            {
            }

            if (found == 0)
                return null;
            return ended == found
                ? "Linux: closed Proton's Xalia gamepad helper for this Frosty session, because it can freeze Frosty's windows. To keep it, add FROSTY_KEEP_XALIA=1 to Frosty's Launch Options in Steam."
                : "Linux: could not close Proton's Xalia gamepad helper. If a Frosty window freezes, add PROTON_USE_XALIA=0 to Frosty's Launch Options in Steam.";
        }

        public static string ToUnixPath(string path) => ToUnixPath(path, false);

        // keepRoot: "Z:\" stays whole, since a bare "Z:" means the current folder on Z:
        private static string ToUnixPath(string path, bool keepRoot)
        {
            IntPtr buffer;
            try
            {
                string full = Path.GetFullPath(path);
                buffer = WineGetUnixFileName((keepRoot && full.Length <= 3) ? full : full.TrimEnd('\\', '/'));
            }
            catch (Exception)
            {
                return null;
            }
            if (buffer == IntPtr.Zero)
                return null;
            try
            {
                int length = 0;
                while (Marshal.ReadByte(buffer, length) != 0)
                    length++;
                byte[] bytes = new byte[length];
                Marshal.Copy(buffer, bytes, 0, length);
                return Encoding.UTF8.GetString(bytes);
            }
            finally
            {
                HeapFree(GetProcessHeap(), 0, buffer);
            }
        }

        public static string ToWindowsPath(string unixPath)
        {
            IntPtr buffer = WineGetDosFileName(Encoding.UTF8.GetBytes(unixPath + "\0"));
            if (buffer == IntPtr.Zero)
                return null;
            try
            {
                return Marshal.PtrToStringUni(buffer);
            }
            finally
            {
                HeapFree(GetProcessHeap(), 0, buffer);
            }
        }

        public static bool CreateHardLink(string link, string target, out int error)
        {
            bool made = CreateHardLinkNative(link, target, IntPtr.Zero);
            error = made ? 0 : Marshal.GetLastWin32Error();
            return made;
        }

        // key: the link, value: what it points to. False only when no link could be tried at all
        public static bool CreateFolderLinks(IList<KeyValuePair<string, string>> links, out string errors)
        {
            List<string> commands = new List<string>();
            List<string> skipped = new List<string>();
            foreach (KeyValuePair<string, string> link in links)
            {
                string linkPath = ToUnixPath(link.Key);
                string target = ToUnixPath(link.Value);
                if (linkPath == null || target == null)
                {
                    skipped.Add($"no Linux path for {(linkPath == null ? link.Key : link.Value)}");
                    continue;
                }

                // only an old link is replaced, never a real file or folder
                string l = Quote(linkPath);
                commands.Add($"[ -L {l} ] && rm -f -- {l}; if [ -e {l} ]; then echo \"already exists, not a link: \"{l} >&2; else t=$(readlink -f -- {Quote(target)}) || t={Quote(target)}; ln -s -- \"$t\" {l}; fi");
            }

            errors = null;
            if (commands.Count > 0 && !RunShell(commands, out _, out _, out errors))
                return false;
            if (skipped.Count > 0)
                errors = string.Join("\n", skipped) + (string.IsNullOrEmpty(errors) ? "" : "\n" + errors);
            return true;
        }

        // removes Linux links in and under a folder so a delete from Windows code never reaches the game; throws IOException if any are left
        // Windows code can't delete read-only files: hard links to the game's go here too (the game keeps its own), other files are made writable
        public static void PrepareDelete(string path)
        {
            if (!IsWine || string.IsNullOrEmpty(path))
                return;

            string unixPath = ToUnixPath(path);
            if (unixPath == null)
                throw new IOException($"Linux: no Linux path for {path}, not deleted");

            string p = Quote(unixPath);
            string[] commands =
            {
                $"if [ -L {p} ]; then rm -f -- {p}; elif [ -d {p} ]; then find {p} \\( -type l -o -type f -links +1 ! -perm -u+w \\) -exec rm -f -- {{}} +; find {p} -type f -links 1 ! -perm -u+w -exec chmod u+w -- {{}} +; fi",
                $"[ ! -L {p} ] && {{ [ ! -d {p} ] || [ -z \"$(find {p} -type l | head -n 1)\" ]; }}"
            };
            if (!RunShell(commands, out _, out int status, out string errors) || status != 0)
            {
                DiagnosticLog.Log($"Linux: could not remove the links in {unixPath} ({errors}), so it is not deleted");
                throw new IOException($"Linux links in {path} could not be removed, so it was not deleted. {errors}");
            }
        }

        // ModData never gets Linux file links from Frosty, so any found are another tool's and are removed before Frosty touches those files
        public static List<string> RemoveFileLinks(string folder)
        {
            List<string> removed = new List<string>();
            string unixPath = ToUnixPath(folder);
            if (unixPath == null)
                return removed;
            string p = Quote(unixPath);
            if (RunShell(new[] { $"[ ! -d {p} ] || find {p} -type l ! -exec test -d {{}} \\; -print -exec rm -f -- {{}} \\;" }, out string output, out _, out string errors) && output != null)
                removed.AddRange(output.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
            if (!string.IsNullOrEmpty(errors))
                DiagnosticLog.Log($"Linux: checking {unixPath} for file links: {errors}");
            return removed;
        }

        public static bool RemoveLink(string path)
        {
            string unixPath = ToUnixPath(path);
            if (unixPath == null)
                return false;
            string p = Quote(unixPath);
            return RunShell(new[] { $"[ -L {p} ] && rm -f -- {p}", $"[ ! -L {p} ]" }, out _, out int status, out _) && status == 0;
        }

        // e.g. ext2/ext3 for ext4, exfat, btrfs: links can't be made on exfat or vfat
        public static string DescribeFileSystem(string path)
        {
            string unixPath = ToUnixPath(path);
            if (unixPath == null || !RunShell(new[] { $"stat -f -c %T -- {Quote(unixPath)}" }, out string output, out _, out _))
                return "unknown";
            return string.IsNullOrWhiteSpace(output) ? "unknown" : output.Trim();
        }

        // native Steam's libraries, as Windows paths (the registry in Frosty's own prefix doesn't know them)
        public static List<string> SteamLibraries()
        {
            List<string> roots = new List<string>();
            List<string> libraries = new List<string>();
            try
            {
                string client = Environment.GetEnvironmentVariable("STEAM_COMPAT_CLIENT_INSTALL_PATH");
                if (!string.IsNullOrEmpty(client))
                    roots.Add(ToWindowsPath(client));

                string home = Environment.GetEnvironmentVariable("WINEHOMEDIR");
                if (!string.IsNullOrEmpty(home) && home.StartsWith(@"\??\") && home.Length > 6 && home[5] == ':')
                {
                    home = home.Substring(4);
                    roots.Add(Path.Combine(home, ".local", "share", "Steam"));
                    roots.Add(Path.Combine(home, ".steam", "steam"));
                    roots.Add(Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"));
                }

                foreach (string root in roots)
                {
                    if (root == null || !Directory.Exists(root))
                        continue;
                    libraries.Add(root);

                    string libraryFile = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                    if (!File.Exists(libraryFile))
                        continue;
                    foreach (Match match in Regex.Matches(File.ReadAllText(libraryFile), "\"path\"\\s+\"(/[^\"]*)\""))
                    {
                        string library = ToWindowsPath(match.Groups[1].Value.Replace("\\\\", "\\"));
                        if (library != null)
                            libraries.Add(library);
                    }
                }
            }
            catch (Exception e)
            {
                DiagnosticLog.Log($"Linux: could not read the Steam library list ({e.Message})");
            }
            return libraries;
        }

        private static readonly Lazy<string> s_hostDocuments = new Lazy<string>(FindHostDocuments);

        // [Linux fix] the Linux user's own Documents (or home) folder as a Windows path, or null: Proton's Documents is inside the prefix
        public static string HostDocuments => IsWine ? s_hostDocuments.Value : null;

        private static bool IsDrivePath(string path) => path != null && path.Length > 2 && path[1] == ':' && path[2] == '\\';

        private static string FindHostDocuments()
        {
            try
            {
                string home = Environment.GetEnvironmentVariable("WINEHOMEDIR");
                if (string.IsNullOrEmpty(home) || !home.StartsWith(@"\??\", StringComparison.Ordinal) || !IsDrivePath(home.Substring(4)))
                    return null;
                home = home.Substring(4).TrimEnd('\\');
                if (home.Length < 4 || !Directory.Exists(home))
                    return null;

                string documents = null;
                try
                {
                    // Wine 11 passes the Linux XDG_ variables on under another name
                    string config = Environment.GetEnvironmentVariable("WINE_HOST_XDG_CONFIG_HOME") ?? Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
                    string file = (!string.IsNullOrEmpty(config) && config[0] == '/')
                        ? ToWindowsPath(config.TrimEnd('/') + "/user-dirs.dirs")
                        : Path.Combine(home, ".config", "user-dirs.dirs");
                    string named = (IsDrivePath(file) && File.Exists(file)) ? UserDirsDocuments(File.ReadAllLines(file)) : null;
                    if (named != null)
                        documents = named.StartsWith("$HOME/", StringComparison.Ordinal) ? Path.Combine(home, named.Substring(6).Replace('/', '\\')) : ToWindowsPath(named);
                }
                catch (Exception e)
                {
                    DiagnosticLog.Log($"Linux: could not read the Documents folder's name ({e.Message})");
                    documents = null;
                }

                // a value of "$HOME/" means the desktop has no Documents folder
                if (IsDrivePath(documents))
                {
                    documents = documents.TrimEnd('\\');
                    if (documents.Length > 3 && !string.Equals(documents, home, StringComparison.OrdinalIgnoreCase) && Directory.Exists(documents))
                        return documents;
                }
                documents = Path.Combine(home, "Documents");
                return Directory.Exists(documents) ? documents : home;
            }
            catch (Exception e)
            {
                DiagnosticLog.Log($"Linux: could not find the Documents folder ({e.Message})");
                return null;
            }
        }

        // the last XDG_DOCUMENTS_DIR line's value: "$HOME/..." or a full Linux path
        private static string UserDirsDocuments(IEnumerable<string> lines)
        {
            string value = null;
            foreach (string line in lines)
            {
                Match match = Regex.Match(line, "^\\s*XDG_DOCUMENTS_DIR\\s*=\\s*\"((?:\\$HOME)?/(?:[^\"\\\\]|\\\\.)*)\"");
                if (match.Success)
                    value = Regex.Replace(match.Groups[1].Value, @"\\(.)", "$1");
            }
            return value;
        }

        // true only when the folder really is inside the Wine prefix Frosty runs in, links followed
        public static bool IsInPrefix(string folder)
        {
            try
            {
                // an NT path: \??\Z:\... or, when no drive reaches it, \??\unix\...
                string prefix = Environment.GetEnvironmentVariable("WINECONFIGDIR");
                if (!IsWine || string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(prefix) || !prefix.StartsWith(@"\??\", StringComparison.Ordinal))
                    return false;
                prefix = prefix.Substring(4);
                prefix = prefix.StartsWith(@"unix\", StringComparison.Ordinal) ? prefix.Substring(4).Replace('\\', '/') : (IsDrivePath(prefix) ? ToUnixPath(prefix) : null);
                string path = ToUnixPath(folder, true);
                if (string.IsNullOrEmpty(prefix) || path == null)
                    return false;

                string command = $"p=$(readlink -f -- {Quote(path)}) && c=$(readlink -f -- {Quote(prefix)}) && case \"$p/\" in \"$c\"/*) echo inside;; esac";
                return RunShell(new[] { command }, out string output, out _, out _) && output != null && output.Trim() == "inside";
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string Quote(string text) => "'" + text.Replace("'", "'\\''") + "'";

        // Wine starts a Linux program with no process handle, so the script writes its last command's exit status to a file when done
        private static bool RunShell(IList<string> commands, out string output, out int status, out string errors)
        {
            output = null;
            errors = null;
            status = -1;
            string folder = Path.Combine(Path.GetTempPath(), "FrostyLinux");
            string name = Guid.NewGuid().ToString("N");
            string script = Path.Combine(folder, name + ".sh");
            string outFile = Path.Combine(folder, name + ".out");
            string errFile = Path.Combine(folder, name + ".err");
            string doneFile = Path.Combine(folder, name + ".done");
            bool timedOut = false;

            try
            {
                Directory.CreateDirectory(folder);
                string shell = ToWindowsPath("/bin/sh");
                string unixScript = ToUnixPath(script);
                string unixOut = ToUnixPath(outFile);
                string unixErr = ToUnixPath(errFile);
                string unixDone = ToUnixPath(doneFile);
                if (shell == null || unixScript == null || unixOut == null || unixErr == null || unixDone == null)
                {
                    errors = "could not find /bin/sh or the temp folder from Wine";
                    return false;
                }

                StringBuilder text = new StringBuilder();
                text.Append($"exec >{Quote(unixOut)} 2>{Quote(unixErr)}\n");
                text.Append("unset LD_PRELOAD\n");
                foreach (string command in commands)
                    text.Append(command).Append('\n');
                text.Append($"echo $? >{Quote(unixDone)}.tmp && mv -f {Quote(unixDone)}.tmp {Quote(unixDone)}\n");
                File.WriteAllText(script, text.ToString(), new UTF8Encoding(false));

                StartupInfo startupInfo = new StartupInfo { cb = Marshal.SizeOf(typeof(StartupInfo)) };
                StringBuilder commandLine = new StringBuilder($"\"{shell}\" \"{unixScript}\"");
                if (!CreateProcessW(shell, commandLine, IntPtr.Zero, IntPtr.Zero, false, CreateNoWindow, IntPtr.Zero, null, ref startupInfo, out ProcessInformation info))
                {
                    errors = $"could not start /bin/sh (error {Marshal.GetLastWin32Error()})";
                    return false;
                }

                int timeout = 60000 + 100 * commands.Count;
                if (info.process != IntPtr.Zero)
                {
                    WaitForSingleObject(info.process, (uint)timeout);
                    CloseHandle(info.process);
                }
                if (info.thread != IntPtr.Zero)
                    CloseHandle(info.thread);

                for (int waited = 0; !File.Exists(doneFile) && waited < timeout; waited += 25)
                    Thread.Sleep(25);

                output = File.Exists(outFile) ? File.ReadAllText(outFile) : null;
                errors = File.Exists(errFile) ? File.ReadAllText(errFile).Trim() : null;
                if (!File.Exists(doneFile))
                {
                    errors = "the Linux script did not finish in time" + (string.IsNullOrEmpty(errors) ? "" : ": " + errors);
                    timedOut = true;
                    return false;
                }
                if (!int.TryParse(File.ReadAllText(doneFile).Trim(), out status))
                    status = -1;
                return true;
            }
            catch (Exception e)
            {
                errors = e.Message;
                return false;
            }
            finally
            {
                // a script still running keeps its files
                foreach (string file in timedOut ? new string[0] : new[] { script, outFile, errFile, doneFile, doneFile + ".tmp" })
                {
                    try
                    {
                        File.Delete(file);
                    }
                    catch (Exception)
                    {
                    }
                }
            }
        }
    }
}
