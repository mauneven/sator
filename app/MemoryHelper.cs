using System.Runtime;
using System.Runtime.InteropServices;

namespace Sator;

/// Deterministic memory hygiene helpers for WinUI 3 + .NET 8:
/// Keeps active Working Set ultra-lean and reclaims working-set pages
/// after startup settles and whenever hidden to the system tray.
public static class MemoryHelper
{
    private static DateTime _lastSoftTrimUtc = DateTime.MinValue;

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSizeEx(
        IntPtr hProcess,
        IntPtr dwMinimumWorkingSetSize,
        IntPtr dwMaximumWorkingSetSize,
        uint flags);

    public static void TrimMemory(bool aggressive)
    {
        var now = DateTime.UtcNow;
        if (!aggressive && (now - _lastSoftTrimUtc).TotalSeconds < 25.0)
            return;
        _lastSoftTrimUtc = now;

        _ = Task.Run(() =>
        {
            try
            {
                if (aggressive)
                {
                    GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                }
                else
                {
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
                }

                SetProcessWorkingSetSizeEx(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1), 0);
            }
            catch { }
        });
    }
}
