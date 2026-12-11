using System.Diagnostics;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Audio.Fmod;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// Whether a distant car can read its engine from a table instead of synthesising it (--wavetable, efficiency
/// stage 4). Each model plays its own synthesis once on a dyno at a grid of rpm and load, keeping a few crank
/// cycles at each point; the car then reads its own model's table at its own rpm and load, and everything
/// after the engine (pipe, body, bay, ground, distance, air) stays the voice's own. Three renders of one drive,
/// placed at game level: the full synthesis, the half-rate engine and the table, the last two as the game runs a far
/// engine (EngineDetail.Reduced, with and without MixSettings.FarEngineTables); and what each costs a core. The load is the manifold pressure for a petrol engine: its throttle is a poor measure of what the
/// cylinders breathe (at 1,900 rpm a throttle of 0.08 was 0.20 bar in the car and 0.1 was 0.40 on the dyno, and
/// the manifold lags the plate). A turbo diesel's load is its boost, which carries the spool the pedal cannot.
/// </summary>
public static class WavetableSpike
{
    private const int Rate = MixerQuality.DefaultRate, Block = 512;
    private static bool Diag;
    private static readonly OpenFPS.Sound.Hearing.HearingSettings LabHearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();

    /// <summary>--wavetable [preset ...] [out=DIR] [step=0.08] [cycles=4] [maps=0.25,0.45,0.7] [settle=0.4] [at=150,300]
    /// [diag=1]: the game's tables (EngineTable.Settings.Game, EngineTable.GameLevels) unless the arguments say otherwise;
    /// step=0.05 cycles=6 maps=0.2,0.3,0.45,0.6,0.8 is the set Cody heard on 2026-12-11.</summary>
    public static int Run(string[] args)
    {
        string outDir = Arg(args, "out", Path.Combine(Path.GetTempPath(), "wavetable"));
        var game = EngineTable.Settings.Game;
        var settings = new EngineTable.Settings(float.Parse(Arg(args, "step", game.Step.ToString())),
            int.Parse(Arg(args, "cycles", game.Cycles.ToString())), float.Parse(Arg(args, "settle", game.SettleSeconds.ToString())));
        string mapsArg = Arg(args, "maps", "");
        float[] distances = Arg(args, "at", "150,300").Split(',').Select(float.Parse).ToArray();
        var presets = args.Where(a => !a.StartsWith("--") && !a.Contains('=') && MachineRegistry.Ids.Contains(a)).ToList();
        if (presets.Count == 0) presets.AddRange(new[] { "i4_midsize", "v6", "step_van" });
        Diag = args.Contains("diag=1");
        Directory.CreateDirectory(outDir);

        Console.WriteLine($"\n  Engine tables against the synthesis: {Rate} Hz, rpm steps of {settings.Step:P0}, {settings.Cycles} cycles a point.\n");
        foreach (var key in presets)
        {
            var v = MachineRegistry.VehicleFor(key);
            bool byMap = EngineTable.LoadsByMap(v.Engine);
            float[] levels = EngineTable.GameLevels(v.Engine);
            if (mapsArg.Length > 0 && byMap)
                levels = [0f, .. mapsArg.Split(',').Select(float.Parse), 1f];
            var build = Stopwatch.StartNew();
            var table = EngineTable.Build(v.Engine, Rate, settings, levels, byMap);
            build.Stop();
            EngineTables.Install(v.Engine, Rate, valveJet: true, table);
            string about = byMap
                ? "closed, " + string.Join(", ", levels[1..^1].Select(m => $"{m:F2}")) + " bar and open"
                : "pedal " + string.Join("/", levels);
            Console.WriteLine($"  {key}: {table.Rpms.Length} rpm x {levels.Length} loads ({about}), {table.Rpms[0]:F0}-{table.Rpms[^1]:F0} rpm, "
                            + $"{table.Bytes / 1048576.0:F1} MB, built in {build.Elapsed.TotalSeconds:F1} s.");
            int mid = table.Rpms.Length / 2;
            Console.WriteLine($"    at {table.Rpms[mid]:F0} rpm: manifold, bar, "
                            + string.Join(" ", Enumerable.Range(0, levels.Length).Select(l => $"{table.Points[l, mid].Map:F2}"))
                            + "; pedal " + string.Join(" ", Enumerable.Range(0, levels.Length).Select(l => $"{table.Points[l, mid].Throttle:F2}"))
                            + "; torque, N m, " + string.Join(" ", Enumerable.Range(0, levels.Length).Select(l => $"{table.Points[l, mid].Torque:F0}")));

            var speeds = Trace();
            var full = Drive(v, speeds, EngineDetail.Full, tables: false, out var rpmFull, out var thrFull, out double fullSec);
            var fullTrail = Trail.ToList();
            var reduced = Drive(v, speeds, EngineDetail.Reduced, tables: false, out var rpmHalf, out _, out double reducedSec);
            var tabled = Drive(v, speeds, EngineDetail.Reduced, tables: true, out var rpmTab, out var thrTab, out double tableSec);
            if (Diag)
                for (int b = Rate / Block / 4 - 1; b < speeds.Length; b += Rate / Block / 4)
                    Console.WriteLine($"      {b * Block / (float)Rate,5:F2} s  full {fullTrail[b]}  table {Trail[b]}");
            Console.WriteLine($"    the drive: {rpmFull.Min():F0}-{rpmFull.Max():F0} rpm, pedal {thrFull.Min():F2}-{thrFull.Max():F2} "
                            + $"(median {Median(thrFull):F2}); rpm against the full drive, largest and mean difference: "
                            + $"half rate {Drift(rpmFull, rpmHalf)}, table {Drift(rpmFull, rpmTab)}.");

            // What each costs one core, as a share of real time.
            double seconds = full.Length / (double)Rate;
            double engineFull = EngineAlone(v, speeds, EngineDetail.Full, false), engineHalf = EngineAlone(v, speeds, EngineDetail.Reduced, false);
            double engineTable = EngineAlone(v, speeds, EngineDetail.Reduced, true);
            Console.WriteLine("    cost, % of one core per voice:");
            Console.WriteLine($"      full voice {Pct(fullSec, seconds),6:F2}   (engine alone {Pct(engineFull, seconds):F2})");
            Console.WriteLine($"      half rate  {Pct(reducedSec, seconds),6:F2}   (engine alone {Pct(engineHalf, seconds):F2})");
            Console.WriteLine($"      table      {Pct(tableSec, seconds),6:F2}   (engine alone {Pct(engineTable, seconds):F2})");

            Console.WriteLine("    level by octave at the car, dB against the full synthesis:");
            Console.WriteLine("               " + string.Join("", Bands.Select(b => $"{(b < 1000 ? b.ToString() : (b / 1000) + "k"),7}")) + "    all");
            Console.WriteLine("      half rate" + BandRow(reduced, full));
            Console.WriteLine("      table    " + BandRow(tabled, full));

            foreach (float d in distances)
            {
                var placed = new[] { ("1_full", full), ("2_half_rate", reduced), ("3_table", tabled) }
                    .Select(p => (p.Item1, Place(v, key, p.Item2, d))).ToArray();
                var line = new List<string>();
                foreach (var (name, x) in placed)
                {
                    string file = Path.Combine(outDir, $"{key}_{d:F0}m_{name}.wav");
                    WriteWav(file, x);
                    line.Add($"{name} {Db(Rms(x)),6:F1}");
                }
                Console.WriteLine($"    at {d:F0} m, dB FS: {string.Join("   ", line)}");
            }
            Console.WriteLine();
        }
        Console.WriteLine($"  wrote {outDir}/<preset>_<distance>m_<1_full|2_half_rate|3_table>.wav");
        return 0;
    }

    /// <summary>diag: the last drive, block by block.</summary>
    private static readonly List<string> Trail = new();

    private static string Drift(float[] a, float[] b)
    {
        float max = 0f; double sum = 0;
        for (int i = 0; i < a.Length; i++) { float d = MathF.Abs(a[i] - b[i]); max = MathF.Max(max, d); sum += d; }
        return $"{max:F0}/{sum / a.Length:F0}";
    }

    // ── The drive ─────────────────────────────────────────────────────────────────────────────

    /// <summary>A town drive in km/h at each block: a cruise, a pull away, a slowdown nearly to walking pace and a
    /// second pull; gear changes both ways and the throttle closed and open.</summary>
    private static float[] Trace()
    {
        int blocks = (int)(24f * Rate / Block);
        var s = new float[blocks];
        for (int b = 0; b < blocks; b++)
        {
            float t = b * Block / (float)Rate;
            s[b] = t < 3f ? 30f : t < 13f ? 55f : t < 19f ? 10f : 45f;
        }
        return s;
    }

    private static EngineVoiceState Voice(VehicleProfile v, EngineDetail detail, bool tables)
    {
        var voice = new EngineVoiceState(v, Rate, 7) { Hearing = LabHearing, Detail = detail };
        voice.Mix = new OpenFPS.Sound.Core.MixSettings { FarEngineTables = tables };
        voice.PlaceAtSpeed(30f / 3.6f);
        voice.TargetSpeed = 30f / 3.6f;
        return voice;
    }

    /// <summary>One drive through the voice: a second to fill the pipes, then the trace, timed.</summary>
    private static float[] Drive(VehicleProfile v, float[] speeds, EngineDetail detail, bool tables,
                                 out float[] rpm, out float[] throttle, out double seconds)
    {
        var voice = Voice(v, detail, tables);
        Trail.Clear();
        var buf = new float[Block];
        for (int i = 0; i < Rate / Block; i++) voice.Render(buf);
        var y = new float[speeds.Length * Block];
        rpm = new float[speeds.Length]; throttle = new float[speeds.Length];
        var clock = Stopwatch.StartNew();
        for (int b = 0; b < speeds.Length; b++)
        {
            voice.TargetSpeed = speeds[b] / 3.6f;
            voice.Render(y.AsSpan(b * Block, Block));
            rpm[b] = voice.Engine.Rpm; throttle[b] = voice.Engine.Throttle;
            if (Diag) Trail.Add($"{rpm[b],5:F0} rpm pedal {throttle[b]:F2} gear {voice.Driveline.Gear} map {voice.Engine.ManifoldBar:F2} {voice.Engine.DetailState,-6}");
        }
        clock.Stop();
        seconds = clock.Elapsed.TotalSeconds;
        return y;
    }

    /// <summary>The engine with its driver and driveline and nothing after it, over the same drive.</summary>
    private static double EngineAlone(VehicleProfile v, float[] speeds, EngineDetail detail, bool tables)
    {
        var voice = Voice(v, detail, tables);
        voice.Engine.Detail = detail;
        float dt = 1f / Rate;
        void Run(int from, int to, bool warm)
        {
            for (int b = from; b < to; b++)
            {
                voice.Driver.TargetSpeed = warm ? 30f / 3.6f : speeds[b] / 3.6f;
                for (int i = 0; i < Block; i++) { voice.Driver.Apply(dt); voice.Driveline.Step(voice.Engine, dt); }
            }
        }
        Run(0, Rate / Block, true);
        var clock = Stopwatch.StartNew();
        Run(0, speeds.Length, false);
        return clock.Elapsed.TotalSeconds;
    }

    private static float[] Place(VehicleProfile v, string key, float[] voice, float d)
    {
        float extent = Vector3.Distance(v.ExhaustSlot, new Vector3(0f, v.FrontTapHeight, v.FrontTapZ));
        float working = ModelKindTable.WorkingDistanceOf($"engine:{key}");
        var (gain, reference) = LabHearing.PlaceWorking(v.SourceLevelDb, extent, working);
        float g = OpenFPS.Sound.Loudness.RenderedGain(gain, reference, LabHearing.AudibleRange(v.SourceLevelDb, working), d)
                * MathF.Pow(10f, (FmodAudioProvider.MasterTrimDb + FmodAudioProvider.MasterMakeupDb) / 20f);
        var x = new float[voice.Length];
        for (int i = 0; i < x.Length; i++) x[i] = voice[i] * g;
        var air = AirAbsorption.LossDb(d, 50f, 15f, 1013.25f);
        RainSpike.ThreeEq(x, MathF.Pow(10f, air.Low / 20f), MathF.Pow(10f, air.Mid / 20f), MathF.Pow(10f, air.High / 20f));
        return x;
    }

    // ── Measures ──────────────────────────────────────────────────────────────────────────────

    private static readonly int[] Bands = { 63, 125, 250, 500, 1000, 2000, 4000, 8000 };

    private static string BandRow(float[] x, float[] reference)
    {
        var row = Bands.Select(b => $"{Db(BandRms(x, b)) - Db(BandRms(reference, b)),7:F1}");
        return string.Join("", row) + $"  {Db(Rms(x)) - Db(Rms(reference)),5:F1}";
    }

    /// <summary>An octave band's level through a second-order band-pass.</summary>
    private static float BandRms(float[] x, float centre)
    {
        double w = 2 * Math.PI * centre / Rate, alpha = Math.Sin(w) * Math.Sinh(Math.Log(2) / 2 * 1.0 * w / Math.Sin(w));
        double b0 = alpha, b2 = -alpha, a0 = 1 + alpha, a1 = -2 * Math.Cos(w), a2 = 1 - alpha;
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0, sum = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double y = (b0 * x[i] + b2 * x2 - a1 * y1 - a2 * y2) / a0;
            x2 = x1; x1 = x[i]; y2 = y1; y1 = y;
            sum += y * y;
        }
        return (float)Math.Sqrt(sum / x.Length);
    }

    private static float Rms(float[] x) { double s = 0; foreach (float f in x) s += f * f; return (float)Math.Sqrt(s / x.Length); }
    private static float Db(float x) => 20f * MathF.Log10(MathF.Max(1e-9f, x));
    private static double Pct(double cpu, double audio) => 100.0 * cpu / audio;
    private static float Median(float[] x) { var s = (float[])x.Clone(); Array.Sort(s); return s[s.Length / 2]; }

    private static string Arg(string[] args, string key, string fallback)
        => args.FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..] ?? fallback;

    /// <summary>Mono, 32-bit float, at the mixer's rate.</summary>
    private static void WriteWav(string path, float[] x)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + x.Length * 4); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)3); w.Write((short)1); w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)32);
        w.Write("data"u8); w.Write(x.Length * 4);
        foreach (float f in x) w.Write(f);
    }
}
