using OpenFPS.Physics;

namespace OpenFPS.Sound.Core.Engine;

/// <summary>
/// A downdraught carburettor and the wetted manifold under it. Each circuit is an orifice driven by its own
/// pressure: the idle circuit by the manifold's vacuum at the idle port, the main jet by the booster venturi's
/// signal less the head the fuel lifts from the float bowl to the nozzle, the power valve's channel beside
/// the main jet when the vacuum falls below its spring, the accelerator pump by the pedal's travel. Fuel
/// through an orifice goes as the square root of its pressure, as the air through the venturi does, so above
/// the head the main jet holds its mixture and below it the main jet gives nothing. Part of all of it lands
/// on the manifold's walls, as much as the plate's open share, and reaches the cylinders as the film evaporates
/// (Aquino, SAE 810494; Hendricks and Sorenson, SAE 900616). With LabLevers.FuelBreakup, a circuit's fuel is spray
/// only where the air at its outlet breaks the liquid up by the gas Weber number; the rest goes to the film as liquid
/// (Hinze; Reitz; Lin and Reitz; docs/STARTERS_AND_FUEL.md).
/// Each circuit is sized as a carburettor is jetted: to the mixture it is set for at one point (the idle
/// at the manifold pressure the engine idles at, the main jet and the power valve at the rated flow). Sources:
/// docs/STARTERS_AND_FUEL.md.
/// </summary>
internal sealed class Carburettor
{
    /// <summary>Petrol's density, kg/m^3.</summary>
    private const float FuelDensity = 740f;
    /// <summary>The depression a four-barrel is rated at, Pa: 1.5 inHg (Holley).</summary>
    private const float RatingPa = 1.5f * 3386.4f;
    /// <summary>Volumetric efficiency in Holley's sizing rule for a street engine.</summary>
    private const float SizingEfficiency = 0.85f;
    /// <summary>How much a booster venturi multiplies the main venturi's signal: two to three (estimate).</summary>
    private const float BoosterGain = 2.5f;
    /// <summary>How far the fuel lifts from the bowl's level to the booster's nozzle, m (estimate).</summary>
    private const float LiftMetres = 0.015f;
    /// <summary>The share of the throttle's travel over which the plate's edge passes the idle port and
    /// transfer slot, after which the idle circuit is above the plate and feeds nothing (estimate).</summary>
    private const float TransferTravel = 0.25f;
    /// <summary>The fuel column's lag in the main well and emulsion tube, s (estimate).</summary>
    private const float MainLagSeconds = 0.04f;
    /// <summary>How long the pump's shot takes through its nozzle, s (estimate).</summary>
    private const float PumpSeconds = 0.2f;
    /// <summary>The power valve's diaphragm shuts again this much above its opening vacuum, inHg (estimate).</summary>
    private const float PowerValveHysteresisInHg = 0.5f;
    /// <summary>The wall film's evaporation time constant on a warm engine, s: the mean over Hendricks and Sorenson's
    /// identification series on a 1.1 L central-injection Ford (SAE 900616), independent of the throttle.</summary>
    private const float FilmSeconds = 0.269f;
    /// <summary>The mixture's lag through the plenum to the cylinders, s.</summary>
    private const float PlenumSeconds = 0.03f;
    /// <summary>Gasoline's surface tension in air at 15.6 C, N/m (Engineering ToolBox's liquids table, CRC).</summary>
    private const float FuelSurfaceTension = 0.022f;
    /// <summary>Holley's 4150 primary accelerator-pump discharge nozzle, inches: 0.031 on the 750 cfm HP, a stock
    /// "shooter" (Holley's tuning instructions and the 750 cfm 4150 sheet; its chart lists 0.025 to 0.052).</summary>
    private const float PumpNozzleInches = 0.031f;
    /// <summary>Holley's 4150 throttle bore, inches: 1.688 on the 650 and 750 cfm four-barrels, four bores (Holley's
    /// 0-4777 and Brawler 4150 sheets).</summary>
    private const float ThrottleBoreInches = 1.688f;
    /// <summary>The diameter of a carburettor's metering orifice, m: these are around 1 mm (Arias, Wisconsin 2005,
    /// section 2.3.2), the main jet's and the idle port's liquid scale.</summary>
    private const float MeteringOrificeMetres = 1e-3f;
    /// <summary>The gas Weber number where a liquid jet's second wind-induced breakup begins, 13 (Hinze's critical
    /// Weber number for a low-viscosity drop in a shock; Reitz's regime boundary as Lin and Reitz give it).</summary>
    private const float BreakupWeber = 13f;
    /// <summary>The gas Weber number of Reitz's atomization regime, 40.3: the jet breaks at the nozzle.</summary>
    private const float AtomizationWeber = 40.3f;
    /// <summary>The speed of sound in air, m/s: the plate's gap chokes, so no air speed passes this.</summary>
    private const float SoundSpeed = 340f;
    /// <summary>The share of a closed plate's bore that leaks (IntakeNetwork.SetThrottle).</summary>
    private const float ClosedPlateLeak = 0.0025f;

    private readonly float _afr, _head, _kMain, _kPower, _pumpKgPerStroke;
    private readonly bool _breakup;
    private readonly float _ratedKg, _venturiSpeed, _boreArea, _pumpHoleArea, _orificeArea;
    private float _kIdle, _pvOpenPa;
    private float _main, _pumpLeft, _film, _lastPedal, _fuelLp, _airLp;
    private bool _powerOpen;

    /// <summary>The mixture reaching the cylinders, as an equivalence ratio.</summary>
    public float Phi { get; private set; }
    /// <summary>For instruments: the fuel on the manifold's walls, g, and whether the power valve is open.</summary>
    public float FilmGrams => _film * 1e3f;
    public bool PowerValveOpen => _powerOpen;
    /// <summary>For instruments: the air through the venturi and each circuit's fuel, g/s, and the spray and wall liquid
    /// the breakup rule split from it.</summary>
    public string Circuits => $"air {_airLp * 1e3f:F2} main {_main * 1e3f:F3} idle {_idle * 1e3f:F3} power {_power * 1e3f:F3} g/s spray {_spray * 1e3f:F3} liquid {_liquid * 1e3f:F3} g/s";
    private float _idle, _power, _spray, _liquid;

    public Carburettor(EngineProfile e, float idleMapBar, float idleAirKgS, bool breakup = false)
    {
        var c = e.Carburettor;
        _afr = (float)CombustionGas.StoichiometricAfr(e.Fuel);
        _head = FuelDensity * Earth.StandardGravity * LiftMetres;
        float rho = Gas.Density(Gas.Atmosphere, 298f);
        float cfm = c.RatedCfm > 0f ? c.RatedCfm : e.DisplacementLitres * 61.0237f * e.RedlineRpm * SizingEfficiency / 3456f;
        float ratedKg = rho * cfm * 4.719e-4f;
        // At its rated flow the venturi's depression is the rating's; the booster multiplies it.
        float ratedSignal = BoosterGain * RatingPa;
        _kMain = ratedKg * c.MainPhi / _afr / MathF.Sqrt(ratedSignal - _head);
        _kPower = _kMain * MathF.Max(0f, c.PowerPhi / c.MainPhi - 1f);
        VenturiConstant = ratedKg / MathF.Sqrt(RatingPa);
        // The venturi's mean speed at the rated flow, from the rated area the constant above stands for: what the air
        // at each circuit's outlet does to its fuel is this speed scaled by the air actually flowing.
        _ratedKg = ratedKg;
        _venturiSpeed = MathF.Sqrt(2f * RatingPa / rho);
        float bore = ThrottleBoreInches * 0.0254f;
        _boreArea = MathF.PI * bore * bore;
        float pumpHole = PumpNozzleInches * 0.0254f;
        _pumpHoleArea = MathF.PI * 0.25f * pumpHole * pumpHole;
        _orificeArea = MathF.PI * 0.25f * MeteringOrificeMetres * MeteringOrificeMetres;
        _breakup = breakup;
        // The idle mixture screw set on the running idle, as a mechanic sets it: the air through the plate there and its vacuum.
        float idleAir = idleAirKgS;
        float idleVac = Gas.Atmosphere * (1f - idleMapBar);
        _kIdle = idleAir * c.IdlePhi / _afr / MathF.Sqrt(MathF.Max(1000f, idleVac));
        _pumpKgPerStroke = c.PumpShotCc * 1e-6f * FuelDensity;
        _pvOpenPa = c.PowerValveInHg > 0f ? c.PowerValveInHg * 3386.4f : 0.5f * idleVac;
    }

    /// <summary>The idle mixture screw: the idle circuit's flow over the root of the vacuum at its port, kg/s/Pa^0.5. It
    /// leaves the factory at the mixture the carburettor names at the declared idle; a mechanic turns it from there.</summary>
    public float IdleJet { get => _kIdle; set => _kIdle = MathF.Max(0f, value); }

    /// <summary>Places the power valve's opening at half the idle's vacuum as measured on the running engine (Holley's rule),
    /// unless the carburettor names its own spring.</summary>
    public void SetPowerValve(EngineProfile e, float idleVacuumPa)
    {
        if (e.Carburettor.PowerValveInHg <= 0f) _pvOpenPa = 0.5f * MathF.Max(1000f, idleVacuumPa);
    }

    /// <summary>Mass flow over the root of the venturi's depression, kg/s/Pa^0.5.</summary>
    private readonly float VenturiConstant;

    /// <summary>
    /// Meters for <paramref name="dt"/> seconds with <paramref name="airKgS"/> through the venturi, the manifold
    /// at <paramref name="manifoldPa"/> under <paramref name="airboxPa"/>, the pedal at <paramref name="pedal"/> and the
    /// plate open by <paramref name="plateOpen"/> of its bore, past what leaks round it shut.
    /// </summary>
    public void Update(float dt, float airKgS, float manifoldPa, float airboxPa, float pedal, float plateOpen)
    {
        float air = MathF.Max(0f, airKgS);
        float vac = MathF.Max(0f, airboxPa - manifoldPa);

        float venturi = air / VenturiConstant; venturi *= venturi;
        float lift = MathF.Sqrt(MathF.Max(0f, BoosterGain * venturi - _head));
        _main += (_kMain * lift - _main) * MathF.Min(1f, dt / MainLagSeconds);
        if (_powerOpen ? vac > _pvOpenPa + PowerValveHysteresisInHg * 3386.4f : vac < _pvOpenPa) _powerOpen = !_powerOpen;
        float power = _power = _powerOpen ? _kPower * lift : 0f;
        float idle = _idle = _kIdle * MathF.Sqrt(vac) * MathF.Max(0f, 1f - pedal / TransferTravel);

        // The pump: a shot in proportion to the travel when the pedal goes down, out through its nozzle.
        if (pedal > _lastPedal) _pumpLeft += _pumpKgPerStroke * (pedal - _lastPedal);
        _lastPedal = pedal;
        float pump = _pumpLeft * MathF.Min(1f, dt / PumpSeconds);
        _pumpLeft -= pump;
        float metered = _main + power + idle + pump / dt;

        // The wall film (Aquino; Hendricks and Sorenson): the share landing on the walls is the plate's open share,
        // as fuel let in above the plate strikes the manifold through the throat it opens, and the film
        // evaporates with one time constant on a warm engine.
        float x = plateOpen;
        float evaporating = _film / FilmSeconds;
        float toCylinders;
        if (_breakup)
        {
            // Where each circuit's liquid meets air it breaks up only above the critical gas Weber number, and is
            // atomized above Reitz's boundary: the pump's jet in the venturi above the plate, the main nozzle in the
            // booster, the idle port in the plate's gap. The rest lands on the walls as liquid and waits for the film.
            float rhoAir = Gas.Density(airboxPa, 298f);
            float venturiAir = _venturiSpeed * air / _ratedKg;
            float boosterAir = venturiAir * MathF.Sqrt(BoosterGain);
            float pumpFuel = pump / MathF.Max(1e-9f, dt) * 0.5f / (FuelDensity * _pumpHoleArea);   // two discharge holes
            float mainFuel = _main / (FuelDensity * _orificeArea);
            float idleFuel = _idle / (FuelDensity * _orificeArea);
            float gap = rhoAir * _boreArea * (plateOpen + ClosedPlateLeak);
            float plateAir = MathF.Min(SoundSpeed, air / MathF.Max(1e-9f, gap));
            float pumpSpray = SprayShare(Weber(rhoAir, MathF.Abs(venturiAir - pumpFuel), PumpNozzleInches * 0.0254f));
            float mainSpray = SprayShare(Weber(rhoAir, MathF.Abs(boosterAir - mainFuel), MeteringOrificeMetres));
            float idleSpray = SprayShare(Weber(rhoAir, MathF.Abs(plateAir - idleFuel), MeteringOrificeMetres));
            float liquid = pump / MathF.Max(1e-9f, dt) * (1f - pumpSpray)
                         + (_main + _power) * (1f - mainSpray) + idle * (1f - idleSpray);
            float spray = metered - liquid;
            _spray = spray; _liquid = liquid;
            _film = MathF.Max(0f, _film + (liquid + x * spray - evaporating) * dt);
            toCylinders = (1f - x) * spray + evaporating;
        }
        else
        {
            _spray = metered; _liquid = 0f;
            _film = MathF.Max(0f, _film + (x * metered - evaporating) * dt);
            toCylinders = (1f - x) * metered + evaporating;
        }

        float a = MathF.Min(1f, dt / PlenumSeconds);
        _fuelLp += (toCylinders - _fuelLp) * a;
        _airLp += (air - _airLp) * a;
        Phi = _airLp > 1e-6f ? _fuelLp / _airLp * _afr : 0f;
    }

    /// <summary>The share of a circuit's liquid that leaves as spray at this gas Weber number: none below the measured breakup
    /// onset, all above the atomization regime. The linear blend between the two boundaries (estimate): the sources give
    /// the regimes, not the share.</summary>
    private static float SprayShare(float we)
        => Math.Clamp((we - BreakupWeber) / (AtomizationWeber - BreakupWeber), 0f, 1f);

    /// <summary>The gas Weber number of a liquid of <paramref name="diameter"/> against air of <paramref name="rho"/> in
    /// a relative stream of <paramref name="relative"/> m/s.</summary>
    private static float Weber(float rho, float relative, float diameter)
        => rho * relative * relative * diameter / FuelSurfaceTension;

    /// <summary>Metghalchi and Keck's laminar flame speed of isooctane against its equivalence ratio, as a share of its speed at
    /// phi 1.22 where the flame law's constant was taken: 0.263 - 0.847 (phi - 1.13)^2 m/s. It is zero at 0.57 and 1.69: the
    /// lean and rich limits past which the charge does not light.</summary>
    public static float FlameSpeedShare(float phi) => MathF.Max(0f, 0.263f - 0.847f * (phi - 1.13f) * (phi - 1.13f)) / 0.2561f;

    /// <summary>The heat a charge at this mixture releases against a stoichiometric one: lean, the fuel there is; rich, the
    /// oxygen limits it (Heywood's combustion efficiency against the equivalence ratio).</summary>
    public static float HeatShare(float phi)
        => (float)(phi * CombustionGas.CombustionEfficiency(phi) / CombustionGas.CombustionEfficiency(1.0));
}
