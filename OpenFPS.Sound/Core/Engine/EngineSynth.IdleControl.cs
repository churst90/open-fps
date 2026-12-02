using System.Runtime.CompilerServices;

namespace OpenFPS.Sound.Core.Engine;

/// <summary>
/// The idle controller a production engine computer carries (docs/ENGINE_TUNE.md stage 5c). The structure is the one
/// the sources give: a feedforward on the bypass that supplies the air a known load needs before the speed falls; a
/// slow feedback loop on the bypass, with its gains from the engine's own inertia and manifold filling; and a fast
/// loop on the spark, which holds a reserve below MBT so it can push both ways (Grizzle, "Engine Control", CRC
/// Handbook 1996, idle speed control; Yildiz et al., MIT 2009; Butts, Sivashankar and Sun, IEEE TCST 1999; Bosch,
/// ME-Motronic technical instruction 1999, closed-loop idle-speed control; rusEFI idle_thread.cpp; Speeduino's idle
/// and idle-advance pages). Behind <see cref="LabLevers.IdleControl"/>; off, UpdateSlow's governor is the one it was.
/// </summary>
public sealed partial class EngineSynth
{
    /// <summary>The bypass fraction the controller has learned for the engine's own friction and pumping, before the
    /// load table's share. With the lever off it is read by nothing.</summary>
    private float _idleAirBase;
    /// <summary>The base spark at idle, degrees BTDC: MBT less the reserve.</summary>
    private float _idleReserveBtdc = SparkReserveDegrees;
    private bool _idlePlantReady, _idlePrimed;
    private float _idleErrLp, _idleAirSafe, _idleSafeTime;
    // The engine's own plant: its inertia, its torque per kilogram of trapped charge, its torque per degree of spark,
    // the idle MBT and the manifold's filling time from its volume and displacement.
    private float _idlePlantTorquePerKg, _idlePlantSparkNmPerDeg, _idlePlantMbtBtdc, _idlePlantTauFill;

    /// <summary>The idle controller's plant, as it derived it from this engine: kg m^2, Nm per kg of charge, Nm per
    /// degree of spark, MBT and reserve in degrees BTDC, and the nominal fill time. Null until the lever has run.</summary>
    public readonly record struct IdleControlPlant(float InertiaKgM2, float TorquePerKg, float SparkNmPerDeg,
        float MbtBtdc, float ReserveBtdc, float TauFillSeconds);
    public IdleControlPlant? IdleControlPlantInfo => _idlePlantReady
        ? new(Profile.InertiaKgM2, _idlePlantTorquePerKg, _idlePlantSparkNmPerDeg, _idlePlantMbtBtdc,
              _idleReserveBtdc, _idlePlantTauFill) : null;

    /// <summary>The spark trim the idle controller is adding, degrees; the lab reads it.</summary>
    public float IdleSparkTrimDegrees => _idleSparkTrim;

    /// <summary>The 12 Hz crank speed the idle governor holds, rpm; the lab reads it beside the instantaneous speed.</summary>
    public float IdleRpmSlow => _rpmSlow;

    private const float IdleReserveDegrees = 10f;
    private const float IdleAirDeadbandRpm = 2f, IdleSparkDeadbandRpm = 2f;

    /// <summary>Builds the plant once, when the lever is set (where the engine is made, off the placement thread).
    /// The closed cycle is the engine's own: its loose geometry, burn law and charge at the idle manifold pressure.</summary>
    private void BuildIdlePlant()
    {
        if (_idlePlantReady || Profile.Fuel == FuelType.Diesel) return;
        var e = Profile;
        // Torque per kilogram of charge: the closed-cycle calibration puts the published peak torque on its own charge,
        // and stage 1 measured the indicated work per gram nearly flat across load, so the same ratio serves the idle.
        _idlePlantTorquePerKg = e.PeakTorqueNm / MathF.Max(1e-9f, _n * ClosedCycleChargeKg);
        // The manifold's filling time at the declared idle: the plenum's mass over the engine's own flow there.
        float idleFlow = e.IdleMapBar * 1.17f * e.DisplacementLitres * 1e-3f * e.IdleRpm / (e.Strokes == 2 ? 60f : 120f) * 0.85f;
        float plenumMass = e.IdleMapBar * 1e5f * MathF.Max(0.01e-3f, e.Intake.PlenumLitres * 1e-3f) / (Gas.R * 305f);
        _idlePlantTauFill = Math.Clamp(plenumMass / MathF.Max(1e-5f, idleFlow), 0.02f, 1f);
        // MBT at the idle charge, by the engine's own closed cycle; the reserve is ten degrees below it (s4wiki, Idle
        // torque reserve; Grizzle's CRC chapter says "appreciable torque reserve"; rusEFI runs its timing PID +/-10).
        float dilution = Math.Clamp(LastDilution, 0.1f, 0.45f);
        float best = float.MinValue, bestDeg = IdleReserveDegrees;
        for (float deg = 0f; deg <= 50f; deg += 5f)
        {
            float t = IdleCycleTorque(deg, e.IdleMapBar, dilution);
            if (t > best) { best = t; bestDeg = deg; }
        }
        float lo = MathF.Max(0f, bestDeg - 5f), hi = MathF.Min(50f, bestDeg + 5f);
        for (float deg = lo; deg <= hi; deg += 1f)
        {
            float t = IdleCycleTorque(deg, e.IdleMapBar, dilution);
            if (t > best) { best = t; bestDeg = deg; }
        }
        _idlePlantMbtBtdc = bestDeg;
        _idleReserveBtdc = MathF.Max(0f, bestDeg - IdleReserveDegrees);
        float slope = (IdleCycleTorque(_idleReserveBtdc + 2f, e.IdleMapBar, dilution) - IdleCycleTorque(_idleReserveBtdc, e.IdleMapBar, dilution)) / 2f;
        // The retarded side of the torque curve is shallow; the CRC's MIT fit puts about one per cent per degree at a
        // ten-degree retard, and that is the floor if the model's own curve is flatter than its round-off.
        _idlePlantSparkNmPerDeg = MathF.Max(slope, 0.005f * MathF.Max(1f, best));
        _idlePlantReady = true;
    }

    /// <summary>The engine's own closed cycle at the idle charge for a spark, degrees BTDC, gross of friction, Nm.</summary>
    private float IdleCycleTorque(float sparkBtdc, float chargeBar, float dilution)
    {
        var e = Profile;
        float ivc = e.IntakeCam.ClosesDegrees - _cycleDeg;
        float evo = e.ExhaustCam.OpensDegrees;
        float V = VolumeAt(ivc);
        float T = 330f;
        float m = Gas.Density(chargeBar * 1e5f, T) * V;
        float E = m * _cv * T;
        float p = m * Gas.R * T / V;
        float heatScale = _heatFromFuel ? 1f : _wall ? _heatScaleWall : _heatScale;
        float Q = m * FuelEnergyPerKg * heatScale;
        float spark = -sparkBtdc;
        float burn = BurnDuration(e.IdleRpm, dilution, 0f);
        float work = 0f, xbPrev = 0f;
        const float step = 0.5f;
        for (float a = ivc; a < evo; a += step)
        {
            float Vn = VolumeAt(a + step);
            float dV = Vn - V;
            float xb = Wiebe((a + step) - spark, burn, e.Fuel, 0.35f);
            E += Q * (xb - xbPrev) - p * dV;
            xbPrev = xb;
            T = E / (m * _cv);
            V = Vn;
            p = m * Gas.R * T / V;
            work += p * dV;
        }
        return work * _n / (_cycleDeg * MathF.PI / 180f);
    }

    /// <summary>
    /// One slow tick of the idle controller. The feedforward asks for the air the loads need; the bypass loop trims it
    /// slowly enough not to fight the manifold's fill; the spark loop holds the speed within the reserve, frame by frame.
    /// Gains are the plant's: inertia, fill time, torque per kilogram and per degree, and the friction slope. No gain is
    /// a preset's, so the same law serves every engine; the carburettor and the diesel keep their own controllers.
    /// </summary>
    private void UpdateIdleControl(EngineProfile e, float rpm, float dt, float unit, float idleCap)
    {
        if (!_idlePlantReady) BuildIdlePlant();
        if (!_idlePrimed)
        {
            _idleAirBase = Math.Clamp(_idleAir > 0f ? _idleAir : 0.9f * unit, 0f, idleCap);
            _idlePrimed = true;
        }

        float target = GovernedRpm > 0f ? GovernedRpm : e.IdleRpm;
        float err = target - _rpmSlow;
        float errNorm = err / MathF.Max(1f, target);
        float errAir = MathF.Sign(errNorm) * MathF.Max(0f, MathF.Abs(err) - IdleAirDeadbandRpm) / MathF.Max(1f, target);
        // The spark sees the fast part of the error only: the slow part is the air trim's, so the spark cannot hold a
        // steady offset and mask a bypass that is wrong (a production split: the spark loop is the fast inner loop, the
        // air the slow outer one; Grizzle, CRC 1996). Its two-second average is the split point, far above the air loop
        // and far below the firing frequency, so a cam's lope is not chased.
        _idleErrLp += (err - _idleErrLp) * MathF.Min(1f, dt / 2f);
        float errFast = err - _idleErrLp;
        float errSpark = MathF.Sign(errFast) * MathF.Max(0f, MathF.Abs(errFast) - IdleSparkDeadbandRpm) / MathF.Max(1f, target);

        // The feedforward: the air a load takes, as a share of the air the engine's own friction already needs. The
        // load table is every torque the engine knows is on the crank: the alternator, the driveline, the fan clutch,
        // the air conditioner and the lab's steps. The sources schedule exactly this extra air for the air conditioner
        // (Bosch ME-Motronic; Toyota's load/speed change estimate control; Speeduino's open-loop base plus PID).
        float fric = MathF.Max(1f, Friction(rpm));
        float extra = MathF.Max(0f, AccessoryTorque(rpm) + LoadTorque + FanLoadTorque + AirConditionerLoadTorque + ExternalLoadTorque);
        float loadRatio = Math.Clamp((fric + extra) / fric, 0.2f, 4f);

        // The air loop's gains from the plant: the natural frequency of the manifold and crank, with the friction slope
        // and the torque per unit pressure, and a crossover at a tenth of it so the fill's lag cannot be pumped.
        float omega = MathF.Max(5f, rpm * MathF.PI / 30f);
        float flow = MathF.Max(1e-4f, _massFlowLp);
        float tau = _map * MathF.Max(0.01e-3f, e.Intake.PlenumLitres * 1e-3f) / (Gas.R * 305f * flow);
        tau = Math.Clamp(tau, 0.02f, 1f);
        float tInd = MathF.Max(1f, fric + extra);
        float a = tInd / (MathF.Max(0.01f, e.InertiaKgM2) * omega);
        float dfdOmega = (Friction(rpm + 50f) - Friction(rpm - 50f)) / (100f * MathF.PI / 30f);
        float b = MathF.Max(0.01f, dfdOmega) / MathF.Max(0.01f, e.InertiaKgM2);
        float omegaN = MathF.Sqrt((a + b) / tau);
        // The air trim is an integral only: the feedforward and the spark are the fast pair, and a proportional air
        // term on a speed that still carries the cycle's variation only pumps the manifold (the model's cycle-to-cycle
        // spread is a few per cent, and a P loop at the plant's frequency turned it into a 1.5 s hunt). The integral's
        // crossover is a fraction of the plant's natural frequency, so the fill's lag and the intake-to-power delay
        // leave phase margin; the spark loop, an octave or more above it, holds the speed in the meantime (Grizzle,
        // CRC 1996: air and spark loops tuned together, the spark the fast inner one).
        float omegaC = Math.Clamp(0.1f * omegaN, 0.2f, 0.5f);
        float kpAir = 0.15f;
        float kiAir = 1f / Math.Max(0.2f, a / (a + b)) * omegaC / 2f;

        if (!_fuelCut)
        {
            // The air a steady idle needed is remembered as a floor: a miss or a dip cannot wind the bypass below it,
            // and the spark then has air to work with. It is the engine's own learned minimum, not a preset's, and it
            // is what lets a rough engine recover instead of starving (the minimum idle air a production ECU keeps;
            // Bosch, ME-Motronic 1999, closed-loop idle-speed control).
            bool near = MathF.Abs(err) < 30f;
            _idleSafeTime = near ? _idleSafeTime + dt : 0f;
            if (_idleSafeTime > 0.5f) _idleAirSafe = _idleAirBase;
            if (err > 0.05f * target && _idleAirSafe > 0f) _idleAirBase = MathF.Max(_idleAirBase, _idleAirSafe);
            // A deep underspeed (a miss, a load, a stall's first turn) gets the air the start used, the engine's own
            // declared idle air: better a flare the loop then trims than the stall the old governor avoided with it.
            if (_rpmSlow < 0.5f * target) _idleAirBase = MathF.Max(_idleAirBase, 0.9f * unit);
            // Additive in air, so a base wound to zero can recover; a return from a flare closes the bypass fast, as
            // an ECU's dashpot does (rusEFI's idle return ramp and TPS dashpot); near the target the loop is slow
            // enough not to pump the manifold.
            float boost = errAir < -0.15f ? 6f : 1f;
            _idleAirBase += kiAir * unit * errAir * dt * boost;
            _idleAirBase = Math.Clamp(_idleAirBase, 0f, idleCap);
            // In a start flare the air is not allowed to close past a third of the idle's bypass until the speed is
            // back below 1.5 times idle: the fuel and the retard catch the flare, and the floor stops the crash that
            // follows a flare closed to nothing (the pickup's big cam did exactly that).
            if (_rpmSlow > 1.5f * target) _idleAirBase = MathF.Max(_idleAirBase, 0.3f * unit);
        }
        // A dashpot on a fast fall: the air opens before the speed has fallen far, as a carburettor's dashpot and a
        // production ECU's throttle kicker do. The rate is the fast minus the slow crank speed (the same pair the
        // old governor used), and the gain is the air a fall of one target-speed per second needs, times three for
        // the manifold's fill. It acts only on a real fall, not on the cycle's ripple.
        float falling = (_rpmFast - _rpmSlow) / MathF.Max(1f, target);
        float dashpot = falling < -0.05f ? MathF.Min(2f, -3f * falling) : 0f;
        _idleAir = Math.Clamp(_idleAirBase * (loadRatio + kpAir * errAir + dashpot), 0f, idleCap);

        // The spark loop: torque within a cycle, so it holds the speed while the plenum fills. Its gain is the crank's
        // inertia and its bandwidth the speed filter's; the torque per degree is the engine's own closed cycle. It is
        // held below MBT by the reserve, and the trim is what uses it (Grizzle; rusEFI's timing PID: p 0.1 deg/rpm,
        // clamped +/-10). In a start flare the ECU pulls timing to about TDC, as the old governor did.
        float sparkSlope = MathF.Max(0.01f, _idlePlantSparkNmPerDeg);
        float kSpark = MathF.Max(0.01f, e.InertiaKgM2) * omega * 3.5f / sparkSlope;
        float want = Math.Clamp(kSpark * errSpark, _rpmSlow > 1.5f * e.IdleRpm ? -30f : -12f, 10f);
        _idleSparkTrim += (want - _idleSparkTrim) * MathF.Min(1f, dt / 0.02f);
    }
}
