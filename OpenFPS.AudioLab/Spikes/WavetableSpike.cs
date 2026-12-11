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
/// placed at game level: the full synthesis, today's far tier (EngineDetail.Reduced) and the table; and what each
/// costs a core. The load is the manifold pressure for a petrol engine: its throttle is a poor measure of what the
/// cylinders breathe (at 1,900 rpm a throttle of 0.08 was 0.20 bar in the car and 0.1 was 0.40 on the dyno, and
/// the manifold lags the plate). A turbo diesel's load is its boost, which carries the spool the pedal cannot.
/// </summary>
public static class WavetableSpike
{
    private const int Rate = MixerQuality.DefaultRate, Block = 512;
    private static bool Diag;
    private static float Settle = 0.4f;
    private static readonly OpenFPS.Sound.Hearing.HearingSettings LabHearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();

    /// <summary>--wavetable [preset ...] [out=DIR] [step=0.05] [cycles=6] [axis=map|throttle] [maps=0.2,0.3,0.45,0.6,0.8]
    /// [loads=0,0.1,0.3,1] [lag=0.05] [settle=0.4] [at=150,300] [diag=1]</summary>
    public static int Run(string[] args)
    {
        string outDir = Arg(args, "out", Path.Combine(Path.GetTempPath(), "wavetable"));
        float step = float.Parse(Arg(args, "step", "0.05"));
        int cycles = int.Parse(Arg(args, "cycles", "6"));
        float lag = float.Parse(Arg(args, "lag", "0.05"));
        float[] loads = Arg(args, "loads", "0,0.1,0.3,1").Split(',').Select(float.Parse).ToArray();
        string mapsArg = Arg(args, "maps", "");
        string axis = Arg(args, "axis", "");
        float[] distances = Arg(args, "at", "150,300").Split(',').Select(float.Parse).ToArray();
        var presets = args.Where(a => !a.StartsWith("--") && !a.Contains('=') && MachineRegistry.Ids.Contains(a)).ToList();
        if (presets.Count == 0) presets.AddRange(new[] { "i4_midsize", "v6", "step_van" });
        Diag = args.Contains("diag=1");
        Settle = float.Parse(Arg(args, "settle", "0.4"));
        Directory.CreateDirectory(outDir);

        Console.WriteLine($"\n  Engine tables against the synthesis: {Rate} Hz, rpm steps of {step:P0}, {cycles} cycles a point.\n");
        foreach (var key in presets)
        {
            var v = MachineRegistry.VehicleFor(key);
            var build = Stopwatch.StartNew();
            // A diesel's manifold is the turbo's: without one it never leaves the atmosphere and the pedal is the
            // load; with one the boost is, because a spooled and an unspooled turbo at the same pedal sound apart.
            bool diesel = v.Engine.Fuel == FuelType.Diesel;
            bool byMap = axis == "map" || (axis == "" && (!diesel || v.Engine.BoostBar > 0f));
            float[] maps = mapsArg.Length > 0 ? mapsArg.Split(',').Select(float.Parse).ToArray()
                : diesel ? new[] { 0.03f, 0.11f, 0.25f, 0.45f, 0.67f }.Select(k => 1f + k * v.Engine.BoostBar).ToArray()
                : new[] { 0.2f, 0.3f, 0.45f, 0.6f, 0.8f };
            var levels = byMap ? new[] { 0f }.Concat(maps).Append(1f).ToArray() : loads;
            var table = Table.Build(v, step, levels, byMap, cycles);
            build.Stop();
            string about = byMap
                ? "closed, " + string.Join(", ", maps.Select(m => $"{m:F2}")) + " bar and open"
                : "throttle " + string.Join("/", loads);
            Console.WriteLine($"  {key}: {table.Rpms.Length} rpm x {levels.Length} loads ({about}), {table.Rpms[0]:F0}-{table.Rpms[^1]:F0} rpm, "
                            + $"{table.Bytes / 1048576.0:F1} MB of three taps, built in {build.Elapsed.TotalSeconds:F1} s.");
            if (byMap) Console.WriteLine($"    dyno manifold, bar, at {table.Rpms[table.Rpms.Length / 2]:F0} rpm: "
                            + string.Join(" ", Enumerable.Range(0, levels.Length).Select(l => $"{table.Points[l, table.Rpms.Length / 2].Map:F2}")));

            var speeds = Trace();
            var full = Drive(v, speeds, EngineDetail.Full, null, out var rpmTrace, out var thrTrace, out var mapTrace, out double fullSec);
            var reduced = Drive(v, speeds, EngineDetail.Reduced, null, out _, out _, out _, out double reducedSec);
            var player = new Player(table, lag, seed: 3);
            var tabled = Drive(v, speeds, EngineDetail.Full, player, out var rpmT, out _, out _, out double tableVoiceSec);
            float drift = 0f;
            for (int i = 0; i < rpmTrace.Length; i++) drift = MathF.Max(drift, MathF.Abs(rpmTrace[i] - rpmT[i]));
            Console.WriteLine($"    the drive: {rpmTrace.Min():F0}-{rpmTrace.Max():F0} rpm, throttle {thrTrace.Min():F2}-{thrTrace.Max():F2} "
                            + $"(median {Median(thrTrace):F2}); the tabled drive's rpm differs by at most {drift:F1}.");

            // What each costs one core, as a share of real time.
            double seconds = full.Length / (double)Rate;
            double engineFull = EngineAlone(v, speeds, EngineDetail.Full), engineReduced = EngineAlone(v, speeds, EngineDetail.Reduced);
            double read = TableAlone(table, lag, rpmTrace, byMap ? mapTrace : thrTrace);
            double chain = fullSec - engineFull;
            Console.WriteLine("    cost, % of one core per voice:");
            Console.WriteLine($"      full voice {Pct(fullSec, seconds),6:F2}   (engine {Pct(engineFull, seconds):F2}, everything after it {Pct(chain, seconds):F2})");
            Console.WriteLine($"      far tier   {Pct(reducedSec, seconds),6:F2}   (engine alone {Pct(engineReduced, seconds):F2})");
            Console.WriteLine($"      table      {Pct(chain + read, seconds),6:F2}   (the read {Pct(read, seconds):F2}; the voice timed with the engine still running {Pct(tableVoiceSec, seconds):F2})");

            Console.WriteLine("    level by octave at the car, dB against the full synthesis:");
            Console.WriteLine("               " + string.Join("", Bands.Select(b => $"{(b < 1000 ? b.ToString() : (b / 1000) + "k"),7}")) + "    all");
            Console.WriteLine("      far tier " + BandRow(reduced, full));
            Console.WriteLine("      table    " + BandRow(tabled, full));

            foreach (float d in distances)
            {
                var placed = new[] { ("1_full", full), ("2_far_tier", reduced), ("3_table", tabled) }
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
        Console.WriteLine($"  wrote {outDir}/<preset>_<distance>m_<1_full|2_far_tier|3_table>.wav");
        return 0;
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

    private static EngineVoiceState Voice(VehicleProfile v, EngineDetail detail, Player? table)
    {
        var voice = new EngineVoiceState(v, Rate, 7) { Hearing = LabHearing, Detail = detail };
        if (table != null) voice.TapsOverride = table.Read;
        voice.PlaceAtSpeed(30f / 3.6f);
        voice.TargetSpeed = 30f / 3.6f;
        return voice;
    }

    /// <summary>One drive through the voice: a second to fill the pipes, then the trace, timed.</summary>
    private static float[] Drive(VehicleProfile v, float[] speeds, EngineDetail detail, Player? table,
                                 out float[] rpm, out float[] throttle, out float[] map, out double seconds)
    {
        var voice = Voice(v, detail, table);
        // diag: the engine's own taps beside the table's, second by second, along the tabled drive.
        double[] eng = new double[3], tab = new double[3];
        if (table != null && Diag)
            voice.TapsOverride = (e, t) =>
            {
                table.Read(e, t);
                eng[0] += e.Exhaust * e.Exhaust; eng[1] += e.Intake * e.Intake; eng[2] += e.Block * e.Block;
                tab[0] += t[0] * t[0]; tab[1] += t[1] * t[1]; tab[2] += t[2] * t[2];
            };
        var buf = new float[Block];
        for (int i = 0; i < Rate / Block; i++) voice.Render(buf);
        var y = new float[speeds.Length * Block];
        rpm = new float[speeds.Length]; throttle = new float[speeds.Length]; map = new float[speeds.Length];
        var clock = Stopwatch.StartNew();
        for (int b = 0; b < speeds.Length; b++)
        {
            voice.TargetSpeed = speeds[b] / 3.6f;
            voice.Render(y.AsSpan(b * Block, Block));
            rpm[b] = voice.Engine.Rpm; throttle[b] = voice.Engine.Throttle; map[b] = voice.Engine.ManifoldBar;
            if (table != null && Diag && (b + 1) % (Rate / Block / 2) == 0)
            {
                Console.WriteLine($"      {b * Block / (float)Rate,5:F1} s {rpm[b],5:F0} rpm thr {throttle[b]:F2} gear {voice.Driveline.Gear} map {map[b]:F2}  table-engine dB: "
                                + $"exhaust {10 * Math.Log10(tab[0] / eng[0]),5:F1}  intake {10 * Math.Log10(tab[1] / eng[1]),5:F1}  block {10 * Math.Log10(tab[2] / eng[2]),5:F1}");
                Array.Clear(eng); Array.Clear(tab);
            }
        }
        clock.Stop();
        seconds = clock.Elapsed.TotalSeconds;
        return y;
    }

    /// <summary>The engine with its driver and driveline and nothing after it, over the same drive.</summary>
    private static double EngineAlone(VehicleProfile v, float[] speeds, EngineDetail detail)
    {
        var voice = Voice(v, detail, null);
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

    /// <summary>The table read alone, at the rpm and load the full drive had in each block.</summary>
    private static double TableAlone(Table table, float lag, float[] rpm, float[] load)
    {
        var p = new Player(table, lag, seed: 5);
        var taps = new float[3];
        float sink = 0f;
        var clock = Stopwatch.StartNew();
        for (int b = 0; b < rpm.Length; b++)
            for (int i = 0; i < Block; i++) { p.Read(rpm[b], load[b], taps); sink += taps[0]; }
        clock.Stop();
        if (float.IsNaN(sink)) Console.WriteLine("    (the table read a NaN)");
        return clock.Elapsed.TotalSeconds;
    }

    // ── The table ─────────────────────────────────────────────────────────────────────────────

    /// <summary>One model's engine, recorded on a dyno: at each rpm and load, a run of whole crank cycles with one more
    /// after them, so every kept cycle has the continuation a join crossfades from. A load is a throttle, or with
    /// <see cref="ByMap"/> a manifold pressure the throttle is steered to, between the plate closed and wide open.</summary>
    private sealed class Table
    {
        public required float[] Rpms;
        public required float[] Loads;
        public required bool ByMap;
        public required Point[,] Points;   // [load, rpm]
        public required int Cycles;
        public required float CycleDegrees;
        public long Bytes;

        public sealed class Point
        {
            public required float[] Ex, In, Bl;
            public required int[] Starts;   // Cycles + 2 boundaries
            public float Map;               // mean manifold pressure, bar
        }

        public static Table Build(VehicleProfile v, float step, float[] loads, bool byMap, int cycles)
        {
            var e = v.Engine;
            var rpms = new List<float>();
            for (float r = e.IdleRpm * 0.9f; r < e.RedlineRpm * 1.02f; r *= 1f + step) rpms.Add(r);
            var points = new Point[loads.Length, rpms.Count];
            long bytes = 0;
            for (int l = 0; l < loads.Length; l++)
            {
                // One engine per load, swept upward, so its temperatures carry from point to point as
                // they would in a car gathering speed.
                var engine = new EngineSynth(e, Rate, 7);
                var dl = new Driveline(v);
                var driver = new Driver(dl, engine);
                Advance(driver, dl, engine, new DriveOrder(DriverAction.Cranking, 0.5f), 0.5f);
                Advance(driver, dl, engine, new DriveOrder(DriverAction.Idling, 1.5f), 1.5f);
                bool steered = byMap && l > 0 && l < loads.Length - 1;
                float throttle = steered ? 0.1f : loads[l];
                for (int k = 0; k < rpms.Count; k++)
                {
                    float seconds = k == 0 ? 1.5f : Settle;
                    if (steered) throttle = Steer(driver, dl, engine, rpms[k], loads[l], throttle, seconds + 0.4f);
                    var order = new DriveOrder(DriverAction.Holding, 100f, rpms[k], throttle);
                    Advance(driver, dl, engine, order, seconds);
                    points[l, k] = Record(driver, dl, engine, order, cycles);
                    bytes += points[l, k].Ex.Length * 12L;
                }
            }
            return new Table { Rpms = rpms.ToArray(), Loads = loads, Points = points, ByMap = byMap, Cycles = cycles, CycleDegrees = e.CycleDegrees, Bytes = bytes };
        }

        /// <summary>Steers the throttle until the manifold sits at <paramref name="bar"/>, by a slow integral (the plate
        /// answers in 40 ms and the manifold pulses within a cycle), and returns where it settled.</summary>
        private static float Steer(Driver driver, Driveline dl, EngineSynth engine, float rpm, float bar, float throttle, float seconds)
        {
            float dt = 1f / Rate;
            for (int i = 0, n = (int)(seconds * Rate); i < n; i++)
            {
                driver.Apply(new DriveOrder(DriverAction.Holding, 100f, rpm, throttle), 1f, dt);
                dl.Step(engine, dt);
                throttle = Math.Clamp(throttle + 1.5f * (bar - engine.ManifoldBar) * dt, 0f, 1f);
            }
            return throttle;
        }

        private static void Advance(Driver driver, Driveline dl, EngineSynth engine, DriveOrder order, float seconds)
        {
            float dt = 1f / Rate, phase = 0f;
            for (int i = 0, n = (int)(seconds * Rate); i < n; i++, phase += dt) { driver.Apply(order, phase, dt); dl.Step(engine, dt); }
        }

        private static Point Record(Driver driver, Driveline dl, EngineSynth engine, DriveOrder order, int cycles)
        {
            float dt = 1f / Rate;
            var ex = new List<float>(); var inn = new List<float>(); var bl = new List<float>();
            double map = 0;
            var starts = new List<int>();
            float last = engine.CrankDegrees;
            // Up to five seconds: an engine stalled under its brake never turns another cycle.
            for (int i = 0; i < 5 * Rate && starts.Count < cycles + 2; i++)
            {
                driver.Apply(order, 1f, dt);
                dl.Step(engine, dt);
                float deg = engine.CrankDegrees;
                if (deg < last) starts.Add(ex.Count);
                last = deg;
                if (starts.Count > 0) { map += engine.ManifoldBar; ex.Add(engine.Exhaust); inn.Add(engine.Intake); bl.Add(engine.Block); }
            }
            if (starts.Count < cycles + 2) throw new InvalidOperationException($"no steady cycles at {order.TargetSpeed:F0} rpm, throttle {order.Throttle}");
            return new Point { Ex = ex.ToArray(), In = inn.ToArray(), Bl = bl.ToArray(), Starts = starts.ToArray(), Map = (float)(map / ex.Count) };
        }
    }

    /// <summary>
    /// Reads a table at a running engine's rpm and load. One crank phase drives all four neighbouring points
    /// (two rpm, two loads), each read at the same fraction of its own cycle, so their firings line up and
    /// each is resampled to the engine's speed. At each cycle's end a new kept cycle is picked at random, never
    /// the same one twice running, and the join crossfades the old cycle's recorded continuation into it over a
    /// quarter cycle, as CycleCache does. A throttle is lagged as the manifold lags it; a manifold pressure is read as
    /// it is, between the two points at each rpm whose own pressures bracket it.
    /// </summary>
    private sealed class Player
    {
        private readonly Table _t;
        private readonly float _logStep, _lagA;
        private double _phase;
        private int _cycle, _prev = -1;
        private float _load = float.NaN;
        private uint _rng;
        private const float JoinShare = 0.25f;

        public Player(Table t, float lagSeconds, uint seed)
        {
            _t = t;
            _logStep = MathF.Log(t.Rpms[1] / t.Rpms[0]);
            _lagA = 1f - MathF.Exp(-1f / (MathF.Max(1e-4f, lagSeconds) * Rate));
            _rng = seed * 2654435761u + 1u;
        }

        public void Read(EngineSynth engine, float[] taps) => Read(engine.Rpm, _t.ByMap ? engine.ManifoldBar : engine.Throttle, taps);

        public void Read(float rpm, float load, float[] taps)
        {
            _load = _t.ByMap || float.IsNaN(_load) ? load : _load + _lagA * (load - _load);
            float u = Math.Clamp(MathF.Log(MathF.Max(1f, rpm) / _t.Rpms[0]) / _logStep, 0f, _t.Rpms.Length - 1.001f);
            int r0 = (int)u; float ru = u - r0;
            Bracket(r0, out int a0, out float au);
            Bracket(r0 + 1, out int b0, out float bu);

            float frac = (float)_phase;
            float ex = 0, inn = 0, bl = 0;
            Add(_t.Points[a0, r0], (1 - ru) * (1 - au), frac, ref ex, ref inn, ref bl);
            Add(_t.Points[a0 + 1, r0], (1 - ru) * au, frac, ref ex, ref inn, ref bl);
            Add(_t.Points[b0, r0 + 1], ru * (1 - bu), frac, ref ex, ref inn, ref bl);
            Add(_t.Points[b0 + 1, r0 + 1], ru * bu, frac, ref ex, ref inn, ref bl);
            taps[0] = ex; taps[1] = inn; taps[2] = bl;

            // The engine's own speed turns the phase: one crank cycle per cycle of the table.
            float cyclesPerSecond = rpm / 60f * 360f / _t.CycleDegrees;
            _phase += cyclesPerSecond / Rate;
            if (_phase >= 1.0)
            {
                _phase -= Math.Floor(_phase);
                _prev = _cycle;
                _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
                int next = (int)(_rng % (uint)(_t.Cycles - 1));
                _cycle = next >= _prev ? next + 1 : next;
            }
        }

        /// <summary>The two loads at one rpm that bracket the current one, and how far between them it lies.</summary>
        private void Bracket(int r, out int l0, out float lu)
        {
            int n = _t.Loads.Length;
            l0 = 0;
            while (l0 < n - 2 && _load > Load(l0 + 1, r)) l0++;
            float lo = Load(l0, r), span = Load(l0 + 1, r) - lo;
            lu = span > 1e-4f ? Math.Clamp((_load - lo) / span, 0f, 1f) : 0f;
        }

        private float Load(int l, int r) => _t.ByMap ? _t.Points[l, r].Map : _t.Loads[l];

        private void Add(Table.Point p, float w, float frac, ref float ex, ref float inn, ref float bl)
        {
            if (w <= 0f) return;
            float a = Sample(p, _cycle, frac, out float ai, out float ab);
            if (_prev >= 0 && _prev + 1 != _cycle && frac < JoinShare)
            {
                // The old cycle's continuation fades out under the new cycle's head.
                float g = 0.5f - 0.5f * MathF.Cos(MathF.PI * frac / JoinShare);
                float c = Sample(p, _prev + 1, frac, out float ci, out float cb);
                a = c + g * (a - c); ai = ci + g * (ai - ci); ab = cb + g * (ab - cb);
            }
            ex += w * a; inn += w * ai; bl += w * ab;
        }

        private static float Sample(Table.Point p, int cycle, float frac, out float inn, out float bl)
        {
            int s = p.Starts[cycle], len = p.Starts[cycle + 1] - s;
            float pos = s + frac * len;
            int i = (int)pos; float f = pos - i;
            int j = Math.Min(i + 1, p.Ex.Length - 1);
            inn = p.In[i] + f * (p.In[j] - p.In[i]);
            bl = p.Bl[i] + f * (p.Bl[j] - p.Bl[i]);
            return p.Ex[i] + f * (p.Ex[j] - p.Ex[i]);
        }
    }

    // ── Where it is heard ─────────────────────────────────────────────────────────────────────

    /// <summary>The voice as the game places a car at <paramref name="d"/> metres: its declared level at its working
    /// distance widened by its outlets, the mixer's rolloff and master, and the air's loss by band.</summary>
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
