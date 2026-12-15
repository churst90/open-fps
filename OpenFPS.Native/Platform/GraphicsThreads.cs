using System.Runtime.InteropServices;
using Serilog;

namespace OpenFPS.Native.Platform;

/// <summary>
/// Raises the render thread and Filament's backend thread (FEngine::loop), on Linux, where the user's limits allow it.
/// On OpenGL the backend thread makes every GL call of the frame, and the frame's "GPU time" runs from its first call to
/// its last, so a backend thread kept off a core in the middle of a frame shows as GPU time with the card idle: in the lab
/// at the plaza, 24 busy nice-10 threads took that figure from 7.2 to 10.2 ms and refused 404 frames while nvidia-smi's
/// utilisation stayed at 33 %. Real time, one step under the mixer and the workers it feeds, as <see cref="MixerThread"/>
/// does for the mixer; without the limit a negative nice; else nothing. OPENFPS_GRAPHICS_THREADS=plain leaves them as they
/// are, for an A/B. Windows and macOS are left alone.
/// </summary>
public static class GraphicsThreads
{
    private const int PRIO_PROCESS = 0, SCHED_FIFO = 1, SCHED_RESET_ON_FORK = 0x40000000;
    private const int RLIMIT_NICE = 13, RLIMIT_RTPRIO = 14;
    /// <summary>Under the mixer's 10 and the mixer's workers' 9, over every normal thread.</summary>
    private const int RealTimePriority = 8;
    private const int RaisedNice = -10;

    [StructLayout(LayoutKind.Sequential)] private struct SchedParam { public int Priority; }
    [StructLayout(LayoutKind.Sequential)] private struct RLimit { public ulong Current, Max; }
    [DllImport("libc", SetLastError = true)] private static extern int sched_setscheduler(int pid, int policy, ref SchedParam param);
    [DllImport("libc", SetLastError = true)] private static extern int setpriority(int which, int who, int prio);
    [DllImport("libc", SetLastError = true)] private static extern int getrlimit(int resource, out RLimit limit);
    [DllImport("libc")] private static extern int gettid();

    /// <summary>Called on the render thread once Filament's engine exists. Never throws.</summary>
    public static void Claim()
    {
        if (!OperatingSystem.IsLinux()) return;
        if (string.Equals(System.Environment.GetEnvironmentVariable("OPENFPS_GRAPHICS_THREADS")?.Trim(), "plain", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            var done = new List<string> { $"render {Raise(gettid())}" };
            foreach (var dir in Directory.EnumerateDirectories("/proc/self/task"))
            {
                string comm;
                try { comm = File.ReadAllText(Path.Combine(dir, "comm")).Trim(); } catch { continue; }
                if (comm != "FEngine::loop") continue;
                done.Add($"{comm} {Raise(int.Parse(Path.GetFileName(dir)))}");
            }
            Log.Information("Graphics threads claimed: {Done}.", string.Join("; ", done));
        }
        catch (Exception ex) { try { Log.Debug(ex, "Could not raise the graphics threads."); } catch { } }
    }

    private static string Raise(int tid)
    {
        int rtLimit = getrlimit(RLIMIT_RTPRIO, out var rt) == 0 ? (int)Math.Min(rt.Current, 99) : 0;
        if (rtLimit > 0)
        {
            var param = new SchedParam { Priority = Math.Min(RealTimePriority, rtLimit) };
            if (sched_setscheduler(tid, SCHED_FIFO | SCHED_RESET_ON_FORK, ref param) == 0) return $"real time {param.Priority}";
        }
        int floor = getrlimit(RLIMIT_NICE, out var nl) == 0 ? 20 - (int)Math.Min(nl.Current, 40) : 0;
        int nice = Math.Max(RaisedNice, floor);
        if (nice < 0 && setpriority(PRIO_PROCESS, tid, nice) == 0) return $"nice {nice}";
        return "unchanged";
    }
}
