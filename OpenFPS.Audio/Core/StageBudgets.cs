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

    /// <summary>Each system's share of a placement pass, milliseconds of work a pass: under the busy street's
    /// measured cost, so a quiet street never sheds and a crowded one does.</summary>
    public double PathsMs { get; init; } = 10.0;
    public double EchoesMs { get; init; } = 1.0;
    public double LateFieldMs { get; init; } = 1.2;
    public double ReverbMs { get; init; } = 2.0;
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

    /// <summary>What the measurement last reported, ms a pass.</summary>
    public double LastPathsMs { get; private set; }
    public double LastEchoesMs { get; private set; }
    public double LastLateFieldMs { get; private set; }
    public double LastReverbMs { get; private set; }
    public double LastPassMs { get; private set; }
    public double LastEnginesBusy { get; private set; }

    /// <summary>How many of the quietest eligible engines are held on their tables by the budget.</summary>
    public int EnginesTabled => Volatile.Read(ref _enginesTabled);
    private int _enginesTabled;

    /// <summary>The paths slowed on the last pass and the requests they skipped: diagnostics for the log.</summary>
    public int PathsShedSources;
    public int PathsSlowestStride = 1;
    public long PathsSkipped;
    public long PathsSkippedTotal;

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

    /// <summary>Late-field sources kept: the quietest two go at each step (the provider hands them loudest first).</summary>
    public int LateCandidates(int count) => !On ? count : Math.Max(1, count - 2 * LateFieldLevel);

    /// <summary>How many times slower the traced reverb refreshes: one step doubles it.</summary>
    public int ReverbRefreshScale => !On ? 1 : 1 + ReverbLevel;

    /// <summary>Moves each level one step when its system is over its share (by more than 5 %), and one step back
    /// when it is under (by more than 20 %): the hysteresis keeps a level from moving every pass.</summary>
    public void Update(double pathsMs, double echoesMs, double lateFieldMs, double reverbMs, double passMs = 0,
                       double enginesBusy = -1)
    {
        LastPathsMs = pathsMs; LastEchoesMs = echoesMs; LastLateFieldMs = lateFieldMs; LastReverbMs = reverbMs;
        LastPassMs = passMs; LastEnginesBusy = enginesBusy;
        if (!On) { Reset(); return; }
        Volatile.Write(ref _pathsLevel, Step(PathsLevel, PathsMaxLevel, pathsMs, PathsMs));
        Volatile.Write(ref _echoesLevel, Step(EchoesLevel, EchoesMaxLevel, echoesMs, EchoesMs));
        Volatile.Write(ref _lateLevel, Step(LateFieldLevel, LateFieldMaxLevel, lateFieldMs, LateFieldMs));
        Volatile.Write(ref _reverbLevel, Step(ReverbLevel, ReverbMaxLevel, reverbMs, ReverbMs));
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
        if (ms < budget * 0.80) return Math.Max(0, level - 1);
        return level;
    }

    /// <summary>Clears the levels and the counters: off, or before a measurement starts.</summary>
    public void Reset()
    {
        Volatile.Write(ref _pathsLevel, 0); Volatile.Write(ref _echoesLevel, 0);
        Volatile.Write(ref _lateLevel, 0); Volatile.Write(ref _reverbLevel, 0);
        Volatile.Write(ref _enginesTabled, 0);
        PathsShedSources = 0; PathsSlowestStride = 1; PathsSkipped = 0;
    }
}
