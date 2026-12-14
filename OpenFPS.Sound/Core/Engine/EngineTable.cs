using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OpenFPS.Sound.Core.Engine;

/// <summary>
/// One model's engine recorded on a dyno, which a far voice reads instead of integrating the engine (EngineSynth.Table.cs).
/// At each rpm and load it keeps a run of whole crank cycles and one more after them, so every kept cycle has the
/// continuation a join crossfades from, and what the engine did there: its manifold pressure, its torque and the pedal
/// that held it. The rpm grid is logarithmic, from under the idle to over the redline.
///
/// A load is a manifold pressure the throttle is steered to, between the plate shut and wide open, because the manifold
/// says how hard a petrol engine is working and the pedal does not (cruising, the pedal was 4 to 10 dB off). A turbo
/// diesel's manifold is its boost, for the same reason; a diesel without one never leaves the atmosphere, and its loads
/// are pedal positions. Measured in the lab against the synthesis on a town drive (docs/EFFICIENCY.md, stage 4).
/// </summary>
public sealed class EngineTable
{
    /// <summary>The rpm grid, rising in equal ratios.</summary>
    public readonly float[] Rpms;
    /// <summary>Points by [load, rpm]; load 0 is the plate shut, the last wide open.</summary>
    public readonly Point[,] Points;
    public readonly int Loads;
    /// <summary>Whole cycles kept at each point.</summary>
    public readonly int Cycles;
    /// <summary>Whether the loads are manifold pressures the throttle was steered to, or pedal positions.</summary>
    public readonly bool ByMap;
    /// <summary>What the three taps take, bytes.</summary>
    public readonly long Bytes;
    private readonly float _logStep;

    /// <summary>
    /// One point: three taps (exhaust, intake, block) as sixteen-bit samples, each with its own scale, and the boundaries of
    /// its cycles. Sixteen bits hold the tap 96 dB under its own peak, far under anything a far voice is heard at.
    /// </summary>
    public sealed class Point
    {
        public required short[] Ex, In, Bl;
        public required float ExScale, InScale, BlScale;
        /// <summary>Cycles + 2 boundaries, in samples.</summary>
        public required int[] Starts;
        /// <summary>Mean manifold pressure over the kept cycles, bar.</summary>
        public float Map;
        /// <summary>Mean brake torque, N m: the gas's less the engine's own friction and accessories.</summary>
        public float Torque;
        /// <summary>The pedal that held this point.</summary>
        public float Throttle;
        /// <summary>The mean share of the intake's bore open: the plate's and the idle air's.</summary>
        public float Open;
        public int Length => Ex.Length;

        /// <summary>The three taps at <paramref name="frac"/> of kept cycle <paramref name="cycle"/>, between samples.</summary>
        public void Read(int cycle, float frac, out float ex, out float inn, out float bl)
        {
            int s = Starts[cycle], len = Starts[cycle + 1] - s;
            float pos = s + frac * len;
            int i = (int)pos; float f = pos - i;
            int j = Math.Min(i + 1, Ex.Length - 1);
            ex = (Ex[i] + f * (Ex[j] - Ex[i])) * ExScale;
            inn = (In[i] + f * (In[j] - In[i])) * InScale;
            bl = (Bl[i] + f * (Bl[j] - Bl[i])) * BlScale;
        }
    }

    private EngineTable(float[] rpms, Point[,] points, int cycles, bool byMap, bool plate, long bytes)
    {
        Rpms = rpms; Points = points; Loads = points.GetLength(0); Cycles = cycles; ByMap = byMap; Bytes = bytes;
        _logStep = MathF.Log(rpms[1] / rpms[0]);
        if (!plate) return;
        // Each point's plate opening and what it says of the engine's draw (Breath), for PlateMap.
        _area = new float[Loads, rpms.Length];
        _draw = new float[Loads, rpms.Length];
        _upstream = new float[rpms.Length];
        for (int r = 0; r < rpms.Length; r++)
        {
            _upstream[r] = MathF.Max(1f, points[Loads - 1, r].Map * 1.005f);
            for (int l = 0; l < Loads; l++)
            {
                // As the engine held it: the plate shut, its idle air is the opening (and none once the fuel is cut).
                _area[l, r] = MathF.Max(points[l, r].Open, l > 0 ? _area[l - 1, r] : 0f);
                _draw[l, r] = _area[l, r] / Breath(points[l, r].Map / _upstream[r]);
            }
        }
    }

    // A petrol engine's pedal to its manifold: the plate's flow, a nozzle's from the pressure upstream of it, is what
    // the cylinders draw, in proportion to the manifold's pressure at a given speed. So the plate's area over
    // Breath(manifold / upstream) is a constant of the engine at that speed, which each recorded point measures; between
    // two points it is interpolated by area, and the manifold any pedal holds solved from it. Interpolated by pedal
    // instead, half a pedal at 4,000 rpm held 0.81 bar where the engine holds nearly 1, and the tabled car pulled
    // 500 rpm behind the synthesis.
    private readonly float[,]? _area, _draw;
    private readonly float[]? _upstream;

    private static float PlateArea(float pedal) => 0.0025f + IntakeNetwork.PlateShare(pedal);

    /// <summary>A pressure ratio over a nozzle's flow function at it: the area, per unit of draw, that holds the ratio.
    /// Rises without bound toward 1, where nothing flows.</summary>
    private static float Breath(float ratio)
    {
        float r = Math.Clamp(ratio, 0.01f, 0.9995f);
        const float k = 1.4f, choke = 0.5283f;
        float q = MathF.Max(r, choke);
        float psi = MathF.Sqrt(2f * k / (k - 1f) * (MathF.Pow(q, 2f / k) - MathF.Pow(q, (k + 1f) / k)));
        return r / psi;
    }

    /// <summary>The manifold pressure, bar, a pedal holds in column <paramref name="r"/> (see PlateArea).</summary>
    private float PlateMap(int r, float throttle)
    {
        float a = PlateArea(throttle);
        int l = 0;
        while (l < Loads - 2 && a > _area![l + 1, r]) l++;
        float span = _area![l + 1, r] - _area[l, r];
        float u = span > 1e-6f ? Math.Clamp((a - _area[l, r]) / span, 0f, 1f) : 1f;
        float want = a / (_draw![l, r] + u * (_draw[l + 1, r] - _draw[l, r]));
        // Breath rises monotonically: the ratio that gives it, searched in a table of it, every sample.
        var t = BreathTable;
        if (want <= t[0]) return BreathLo * _upstream![r];
        if (want >= t[^1]) return BreathHi * _upstream![r];
        int lo = 0, hi = t.Length - 1;
        while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (t[mid] < want) lo = mid; else hi = mid; }
        float f = (want - t[lo]) / (t[hi] - t[lo]);
        return (BreathLo + (lo + f) * (BreathHi - BreathLo) / (t.Length - 1)) * _upstream![r];
    }

    private const float BreathLo = 0.01f, BreathHi = 0.9995f;
    private static readonly float[] BreathTable =
        Enumerable.Range(0, 1024).Select(i => Breath(BreathLo + i * (BreathHi - BreathLo) / 1023f)).ToArray();

    /// <summary>How a table is recorded: the rpm step as a ratio, whole cycles kept a point, and how long each point is
    /// held before it is recorded.</summary>
    public readonly record struct Settings(float Step, int Cycles, float SettleSeconds)
    {
        /// <summary>
        /// The game's: rpm steps of 8 per cent and four cycles a point, a third of the lab's heard set (5 per cent, six
        /// cycles, seven loads) at 30 to 33 MB a model before the sixteen bits halved it. The lab's set held 82 to 101 MB a
        /// model and the city has nine.
        /// </summary>
        public static Settings Game => new(0.08f, 4, 0.4f);
        /// <summary>What Cody heard and approved on 2026-12-11 (AudioLab --wavetable).</summary>
        public static Settings Heard => new(0.05f, 6, 0.4f);
    }

    /// <summary>Whether this engine's loads are its manifold's: every petrol engine, and a diesel with a turbo.</summary>
    public static bool LoadsByMap(EngineProfile e) => e.Fuel != FuelType.Diesel || e.BoostBar > 0f;

    /// <summary>
    /// The loads the game records: the plate shut, three manifold pressures and wide open. Petrol at 0.25, 0.45 and 0.7 bar,
    /// where a car cruises and pulls; a turbo diesel at 3, 25 and 67 per cent of its boost, where it lugs, pulls and
    /// spools; a diesel without one at a tenth and three tenths of its pedal.
    /// </summary>
    public static float[] GameLevels(EngineProfile e)
    {
        if (!LoadsByMap(e)) return [0f, 0.1f, 0.3f, 1f];
        float[] maps = e.Fuel == FuelType.Diesel
            ? [1f + 0.03f * e.BoostBar, 1f + 0.25f * e.BoostBar, 1f + 0.67f * e.BoostBar]
            : [0.25f, 0.45f, 0.7f];
        return [0f, .. maps, 1f];
    }

    /// <summary>
    /// Records an engine on the dyno: one engine per load, swept upward, so its temperatures carry from point to point as
    /// they would in a car gathering speed. With <paramref name="byMap"/> the inner levels are manifold pressures, bar,
    /// the throttle steered to each; the first and last are always the plate shut and wide open.
    /// </summary>
    public static EngineTable Build(EngineProfile e, float rate, Settings s, float[] levels, bool byMap,
                                    MixSettings? mix = null, CancellationToken cancel = default)
    {
        var rec = new Recording(e, rate, s, levels, byMap, mix, cancel);
        while (rec.Step()) { }
        return rec.Table!;
    }

    /// <summary>
    /// A table being recorded in short steps, for a pool that must not hold a worker for half a minute (EngineTables).
    /// Each <see cref="Step"/> runs a few thousand samples of the dyno, a few milliseconds; the steps are the loops of
    /// <see cref="Build"/> cut where they stand, so the recorded table is the same to the bit however they are
    /// scheduled. Build itself runs them one after the other.
    /// </summary>
    public sealed class Recording
    {
        private readonly IEnumerator<bool> _run;
        private EngineTable? _table;

        public Recording(EngineProfile e, float rate, Settings s, float[] levels, bool byMap,
                         MixSettings? mix = null, CancellationToken cancel = default)
            => _run = Run(e, rate, s, levels, byMap, mix, cancel).GetEnumerator();

        /// <summary>The finished table; null until <see cref="Step"/> has returned false.</summary>
        public EngineTable? Table => _table;

        /// <summary>Runs the next slice. True while there is more to record.</summary>
        public bool Step() => _table == null && _run.MoveNext();

        private IEnumerable<bool> Run(EngineProfile e, float rate, Settings s, float[] levels, bool byMap,
                                      MixSettings? mix, CancellationToken cancel)
        {
            var rpms = new List<float>();
            for (float r = e.IdleRpm * 0.9f; r < e.RedlineRpm * 1.02f; r *= 1f + s.Step) rpms.Add(r);
            var points = new Point[levels.Length, rpms.Count];
            long bytes = 0;
            for (int l = 0; l < levels.Length; l++)
            {
                var dyno = new Dyno(e, rate, mix);
                foreach (bool more in dyno.Start()) yield return more;
                bool steered = byMap && l > 0 && l < levels.Length - 1;
                float throttle = steered ? 0.1f : levels[l];
                for (int k = 0; k < rpms.Count; k++)
                {
                    cancel.ThrowIfCancellationRequested();
                    float seconds = k == 0 ? 1.5f : s.SettleSeconds;
                    if (steered)
                    {
                        foreach (bool more in dyno.Steer(rpms[k], levels[l], throttle, seconds + 0.4f)) yield return more;
                        throttle = dyno.Steered;
                    }
                    foreach (bool more in dyno.Hold(rpms[k], throttle, seconds)) yield return more;
                    foreach (bool more in dyno.Record(rpms[k], throttle, s.Cycles)) yield return more;
                    points[l, k] = dyno.Recorded!;
                    bytes += points[l, k].Length * 6L;
                }
            }
            // A pedal reads its load by the pedals that held each point, so they must not fall as the load rises: a
            // steered point the plate could not reach sits where the one under it did.
            for (int k = 0; k < rpms.Count; k++)
                for (int l = 1; l < levels.Length; l++)
                    points[l, k].Throttle = MathF.Max(points[l, k].Throttle, points[l - 1, k].Throttle);
            _table = new EngineTable(rpms.ToArray(), points, s.Cycles, byMap, plate: e.Fuel != FuelType.Diesel, bytes);
        }
    }

    /// <summary>The game's table for an engine (Settings.Game, GameLevels).</summary>
    public static EngineTable BuildForGame(EngineProfile e, float rate, MixSettings? mix, CancellationToken cancel = default)
        => Build(e, rate, Settings.Game, GameLevels(e), LoadsByMap(e), mix, cancel);

    // ── Reading ───────────────────────────────────────────────────────────────────────────────

    /// <summary>The rpm column under <paramref name="rpm"/> and how far toward the next it lies.</summary>
    public void Column(float rpm, out int r0, out float ru)
    {
        float u = Math.Clamp(MathF.Log(MathF.Max(1f, rpm) / Rpms[0]) / _logStep, 0f, Rpms.Length - 1.001f);
        r0 = (int)u; ru = u - r0;
    }

    /// <summary>The load, as a fractional index, that a pedal holds at an rpm, the two columns blended: through the plate
    /// for a petrol engine (PlateMap), otherwise between the two points whose pedals bracket it.</summary>
    public float LoadFromThrottle(int r0, float ru, float throttle)
        => (1f - ru) * PedalLoad(r0, throttle) + ru * PedalLoad(r0 + 1, throttle);

    private float PedalLoad(int r, float throttle)
        => _area != null ? Invert(r, PlateMap(r, throttle), map: true) : Invert(r, throttle, map: false);

    /// <summary>The load, as a fractional index, of a manifold pressure, bar.</summary>
    public float LoadFromMap(int r0, float ru, float bar)
        => (1f - ru) * Invert(r0, bar, map: true) + ru * Invert(r0 + 1, bar, map: true);

    private float Invert(int r, float x, bool map)
    {
        int l0 = 0;
        while (l0 < Loads - 2 && x > Of(l0 + 1, r, map)) l0++;
        float lo = Of(l0, r, map), span = Of(l0 + 1, r, map) - lo;
        return l0 + (span > 1e-5f ? Math.Clamp((x - lo) / span, 0f, 1f) : 0f);
    }

    private float Of(int l, int r, bool map) => map ? Points[l, r].Map : Points[l, r].Throttle;

    /// <summary>The recorded brake torque, N m, at a column and fractional load.</summary>
    public float Torque(int r0, float ru, float load)
    {
        Split(load, out int l0, out float lu);
        return Blend(Points[l0, r0].Torque, Points[l0 + 1, r0].Torque, Points[l0, r0 + 1].Torque, Points[l0 + 1, r0 + 1].Torque, ru, lu);
    }

    /// <summary>The pedal that held a column's fractional load (a diesel's fuel).</summary>
    public float Throttle(int r0, float ru, float load)
    {
        Split(load, out int l0, out float lu);
        return Blend(Points[l0, r0].Throttle, Points[l0 + 1, r0].Throttle, Points[l0, r0 + 1].Throttle, Points[l0 + 1, r0 + 1].Throttle, ru, lu);
    }

    /// <summary>The recorded manifold pressure, bar, at a column and fractional load.</summary>
    public float Map(int r0, float ru, float load)
    {
        Split(load, out int l0, out float lu);
        return Blend(Points[l0, r0].Map, Points[l0 + 1, r0].Map, Points[l0, r0 + 1].Map, Points[l0 + 1, r0 + 1].Map, ru, lu);
    }

    public void Split(float load, out int l0, out float lu)
    {
        load = Math.Clamp(load, 0f, Loads - 1.001f);
        l0 = (int)load; lu = load - l0;
    }

    private static float Blend(float a0, float a1, float b0, float b1, float ru, float lu)
        => (1f - ru) * (a0 + lu * (a1 - a0)) + ru * (b0 + lu * (b1 - b0));

    // ── On disk ───────────────────────────────────────────────────────────────────────────────

    private const int FileMagic = 0x4C42544F;   // "OTBL"

    /// <summary>Writes the table under <paramref name="key"/> (EngineTables.Key), which a read must match.</summary>
    public void Write(Stream stream, string key)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(FileMagic);
        w.Write(key);
        w.Write(Cycles); w.Write(ByMap); w.Write(_area != null); w.Write(Bytes);
        WriteArray(w, Rpms);
        w.Write(Loads);
        for (int l = 0; l < Loads; l++)
            for (int r = 0; r < Rpms.Length; r++)
            {
                var p = Points[l, r];
                WriteArray(w, p.Ex); WriteArray(w, p.In); WriteArray(w, p.Bl);
                w.Write(p.ExScale); w.Write(p.InScale); w.Write(p.BlScale);
                WriteArray(w, p.Starts);
                w.Write(p.Map); w.Write(p.Torque); w.Write(p.Throttle); w.Write(p.Open);
            }
    }

    /// <summary>A table written under <paramref name="key"/>, or null for another key or a file that is not one.</summary>
    public static EngineTable? Read(Stream stream, string key)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        if (r.ReadInt32() != FileMagic || r.ReadString() != key) return null;
        int cycles = r.ReadInt32(); bool byMap = r.ReadBoolean(), plate = r.ReadBoolean(); long bytes = r.ReadInt64();
        var rpms = ReadArray<float>(r);
        int loads = r.ReadInt32();
        if (rpms.Length < 2 || loads < 2) return null;
        var points = new Point[loads, rpms.Length];
        for (int l = 0; l < loads; l++)
            for (int k = 0; k < rpms.Length; k++)
            {
                short[] ex = ReadArray<short>(r), inn = ReadArray<short>(r), bl = ReadArray<short>(r);
                float exScale = r.ReadSingle(), inScale = r.ReadSingle(), blScale = r.ReadSingle();
                var starts = ReadArray<int>(r);
                if (starts.Length != cycles + 2 || inn.Length != ex.Length || bl.Length != ex.Length) return null;
                points[l, k] = new Point
                {
                    Ex = ex, In = inn, Bl = bl, ExScale = exScale, InScale = inScale, BlScale = blScale, Starts = starts,
                    Map = r.ReadSingle(), Torque = r.ReadSingle(), Throttle = r.ReadSingle(), Open = r.ReadSingle(),
                };
            }
        return new EngineTable(rpms, points, cycles, byMap, plate, bytes);
    }

    private static void WriteArray<T>(BinaryWriter w, T[] a) where T : unmanaged
    {
        w.Write(a.Length);
        w.Write(MemoryMarshal.AsBytes(a.AsSpan()));
    }

    private static T[] ReadArray<T>(BinaryReader r) where T : unmanaged
    {
        int n = r.ReadInt32();
        // A count no table holds is a damaged file, not an allocation to try.
        if (n < 0 || n > 1 << 24) throw new InvalidDataException("engine table: bad length");
        var a = new T[n];
        r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(a.AsSpan()));
        return a;
    }

    // ── The dyno ──────────────────────────────────────────────────────────────────────────────

    /// <summary>The engine alone on the dyno's brake (Driveline.DynoTorque), started the way a driver starts it.</summary>
    private sealed class Dyno
    {
        private readonly EngineSynth _e;
        private readonly float _dt;
        private readonly int _rate;

        /// <summary>A slice of the dyno's run, in samples (a power of two less one, for a mask): a few milliseconds.</summary>
        private const int SliceMask = 2047;

        /// <summary>Where <see cref="Steer"/> settled the throttle, and the point <see cref="Record"/> made.</summary>
        public float Steered;
        public Point? Recorded;

        public Dyno(EngineProfile p, float rate, MixSettings? mix)
        {
            _e = new EngineSynth(p, rate, 7);
            if (mix != null) _e.Mix = mix;
            _dt = 1f / rate;
            _rate = (int)rate;
        }

        /// <summary>Half a second on the starter, then the key turned until it catches, and a second and a half idling.</summary>
        public IEnumerable<bool> Start()
        {
            var p = _e.Profile;
            for (int i = 0, n = _rate / 2; i < n; i++)
            {
                _e.Ignition = false; _e.Starter = true; _e.Throttle = 0f;
                Free();
                if ((i & SliceMask) == SliceMask) yield return true;
            }
            for (int i = 0, n = (int)(1.5f * _rate); i < n; i++)
            {
                _e.Ignition = true;
                _e.Starter = _e.StarterLaw ? _e.HoldStarter(true, _dt) : _e.Rpm < p.CrankingRpm * 1.6f && i * _dt < 3f;
                _e.Throttle = _e.Starter ? _e.StartingPedal : 0f;
                Free();
                if ((i & SliceMask) == SliceMask) yield return true;
            }
        }

        private void Free()
        {
            _e.ExternalInertia = 0f;
            _e.LoadTorque = 0f;
            _e.Step();
        }

        private void Braked(float rpm, float throttle)
        {
            _e.Ignition = true; _e.Starter = _e.Rpm < 100f;
            _e.Throttle = throttle;
            _e.ExternalInertia = Driveline.DynoInertia;
            _e.LoadTorque = Driveline.DynoTorque(_e.Profile, _e.Rpm * 2f * MathF.PI / 60f, rpm);
            _e.Step();
        }

        public IEnumerable<bool> Hold(float rpm, float throttle, float seconds)
        {
            for (int i = 0, n = (int)(seconds * _rate); i < n; i++)
            {
                Braked(rpm, throttle);
                if ((i & SliceMask) == SliceMask) yield return true;
            }
        }

        /// <summary>Steers the throttle until the manifold sits at <paramref name="bar"/>, by a slow integral (the plate
        /// answers in 40 ms and the manifold pulses within a cycle), and leaves where it settled in <see cref="Steered"/>.</summary>
        public IEnumerable<bool> Steer(float rpm, float bar, float throttle, float seconds)
        {
            for (int i = 0, n = (int)(seconds * _rate); i < n; i++)
            {
                Braked(rpm, throttle);
                throttle = Math.Clamp(throttle + 1.5f * (bar - _e.ManifoldBar) * _dt, 0f, 1f);
                if ((i & SliceMask) == SliceMask) yield return true;
            }
            Steered = throttle;
        }

        public IEnumerable<bool> Record(float rpm, float throttle, int cycles)
        {
            var ex = new List<float>(); var inn = new List<float>(); var bl = new List<float>();
            double map = 0, torque = 0, open = 0;
            var starts = new List<int>();
            float last = _e.CrankDegrees;
            // Up to five seconds: an engine stalled under its brake never turns another cycle.
            for (int i = 0; i < 5 * _rate && starts.Count < cycles + 2; i++)
            {
                Braked(rpm, throttle);
                float deg = _e.CrankDegrees;
                if (deg < last) starts.Add(ex.Count);
                last = deg;
                if (starts.Count > 0)
                {
                    ex.Add(_e.Exhaust); inn.Add(_e.Intake); bl.Add(_e.Block);
                    // Over the kept cycles only: the one after them is there for the joins.
                    if (starts.Count <= cycles) { map += _e.ManifoldBar; torque += _e.Torque; open += _e.ThrottleOpen; }
                }
                if ((i & SliceMask) == SliceMask) yield return true;
            }
            if (starts.Count < cycles + 2) throw new InvalidOperationException($"no steady cycles at {rpm:F0} rpm, throttle {throttle:F2}");
            int kept = starts[cycles] - starts[0];
            Recorded = new Point
            {
                Ex = Quantise(ex, out float exScale), In = Quantise(inn, out float inScale), Bl = Quantise(bl, out float blScale),
                ExScale = exScale, InScale = inScale, BlScale = blScale,
                Starts = starts.ToArray(),
                Map = (float)(map / kept), Torque = (float)(torque / kept), Throttle = throttle, Open = (float)(open / kept),
            };
        }

        private static short[] Quantise(List<float> x, out float scale)
        {
            float peak = 0f;
            foreach (float v in x) peak = MathF.Max(peak, MathF.Abs(v));
            scale = peak > 0f ? peak / short.MaxValue : 1f;
            var q = new short[x.Count];
            for (int i = 0; i < q.Length; i++) q[i] = (short)MathF.Round(x[i] / scale);
            return q;
        }
    }
}

/// <summary>
/// The engine tables a process has, by model: asked for by a far voice that has none yet, built a few at a time as
/// jobs of the host's work pool at its lowest class (<see cref="RunSteps"/>), never where sounds are placed or mixed.
/// Until one is ready the voice
/// runs at half rate as before. They are held to a budget (OPENFPS_ENGINE_TABLES_MB, 512 by default); a model past it
/// keeps the half-rate engine.
///
/// A built table is kept on disk where the host says (<see cref="Folder"/>; the client's is beside its door renders),
/// so a model is recorded once, not every run: 9 to 58 s of a core a model, 23 models at the city's spawn. Read back it is
/// ready in well under a second. The folder is named by <see cref="Name"/>, a hash of the engine synthesis's sources
/// (EngineModelFingerprint) and <c>Version</c>; each file by its model's whole profile, the rate and the recording
/// settings (<see cref="Key"/>), so a changed engine or a retuned model is recorded again and nothing is played from
/// an old one. Tables kept on disk are queued ahead of any still to be recorded.
/// </summary>
public static class EngineTables
{
    private sealed class Entry
    {
        public required EngineProfile Profile;
        public required float Rate;
        public required bool ValveJet;
        public volatile EngineTable? Table;
        public volatile string State = "waiting";
        /// <summary>What it is recorded from (<see cref="Key"/>), worked out on the tables' thread; null if it could not be.</summary>
        public string? Key;
        /// <summary>The entry of an equal model asked for first, whose table this one plays: a machine makes its profile
        /// anew, so six mowers are six profiles and one model.</summary>
        public volatile Entry? Same;
        public EngineTable? Played => (Same ?? this).Table;
    }

    /// <summary>The manual lever for a change the fingerprint cannot see (a file the synthesis starts to use, the format).</summary>
    private const int Version = 1;
    private const string Prefix = "engine-";

    /// <summary>The folder name for this build's engine synthesis: its sources' hash and the version.</summary>
    public static string Name => Prefix + EngineModelFingerprint.Hash + "-v" + Version;

    /// <summary>Whether a folder beside the door renders is an engine tables' folder, of whatever build.</summary>
    public static bool IsTableFolder(string name) => name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Where built tables are kept and read back from; null (the tests', the lab's) keeps none. Set by the host
    /// before the first table is asked for.</summary>
    public static string? Folder { get; set; }

    private static Entry[] _entries = [];
    private static readonly object Gate = new();
    private static readonly ConcurrentQueue<Entry> Queue = new();
    /// <summary>Models with no table kept on disk, to record once every kept one has been read.</summary>
    private static readonly ConcurrentQueue<Entry> ToRecord = new();
    private static long _bytes;
    /// <summary>Lanes running, under <see cref="LaneLock"/>.</summary>
    private static int _lanes;
    private static readonly object LaneLock = new();

    /// <summary>
    /// Tables built at once. One builder took half a minute a model on an idle machine, and on Cody's with the game
    /// drawing it had built 6 of the city's 23 after two sessions (2026-12-12): the rest ran at half rate, 0.1 to 0.25 of
    /// a core each against a table's 0.05, and the render pool needed 7 cores where 3 do. A builder is a lane: a job
    /// that takes the next model and records it a slice at a time. The count only bounds how many models are recorded
    /// together; a model's table is the same whichever lane takes it.
    /// </summary>
    private static readonly int Builders = Math.Clamp(System.Environment.ProcessorCount / 8, 1, 3);

    /// <summary>
    /// Queues a job cut into steps on the host's pool, at its lowest class, and says whether it was taken: the job runs
    /// a step, and is queued again while the step returns true. The host sets it (the library does not reach the pool).
    /// Unset, as in a test or the lab, each lane runs on a thread of its own at the lowest priority.
    /// </summary>
    public static Func<Func<bool>, bool>? RunSteps { get; set; }

    /// <summary>For the unset case: puts the calling builder thread below the mixer, the engine producers and the draw
    /// threads, as <see cref="Thread.Priority"/> does nothing on Linux.</summary>
    public static Action<string>? LowerThread { get; set; }

    /// <summary>The most the tables may hold, bytes. The city's 23 models hold 330 MB (2026-12-12); at 256 four of them
    /// stayed at half rate for good.</summary>
    public static long BudgetBytes { get; set; } =
        (long.TryParse(System.Environment.GetEnvironmentVariable("OPENFPS_ENGINE_TABLES_MB"), out long mb) ? mb : 512L) * 1024 * 1024;

    /// <summary>What the tables built so far hold, bytes.</summary>
    public static long Bytes => Interlocked.Read(ref _bytes);

    /// <summary>
    /// This engine's table if it is ready; otherwise it is asked for (once) and null comes back. A scan of a handful
    /// of entries without a lock, so a render thread may ask.
    /// </summary>
    public static EngineTable? For(EngineProfile e, float rate, bool valveJet)
    {
        foreach (var x in Volatile.Read(ref _entries))
            if (ReferenceEquals(x.Profile, e) && x.Rate == rate && x.ValveJet == valveJet) return x.Played;
        lock (Gate)
        {
            foreach (var x in _entries)
                if (ReferenceEquals(x.Profile, e) && x.Rate == rate && x.ValveJet == valveJet) return x.Played;
            var entry = new Entry { Profile = e, Rate = rate, ValveJet = valveJet };
            Volatile.Write(ref _entries, [.. _entries, entry]);
            Queue.Enqueue(entry);
            StartLane();
        }
        return null;
    }

    /// <summary>Starts a lane if fewer than <see cref="Builders"/> are running. A lane that finds nothing to do ends, under the
    /// same lock, so an entry queued just before it ends is seen by it, and one queued after starts a lane.</summary>
    private static void StartLane()
    {
        lock (LaneLock)
        {
            if (_lanes >= Builders) return;
            var lane = new Lane();
            bool taken;
            var run = RunSteps;
            if (run != null) taken = run(lane.Step);
            else
            {
                new Thread(() => { LowerThread?.Invoke("engine tables"); while (lane.Step()) { } })
                    { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "engine tables" }.Start();
                taken = true;
            }
            if (taken) _lanes++;
        }
    }

    /// <summary>A table built elsewhere, for the lab and the tests, which build theirs on their own thread and wait.</summary>
    public static void Install(EngineProfile e, float rate, bool valveJet, EngineTable table)
    {
        lock (Gate)
        {
            var entry = new Entry { Profile = e, Rate = rate, ValveJet = valveJet, Table = table, State = "ready, installed" };
            entry.Key = KeyOrNull(entry);
            Volatile.Write(ref _entries, [.. _entries.Where(x => !(ReferenceEquals(x.Profile, e) && x.Rate == rate && x.ValveJet == valveJet)), entry]);
            Interlocked.Add(ref _bytes, table.Bytes);
        }
    }

    /// <summary>One line a model: ready with its size and build time, building, waiting, over budget or failed.</summary>
    public static string Status()
    {
        var all = Volatile.Read(ref _entries);
        if (all.Length == 0) return "no engine tables asked for yet";
        var own = all.Where(x => x.Same == null).ToArray();
        int ready = own.Count(x => x.Table != null), shared = all.Length - own.Length;
        return $"{ready} of {own.Length} engine tables ready, {Bytes / 1048576.0:F0} MB"
             + (shared > 0 ? $", {shared} more voices' models the same as one of these" : "") + ": "
             + string.Join("; ", own.Select(x => $"{x.Profile.Name} {x.State}"));
    }

    /// <summary>
    /// What a game table is recorded from: the model's whole profile, the rate, the valve jet and the game's settings and
    /// loads, hashed. A file is named by it and holds it, so a file from another model or recording is never read.
    /// </summary>
    public static string Key(EngineProfile e, float rate, bool valveJet)
    {
        var s = EngineTable.Settings.Game;
        var inv = CultureInfo.InvariantCulture;
        string text = string.Join("|",
            JsonSerializer.Serialize(e, KeyJson), rate.ToString("R", inv), valveJet ? "jet" : "nojet",
            s.Step.ToString("R", inv), s.Cycles.ToString(inv), s.SettleSeconds.ToString("R", inv),
            string.Join(",", EngineTable.GameLevels(e).Select(x => x.ToString("R", inv))));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..20].ToLowerInvariant();
    }

    // A profile may hold an infinity (a limit that is never reached), which plain JSON refuses.
    private static readonly JsonSerializerOptions KeyJson =
        new() { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

    /// <summary>The file a model's table is kept in: its name for a reader of the folder, then its key.</summary>
    internal static string FileOf(string folder, EngineProfile e, string key)
    {
        var name = new string(e.Name.Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_').ToArray());
        return Path.Combine(folder, $"{name}-{key}.table");
    }

    /// <summary>
    /// One builder: each <see cref="Step"/> takes the next model (those kept on disk first: a model half a minute in the
    /// recording must not hold back one read in a moment) or runs a slice of the one it is recording. It ends, returning
    /// false, when nothing waits.
    /// </summary>
    private sealed class Lane
    {
        private Entry? _recording;
        private EngineTable.Recording? _rec;
        private Stopwatch? _clock;

        public bool Step()
        {
            try
            {
                if (_rec != null) return Advance();
                if (Queue.TryDequeue(out var entry)) { Take(entry); return true; }
                if (ToRecord.TryDequeue(out var record)) { Begin(record); return true; }
                lock (LaneLock)
                {
                    if (!Queue.IsEmpty || !ToRecord.IsEmpty) return true;
                    _lanes--;
                    return false;
                }
            }
            catch (Exception ex)
            {
                if (_recording != null) _recording.State = "failed: " + ex.Message;
                _recording = null; _rec = null;
                return true;
            }
        }

        private static void Take(Entry entry)
        {
            string? key = KeyOrNull(entry);
            // An equal model asked for under another profile plays that one's table: recorded once, held once. Under the
            // lock, so two lanes keying two equal models at once do not each take the other for the one recorded.
            lock (Gate)
            {
                entry.Key = key;
                if (key != null
                    && Volatile.Read(ref _entries).FirstOrDefault(x => x != entry && x.Same == null && x.Key == key) is { } same)
                {
                    entry.Same = same;
                    return;
                }
            }
            if (Bytes >= BudgetBytes) entry.State = "over the budget";
            else if (!Load(entry)) ToRecord.Enqueue(entry);
        }

        private void Begin(Entry entry)
        {
            if (Bytes >= BudgetBytes) { entry.State = "over the budget"; return; }
            entry.State = "building";
            _recording = entry;
            _clock = Stopwatch.StartNew();
            _rec = new EngineTable.Recording(entry.Profile, entry.Rate, EngineTable.Settings.Game, EngineTable.GameLevels(entry.Profile),
                                             EngineTable.LoadsByMap(entry.Profile), new MixSettings { ValveJetNoise = entry.ValveJet });
        }

        private bool Advance()
        {
            if (_rec!.Step()) return true;
            var entry = _recording!;
            var table = _rec.Table!;
            _rec = null; _recording = null;
            Interlocked.Add(ref _bytes, table.Bytes);
            entry.State = $"ready, {table.Bytes / 1048576.0:F0} MB in {_clock!.Elapsed.TotalSeconds:F0} s";
            entry.Table = table;
            Store(entry, table);
            return true;
        }
    }

    private static string? KeyOrNull(Entry entry)
    {
        try { return Key(entry.Profile, entry.Rate, entry.ValveJet); }
        catch (Exception) { return null; }   // recorded all the same, only not kept or shared
    }

    /// <summary>Reads a model's kept table, if there is one. Any failure only means it is recorded again.</summary>
    private static bool Load(Entry entry)
    {
        string? folder = Folder;
        if (folder == null || entry.Key is not { } key) return false;
        try
        {
            string path = FileOf(folder, entry.Profile, key);
            if (!File.Exists(path)) return false;
            var clock = Stopwatch.StartNew();
            EngineTable? table;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
                table = EngineTable.Read(f, key);
            if (table == null) return false;
            Interlocked.Add(ref _bytes, table.Bytes);
            entry.State = $"ready, {table.Bytes / 1048576.0:F0} MB read in {clock.Elapsed.TotalMilliseconds:F0} ms";
            entry.Table = table;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or EndOfStreamException)
        {
            return false;
        }
    }

    private static int _pruned;

    /// <summary>Keeps a recorded table: written to a temporary file and moved, so a reader never sees half of it. Any
    /// failure only means it is recorded again next run.</summary>
    private static void Store(Entry entry, EngineTable table)
    {
        string? folder = Folder;
        if (folder == null || entry.Key is not { } key) return;
        try
        {
            Directory.CreateDirectory(folder);
            PruneOtherBuilds(folder);
            string path = FileOf(folder, entry.Profile, key), temp = path + ".part";
            using (var f = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                table.Write(f, key);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Tables kept for another build's engine are stale: removed, once a run. Only engine folders are touched.</summary>
    private static void PruneOtherBuilds(string folder)
    {
        if (Interlocked.Exchange(ref _pruned, 1) == 1) return;
        var parent = Directory.GetParent(folder);
        if (parent == null) return;
        foreach (var other in parent.GetDirectories())
            if (IsTableFolder(other.Name) && !string.Equals(other.Name, Name, StringComparison.OrdinalIgnoreCase))
                other.Delete(recursive: true);
    }
}
