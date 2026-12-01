using System;
using System.Diagnostics;
using System.Threading;

namespace Frosty.Core
{
    // [DAI fix] lets a second Frosty see what this one is busy with; a mark is gone as soon as the process is
    public static class InstanceMarks
    {
        public const string ApplyingMods = "ApplyingMods";
        public const string WaitingForGame = "WaitingForGame";

        public static IDisposable Set(string mark)
        {
            try
            {
                return new EventWaitHandle(false, EventResetMode.ManualReset, Name(mark, Process.GetCurrentProcess().Id));
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static bool IsSet(string mark, int processId)
        {
            try
            {
                if (!EventWaitHandle.TryOpenExisting(Name(mark, processId), out EventWaitHandle handle))
                    return false;
                handle.Dispose();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string Name(string mark, int processId)
        {
            return $"Frosty.{mark}.{processId}";
        }
    }
}
