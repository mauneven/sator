using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;

namespace Sator;

/// Deterministic memory hygiene helpers for WinUI 3 + .NET 8:
/// Keeps active Working Set ultra-lean with coalesced compacting GC + OS working-set trimming
/// after startup settles and whenever minimized or hidden to the system tray.
public static class MemoryHelper
{
    private static long _lastSoftTrimTicks;
    private static int _trimInFlight;

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSizeEx(
        IntPtr hProcess,
        IntPtr dwMinimumWorkingSetSize,
        IntPtr dwMaximumWorkingSetSize,
        uint flags);

    public static void ScheduleStartupTrim(Func<bool> isClosed)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                // Stage 1: Compact managed startup heap + reclaim OS pages once Frame 1 & initial snapshot settle
                await Task.Delay(1500).ConfigureAwait(false);
                if (isClosed()) return;
                TrimMemoryCore(aggressive: true);

                // Stage 2: Sweep post-startup StoreContext, protocol registration, and initial DHT/JIT pages
                await Task.Delay(3500).ConfigureAwait(false);
                if (isClosed()) return;
                TrimMemoryCore(aggressive: true);
            }
            catch { }
        });
    }

    public static void TrimMemory(bool aggressive)
    {
        long nowTicks = Environment.TickCount64;
        if (!aggressive)
        {
            long prev = Volatile.Read(ref _lastSoftTrimTicks);
            if (prev != 0 && (nowTicks - prev) < 25_000)
                return;
            Volatile.Write(ref _lastSoftTrimTicks, nowTicks);
        }

        _ = Task.Run(() => TrimMemoryCore(aggressive));
    }

    private static void TrimMemoryCore(bool aggressive)
    {
        if (Interlocked.Exchange(ref _trimInFlight, 1) != 0)
            return;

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
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: true, compacting: true);
            }

            SetProcessWorkingSetSizeEx(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1), 0);
        }
        catch { }
        finally
        {
            Volatile.Write(ref _trimInFlight, 0);
        }
    }
}
