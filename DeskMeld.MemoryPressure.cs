using System;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;

// WPF/WinForms hosts and ConPTY teardown can keep large managed and native
// allocations reachable until their worker tasks and finalizers complete.
// Trim only after the last browser or terminal panel has been disposed.
internal static class ProcessMemoryPressure
{
    private static readonly Timer cleanupTimer = new Timer(Cleanup, null, Timeout.Infinite, Timeout.Infinite);
    private static int activePanels;
    private static int cleanupScheduled;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimumWorkingSetSize, IntPtr maximumWorkingSetSize);

    internal static void RegisterPanel() { Interlocked.Increment(ref activePanels); }

    internal static void UnregisterPanel()
    {
        if (Interlocked.Decrement(ref activePanels) > 0) return;
        Schedule();
    }

    private static void Schedule()
    {
        if (Interlocked.CompareExchange(ref cleanupScheduled, 1, 0) != 0) return;
        cleanupTimer.Change(1200, Timeout.Infinite);
    }

    private static void Cleanup(object state)
    {
        Interlocked.Exchange(ref cleanupScheduled, 0);
        if (Volatile.Read(ref activePanels) > 0) return;
        try
        {
            GC.Collect(2, GCCollectionMode.Forced, true, true);
            GC.WaitForPendingFinalizers();
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Forced, true, true);
            using (var process = Process.GetCurrentProcess())
                SetProcessWorkingSetSize(process.Handle, new IntPtr(-1), new IntPtr(-1));
        }
        catch (Exception error) { Trace.WriteLine(error); }
    }
}
