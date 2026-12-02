using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace OpenFPS.Sound.Core.Engine;

// A carburetted engine (LabLevers.Carburettor): the mixture from the carburettor's circuits through a wetted
// manifold, a distributor's spark from the first revolution, no idle spark trim and no overrun cut; the idle air
// is the fixed screw with LabLevers.IdleScrew on. Off, or with no carburettor fitted, the engine is the injected
// one it has always been.
public sealed partial class EngineSynth
{
    private Carburettor? _carb;
    private float _carbIdleMapBar;
    private bool _carbBreakup;

    /// <summary>The carburettor, jetted at the idle the screw is set to: the declared idle's manifold pressure, or the
    /// dyno's idle solve with its lever on, so the idle jet and the screw agree on one point.</summary>
    private Carburettor Carb
    {
        get
        {
            float idleMap = _dyno?.IdleMapBar ?? Profile.IdleMapBar;
            if (_carb == null || idleMap != _carbIdleMapBar || _carbBreakup != _lab.FuelBreakup)
            {
                // The air through the plate at idle: the screw's bypass and the closed plate's leak, choked.
                float sized = idleMap * 1.17f * Profile.DisplacementLitres * 1e-3f * Profile.IdleRpm / (Profile.Strokes == 2 ? 60f : 120f) * 0.85f;
                _carb = new Carburettor(Profile, idleMap, sized * (_idleAreaFrac + ClosedPlateLeak) / MathF.Max(1e-4f, _idleAreaFrac), _lab.FuelBreakup);
                _carbIdleMapBar = idleMap;
                _carbBreakup = _lab.FuelBreakup;
            }
            return _carb;
        }
    }

    /// <summary>Whether this engine's fuel comes from its carburettor.</summary>
    private bool CarbOn => _lab.Carburettor && Profile.Carburettor.Fitted && Profile.Fuel != FuelType.Diesel;

    /// <summary>For instruments: the carburettor's mixture, its manifold film, g, and its power valve, with the lever on.</summary>
    internal float CarbPhi => _carb?.Phi ?? 0f;
    internal float CarbFilmGrams => _carb?.FilmGrams ?? 0f;
    internal bool CarbPowerValve => _carb?.PowerValveOpen ?? false;
    internal string CarbCircuits => _carb?.Circuits ?? "";

    /// <summary>Revolutions before the first spark: a distributor sparks from the first compression it turns
    /// to, with no crank and cam to find; an engine computer finds them first.</summary>
    private float FiringRevolutions => CarbOn ? 1f : Profile.FiringAfterRevolutions;

    /// <summary>Where a driver holds the pedal while cranking a warm carburetted engine: GM's owner's manuals say a third
    /// (Buick, 1962-63) to halfway down (Chevrolet, 1969-70), and not to pump it. The plate's opening gives the cranking
    /// engine its air and the pump its one shot; an injected engine is started with the pedal up.</summary>
    public float StartingPedal => CarbOn ? 0.4f : 0f;

    /// <summary>Whether the idle air is the fixed screw (LabLevers.IdleScrew). Off, the idle controller holds the declared idle
    /// on the carburettor's mixture. On, the screws are set once on the running engine (<see cref="ScrewAir"/>) and then
    /// left alone, so where the idle settles is the engine's own balance.</summary>
    private bool ScrewIdle => _lab.IdleScrew;

    // The set as a mechanic makes it on a warm engine (Holley's idle procedure): the engine warmed at its idle, the speed
    // screw holding the idle speed, the mixture screws go leaner a turn at a time while the idle keeps gaining and back a
    // turn when it stops ("lean best idle"), then the speed screw is brought back to the idle and nothing is touched again. At one speed a gain is less air
    // for that speed, so the governor stands in for the hand on the speed screw and its air is the gauge. Where the best
    // lies is the engine's own: set to a fixed 1.05, the big cam's diluted charge stalled.
    private bool _screwSet, _warm, _speedLast;
    private int _screwTurns, _screwWay = -1;
    private float _screwAir, _bestJet, _bestAir = float.MaxValue;
    private float _setSeconds, _setAir, _setVac, _setRpm;
    private int _setCount;

    /// <summary>After a turn, how long before the idle is read, s: the governor's and the plenum's settling.</summary>
    private const float SettleSeconds = 1f;
    /// <summary>How long the idle is read, s: a few of a big cam's lopes.</summary>
    private const float SetSeconds = 3f;
    /// <summary>How close to the idle speed the mean must be for a reading to count, a share of the idle.</summary>
    private const float SetBand = 0.03f;
    /// <summary>One turn of the mixture screw, as a share of the idle circuit's flow (estimate).</summary>
    private const float ScrewTurn = 0.05f;
    /// <summary>Less air than this, as a share, is no gain: a lope's noise over one reading.</summary>
    private const float SetGain = 0.01f;
    /// <summary>The most turns before the set stops where it is best.</summary>
    private const int MaxTurns = 20;

    /// <summary>The idle air with the screw: the controller's <paramref name="governed"/> air while the screws are being set
    /// on the running idle, then the speed screw's air at the best mixture, fixed.</summary>
    private float ScrewAir(float governed, bool idling, float idleRpm, float dt, float airbox)
    {
        if (_screwSet || TakeScrewSet()) return _screwAir;
        if (!idling) { ClearReading(); return governed; }
        _setSeconds += dt;
        if (_setSeconds < SettleSeconds) return governed;
        _setCount++; _setAir += governed; _setVac += MathF.Max(0f, airbox - _map); _setRpm += Rpm;
        if (_setSeconds < SettleSeconds + SetSeconds) return governed;
        float n = _setCount, air = _setAir / n, vac = _setVac / n;
        bool held = MathF.Abs(_setRpm / n - idleRpm) <= SetBand * idleRpm;
        ClearReading();
        // The first hold at the idle is the warm-up: what the start left in the manifold is still settling, and read as the
        // best it beat every turn after it.
        if (!_warm) { _warm = held; return governed; }
        // The speed screw last, read on the best mixture: the best hold's own air left a big cam to run down and stall.
        if (_speedLast)
        {
            if (!held) return governed;
            Carb.SetPowerValve(Profile, vac);
            _screwAir = air;
            _screwSet = true;
            ScrewSets.GetOrCreateValue(Profile).TryAdd(LeverPrint, new ScrewSet(_bestJet, air, vac, _screwTurns));
            return _screwAir;
        }
        bool done = false;
        if (held && air < _bestAir * (1f - SetGain))
        {
            _bestAir = air; _bestJet = Carb.IdleJet;
        }
        else if (_bestJet <= 0f) return governed;    // not at the idle speed yet
        else if (_screwWay < 0 && _screwTurns == 1) _screwWay = 1;   // the first turn leaner lost: the best is richer
        else done = true;
        if (done || _screwTurns >= MaxTurns)
        {
            Carb.IdleJet = _bestJet;
            _speedLast = true;
            return governed;
        }
        _screwTurns++;
        Carb.IdleJet = _bestJet * (1f + _screwWay * ScrewTurn);
        return governed;
    }

    // What the set found, kept per part set and lever setting as the dyno's maps are: the car is set once at the garage, and
    // every engine built after it with the same parts and levers starts on those screws.
    private readonly record struct ScrewSet(float Jet, float Air, float Vacuum, int Turns);
    private static readonly ConditionalWeakTable<EngineProfile, ConcurrentDictionary<string, ScrewSet>> ScrewSets = new();
    private string? _leverPrint;

    /// <summary>Every lever's value, so engines on different levers never share a set; read once per engine.</summary>
    private string LeverPrint => _leverPrint ??= string.Join(",", typeof(LabLevers).GetProperties()
        .Where(p => p.PropertyType == typeof(bool) || p.PropertyType == typeof(float) || p.PropertyType == typeof(int))
        .Select(p => Convert.ToString(p.GetValue(_lab), System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>Takes a set already made on this part set, if there is one.</summary>
    private bool TakeScrewSet()
    {
        if (!ScrewSets.GetOrCreateValue(Profile).TryGetValue(LeverPrint, out var set)) return false;
        Carb.IdleJet = set.Jet;
        Carb.SetPowerValve(Profile, set.Vacuum);
        _screwAir = set.Air;
        _screwTurns = set.Turns;
        return _screwSet = true;
    }

    private void ClearReading() { _setSeconds = 0f; _setCount = 0; _setAir = _setVac = _setRpm = 0f; }

    /// <summary>For instruments: whether the screws are set, and the turns it took.</summary>
    internal string CarbScrewState => !CarbOn || !ScrewIdle ? "" : _screwSet ? $"set after {_screwTurns} turns" : _speedLast ? "setting the speed" : !_warm ? "warming" : $"setting, turn {_screwTurns}";

    /// <summary>The share of the bore a closed plate passes (IntakeNetwork.SetThrottle).</summary>
    private const float ClosedPlateLeak = 0.0025f;

    /// <summary>The burn's length at this mixture: the flame law's S^(-2/3) with Metghalchi and Keck's speed against the
    /// equivalence ratio, so a lean charge burns late and a rich one a little quicker than stoichiometric.</summary>
    private static float MixtureBurn(float burnDeg, float phi)
        => Math.Clamp(burnDeg * MathF.Pow(MathF.Max(0.05f, Carburettor.FlameSpeedShare(phi) / Carburettor.FlameSpeedShare(1f)), -2f / 3f), 20f, 400f);
}
