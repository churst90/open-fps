using System.Runtime.InteropServices;
using Serilog;

namespace OpenFPS.Native.Platform;

/// <summary>
/// Gives FMOD's mixer thread the machine's fastest cores and a real-time priority, on Linux, where the
/// user's limits allow it. FMOD does neither there: its mixer ran at nice 0 beside twelve engine renderers,
/// mostly on the slow cores of a hybrid processor.
/// </summary>
/// <remarks>
/// Measured on the city load, 24 logical cores of which 8 run at 5.2 GHz and 16 at 3.3 GHz
/// (docs/AUDIO_LOAD_DROPOUTS.md, "The mixer's own thread"): left to the scheduler the mixer sat on a slow
/// core 16 of 27 seconds and waited up to 293 ms a second for one at the load; on the fast cores its
/// steady peak fell from 97 % to 73 %, and as SCHED_FIFO it waited 0 ms.
///
/// Real-time scheduling needs RLIMIT_RTPRIO, which a desktop gives the audio group (PipeWire's limits
/// file: rtprio 95, nice -19); without it a negative nice is tried, then nothing. SCHED_RESET_ON_FORK keeps
/// any thread FMOD starts from the mixer at the normal policy. The priority stays under PipeWire's own
/// threads, so the sound server still wins. OPENFPS_MIXER_THREAD=plain leaves the thread as FMOD made it,
/// for an A/B.
///
/// Windows and macOS are left alone: FMOD raises its mixer there itself, and the schedulers pick cores
/// for a hybrid processor on their own.
/// </remarks>
public static class MixerThread
{
    private const int PRIO_PROCESS = 0, PR_SET_NAME = 15;
    private const int SCHED_FIFO = 1, SCHED_RESET_ON_FORK = 0x40000000;
    private const int RLIMIT_NICE = 13, RLIMIT_RTPRIO = 14;
    /// <summary>The real-time priority asked for: above every normal thread, below PipeWire's data
    /// threads (88 by default) and the kernel's interrupt threads (50).</summary>
    private const int RealTimePriority = 10;
    /// <summary>The nice asked for when real time is refused.</summary>
    private const int RaisedNice = -10;
    /// <summary>How much faster the fastest cores must be than the rest before the mixer keeps to them:
    /// a uniform machine's small spread between cores is not worth narrowing the mixer's choice for.</summary>
    private const double FasterBy = 1.1;

    [StructLayout(LayoutKind.Sequential)] private struct SchedParam { public int Priority; }
    [StructLayout(LayoutKind.Sequential)] private struct RLimit { public ulong Current, Max; }

    [DllImport("libc", SetLastError = true)] private static extern int sched_setscheduler(int pid, int policy, ref SchedParam param);
    [DllImport("libc", SetLastError = true)] private static extern int sched_setaffinity(int pid, nint size, ulong[] mask);
    [DllImport("libc", SetLastError = true)] private static extern int sched_getaffinity(int pid, nint size, ulong[] mask);
    [DllImport("libc", SetLastError = true)] private static extern int setpriority(int which, int who, int prio);
    [DllImport("libc", SetLastError = true)] private static extern int getrlimit(int resource, out RLimit limit);
    [DllImport("libc", SetLastError = true)] private static extern int gettid();
    [DllImport("libc", SetLastError = true)] private static extern int prctl(int option, byte[] name, nint a3, nint a4, nint a5);

    /// <summary>The cores the mixer keeps to, as an affinity mask; null to leave it anywhere.</summary>
    private static ulong[]? _fastCores;
    private static string _fastList = "";
    private static bool _prepared, _plain;
    private static readonly byte[] Name = "FMOD mixer\0"u8.ToArray();

    [ThreadStatic] private static bool _claimed;

    /// <summary>
    /// Reads the cores' top clocks once, off the mixer: the files are not for its deadline. Called before
    /// FMOD starts its mixer.
    /// </summary>
    public static void Prepare()
    {
        if (_prepared) return;
        _prepared = true;
        _plain = string.Equals(System.Environment.GetEnvironmentVariable("OPENFPS_MIXER_THREAD")?.Trim(), "plain", StringComparison.OrdinalIgnoreCase);
        if (_plain || !OperatingSystem.IsLinux()) return;
        try { (_fastCores, _fastList) = FastestCores(); }
        catch (Exception ex) { Log.Debug(ex, "Could not read the cores' clocks; the mixer may run on any core."); }
    }

    /// <summary>
    /// Called on FMOD's mixer thread, at every mix; does its work once per thread. Never throws: it runs
    /// inside a mixer callback.
    /// </summary>
    public static void Claim()
    {
        if (_claimed) return;
        _claimed = true;
        if (_plain || !OperatingSystem.IsLinux()) return;
        try
        {
            prctl(PR_SET_NAME, Name, 0, 0, 0);
            bool pinned = _fastCores != null && sched_setaffinity(0, _fastCores.Length * sizeof(ulong), _fastCores) == 0;
            string priority = Raise(RealTimePriority);
            Log.Information("FMOD's mixer thread {Tid}: {Priority}, {Cores}.", gettid(), priority,
                            pinned ? $"kept to the fastest cores ({_fastList})" : "on any core");
        }
        catch (Exception ex)
        {
            try { Log.Debug(ex, "Could not raise FMOD's mixer thread; it runs as FMOD made it."); } catch { }
        }
    }

    /// <summary>
    /// Raises a worker the mixer hands blocks to, one step under the mixer, on any core. Its block is due
    /// at the mixer's next call, and at a normal priority a busy machine kept it from a core past that:
    /// 1,700 late blocks in Cody's first three minutes on the city, 2026-12-10, against 6 in the lab alone.
    /// Called once, on the worker's own thread; never throws.
    /// </summary>
    public static void ClaimWorker(string who)
    {
        if (!OperatingSystem.IsLinux()) return;
        if (string.Equals(System.Environment.GetEnvironmentVariable("OPENFPS_MIXER_THREAD")?.Trim(), "plain", StringComparison.OrdinalIgnoreCase)) return;
        try { Log.Information("{Who} thread {Tid}: {Priority}.", who, gettid(), Raise(RealTimePriority - 1)); }
        catch (Exception ex) { try { Log.Debug(ex, "Could not raise {Who}; it runs at the normal priority.", who); } catch { } }
    }

    /// <summary>Real time at <paramref name="priority"/> if the limits allow it, else the strongest nice up
    /// to <see cref="RaisedNice"/> they allow, else nothing. Says which.</summary>
    private static string Raise(int priority)
    {
        int rtLimit = getrlimit(RLIMIT_RTPRIO, out var rt) == 0 ? (int)Math.Min(rt.Current, 99) : 0;
        if (rtLimit > 0)
        {
            var param = new SchedParam { Priority = Math.Min(priority, rtLimit) };
            if (sched_setscheduler(0, SCHED_FIFO | SCHED_RESET_ON_FORK, ref param) == 0)
                return $"real time (SCHED_FIFO {param.Priority})";
        }
        // RLIMIT_NICE is 20 minus the lowest nice allowed.
        int floor = getrlimit(RLIMIT_NICE, out var nl) == 0 ? 20 - (int)Math.Min(nl.Current, 40) : 0;
        int nice = Math.Max(RaisedNice, floor);
        if (nice < 0 && setpriority(PRIO_PROCESS, gettid(), nice) == 0) return $"nice {nice} (real time not allowed)";
        return "normal priority (neither real time nor a negative nice allowed)";
    }

    /// <summary>The cores whose top clock is the machine's highest, when that is clearly above the rest
    /// and the process may run there; null when every core is alike or the clocks cannot be read.</summary>
    private static (ulong[]?, string) FastestCores()
    {
        var allowed = new ulong[16];
        if (sched_getaffinity(0, allowed.Length * sizeof(ulong), allowed) != 0) return (null, "");
        var clocks = new List<(int Cpu, long Khz)>();
        for (int cpu = 0; cpu < allowed.Length * 64; cpu++)
        {
            if ((allowed[cpu / 64] & (1UL << (cpu % 64))) == 0) continue;
            string path = $"/sys/devices/system/cpu/cpu{cpu}/cpufreq/cpuinfo_max_freq";
            if (!File.Exists(path)) return (null, "");
            clocks.Add((cpu, long.Parse(File.ReadAllText(path).Trim())));
        }
        if (clocks.Count < 2) return (null, "");
        long top = clocks.Max(c => c.Khz);
        var fast = clocks.Where(c => c.Khz * FasterBy >= top).Select(c => c.Cpu).ToList();
        long nextBest = clocks.Where(c => c.Khz * FasterBy < top).Select(c => c.Khz).DefaultIfEmpty(0).Max();
        if (nextBest == 0) return (null, "");
        var mask = new ulong[allowed.Length];
        foreach (int cpu in fast) mask[cpu / 64] |= 1UL << (cpu % 64);
        return (mask, $"{string.Join(",", fast)} at {top / 1000} MHz against {nextBest / 1000}");
    }
}
