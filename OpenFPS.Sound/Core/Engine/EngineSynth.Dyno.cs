using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace OpenFPS.Sound.Core.Engine;

// The virtual dyno (docs/ENGINE_TUNE.md stage 4): a closed-cycle sweep over speed and load that chooses the
// spark, finds where knock limits it, and reads the mixture target, cached per engine and part set. Nothing
// here runs while the game places sounds: the lever is set where the engine is built (VoiceBuilds), or by the
// lab, and the map is made then.
public sealed partial class EngineSynth
{
    private DynoMap? _dyno;

    // The kind of map a key names: the laws that change the closed cycle it is built from.
    private readonly record struct DynoKey(bool Wall, bool Heat, bool Friction);

    // One cache per part set (EngineProfile is an immutable record, compared by reference here), and inside it
    // one map per lever combination; the maps are read only once made.
    private static readonly ConditionalWeakTable<EngineProfile, ConcurrentDictionary<DynoKey, DynoMap>> DynoMaps = new();
    private static int _dynoBuilds;

    /// <summary>The map this engine reads now, for the tests and the lab.</summary>
    internal DynoMap? DynoMapNow => _dyno;

    /// <summary>How many maps have been built in this process, for the cache test.</summary>
    internal static int DynoBuilds => Volatile.Read(ref _dynoBuilds);

    /// <summary>
    /// Builds the map if the lever is on and the engine is spark-ignited; returns the map the engine reads.
    /// A diesel keeps its injection law: the dyno's spark and mixture are for a spark-ignition engine (stage 4
    /// is the spark table's replacement), and a compression-ignition engine has neither.
    /// </summary>
    private DynoMap? EnsureDyno()
    {
        if (!_lab.VirtualDyno || Profile.Fuel == FuelType.Diesel)
        {
            _dyno = null;
            _idleAreaFrac = _idleAreaFracStock;
            return null;
        }
        var key = new DynoKey(_wall, _heatFromFuel, _lab.FrictionFromParts);
        var cache = DynoMaps.GetOrCreateValue(Profile);
        if (!cache.TryGetValue(key, out var map))
        {
            map = BuildDynoMap();
            map = cache.GetOrAdd(key, map);
        }
        _dyno = map;
        _idleAreaFrac = IdleAreaFraction(map.IdleMapBar);
        return map;
    }

    /// <summary>
    /// The dyno procedure: a grid of speeds from idle to the redline and loads from closed throttle to wide
    /// open, each point's charge from the manifold pressure, its mixture from the load, its spark swept for
    /// best torque and then pulled back to the knock limit. The idle manifold pressure is solved last, at the
    /// idle's own charge, so the governor's air is sized from it.
    /// </summary>
    private DynoMap BuildDynoMap()
    {
        var e = Profile;
        var rpms = new SortedSet<float>
        {
            e.IdleRpm,
            Math.Clamp(e.PeakTorqueRpm, e.IdleRpm, e.RedlineRpm),
            e.RedlineRpm,
        };
        for (int i = 1; i <= 4; i++) rpms.Add(e.IdleRpm + (e.RedlineRpm - e.IdleRpm) * i / 5f);
        float[] rpmGrid = rpms.ToArray();
        float[] loadGrid = { 0f, 0.25f, 0.5f, 0.7f, 0.85f, 1f };
        var spark = new float[rpmGrid.Length, loadGrid.Length];
        var phi = new float[rpmGrid.Length, loadGrid.Length];
        var knock = new double[rpmGrid.Length, loadGrid.Length];
        var limited = new bool[rpmGrid.Length, loadGrid.Length];

        for (int r = 0; r < rpmGrid.Length; r++)
            for (int l = 0; l < loadGrid.Length; l++)
            {
                float rpm = rpmGrid[r], load = loadGrid[l];
                float pIvc = DynoChargePressure(rpm, load);
                float targetPhi = (float)VirtualDyno.PhiForLoad(load);
                float mbt = (float)VirtualDyno.BestAdvance(adv => DynoCycle(rpm, pIvc, (float)adv, targetPhi, out _),
                                                           VirtualDyno.MinAdvance, VirtualDyno.MaxAdvance);
                double integralAtMbt = 0.0;
                double integralAtBest = 0.0;
                float chosen = mbt;
                if (e.Fuel != FuelType.Diesel)
                {
                    double IntegralAt(double adv)
                    {
                        DynoCycle(rpm, pIvc, (float)adv, targetPhi, out double k);
                        return k;
                    }
                    integralAtMbt = IntegralAt(mbt);
                    chosen = (float)VirtualDyno.LargestAdvanceWithoutKnock(IntegralAt, VirtualDyno.MinAdvance, mbt);
                    integralAtBest = chosen >= mbt - 1e-4 ? integralAtMbt : IntegralAt(chosen);
                }
                spark[r, l] = MathF.Round(chosen * 2f) / 2f;
                phi[r, l] = targetPhi;
                knock[r, l] = integralAtBest;
                limited[r, l] = e.Fuel != FuelType.Diesel && chosen < mbt - 0.05;
            }

        float idleMapBar = SolveIdleMapBar(spark[0, 0]);
        return new DynoMap(rpmGrid, loadGrid, spark, phi, knock, limited, idleMapBar,
                           Interlocked.Increment(ref _dynoBuilds));
    }

    /// <summary>
    /// The pressure at intake closing for a speed and load, Pa absolute: the model's throttle-from-manifold
    /// opening (0.3 to 1 atmosphere) plus the induction's boost at that speed, scaled by the load. The boost is
    /// the slow model's full-throttle spool target (TurboTarget) for a turbo, or the crank's fraction of the
    /// redline for a blower.
    /// </summary>
    private float DynoChargePressure(float rpm, float load)
    {
        var e = Profile;
        float boost = e.Induction switch
        {
            Induction.Turbocharged => TurboTarget(1f, rpm, e) * e.BoostBar * 1e5f,
            Induction.Supercharged => Math.Clamp(rpm / e.RedlineRpm, 0f, 1f) * e.BoostBar * 1e5f,
            _ => 0f,
        };
        return Gas.Atmosphere * (0.3f + 0.7f * load) + boost * load;
    }

    /// <summary>
    /// One closed cycle at a speed, intake pressure, spark and mixture, from intake closing to exhaust opening:
    /// the gross indicated torque, N m, with the pumping loop and the friction at that manifold pressure, and
    /// the Livengood-Wu knock integral accumulated over the unburned end gas. The heat is the engine's own: the
    /// fitted scale when the fuel lever is off, the trapped fuel's heating value times its combustion efficiency
    /// when it is on. The end gas is compressed isentropically from the intake-closing state by the cycle's own
    /// pressure (the standard single-zone end-gas estimate), and the integral stops when 99 per cent has burned.
    /// </summary>
    private float DynoCycle(float rpm, float pIvc, float advanceBtdc, float phi, out double knock)
    {
        var e = Profile;
        const float Step = 1f;
        float ivc = e.IntakeCam.ClosesDegrees - _cycleDeg;
        float evo = e.ExhaustCam.OpensDegrees;
        float V0 = VolumeAt(ivc);
        const float T0 = 330f;
        float m = pIvc * V0 / (Gas.R * T0);
        float swept = _pistonArea * 2f * _crankRadius;
        float scale = _wall ? _heatScaleWall : _heatScale;
        float fuelKg = _heatFromFuel ? (float)CombustionGas.TrappedFuelKgAtPhi(m, e.Fuel, phi) : 0f;
        float heat = _heatFromFuel
            ? (float)(fuelKg * CombustionGas.LowerHeatingValue(e.Fuel) * CombustionGas.CombustionEfficiency(phi))
            : m * FuelEnergyPerKg * scale;
        float spark = -advanceBtdc;
        float burn = BurnDuration(rpm, 0f, Math.Clamp((pIvc / Gas.Atmosphere - 0.3f) / 0.7f, 0f, 1f));
        float V = V0, T = T0, p = pIvc;
        float E = _heatFromFuel ? (float)CombustionGas.InternalEnergy(T, e.Fuel, phi, 0f) * m : m * _cv * T;
        float work = 0f, xbPrev = 0f;
        double integral = 0.0, dtMs = Step * 1000.0 / (6.0 * Math.Max(1f, rpm));
        double gammaMinusOneOverGamma = (VirtualDyno.EndGasGamma - 1.0) / VirtualDyno.EndGasGamma;
        float stepSeconds = Step * (MathF.PI / 180f) / (rpm * 2f * MathF.PI / 60f);
        for (float a = ivc; a < evo; a += Step)
        {
            float Vn = VolumeAt(a + Step);
            float dV = Vn - V;
            float xb = Wiebe((a + Step) - spark, burn, e.Fuel, 0f);
            float dQ = heat * (xb - xbPrev);
            xbPrev = xb;
            E += dQ - p * dV;
            if (_wall)
                E -= WallHeatWatts(p, T, V, rpm, pIvc * MathF.Pow(V0 / V, _gammaCyl), pIvc, V0, T0) * stepSeconds;
            T = _heatFromFuel ? (float)CombustionGas.Temperature(E / MathF.Max(1e-9f, m), T, e.Fuel, phi, xb)
                              : E / MathF.Max(1e-9f, m * _cv);
            V = Vn;
            p = m * Gas.R * T / V;
            work += p * dV;
            if (e.Fuel != FuelType.Diesel && xb < 0.99f && p > 0f)
            {
                double endGasT = T0 * Math.Pow(p / Math.Max(1f, pIvc), gammaMinusOneOverGamma);
                integral += dtMs / VirtualDyno.InductionTimeMs(p / 101325.0, endGasT);
            }
        }
        knock = integral;
        float grossNm = work * _n / (_cycleDeg * MathF.PI / 180f);
        // The pumping loop: intake below atmosphere costs work, boost gives it back (WorkPump is negative at part load).
        float pumpNm = (pIvc - Gas.Atmosphere) * swept * _n / (_cycleDeg * MathF.PI / 180f);
        float frictionNm = _lab.FrictionFromParts
            ? (float)FrictionFromParts.TorqueNm(e, rpm, pIvc / 1e5f)
            : e.FrictionNm + e.FrictionNmPerKrpm * rpm * 1e-3f;
        return grossNm + pumpNm - frictionNm;
    }

    /// <summary>
    /// The manifold pressure at which the idle's closed cycle makes zero brake torque (the governor's target),
    /// solved by bisection at the dyno's idle spark. The pumping loop and the friction at that pressure are in
    /// the torque, so the air is the air the idle actually needs.
    /// </summary>
    private float SolveIdleMapBar(float idleSparkBtdc)
    {
        var e = Profile;
        float lo = 0.05f * Gas.Atmosphere, hi = MathF.Max(Gas.Atmosphere, 1.05f * Gas.Atmosphere);
        float idleLoad = 0f;
        float phi = (float)VirtualDyno.PhiForLoad(idleLoad);
        for (int i = 0; i < 40 && hi - lo > 10f; i++)
        {
            float mid = 0.5f * (lo + hi);
            float nm = DynoCycle(e.IdleRpm, mid, idleSparkBtdc, phi, out _);
            if (nm > 0f) hi = mid;
            else lo = mid;
        }
        return 0.5f * (lo + hi) / Gas.Atmosphere;
    }

    /// <summary>The idle bypass area as a fraction of the throttle bore, from the manifold pressure the idle
    /// needs: the same speed-density estimate the preset's IdleMapBar used, with the dyno's pressure.</summary>
    private float IdleAreaFraction(float idleMapBar)
    {
        var e = Profile;
        float idleFlow = idleMapBar * 1.17f * e.DisplacementLitres * 1e-3f * e.IdleRpm / (e.Strokes == 2 ? 60f : 120f) * 0.85f;
        float perArea = Gas.Atmosphere * 0.685f / MathF.Sqrt(Gas.R * 305f);
        float rt = e.Intake.ThrottleDiameterMm * 0.5e-3f;
        return Math.Clamp(idleFlow / perArea / (MathF.PI * rt * rt * 0.8f), 0.001f, 0.05f);
    }
}
