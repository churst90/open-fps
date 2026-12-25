using System.Globalization;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using OpenFPS.Astronomy;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Sound;

namespace OpenFPS.Client.Core;

/// <summary>
/// The pictures' side of the client, beside <see cref="ClientAudioSystem"/> (docs/GRAPHICS.md section 4). The head
/// owns the window and its <see cref="Renderer"/>; this publishes what the camera sees once a tick, and the render
/// thread reads the latest before each frame. Off, no renderer is attached and a tick costs one null check.
/// </summary>
public sealed class ClientGraphicsSystem
{
    /// <summary>How far from the eye a moving thing is drawn, metres: past it, a person is under a pixel.</summary>
    public const float BodyRangeMetres = 400f;

    private readonly LocalPlayerState _state;
    private Renderer? _renderer;
    // The lab's stand-in for a renderer: there is no scene, and a published frame counts as drawn at once.
    private volatile bool _cpuDrawing;
    // The pictures' tick runs on a thread of its own: the game loop publishes the newest handoff and goes on. The
    // handoff is swapped whole with Volatile and the worker always takes the newest, so work never queues and the
    // pictures are a game-loop tick behind at most; the render thread still reads a frame published in one write.
    private sealed record Handoff(WorldSnapshot? Snapshot, Pose View, int OwnId, double Now, WindAir? Wind, double WorldSeconds);
    private Handoff? _handoff;
    private long _handoffVersion;
    private long _handoffDone;
    private readonly AutoResetEvent _picturesWake = new(false);
    private readonly object _picturesStart = new();
    private Thread? _pictures;
    private WorldPicture _picture = new();
    private int _textureFailuresLogged;
    private Pose? _pose;
    private Frame? _frame;
    // Set by the render thread when it has drawn the last frame published: the game loop spins faster than frames
    // are drawn, and a frame nobody draws is not worth making.
    // The frame the render thread last finished placing: the next is filled only once it has caught up, and in the
    // lists the frame before last used, which it no longer reads.
    private Frame? _drawnFrame;
    private readonly Filled[] _filled = { new(), new() };
    private int _filling;
    private readonly Dictionary<(Vector3 Size, string Material), MeshAsset> _boxes = new();
    private readonly Dictionary<Vector3, MeshAsset> _people = new();

    /// <summary>People's bodies, made from their ids (stage 7); null draws everyone as a stand-in figure.</summary>
    public Crowd? People { get; init; } = new() { Runner = work => OpenFPS.Native.Platform.BackgroundPriority.RunOnPool("People", work), LevelBuild = () => PeopleLevels.Levels };

    /// <summary>
    /// Where each person is in its stride, from the same <see cref="StrideAccumulator"/> that times their heard
    /// footsteps (docs/GRAPHICS.md, stage 7 step 2); null draws everyone standing. The game loop sets it to
    /// <see cref="OtherBodies.WalkOf"/>; a test may give its own.
    /// </summary>
    public Func<int, OtherBodies.Walk?>? Walks { get; set; }
    // Whether each vehicle preset is painted in the popular colours.
    private readonly Dictionary<string, bool> _painted = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Preset, string Body, string Make, string Livery), MeasuredBody.Built?> _measured = new();
    private readonly Dictionary<(string Preset, string Body, string Make, string Livery), Task<MeasuredBody.Built?>> _importing = new();
    // Each trailer preset's body by livery: ids sharing a livery share the mesh (docs/TRAILER.md section 5).
    private readonly Dictionary<(string Preset, string Livery), TrailerBody.Built> _trailers = new();
    // Per geometry, its cabin-trimmed variants keyed by palette and finishes; they share the geometry's mesh and
    // ready meshes, so an id's trim only changes the coats and surface names.
    private readonly ConditionalWeakTable<MeasuredBody.Built, Dictionary<string, MeasuredBody.Built>> _trimmed = new();
    // Each vehicle kind's wheels, and the angle each drawn wheel has been carried through between states.
    private readonly Dictionary<VehicleProfile, VehicleWheels.Fit[]> _fits = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<int, Turning> _turning = new();
    /// <summary>Each vehicle's indicator as last seen, and when it came on: its lamps flash from then.</summary>
    private readonly Dictionary<int, (int Side, double Since)> _indicating = new();

    // The vehicles' lamps, bars and doors (stage 6 steps 4 to 7): each preset's fittings, whether lamps are wanted, the
    // vehicles whose beams and bars are drawn, the doors heard opening (queued by whichever thread hears them, taken by
    // the game loop) and, on the render thread, the light each vehicle's beam or flash has.
    private readonly Dictionary<string, CarFittings.Fit> _fittings = new(StringComparer.Ordinal);
    private readonly HashSet<int> _beamsDrawn = new(), _barsDrawn = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<DoorHeard> _doorsHeard = new();
    private readonly Dictionary<int, List<DoorHeard>> _doorsOpen = new();
    private readonly Dictionary<long, int> _carLights = new();
    // Between the game loop's frames the bodies, their lights and the camera slide (render thread).
    private readonly Glide _glide = new();
    private readonly List<CarLights.Light> _shownLights = new();

    /// <summary>Whether vehicles have their lamps on (<see cref="LampsWanted"/>): set each tick from the hour and the
    /// weather, and by hand for a picture.</summary>
    public bool LampsOn { get; set; }

    /// <summary>Bodies the lab forces for some entity ids (the picture's <c>park=PRESET:BODY[:MAKE]</c>), overriding
    /// the body the id would pick.</summary>
    public IReadOnlyDictionary<int, string>? ForcedBodies { get; init; }

    /// <summary>Makes the lab forces for some entity ids (the picture's <c>park=PRESET:BODY:MAKE</c>), overriding the
    /// make the id would pick.</summary>
    public IReadOnlyDictionary<int, string>? ForcedMakes { get; init; }

    // A car door heard opening: the vehicle, where its latch was, when it opened and how long until it shut.
    private readonly record struct DoorHeard(int Car, Vector3 Latch, double At, double CloseAfter);

    // The rubber sliding wheels have laid (stage 5 step 4): laid on the game loop as the vehicles are gathered, and
    // taken by the render thread into a ring of quads, the newest over the oldest. The ring is made at the first
    // mark, and again when the marks are cleared; its wear clock runs with the game's days.
    private readonly TyreMarks _marks = new();
    private readonly List<TyreMarks.Quad> _marking = new();
    private int _marksMade = -1;
    private int _marksNext;
    private double _woreAt = double.NaN;

    // The fires (stage 5 step 5): every one the world's entities carry, gathered off the render thread when they
    // change, burnt on the game loop for each frame drawn at the point of its life the shared clock gives, and drawn
    // by the render thread, which keeps a light for each fire's glow and moves the flames on its own clock.
    private List<FireFlames.Placed>? _fires;
    private (long Version, int Count) _firesOf = (-1, -1);
    private volatile bool _firesWorking;
    private FireFlames.Frame? _fireFrame;
    private FireFlames.Frame? _appliedFires;
    private FireDrawing _fireDrawing = new();
    // Why the fires were last refused, said once until they are drawn again: every new fire frame is refused alike.
    private string? _fireRefusal;
    // The render scale the scene draws at; NaN until the first frame sets it.
    private float _appliedScale = float.NaN;
    // Whether the scene draws the eye's glare; null until the first frame sets it.
    private bool? _appliedGlare;
    // The quality whose sun shadows and ambient occlusion the scene has; null until the first frame sets them.
    private PictureQuality? _appliedQuality;
    // The light terms the scene was last drawn without (/lights), and whether the sky was taken out for it.
    private LightParts _appliedWithout;
    private bool _skyTakenOut, _firesStale;
    private readonly Stopwatch _fireClock = Stopwatch.StartNew();

    private sealed class Turning
    {
        public double[] Angle = Array.Empty<double>();
        public double LastAt = double.NaN;
    }

    // The world's clock as the server last sent it, and the rate the last two samples show. The hour is local solar
    // time, and at the default a game minute passes a real second, so between updates the sun is carried forward at
    // that rate instead of stepping a few times a second (docs/GRAPHICS.md 7.1, stage 3). One immutable record,
    // written by the game loop and read by the pictures' thread.
    private sealed record TimeBase(float Hour, int Day, double At, double Rate);
    private SkyLight? _light;
    private TimeBase? _timeBase;

    // The clear sky's cube map and harmonics are made off the render thread, a few times a second at most, and
    // handed over finished (docs/GRAPHICS.md 7.1, stage 3 step 2).
    private ClearSky.Cube? _sky;
    private ClearSky.Cube? _appliedSky;
    // Unknown (NaN) until sent, so a scene's first frame always sends it: internal for the tests that it is.
    internal Vector3 AppliedHidden = Unknown;
    private static readonly Vector3 Unknown = new(float.NaN);
    private Vector3 _skySunTo;
    private volatile bool _skyWorking;
    // The town's glow in its sky, found with the sky map from the lamps lit round the eye, and the glow the cube has.
    private ClearSky.Glow? _skyGlow, _skyGlowMade;
    private bool _fallbackSky;

    // The eye's exposure, in EV100, as the incident meter reads and adaptation moves it (step 4). The game loop
    // adapts it; the render thread only sets it on the camera.
    private double _exposureEv = double.NaN, _exposureAt = double.NaN;
    private float _exposure = float.NaN;
    // The eye's chromatic adaptation and its rod share in low light: moved with the exposure, sent when they change.
    private readonly WhiteBalance.Adaptation _adapted = new();
    private readonly NightColour.Adaptation _night = new();
    private float[]? _white, _whiteApplied;
    private double _nightColour;
    private float _nightStep, _nightApplied;

    // The share of the sky the camera sees (step 5), by rays over the world off the render thread, kept while the
    // eye stays within a metre and the world unchanged.
    private Photometer.Sight _sight = Photometer.Sight.Open;
    private volatile bool _skyViewWorking;
    private TriangleWorld? _skyViewWorld;
    // How much of the sky each place round the eye sees (SkyMap), built off the render thread; the render thread
    // uploads a finished one.
    private SkyCells? _skyMap;
    private SkyCells? _appliedSkyMap;
    private volatile bool _skyMapWorking;
    private TriangleWorld? _skyMapWorld;
    private Vector3 _skyMapAt = new(float.NaN);
    private Vector3 _skyMapSun = Vector3.UnitY;
    private double _skyMapTime = double.NegativeInfinity;
    // How many lamps were lit when it was built, and when that was last counted: a street's lamps coming on at dusk
    // change what the floors under cover throw up.
    private int _skyMapLampsOn = -1;
    private double _skyMapLampsCounted = double.NegativeInfinity;
    private Vector3 _skyViewAt, _skyViewForward;
    private double _skyViewTime = double.NegativeInfinity;

    // The lamps (step 6): every one the world's entities carry, gathered off the render thread when the world's
    // entities change, and the few drawn from where the eye is, chosen there too a few times a second. The render
    // thread keeps Filament's spot for each lamp it has drawn, so a choice that keeps a lamp moves nothing.
    private LampField? _lampField;
    // The light the street lights' photocells read, counted every SkyMapLampsSeconds: a lantern's lens glows or goes
    // dark at that cadence, not each frame.
    private double _fittingLux = Sunlight.GroundLux(90.0), _fittingCounted = double.NegativeInfinity;
    private bool _fittingMorning;
    private (long Version, int Count) _lampsOf = (-1, -1);
    private volatile bool _lampsWorking;
    private LampField.Lit _lit = LampField.None;
    // The wind as the last tick had it, which the water is rippled by, and when the ripples were last raised.
    private sealed record Air(WindAir Wind);
    private Air? _air;
    private long _rippledAt;
    private WindAir _rippleWind;
    private readonly WorldPicture.RaiseWaves _raise;
    private volatile bool _litWorking;
    private Vector3 _litAt;
    private double _litTime = double.NegativeInfinity;
    private LampField.Lit? _appliedLit;
    private readonly Dictionary<(int Id, Vector3 At, float Reach, bool Shadow), int> _spots = new();
    // Lamp sets applied, spots made and spots taken away since the start, and what the last log line had of them and
    // of the picture's own counts: what changed in the scene between two lines.
    private long _litApplied, _spotsMade, _spotsRemoved;
    private (long Lit, long Made, long Removed, long Worlds, long Gone, long New, long Built) _loggedCounts;

    // The rain and the dirt on the surfaces (docs/GRAPHICS.md 7.3, stage 5 steps 1 and 6): the roads' puddles and
    // their soiling, made when a map's roads come, the water the server last sent, and the wet map around the eye,
    // built off the render thread when the eye has gone a sixteenth of the way to its edge, the world changed, or the
    // water moved. The render thread uploads a finished map and sets the shaders' globals.
    private PuddleField? _puddles;
    private Soiling? _soiling;
    private Water? _water;
    private Wet? _wet;
    private Wet? _appliedWet;
    private Wetness.Globals? _appliedGlobals;
    private volatile bool _wetWorking;
    private (TriangleWorld? World, Water? Water, PuddleField? Puddles, Soiling? Soiling) _wetOf;
    private Vector3 _wetAt;
    private double _wetTime = double.NegativeInfinity;

    // What is falling (stage 5 step 3): built off the render thread when the weather or the picture's height changes
    // enough to show, from the height the render thread last drew at. The render thread uploads a finished field and
    // moves it each frame, carried by the wind it last heard of.
    private RainFall.Field? _fall;
    private RainFall.Field? _appliedFall;
    // What the rain shader last took for lights: the lit set, the sun or moon, the eye and what was drawn without.
    private LampField.Lit? _rainLit;
    private SkyLight? _rainLight;
    private Vector3 _rainEye;
    private LightParts _rainWithout;
    private LabOmit _rainOmit;
    private bool _rainLightsSet;
    private volatile bool _fallWorking;
    private Precipitation _fallOf;
    private float _fallFocal;
    private int _pictureHeight;
    private long _fallDrawnAt;
    private double _fallSeconds;
    private Vector3 _drift;

    /// <summary>Where the eye is and which way it looks, in the engine's frame.</summary>
    public sealed record Pose(Vector3 Eye, Vector3 Forward);

    /// <summary>What the render thread draws: the world's triangles and the bodies in it, as one tick left them.</summary>
    public sealed record Frame(TriangleWorld? World, IReadOnlyList<WorldPicture.Body> Bodies,
                               IReadOnlyList<CarLights.Light>? CarLights = null, Vector3? Eye = null);

    /// <summary>The water on the roads as one update brought it, and how full a level surface's texture is.</summary>
    public sealed record Water(RoadWater Roads, float Fill);

    /// <summary>A wet map ready to draw, and its cells as the texture takes them.</summary>
    public sealed record Wet(WetMap Map, ushort[] Halves);

    /// <summary>A sky map ready to draw, and its cells as the texture takes them.</summary>
    public sealed record SkyCells(SkyMap Map, ushort[] Halves, ushort[] Colours);

    /// <summary>Degrees the eye turns before what it looks at is measured again: a door's width across the room.</summary>
    public const float SightTurnDegrees = 10f;

    /// <summary>Metres the eye goes before the sky map is built again around it: a sixteenth of its side.</summary>
    public const float SkyMapMoveMetres = SkyMap.DefaultSize * SkyMap.DefaultCellMetres / 16f;

    /// <summary>Metres the eye climbs or falls before the sky map is built again: its covered floors are the eye's.</summary>
    public const float SkyMapFloorMetres = 1.5f;

    /// <summary>Seconds a changed world waits before the sky map is built again.</summary>
    public const double SkyMapWorldSeconds = 5.0;

    /// <summary>Degrees the sun moves before the sky map is built again: the light the openings let in follows it.</summary>
    public const float SkyMapSunDegrees = 3f;

    /// <summary>Seconds between counts of the lamps lit, which builds the sky map again when it changes.</summary>
    public const double SkyMapLampsSeconds = 2.0;

    /// <summary>Metres the eye goes before the wet map is built again around it: a sixteenth of its side.</summary>
    public const float WetMoveMetres = WetMap.DefaultSize * WetMap.DefaultCellMetres / 8f;

    /// <summary>Seconds a changing water level waits before the map is built again: the server sends it each second.</summary>
    public const double WetWaterSeconds = 5.0;

    /// <summary>Runs heavy work off the render thread: a niced thread in the game, in place in a test.</summary>
    public Action<Action> Runner { get; init; } = DefaultRunner;
    private static void DefaultRunner(Action work) => OpenFPS.Native.Platform.BackgroundPriority.RunOnPool("Sky", work);

    /// <summary>
    /// Hands work to <see cref="Runner"/>; on the default pool it is counted under its own name, so the census of the
    /// work pool says which of the sky's requests is the cost (they were all "Sky").
    /// </summary>
    private void Spawn(string name, Action work)
    {
        if (Runner == (Action<Action>)DefaultRunner) OpenFPS.Native.Platform.BackgroundPriority.RunOnPool(name, work);
        else Runner(work);
    }

    /// <summary>The twilight bands' sun heights, from Astronomy's own constants: civil, nautical, astronomical.</summary>
    public static readonly ClearSky.Twilight Bands = new(Sun.CivilAltitude, Sun.NauticalAltitude, Sun.AstronomicalAltitude);

    public ClientGraphicsSystem(LocalPlayerState state)
    {
        _state = state;
        ImportedBodies.Warm();
        _raise = (fetch, depth, trains) => Ripples(_rippleWind, fetch, depth, trains);
    }

    /// <summary>Ripples are raised again at most this often, s: the server's wind changes over a second.</summary>
    public const double RippleSeconds = 0.1;

    /// <summary>
    /// The trains of ripples <paramref name="wind"/> raises on water <paramref name="depthMetres"/> deep over
    /// <paramref name="fetchMetres"/> (<see cref="WindRipples"/>), in the engine's frame: x east and z north.
    /// </summary>
    public static void Ripples(WindAir wind, float fetchMetres, float depthMetres, Span<Vector4> trains)
    {
        Span<WindRipples.Wave> waves = stackalloc WindRipples.Wave[WindRipples.Count];
        WindRipples.Raise(wind.Speed, wind.East, wind.North, fetchMetres, depthMetres, waves);
        for (int i = 0; i < waves.Length && i < trains.Length; i++)
        {
            var w = waves[i];
            trains[i] = new Vector4(w.Wavenumber * w.East, w.Wavenumber * w.North, w.Amplitude, w.Omega);
        }
    }

    /// <summary>Raises <paramref name="wind"/>'s ripples on every body of water <paramref name="picture"/> draws.</summary>
    public static void Ripple(Scene scene, WorldPicture picture, WindAir wind)
        => picture.Ripple(scene, new Vector2(wind.East, wind.North),
                          (fetch, depth, trains) => Ripples(wind, fetch, depth, trains));

    /// <summary>Whether a renderer (or the lab's CPU stand-in) is drawing for this session.</summary>
    public bool Attached => _renderer != null || _cpuDrawing;

    /// <summary>Starts following the player in a head's renderer. On the head's thread.</summary>
    public void Attach(Renderer renderer)
    {
        Publish();
        ResetPictureState();
        renderer.EveryFrame = Draw;
        _renderer = renderer;
    }

    /// <summary>
    /// The pictures without a renderer: every frame is taken as drawn the moment it is published, so the per-tick CPU
    /// work a drawing renderer makes the client do is done (the busy street's graphics=cpu). The height is the picture
    /// a 720-high window would have had, for the rain field.
    /// </summary>
    public void AttachCpu(int pictureHeight = 720)
    {
        Publish();
        ResetPictureState();
        _pictureHeight = pictureHeight;
        _cpuDrawing = true;
    }

    // A new renderer has a new scene: nothing drawn in an old one is in it.
    private void ResetPictureState()
    {
        _picture = new WorldPicture { Textures = new SurfaceTextures(), Runner = work => OpenFPS.Native.Platform.BackgroundPriority.RunOnPool("Pictures", work) };
        _textureFailuresLogged = 0;
        _appliedSky = null;
        // Nothing about the new scene's hidden light is taken on trust: one started a midnight join with the town lit
        // as by day, every open face white, though the client had sent it nothing (12-13). The first frame sends it.
        AppliedHidden = Unknown;
        _fallbackSky = false;
        _appliedLit = null;
        _appliedSkyMap = null;
        _spots.Clear();
        _carLights.Clear();
        _glide.Reset();
        // The counts start again with the picture's.
        _litApplied = _spotsMade = _spotsRemoved = 0;
        _loggedCounts = default;
        _appliedWet = null;
        _appliedGlobals = null;
        _appliedFall = null;
        _marksMade = -1;
        _fireDrawing = new FireDrawing();
        _appliedFires = null;
        _fireRefusal = null;
        _appliedScale = float.NaN;
        _appliedGlare = null;
        _appliedQuality = null;
        // Until a renderer says how high its picture is, no rain field is built.
        _pictureHeight = 0;
        _appliedWithout = LightParts.None;
        _nightApplied = 0f;
        _skyTakenOut = false;
        _firesStale = false;
    }

    /// <summary>Stops publishing; the head disposes the renderer.</summary>
    public void Detach()
    {
        if (_renderer != null) _renderer.EveryFrame = null;
        _renderer = null;
        _cpuDrawing = false;
    }

    /// <summary>
    /// The game loop's tick: the camera at the ears, turned as the listener is. With the audio camera up
    /// (docs/OPEN_WORLD.md 7.1) the ears are there, and so is the picture. With a snapshot, the world and
    /// everyone in it but <paramref name="ownId"/>, once for each frame drawn. With <paramref name="wind"/>, the water
    /// is rippled by it and the fires lean and smoke in it. With <paramref name="worldSeconds"/> (the shared clock's,
    /// <see cref="WindField.Now"/>), each fire burns at the point of its life the sound does.
    ///
    /// <para>The loop only poses the camera and hands the tick over: the fill, the fire frame, the light, the
    /// exposure and the requests run on the pictures' thread (<see cref="DoWork"/>), so no frame of them is time
    /// the loop's sounds and input wait for.</para>
    /// </summary>
    public void Update(Pose? audioCamera = null, WorldSnapshot? snapshot = null, int ownId = -1,
                       double nowSeconds = double.NaN, WindAir? wind = null, double worldSeconds = double.NaN)
    {
        if (!Attached) return;
        EnsurePictures();
        double now = double.IsNaN(nowSeconds) ? NowSeconds() : nowSeconds;
        // The camera is the player's head: publishing it here keeps the view from lagging a handoff behind.
        Publish(audioCamera);
        Volatile.Write(ref _handoff, new Handoff(snapshot, Current!, ownId, now, wind, worldSeconds));
        Interlocked.Increment(ref _handoffVersion);
        _picturesWake.Set();
    }

    /// <summary>Starts the pictures' thread on the first tick with a head attached; a system used only for BodiesOf starts none.</summary>
    private void EnsurePictures()
    {
        if (_pictures != null) return;
        lock (_picturesStart)
        {
            if (_pictures != null) return;
            _pictures = new Thread(PicturesLoop) { IsBackground = true, Name = "Pictures" };
            _pictures.Start();
        }
    }

    private void PicturesLoop()
    {
        while (true)
        {
            _picturesWake.WaitOne();
            // The newest handoff is the one to do: a tick that arrived while the last was being done supersedes it.
            while (true)
            {
                long version = Volatile.Read(ref _handoffVersion);
                if (Interlocked.Read(ref _handoffDone) >= version) break;
                if (Volatile.Read(ref _handoff) is not { } handoff) break;
                try { DoWork(handoff); }
                catch (Exception ex) { Serilog.Log.Error(ex, "Pictures: a tick failed."); }
                Interlocked.Exchange(ref _handoffDone, version);
            }
        }
    }

    /// <summary>Whether the pictures have done the latest published tick; waits for them in tests and the lab.</summary>
    internal bool PicturesIdleForTest(int timeoutMs = 5000)
    {
        var spin = new SpinWait();
        long until = System.Environment.TickCount64 + timeoutMs;
        while (System.Environment.TickCount64 < until)
        {
            if (Interlocked.Read(ref _handoffDone) >= Interlocked.Read(ref _handoffVersion)) return true;
            spin.SpinOnce();
        }
        return Interlocked.Read(ref _handoffDone) >= Interlocked.Read(ref _handoffVersion);
    }

    /// <summary>The pictures' side of a tick: light, exposure, the fill and the fire frame, and the requests.</summary>
    private void DoWork(in Handoff h)
    {
        if (!Attached) return;
        using var probe = PerfProbe.Measure("pictures.work");
        if (h.Wind is { } air) Volatile.Write(ref _air, new Air(air));
        double now = h.Now;
        var (hour, day) = EffectiveHour(now);
        var light = LightAt(hour, day);
        Volatile.Write(ref _light, light);
        if (double.IsFinite(_woreAt) && now > _woreAt)
            _marks.Advance((now - _woreAt) * (Volatile.Read(ref _timeBase)?.Rate ?? 0.0) / 24.0,
                           Volatile.Read(ref _water)?.Roads.RainMmPerHour ?? 0f);
        _woreAt = now;
        RequestSky(light);
        UpdateExposure(light, now);
        var snapshot = h.Snapshot;
        if (snapshot != null && ReferenceEquals(Volatile.Read(ref _drawnFrame), Volatile.Read(ref _frame)))
        {
            LampsOn = LampsWanted(light, snapshot.Falling);
            if (now - _fittingCounted >= SkyMapLampsSeconds)
            {
                _fittingCounted = now;
                FittingLight(AmbientLux(light), hour < 12f);
            }
            var into = _filled[_filling ^= 1];
            Fill(snapshot, h.OwnId, h.View.Eye, h.View.Forward, now, into);
            var made = new Frame(snapshot.Geometry, into.Bodies, into.Lights, h.View.Eye);
            Volatile.Write(ref _frame, made);
            // Without a renderer nothing draws the frame: the lab's CPU stand-in takes it as drawn now.
            if (_cpuDrawing) Volatile.Write(ref _drawnFrame, made);
            if (Volatile.Read(ref _fires) is { Count: > 0 } fires && double.IsFinite(h.WorldSeconds))
                Volatile.Write(ref _fireFrame, FireFlames.Build(fires, snapshot, h.View.Eye, h.WorldSeconds,
                                                                Volatile.Read(ref _air)?.Wind ?? default));
            else if (Volatile.Read(ref _fireFrame) != null)
                Volatile.Write(ref _fireFrame, null);
        }
        if (snapshot != null)
        {
            RequestLamps(snapshot);
            RequestFires(snapshot);
            RequestFall(snapshot.Falling);
        }
        var viewer = h.View;
        var world = Volatile.Read(ref _frame)?.World;
        RequestSkyView(world, viewer, light, now);
        RequestSkyMap(world, viewer.Eye, light, hour, now);
        RequestLit(world, viewer, light, hour, now);
        RequestWet(world, viewer.Eye, now);
    }

    /// <summary>
    /// The roads whose puddles the wet surfaces show and whose traffic soils them, and the walks that wear the grass, as
    /// a map's road data brings them; null when a map has none or a new one is loading. Made off the game loop.
    /// </summary>
    public void SetRoads(RoadMapData? roads)
    {
        // A new map keeps none of the last one's marks.
        _marks.Clear();
        if (roads == null) { Volatile.Write(ref _puddles, null); Volatile.Write(ref _soiling, null); return; }
        Spawn("Sky roads", () =>
        {
            try
            {
                Volatile.Write(ref _puddles, new PuddleField(roads.Roads.Select(r => r.ToCarriageway()).ToList()));
                Volatile.Write(ref _soiling, SoilingOf(roads));
            }
            catch (Exception) { }
        });
    }

    /// <summary>The dirt a map's roads and walks lay: traffic on every road, and the walks worn into the grass.</summary>
    public static Soiling SoilingOf(RoadMapData roads)
        => new(roads.Roads.Where(r => r.Centreline.Count >= 2).Select(r => new Soiling.Line(r.Centreline, r.WidthMetres)).ToList(),
               roads.Walks.Select(w => new Soiling.Line(new[] { w.Start, w.End }, 0f)).ToList());

    /// <summary>The water on the roads as the server last sent it (<c>WorldStateUpdate.RoadWater</c>).</summary>
    public void SetWater(float[]? roadWater)
    {
        var roads = new RoadWater();
        roads.Load(roadWater);
        Volatile.Write(ref _water, new Water(roads, TextureFill(roads)));
    }

    /// <summary>How full a level asphalt surface's texture is, 0..1: what every open level surface is drawn with.</summary>
    public static float TextureFill(RoadWater water)
    {
        byte asphalt = RoadSurfaces.IndexOf(RoadSurfaces.Default);
        float holds = RoadGripLaw.HoldsMm(asphalt);
        return holds > 0f ? Math.Clamp(water.TextureMm(asphalt) / holds, 0f, 1f) : 0f;
    }

    /// <summary>
    /// The water standing over a surface's texture at <paramref name="p"/>, mm: a road's sheet, gutter and puddles,
    /// on the surfaces the road water knows, and none on any other.
    /// </summary>
    public static float StandingMm(PuddleField? puddles, RoadWater water, Vector3 p, string material)
    {
        byte surface = RoadSurfaces.IndexOf(material);
        if (surface == RoadSurfaces.Unknown) return 0f;
        float all = puddles?.WaterAt(water, p, surface) ?? water.WaterMm(surface, 2f, float.PositiveInfinity, 0f);
        return MathF.Max(0f, all - RoadGripLaw.HoldsMm(surface));
    }

    /// <summary>
    /// Builds what is falling on a niced thread when the weather has changed by <see cref="RainFall.Alike"/>'s
    /// measure or the picture's height by a tenth, once the render thread has drawn a frame to say how high it is.
    /// </summary>
    private void RequestFall(Precipitation falling)
    {
        if (_fallWorking) return;
        int height = Volatile.Read(ref _pictureHeight);
        if (height <= 0) return;
        float focal = RainFall.FocalPixels(height);
        if (Volatile.Read(ref _fall) != null && RainFall.Alike(falling, _fallOf)
            && MathF.Abs(focal - _fallFocal) <= 0.1f * _fallFocal) return;
        _fallWorking = true;
        _fallOf = falling;
        _fallFocal = focal;
        Spawn("Sky fall", () =>
        {
            try { Volatile.Write(ref _fall, RainFall.Build(falling, focal)); }
            catch (Exception) { }
            finally { _fallWorking = false; }
        });
    }

    /// <summary>
    /// Builds the wet map on a niced thread when the eye has gone <see cref="WetMoveMetres"/>, the world or the roads
    /// changed, or the water changed and <see cref="WetWaterSeconds"/> have passed. It is built dry too, for the dirt;
    /// dry, the water no longer moves it.
    /// </summary>
    private void RequestWet(TriangleWorld? world, Vector3 eye, double now)
    {
        if (_wetWorking || world == null) return;
        var water = Volatile.Read(ref _water);
        if (water != null && water.Fill <= 0f && water.Roads.PuddleFill <= 0f) water = null;
        var puddles = Volatile.Read(ref _puddles);
        var soiling = Volatile.Read(ref _soiling) ?? Soiling.None;
        bool moved = Vector3.DistanceSquared(eye, _wetAt) >= WetMoveMetres * WetMoveMetres;
        bool remade = !ReferenceEquals(world, _wetOf.World) || !ReferenceEquals(puddles, _wetOf.Puddles)
                      || !ReferenceEquals(soiling, _wetOf.Soiling);
        bool risen = !ReferenceEquals(water, _wetOf.Water) && now - _wetTime >= WetWaterSeconds;
        if (Volatile.Read(ref _wet) != null && !moved && !remade && !risen) return;
        _wetWorking = true;
        _wetOf = (world, water, puddles, soiling);
        _wetAt = eye;
        _wetTime = now;
        Spawn("Sky wet", () =>
        {
            try
            {
                var map = WetMap.Build(world, eye,
                                       water == null ? null : (p, material) => StandingMm(puddles, water.Roads, p, material),
                                       soiling);
                Volatile.Write(ref _wet, new Wet(map, map.Halves()));
            }
            catch (Exception) { }
            finally { _wetWorking = false; }
        });
    }

    /// <summary>
    /// Gathers the world's lamps on a niced thread when its entities have changed: a new geometry version or a
    /// different count, as tiles stream in and out.
    /// </summary>
    private void RequestLamps(WorldSnapshot snapshot)
    {
        var of = (snapshot.GeometryVersion, snapshot.Entities.Count);
        if (_lampsWorking || of == _lampsOf) return;
        _lampsWorking = true;
        _lampsOf = of;
        Spawn("Sky lamps", () =>
        {
            try
            {
                Volatile.Write(ref _lampField, LampsOf(snapshot));
                _litTime = double.NegativeInfinity;
            }
            catch (Exception) { }
            finally { _lampsWorking = false; }
        });
    }

    /// <summary>Gathers the world's fires on a niced thread when its entities have changed, as the lamps are.</summary>
    private void RequestFires(WorldSnapshot snapshot)
    {
        var of = (snapshot.GeometryVersion, snapshot.Entities.Count);
        if (_firesWorking || of == _firesOf) return;
        _firesWorking = true;
        _firesOf = of;
        Spawn("Sky fires", () =>
        {
            try { Volatile.Write(ref _fires, FireFlames.Gather(snapshot)); }
            catch (Exception) { }
            finally { _firesWorking = false; }
        });
    }

    /// <summary>The lamps a snapshot's entities carry, keyed by their prefab (<see cref="Lamps"/>).</summary>
    public static LampField LampsOf(WorldSnapshot snapshot)
    {
        var fixtures = new List<LampField.Fixture>();
        bool building = false;
        foreach (var s in snapshot.Entities.Values)
        {
            if (s.Definition is not { } def || !Lamps.IsLamp(def.Identity.PrefabId)) continue;
            if (Lamps.InstallationOf(def.Identity.PrefabId) is { } installation)
            {
                if ((Omit & LabOmit.GarageLamps) != 0 && installation.PrefabId == "lights_parking") continue;
                if ((Omit & LabOmit.BuildingLamps) != 0 && installation.PrefabId != "lights_parking") continue;
                if (installation.PrefabId != "lights_parking") building = true;
            }
            fixtures.Add(new LampField.Fixture(s.Id, def.Identity.PrefabId, s.Transform.Position, s.Transform.Rotation,
                                               def.Collider.Size));
        }
        var cells = snapshot.AcousticMap?.RoomCells;
        var reach = building ? ReachOf(snapshot, fixtures, cells) : null;
        return LampField.From(fixtures, reach, cells);
    }

    private readonly record struct RoomOpening(LampReach.Opening Frame, Vector3 Centre, Quaternion Turn, Vector3 Size, bool Glass);

    /// <summary>Each building lamp fixture's room box, and every door, glass panel, portal and flood opening touching it.</summary>
    private static LampReach ReachOf(WorldSnapshot snapshot, IReadOnlyList<LampField.Fixture> fixtures, RoomCells? cells)
    {
        var sources = new List<RoomOpening>();
        var flooded = new HashSet<int>();
        if (cells != null)
            foreach (var f in cells.Openings)
            {
                if (f.Opening > 0) flooded.Add(f.Opening);
                sources.Add(new(FrameOpening(f.Centre, f.Rotation, f.Size), f.Centre, f.Rotation, f.Size, false));
            }
        foreach (var s in snapshot.Entities.Values)
        {
            if (s.Definition is not { } def) continue;
            if (EntityAcoustics.IsDoorLeaf(def))
            {
                var centre = def.Portal.OpeningRotation != default ? def.Portal.OpeningCentre : s.Transform.Position;
                var turn = def.Portal.OpeningRotation != default ? def.Portal.OpeningRotation : s.Transform.Rotation;
                sources.Add(new(FrameOpening(centre, turn, def.Collider.Size), centre, turn, def.Collider.Size, false));
            }
            else if (def.Portal.ApertureSize > 0f)
            {
                if (flooded.Contains(def.EntityId)) continue;
                sources.Add(new(FrameOpening(s.Transform.Position, s.Transform.Rotation, def.Collider.Size),
                                s.Transform.Position, s.Transform.Rotation, def.Collider.Size, false));
            }
            else if (AcousticRegistry.IsGlass(def.Material.Material))
            {
                sources.Add(new(GlassOpening(s.Transform.Position, s.Transform.Rotation, def.Collider.Size),
                                s.Transform.Position, s.Transform.Rotation, def.Collider.Size, true));
            }
        }
        const float margin = 0.6f;
        var rooms = new List<(int, LampReach.Room)>();
        foreach (var f in fixtures)
        {
            if (Lamps.InstallationOf(f.PrefabId) is not { } installation || installation.PrefabId == "lights_parking") continue;
            int sourceRoom = cells != null && cells.TryRoomAt(f.At, out int roomId) ? roomId : 0;
            var room = new LampReach.Room(f.At, f.Turn, f.Size) { SourceRoom = sourceRoom };
            foreach (var source in sources)
            {
                bool touches = source.Glass ? BoxTouches(room, source.Centre, source.Turn, source.Size, margin)
                                            : room.Near(source.Centre, margin);
                if (touches) room.Add(source.Frame);
            }
            rooms.Add((f.Id, room));
        }
        return LampReach.From(rooms);
    }

    private static LampReach.Opening FrameOpening(Vector3 centre, Quaternion turn, Vector3 size)
    {
        var q = turn.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(turn);
        return new(centre, Vector3.Normalize(Vector3.Transform(Vector3.UnitX, q)),
                   Vector3.Normalize(Vector3.Transform(Vector3.UnitY, q)), MathF.Abs(size.X) * 0.5f, MathF.Abs(size.Y) * 0.5f);
    }

    private static LampReach.Opening GlassOpening(Vector3 centre, Quaternion turn, Vector3 size)
    {
        var q = turn.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(turn);
        int thin = 0, a = 1, b = 2;
        if (MathF.Abs(size[a]) < MathF.Abs(size[thin])) (thin, a) = (a, thin);
        if (MathF.Abs(size[b]) < MathF.Abs(size[thin])) (thin, b) = (b, thin);
        static Vector3 Axis(int i) => i == 0 ? Vector3.UnitX : i == 1 ? Vector3.UnitY : Vector3.UnitZ;
        return new(centre, Vector3.Normalize(Vector3.Transform(Axis(a), q)), Vector3.Normalize(Vector3.Transform(Axis(b), q)),
                   MathF.Abs(size[a]) * 0.5f, MathF.Abs(size[b]) * 0.5f);
    }

    private static bool BoxTouches(LampReach.Room room, Vector3 centre, Quaternion turn, Vector3 size, float margin)
    {
        var q = turn.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(turn);
        var half = Vector3.Abs(size) * 0.5f;
        var inv = Quaternion.Conjugate(room.Turn);
        var limit = room.Size * 0.5f + new Vector3(margin);
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue,
              minZ = float.MaxValue, maxZ = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? -half.X : half.X, (i & 2) == 0 ? -half.Y : half.Y, (i & 4) == 0 ? -half.Z : half.Z);
            var p = Vector3.Transform(centre + Vector3.Transform(corner, q) - room.Centre, inv);
            minX = MathF.Min(minX, p.X); maxX = MathF.Max(maxX, p.X);
            minY = MathF.Min(minY, p.Y); maxY = MathF.Max(maxY, p.Y);
            minZ = MathF.Min(minZ, p.Z); maxZ = MathF.Max(maxZ, p.Z);
        }
        return minX <= limit.X && maxX >= -limit.X && minY <= limit.Y && maxY >= -limit.Y
            && minZ <= limit.Z && maxZ >= -limit.Z;
    }

    /// <summary>
    /// Chooses the lamps to draw on a niced thread when the eye has moved half a metre or a quarter second has passed:
    /// photocells change over minutes, and a lamp chosen late by that is not seen.
    /// </summary>
    private void RequestLit(TriangleWorld? world, Pose viewer, SkyLight light, float hour, double now)
    {
        if (_litWorking || Volatile.Read(ref _lampField) is not { } field) return;
        var eye = viewer.Eye;
        if (Vector3.DistanceSquared(eye, _litAt) < 0.25f && now - _litTime < 0.25) return;
        _litWorking = true;
        _litAt = eye;
        _litTime = now;
        double ambient = AmbientLux(light);
        bool morning = hour < 12f;
        Spawn("Sky lit", () =>
        {
            try
            {
                var lit = field.Choose(eye, ambient, morning, world);
                Volatile.Write(ref _lit, lit);
                if (now - _litLogged >= LitLogSeconds)
                {
                    _litLogged = now;
                    LogLights(lit, viewer, hour, ambient);
                }
            }
            catch (Exception) { }
            finally { _litWorking = false; }
        });
    }

    /// <summary>How often the lights drawn are written to the log, seconds.</summary>
    private const double LitLogSeconds = 10.0;
    private double _litLogged = double.NegativeInfinity;

    // The lights drawn and where from, so a picture gone wrong can be drawn again in the lab from the time it was seen.
    private void LogLights(LampField.Lit lit, Pose viewer, float hour, double ambient)
    {
        var glows = Volatile.Read(ref _fireFrame)?.Glows ?? Array.Empty<FireFlames.Glow>();
        double reach = lit.Lamps.Count == 0 ? 0.0 : lit.Lamps.Max(l => l.FalloffMetres);
        double fireReach = glows.Length == 0 ? 0.0 : glows.Max(g => (double)g.FalloffMetres);
        var e = viewer.Eye;
        var f = Vector3.Normalize(viewer.Forward);
        // As the picture instrument takes them: heading clockwise from north, pitch up.
        double heading = (Math.Atan2(f.X, f.Z) * 180.0 / Math.PI + 360.0) % 360.0;
        double pitch = Math.Asin(Math.Clamp(f.Y, -1f, 1f)) * 180.0 / Math.PI;
        var picture = _picture;
        var counts = (Interlocked.Read(ref _litApplied), Interlocked.Read(ref _spotsMade), Interlocked.Read(ref _spotsRemoved),
                      Interlocked.Read(ref picture.Worlds), Interlocked.Read(ref picture.PiecesGone),
                      Interlocked.Read(ref picture.PiecesNew), Interlocked.Read(ref picture.PiecesBuilt));
        var was = _loggedCounts;
        _loggedCounts = counts;
        Serilog.Log.Information(
            "Graphics: eye at engine {X:F1}, {Y:F1}, {Z:F1}, heading {Heading:F0}, pitch {Pitch:F0}; hour {Hour:F2}, {Ambient:F0} lux on a level "
            + "surface; {Lamps} lamp(s) drawn, farthest reach {Reach:F0} m; {Fires} fire light(s), farthest reach {FireReach:F0} m. "
            + "Since the last line: {LitApplied} lamp choice(s) applied, {SpotsMade} spot(s) made, {SpotsRemoved} removed; "
            + "{Worlds} new world(s), {PiecesGone} piece(s) removed, {PiecesNew} new, {PiecesBuilt} built.",
            e.X, e.Y, e.Z, heading, pitch, hour, ambient, lit.Lamps.Count, reach, glows.Length, fireReach,
            counts.Item1 - was.Lit, counts.Item2 - was.Made, counts.Item3 - was.Removed,
            counts.Item4 - was.Worlds, counts.Item5 - was.Gone, counts.Item6 - was.New, counts.Item7 - was.Built);
        LogExposure(lit);
    }

    // What the exposure was made from, so a picture blown white or gone black can be told apart: the sky and the moon, the
    // lamps' and fires' light at the eye, what the eye sees, and the exposure aimed at and applied.
    private void LogExposure(LampField.Lit lit) => Serilog.Log.Information("Graphics: {Report}", ExposureReport(lit));

    /// <summary>The numbers the exposure is made from, in a sentence (the lab prints it too).</summary>
    public string ExposureReport() => ExposureReport(null);

    private string ExposureReport(LampField.Lit? litNow)
    {
        var lit = litNow ?? Volatile.Read(ref _lit);
        if (Volatile.Read(ref _light) is not { } light) return "exposure: no light yet";
        double skyLux = Volatile.Read(ref _sky)?.HorizontalLux ?? SkyFallbackLux(light);
        double fireLux = Volatile.Read(ref _fireFrame)?.EyeLux ?? 0.0;
        var sight = Volatile.Read(ref _sight) with { PoolLux = lit.PoolLux };
        var mode = Pictures.Exposure;
        double target = Photometer.TargetEv100(mode, light, skyLux, lit.EyeLux + fireLux, sight);
        return string.Create(CultureInfo.InvariantCulture,
            $"exposure {mode}, world day {Volatile.Read(ref _timeBase)?.Day ?? AirLayers.EquinoxDay}; sky {skyLux:G3} lux, sun {light.SunLux:G3}, moon {light.MoonLux:G3} (up {light.MoonTo.Y > 0f}); "
            + $"lamps {lit.EyeLux:G3} lux at the eye, pools in sight {lit.PoolLux:G3} lux, fires {fireLux:G3}; sight sky {sight.Sky:F2}, ahead {sight.Ahead:F2}, gain {sight.AheadGain:F2}, "
            + $"open {sight.OpenShare:F2}; moon is the light {light.MoonIsTheLight}, hidden light {(Volatile.Read(ref _sky) is { } cube ? HiddenLightOf(light, cube) : default)}; aimed at EV100 {target:F2}, applied {_exposureEv:F2}, night colour {_nightColour:F2}, step {Volatile.Read(ref _nightStep):F3}");
    }

    // What the shaders take for cover at the eye, so a street lit as if roofed can be told: the wet map's top over the
    // eye's column, the sky map's cell there, its bounce light and colour, and the pieces whose bounds reach over the eye.
    private string CoverReport()
    {
        var eye = _skyMapAt;
        var inv = CultureInfo.InvariantCulture;
        var text = new System.Text.StringBuilder();
        text.Append(string.Create(inv, $"cover at engine {eye.X:F1}, {eye.Y:F1}, {eye.Z:F1}: "));
        if (Volatile.Read(ref _wet) is { } wet)
        {
            var m = wet.Map;
            int c = (int)MathF.Floor((eye.X - m.Origin.X) / m.CellMetres), r = (int)MathF.Floor((eye.Z - m.Origin.Y) / m.CellMetres);
            int roofed = 0;
            foreach (float f in m.Floor) if (!float.IsNaN(f)) roofed++;
            if (c >= 0 && r >= 0 && c < m.Size && r < m.Size)
                text.Append(string.Create(inv, $"wet map applied {ReferenceEquals(wet, _appliedWet)}, top {m.BaseY + m.Top[r * m.Size + c]:F2}, "
                    + $"floor {m.BaseY + m.Floor[r * m.Size + c]:F2}, base {m.BaseY:F2}, {roofed * 100.0 / m.Floor.Length:F0} % of columns roofed; "));
            else text.Append("eye off the wet map; ");
        }
        else text.Append("no wet map; ");
        if (Volatile.Read(ref _skyMap) is { } cells)
        {
            var m = cells.Map;
            int c = (int)MathF.Floor((eye.X - m.Origin.X) / m.CellMetres), r = (int)MathF.Floor((eye.Z - m.Origin.Y) / m.CellMetres);
            double sum = 0.0, top = 0.0;
            foreach (float b in m.Bounce) { sum += b; top = Math.Max(top, b); }
            if (c >= 0 && r >= 0 && c < m.Size && r < m.Size)
            {
                int i = r * m.Size + c;
                text.Append(string.Create(inv, $"sky map applied {ReferenceEquals(cells, _appliedSkyMap)}, open {m.Open[i]:F2}, covered {m.Covered[i]:F2}, "
                    + $"bounce {m.Bounce[i]:G3} lux, returned {m.Returned[i]:G3}, mean {sum / m.Bounce.Length:G3}, most {top:G3}, cell colour {m.ThrownColour[i]}; "));
            }
            else text.Append("eye off the sky map; ");
        }
        else text.Append("no sky map; ");
        if (_skyMapWorld is { } world)
        {
            int over = 0;
            string widest = "none";
            float area = 0f;
            foreach (ref readonly var inst in world.Instances)
            {
                if (inst.Min.Y <= eye.Y || eye.X < inst.Min.X || eye.X > inst.Max.X || eye.Z < inst.Min.Z || eye.Z > inst.Max.Z) continue;
                over++;
                float a = (inst.Max.X - inst.Min.X) * (inst.Max.Z - inst.Min.Z);
                if (a > area) { area = a; widest = string.Create(inv, $"owner {inst.Owner} from {inst.Min} to {inst.Max}"); }
            }
            text.Append(string.Create(inv, $"{over} piece(s) of {world.InstanceCount} over the eye, the widest {widest}"));
        }
        if (Pictures.Without != LightParts.None) text.Append(string.Create(inv, $"; drawn without {Pictures.Without}"));
        return text.ToString();
    }

    // How many new sky maps, wet maps and fire frames the render thread has handed the shaders, for captures' notes.
    private int _skyMapsApplied, _wetsApplied, _firesApplied;

    // What a captured frame is drawn with, on the render thread as it is drawn, so a step from one frame to the next can
    // be laid to what changed: the exposure, white under the eye's adaptation, the night step, and how many lamp choices,
    // sky maps, wet maps and fire frames have been sent so far.
    private string FrameNote()
    {
        var white = _whiteApplied;
        int row = white == null ? 0 : white.Length / 3;
        Vector3 seen = white == null || row < 3 ? Vector3.One : new(white[0] + white[1] + white[2],
            white[row] + white[row + 1] + white[row + 2], white[2 * row] + white[2 * row + 1] + white[2 * row + 2]);
        return string.Create(CultureInfo.InvariantCulture,
            $"EV100 {Volatile.Read(ref _exposure):F2}; white drawn as {seen.X:F3} {seen.Y:F3} {seen.Z:F3}; night {_nightApplied:F2}; "
            + $"lamp choices {Interlocked.Read(ref _litApplied)} ({_appliedLit?.Lamps.Count ?? 0} lamps); sky maps {_skyMapsApplied}; "
            + $"wet maps {_wetsApplied}; fire frames {_firesApplied}; hidden {AppliedHidden.X:G4} {AppliedHidden.Y:G4} {AppliedHidden.Z:G4}");
    }

    /// <summary>
    /// Saves the next <paramref name="frames"/> frames drawn into a new folder under openfps-frames in the home folder,
    /// named by the time, and writes where the eye is to the log at once: the picture on screen measured frame by
    /// frame (F9). <paramref name="done"/> is told what was saved, on another thread. False when nothing is drawn.
    /// </summary>
    public bool Capture(int frames, Action<string> done)
    {
        if (_renderer is not { Running: true } renderer) return false;
        string folder = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "openfps-frames",
                                     DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        Serilog.Log.Information("Graphics: saving the next {Frames} frames to {Folder}.", frames, folder);
        Serilog.Log.Information("Graphics: {Report}", CoverReport());
        // The next choice of lamps writes the graphics line, a quarter second from now at most.
        _litLogged = double.NegativeInfinity;
        _noteRaised = true;
        renderer.Capture(frames, folder, done, FrameNote);
        return true;
    }

    /// <summary>What a photocell on a column reads: the sun's and the sky's light on a level surface.</summary>
    public static double AmbientLux(SkyLight light)
    {
        double elevation = Math.Asin(Math.Clamp(light.SunTo.Y, -1f, 1f)) * 180.0 / Math.PI;
        return Sunlight.GroundLux(elevation);
    }

    /// <summary>
    /// The world's hour and day, as the server sends them in <c>WorldStateUpdate</c> (local solar time and the
    /// day of the year). Two samples give the rate the clock runs at, so the sun can be carried forward between
    /// them. <paramref name="nowSeconds"/> is the caller's real-time clock; the same one must be given to
    /// <see cref="Update"/> while this world is up.
    /// </summary>
    public void SetWorldTime(float hour, int dayOfYear, double nowSeconds = double.NaN)
    {
        double now = double.IsNaN(nowSeconds) ? NowSeconds() : nowSeconds;
        if (dayOfYear <= 0) dayOfYear = AirLayers.EquinoxDay;
        var was = Volatile.Read(ref _timeBase);
        double rate = was?.Rate ?? 0.0;
        if (was is { } previous && now > previous.At + 1e-4)
        {
            // Midnight is a wrap of the hour, not the sun travelling backwards: the shortest signed step is the
            // rate, and a jump of the server's clock is held to no backwards travel at all.
            double delta = hour - previous.Hour;
            if (delta < -12.0) delta += 24.0;
            else if (delta > 12.0) delta -= 24.0;
            rate = delta / (now - previous.At);
            if (!double.IsFinite(rate)) rate = 0.0;
            else rate = Math.Clamp(rate, 0.0, 1.0);
        }
        Volatile.Write(ref _timeBase, new TimeBase(hour, dayOfYear, now, rate));
        Volatile.Write(ref _light, LightAt(hour, dayOfYear));
    }

    internal (float Hour, int Day) EffectiveHour(double now)
    {
        if (Volatile.Read(ref _timeBase) is not { } baseTime) return (12f, AirLayers.EquinoxDay);
        double h = baseTime.Hour + baseTime.Rate * (now - baseTime.At);
        int day = baseTime.Day;
        while (h >= 24.0) { h -= 24.0; day++; }
        while (h < 0.0) { h += 24.0; day--; }
        return ((float)h, day);
    }

    private static double NowSeconds() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// <summary>
    /// How far the sun moves before the sky is made again, degrees: half its own disc, too little to see in the sky's
    /// light. The cube is the sun's alone. Until 12-09 it was remade four times a second, a filter pass each time, and tiles
    /// of the picture flashed at that rate in Cody's F9 frames.
    /// </summary>
    public const float SkyStepDegrees = 0.25f;

    private static readonly float SkyStepCos = MathF.Cos(SkyStepDegrees * MathF.PI / 180f);

    /// <summary>How much the town's glow changes, as a share, before the sky is made again: a tenth is under what the
    /// eye tells apart in a dim sky's brightness (Weber's fraction near threshold is larger still).</summary>
    public const float SkyGlowStep = 0.1f;

    private static bool GlowMoved(ClearSky.Glow? now, ClearSky.Glow? made)
    {
        if (ReferenceEquals(now, made)) return false;
        Vector3 x = now?.Zenith ?? Vector3.Zero, y = made?.Zenith ?? Vector3.Zero;
        float a = x.X + x.Y + x.Z, b = y.X + y.Y + y.Z;
        return MathF.Abs(a - b) > SkyGlowStep * MathF.Max(a, b);
    }

    /// <summary>
    /// Starts the clear sky's cube map on a niced thread when the sun has moved <see cref="SkyStepDegrees"/> or the
    /// town's glow has changed by <see cref="SkyGlowStep"/>; one job at a time, and the render thread only ever sees a
    /// finished cube.
    /// </summary>
    private void RequestSky(SkyLight light)
    {
        if (_skyWorking) return;
        var glow = Volatile.Read(ref _skyGlow);
        if (_sky != null && Vector3.Dot(_skySunTo, light.SunTo) > SkyStepCos && !GlowMoved(glow, _skyGlowMade))
            return;
        _skyWorking = true;
        _skySunTo = light.SunTo;
        _skyGlowMade = glow;
        Vector3 sun = light.SunTo;
        Spawn("Sky cube", () =>
        {
            try
            {
                var cube = ClearSky.Make(sun, ClearSky.CubeSize, Bands, glow);
                Volatile.Write(ref _sky, cube);
            }
            catch (Exception) { }
            finally { _skyWorking = false; }
        });
    }

    /// <summary>
    /// Starts the rays to the sky, the sun and the moon from the eye and across its view (its exposure's
    /// <see cref="Photometer.Sight"/>) on a niced thread when the eye has moved a metre or turned
    /// <see cref="SightTurnDegrees"/>, the world changed, or half a second has passed.
    /// </summary>
    private void RequestSkyView(TriangleWorld? world, Pose viewer, SkyLight light, double now)
    {
        if (world == null || _skyViewWorking) return;
        var eye = viewer.Eye;
        var forward = viewer.Forward;
        if (ReferenceEquals(world, _skyViewWorld) && Vector3.DistanceSquared(eye, _skyViewAt) < 1f
            && Vector3.Dot(forward, _skyViewForward) >= MathF.Cos(SightTurnDegrees * MathF.PI / 180f)
            && now - _skyViewTime < 0.5)
            return;
        _skyViewWorking = true;
        _skyViewWorld = world;
        _skyViewAt = eye;
        _skyViewForward = forward;
        _skyViewTime = now;
        double skyLux = Volatile.Read(ref _sky)?.HorizontalLux ?? SkyFallbackLux(light);
        Spawn("Sky view", () =>
        {
            try { Volatile.Write(ref _sight, SkyView.SightOf(world, eye, light, forward, skyLux)); }
            catch (Exception) { }
            finally { _skyViewWorking = false; }
        });
    }

    /// <summary>
    /// Builds the sky map on a niced thread when the eye has gone <see cref="SkyMapMoveMetres"/> or changed floors, the
    /// lamps lit have changed, or the world changed and <see cref="SkyMapWorldSeconds"/> have passed: a door swinging
    /// makes a new world, and the light it lets in can wait that long.
    /// </summary>
    private void RequestSkyMap(TriangleWorld? world, Vector3 eye, SkyLight light, float hour, double now)
    {
        if (world == null || _skyMapWorking) return;
        var field = Volatile.Read(ref _lampField);
        double ambient = AmbientLux(light);
        bool morning = hour < 12f;
        bool lamps = false;
        if (field != null && now - _skyMapLampsCounted >= SkyMapLampsSeconds)
        {
            _skyMapLampsCounted = now;
            int on = 0;
            foreach (var lamp in field.All)
                if (LampField.IsOn(lamp, ambient, morning)) on++;
            lamps = on != _skyMapLampsOn;
            _skyMapLampsOn = on;
        }
        bool moved = Vector2.DistanceSquared(new Vector2(eye.X, eye.Z), new Vector2(_skyMapAt.X, _skyMapAt.Z))
                     >= SkyMapMoveMetres * SkyMapMoveMetres;
        bool floor = MathF.Abs(eye.Y - _skyMapAt.Y) >= SkyMapFloorMetres;
        bool remade = !ReferenceEquals(world, _skyMapWorld) && now - _skyMapTime >= SkyMapWorldSeconds;
        bool sunMoved = Vector3.Dot(light.SunTo, _skyMapSun) < MathF.Cos(SkyMapSunDegrees * MathF.PI / 180f);
        if (Volatile.Read(ref _skyMap) != null && !moved && !floor && !remade && !lamps && !sunMoved) return;
        _skyMapSun = light.SunTo;
        _skyMapWorking = true;
        _skyMapWorld = world;
        _skyMapAt = eye;
        _skyMapTime = now;
        var daySky = Volatile.Read(ref _sky);
        var day = DaylightOf(light, daySky?.HorizontalLux ?? SkyFallbackLux(light), daySky?.HorizontalColour ?? default);
        Spawn("Sky map", () =>
        {
            try
            {
                var lit = field?.On(ambient, morning);
                var map = SkyMap.Build(world, eye, lamps: lit);
                CoveredDaylight.Add(map, world, eye, day);
                Volatile.Write(ref _skyMap, new SkyCells(map, map.Halves(), map.ColourHalves()));
                Volatile.Write(ref _skyGlow, lit == null ? null : ClearSky.GlowOf(lit, eye));
            }
            catch (Exception) { }
            finally { _skyMapWorking = false; }
        });
    }

    /// <summary>
    /// The sun and the moon at the world's moment and <c>RoadDrainageSpec.Default.LatitudeDegrees</c>. The hour
    /// is local solar time, so the date is handed to Astronomy at longitude 0 with that hour as UTC; a map that
    /// comes to carry a real place later passes its own latitude and longitude here.
    /// </summary>
    public static SkyLight LightAt(float hour, int dayOfYear)
    {
        int day = Math.Clamp(dayOfYear, 1, 365);
        var utc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(day - 1).AddHours(hour);
        double latitude = RoadDrainageSpec.Default.LatitudeDegrees;
        var sun = Sun.Position(utc, latitude, 0.0);
        var moon = Moon.Position(utc, latitude, 0.0);
        return new SkyLight(
            ToWorld(sun.Azimuth, sun.Elevation), Sunlight.DirectNormalLux(sun.Elevation), Sunlight.Color(sun.Elevation),
            ToWorld(moon.Azimuth, moon.Elevation),
            Moonlight.DirectNormalLux(moon.Elevation, moon.Illuminated, moon.DistanceKm),
            Moonlight.Color(moon.Elevation));
    }

    /// <summary>A bearing from true north through east and a height, as a direction in the engine's frame.</summary>
    private static Vector3 ToWorld(double azimuthDegrees, double elevationDegrees)
    {
        double az = azimuthDegrees * Math.PI / 180.0, el = elevationDegrees * Math.PI / 180.0;
        return new Vector3((float)(Math.Cos(el) * Math.Sin(az)), (float)Math.Sin(el),
                           (float)(Math.Cos(el) * Math.Cos(az)));
    }

    /// <summary>What the render thread will draw from next.</summary>
    internal Pose? Current => Volatile.Read(ref _pose);

    /// <summary>The world and bodies the render thread will draw next.</summary>
    internal Frame? CurrentFrame => Volatile.Read(ref _frame);

    private void Publish(Pose? audioCamera = null) => Volatile.Write(ref _pose, audioCamera ?? EyeOf(_state));

    /// <summary>
    /// The camera where the listener is: the smoothed position at the ears' height, facing the way the player
    /// turns. The same rotation the audio places the ears with, so the picture shows where the sound comes from.
    /// </summary>
    public static Pose EyeOf(LocalPlayerState state)
        => new(state.VisualPosition + new Vector3(0f, state.EyeHeight, 0f), Vector3.Transform(Vector3.UnitZ, state.Rotation));

    /// <summary>
    /// The eye's exposure at this tick: the incident meter on the sun and the moon where they reach the eye, the share
    /// of the sky the clear-sky cube last gave that the eye sees, and the lamps and fires in sight, moved towards at
    /// the pace the player's exposure setting gives (<see cref="Pictures.Exposure"/>; the eye's own is cones in 0.1 s
    /// to brighten, rods in 0.4 s to darken).
    /// </summary>
    private void UpdateExposure(SkyLight light, double now)
    {
        double skyLux = Volatile.Read(ref _sky)?.HorizontalLux ?? SkyFallbackLux(light);
        var lit = Volatile.Read(ref _lit);
        double fireLux = Volatile.Read(ref _fireFrame)?.EyeLux ?? 0.0;
        double nearLux = lit.EyeLux + fireLux;
        var sight = Volatile.Read(ref _sight) with { PoolLux = lit.PoolLux };
        var mode = Pictures.Exposure;
        double target = Photometer.TargetEv100(mode, light, skyLux, nearLux, sight);
        double seconds = double.IsNaN(_exposureAt) ? 0.0 : Math.Max(0.0, now - _exposureAt);
        _exposureEv = Photometer.Adapt(_exposureEv, target, seconds, mode);
        _exposureAt = now;
        Volatile.Write(ref _exposure, (float)_exposureEv);
        var (white, whiteLux) = WhiteOf(light, skyLux, lit, fireLux, sight);
        Volatile.Write(ref _white, _adapted.Step(white, whiteLux, seconds));
        double night = _night.Step(Photometer.Lux(light, skyLux, nearLux, sight) / Math.PI, seconds);
        _nightColour = night;
        Volatile.Write(ref _nightStep, NightColour.Amount(night));
    }

    /// <summary>
    /// The night adaptation step the scene is sent for this light: the eye's rod share times NightColour.Share,
    /// quantised to the grading table's steps, 0 by day and above the mesopic range (docs/GRAPHICS.md, "Night colour,
    /// as built (2026-12-15)").
    /// </summary>
    internal static float NightStep(SkyLight light, double skyLux, double lampLux, Photometer.Sight? sight)
        => NightColour.Amount(NightColour.Strength(Photometer.Lux(light, skyLux, lampLux, sight) / Math.PI));

    /// <summary>
    /// The light the eye is adapted to in this view and its lux (<see cref="WhiteBalance.OfView"/>): the daylight the exposure
    /// counts, and the lamps' colour (<see cref="LampField.Lit.Colour"/>) and the fires' (<see cref="FireLight.Colour"/>) by the light each sends.
    /// </summary>
    public static (Vector3 Illuminant, double Lux) WhiteOf(SkyLight light, double skyLux, LampField.Lit lit, double fireLux, Photometer.Sight sight)
    {
        double lampLux = Math.Max(lit.EyeLux, lit.PoolLux);
        double lamps = lampLux + fireLux;
        var colour = lamps > 0.0 ? (lit.Colour * (float)lampLux + FireLight.Colour * (float)fireLux) / (float)lamps : Vector3.One;
        return WhiteBalance.OfView(light, skyLux, lamps, colour, sight with { PoolLux = 0.0 });
    }

    // A set that could not be had is drawn in its card's flat colour; the log says why, once a set. With no host at
    // all every set is flat by design, and saying so thirty times would bury the log.
    private void LogTextureFailures()
    {
        var failures = _picture.TextureFailures;
        if (_picture.Textures?.Host == null) { _textureFailuresLogged = failures.Count; return; }
        for (; _textureFailuresLogged < failures.Count; _textureFailuresLogged++)
            Serilog.Log.Warning("Graphics: texture set drawn flat: {Why}", failures[_textureFailuresLogged]);
    }

    /// <summary>The daylight outdoors the openings of a covered space let in (<see cref="CoveredDaylight"/>): the sun's
    /// light square on and the sky's on a level surface, none at night.</summary>
    public static CoveredDaylight.Figures DaylightOf(SkyLight light, double skyHorizontalLux, Vector3 skyColour = default)
    {
        if (light.MoonIsTheLight) return CoveredDaylight.Figures.None;
        // The colour is the sun's on a level surface and the sky's, weighted by the lux each lays there.
        double sun = light.SunLux * Math.Max(0.0, light.SunTo.Y);
        var mixed = light.SunColor * (float)sun + (skyColour == default ? Vector3.One : skyColour) * (float)skyHorizontalLux;
        float luma = Vector3.Dot(mixed, new Vector3(0.2126f, 0.7152f, 0.0722f));
        return new(light.SunTo, light.SunLux, skyHorizontalLux, luma > 1e-9f ? mixed / luma : default);
    }

    /// <summary>The radiance of the town the sky cube's horizon hides, cd/m2 for an albedo of 1 (<see cref="ClearSky.TownLight"/>),
    /// and none when the moon is the light.</summary>
    public static Vector3 HiddenLightOf(SkyLight light, ClearSky.Cube cube)
        => light.MoonIsTheLight ? Vector3.Zero : cube.HiddenLight;

    private static double SkyFallbackLux(SkyLight light)
    {
        double elevation = Math.Asin(Math.Clamp(light.SunTo.Y, -1f, 1f)) * 180.0 / Math.PI;
        return Sunlight.SkyHorizontalLux(elevation);
    }

    private long _hookCarLights, _hookCounted;
    private double _hookLogged;

    /// <summary>
    /// Where the per-frame hook's time went since this was last asked, mean ms a frame: the picture's update by part
    /// (<see cref="WorldPicture.UpdateTimes"/>) and the car lights. For the client's frame line in the log.
    /// </summary>
    public string TakeHookParts()
    {
        double frames = Interlocked.Exchange(ref _hookCounted, 0);
        double cars = Interlocked.Exchange(ref _hookCarLights, 0) * 1000.0 / Stopwatch.Frequency / Math.Max(1, frames);
        return $"{_picture.Spent.Take(frames)}, car lights {cars:F2}";
    }

    private void Draw(Scene scene)
    {
        double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        if (Pictures.Scale != _appliedScale)
        {
            if (!scene.RenderScale(Pictures.Scale))
                Serilog.Log.Warning("Graphics: the graphics library is older than the render scale, so every pixel is drawn");
            _appliedScale = Pictures.Scale;
        }
        if (Pictures.Glare != _appliedGlare)
        {
            if (!scene.Glare(Pictures.Glare))
                Serilog.Log.Warning("Graphics: the graphics library is older than the glare switch, so the glare stays on");
            _appliedGlare = Pictures.Glare;
        }
        // A quality taken at the next frame: its sun and occlusion are set on the scene as they change, and its lamp
        // count makes the spots again, since each spot's key carries whether it has a shadow map.
        var quality = Pictures.Quality;
        var knobs = Pictures.Knobs(quality);
        if (quality != _appliedQuality)
        {
            ApplyQuality(scene, knobs);
            _appliedQuality = quality;
            _appliedLit = null;
        }
        var frame = Volatile.Read(ref _frame);
        if (frame != null)
        {
            long h0 = Stopwatch.GetTimestamp();
            _glide.Arrive(frame, frame.Bodies, frame.Eye, now);
            float progress = _glide.Progress(now);
            _picture.Update(scene, frame.World, frame.Bodies, glide: _glide, progress: progress);
            long h1 = Stopwatch.GetTimestamp();
            DrawCarLights(scene, (Pictures.Without & LightParts.Cars) != 0 ? Array.Empty<CarLights.Light>() : Carried(frame.CarLights, progress),
                          _carLights, knobs.CarBeamShadows);
            _hookCarLights += Stopwatch.GetTimestamp() - h1;
            _hookCounted++;
            if (now - _hookLogged >= 10.0)
            {
                _hookLogged = now;
                Serilog.Log.Information("Graphics: the hook, mean ms a frame: {Parts}; {Bodies} bod(ies) shown.", TakeHookParts(), frame.Bodies.Count);
            }
        }
        if (Volatile.Read(ref _air) is { } air && Stopwatch.GetElapsedTime(_rippledAt).TotalSeconds >= RippleSeconds)
        {
            _rippledAt = Stopwatch.GetTimestamp();
            _rippleWind = air.Wind;
            _picture.Ripple(scene, new Vector2(air.Wind.East, air.Wind.North), _raise);
        }
        LogTextureFailures();
        Volatile.Write(ref _drawnFrame, frame);
        if (Volatile.Read(ref _pose) is { } pose)
        {
            var (eye, forward) = _glide.Look(pose.Eye, pose.Forward, now);
            scene.Camera(eye, eye + forward);
            if (scene.Height > 0) Volatile.Write(ref _viewAspect, (float)scene.Width / scene.Height);
        }
        if (!float.IsNaN(Volatile.Read(ref _exposure))) scene.ExposureEv100(Volatile.Read(ref _exposure));
        if (Volatile.Read(ref _white) is { } white && !ReferenceEquals(white, _whiteApplied) && scene.ChromaticAdaptation(white)) _whiteApplied = white;
        float night = Volatile.Read(ref _nightStep);
        if (night != _nightApplied && scene.NightAdaptation(night)) _nightApplied = night;
        if (Volatile.Read(ref _light) is not { } light) return;
        // A term taken out or put back has what it draws sent again.
        var without = Pictures.Without;
        if (without != _appliedWithout)
        {
            if (((without ^ _appliedWithout) & LightParts.Adapt) != 0) scene.LocalAdaptation((without & LightParts.Adapt) == 0);
            _appliedSky = null;
            _fallbackSky = false;
            _appliedSkyMap = null;
            _appliedLit = null;
            _firesStale = true;
            _appliedWithout = without;
        }
        if ((without & LightParts.Moon) != 0) scene.Sun(travel: -light.To, lux: 0f, color: light.Color);
        else Apply(scene, light);
        if ((without & LightParts.Sky) != 0)
        {
            if (!_skyTakenOut) scene.Sky(Vector3.Zero, 0f);
            _skyTakenOut = true;
        }
        else _skyTakenOut = false;
        if (Volatile.Read(ref _sky) is { } sky)
        {
            if (!ReferenceEquals(sky, _appliedSky) && !_skyTakenOut)
            {
                scene.SkyCube(sky.Size, sky.Faces, sky.RadianceSh, aureole: sky.Aureole);
                _appliedSky = sky;
            }
            // The hidden sky is the day's, so the moon taking over zeroes it though the cube stays: a few multiplies a frame.
            var hidden = (without & LightParts.Cover) != 0 ? Vector3.Zero : HiddenLightOf(light, sky);
            if (hidden != AppliedHidden && scene.HiddenLight(hidden)) AppliedHidden = hidden;
        }
        else if (!_fallbackSky && !_skyTakenOut)
        {
            FallbackSky(scene, light);
            _fallbackSky = true;
        }
        var skyMap = Volatile.Read(ref _skyMap);
        if (skyMap != null && !ReferenceEquals(skyMap, _appliedSkyMap)
            && scene.SkyCells(skyMap.Map, skyMap.Halves, skyMap.Colours, cover: (without & LightParts.Cover) == 0))
        {
            _appliedSkyMap = skyMap;
            _skyMapsApplied++;
        }
        var lit = Volatile.Read(ref _lit);
        if (!ReferenceEquals(lit, _appliedLit))
        {
            var (made, removed) = Light(scene, (without & LightParts.Lamps) != 0 ? Array.Empty<Lamp>() : lit.Lamps, _spots, lit.Faint,
                                        knobs.ShadowedLamps);
            _appliedLit = lit;
            Interlocked.Increment(ref _litApplied);
            Interlocked.Add(ref _spotsMade, made);
            Interlocked.Add(ref _spotsRemoved, removed);
        }
        if (!_rainLightsSet || !ReferenceEquals(lit, _rainLit) || !ReferenceEquals(light, _rainLight)
            || Vector3.DistanceSquared(scene.Eye, _rainEye) > 0.25f || without != _rainWithout || Omit != _rainOmit)
        {
            RainLights(scene, (without & LightParts.Lamps) != 0 || (Omit & LabOmit.RainLights) != 0 ? null : lit.Lamps,
                       (without & LightParts.Moon) != 0 ? null : light, scene.Eye);
            _rainLit = lit;
            _rainLight = light;
            _rainEye = scene.Eye;
            _rainWithout = without;
            _rainOmit = Omit;
            _rainLightsSet = true;
        }
        Wetten(scene);
        Fall(scene);
        Mark(scene);
        Burn(scene);
    }

    /// <summary>Draws the fires the game loop last burnt, when they are new, and moves their flames and smoke.</summary>
    private void Burn(Scene scene)
    {
        var frame = (Pictures.Without & LightParts.Fires) != 0 ? null : Volatile.Read(ref _fireFrame);
        if (!ReferenceEquals(frame, _appliedFires) || _firesStale)
        {
            _firesStale = false;
            if (DrawFires(scene, frame, _fireDrawing, out string why)) _fireRefusal = null;
            else if (why != _fireRefusal)
            {
                Serilog.Log.Warning("Graphics: the fires were refused: {Why}", why);
                _fireRefusal = why;
            }
            _appliedFires = frame;
            _firesApplied++;
        }
        // The flames' clock wraps every hour, well inside a float's whole seconds.
        if (_fireDrawing.Made) scene.FiresLook((float)(_fireClock.Elapsed.TotalSeconds % 3600.0), FireLight.Colour);
    }

    /// <summary>What the render thread has drawn of the fires: whether the quads are made, how many of each are
    /// filled, and the light kept for each fire's glow.</summary>
    public sealed class FireDrawing
    {
        public bool Made;
        public int Flames, Smoke;
        public readonly Dictionary<int, int> Lights = new();
    }

    /// <summary>
    /// Draws <paramref name="frame"/>'s fires (none when null), making the quads the first time there is one: fills
    /// its flames and smoke, empties the quads the last frame filled past them, and gives each fire's glow a light,
    /// taking away the lights of fires gone. <paramref name="drawn"/> is the scene's own record.
    /// </summary>
    public static bool DrawFires(Scene scene, FireFlames.Frame? frame, FireDrawing drawn, out string error)
    {
        error = "";
        var glows = frame?.Glows ?? Array.Empty<FireFlames.Glow>();
        var keep = new HashSet<int>(glows.Select(g => g.Id));
        foreach (var gone in drawn.Lights.Keys.Where(id => !keep.Contains(id)).ToList())
        {
            scene.RemovePoint(drawn.Lights[gone]);
            drawn.Lights.Remove(gone);
        }
        foreach (var glow in glows)
        {
            drawn.Lights.TryGetValue(glow.Id, out int id);
            int made = scene.Point(id, glow.At, glow.Candela, glow.FalloffMetres, FireLight.Colour);
            if (made != 0) drawn.Lights[glow.Id] = made;
        }
        if (frame == null && !drawn.Made) return true;
        if (!drawn.Made)
        {
            if (!scene.Fires(FireFlames.MaxFlames, FireFlames.MaxSmoke, out error)) return false;
            drawn.Made = true;
            drawn.Flames = drawn.Smoke = 0;
        }
        bool flames = Fill(false, frame?.Flames ?? Array.Empty<FireCorner>(), ref drawn.Flames, out error);
        bool smoke = Fill(true, frame?.Smoke ?? Array.Empty<FireCorner>(), ref drawn.Smoke, out string smokeError);
        if (flames && !smoke) error = smokeError;
        return flames && smoke;

        bool Fill(bool smoke, FireCorner[] corners, ref int filled, out string why)
        {
            int quads = corners.Length / 4, count = Math.Max(quads, filled);
            filled = quads;
            if (count == 0) { why = ""; return true; }
            var all = corners.Length == 4 * count ? corners : new FireCorner[4 * count];
            if (!ReferenceEquals(all, corners)) Array.Copy(corners, all, corners.Length);
            return scene.PutFires(smoke, all, 0, count, out why);
        }
    }

    /// <summary>
    /// Lays the tyre marks laid since the last frame into the ring, making it first if the marks were cleared or none
    /// has been made, and sets their wear.
    /// </summary>
    private void Mark(Scene scene)
    {
        int generation = _marks.Generation;
        _marking.Clear();
        _marks.Take(_marking);
        if (_marksMade != generation)
        {
            if (_marksMade < 0 && _marking.Count == 0) return;
            if (!MakeMarks(scene, out string why))
                Serilog.Log.Warning("Graphics: the tyre marks were refused: {Why}", why);
            _marksMade = generation;
            _marksNext = 0;
        }
        if (!LayMarks(scene, _marking, ref _marksNext, out string refused))
            Serilog.Log.Warning("Graphics: tyre marks were refused: {Why}", refused);
        scene.MarksWear((float)_marks.Wear, TyreMarks.HalfLifeDays);
    }

    /// <summary>Makes the ring of <see cref="TyreMarks.Capacity"/> quads, all empty, in rubber's own light card.</summary>
    public static bool MakeMarks(Scene scene, out string error)
    {
        var rubber = LightCards.Of("Rubber");
        return scene.Marks(TyreMarks.Capacity, rubber.Color, rubber.Roughness, out error);
    }

    /// <summary>
    /// Lays <paramref name="quads"/> into the ring from quad <paramref name="next"/> on, round past its end over the
    /// oldest, and moves <paramref name="next"/> past them. Of more than the ring holds, only the newest are laid.
    /// </summary>
    public static bool LayMarks(Scene scene, IReadOnlyList<TyreMarks.Quad> quads, ref int next, out string error)
    {
        error = "";
        int capacity = TyreMarks.Capacity;
        int i = Math.Max(0, quads.Count - capacity);
        while (i < quads.Count)
        {
            int n = Math.Min(quads.Count - i, capacity - next);
            var corners = new Vector3[4 * n];
            var laid = new Vector2[4 * n];
            for (int k = 0; k < n; k++)
            {
                var q = quads[i + k];
                corners[4 * k] = q.StartLeft; corners[4 * k + 1] = q.StartRight;
                corners[4 * k + 2] = q.EndLeft; corners[4 * k + 3] = q.EndRight;
                laid[4 * k] = laid[4 * k + 1] = new Vector2(q.StartCover, q.LaidAt);
                laid[4 * k + 2] = laid[4 * k + 3] = new Vector2(q.EndCover, q.LaidAt);
            }
            if (!scene.PutMarks(corners, laid, next, n, out error)) return false;
            next = (next + n) % capacity;
            i += n;
        }
        return true;
    }

    /// <summary>The marks laid and not yet drawn, and their wear clock. Diagnostic and test access.</summary>
    internal TyreMarks Marks => _marks;

    /// <summary>
    /// Hands the shader what is falling when a new field is built, and moves it each frame: the seconds it has fallen,
    /// the eye's integration time at the exposure, and the wind's drift.
    /// </summary>
    private void Fall(Scene scene)
    {
        if ((int)scene.Height != _pictureHeight) Volatile.Write(ref _pictureHeight, (int)scene.Height);
        if (Volatile.Read(ref _fall) is not { } fall) return;
        long now = Stopwatch.GetTimestamp();
        if (!ReferenceEquals(fall, _appliedFall))
        {
            if (!scene.Rain(fall.Starts, fall.Drops, fall.Count, fall.Brightness, fall.Refracts, out string why))
                Serilog.Log.Warning("Graphics: the falling rain was refused: {Why}", why);
            _appliedFall = fall;
            _fallDrawnAt = now;
        }
        if (fall.Count == 0) return;
        // A stalled frame moves it no further than a quarter second, as the eye would have lost it anyway.
        double dt = Math.Min(0.25, Stopwatch.GetElapsedTime(_fallDrawnAt, now).TotalSeconds);
        _fallDrawnAt = now;
        var wind = RainFall.WindAtHeight(Volatile.Read(ref _air)?.Wind ?? default, _state.EyeHeight);
        _fallSeconds = (_fallSeconds + dt) % RainFall.WrapSeconds;
        _drift = new Vector3((float)((_drift.X + wind.East * dt) % RainFall.WrapMetres), 0f,
                             (float)((_drift.Z + wind.North * dt) % RainFall.WrapMetres));
        Move(scene, _fallSeconds, Volatile.Read(ref _exposure), _drift, wind, (float)dt);
    }

    /// <summary>
    /// Gives the rain shader the lamps and sun or moon that can lie in drops' 165-degree views; null lamps or light
    /// leave that part out.
    /// </summary>
    public static bool RainLights(Scene scene, IReadOnlyList<Lamp>? lamps, SkyLight? light, Vector3 eye)
    {
        bool body = light != null && light.Lux > 0.0;
        return scene.RainLights(lamps, eye, body ? light!.To : Vector3.Zero,
                                body ? light!.Color * (float)light.Lux : Vector3.Zero, out string _);
    }

    /// <summary>
    /// Moves what is falling to <paramref name="seconds"/> after it began, the wind having carried it
    /// <paramref name="drift"/> (the engine's frame), streaked over <see cref="RainFall.ShutterSeconds"/> at
    /// <paramref name="ev100"/> (daylight's when NaN) and a frame of <paramref name="frameSeconds"/>, blurred near the
    /// eye by the pupil that exposure opens, and slanted by <paramref name="wind"/> at the height the drops are in
    /// (<see cref="RainFall.WindAtHeight"/>).
    /// </summary>
    public static void Move(Scene scene, double seconds, float ev100, Vector3 drift, WindAir wind,
                            float frameSeconds = RainFall.DisplayFrameSeconds)
    {
        float luminance = RainFall.LuminanceOfEv100(float.IsNaN(ev100) ? RainFall.DaylightEv100 : ev100);
        scene.RainMotion((float)(seconds % RainFall.WrapSeconds), RainFall.ShutterSeconds(luminance, frameSeconds), drift,
                         new Vector2(wind.East, wind.North), RainFall.PupilMetres(luminance));
    }

    /// <summary>The rain rings on standing water in rain of <paramref name="rainMmPerHour"/> (RainRings).</summary>
    public static Wetness.Rings RingsIn(float rainMmPerHour)
    {
        var r = RainRings.Globals(rainMmPerHour);
        return new Wetness.Rings(r.Chance, r.Radius, r.Wavenumber, r.Life, r.PhaseSpeed, r.Slope);
    }

    /// <summary>Hands the shaders the rain: a newly built wet map, and the globals when they change.</summary>
    private void Wetten(Scene scene)
    {
        var wet = Volatile.Read(ref _wet);
        if (wet != null && !ReferenceEquals(wet, _appliedWet) && scene.WetCells(wet.Halves, wet.Map.Size))
        {
            _appliedWet = wet;
            _wetsApplied++;
        }
        var water = Volatile.Read(ref _water);
        var air = Volatile.Read(ref _air)?.Wind ?? default;
        // The map's place goes to the shaders wet or dry: the dirt is on it.
        var map = wet != null && ReferenceEquals(wet, _appliedWet) ? wet.Map : null;
        var globals = water == null ? Wetness.Of(0f, 0f, Vector2.Zero, map)
            : Wetness.Of(water.Fill, air.Speed, new Vector2(air.East, air.North), map, water.Roads.RainMmPerHour,
                         RingsIn(water.Roads.RainMmPerHour));
        if (globals == _appliedGlobals) return;
        scene.Wet(globals);
        _appliedGlobals = globals;
    }

    /// <summary>Whether the street lamps cast shadows. Always on in the game; the camera instrument turns it off to
    /// see what the lamps' shadow maps cost (AudioLab --picture nolampshadow).</summary>
    public static bool LampShadows { get; set; } = true;

    /// <summary>What the lab leaves out of the picture one at a time to cost it (docs/GRAPHICS.md stage 9); none in the game.</summary>
    [Flags]
    public enum LabOmit { None = 0, People = 1, Vehicles = 2, BeamShadows = 4, Bones = 8, GarageLamps = 16, BuildingLamps = 32, RainLights = 64 }

    /// <summary>What <see cref="LabOmit"/> leaves out; set only by AudioLab.</summary>
    public static LabOmit Omit { get; set; }

    /// <summary>
    /// Draws <paramref name="lamps"/> as Filament's shadowed spot lights: each keeps the spot it had if it was drawn
    /// before, and a lamp no longer chosen has its spot taken away. <paramref name="spots"/> is the scene's own record.
    /// Only <paramref name="shadowedLamps"/> of them keep a shadow map: <see cref="LampField.Choose"/> returns the drawn
    /// lamps in the order that matters, the ones whose pool sends the eye the most light first, then the ones behind
    /// something in the same order, so the first few are the right ones. Returns how many spots were made and taken
    /// away.
    /// </summary>
    public static (int Made, int Removed) Light(Scene scene, IReadOnlyList<Lamp> lamps, Dictionary<(int Id, Vector3 At, float Reach, bool Shadow), int> spots,
                                               IReadOnlySet<int>? faint = null, int shadowedLamps = LampField.Drawn)
    {
        int made = 0, removed = 0;
        var shadowed = ShadowedLamps(lamps, faint, shadowedLamps);
        // The ones leaving go first, so their shadow maps are free for the ones coming. A lamp is known by its reach
        // too, which changes when its landing is cast in another world.
        var keep = new HashSet<(int, Vector3, float, bool)>();
        foreach (var lamp in lamps) keep.Add((lamp.Id, lamp.At, (float)lamp.FalloffMetres, shadowed.Contains(lamp.Id)));
        foreach (var gone in spots.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            scene.RemoveSpot(spots[gone]);
            spots.Remove(gone);
            removed++;
        }
        scene.CensusKind = "lamp";
        foreach (var lamp in lamps)
        {
            var key = (lamp.Id, lamp.At, (float)lamp.FalloffMetres, shadowed.Contains(lamp.Id));
            if (spots.ContainsKey(key)) continue;
            var f = lamp.Fitting;
            int spot = scene.Spot(0, lamp.At, lamp.Axis, (float)f.Candela, (float)(f.InnerDegrees * Math.PI / 180.0),
                                  (float)(f.OuterDegrees * Math.PI / 180.0), (float)lamp.FalloffMetres,
                                  ColourTemperature.Linear(f.Kelvin), key.Item4);
            if (spot != 0) { spots[key] = spot; made++; }
        }
        return (made, removed);
    }

    /// <summary>
    /// The ids of the first <paramref name="most"/> lamps of <paramref name="lamps"/> that cast a shadow, in that order.
    /// <see cref="LampField.Choose"/> puts the lamps whose pool sends the eye the most light first, then those hidden
    /// behind something, so the first are the ones that light the eye's surroundings most. A lamp marked faint beside
    /// the daylight is left out and takes no place, since its shadow map could change no pixel. A building lamp is
    /// always shadowed: with no map it would light through its room's walls.
    /// </summary>
    internal static HashSet<int> ShadowedLamps(IReadOnlyList<Lamp> lamps, IReadOnlySet<int>? faint, int most)
    {
        var shadowed = new HashSet<int>();
        int counted = 0;
        foreach (var lamp in lamps)
        {
            if (!ShadowOf(lamp, faint)) continue;
            if (lamp.Building) { shadowed.Add(lamp.Id); continue; }
            if (counted >= most) continue;
            shadowed.Add(lamp.Id);
            counted++;
        }
        return shadowed;
    }

    private static bool ShadowOf(in Lamp lamp, IReadOnlySet<int>? faint)
        => LampShadows && (lamp.Building || faint == null || !faint.Contains(lamp.Id));

    /// <summary>The fires the pictures last built, or null when none. Diagnostic and test access.</summary>
    internal FireFlames.Frame? CurrentFireFrame => Volatile.Read(ref _fireFrame);

    /// <summary>The lamps the render thread last heard of. Diagnostic and test access.</summary>
    internal LampField.Lit CurrentLit => Volatile.Read(ref _lit);

    /// <summary>What is falling, as the render thread last heard of it. Diagnostic and test access.</summary>
    internal RainFall.Field? CurrentFall => Volatile.Read(ref _fall);

    /// <summary>The sky map the render thread last heard of. Diagnostic and test access.</summary>
    internal SkyCells? CurrentSkyMap => Volatile.Read(ref _skyMap);

    /// <summary>The wet map the render thread last heard of. Diagnostic and test access.</summary>
    internal Wet? CurrentWet => Volatile.Read(ref _wet);

    /// <summary>The light the render thread last heard of. Diagnostic and test access.</summary>
    internal SkyLight? CurrentLight => Volatile.Read(ref _light);

    /// <summary>The clear sky the render thread last heard of. Diagnostic and test access.</summary>
    internal ClearSky.Cube? CurrentSky => Volatile.Read(ref _sky);

    /// <summary>
    /// The sun's and the moon's light on the scene (docs/GRAPHICS.md, stage 3 step 1): the brighter body is
    /// Filament's one shadowed sun.
    /// </summary>
    public static void Apply(Scene scene, SkyLight light)
        => scene.Sun(travel: -light.To, lux: (float)light.Lux, color: light.Color);

    /// <summary>
    /// One blue sky for the first moment, before the clear-sky cube is ready: its brightness is the USNO
    /// atmosphere's diffuse share for the sun's height, so the first frame is neither black nor a noon sky at
    /// midnight.
    /// </summary>
    private static void FallbackSky(Scene scene, SkyLight light)
    {
        double elevation = Math.Asin(Math.Clamp(light.SunTo.Y, -1f, 1f)) * 180.0 / Math.PI;
        scene.Sky(color: new Vector3(0.25f, 0.45f, 0.9f), ambientLux: (float)Sunlight.SkyHorizontalLux(elevation));
    }

    /// <summary>
    /// What moves, and the solids the triangle world does not hold, within <see cref="BodyRangeMetres"/> of
    /// <paramref name="eye"/>: a vehicle as its kind's shell, a person as a figure their collider's size, anything
    /// else as the box it collides as. Markers and triggers are not things, and are left out.
    ///
    /// <para>A parked car or a bus that takes passengers is a composite: its floor, roof, doors, glass, bonnet and
    /// boot are steel and glass boxes of their own, in the place the vehicle's shell already fills. A box whose
    /// centre is inside a vehicle's shell is that vehicle, drawn by the shell; drawn as well, the bare steel showed
    /// through the paint.</para>
    ///
    /// <para>A vehicle has its lamps' faces, a light bar if it carries a siren, and any door heard opening drawn on it
    /// (<see cref="CarLights"/>); the beams of the sixteen whose lit road is in view, nearest the eye first, looking along
    /// <paramref name="forward"/> (<see cref="CarLights.BeamRank"/>), and the flashes of the nearest, go into
    /// <paramref name="lights"/>.</para>
    /// </summary>
    public IReadOnlyList<WorldPicture.Body> BodiesOf(WorldSnapshot snapshot, int ownId, Vector3 eye, double nowSeconds = double.NaN,
                                                     List<CarLights.Light>? lights = null, Vector3 forward = default)
    {
        var into = new Filled();
        Fill(snapshot, ownId, eye, forward, double.IsNaN(nowSeconds) ? NowSeconds() : nowSeconds, into);
        lights?.AddRange(into.Lights);
        return into.Bodies;
    }

    // One tick's bodies and car lights, kept to be filled again: a tick makes no lists, part lists or wheel arrays of
    // its own, which with graphics on were most of the client's garbage (docs/RESOURCES.md).
    private sealed class Filled
    {
        public readonly List<WorldPicture.Body> Bodies = new();
        public readonly List<CarLights.Light> Lights = new();
        public readonly Dictionary<int, Wheel[]> Wheels = new();
        // Each walking body's eleven part matrices, kept to be filled again. The two Filled sets alternate, and the
        // render thread has drawn a set before it is filled again, so a frame's matrices are never rewritten under it.
        public readonly Dictionary<int, Matrix4x4[]> Walks = new();
        private readonly List<List<Part>> _parts = new();
        private int _partsUsed;

        public void Clear()
        {
            Bodies.Clear();
            Lights.Clear();
            _partsUsed = 0;
        }

        public Matrix4x4[] WalkArray(int id)
        {
            if (!Walks.TryGetValue(id, out var parts)) Walks[id] = parts = new Matrix4x4[BodyPlan.Count];
            return parts;
        }

        public List<Part> Parts()
        {
            if (_partsUsed == _parts.Count) _parts.Add(new List<Part>());
            var parts = _parts[_partsUsed++];
            parts.Clear();
            return parts;
        }
    }

    // What one fill works with, kept between ticks (the game loop's thread only).
    private readonly List<(WorldPicture.Body Body, BodyKind Kind)> _found = new();
    private readonly List<(int Id, float Distance)> _beams = new(), _bars = new();
    private readonly Dictionary<int, (CarFittings.Fit Fit, Vector3 At, Quaternion Turn, int Flash)> _placed = new();
    private readonly List<WorldPicture.Body> _vehicles = new();
    private readonly HashSet<int> _seen = new();
    private readonly List<int> _unseen = new(), _ascending = new();

    private void Fill(WorldSnapshot snapshot, int ownId, Vector3 eye, Vector3 forward, double now, Filled into)
    {
        TakeDoorsHeard(now);
        // What people wear follows the air: the world's temperature and what is falling (rain, or snow and hail by
        // their water equivalent), as the snapshot carries them (Wardrobe).
        if (People != null)
        {
            var falling = snapshot.Falling;
            People.Weather = new Wardrobe.Weather(snapshot.Temperature, falling.Falling ? MathF.Max(falling.RateMmPerHour, 0.5f) : 0f);
        }
        People?.Round();
        into.Clear();
        _found.Clear(); _beams.Clear(); _bars.Clear(); _placed.Clear(); _vehicles.Clear(); _seen.Clear(); _joints.Clear();
        float r2 = BodyRangeMetres * BodyRangeMetres;
        _entities = snapshot.Entities;
        foreach (var s in snapshot.DynamicEntities) Add(s, ownId, eye, forward, r2, now, into);
        foreach (int id in snapshot.UnindexedStatics)
            if (snapshot.Entities.TryGetValue(id, out var s)) Add(s, ownId, eye, forward, r2, now, into);
        if (_noteRaised) LogRaised(eye);
        foreach (var (body, kind) in _found)
        {
            if (kind != BodyKind.Box || !InsideAShell(body.Position, _vehicles)) into.Bodies.Add(body);
            _seen.Add(body.Id);
        }
        AddFittings(eye, into);
        // A vehicle gone from view loses the angle its wheels were carried to; it is not drawn while it is gone.
        Forget(_turning);
        Forget(_indicating);
        Forget(into.Wheels);
        _marks.Keep(_seen);
        CarLights.Choose(_beams, CarLights.BeamsDrawn, _beamsDrawn);
        CarLights.Choose(_bars, CarLights.BarsDrawn, _barsDrawn);
        var shadowed = CarLights.Shadowed(_beams, _beamsDrawn);
        foreach (int id in Ascending(_beamsDrawn))
            CarLights.Beams(id, _placed[id].Fit, _placed[id].At, _placed[id].Turn, into.Lights, shadowed.Contains(id) && (Omit & LabOmit.BeamShadows) == 0);
        foreach (int id in Ascending(_barsDrawn))
            into.Lights.Add(CarLights.BarLight(id, _placed[id].Fit, _placed[id].At, _placed[id].Turn, _placed[id].Flash));
        SetWalks(eye, forward, now, into);
    }

    // People's poses set and left alone over all fills; the lab prints them (any thread may read, the work thread writes).
    private static long _posesSet, _posesSkipped;
    public static (long Set, long Skipped) PoseCounts => (Interlocked.Read(ref _posesSet), Interlocked.Read(ref _posesSkipped));

    // The people whose poses this fill may set, by id with their joints; the pictures' work thread only.
    private readonly Dictionary<int, Vector3[]> _joints = new();
    private readonly BoneReach _reach = new();
    // Until when each person's bones keep being set, so a lamp or a turn arriving a tick late finds a fresh pose.
    private readonly Dictionary<int, double> _poseUntil = new();
    private readonly List<int> _poseGone = new();
    // The shadowed lamps of the lamp set last asked about, so a fill does not make the set again.
    private (LampField.Lit? Lit, int Most, bool On, HashSet<int> Ids) _shadowedOf = (null, -1, false, new());
    // The picture's width over height, written by the render thread when it sets the camera.
    private float _viewAspect = 1.6f;

    /// <summary>The lab's switch: people nothing shows keep their place in the pictures (<c>without=hiding</c>).</summary>
    public static bool NoHiding { get; set; }

    /// <summary>How long a person who could be seen keeps their pose set after they cannot, seconds.</summary>
    public const double PoseKeepSeconds = 0.5;

    /// <summary>
    /// Sets the walk of each person drawn who can be seen, or can put a shadow where something is seen: in the view
    /// (widened for a turn), in a shadowed lamp's or a shadowed beam's cone while its light reaches the view, or on the
    /// line the sun's or moon's shadow of them takes into it. Anyone else keeps the pose they were last drawn in, since
    /// no pixel shows it, and costs Filament no bone upload (docs/GRAPHICS.md, stage 9, people).
    /// </summary>
    private void SetWalks(Vector3 eye, Vector3 forward, double now, Filled into)
    {
        if (_joints.Count == 0)
        {
            _poseUntil.Clear();
            return;
        }
        var knobs = Pictures.Knobs(Pictures.Quality);
        _reach.Begin(eye, forward, Volatile.Read(ref _viewAspect));
        var lit = Volatile.Read(ref _lit);
        if (!ReferenceEquals(_shadowedOf.Lit, lit) || _shadowedOf.Most != knobs.ShadowedLamps || _shadowedOf.On != LampShadows)
            _shadowedOf = (lit, knobs.ShadowedLamps, LampShadows, ShadowedLamps(lit.Lamps, lit.Faint, knobs.ShadowedLamps));
        foreach (var lamp in lit.Lamps)
            if (_shadowedOf.Ids.Contains(lamp.Id))
                _reach.AddSpot(lamp.At, lamp.Axis, (float)(lamp.Fitting.OuterDegrees * Math.PI / 180.0), (float)lamp.FalloffMetres);
        foreach (var beam in into.Lights)
            if (beam.Shadows) _reach.AddSpot(beam.At, beam.Axis, beam.OuterRadians, beam.FalloffMetres);
        if (Volatile.Read(ref _light) is { } light && light.Lux > 0.0 && knobs.SunShadowMap > 0)
            _reach.AddSun(light.To, knobs.SunFarMetres);
        for (int i = 0; i < into.Bodies.Count; i++)
        {
            var b = into.Bodies[i];
            if (!_joints.TryGetValue(b.Id, out var joints)) continue;
            if (_reach.Needs(b.Position)) _poseUntil[b.Id] = now + PoseKeepSeconds;
            else if (!_poseUntil.TryGetValue(b.Id, out double until) || until < now)
            {
                // Nothing shows them, nor their shadow: no pose, and no renderable for Filament's driver thread either.
                _posesSkipped++;
                into.Bodies[i] = b with { Hidden = !NoHiding };
                continue;
            }
            _posesSet++;
            if (Walks?.Invoke(b.Id) is not { } walk) continue;
            var pose = HumanWalk.Pose(walk.Phase, walk.StepMetres, joints, walk.Blend);
            into.Bodies[i] = b with { Walk = new WorldPicture.Walk(HumanWalk.Parts(pose, joints, into.WalkArray(b.Id))) };
        }
        _poseGone.Clear();
        foreach (var id in _poseUntil.Keys)
            if (!_joints.ContainsKey(id)) _poseGone.Add(id);
        foreach (int id in _poseGone) _poseUntil.Remove(id);
    }

    /// <summary>How far a street light's arm and lantern are drawn, m: a lit lens is seen down a whole street.</summary>
    public const float StreetFittingRangeMetres = 250f;

    /// <summary>How far a room's panels are drawn, m, from the room's edge: they are seen in the room and through its windows.</summary>
    public const float RoomFittingRangeMetres = 40f;

    /// <summary>Hands the picture the lamps whose fittings it draws, for a host that gathers them itself (the game's loop does).</summary>
    public void UseLamps(LampField lamps) => Volatile.Write(ref _lampField, lamps);

    /// <summary>Sets the daylight the street lights' photocells read, lux on a level surface, and whether it is morning.</summary>
    public void FittingLight(double ambientLux, bool morning)
    {
        _fittingLux = ambientLux;
        _fittingMorning = morning;
    }

    // The lamps' fittings near the eye, each as a body of parts: a lantern lit by its photocell. No allocation: the
    // parts are made when the lamps are gathered.
    private void AddFittings(Vector3 eye, Filled into)
    {
        if (Volatile.Read(ref _lampField) is not { } field) return;
        var fittings = field.Fittings;
        for (int i = 0; i < fittings.Count; i++)
        {
            var f = fittings[i];
            float range = f.Switched ? StreetFittingRangeMetres : RoomFittingRangeMetres + 0.5f * MathF.Sqrt(f.Size.X * f.Size.X + f.Size.Z * f.Size.Z);
            if (Vector3.DistanceSquared(f.At, eye) > range * range) continue;
            into.Bodies.Add(new WorldPicture.Body(LampFittings.BodyId(f.Id), LampFittings.NoShape, LampFittings.NoMaterials,
                                                  f.At, f.Turn, Parts: f.Parts(f.IsOn(_fittingLux, _fittingMorning))));
        }
    }

    // Drops what is kept for ids not seen this fill.
    private void Forget<T>(Dictionary<int, T> kept)
    {
        _unseen.Clear();
        foreach (int id in kept.Keys)
            if (!_seen.Contains(id)) _unseen.Add(id);
        foreach (int id in _unseen) kept.Remove(id);
    }

    private List<int> Ascending(HashSet<int> ids)
    {
        _ascending.Clear();
        _ascending.AddRange(ids);
        _ascending.Sort();
        return _ascending;
    }

    private void Add(in EntitySnapshot s, int ownId, Vector3 eye, Vector3 forward, float r2, double now, Filled into)
    {
        if (s.Id == ownId || s.Unplaced || s.Definition is not { } def) return;
        var at = s.Transform.Position;
        if (Vector3.DistanceSquared(at, eye) > r2) return;
        if (BodyOf(def, s.Id, out var vehicle) is not { } shape) return;
        bool trailer = vehicle == null && shape.Kind == BodyKind.Vehicle;
        if (Omit != LabOmit.None && ((Omit & LabOmit.People) != 0 && shape.Kind == BodyKind.Person || (Omit & LabOmit.Vehicles) != 0 && shape.Kind == BodyKind.Vehicle)) return;
        // Somebody in a seat is drawn only on an open carrier this client has: drawn standing at the seat they stood
        // through the roof of a car, or in the air over a carrier not sent or not yet defined here.
        if (shape.Kind == BodyKind.Person && def.RidingEntityId >= 0 && !OnOpenCarrier(def.RidingEntityId)) return;
        if (_noteRaised && shape.Kind == BodyKind.Person) NoteRaised(s, def, eye);
        var wheels = vehicle is { } profile ? WheelsOf(s, profile, now, into.Wheels)
            : trailer ? WheelsOf(s, TrailerWheels.Of(), now, into.Wheels) : null;
        if (vehicle is { } driven && s.Wheels != null)
            _marks.Lay(s.Id, at, s.Transform.Rotation, driven.Mechanics.Tyres, FitsOf(driven), s.Wheels, now);
        else if (trailer && s.Wheels != null)
            _marks.Lay(s.Id, at, s.Transform.Rotation,
                       TrailerProfile.ByName(def.Trailer.Preset ?? TrailerBody.Preset).Tyres.Mechanics,
                       TrailerWheels.Of(), s.Wheels, now);
        List<Part>? parts = null;
        if (shape.Fit is { } fit && vehicle != null)
        {
            // Every vehicle's engine runs (a parked car idles), so its lamps follow the hour and the weather alone.
            int? flash = vehicle.Siren == null ? null
                : VehicleSignalBits.Siren(s.Signals) == SirenMode.Off ? 0 : CarLights.Flash(now, s.Id);
            int side = VehicleSignalBits.Indicating(s.Signals);
            bool indicatorLit = false;
            if (side == 0) _indicating.Remove(s.Id);
            else
            {
                if (!_indicating.TryGetValue(s.Id, out var on) || on.Side != side) _indicating[s.Id] = on = (side, now);
                indicatorLit = CarLights.IndicatorLit(now - on.Since);
            }
            var state = new CarLights.State(LampsOn, VehicleSignalBits.Braking(s.Signals),
                                            VehicleSignalBits.Reversing(s.Signals), flash, side, indicatorLit);
            parts = into.Parts();
            CarLights.Faces(fit, state, 0, parts);
            AddDoors(s.Id, fit, at, s.Transform.Rotation, now, parts);
            float distance = Vector3.Distance(at, eye);
            if (state.Lamps) _beams.Add((s.Id, CarLights.BeamRank(eye, forward, at, s.Transform.Rotation)));
            if (flash is not null and not 0) _bars.Add((s.Id, distance));
            _placed[s.Id] = (fit, at, s.Transform.Rotation, flash ?? 0);
        }
        else if (shape.Fit is { } trailerFit && trailer)
        {
            // The trailer's doors and lenses are static mesh parts; no lamp or door state is added (docs/TRAILER.md 5).
            parts = into.Parts();
            AddDoors(s.Id, trailerFit, at, s.Transform.Rotation, now, parts);
        }
        // A person is their own body once it is made, a stand-in until then. Players too, by their id, until a
        // player's body is theirs to choose.
        // A person the eye is inside, or within the camera's near plane of, is not drawn: a walker passing through
        // the listener filled the picture with skin, then black.
        var personMade = shape.Kind == BodyKind.Person ? People?.Of(s.Id, Vector3.Distance(at, eye)) : null;
        if (shape.Kind == BodyKind.Person && Within(personMade?.Shape ?? shape.Mesh, at, s.Transform.Rotation, eye, Scene.NearMetres))
            return;
        if (personMade is { } person)
        {
            // The skin the distance asks for (stage 9): meshes made with the body, so a switch builds nothing.
            var drawn = People!.Draw(s.Id, person, Vector3.Distance(at, eye), Volatile.Read(ref _pictureHeight));
            var madeBody = new WorldPicture.Body(s.Id, person.Shape, Human.Materials, at, s.Transform.Rotation, Ready: drawn);
            // The pose is worked out at the end of the fill, once the beams are known: only a person who can be seen or
            // cast a shadow where something is seen has one (SetWalks).
            if (person.Joints != null && (Omit & LabOmit.Bones) == 0) _joints[s.Id] = person.Joints;
            _found.Add((madeBody, BodyKind.Person));
            return;
        }
        var body = shape.Painted != 0
            ? new WorldPicture.Body(s.Id, shape.Mesh, shape.Materials, at, s.Transform.Rotation, Paints.Of(s.Id),
                                    shape.Painted, wheels, shape.Coats, parts, Wheels.RimOf(shape.Rims, s.Id), shape.Ready)
            : new WorldPicture.Body(s.Id, shape.Mesh, shape.Materials, at, s.Transform.Rotation, Wheels: wheels,
                                    Coats: shape.Coats, Parts: parts, Rim: Wheels.RimOf(shape.Rims, s.Id), Ready: shape.Ready);
        _found.Add((body, shape.Kind));
        if (shape.Kind == BodyKind.Vehicle) _vehicles.Add(body);
    }

    /// <summary>
    /// The wheels to draw for <paramref name="s"/>'s vehicle: the chassis' places, the wire's travel and swivel,
    /// and the spin its angular speed has carried each wheel through since the last frame (between states, a wheel
    /// keeps turning at the last speed the wire gave). No wheels on the wire (a parked vehicle, or a far one whose
    /// wheels were not sent) draw still, at no travel.
    /// </summary>
    private IReadOnlyList<Wheel> WheelsOf(in EntitySnapshot s, VehicleProfile vehicle, double now, Dictionary<int, Wheel[]> kept)
        => WheelsOf(s, FitsOf(vehicle), now, kept);

    private IReadOnlyList<Wheel> WheelsOf(in EntitySnapshot s, VehicleWheels.Fit[] fits, double now, Dictionary<int, Wheel[]> kept)
    {
        if (!_turning.TryGetValue(s.Id, out var turning) || turning.Angle.Length != fits.Length)
            _turning[s.Id] = turning = new Turning { Angle = new double[fits.Length], LastAt = now };
        double seconds = double.IsFinite(turning.LastAt) && now > turning.LastAt ? now - turning.LastAt : 0.0;
        turning.LastAt = now;
        var states = s.Wheels;
        if (!kept.TryGetValue(s.Id, out var wheels) || wheels.Length != fits.Length) kept[s.Id] = wheels = new Wheel[fits.Length];
        for (int i = 0; i < fits.Length; i++)
        {
            var state = states is { } given && i < given.Length ? given[i] : default;
            var fit = fits[i];
            turning.Angle[i] += state.AngularSpeedRadPerSec * seconds;
            wheels[i] = new Wheel(
                new Vector3(fit.X, fit.Y + state.TravelMetres, fit.Z), fit.Radius, fit.Width, fit.RimRadius,
                (float)Math.IEEERemainder(turning.Angle[i], 2.0 * Math.PI),
                fit.Steered ? state.SwivelRad : 0f, fit.Tyres);
        }
        return wheels;
    }

    private VehicleWheels.Fit[] FitsOf(VehicleProfile vehicle)
    {
        if (!_fits.TryGetValue(vehicle, out var fits)) _fits[vehicle] = fits = VehicleWheels.Of(vehicle);
        return fits;
    }

    /// <summary>How far outside a shell's bounds a part's centre may lie and still be the shell's, m: the panels
    /// lie on its faces, so their centres can sit a half-thickness beyond the shell.</summary>
    private const float ShellMarginMetres = 0.05f;

    // Whether a point is inside the bounds of one of the vehicles, in that vehicle's own frame.
    private static bool InsideAShell(Vector3 at, List<WorldPicture.Body> vehicles)
    {
        foreach (var v in vehicles)
            if (Within(v.Shape, v.Position, v.Rotation, at, ShellMarginMetres)) return true;
        return false;
    }

    // Whether a point is inside a shape's bounds, widened by a margin, where a body places it.
    private static bool Within(MeshAsset shape, Vector3 position, Quaternion rotation, Vector3 point, float margin)
    {
        var local = Vector3.Transform(point - position, Quaternion.Conjugate(rotation));
        var lo = shape.BoundsMin - new Vector3(margin);
        var hi = shape.BoundsMax + new Vector3(margin);
        return local.X >= lo.X && local.X <= hi.X && local.Y >= lo.Y && local.Y <= hi.Y && local.Z >= lo.Z && local.Z <= hi.Z;
    }

    private enum BodyKind { Person, Vehicle, Box }

    // A capture asks the next fill to name the people it draws well above the eye's feet, so a body in the air can be
    // told from its numbers: a rider, what carries it, or a walker the server put there.
    private volatile bool _noteRaised;
    private readonly List<(float Up, string Line)> _raised = new();
    private const float RaisedMetres = 1f;
    private const int RaisedShown = 12;

    private void NoteRaised(in EntitySnapshot s, OpenFPS.Common.Networking.EntityDefinition def, Vector3 eye)
    {
        var at = s.Transform.Position;
        float up = at.Y - (eye.Y - LocalPlayerState.StandingEyeHeight);
        if (up < RaisedMetres) return;
        string carrier = def.RidingEntityId < 0 ? "on foot"
            : _entities != null && _entities.TryGetValue(def.RidingEntityId, out var c) && c.Definition is { } cd
                ? $"riding {def.RidingEntityId} ({cd.SoundEmitter.SoundId ?? cd.Identity.Name}) at {c.Transform.Position}"
                : $"riding {def.RidingEntityId}, not here";
        _raised.Add((up, string.Create(CultureInfo.InvariantCulture,
            $"{s.Id} '{def.Identity.Name}' at {at.X:F1}, {at.Y:F1}, {at.Z:F1}, {up:F1} m over the eye's feet, {Vector3.Distance(at, eye):F0} m away, moving {s.Velocity.Length():F1} m/s, {carrier}")));
    }

    private void LogRaised(Vector3 eye)
    {
        _noteRaised = false;
        _raised.Sort((a, b) => b.Up.CompareTo(a.Up));
        int shown = Math.Min(_raised.Count, RaisedShown);
        var lines = new System.Text.StringBuilder();
        for (int i = 0; i < shown; i++) lines.Append(i == 0 ? "" : "; ").Append(_raised[i].Line);
        Serilog.Log.Information("Graphics: {Count} person(s) drawn more than {Metres} m over the eye's feet{Colon}{Lines}",
            _raised.Count, RaisedMetres, _raised.Count == 0 ? "." : ": ", lines.ToString());
        _raised.Clear();
    }

    // The snapshot being filled, for a rider to find what carries it.
    private EntityTable? _entities;
    private readonly Dictionary<string, bool> _closedCarriers = new();

    // Whether what carries somebody is here and has no cabin round its seats: a mower or a bare traffic body keeps its
    // rider in view; an aircraft or train, or a road vehicle whose body declares one (VehicleCabin), hides them.
    private bool OnOpenCarrier(int carrierId)
    {
        if (_entities == null || !_entities.TryGetValue(carrierId, out var carrier) || carrier.Definition is not { } def) return false;
        return !InClosedCarrier(def);
    }

    private bool InClosedCarrier(OpenFPS.Common.Networking.EntityDefinition def)
    {
        string id = def.SoundEmitter.SoundId ?? "";
        if (_closedCarriers.TryGetValue(id, out bool closed)) return closed;
        closed = OpenFPS.Models.ModelKindTable.BodyOf(id) switch
        {
            OpenFPS.Models.ModelBody.Flies or OpenFPS.Models.ModelBody.Rails => true,
            OpenFPS.Models.ModelBody.Rolls => OpenFPS.Models.ModelKindTable.Vehicle(id) is { } v && OpenFPS.Sound.VehicleCabin.Measure(v) != null,
            _ => false,
        };
        return _closedCarriers[id] = closed;
    }

    // A body to draw: its shape and materials, the surfaces, a bit each, painted in the colour its id picks, and its
    // livery, lamps and rims if it has them.
    private (MeshAsset Mesh, IReadOnlyList<string> Materials, uint Painted, BodyKind Kind, IReadOnlyList<Coat>? Coats,
             CarFittings.Fit? Fit, IReadOnlyList<Rim>? Rims, WorldPicture.Ready? Ready)? BodyOf(
        OpenFPS.Common.Networking.EntityDefinition def, int id, out VehicleProfile? vehicle)
    {
        vehicle = null;
        if (def.Type is EntityType.Beacon or EntityType.Trigger or EntityType.None) return null;
        // A vehicle first: one in traffic is an NPC on the wire, and was drawn as a person the size of its hull.
        string? preset = OpenFPS.Models.ModelKindTable.KnownVehiclePreset(def.SoundEmitter.SoundId);
        if (preset == null && TrailerBody.Has(def.Trailer.Preset))
        {
            var built = TrailerOf(def.Trailer.Preset!, id);
            var fit = new CarFittings.Fit(Array.Empty<CarFittings.Lamp>(), default, Array.Empty<CarFittings.DoorPanel>(),
                                          Mounted: built.Mounted);
            return (built.Mesh, built.Materials, built.PopularSlots, BodyKind.Vehicle, built.Coats, fit, built.Rims, null);
        }
        // A train's or an aeroplane's sources are NPCs on the wire with no body of their own yet: drawn as people, a
        // light rail set stood twelve giants up to 6 m in the air along the street in Cody's 12-25 captures.
        if (OpenFPS.Models.ModelKindTable.BodyOf(def.SoundEmitter.SoundId) is OpenFPS.Models.ModelBody.Rails or OpenFPS.Models.ModelBody.Flies)
            return null;
        if (preset == null && !OpenFPS.Models.ModelKindTable.Is(def.SoundEmitter.SoundId, OpenFPS.Models.ModelSynth.Trailer)
            && def.Type is EntityType.Player or EntityType.NPC)
        {
            var size = def.Collider.Size;
            if (!(size.Y > 0f)) size = Figures.PersonSize;
            if (!_people.TryGetValue(size, out var person)) _people[size] = person = Figures.Person(size);
            return (person, Figures.PersonMaterials, 0u, BodyKind.Person, null, null, null, null);
        }
        if (preset != null)
        {
            try
            {
                var shell = OpenFPS.Models.MachineRegistry.Shell(preset);
                vehicle = OpenFPS.Models.MachineRegistry.VehicleFor(preset);
                string body = ForcedBodies != null && ForcedBodies.TryGetValue(id, out var forced)
                    ? forced : MeasuredBody.BodyFor(preset, id);
                string make = ForcedMakes != null && ForcedMakes.TryGetValue(id, out var forcedMake)
                    ? forcedMake : MeasuredBody.MakeFor(preset, body, id);
                if (MeasuredOf(preset, body, make, vehicle, shell, id) is { } geometry)
                {
                    var measured = TrimmedOf(preset, body, id, geometry);
                    return (measured.Mesh, measured.Materials, measured.PopularSlots, BodyKind.Vehicle, measured.Coats,
                            measured.Fittings, measured.Rims, measured.Ready);
                }
                if (!_painted.TryGetValue(preset, out bool painted))
                    _painted[preset] = painted = TakesPopularPaint(vehicle);
                if (!_fittings.TryGetValue(preset, out var fit)) _fittings[preset] = fit = CarFittings.Of(shell.Shell.Spec);
                return (shell.Shell.Mesh, shell.Materials, painted ? Paints.BodyFaces : 0u, BodyKind.Vehicle, null, fit, null, null);
            }
            catch (Exception) { vehicle = null; }
        }
        var box = def.Collider.Size;
        if (!(box.X > 0f && box.Y > 0f && box.Z > 0f) || (!def.Collider.IsSolid && def.Type == EntityType.StaticObject)) return null;
        string material = def.Material.Material ?? "";
        if (!_boxes.TryGetValue((box, material), out var mesh)) _boxes[(box, material)] = mesh = Figures.Box(box);
        return (mesh, new[] { material }, 0u, BodyKind.Box, null, null, null, null);
    }

    /// <summary>
    /// The trailer body id <paramref name="id"/> draws at <paramref name="preset"/>: its livery picks the paints from
    /// the data, and ids sharing a livery share the mesh (docs/TRAILER.md section 5).
    /// </summary>
    private TrailerBody.Built TrailerOf(string preset, int id)
    {
        var key = (preset, TrailerBody.LiveryNameFor(id));
        if (_trailers.TryGetValue(key, out var built)) return built;
        built = TrailerBody.Build(TrailerPicture.Figures, id, preset);
        _trailers[key] = built;
        return built;
    }

    /// <summary>
    /// The measured body or stand-in a vehicle is drawn as, if its preset has one (<see cref="MeasuredBody"/>): fitted
    /// to its length, width, height and its chassis' own wheels, its panels the shell's material. Made once a
    /// (preset, body, make); the picture keeps a shape's meshes for as long as it is handed the same one.
    /// </summary>
    private MeasuredBody.Built? MeasuredOf(string preset, string body, string make, VehicleProfile vehicle, VehicleBodyShell shell, int id)
    {
        var key = (preset, body, make, MeasuredBody.LiveryNameFor(preset, id));
        if (_measured.TryGetValue(key, out var built)) return built;
        if (MeasuredBody.Has(preset) && VehicleWheels.BodyFitOf(vehicle, FitsOf(vehicle)) is { } fit)
        {
            string panel = shell.MaterialOf(BodyFace.Panel);
            if (MeasuredBody.IsImported(preset, body))
            {
                // An imported body is forty thousand triangles: made off this thread, and its stand-in drawn until it is.
                if (!_importing.TryGetValue(key, out var task))
                    _importing[key] = task = OpenFPS.Native.Platform.WorkPool.Current.Run(OpenFPS.Native.Platform.JobClass.Build, () => MeasuredBody.GeometryFor(preset, body, fit, panel, make, id), name: "Imported body");
                if (!task.IsCompleted) return MeasuredBody.StandIn(preset, body, fit, panel);
                if (task.IsFaulted) Serilog.Log.Warning(task.Exception, "Graphics: the imported body {Body} of {Preset} could not be made", body, preset);
                built = task.IsCompletedSuccessfully ? task.Result : MeasuredBody.StandIn(preset, body, fit, panel);
            }
            else
                built = MeasuredBody.GeometryFor(preset, body, fit, panel, make, id);
        }
        _measured[key] = built;
        return built;
    }

    private MeasuredBody.Built TrimmedOf(string preset, string body, int id, MeasuredBody.Built geometry)
    {
        var trim = MeasuredBody.CabinTrimFor(preset, body, id);
        if (trim.Coats.Count == 0) return geometry;
        var variants = _trimmed.GetOrCreateValue(geometry);
        if (variants.TryGetValue(trim.Key, out var trimmed)) return trimmed;
        trimmed = MeasuredBody.WithCabinTrim(geometry, trim);
        variants[trim.Key] = trimmed;
        return trimmed;
    }

    /// <summary>
    /// Whether a vehicle is drawn in the colours new cars are bought in (<see cref="Paints"/>): a light road vehicle,
    /// CNOSSOS category 1, is. A bus, a truck, a racing car and a motorcycle keep their panels' material until a
    /// vehicle's own paint can be set (docs/BACKLOG.md): their colours are a fleet's or a team's, not a buyer's.
    /// </summary>
    public static bool TakesPopularPaint(VehicleProfile vehicle) => VehicleClass.Of(vehicle).Cnossos == 1;

    /// <summary>
    /// Whether vehicles have their lamps on: from sunset to sunrise, when the sun's centre is below
    /// <see cref="Sun.RiseAltitude"/>, and whenever anything is coming down, as the Highway Code asks in seriously
    /// reduced visibility. The client's own sun and weather decide it; nothing of it is on the wire.
    /// </summary>
    public static bool LampsWanted(SkyLight light, Precipitation falling)
        => Math.Asin(Math.Clamp(light.SunTo.Y, -1f, 1f)) * 180.0 / Math.PI < Sun.RiseAltitude || falling.Falling;

    /// <summary>
    /// A world sound heard (stage 6 step 7): a car door's opening has the door swing open and shut on the vehicle that
    /// made it, as the server's sounds of it time it. Any thread.
    /// </summary>
    public void Heard(OpenFPS.Common.Networking.WorldAudioEvent heard, double nowSeconds = double.NaN)
    {
        // Without a picture nothing takes them off the queue, so it is kept to what a street's doors make in a tick.
        if (heard.SourceEntityId < 0 || heard.Sounds.Count == 0 || _doorsHeard.Count >= MaxDoorsHeard) return;
        TransientSound opening = default;
        bool opened = false;
        double closeAfter = double.NaN;
        foreach (var sound in heard.Sounds)
        {
            if (!OpenFPS.Sound.CarDoor.TryParseKey(sound.SynthKey, out bool closing)) continue;
            if (closing) closeAfter = sound.DelaySeconds;
            else if (!opened) (opening, opened) = (sound, true);
        }
        if (!opened || !(closeAfter > opening.DelaySeconds)) return;
        double now = double.IsNaN(nowSeconds) ? NowSeconds() : nowSeconds;
        _doorsHeard.Enqueue(new DoorHeard(heard.SourceEntityId, opening.Position,
                                          now + opening.DelaySeconds, closeAfter - opening.DelaySeconds));
    }

    // The doors heard since the last tick join those open; a door shut is forgotten.
    private void TakeDoorsHeard(double now)
    {
        while (_doorsHeard.TryDequeue(out var heard))
        {
            if (!_doorsOpen.TryGetValue(heard.Car, out var open)) _doorsOpen[heard.Car] = open = new List<DoorHeard>();
            open.Add(heard);
        }
        foreach (var (car, open) in _doorsOpen.ToList())
        {
            open.RemoveAll(d => now - d.At >= d.CloseAfter);
            if (open.Count == 0) _doorsOpen.Remove(car);
        }
    }

    // Draws a vehicle's mounted body parts (swinging with their doors when open) and its open door panels, each the
    // door on its latch's side nearest where its sound was.
    private void AddDoors(int car, CarFittings.Fit fit, Vector3 at, Quaternion turn, double now, List<Part> parts)
    {
        _doorsOpen.TryGetValue(car, out var open);
        float[]? angles = null;
        Quaternion back = Quaternion.Conjugate(turn);
        if (open != null)
        {
            angles = new float[fit.Doors.Count];
            foreach (var door in open)
            {
                int i = CarFittings.DoorAt(fit.Doors, Vector3.Transform(door.Latch - at, back), CarLights.LatchToMiddle);
                if (i < 0) continue;
                angles[i] = MathF.Max(angles[i], CarLights.DoorAngle(now - door.At, door.CloseAfter));
            }
        }
        if (fit.Mounted is { Count: > 0 } mounted)
            for (int m = 0; m < mounted.Count; m++)
            {
                var piece = mounted[m];
                var (partAt, partTurn) = piece.Door >= 0 && angles != null && piece.Door < angles.Length
                    ? CarFittings.Swing(fit.Doors[piece.Door], angles[piece.Door])
                    : (Vector3.Zero, Quaternion.Identity);
                parts.Add(new Part(MountedKey + m, PartKind.Mounted, piece.Shape.BoundsMax - piece.Shape.BoundsMin,
                                   partAt, partTurn, default, 0f, Shape: new PartShape(piece.Shape), Slot: piece.Slot,
                                   CastsShadow: false));
            }
        if (open == null) return;
        foreach (var door in open)
        {
            int i = CarFittings.DoorAt(fit.Doors, Vector3.Transform(door.Latch - at, back), CarLights.LatchToMiddle);
            if (i < 0) continue;
            CarFittings.Swung(fit.Doors[i], CarLights.DoorAngle(now - door.At, door.CloseAfter), DoorKey + 2 * i,
                              CarLights.Inside, parts);
        }
    }

    private const int MaxDoorsHeard = 32;

    // A door's parts are keyed from here, clear of the lamps' and mounted body parts'.
    private const int DoorKey = 100;
    private const int MountedKey = 10_000;

    // The car lights where their cars are shown, into a list kept from frame to frame.
    private IReadOnlyList<CarLights.Light> Carried(IReadOnlyList<CarLights.Light>? lights, float progress)
    {
        _shownLights.Clear();
        if (lights != null)
            for (int i = 0; i < lights.Count; i++)
            {
                var light = lights[i];
                var (at, axis) = _glide.Carried(CarLights.BodyOf(light.Key), light.At, light.Axis, progress);
                _shownLights.Add(light with { At = at, Axis = axis });
            }
        return _shownLights;
    }

    /// <summary>
    /// Draws the vehicles' beams as spots, the nearest shadowed, and their flashes as points, beside the street lamps'
    /// shadowed spots: each keeps its light while it is drawn, and a light no longer wanted is taken away.
    /// <paramref name="drawn"/> is the scene's own record. <paramref name="beamShadows"/> false draws every beam
    /// unshadowed, as a lower picture quality does.
    /// </summary>
    public static void DrawCarLights(Scene scene, IReadOnlyList<CarLights.Light> lights, Dictionary<long, int> drawn,
                                     bool beamShadows = true)
    {
        foreach (var (key, id) in drawn)
        {
            bool wanted = false;
            for (int i = 0; i < lights.Count && !wanted; i++) wanted = lights[i].Key == key;
            if (wanted) continue;
            scene.RemoveSpot(id);
            drawn.Remove(key);
        }
        scene.CensusKind = "beam";
        for (int i = 0; i < lights.Count; i++)
        {
            var light = lights[i];
            drawn.TryGetValue(light.Key, out int id);
            int made = light.IsSpot
                ? scene.Spot(id, light.At, light.Axis, light.Candela, light.InnerRadians, light.OuterRadians,
                             light.FalloffMetres, light.Colour, light.Shadows && beamShadows)
                : scene.Point(id, light.At, light.Candela, light.FalloffMetres, light.Colour);
            if (made != 0) drawn[light.Key] = made;
        }
    }

    /// <summary>Points the camera: a vertical field of view of 60 degrees, as a first-person game's.</summary>
    public static void Look(Scene scene, Pose pose) => scene.Camera(pose.Eye, pose.Eye + pose.Forward);

    /// <summary>The sun's shadow map and the ambient occlusion a quality sets, at a scene's start and again at the next
    /// frame after the setting changes (docs/GRAPHICS.md, stage 9).</summary>
    private static void ApplyQuality(Scene scene, Pictures.QualityKnobs knobs)
    {
        scene.SunShadows(knobs.SunShadowMap, knobs.SunCascades, knobs.SunFarMetres);
        scene.AmbientOcclusion(knobs.AmbientOcclusion);
    }

    /// <summary>
    /// The default light for a scene made without a world's hour: noon at the equinox, when the sun is at its
    /// year's middle height (docs/GRAPHICS.md, stage 2's pictures and tests).
    /// </summary>
    public static void Build(Scene scene) => Build(scene, LightAt(12f, AirLayers.EquinoxDay));

    /// <summary>
    /// The scene's camera exposure, its light, its clear sky, its sun's shadows and ambient occlusion, for a picture
    /// at a known moment. The sky is made here on the calling thread, which is the picture instrument's; the client
    /// makes it on a niced thread. With a world and an eye, the sky's light on each surface is scaled by how much of the
    /// sky it sees (SkyMap), and the exposure is the eye's where it stands, looking along <paramref name="forward"/>.
    /// With lamps, those the client would draw from the eye at <paramref name="hour"/> are lit. With fires, they are
    /// drawn and their light is taken into the exposure. <paramref name="land"/> false draws the lamps to their
    /// fittings' whole reach, for the instruments that compare the two (LampField.Choose). A dry wet map goes with the
    /// sky map, which reads which surfaces are covered from it, unless <paramref name="dry"/> is false and the caller hands
    /// the shaders its own. Gives the exposure set, EV100.
    /// </summary>
    public static float Build(Scene scene, SkyLight light, TriangleWorld? world = null, Vector3 eye = default,
                              LampField? lamps = null, float hour = 12f, FireFlames.Frame? fires = null, bool land = true,
                              Vector3 forward = default, bool dry = true, ExposureMode mode = ExposureMode.Eye)
    {
        Apply(scene, light);
        var on = lamps?.On(AmbientLux(light), hour < 12f);
        var sky = ClearSky.Make(light.SunTo, ClearSky.CubeSize, Bands, on == null ? null : ClearSky.GlowOf(on, eye));
        var lit = lamps?.Choose(eye, AmbientLux(light), hour < 12f, world, land) ?? LampField.None;
        if (lit.Lamps.Count > 0)
            Light(scene, lit.Lamps, new Dictionary<(int, Vector3, float, bool), int>(), lit.Faint,
                  Pictures.Knobs(Pictures.Quality).ShadowedLamps);
        RainLights(scene, lit.Lamps, light, eye);
        if (fires != null)
        {
            if (!DrawFires(scene, fires, new FireDrawing(), out string why))
                Serilog.Log.Warning("Graphics: the fires were refused: {Why}", why);
            scene.FiresLook(0f, FireLight.Colour);
        }
        var view = world == null ? null : SkyView.SightOf(world, eye, light, forward, sky.HorizontalLux);
        var sight = view is null ? null : view with { PoolLux = lit.PoolLux };
        double fireLux = fires?.EyeLux ?? 0.0;
        float ev = (float)Photometer.TargetEv100(mode, light, sky.HorizontalLux, lit.EyeLux + fireLux, sight);
        scene.ExposureEv100(ev);
        var (white, whiteLux) = WhiteOf(light, sky.HorizontalLux, lit, fireLux, sight ?? Photometer.Sight.Open);
        scene.ChromaticAdaptation(WhiteBalance.Rows(white, WhiteBalance.Degree(whiteLux)));
        scene.NightAdaptation(NightStep(light, sky.HorizontalLux, lit.EyeLux + fireLux, sight));
        scene.SkyCube(sky.Size, sky.Faces, sky.RadianceSh, aureole: sky.Aureole);
        scene.HiddenLight(HiddenLightOf(light, sky));
        ApplyQuality(scene, Pictures.Knobs(Pictures.Quality));
        if (world != null)
        {
            var map = SkyMap.Build(world, eye, lamps: on);
            CoveredDaylight.Add(map, world, eye, DaylightOf(light, sky.HorizontalLux, sky.HorizontalColour));
            scene.SkyCells(map, map.Halves());
            if (dry)
            {
                var wet = WetMap.Build(world, eye);
                if (scene.WetCells(wet.Halves(), wet.Size)) scene.Wet(Wetness.Of(0f, 0f, Vector2.Zero, wet));
            }
        }
        return ev;
    }
}
