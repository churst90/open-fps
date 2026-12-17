namespace OpenFPS.Audio.Core;

/// <summary>
/// Stage 2's per-system budgets (docs/BAKE_AND_SCHEDULE.md, parts 2 and 3): each tracing system's share of a
/// placement pass, in milliseconds of work a pass, and how much it has shed by significance. Off by default: with
/// it off every helper is the identity and every stored stream and render is as before.
/// </summary>
public sealed class StageBudgets
{
    /// <summary>How often the costs are measured and the levels moved, seconds.</summary>
    public const double IntervalSeconds = 2.0;

    /// <summary>Whether the budgets are on (the lab's switch and the game's /budgets; off by default).</summary>
    public bool On
    {
        get => Volatile.Read(ref _on) != 0;
        set
        {
            Volatile.Write(ref _on, value ? 1 : 0);
            if (!value) Reset();
        }
    }
    private int _on;

    /// <summary>Each system's share of a placement pass: busy core-seconds a second of placement, i.e. work per
    /// pass divided by the pass's period (1.0 is one core busy through the pass). Under the busy street's measured
    /// cost, so a quiet street never sheds and a crowded one does.</summary>
    public double PathsShare { get; init; } = 0.50;
    public double EchoesShare { get; init; } = 0.06;
    public double LateFieldShare { get; init; } = 0.10;
    public double ReverbShare { get; init; } = 0.15;
    /// <summary>The engine render pool's share of its workers, 0..1 busy: over it the least significant engines go
    /// to their tables.</summary>
    public double EnginesShare { get; init; } = 0.40;

    public const int PathsMaxLevel = 4, EchoesMaxLevel = 4, LateFieldMaxLevel = 4, ReverbMaxLevel = 3;
    public const int EnginesMaxTabled = 64;

    /// <summary>How many steps over its share each system is, 0 when within.</summary>
    public int PathsLevel => Volatile.Read(ref _pathsLevel);
    public int EchoesLevel => Volatile.Read(ref _echoesLevel);
    public int LateFieldLevel => Volatile.Read(ref _lateLevel);
    public int ReverbLevel => Volatile.Read(ref _reverbLevel);
    private int _pathsLevel, _echoesLevel, _lateLevel, _reverbLevel;

    /// <summary>What the measurement last reported: each system's share of a pass, and the pass period, ms.</summary>
    public double LastPathsShare { get; private set; }
    public double LastEchoesShare { get; private set; }
    public double LastLateFieldShare { get; private set; }
    public double LastReverbShare { get; private set; }
    public double LastPassMs { get; private set; }
    public double LastEnginesBusy { get; private set; }

    /// <summary>How many of the quietest eligible engines the budget asks to hold on their tables.</summary>
    public int EnginesTabled => Volatile.Read(ref _enginesTabled);
    private int _enginesTabled;
    /// <summary>How many the last pass actually tabled (the provider clamps the target to what was eligible).</summary>
    public int EnginesApplied { get; internal set; }

    /// <summary>The paths slowed on the last pass and the requests they skipped: diagnostics for the log.</summary>
    public int PathsShedSources;
    public int PathsSlowestStride = 1;
    public int PathsAtStride2, PathsAtStride4, PathsAtStride8, PathsAtStride16;
    public long PathsSkipped;
    public long PathsSkippedTotal;
    /// <summary>Seconds between successive path requests for a source while budgets are on: how much staler the
    /// quiet sources' answers are, summed and at most, reset after each log.</summary>
    public double PathRefreshAgeSum, PathRefreshAgeMax;
    public long PathRefreshAgeCount;

    /// <summary>
    /// How many times slower the least significant sources' paths are asked: 1 is the base rate. Each step of the
    /// level brings in sources 3 dB further down the ranking, and every 3 dB band already under is doubled, so the
    /// quietest are slowed first and the loudest never.
    /// </summary>
    public int PathsStride(float significance, float loudest)
    {
        if (!On || PathsLevel <= 0 || significance <= 0f || loudest <= 0f) return 1;
        float underDb = 20f * MathF.Log10(loudest / MathF.Max(1e-9f, significance));
        int steps = 0;
        for (int k = 1; k <= PathsLevel; k++)
            if (underDb >= 18f - 3f * k) steps++;
        return steps == 0 ? 1 : 1 << Math.Min(5, steps);
    }

    /// <summary>Echo rigs kept at the current level: the quietest rig goes first.</summary>
    public int EchoesAllowed(int rigs) => !On ? rigs : Math.Max(0, rigs - EchoesLevel);

    /// <summary>Late-field sources kept: the quietest two go at each step (the provider hands them loudest first).
    /// The loudest is always kept, but never one more than were handed: a quiet place has none to keep.</summary>
    public int LateCandidates(int count) => !On ? count : Math.Min(count, Math.Max(1, count - 2 * LateFieldLevel));

    /// <summary>How many times slower the traced reverb refreshes: one step doubles it.</summary>
    public int ReverbRefreshScale => !On ? 1 : 1 + ReverbLevel;

    /// <summary>Moves each level one step when its system is over its share (by more than 5 %), and one step back
    /// when it is under 40 % of its share: one halving does not send a level straight back and forth, and a quiet
    /// street still brings everything back.</summary>
    public void Update(double pathsShare, double echoesShare, double lateFieldShare, double reverbShare, double passMs = 0,
                       double enginesBusy = -1)
    {
        LastPathsShare = pathsShare; LastEchoesShare = echoesShare; LastLateFieldShare = lateFieldShare;
        LastReverbShare = reverbShare; LastPassMs = passMs; LastEnginesBusy = enginesBusy;
        if (!On) { Reset(); return; }
        Volatile.Write(ref _pathsLevel, Step(PathsLevel, PathsMaxLevel, pathsShare, PathsShare));
        Volatile.Write(ref _echoesLevel, Step(EchoesLevel, EchoesMaxLevel, echoesShare, EchoesShare));
        Volatile.Write(ref _lateLevel, Step(LateFieldLevel, LateFieldMaxLevel, lateFieldShare, LateFieldShare));
        Volatile.Write(ref _reverbLevel, Step(ReverbLevel, ReverbMaxLevel, reverbShare, ReverbShare));
        if (enginesBusy >= 0)
        {
            if (enginesBusy > EnginesShare * 1.05)
                Volatile.Write(ref _enginesTabled, Math.Min(EnginesMaxTabled,
                    EnginesTabled + (enginesBusy > EnginesShare * 1.25 ? 2 : 1)));
            else if (enginesBusy < EnginesShare * 0.80)
                Volatile.Write(ref _enginesTabled, Math.Max(0, EnginesTabled - 1));
        }
    }

    private static int Step(int level, int max, double ms, double budget)
    {
        if (budget <= 0) return 0;
        if (ms > budget * 1.05) return Math.Min(max, level + 1);
        if (ms < budget * 0.40) return Math.Max(0, level - 1);
        return level;
    }

    /// <summary>Caps the engine target at what was eligible this pass, so a busy stretch cannot leave a target
    /// of dozens to unwind one a pass when the street quiets.</summary>
    public void ClampEngines(int max)
    {
        max = Math.Clamp(max, 0, EnginesMaxTabled);
        if (EnginesTabled > max) Volatile.Write(ref _enginesTabled, max);
    }

    /// <summary>Clears the levels and the counters: off, or before a measurement starts.</summary>
    public void Reset()
    {
        Volatile.Write(ref _pathsLevel, 0); Volatile.Write(ref _echoesLevel, 0);
        Volatile.Write(ref _lateLevel, 0); Volatile.Write(ref _reverbLevel, 0);
        Volatile.Write(ref _enginesTabled, 0);
        EnginesApplied = 0;
        PathsShedSources = 0; PathsSlowestStride = 1; PathsSkipped = 0;
        PathsAtStride2 = PathsAtStride4 = PathsAtStride8 = PathsAtStride16 = 0;
        PathRefreshAgeSum = 0; PathRefreshAgeMax = 0; PathRefreshAgeCount = 0;
    }
}
