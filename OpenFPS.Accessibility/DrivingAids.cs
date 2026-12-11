using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Acoustics;
using OpenFPS.Common;
using Serilog;
using OpenFPS.Words;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Models;

namespace OpenFPS.Client.Core;

/// <summary>Which of the driver's cues a voice is: the owner of an aid's voice (VoiceRegistry.IdFor).</summary>
internal enum AidVoice
{
    Guide, Centre, Kerb, CentreTone, KerbTone, CentreRumble, KerbRumble, Turn, Align, Relay, OverSpeed, Brake,
}

/// <summary>
/// What a driver who cannot see the road needs to hear, each cue a different kind of sound so none is
/// mistaken for another (docs/DRIVING_AIDS.md):
///
///   * the guide: a soft high beep on the middle of your lane (or the planned line) ahead; steer
///     toward it. Its rate is your speed.
///   * the centre line and the kerb: parking-sensor beeps from that side within 1.5 m, faster as you
///     close; over the line, the wheels on Botts' dots or a rumble strip (a steady tone when stopped).
///   * a click every 15 degrees of turn and a chime when in line with the road; the brake cue; the
///     indicator relay; the over-speed notes.
///   * the voice: the road's name, junctions ahead and their exits, "road ends", "off the road".
///
/// Lanes come from the carriageway boxes the map is built of (a named box is a road, an unnamed square
/// one a junction); the line ahead comes from the map's roads where it has them (DrivingCuePlanner).
/// </summary>
public sealed class DrivingAids
{
    private readonly AudioEngineFacade _audio;

    /// <summary>Something to say. The session hands this to speech.</summary>
    public event Action<string>? Announce;

    /// <summary>The player's units for the spoken distances and speeds. Metric in code, as the aids'
    /// default; the client sets it from NavigationAids.Units each frame.</summary>
    public UnitSystem Units { get; set; } = UnitSystem.Metric;

    /// <summary>What Z says while driving: road, direction, lane, speed.</summary>
    public string? Readout { get; private set; }

    // Each beep its own voice (AidVoice, VoiceRegistry.IdFor), counted.
    private int _guideIdx, _centreIdx, _kerbIdx;

    private const string GuideSound = "SYNTH/drive_guide", CentreSound = "SYNTH/drive_centre", KerbSound = "SYNTH/drive_kerb";
    private bool _registered;
    // A tone or rumble may be sounding. Out of the car the stops are asked once, not every frame: each asks
    // the mixer under its lock, and on arrival that lock is held while the first voices start.
    private bool _looping;

    /// <summary>How close to a line, metres from the side of the car, before its sensor starts.</summary>
    private const float SensorRangeMetres = 1.5f;

    private const float GuideVolume = 0.28f, SensorVolume = 0.32f, OverToneVolume = 0.16f;

    /// <summary>
    /// Where the listener's head is. Every cue follows the head but still needs a real position: the
    /// voice manager drops anything beyond 1.5 times its range, and cues left at the map's middle were
    /// never heard more than 120 m from it.
    /// </summary>
    private Vector3 _ear;
    private double _now, _nextGuide, _nextCentre, _nextKerb, _nextTrace;
    private string _roadName = "";
    private bool _wasOnRoad;
    private double _offRoadSince = -1;
    private int _announcedJunction = int.MinValue;
    private bool _announcedDeadEnd;
    private bool _toldWayBack;

    // ── How far you have turned ──────────────────────────────────────────────────────────────
    //
    // Cody: "It's hard to know how far I'm turning, and I overshoot the lane." A click every 15
    // degrees (six is a right angle) and a rising chime when in line with the road: straighten now.
    private const float TurnClickDegrees = 15f, AlignedDegrees = 4f, UnalignedDegrees = 8f;
    private const string TurnSound = "SYNTH/drive_turn", AlignSound = "SYNTH/drive_aligned";
    private int _turnIdx, _lastClickSector = int.MinValue;
    private bool _aligned;

    /// <summary>
    /// Lane assist's steering, -1..1 of full lock: pure pursuit of the middle of your lane while you are
    /// roughly in line with the road. Null off the road, in a junction, turning hard or stopped. K
    /// switches it; it starts on.
    /// </summary>
    public float? AssistSteer { get; private set; }
    public bool AssistEnabled { get; set; } = true;
    /// <summary>How far off the road's line assist will still correct, degrees. Beyond it you are
    /// turning on purpose and it keeps its hands off.</summary>
    private const float AssistWithinDegrees = 35f;

    public DrivingAids(AudioEngineFacade audio)
    {
        _audio = audio;
        Voices = new VoiceRegistry { Mixer = audio };
    }

    // ── The road ahead (docs/DRIVING_AIDS.md) ────────────────────────────────────────────────

    /// <summary>Plans from the map's roads: the line through the next junction, the limit, give-way,
    /// a closed crossing, the road's end, and the braking needed. Null on a map without roads.</summary>
    private DrivingCuePlanner? _planner;

    /// <summary>The last plan, for the readout and the tests. Null when there is none.</summary>
    public DrivingCuePlan? Plan { get; private set; }

    /// <summary>The map's roads arrived (or the map changed): plan from them.</summary>
    public void SetRoads(RoadMapData? roads)
    {
        _planner = roads is { IsEmpty: false } ? new DrivingCuePlanner(roads) : null;
        Plan = null;
        _indicator = 0;
    }

    // ── Indicators ───────────────────────────────────────────────────────────────────────────
    //
    // J and L. The planner takes the turn you mean from the indicator, so the guide and the brake cue
    // lead into it. The relay ticks at 1.5 Hz (SAE J590: 60 to 120 flashes a minute) and cancels once
    // the car has turned through 45 degrees and straightened, as a steering column's cam does.
    private int _indicator;
    private double _nextFlash;
    private bool _flashOn;
    private float _indicatorFrom;          // heading when it was switched on, radians
    private float _indicatorMost;          // the most the car has turned since, degrees
    private float _steadyFor;              // seconds the heading has held still
    private float _lastHeading = float.NaN;
    private const float FlashSeconds = 1f / 3f;
    private const float CancelAfterDegrees = 45f;
    private const string TickSound = "SYNTH/drive_relay_on", TockSound = "SYNTH/drive_relay_off";

    /// <summary>The stalk: -1 left, +1 right, 0 off. Sent to the server, which flashes the car's lamps for everyone.</summary>
    public int Indicator => _indicator;

    /// <summary>J (-1) or L (+1): that side's indicator on, or off if it already was. What to say.</summary>
    public string ToggleIndicator(int side)
    {
        _indicator = _indicator == side ? 0 : side;
        if (_planner != null) _planner.Indicator = _indicator;
        _indicatorMost = 0f;
        _indicatorFrom = _lastHeading;
        _steadyFor = 0f;
        _nextFlash = 0;
        if (_indicator == 0) { Flash(false); return "Indicator off."; }
        return _indicator < 0 ? "Left indicator." : "Right indicator.";
    }

    // ── How hard to brake ────────────────────────────────────────────────────────────────────
    //
    // A falling note toward whatever the braking is for, silent while coasting will do, faster and
    // higher as the braking needed nears what the tyres can give (DrivingCueBands: lift, brake, hard,
    // limit). A wet road gives less, so the same corner calls for it sooner.
    private double _nextBrake;
    private int _brakeIdx;
    private static readonly string[] BrakeSounds = { "", "SYNTH/drive_brake_1", "SYNTH/drive_brake_2", "SYNTH/drive_brake_3", "SYNTH/drive_brake_4" };
    private static readonly float[] BrakeHz = { 0f, 330f, 440f, 587f, 784f };
    /// <summary>Seconds between notes at the bottom and top of each band.</summary>
    private static readonly (float Slow, float Fast)[] BrakeEvery = { (1f, 1f), (0.9f, 0.6f), (0.55f, 0.3f), (0.28f, 0.14f), (0.11f, 0.09f) };
    private const float BrakeVolume = 0.24f;

    // ── The speed limit ──────────────────────────────────────────────────────────────────────
    private double _nextOverSpeed;
    private bool _wasOver;
    private const string OverSpeedSound = "SYNTH/drive_overspeed";
    /// <summary>Over the limit by this much before it says so, m/s (5 km/h): a speedometer's own error.</summary>
    private const float OverSpeedMargin = 5f / 3.6f;
    private const double OverSpeedRepeat = 10.0;
    private float _announcedLimit = -1f;

    // ── A wheel on a line ────────────────────────────────────────────────────────────────────
    //
    // The tyres on the centre line's raised markers (Botts' dots every 1.2 m) or the edge's milled
    // rumble strip (grooves every 0.3 m): a loop of strikes from that side's front wheel at speed over
    // spacing.
    private const string DotsSound = "SYNTH/drive_dots", StripSound = "SYNTH/drive_strip";
    private const float DotSpacing = 1.2f, GrooveSpacing = 0.3f;
    /// <summary>Strikes per second in each loop as it is made: the pitch is the speed's rate over this.</summary>
    private const float DotsLoopHz = 8f, StripLoopHz = 50f;
    private const float RumbleVolume = 0.3f;

    /// <summary>The crossing a driver was last told about, so it is said once.</summary>
    private string _announcedCrossing = "";
    private bool _announcedCrossingClosed;
    private JunctionData? _announcedTurnAt;

    /// <summary>Where the driver is: the body's smoothed position, the ear above it, whether they are in
    /// the driving seat, and the car's id in the view.</summary>
    public readonly record struct Rider(Vector3 Feet, float EyeHeight, bool Riding, bool Controls, int CarId);

    public void Update(IAcousticWorld world, Rider rider, double now)
    {
        _now = now;
        _ear = rider.Feet + new Vector3(0f, rider.EyeHeight, 0f);
        if (!rider.Riding || !rider.Controls
            || !world.TryGetBody(rider.CarId, out var car))
        {
            if (_looping) { Silence(); _looping = false; }
            Readout = null;
            // Getting in is a fresh start: nothing is said until the car reaches a road.
            _wasOnRoad = false; _roadName = ""; _offRoadSince = -1;
            _announcedJunction = int.MinValue; _announcedDeadEnd = false;
            _lastClickSector = int.MinValue; _aligned = false; AssistSteer = null;
            Plan = null;
            if (_indicator != 0) { _indicator = 0; if (_planner != null) _planner.Indicator = 0; }
            _announcedLimit = -1f; _wasOver = false; _announcedCrossing = ""; _announcedTurnAt = null;
            return;
        }
        EnsureSounds();

        var at = car.Position;
        var forward = Flat(Vector3.Transform(Vector3.UnitZ, car.Rotation));
        float speed = car.Velocity.Length();

        float halfWidth = 0.95f;
        VehicleProfile? profile = null;
        if (ModelKindTable.Vehicle(car.SoundId) is { } known)
        {
            profile = known;
            halfWidth = profile.WidthMetres * 0.5f;
        }

        float heading = MathF.Atan2(forward.X, forward.Z);
        Indicators(heading, speed);
        // The yaw rate, smoothed over 0.15 s: with the speed, what the turn already asks of the tyres.
        double since = _now - _lastPlanAt;
        if (!float.IsNaN(_lastHeading) && since > 1e-3 && since < 0.5)
        {
            float rate = MathF.IEEERemainder(heading - _lastHeading, 2f * MathF.PI) / (float)since;
            _yawRate += (rate - _yawRate) * MathF.Min(1f, (float)since / 0.15f);
        }
        _lastPlanAt = _now;
        _lastHeading = heading;
        if (_planner != null && profile != null)
            _planner.MinTurnRadius = MathF.Max(6f, 1.6f * profile.Running.Wheelbase / MathF.Tan(MathF.Max(0.1f, profile.Running.MaxSteerAngleRad)));
        Plan = _planner?.Update(at, forward, speed, AvailableDecel(car, profile, speed),
                                (profile?.LengthMetres ?? 4.4f) * 0.5f, c => CrossingClosed(world, c), _yawRate);
        if (Plan is { Located: false }) Plan = null;
        SpeedLimit(speed);
        BrakeCue(at, speed);
        AheadSpeech();

        TurnClicks(forward);
        AssistSteer = null;

        bool onRoad = TryRoadAt(world, at, forward, out var road, out string name, out bool junction, out int roadId);
        // Look down the road, not along the bonnet: a few degrees off, the probe left through the kerb
        // and said "road ends" on a straight road.
        var ahead = forward;
        if (onRoad && !junction)
        {
            var roadAlong = road.Axes().Along;
            ahead = Vector3.Dot(roadAlong, forward) >= 0f ? roadAlong : -roadAlong;
        }
        Speak(world, at, ahead, new Vector3(ahead.Z, 0f, -ahead.X), speed, onRoad, name, junction, roadId);

        if (!onRoad)
        {
            // Off the asphalt the guide leads back to the nearest road and the voice says which and
            // where: silent here, a whole drive was spent on open ground with no idea where a road was.
            StopTones();
            StopRumble();
            string where = "no road nearby";
            if (NearestRoad(world, at, out var point, out string nearName, out float dist))
            {
                Guide(point - at, MathF.Max(speed, 3f));
                where = $"{nearName} {DistanceWords(dist)} {Bearing(forward, point - at)}";
                if (_offRoadSince >= 0 && _now - _offRoadSince > 0.4 && !_toldWayBack)
                {
                    Say($"The nearest road is {where}. Follow the beep.");
                    _toldWayBack = true;
                }
            }
            Readout = $"Off the road, heading {Compass(forward)}, {SpeedWords(speed)}. {where}.";
            Trace(at, forward, speed, "off road", 0f, 0, 0f, 0f);
            return;
        }
        _toldWayBack = false;

        if (junction)
        {
            // A junction has no lanes: the guide points the way on and the sensors are quiet.
            StopTones();
            StopRumble();
            Guide(PlanAim(at) ?? forward * GuideDistance(speed), speed);
            Readout = $"In a junction, heading {Compass(forward)}, {SpeedWords(speed)}.{AheadWords()}";
            Trace(at, forward, speed, "junction", 0f, 0, 0f, 0f);
            return;
        }

        if (!LaneGuide.Locate(road, at, forward, out var p)) { Silence(); return; }
        var (along, across, _, _) = road.Axes();
        var dirAlong = along * p.Facing;
        var driverRight = across * p.Facing;

        // Your lane, or the nearest on your side if you have strayed over the centre.
        float laneWidth = p.Width / p.Lanes;
        float mySide = p.TwoWay ? p.Facing : 0f;             // + is the road's right-hand half
        float target = LaneCentreFor(p, laneWidth, mySide);
        float lookAhead = GuideDistance(speed);
        var aim = dirAlong * lookAhead + driverRight * ((target - p.Across) * p.Facing);
        // The guide on the planned line when there is one (bends, the indicated turn); lane assist
        // keeps to the lane.
        Guide(PlanAim(at) ?? aim, speed);

        // Positive is pointing to the right of the road.
        float offRoadLine = SignedDegrees(dirAlong, forward);
        if (!_aligned && MathF.Abs(offRoadLine) < AlignedDegrees)
        {
            _aligned = true;
            if (DrivingCues.Enabled && DrivingCues.TurnClicks) Play(AlignSound, AidVoice.Align, 0, forward * 3f, SensorVolume);
        }
        else if (_aligned && MathF.Abs(offRoadLine) > UnalignedDegrees) _aligned = false;

        // Pure pursuit of the aim point: steer = atan(2 L sin(alpha) / ld), as a fraction of full lock.
        if (AssistEnabled && speed > 1.5f && MathF.Abs(offRoadLine) < AssistWithinDegrees)
        {
            // The preset's wheelbase and lock; an unknown car gets the default chassis.
            var chassis = ModelKindTable.Vehicle(car.SoundId)?.Running;
            float wheelbase = chassis != null ? MathF.Max(0.5f, chassis.Wheelbase) : DefaultWheelbase;
            float fullLock = chassis?.MaxSteerAngleRad ?? DefaultLockRadians;
            float alpha = SignedDegrees(forward, aim) * MathF.PI / 180f;
            float steer = MathF.Atan(2f * wheelbase * MathF.Sin(alpha) / MathF.Max(1f, aim.Length()));
            AssistSteer = Math.Clamp(steer / fullLock, -1f, 1f);
        }

        var (left, rightSide) = LaneGuide.Sides(p, halfWidth);
        Sensor(left, driverRight, speed, profile);
        Sensor(rightSide, driverRight, speed, profile);

        // Lanes counted from the DRIVER'S left: on a two-way road that is from the centre line out.
        int lanesMySide = p.TwoWay ? p.Lanes / 2 : p.Lanes;
        int laneNumber = Math.Clamp(p.TwoWay
            ? (int)MathF.Floor(MathF.Abs(p.Across) / laneWidth) + 1
            : (int)MathF.Floor((p.Across * p.Facing + p.Width * 0.5f) / laneWidth) + 1, 1, Math.Max(1, lanesMySide));
        bool wrongSide = p.TwoWay && MathF.Sign(p.Across) != MathF.Sign(mySide) && MathF.Abs(p.Across) > 0.3f;
        string lane = wrongSide ? "on the wrong side of the road"
                    : lanesMySide <= 1 ? "in your lane"
                    : laneNumber == lanesMySide ? $"in the right lane of {lanesMySide}"
                    : laneNumber == 1 ? $"in the left lane of {lanesMySide}"
                    : $"in lane {laneNumber} of {lanesMySide} from the left";
        string line = MathF.Abs(offRoadLine) < AlignedDegrees ? "in line with the road"
                    : $"pointing {MathF.Round(MathF.Abs(offRoadLine))} degrees {(offRoadLine > 0 ? "right" : "left")} of the road";
        Readout = $"{_roadName}, heading {Compass(forward)}, {line}, {lane}, {SpeedWords(speed)}{LimitWords()}.{AheadWords()}";
        Trace(at, forward, speed, _roadName, p.Across, laneNumber, left.Gap, rightSide.Gap);
    }

    // ── What is said ─────────────────────────────────────────────────────────────────────────

    private void Speak(IAcousticWorld world, Vector3 at, Vector3 forward, Vector3 right, float speed,
                       bool onRoad, string name, bool junction, int roadId)
    {
        if (!onRoad)
        {
            if (!_wasOnRoad) return;
            if (_offRoadSince < 0) _offRoadSince = _now;
            if (_wasOnRoad && _now - _offRoadSince > 0.4)
            {
                Say("Off the road.");
                _wasOnRoad = false;
                _roadName = "";
            }
            return;
        }
        _offRoadSince = -1;
        if (!_wasOnRoad && junction) { Say("Back on the road, in a junction."); _wasOnRoad = true; }
        _wasOnRoad = true;

        if (!junction && name != _roadName)
        {
            _roadName = name;
            float limit = Plan?.SpeedLimitMps ?? 0f;
            Say(limit > 0f ? $"{name}, heading {Compass(forward)}, {LimitWords(limit)}." : $"{name}, heading {Compass(forward)}.");
            _announcedLimit = limit;
            _announcedDeadEnd = false;
        }

        // A junction or the road's end ahead, probed every 3 m out to four seconds at this speed.
        if (junction) return;
        float reach = MathF.Max(35f, speed * 4f);
        for (float d = 6f; d <= reach; d += 3f)
        {
            var probe = at + forward * d;
            if (!TryRoadAt(world, probe, forward, out var jRoad, out _, out bool isJunction, out int jId))
            {
                if (!_announcedDeadEnd)
                {
                    Say($"Road ends in {DistanceWords(d)}.");
                    _announcedDeadEnd = true;
                }
                return;
            }
            if (isJunction && jId != roadId)
            {
                if (jId != _announcedJunction)
                {
                    _announcedJunction = jId;
                    string giveWay = Plan is { GivesWay: true } ? (Plan.StopControl ? ", stop" : ", give way") : "";
                    // Said already if the indicator went on before the junction was announced.
                    string turning = Plan?.Junction != null && ReferenceEquals(Plan.Junction, _announcedTurnAt) ? "" : TurnWords();
                    if (turning.Length > 0) _announcedTurnAt = Plan?.Junction;
                    Say($"Junction in {DistanceWords(d)}{giveWay}. {Exits(world, jRoad, forward, right, _roadName)}{turning}");
                }
                return;
            }
        }
    }

    /// <summary>Which ways lead out of a junction, and what they are called, from the way you enter it.</summary>
    private string Exits(IAcousticWorld world, LaneGuide.Road j, Vector3 forward, Vector3 right, string current)
    {
        float half = MathF.Max(j.Size.X, j.Size.Z) * 0.5f;
        var ways = new List<string>();
        foreach (var (dir, word) in new[] { (-right, "left"), (forward, "straight on"), (right, "right") })
        {
            var beyond = j.Centre + dir * (half + 4f);
            if (TryRoadAt(world, beyond, dir, out _, out string n, out bool alsoJunction, out _) && !alsoJunction)
                ways.Add(string.IsNullOrEmpty(n) || n == current ? word : $"{word} onto {n}");
        }
        return ways.Count == 0 ? "No way through." : $"You can go {string.Join(", ", ways)}.";
    }

    /// <summary>Spoken, and written to the log, so a drive can be read back with what was said in it.</summary>
    private void Say(string text)
    {
        Log.Information("[DRIVE-SAY] {Text}", text);
        Announce?.Invoke(text);
    }

    /// <summary>The nearest point of road within 60 m, two metres in from its edge: which road, how far,
    /// and where. A junction counts, and is called "a junction".</summary>
    private bool NearestRoad(IAcousticWorld world, Vector3 at, out Vector3 point, out string name, out float distance)
    {
        point = at; name = ""; distance = float.MaxValue;
        if (!world.Near(at, 60f, staticOnly: true, _near)) return false;
        foreach (var e in _near)
        {
            if (!AcousticRegistry.IsCarriageway(e.Material)) continue;
            var inv = Quaternion.Inverse(e.Rotation);
            var local = Vector3.Transform(at - e.Position, inv);
            var half = e.Size * 0.5f;
            var inset = new Vector3(MathF.Max(0f, half.X - 2f), 0f, MathF.Max(0f, half.Z - 2f));
            var clamped = new Vector3(Math.Clamp(local.X, -inset.X, inset.X), 0f, Math.Clamp(local.Z, -inset.Z, inset.Z));
            var world_ = e.Position + Vector3.Transform(clamped, e.Rotation);
            world_.Y = at.Y;
            float d = Vector3.Distance(at, world_);
            if (d >= distance) continue;
            distance = d; point = world_;
            string n = e.Name ?? "";
            name = IsJunction(e.Size, n) ? "a junction" : Clean(n);
        }
        return distance < float.MaxValue;
    }

    /// <summary>Where something is from the driver's seat, in words: ahead, ahead left, left, behind...</summary>
    private static string Bearing(Vector3 forward, Vector3 to)
    {
        to.Y = 0f;
        if (to.LengthSquared() < 1e-4f) return "here";
        float angle = MathF.Atan2(Vector3.Cross(forward, Vector3.Normalize(to)).Y, Vector3.Dot(forward, Vector3.Normalize(to))) * 180f / MathF.PI;
        // +X east, +Z north: facing north, east gives Cross(forward, to).Y = +1, so positive is right.
        float a = MathF.Abs(angle);
        string side = angle > 0 ? "right" : "left";
        return a < 20f ? "ahead" : a < 70f ? $"ahead to your {side}" : a < 110f ? $"to your {side}" : a < 160f ? $"behind you to the {side}" : "behind you";
    }

    /// <summary>For a car whose preset the client does not know: the wheelbase and lock of the
    /// default chassis (ChassisSpec.Default, on the default profile's axles at 1.25 and -1.35 m).</summary>
    private const float DefaultWheelbase = 2.6f;
    private static readonly float DefaultLockRadians = new ChassisSpec { Axles = Array.Empty<AxleSpec>() }.MaxSteerAngleRad;

    /// <summary>The angle from one direction to another on the ground, degrees; positive is to the right.</summary>
    private static float SignedDegrees(Vector3 from, Vector3 to)
    {
        from.Y = 0f; to.Y = 0f;
        if (from.LengthSquared() < 1e-6f || to.LengthSquared() < 1e-6f) return 0f;
        from = Vector3.Normalize(from); to = Vector3.Normalize(to);
        return MathF.Atan2(Vector3.Cross(from, to).Y, Vector3.Dot(from, to)) * 180f / MathF.PI;
    }

    private void TurnClicks(Vector3 forward)
    {
        float yaw = MathF.Atan2(forward.X, forward.Z) * 180f / MathF.PI;
        int sector = (int)MathF.Floor(yaw / TurnClickDegrees);
        if (_lastClickSector != int.MinValue && sector != _lastClickSector && DrivingCues.Enabled && DrivingCues.TurnClicks)
            Play(TurnSound, AidVoice.Turn, _turnIdx++, forward * 2f, SensorVolume * 0.7f);
        _lastClickSector = sector;
    }

    // ── What is heard ────────────────────────────────────────────────────────────────────────

    private static float GuideDistance(float speed) => Math.Clamp(8f + speed * 0.8f, 8f, 30f);

    private void Guide(Vector3 offset, float speed)
    {
        if (!DrivingCues.Enabled || !DrivingCues.Guide) return;
        if (_now < _nextGuide) return;
        // A beep every 0.6 s crawling, every 0.2 s at motorway speed: the rate is the speed.
        _nextGuide = _now + Math.Clamp(6f / MathF.Max(speed, 0.1f), 0.2f, 0.6f);
        Play(GuideSound, AidVoice.Guide, _guideIdx++, offset, GuideVolume);
    }

    private void Sensor((float Gap, LaneGuide.Line Kind, float Offset) side, Vector3 driverRight, float speed, VehicleProfile? profile)
    {
        if (side.Kind == LaneGuide.Line.Lane || side.Gap == float.MaxValue) return;
        bool centre = side.Kind == LaneGuide.Line.Centre;
        var tone = centre ? AidVoice.CentreTone : AidVoice.KerbTone;
        var rumble = centre ? AidVoice.CentreRumble : AidVoice.KerbRumble;
        var offset = driverRight * side.Offset;
        if (!DrivingCues.Enabled || !DrivingCues.LineSensors)
        {
            StopIfPlaying(Id(tone));
            StopIfPlaying(Id(rumble));
            return;
        }

        if (side.Gap <= 0f)
        {
            // Over it: the wheels on the markers, or standing still the steady tone.
            float rate = speed / (centre ? DotSpacing : GrooveSpacing);
            if (speed > 0.5f)
            {
                StopIfPlaying(Id(tone));
                // The front wheel on that side, about 0.9 m behind the nose.
                float frontAxle = MathF.Max(0.5f, (profile?.LengthMetres ?? 4.4f) * 0.5f - 0.9f);
                var wheelSide = driverRight * (MathF.Sign(side.Offset) * (profile?.WidthMetres ?? 1.8f) * 0.5f);
                Rumble(rumble, centre ? DotsSound : StripSound, wheelSide + ForwardOf(driverRight) * frontAxle,
                       rate / (centre ? DotsLoopHz : StripLoopHz));
            }
            else
            {
                StopIfPlaying(Id(rumble));
                Tone(tone, offset, centre ? 660f : 220f, centre ? SynthWaveType.Sine : SynthWaveType.Triangle);
            }
            return;
        }
        StopIfPlaying(Id(tone));
        StopIfPlaying(Id(rumble));
        if (side.Gap > SensorRangeMetres) return;

        ref double next = ref centre ? ref _nextCentre : ref _nextKerb;
        if (_now < next) return;
        float closeness = 1f - side.Gap / SensorRangeMetres;             // 0 far .. 1 touching
        next = _now + 0.6 - 0.5 * closeness;                             // 0.6 s down to 0.1 s
        if (centre) Play(CentreSound, AidVoice.Centre, _centreIdx++, offset, SensorVolume);
        else Play(KerbSound, AidVoice.Kerb, _kerbIdx++, offset, SensorVolume);
    }

    /// <summary>Where every aid's voice is given its id and declared: ClientAudioSystem's registry, or one of
    /// its own on its own. In the head, no path.</summary>
    public VoiceRegistry Voices { get; set; }

    /// <summary>The id of an aid's voice, the <paramref name="n"/>th of its kind.</summary>
    private int Id(AidVoice aid, int n = 0) => Voices.IdFor(VoiceKind.Aid, (int)aid, n);

    private void StopIfPlaying(int id) => Voices.Stop(id);

    private void Play(string sound, AidVoice aid, int n, Vector3 offset, float volume)
    {
        if (!_registered) return;
        int id = Id(aid, n);
        Voices.DeclareEvent(id, VoiceRegistry.NoEntity, VoiceKind.Aid, offset);
        Voices.Submit(new SpatialEmitter
        {
            EntityId = id,
            Seed = VoiceRegistry.SeedOf(VoiceKind.Aid, (int)aid, n),
            SoundId = sound,
            Mode = OpenFPS.Sound.PlaybackMode.Single,
            FollowsListener = true,
            ListenerOffset = offset,
            Position = _ear + offset,
            Volume = volume,
            MinDistance = 40f,          // no distance attenuation: where it is, not how far
            Range = 80f,
            Essential = true,
            IsEvent = true,
            Type = EmitterType.UI,           // in the head: dry, panned, not out on the road
        });
    }

    private void Tone(AidVoice aid, Vector3 offset, float hz, SynthWaveType wave)
    {
        int id = Id(aid);
        var e = new SpatialEmitter
        {
            EntityId = id,
            Seed = VoiceRegistry.SeedOf(VoiceKind.Aid, (int)aid),
            SoundId = "SYNTH",
            IsSynth = true,
            SynthWave = wave,
            SynthFrequency = hz,
            SynthFilterCutoff = 1f,
            FollowsListener = true,
            ListenerOffset = offset,
            Position = _ear + offset,
            Volume = OverToneVolume,
            MinDistance = 40f,
            Range = 80f,
            Essential = true,
            Type = EmitterType.UI,           // in the head: dry, panned, not out on the road
        };
        Voices.Declare(id, VoiceRegistry.NoEntity, VoiceKind.Aid, offset);
        Voices.Sound(e);
        _looping = true;
    }

    private void StopTones()
    {
        StopIfPlaying(Id(AidVoice.CentreTone));
        StopIfPlaying(Id(AidVoice.KerbTone));
    }

    private void Silence()
    {
        StopTones();
        StopRumble();
    }

    private void StopRumble()
    {
        StopIfPlaying(Id(AidVoice.CentreRumble));
        StopIfPlaying(Id(AidVoice.KerbRumble));
    }

    /// <summary>The way a car faces, from the direction to its right.</summary>
    private static Vector3 ForwardOf(Vector3 right) => new(-right.Z, 0f, right.X);

    /// <summary>A loop of strikes from one side, at the rate the speed rolls them.</summary>
    private void Rumble(AidVoice aid, string sound, Vector3 offset, float pitch)
    {
        if (!_registered) return;
        int id = Id(aid);
        var e = new SpatialEmitter
        {
            EntityId = id,
            Seed = VoiceRegistry.SeedOf(VoiceKind.Aid, (int)aid),
            SoundId = sound,
            Mode = OpenFPS.Sound.PlaybackMode.LoopOne,
            FollowsListener = true,
            ListenerOffset = offset,
            Position = _ear + offset,
            Volume = RumbleVolume,
            Pitch = Math.Clamp(pitch, 0.1f, 4f),
            MinDistance = 40f,
            Range = 80f,
            Essential = true,
            Type = EmitterType.UI,
        };
        // The budget holds this voice and places it from what it holds: re-placed past it, the rate stayed
        // at the speed the strip was first touched at and the range was measured from there (S11).
        Voices.Declare(id, VoiceRegistry.NoEntity, VoiceKind.Aid, offset);
        Voices.Sustain(e);
        _looping = true;
    }

    // ── The road ahead ───────────────────────────────────────────────────────────────────────

    /// <summary>Where the guide sits on the planned line, from the listener's car; null without a plan.</summary>
    private Vector3? PlanAim(Vector3 at)
    {
        if (Plan is not { Located: true } plan || plan.Path.Count < 2) return null;
        var d = plan.GuidePoint - at;
        d.Y = 0f;
        return d.LengthSquared() < 1f ? null : d;
    }

    /// <summary>
    /// What the tyres can give on this road now, m/s²: the car's capability (Brakes.Capacity) at standard
    /// gravity, less what the water under every wheel takes (RoadGripLaw.GripFactor), the least grip. Without
    /// wheels on the wire, dry; without a profile, a road tyre's.
    /// </summary>
    internal static float AvailableDecel(in AcousticBody car, VehicleProfile? profile, float speed)
    {
        float factor = 1f;
        if (car.HasWheels && profile != null)
            foreach (var wheel in car.Wheels.Span)
                factor = MathF.Min(factor, RoadGripLaw.GripFactor(wheel.Surface, wheel.WaterMm, speed,
                                                                  profile.Tyres.InflationKPa, profile.Tyres.TreadDepthMm));
        return Brakes.Capacity(profile?.Tyres.Mechanics ?? RoadTyre, Earth.StandardGravity, factor);
    }

    /// <summary>The tyre a car without a profile is taken to have: the default's.</summary>
    private static readonly TyreMechanics RoadTyre = new();

    /// <summary>Whether a crossing's bells are ringing: its bell is an emitter above the crossing whose
    /// SynthRunning the server sets while it is closed (CrossingSystem).</summary>
    private bool CrossingClosed(IAcousticWorld world, CrossingRails c)
    {
        if (!world.Near(c.Centre, 12f, staticOnly: true, _crossingNear)) return false;
        foreach (var b in _crossingNear)
            if (ModelKindTable.Is(b.SoundId, ModelSynth.Bell)
                && Vector3.DistanceSquared(new Vector3(b.Position.X, 0f, b.Position.Z),
                                           new Vector3(c.Centre.X, 0f, c.Centre.Z)) < 100f)
                return b.SynthRunning;
        return false;
    }

    /// <summary>A list reused by the view's near query, which clears it: one allocation for the aid's life.</summary>
    private readonly List<AcousticBody> _crossingNear = new();

    /// <summary>The near query's list for the road under and ahead of the car.</summary>
    private readonly List<AcousticBody> _near = new();

    /// <summary>The flasher, and the indicator throwing itself off after the turn.</summary>
    private void Indicators(float heading, float speed)
    {
        if (_indicator == 0) return;
        if (float.IsNaN(_indicatorFrom)) _indicatorFrom = heading;
        float turned = MathF.IEEERemainder(heading - _indicatorFrom, 2f * MathF.PI) * 180f / MathF.PI;
        _indicatorMost = MathF.Max(_indicatorMost, MathF.Abs(turned));
        float dt = (float)Math.Clamp(_now - _lastIndicatorAt, 0.0, 0.25);
        _lastIndicatorAt = _now;
        if (!float.IsNaN(_lastHeading) && dt > 0f)
        {
            float rate = MathF.Abs(MathF.IEEERemainder(heading - _lastHeading, 2f * MathF.PI)) * 180f / MathF.PI / dt;
            _steadyFor = rate < 6f ? _steadyFor + dt : 0f;
        }
        // Through the turn and straight again: the column throws it off.
        if (_indicatorMost >= CancelAfterDegrees && _steadyFor > 0.6f && speed > 0.5f)
        {
            _indicator = 0;
            if (_planner != null) _planner.Indicator = 0;
            Flash(false);
            Log.Information("[DRIVE] indicator cancelled after {Deg:F0} degrees", _indicatorMost);
            return;
        }
        if (_now < _nextFlash) return;
        _nextFlash = _now + FlashSeconds;
        _flashOn = !_flashOn;
        Flash(_flashOn);
    }
    private double _lastIndicatorAt;
    private double _lastPlanAt;
    private float _yawRate;

    /// <summary>The relay closing (tick) or opening (tock), in the dash a little ahead.</summary>
    private void Flash(bool on)
    {
        if (!_registered) return;
        if (!on) _flashOn = false;
        float h = float.IsNaN(_lastHeading) ? 0f : _lastHeading;
        var ahead = Vector3.Transform(new Vector3(0f, -0.35f, 0.6f), Quaternion.CreateFromYawPitchRoll(h, 0f, 0f));
        Play(on ? TickSound : TockSound, AidVoice.Relay, 0, ahead, 0.22f);
    }

    /// <summary>The limit when you join a road with a different one, and the two notes when over it.</summary>
    private void SpeedLimit(float speed)
    {
        if (Plan is not { SpeedLimitMps: > 0f } plan) { _wasOver = false; return; }
        if (_announcedLimit >= 0f && MathF.Abs(plan.SpeedLimitMps - _announcedLimit) > 0.5f && !plan.InJunction)
        {
            Say($"Limit {MathF.Round(plan.SpeedLimitMps * 3.6f)}.");
            _announcedLimit = plan.SpeedLimitMps;
        }
        bool over = speed > plan.SpeedLimitMps + OverSpeedMargin;
        if (over && (!_wasOver || _now >= _nextOverSpeed))
        {
            _nextOverSpeed = _now + OverSpeedRepeat;
            if (DrivingCues.Enabled && DrivingCues.SpeedWarning)
                Play(OverSpeedSound, AidVoice.OverSpeed, 0, Vector3.Transform(new Vector3(0f, -0.2f, 0.7f), Quaternion.CreateFromYawPitchRoll(_lastHeading, 0f, 0f)), 0.2f);
            if (!_wasOver) Log.Information("[DRIVE] over the limit: {Kmh:F0} in a {Limit:F0}", speed * 3.6f, plan.SpeedLimitMps * 3.6f);
        }
        _wasOver = over;
    }

    /// <summary>The brake cue: toward what the braking is for, faster and higher as it nears the grip.</summary>
    private void BrakeCue(Vector3 at, float speed)
    {
        if (Plan is not { } plan || !DrivingCues.Enabled || !DrivingCues.BrakeCue || speed < 1f) return;
        float ratio = plan.BrakeRatio;
        int band = DrivingCueBands.Of(ratio);
        if (band == 0 || _now < _nextBrake) return;
        float lo = band switch { 1 => DrivingCueBands.Lift, 2 => DrivingCueBands.Brake, 3 => DrivingCueBands.Hard, _ => DrivingCueBands.Limit };
        float hi = band switch { 1 => DrivingCueBands.Brake, 2 => DrivingCueBands.Hard, 3 => DrivingCueBands.Limit, _ => 1.2f };
        float f = Math.Clamp((ratio - lo) / (hi - lo), 0f, 1f);
        var (slow, fast) = BrakeEvery[band];
        _nextBrake = _now + slow + (fast - slow) * f;
        // Toward the hazard, at arm's length: where, not how far.
        var toward = plan.HazardPoint - at;
        toward.Y = 0f;
        var dir = toward.LengthSquared() > 1f ? Vector3.Normalize(toward) : Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromYawPitchRoll(_lastHeading, 0f, 0f));
        Play(BrakeSounds[band], AidVoice.Brake, _brakeIdx++, dir * 2.5f, BrakeVolume);
        TracePlan(plan, speed);
    }

    private double _nextPlanTrace;
    private void TracePlan(DrivingCuePlan plan, float speed)
    {
        if (_now < _nextPlanTrace) return;
        _nextPlanTrace = _now + 1.0;
        Log.Information("[DRIVE-CUE] {Kmh:F0} km/h, brake {Ratio:F2} ({Band}) for {Hazard} at {D:F0} m to {To:F0} km/h, need {Need:F1} of {Have:F1} m/s2",
                        speed * 3.6f, plan.BrakeRatio, DrivingCueBands.Of(plan.BrakeRatio), plan.Hazard, plan.HazardDistance,
                        plan.HazardSpeed * 3.6f, plan.NeededDecel, plan.AvailableDecel);
    }

    /// <summary>A level crossing on the line ahead: said once, and again if it closes as you come.</summary>
    private void AheadSpeech()
    {
        if (Plan is not { } plan) return;
        if (plan.Crossing is { } c && plan.CrossingDistance < MathF.Max(40f, plan.Path.Count * 0.8f))
        {
            if (c.Name != _announcedCrossing || (plan.CrossingClosed && !_announcedCrossingClosed))
            {
                Say(plan.CrossingClosed
                    ? $"Level crossing in {DistanceWords(plan.CrossingDistance)}, closed. Stop before it."
                    : $"Level crossing in {DistanceWords(plan.CrossingDistance)}.");
                _announcedCrossing = c.Name;
                _announcedCrossingClosed = plan.CrossingClosed;
            }
        }
        else if (plan.Crossing == null && _announcedCrossing.Length > 0 && !plan.InJunction)
        {
            _announcedCrossing = "";
            _announcedCrossingClosed = false;
        }
        // The indicator set after the junction was announced: say which way it now goes.
        if (_indicator != 0 && plan.Junction != null && !ReferenceEquals(plan.Junction, _announcedTurnAt)
            && plan.NextTurn is Turn.Left or Turn.Right && plan.JunctionDistance < 120f)
        {
            _announcedTurnAt = plan.Junction;
            Say($"Turning {(plan.NextTurn == Turn.Left ? "left" : "right")} onto {plan.NextRoad}.");
        }
    }

    private string LimitWords()
        => Plan is { SpeedLimitMps: > 0f } p ? $", {LimitWords(p.SpeedLimitMps)}" : "";

    /// <summary>The limit as the readout says it: Metric keeps the bare km/h number of a road sign, US
    /// says miles an hour so the number is not mistaken for one.</summary>
    private string LimitWords(float metresPerSecond)
        => Units == UnitSystem.US
            ? $"limit {UnitWords.Speed(metresPerSecond, Units)}"
            : $"limit {MathF.Round(metresPerSecond * UnitWords.KilometresAnHourPerMetreASecond)}";

    /// <summary>What the line ahead holds, for Z: the next junction and the way through it, a crossing.</summary>
    private string AheadWords()
    {
        if (Plan is not { } p) return "";
        var parts = new List<string>();
        if (p.Junction != null && p.JunctionDistance < 250f)
        {
            string way = p.NextTurn switch { Turn.Left => $", turning left onto {p.NextRoad}", Turn.Right => $", turning right onto {p.NextRoad}", _ => "" };
            parts.Add($"Junction in {DistanceWords(p.JunctionDistance)}{(p.GivesWay ? ", give way" : "")}{way}");
        }
        if (p.Crossing != null)
            parts.Add($"Level crossing in {DistanceWords(p.CrossingDistance)}{(p.CrossingClosed ? ", closed" : "")}");
        if (_indicator != 0) parts.Add(_indicator < 0 ? "Left indicator on" : "Right indicator on");
        return parts.Count == 0 ? "" : " " + string.Join(". ", parts) + ".";
    }

    private string TurnWords()
        => _indicator != 0 && Plan?.NextTurn is Turn.Left or Turn.Right
            ? $" Turning {(Plan!.NextTurn == Turn.Left ? "left" : "right")} onto {Plan.NextRoad}."
            : "";

    // ── The sounds themselves ────────────────────────────────────────────────────────────────

    private void EnsureSounds()
    {
        if (_registered) return;
        int rate = TransientSynth.SampleRate;
        _registered =
            _audio.RegisterSynthesisedSoundFloat(GuideSound, Beep(rate, 1175f, 0.07f, 0f), rate)
            & _audio.RegisterSynthesisedSoundFloat(CentreSound, Beep(rate, 660f, 0.06f, 0.3f), rate)
            & _audio.RegisterSynthesisedSoundFloat(KerbSound, Beep(rate, 220f, 0.08f, 0.6f), rate)
            & _audio.RegisterSynthesisedSoundFloat(TurnSound, Beep(rate, 1800f, 0.018f, 0f), rate)
            & _audio.RegisterSynthesisedSoundFloat(AlignSound, Chime(rate), rate)
            & _audio.RegisterSynthesisedSoundFloat(TickSound, DrivingCueSounds.Relay(rate, closing: true), rate)
            & _audio.RegisterSynthesisedSoundFloat(TockSound, DrivingCueSounds.Relay(rate, closing: false), rate)
            & _audio.RegisterSynthesisedSoundFloat(OverSpeedSound, DrivingCueSounds.OverSpeed(rate), rate)
            & _audio.RegisterSynthesisedSoundFloat(DotsSound, DrivingCueSounds.Dots(rate, DotsLoopHz), rate)
            & _audio.RegisterSynthesisedSoundFloat(StripSound, DrivingCueSounds.Strip(rate, StripLoopHz), rate);
        for (int b = 1; b < BrakeSounds.Length; b++)
            _registered &= _audio.RegisterSynthesisedSoundFloat(BrakeSounds[b], DrivingCueSounds.Brake(rate, BrakeHz[b], b), rate);
    }

    /// <summary>A beep: a tone with soft edges so it does not click, and some odd harmonics to make it
    /// buzzier — none for the guide, a little for the centre line, a lot for the kerb.</summary>
    internal static float[] Beep(int rate, float hz, float seconds, float buzz)
    {
        int n = (int)(rate * seconds);
        var buf = new float[n];
        int edge = Math.Max(1, (int)(rate * 0.006f));
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate, w = MathF.Tau * hz * t;
            float s = MathF.Sin(w) + buzz * (MathF.Sin(3f * w) / 3f + MathF.Sin(5f * w) / 5f);
            float env = MathF.Min(1f, MathF.Min(i, n - 1 - i) / (float)edge);
            buf[i] = 0.6f * s * env / (1f + buzz * 0.5f);
        }
        return buf;
    }

    /// <summary>Two notes going up, a fifth apart: "there".</summary>
    private static float[] Chime(int rate)
    {
        var a = Beep(rate, 880f, 0.07f, 0f);
        var b = Beep(rate, 1320f, 0.09f, 0f);
        var both = new float[a.Length + b.Length];
        a.CopyTo(both, 0);
        b.CopyTo(both, a.Length);
        return both;
    }

    // ── Finding the road ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The carriageway at a point (a box of a material roads are laid in): the road, its name, and whether it is a junction. Where a carriageway
    /// and a junction overlap, the junction wins — it is the part of the road with no lanes — and
    /// where two carriageways overlap, the one running the way you are pointing.
    /// </summary>
    private bool TryRoadAt(IAcousticWorld world, Vector3 at, Vector3 forward, out LaneGuide.Road road,
                           out string name, out bool junction, out int id)
    {
        road = default; name = ""; junction = false; id = int.MinValue;
        if (!world.Near(at, 30f, staticOnly: true, _near)) return false;
        float bestScore = -1f;
        foreach (var e in _near)
        {
            if (!AcousticRegistry.IsCarriageway(e.Material)) continue;
            var candidate = new LaneGuide.Road(e.Position, e.Size, e.Rotation);
            if (!LaneGuide.Locate(candidate, at, forward, out _)) continue;
            string n = e.Name ?? "";
            bool isJunction = IsJunction(e.Size, n);
            float score = (isJunction ? 2f : 0f)
                        + MathF.Abs(Vector3.Dot(candidate.Axes().Along, forward));
            if (score > bestScore)
            {
                bestScore = score; road = candidate; id = e.Id; junction = isJunction;
                name = isJunction ? "" : Clean(n);
            }
        }
        return id != int.MinValue;
    }

    /// <summary>A junction is a square of road named as one ("Central Street and Main Street junction"),
    /// or that nobody named at all: the box where two carriageways meet.</summary>
    private static bool IsJunction(Vector3 size, string name)
        => (string.IsNullOrWhiteSpace(name) || name == "Road" || name.EndsWith(" junction", StringComparison.OrdinalIgnoreCase))
        && MathF.Abs(size.X - size.Z) < 0.2f * MathF.Max(size.X, size.Z);

    private static string Clean(string n)
    {
        if (string.IsNullOrWhiteSpace(n) || n == "Road") return "the road";
        return n.EndsWith(" carriageway", StringComparison.OrdinalIgnoreCase) ? n[..^" carriageway".Length] : n;
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────

    /// <summary>The middle of the lane to aim for, across the road.</summary>
    private static float LaneCentreFor(LaneGuide.Position p, float laneWidth, float mySide)
    {
        if (!p.TwoWay)
        {
            float from = -p.Width * 0.5f;
            int idx = (int)Math.Clamp(MathF.Floor((p.Across - from) / laneWidth), 0, p.Lanes - 1);
            return from + (idx + 0.5f) * laneWidth;
        }
        int perSide = p.Lanes / 2;
        float onMySide = p.Across * mySide;                                  // + = on my side
        int lane = (int)Math.Clamp(MathF.Floor(MathF.Max(0f, onMySide) / laneWidth), 0, perSide - 1);
        return mySide * (lane + 0.5f) * laneWidth;
    }

    private static Vector3 Flat(Vector3 v)
    {
        v.Y = 0f;
        return v.LengthSquared() < 1e-6f ? Vector3.UnitZ : Vector3.Normalize(v);
    }

    internal static string Compass(Vector3 f)
    {
        float deg = MathF.Atan2(f.X, f.Z) * 180f / MathF.PI;
        if (deg < 0) deg += 360f;
        // Exactly between two points, the cardinal, as it always was.
        return CompassWords.Of(deg, 8);
    }

    private string SpeedWords(float speed) => speed < 0.5f ? "stopped" : UnitWords.Speed(speed, Units);

    /// <summary>A distance as the driver's aids have always rounded it, in the player's units: to five
    /// metres, which is what the words before Metric's own formatter did.</summary>
    private string DistanceWords(float metres) => UnitWords.Distance(Round(metres), Units);

    private static int Round(float metres) => (int)(MathF.Round(metres / 5f) * 5f);

    /// <summary>Once a second, what the driver was doing — so a drive can be read back afterwards.</summary>
    private void Trace(Vector3 at, Vector3 forward, float speed, string road, float across, int lane, float gapLeft, float gapRight)
    {
        if (_now < _nextTrace) return;
        _nextTrace = _now + 1.0;
        Log.Information("[DRIVE] at ({X:F1}, {Z:F1}) heading {H} {Kmh:F0} km/h on {Road} across {A:F1} lane {L} gaps L {GL:F1} R {GR:F1}",
                        at.X, at.Z, Compass(forward), speed * 3.6f, road, across, lane,
                        gapLeft == float.MaxValue ? -99f : gapLeft, gapRight == float.MaxValue ? -99f : gapRight);
    }
}
