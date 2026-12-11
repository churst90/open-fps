using System.Runtime.CompilerServices;

namespace OpenFPS.Sound.Core.Engine;

/// <summary>
/// A far engine read from its model's table (EngineTable) instead of integrated. The crank goes on turning: the table's
/// recorded torque at its speed and load against what the driveline asks, through the same inertia, so the driver, the
/// gears and the governor see an engine. The load is a fractional index between the table's recorded loads, led by the
/// pedal through each column's recorded pedals and lagged as the manifold (or the turbo) lags it. The sound is the four
/// neighbouring points read at one crank phase, the engine's own, so the firing never moves.
/// In the lab the tabled voice cost a quarter of the full one with the engine physics stopped (docs/EFFICIENCY.md, stage 4).
/// </summary>
public sealed partial class EngineSynth
{
    /// <summary>One engine's place in its table: the load, the idle governor's integral and the cycles being read.</summary>
    private sealed class TableRun
    {
        public readonly EngineTable T;
        public float Load, Governor;
        public int Cycle, Prev = -1;
        public uint Rng;
        public double LastTheta;
        public float Ex, In, Bl;

        public TableRun(EngineTable t, int seed)
        {
            T = t;
            Rng = (uint)seed * 2654435761u | 1u;
        }
    }

    /// <summary>The share of a cycle over which a join crossfades the old cycle's continuation into the new.</summary>
    private const float TableJoin = 0.25f;
    /// <summary>A petrol manifold's lag behind its plate, s: what the lab's pedal axis was set to by measurement.</summary>
    private const float TableManifoldSeconds = 0.05f;

    /// <summary>The share of the intake's bore open now, the idle air's bypass with the plate (EngineTable records it).</summary>
    internal float ThrottleOpen => _intake.ThrottleOpen;

    /// <summary>The table takes this engine where it is: its load from its manifold (or its pedal, without one).</summary>
    private void EnterTable(TableRun s)
    {
        var t = s.T;
        t.Column(Rpm, out int r0, out float ru);
        s.Load = t.ByMap ? t.LoadFromMap(r0, ru, ManifoldBar) : t.LoadFromThrottle(r0, ru, _pedal);
        s.Governor = Profile.Fuel == FuelType.Diesel ? t.LoadFromThrottle(r0, ru, _idleAir)
            : Throttle < 0.04f ? MathF.Min(s.Load, 1f) : 0f;
        s.LastTheta = _theta;
        s.Prev = -1;
    }

    /// <summary>One sample of the table's crank: the load toward what the pedal and the idle governor ask, the torque
    /// recorded there against the load on the crank.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void TableCrank(TableRun s)
    {
        var e = Profile;
        var t = s.T;
        float rpm = Rpm;
        t.Column(rpm, out int r0, out float ru);
        // The idle governor, or an all-speed governor's set speed: a speed loop on the load itself, with an integral that
        // stops where the load it drives is pinned. Within the first recorded step unless a speed is set. Driving, a
        // diesel's rack takes the larger of the pedal and the fuel its governor last held, as the synthesis's does:
        // without it a step van needed three times the pedal to hold its speed (lab, 2026-12-11).
        bool governed = GovernedRpm > 0f, diesel = e.Fuel == FuelType.Diesel;
        bool governing = Throttle < 0.04f || governed;
        float want = t.LoadFromThrottle(r0, ru, diesel && !governing ? MathF.Max(Throttle, _idleAir) : Throttle);
        if (governing)
        {
            float err = ((governed ? GovernedRpm : e.IdleRpm) - rpm) / e.IdleRpm;
            float cap = governed ? t.Loads - 1 : 1f;
            bool pinned = (s.Governor <= 0f && err < 0f) || (s.Governor >= cap && err > 0f);
            if (!pinned) s.Governor = Math.Clamp(s.Governor + 2f * err * _dt, 0f, cap);
            want = MathF.Max(want, Math.Clamp(s.Governor + 8f * err, 0f, cap));
            if (diesel) _idleAir = t.Throttle(r0, ru, s.Governor);
        }
        // The limiter cuts the fuel.
        if (rpm > e.RedlineRpm) want = 0f;
        bool turbo = diesel && e.Induction == Induction.Turbocharged;
        // A diesel's turbo lags the load only on the way up: a lifted pedal cuts the fuel within a cycle. At half the lag
        // down, a step van in neutral between gears flared to 4,800 rpm where the full engine fell (lab, 2026-12-11).
        float lag = turbo && want > s.Load ? MathF.Max(0.1f, e.Mechanical.TurboLagSeconds) : TableManifoldSeconds;
        s.Load += (want - s.Load) * MathF.Min(1f, _dt / lag);

        float torque = t.Torque(r0, ru, s.Load);
        _theta += _omega * (180.0 / Math.PI) * _dt;
        if (_theta >= _cycleDeg) _theta -= _cycleDeg;
        if (!Ignition || _omega < 0.5f) _syncDegrees = 0f;
        else if (_syncDegrees < float.PositiveInfinity) _syncDegrees += _omega * (180f / MathF.PI) * _dt;
        float net = torque - LoadTorque - (FanLoadTorque + AirConditionerLoadTorque + ExternalLoadTorque);
        _omega = MathF.Max(0f, _omega + net / (e.InertiaKgM2 + MathF.Max(0f, ExternalInertia)) * _dt);
        Torque = torque;
        _map = t.Map(r0, ru, s.Load) * Gas.Atmosphere;
        _pedal = Throttle;
        _rpmSlow += (Rpm - _rpmSlow) * MathF.Min(1f, _dt * 12f);
        _rpmFast = _rpmSlow;
    }

    /// <summary>The table's sound at crank angle <paramref name="theta"/> and this engine's speed and load, into the run's
    /// taps. At each cycle's end a kept cycle is picked at random, never the one just played, and the old one's recorded
    /// continuation fades out under its head.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void TableRead(TableRun s, double theta)
    {
        var t = s.T;
        if (theta < s.LastTheta)
        {
            s.Prev = s.Cycle;
            s.Rng ^= s.Rng << 13; s.Rng ^= s.Rng >> 17; s.Rng ^= s.Rng << 5;
            int next = (int)(s.Rng % (uint)(t.Cycles - 1));
            s.Cycle = next >= s.Prev ? next + 1 : next;
        }
        s.LastTheta = theta;
        float frac = (float)(theta / _cycleDeg);
        t.Column(Rpm, out int r0, out float ru);
        t.Split(s.Load, out int l0, out float lu);
        float ex = 0f, inn = 0f, bl = 0f;
        TableAdd(s, t.Points[l0, r0], (1f - ru) * (1f - lu), frac, ref ex, ref inn, ref bl);
        TableAdd(s, t.Points[l0 + 1, r0], (1f - ru) * lu, frac, ref ex, ref inn, ref bl);
        TableAdd(s, t.Points[l0, r0 + 1], ru * (1f - lu), frac, ref ex, ref inn, ref bl);
        TableAdd(s, t.Points[l0 + 1, r0 + 1], ru * lu, frac, ref ex, ref inn, ref bl);
        s.Ex = ex; s.In = inn; s.Bl = bl;
    }

    private static void TableAdd(TableRun s, EngineTable.Point p, float w, float frac, ref float ex, ref float inn, ref float bl)
    {
        if (w <= 0f) return;
        p.Read(s.Cycle, frac, out float a, out float ai, out float ab);
        if (s.Prev >= 0 && s.Prev + 1 != s.Cycle && frac < TableJoin)
        {
            float g = 0.5f - 0.5f * MathF.Cos(MathF.PI * frac / TableJoin);
            p.Read(s.Prev + 1, frac, out float c, out float ci, out float cb);
            a = c + g * (a - c); ai = ci + g * (ai - ci); ab = cb + g * (ab - cb);
        }
        ex += w * a; inn += w * ai; bl += w * ab;
    }

    /// <summary>A twin taken back from the table: its crank, manifold and turbo where the table left them, its plenum
    /// filled to that manifold. Its pipes ring on from where they stopped and settle in the hand-over's warm-up.</summary>
    private void SeatFromTable(EngineSynth o, double crankLead)
    {
        _theta = Wrap(o._theta + crankLead);
        _omega = o._omega; _syncDegrees = o._syncDegrees;
        _rpmSlow = _rpmFast = o.Rpm;
        _map = o._map; _pedal = o._pedal;
        Torque = o.Torque;
        _intake.SetPlenumPressure(o._map);
        // The boost the table's manifold implies, through the airbox law in UpdateSlow; a petrol turbo's plate sits
        // under it, so this is a floor.
        if (Profile.BoostBar > 0f)
            _spool = MathF.Max(_spool, MathF.Sqrt(MathF.Max(0f, o._map / Gas.Atmosphere - 1f) * 1.01325f / Profile.BoostBar));
    }
}
