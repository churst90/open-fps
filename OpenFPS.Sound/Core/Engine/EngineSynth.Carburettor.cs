namespace OpenFPS.Sound.Core.Engine;

// A carburetted engine (LabLevers.Carburettor): the mixture from the carburettor's circuits through a wetted
// manifold, a distributor's spark from the first revolution, no idle spark trim and no overrun cut; the idle air
// is the fixed screw with LabLevers.IdleScrew on. Off, or with no carburettor fitted, the engine is the injected
// one it has always been.
public sealed partial class EngineSynth
{
    private Carburettor? _carb;
    private float _carbIdleMapBar;

    /// <summary>The carburettor, jetted at the idle the screw is set to: the declared idle's manifold pressure, or the
    /// dyno's idle solve with its lever on, so the idle jet and the screw agree on one point.</summary>
    private Carburettor Carb
    {
        get
        {
            float idleMap = _dyno?.IdleMapBar ?? Profile.IdleMapBar;
            if (_carb == null || idleMap != _carbIdleMapBar)
            {
                // The air through the plate at idle: the screw's bypass and the closed plate's leak, choked.
                float sized = idleMap * 1.17f * Profile.DisplacementLitres * 1e-3f * Profile.IdleRpm / (Profile.Strokes == 2 ? 60f : 120f) * 0.85f;
                _carb = new Carburettor(Profile, idleMap, sized * (IdleScrew + ClosedPlateLeak) / MathF.Max(1e-4f, _idleAreaFrac));
                _carbIdleMapBar = idleMap;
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

    /// <summary>The idle screw: the plate held open by the bypass that passes the idle's air (the declared idle's, or the
    /// dyno's idle solve with its lever on), the same area an engine computer's idle valve centres on, then left alone.
    /// Where the idle settles is the engine's own balance.</summary>
    private float IdleScrew => _idleAreaFrac;

    /// <summary>Whether the idle air is the fixed screw (LabLevers.IdleScrew). Off, the idle controller still holds the declared
    /// idle on the carburettor's mixture: with the screw alone the engine's own idle balance decides the speed, and until the
    /// idle work lands that balance is 3-4 times the declared idle with the levers off and a stall with them on.</summary>
    private bool ScrewIdle => _lab.IdleScrew;

    /// <summary>The share of the bore a closed plate passes (IntakeNetwork.SetThrottle).</summary>
    private const float ClosedPlateLeak = 0.0025f;

    /// <summary>The burn's length at this mixture: the flame law's S^(-2/3) with Metghalchi and Keck's speed against the
    /// equivalence ratio, so a lean charge burns late and a rich one a little quicker than stoichiometric.</summary>
    private static float MixtureBurn(float burnDeg, float phi)
        => Math.Clamp(burnDeg * MathF.Pow(MathF.Max(0.05f, Carburettor.FlameSpeedShare(phi) / Carburettor.FlameSpeedShare(1f)), -2f / 3f), 20f, 400f);
}
