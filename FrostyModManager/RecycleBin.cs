using FrostySdk;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace FrostyModManager
{
    // [Fork] sends files to the Recycle Bin (the trash on Linux); a file it can't take stays where it is
    internal static class RecycleBin
    {
        public static string Name => WineSupport.IsWine ? "trash" : "Recycle Bin";
        public static string Warning => WineSupport.IsWine ? "If the trash can't take a file, it stays where it is and is listed as not deleted."
            : "If your Recycle Bin is off or full, Windows may delete these files permanently.";

        private const uint FOF_SILENT = 0x0004;
        private const uint FOF_NOCONFIRMATION = 0x0010;
        private const uint FOF_ALLOWUNDO = 0x0040;
        private const uint FOF_NOERRORUI = 0x0400;
        private const uint FOF_NO_CONNECTED_ELEMENTS = 0x2000;
        private const uint FOF_WANTNUKEWARNING = 0x4000;
        private const uint FOFX_RECYCLEONDELETE = 0x00080000;
        private const uint FOFX_EARLYFAILURE = 0x00100000;

        private const uint TSF_DELETE_RECYCLE_IF_POSSIBLE = 0x80;
        private const int S_OK = 0;
        private const int E_ABORT = unchecked((int)0x80004004);

        // null when the file went to the Recycle Bin, otherwise the reason it didn't
        public static string Send(string path, IntPtr owner) => Send(path, owner, out _);

        // binCantTakeIt: this file never goes to the bin, so only a delete for good is left
        public static string Send(string path, IntPtr owner, out bool binCantTakeIt)
        {
            binCantTakeIt = false;
            path = Path.GetFullPath(path);
            if (!File.Exists(path))
                return "the file is no longer there";

            string problem = null;
            bool noBin = false;
            Thread thread = new Thread(() =>
            {
                try
                {
                    problem = WineSupport.IsWine ? SendWine(path) : SendWindows(path, owner, out noBin);
                }
                catch (Exception e)
                {
                    problem = e.Message;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            thread.Join();

            binCantTakeIt = noBin || (WineSupport.IsWine && problem != null);
            if (problem == null && File.Exists(path))
                problem = $"the {Name} didn't take it";
            return problem;
        }

        private static string SendWindows(string path, IntPtr owner, out bool noBin)
        {
            noBin = false;
            DeleteSink sink = new DeleteSink();
            IFileOperation operation = (IFileOperation)new FileOperation();
            object item = null;
            try
            {
                Guid itemId = typeof(IShellItem).GUID;
                int result = SHCreateItemFromParsingName(path, IntPtr.Zero, ref itemId, out item);
                if (result < 0)
                    return Describe(result);

                // Windows asks before it deletes a file the bin can't hold, e.g. one that is too big
                operation.SetOperationFlags(FOF_ALLOWUNDO | FOF_SILENT | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_NO_CONNECTED_ELEMENTS | FOF_WANTNUKEWARNING | FOFX_RECYCLEONDELETE | FOFX_EARLYFAILURE);
                if (owner != IntPtr.Zero)
                    operation.SetOwnerWindow(owner);
                operation.DeleteItem((IShellItem)item, sink);
                result = operation.PerformOperations();

                noBin = sink.NoBin || IsBinProblem(sink.Result) || IsBinProblem(result);
                if (sink.NoBin)
                    return "this drive has no Recycle Bin, or it's turned off";
                if (sink.DeletedForGood && !File.Exists(path))
                    return "it didn't fit in the Recycle Bin and Windows deleted it for good";
                if (sink.Result < 0)
                    return Describe(sink.Result);
                if (result < 0)
                    return Describe(result);
                return operation.GetAnyOperationsAborted() ? "it was cancelled" : null;
            }
            finally
            {
                if (item != null)
                    Marshal.FinalReleaseComObject(item);
                Marshal.FinalReleaseComObject(operation);
            }
        }

        // [Linux fix] Wine's own recycling can end in a permanent delete when the trash can't take the file, so the move is done here and nothing is ever deleted
        private static string SendWine(string path)
        {
            string trash = LinuxTrash();
            string unixPath = WineSupport.ToUnixPath(path);
            return trash == null || unixPath == null ? "the Linux trash folder couldn't be found" : MoveToTrash(path, trash, unixPath);
        }

        // the same folder Wine uses
        private static string LinuxTrash()
        {
            string dataHome = Environment.GetEnvironmentVariable("WINE_HOST_XDG_DATA_HOME") ?? Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (!string.IsNullOrEmpty(dataHome) && dataHome[0] == '/')
                return WineSupport.ToWindowsPath(dataHome.TrimEnd('/') + "/Trash");

            string home = Environment.GetEnvironmentVariable("WINEHOMEDIR") ?? "";
            if (home.StartsWith(@"\??\unix\", StringComparison.Ordinal))
                return WineSupport.ToWindowsPath(home.Substring(8).Replace('\\', '/').TrimEnd('/') + "/.local/share/Trash");
            return home.StartsWith(@"\??\", StringComparison.Ordinal) && home.Length > 6 && home[5] == ':' ? Path.Combine(home.Substring(4), ".local", "share", "Trash") : null;
        }

        // freedesktop.org trash: the file in files, where it came from in info
        internal static string MoveToTrash(string path, string trash, string unixPath)
        {
            string info = null;
            string target = null;
            try
            {
                Directory.CreateDirectory(Path.Combine(trash, "files"));
                Directory.CreateDirectory(Path.Combine(trash, "info"));

                string name = Path.GetFileName(path);
                for (int i = 2; File.Exists(Path.Combine(trash, "files", name)) || File.Exists(Path.Combine(trash, "info", name + ".trashinfo")); i++)
                    name = $"{Path.GetFileNameWithoutExtension(path)}.{i}{Path.GetExtension(path)}";

                string text = $"[Trash Info]\nPath={string.Join("/", unixPath.Split('/').Select(Uri.EscapeDataString))}\nDeletionDate={DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)}\n";
                string infoPath = Path.Combine(trash, "info", name + ".trashinfo");
                using (FileStream stream = new FileStream(infoPath, FileMode.CreateNew, FileAccess.Write))
                {
                    info = infoPath;
                    byte[] bytes = new UTF8Encoding(false).GetBytes(text);
                    stream.Write(bytes, 0, bytes.Length);
                }
                target = Path.Combine(trash, "files", name);
                File.Move(path, target);
                return null;
            }
            catch (Exception e)
            {
                if (info != null && File.Exists(path))
                {
                    File.Delete(info);
                    // a move to another drive can stop with part of the copy made; 0x50 and 0xB7: the file there isn't ours
                    if (target != null && (e.HResult & 0xFFFF) != 0x50 && (e.HResult & 0xFFFF) != 0xB7)
                        File.Delete(target);
                }
                return "it couldn't be moved to the trash: " + e.Message;
            }
        }

        // not "too big": Windows asks about that one, and a No keeps the file
        private static bool IsBinProblem(int result) => new[] { 0x80270036, 0x80270038, 0x8027003A }.Contains(unchecked((uint)result));

        private static string Describe(int result)
        {
            switch (unchecked((uint)result))
            {
                case 0x80070020:
                case 0x80070021:
                case 0x80270027:
                    return "another program is using it";
                case 0x80070005:
                case 0x80270021:
                    return "Windows doesn't allow it (access denied)";
                case 0x80270036:
                case 0x8027003A:
                    return "this drive has no Recycle Bin, or it's turned off";
                case 0x80270037:
                    return "it's too big for the Recycle Bin";
                case 0x80270038:
                    return "its path is too long for the Recycle Bin";
                default:
                    return Marshal.GetExceptionForHR(result)?.Message.Trim() ?? $"error 0x{result:X8}";
            }
        }

        private sealed class DeleteSink : IFileOperationProgressSink
        {
            public bool NoBin;
            public bool DeletedForGood;
            public int Result;

            // Windows leaves this flag out for a file it would delete for good
            public int PreDeleteItem(uint flags, IShellItem item)
            {
                if ((flags & TSF_DELETE_RECYCLE_IF_POSSIBLE) != 0)
                    return S_OK;
                NoBin = true;
                return E_ABORT;
            }

            public int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem recycled)
            {
                Result = result;
                DeletedForGood = result >= 0 && recycled == null;
                return S_OK;
            }

            public int StartOperations() => S_OK;
            public int FinishOperations(int result) => S_OK;
            public int PreRenameItem(uint flags, IShellItem item, string newName) => S_OK;
            public int PostRenameItem(uint flags, IShellItem item, string newName, int result, IShellItem created) => S_OK;
            public int PreMoveItem(uint flags, IShellItem item, IShellItem folder, string newName) => S_OK;
            public int PostMoveItem(uint flags, IShellItem item, IShellItem folder, string newName, int result, IShellItem created) => S_OK;
            public int PreCopyItem(uint flags, IShellItem item, IShellItem folder, string newName) => S_OK;
            public int PostCopyItem(uint flags, IShellItem item, IShellItem folder, string newName, int result, IShellItem created) => S_OK;
            public int PreNewItem(uint flags, IShellItem folder, string newName) => S_OK;
            public int PostNewItem(uint flags, IShellItem folder, string newName, string template, uint attributes, int result, IShellItem created) => S_OK;
            public int UpdateProgress(uint total, uint soFar) => S_OK;
            public int ResetTimer() => S_OK;
            public int PauseTimer() => S_OK;
            public int ResumeTimer() => S_OK;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object item);

        [ComImport, Guid("3ad05575-8857-4850-9277-11b85bdb8e09")]
        private class FileOperation
        {
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
        }

        // methods are in vtable order
        [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperation
        {
            uint Advise(IFileOperationProgressSink sink);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
            void SetProgressDialog([MarshalAs(UnmanagedType.IUnknown)] object dialog);
            void SetProperties([MarshalAs(UnmanagedType.IUnknown)] object properties);
            void SetOwnerWindow(IntPtr owner);
            void ApplyPropertiesToItem(IShellItem item);
            void ApplyPropertiesToItems([MarshalAs(UnmanagedType.IUnknown)] object items);
            void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressSink sink);
            void RenameItems([MarshalAs(UnmanagedType.IUnknown)] object items, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            void MoveItem(IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressSink sink);
            void MoveItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem folder);
            void CopyItem(IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressSink sink);
            void CopyItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem folder);
            void DeleteItem(IShellItem item, IFileOperationProgressSink sink);
            void DeleteItems([MarshalAs(UnmanagedType.IUnknown)] object items);
            void NewItem(IShellItem folder, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, IFileOperationProgressSink sink);
            [PreserveSig] int PerformOperations();
            [return: MarshalAs(UnmanagedType.Bool)] bool GetAnyOperationsAborted();
        }

        [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperationProgressSink
        {
            [PreserveSig] int StartOperations();
            [PreserveSig] int FinishOperations(int result);
            [PreserveSig] int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, int result, IShellItem created);
            [PreserveSig] int PreMoveItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int PostMoveItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName, int result, IShellItem created);
            [PreserveSig] int PreCopyItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int PostCopyItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName, int result, IShellItem created);
            [PreserveSig] int PreDeleteItem(uint flags, IShellItem item);
            [PreserveSig] int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem recycled);
            [PreserveSig] int PreNewItem(uint flags, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int PostNewItem(uint flags, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName, [MarshalAs(UnmanagedType.LPWStr)] string template, uint attributes, int result, IShellItem created);
            [PreserveSig] int UpdateProgress(uint total, uint soFar);
            [PreserveSig] int ResetTimer();
            [PreserveSig] int PauseTimer();
            [PreserveSig] int ResumeTimer();
        }
    }
}
