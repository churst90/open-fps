using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Environment;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Pneumatics;

namespace OpenFPS.Audio.Fmod;

/// <summary>
/// A trailer's own voice (docs/TRAILER.md section 4): eight tyres in four dual positions, rolling and wet
/// spray by the tyre and water laws, road strikes by the trailer's own wheels, and the empty box body
/// driven by its road and strikes. No engine, exhaust, intake, fan, horn or cabin is made here; the
/// tractor keeps its engine voice.
/// </summary>
public sealed class TrailerVoiceState : PhysicalVoiceState
{
    public readonly TrailerProfile Profile;

    /// <summary>The clock its road strikes are timed by: its world's, set by the mixer as it makes it.</summary>
    public IAudioClock Clock { get; set; } = new StopwatchAudioClock();

    /// <summary>Road speed fallback, m/s, when the server sends no wheels.</summary>
    public volatile float TargetSpeed;
    /// <summary>The trailer's four wire wheels, or null when none are sent.</summary>
    public volatile WheelState[]? Wheels;
    /// <summary>The road's water when no wheel carries its own, mm.</summary>
    public volatile float RoadWaterMm;
    /// <summary>The mixer's pitch rate, for a strike timed against what is played.</summary>
    public volatile float ConsumeRate = 1f;
    /// <summary>How much of the box's own ringing reaches the mix, 0..1; one normally.</summary>
    public float BodyMix = 1f;

    private readonly int _n;
    private readonly TrailerBodyResonator _body;
    private readonly VehicleSynth.TyreVoice[] _tyre;
    private readonly Random[] _rng;
    private readonly float[] _rollingPa, _radius, _speed, _spin, _demand, _stickSlip;
    private readonly float[] _wetWater, _wetGain, _wetTexture;
    private readonly int[] _axleOf;
    private readonly bool[] _front;
    private readonly WetTyres _wet;
    private readonly WheelStrikes _strikes;
    private readonly AirPort _serviceRelease;
    private readonly float _servicePressureKPa;
    private AirEventState _airEvents;
    private float _airSpeedSmooth;
    private int _airTick;
    private readonly float _unloadedRadius;
    private readonly byte _defaultSurface;
    private long _strikeSample;

    public TrailerVoiceState(TrailerProfile profile, float sampleRate, int seed)
        : base(profile.SourceLevelDb, sampleRate)
    {
        PlacementThread.Heavy("A trailer's voice");
        Profile = profile;
        _body = new TrailerBodyResonator(profile.Body, sampleRate);
        var axles = profile.Axles;
        int n = 0;
        foreach (var axle in axles) n += Math.Max(0, axle.Wheels);
        _n = Math.Max(1, n);
        _tyre = new VehicleSynth.TyreVoice[_n];
        _rng = new Random[_n];
        _rollingPa = new float[_n]; _radius = new float[_n]; _speed = new float[_n];
        _spin = new float[_n]; _demand = new float[_n]; _stickSlip = new float[_n];
        _wetWater = new float[_n]; _wetGain = new float[_n]; _wetTexture = new float[_n];
        _axleOf = new int[_n];
        _front = new bool[_n];
        _defaultSurface = RoadSurfaces.IndexOf(RoadSurfaces.Default);
        _unloadedRadius = MathF.Max(0.05f, TrailerGeometry.TyreUnloadedRadiusMetres);
        float perTyre = 20e-6f * MathF.Pow(10f, profile.Tyres.ReferenceDb / 20f);
        int at = 0;
        for (int a = 0; a < axles.Count && at < _n; a++)
        {
            var axle = axles[a];
            float radius = MathF.Max(0.05f, axle.Tyre.RollingRadiusMetres);
            // Both tyres of one dual position radiate from the same place.
            float positionPa = perTyre * MathF.Sqrt(Math.Max(1, axle.TyresPerWheel));
            for (int w = 0; w < Math.Max(0, axle.Wheels) && at < _n; w++, at++)
            {
                _rollingPa[at] = positionPa;
                _radius[at] = radius;
                _axleOf[at] = a;
                _rng[at] = new Random(Mix(seed, at));
                // Each position's tread starts somewhere of its own: four in one phase would strike as one.
                _tyre[at].TreadPhase = (uint)Mix(seed, at + 64) * (2.0 * Math.PI / 4294967296.0);
                _spin[at] = float.NaN;
                _stickSlip[at] = 1f;
                _wetGain[at] = 1f;
                _wetTexture[at] = RoadGripLaw.HoldsMm(_defaultSurface);
            }
        }
        // Not a front group: the trailer is one point to the mixer, so its wet goes out on the rear tap.
        _wet = new WetTyres(profile.Tyres, _front, _axleOf, axles, sampleRate, seed + 131);
        var radii = new float[_n];
        for (int i = 0; i < _n; i++) radii[i] = _radius[i];
        _strikes = new WheelStrikes(radii, sampleRate, seed + 17);
        // The 26 L service chambers behind the quick-release valve: the trailer renders their exhaust at
        // its tandem from the same brake events the tractor's pressure model derives (docs/TRAILER.md 4).
        _serviceRelease = new AirPort(profile.ServiceReleasePort, profile.AirJetTrimDb, sampleRate, seed + 47);
        _servicePressureKPa = AirSystemSpec.TrailerService.CutOutKPa;
    }

    /// <summary>The trailer's service-release port, for tests and instruments.</summary>
    public AirPort ServiceRelease => _serviceRelease;
    /// <summary>The port's place in the trailer's own frame, at its tandem.</summary>
    public Vector3 ServiceReleaseLocal => Profile.ServiceReleaseLocal;

    // Positions must not share correlated streams: an arithmetic seed step leaves System.Random's first
    // draws nearly in step, so the positions' tread phases would march together.
    private static int Mix(int seed, int part)
    {
        uint x = unchecked((uint)seed + (uint)part * 0x9E3779B9u);
        x ^= x >> 16; x *= 0x7FEB352Du; x ^= x >> 15; x *= 0x846CA68Bu; x ^= x >> 16;
        return (int)x;
    }

    /// <summary>What the server's emitter says this frame: road speed, wheels and water.</summary>
    public void Follow(in SpatialEmitter emitter)
    {
        TargetSpeed = emitter.EngineSpeed;
        Wheels = emitter.Wheels;
        RoadWaterMm = emitter.RoadWaterMm;
    }

    /// <summary>The road features ahead under the trailer's wheels (WheelStrikes). Game thread.</summary>
    public void QueueStrikes(IReadOnlyList<WheelStrike> strikes) => _strikes.Queue(strikes);

    protected override void PushListener(Vector3 frame) { }

    protected override void Control(float seconds, float dt)
    {
        var wheels = Wheels;
        float fallbackWater = RoadWaterMm;
        float fallbackSpeed = MathF.Abs(TargetSpeed);
        int count = Math.Max(1, (int)MathF.Round(dt * SampleRate));
        for (int p = 0; p < _n; p++)
        {
            if (wheels != null && p < wheels.Length)
            {
                var w = wheels[p];
                _spin[p] = w.AngularSpeedRadPerSec;
                _demand[p] = w.DemandFraction;
                _stickSlip[p] = RoadSurfaces.StickSlipOf(w.Surface) * RoadWaterLaw.SquealFactor(w.Surface, w.WaterMm);
                _wetWater[p] = w.WaterMm;
                _wetTexture[p] = RoadGripLaw.HoldsMm(w.Surface);
            }
            else
            {
                _spin[p] = float.NaN;
                _demand[p] = 0f;
                _stickSlip[p] = 1f;
                _wetWater[p] = float.IsFinite(fallbackWater) ? MathF.Max(0f, fallbackWater) : 0f;
                _wetTexture[p] = RoadGripLaw.HoldsMm(_defaultSurface);
            }
            _wetGain[p] = 1f;
        }
        // The two wheels of a tandem axle turn together; both dual positions take the axle's mean speed
        // from the wire, each side keeping its own wheel's surface and water.
        float meanSpeed = 0f;
        for (int p = 0; p < _n; p++)
        {
            int axle = _axleOf[p], first = p, last = p;
            while (first > 0 && _axleOf[first - 1] == axle) first--;
            while (last + 1 < _n && _axleOf[last + 1] == axle) last++;
            float sum = 0f;
            int sent = 0;
            for (int q = first; q <= last; q++)
                if (!float.IsNaN(_spin[q])) { sum += MathF.Abs(_spin[q]); sent++; }
            float speed = sent > 0 ? sum / sent * _unloadedRadius : fallbackSpeed;
            _speed[p] = speed;
            meanSpeed += speed;
        }
        _wet.Block(_wetWater, _wetGain, _wetTexture, meanSpeed / _n, count);
        _strikes.Drain(WrittenSample, PlayedSample, Clock.Now, SampleRate, ConsumeRate);
        _strikeSample = WrittenSample;
    }

    protected override float StepSynth()
    {
        // The same smoothed speed and 64-sample valve tick as EngineProcessor.AirEvents, so the trailer
        // derives the service releases from the same motion without a reservoir of its own.
        float dt = 1f / SampleRate;
        _airSpeedSmooth += (MathF.Abs(TargetSpeed) - _airSpeedSmooth) * MathF.Min(1f, dt * 12f);
        if (_airTick == 0)
        {
            AirEvents.Update(ref _airEvents, _airSpeedSmooth, 64f * dt, servingStop: false, out var acts);
            if (acts.ServiceRelease > 0f)
                _serviceRelease.Vent(_servicePressureKPa * Math.Clamp(acts.ServiceRelease, 0.1f, 1f));
        }
        _airTick = (_airTick + 1) & 63;
        float road = 0f;
        for (int p = 0; p < _n; p++)
            road += VehicleSynth.Tyre(Profile.Tyres, _speed[p], _demand[p], _rng[p], ref _tyre[p],
                                      _rollingPa[p], _radius[p], sampleRate: SampleRate,
                                      stickSlip: _stickSlip[p], wheelSpinRadPerSec: _spin[p]);
        float pa = road;
        _wet.Step();
        pa += _wet.Front + _wet.Rear;
        float struck = 0f;
        if (_strikes.Busy)
        {
            _strikes.Advance(_strikeSample);
            for (int k = 0; k < _n; k++) struck += _strikes.Out(k);
        }
        _strikeSample++;
        // The box rings from the road and its wheel strikes, as a vehicle's body rings from its exhaust.
        if (BodyMix > 0f) pa += _body.Process(road + struck) * BodyMix;
        _serviceRelease.Step();
        pa += _serviceRelease.Out;
        return pa;
    }
}
