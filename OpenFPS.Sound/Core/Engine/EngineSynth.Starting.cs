namespace OpenFPS.Sound.Core.Engine;

// The starter as a circuit (LabLevers.Starter): the engine's own starter fitted to its bench tests, its
// battery and cables, the solenoid's travel before the contacts close, and the hand or computer that lets
// go. Off, the starter is the one generic motor placed to turn every engine at its declared cranking speed.
public sealed partial class EngineSynth
{
    /// <summary>Seconds from the solenoid's plunger starting to the main contacts closing: the pinion lands
    /// on the ring first (the clunk 20 ms after the click), then the motor gets the battery.</summary>
    private float _contactsIn;
    private StarterMotor? _motor;
    private StarterMotor Motor => _motor ??= new StarterMotor(Profile);
    private float _gearPhase;

    /// <summary>For instruments: the starter's current, amperes, and the volts at its terminal, with the lever on.</summary>
    internal float StarterAmps => _motor?.Amps ?? 0f;
    internal float StarterVolts => _motor?.Volts ?? 0f;
    /// <summary>For instruments: the engine speed at which this starter, on this battery, has no torque left, rpm.</summary>
    internal float StarterFreeRpm => FreeOmegaAtCrank * 60f / MathF.Tau;
    /// <summary>For instruments: the idle air over the bypass sized to pass the declared idle's flow.</summary>
    internal float IdleAirOverBypass => _idleAir / MathF.Max(1e-6f, _idleAreaFrac);

    /// <summary>The crank speed at which the starter has nothing left, rad/s: the motor's free speed through the ring gear.</summary>
    private float FreeOmegaAtCrank => _lab.Starter ? Motor.FreeOmega / Motor.Ratio : StarterFreeOmega;

    /// <summary>The motor's torque at the crank, N m, from the circuit at the armature's speed; nothing
    /// until the solenoid's contacts close.</summary>
    private float CircuitTorque()
    {
        bool powered = (_contactsIn -= _dt) <= 0f;
        return Motor.Torque(_armOmega * Motor.Ratio, powered) * Motor.Ratio;
    }

    /// <summary>Thrown out, the armature winds down against its own losses.</summary>
    private void CoastCircuit()
    {
        if (_armOmega <= 0f) return;
        float ja = Motor.InertiaAtPinion * Motor.Ratio * Motor.Ratio;
        _armOmega = MathF.Max(0f, _armOmega + Motor.Torque(_armOmega * Motor.Ratio, false) * Motor.Ratio / ja * _dt);
    }

    /// <summary>
    /// The reduction gears' mesh: a planetary set's ring (12-tooth sun, so 12 (i - 1) teeth on the ring)
    /// against the carrier, which is the pinion's shaft; an offset drive's 12-tooth armature gear. A direct
    /// drive has none. Tooth counts are typical, not measured.
    /// </summary>
    private float ReductionMesh(float armHz, float spin, float load)
    {
        var m = Motor;
        float hz = m.Drive switch
        {
            StarterDrive.Planetary => 12f * (m.Reduction - 1f) * armHz / m.Reduction,
            StarterDrive.OffsetReduction => 12f * armHz,
            _ => 0f,
        };
        if (hz <= 0f) return 0f;
        _gearPhase += hz * (1f + _meshDrift) * _dt; _gearPhase -= MathF.Floor(_gearPhase);
        return (MathF.Sin(MathF.Tau * _gearPhase) + 0.3f * MathF.Sin(MathF.Tau * 2f * _gearPhase)) * 0.8f * spin * load * StarterToneMix;
    }

    /// <summary>An auditory simple reaction, s: 140-160 ms in Kosinski's review of reaction time.</summary>
    private const float ReactionSeconds = 0.15f;
    /// <summary>The longest an engine computer cranks on one press, s: the top of Haltech's range, 0.5-10.</summary>
    private const float ComputerCrankSeconds = 10f;
    private float _startSeconds, _caughtSeconds = -1f, _heardRpm;
    private bool _started;

    /// <summary>Whether the starter law is on (LabLevers.Starter), for the driver to ask <see cref="HoldStarter"/>.</summary>
    public bool StarterLaw => _lab.Starter;

    /// <summary>
    /// Whether whoever is starting the engine still holds the starter in, with <paramref name="wanting"/> the
    /// wish to start it. A driver on a key lets go a reaction time after the engine runs past what the starter
    /// alone can turn it to; an engine computer cuts it at a speed between that and idle (Haltech, GEMS), or
    /// after its longest crank. Once started, it is not tried again until the engine stops. The speed either
    /// goes by is the pace over one compression, not one stroke's: a cranking engine slows into each compression
    /// and runs on out of it, and its peaks pass the starter's free speed before anything has fired.
    /// </summary>
    public bool HoldStarter(bool wanting, float dt)
    {
        if (!wanting) { _startSeconds = 0f; _caughtSeconds = -1f; _started = false; _heardRpm = 0f; return false; }
        if (_started)
        {
            if (Rpm > 30f) return false;
            _started = false; _startSeconds = 0f; _caughtSeconds = -1f; _heardRpm = 0f;
        }
        _startSeconds += dt;
        float free = StarterFreeRpm;
        float compression = Profile.CycleDegrees / Profile.Cylinders / (6f * MathF.Max(1f, free));
        _heardRpm += (Rpm - _heardRpm) * MathF.Min(1f, dt / compression);
        if (Profile.Starting.Control == StartControl.Button)
        {
            if (_heardRpm < 0.5f * (free + Profile.IdleRpm) && _startSeconds < ComputerCrankSeconds) return true;
            _started = _heardRpm > free;
            return false;
        }
        if (_caughtSeconds < 0f && _heardRpm > free) _caughtSeconds = 0f;
        if (_caughtSeconds >= 0f) _caughtSeconds += dt;
        if (_caughtSeconds < ReactionSeconds) return true;
        _started = true;
        return false;
    }
}
