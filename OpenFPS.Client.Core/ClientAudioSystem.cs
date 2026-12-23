using System.Collections.Concurrent;
using System.Numerics;
using OpenFPS.Client.Services;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using Serilog;
using OpenFPS.Acoustics;
using OpenFPS.Environment;
using OpenFPS.Materials;
using OpenFPS.Models;

namespace OpenFPS.Client.Core;

/// <summary>
/// The game's side of its audio world (docs/SOUND_LIBRARY_BOUNDARY.md, stage 7): it fills the world's sources from
/// the client's snapshot once a frame (<see cref="SnapshotSources"/>), says where the local player is, runs the
/// game's own sound features (the one-off sounds the server reports, the beacons, the driving aids, the birds) at
/// their places in the frame, names the place the player stands in, and turns the session's events (a footfall, a
/// packet of somebody talking, a model edited) into the world's. The sound itself is <see cref="AudioWorld"/>'s.
///
/// <para>Threading: with <c>threaded</c> (both game heads) the pass runs on an "AudioUpdate" thread at
/// <see cref="UpdateHz"/>; the game loop only publishes the newest <see cref="Handoff"/> and every call it makes
/// on the audio side is a command applied, in call order, before that thread's next pass. Without it (a test, the
/// warm-up) <see cref="Update"/> runs the pass on the calling thread, as before.</para>
/// </summary>
public sealed class ClientAudioSystem : IAudioHost, IDisposable
{
    private readonly AudioEngineFacade _audio;
    private readonly LocalPlayerState _state;
    private readonly DrivingAids _drivingAids;
    private readonly BeaconAids _beacons;
    private readonly AudioWorld _world;
    /// <summary>Beacon categories, policies and the player's switches. See BeaconAids.</summary>
    public BeaconAids Beacons => _beacons;
    /// <summary>The driver's cues and readout. See DrivingAids.</summary>
    public DrivingAids Driving => _drivingAids;

    /// <summary>One game-loop tick handed to the audio update thread: the snapshot and the listener the pass
    /// places from, whether the ears are at the camera, the body's shelter and material, the rider the driving aids
    /// read, the player's own id and the clock. Immutable; the thread takes the newest, so a tick that arrives
    /// mid-pass supersedes an older one. Written by the game loop, read by the audio update thread.</summary>
    public sealed record Handoff(WorldSnapshot World, ListenerState Listener, bool Camera, float BodyShelter,
                                 string Material, DrivingAids.Rider Rider, int OwnId, double Now);

    /// <summary>The place the last pass worked out: the region and room ids, whether it is indoors and the spoken
    /// name. One whole reading, published by the audio update thread for the game loop's announcements
    /// (AnnounceZoneChanges, AnnounceStairs); the loop copies it into the player's own state.</summary>
    public sealed record Place(int RegionId, int RoomId, bool Indoor, string Name);
    private Place? _place;

    /// <summary>The driver's readout, lane assist's steer and the stalk as the last pass left them. One record,
    /// written whole by the audio update thread, read by the game loop (the Z readout, the input's indicator).</summary>
    private sealed record DrivingOutput(string? Readout, float? AssistSteer, int Indicator);
    private DrivingOutput _drivingOutput = new(null, null, 0);

    /// <summary>Whether the pass runs on a thread of its own; see the class comment.</summary>
    private readonly bool _threaded;

    /// <summary>Everybody else's steps, when the audio update thread runs them beside its pass: the session
    /// hands its OtherBodies here, and the step is heard in the same handoff that noticed the foot fall.</summary>
    internal OtherBodies? Bodies { get; set; }

    /// <summary>Whether the audio update thread updates <see cref="Bodies"/>, so the game loop must not.</summary>
    internal bool OwnsOtherBodies => _threaded && Bodies != null;

    private Thread? _audioThread;
    private readonly AutoResetEvent _audioWake = new(false);
    private readonly object _audioStart = new();
    // The loop's calls, in order, applied before the next pass; only that thread drains it. The timestamp is the
    // call's, so the wait between a call and the pass that applies it can be reported.
    private readonly ConcurrentQueue<Command> _commands = new();
    private sealed record Command(long EnqueuedAt, Action Work);
    // The newest handoff and the number it was published under, swapped whole: a thread that reads the two apart
    // could do an older handoff under a newer tick's name.
    private sealed record Published(long Version, Handoff Handoff);
    private Published? _published;
    private long _handoffVersion, _handoffDone, _passDone;
    private volatile bool _stopping;
    // Set once the session disposes the system: a loop still pumping at app exit must not restart the thread or
    // place after the engine it places through is gone.
    private volatile bool _disposed;
    // The handoff being done: the only listener, rider and clock the pass and its commands read. Written and read
    // on the audio update thread (the caller's, without one).
    private Handoff? _pass;

    // Timing only: how long commands waited between the loop's call and the pass that applied them (--busy-street).
    private long _commandWaitTicks, _commandWaitWorstTicks, _commandWaitSumTicks, _commandsRun;
    internal double LabCommandWaitLastMs => Volatile.Read(ref _commandWaitTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    internal double LabCommandWaitWorstMs => Volatile.Read(ref _commandWaitWorstTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    internal double LabCommandWaitMeanMs
    {
        get
        {
            long run = Volatile.Read(ref _commandsRun);
            return run == 0 ? 0 : Volatile.Read(ref _commandWaitSumTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / run;
        }
    }
    internal long LabCommandsRun => Volatile.Read(ref _commandsRun);

    /// <summary>The audio world this system is the host of.</summary>
    public AudioWorld World => _world;

    /// <summary>The short sounds the server reports (WorldAudioEvent), decoded into the world's one-off sounds.</summary>
    public WorldAudioPlayer WorldAudio { get; }

    /// <summary>This frame's sources, from the snapshot: what the audio world reads of the entities.</summary>
    private readonly SnapshotSources _sources = new();

    /// <summary>The snapshot before this frame's, for the rooms that moved.</summary>
    private WorldSnapshot? _previous;

    /// <summary>The client's own moving air, built from its snapshot off the placement thread (AirFeed).</summary>
    private readonly AirFeed _airFeed = new();

    /// <summary>The leaf-litter layer the client seeds from the same ground its move and sound use, so a
    /// footstep or a tyre on litter reads its top layer. Null with the lever off, when nothing moves.</summary>
    private LitterField? _litter;
    private Task<LitterField>? _litterSeed;
    private Task? _litterStep;
    private double _litterSteppedAt = double.NegativeInfinity;
    private bool _movingAir;

    /// <summary>The material bare leaves are registered under, read from the table's property: a footstep on the
    /// litter's top plays that material's recording, as it would under a tree.</summary>
    private static readonly string LeavesMaterial =
        AcousticRegistry.KnownMaterials().FirstOrDefault(m => AcousticRegistry.IsLeaves(m)) ?? "";

    /// <summary>Other bodies' steps waiting for this frame's audio update, and the list being played. A step's
    /// path is the audio's work (part 3a's placement), not the game loop's per-body pass: the first pass after
    /// a load makes every walking body's first step at once, and done in OtherBodies.Update it held the loop
    /// for most of a second. The entry only queues; <see cref="Update"/> plays them before its own work, in
    /// the same iteration, the same snapshot and the same order, so the step sounds where and when it did.</summary>
    private List<OtherStep> _queuedSteps = new(128);
    private List<OtherStep> _playingSteps = new(128);
    private readonly object _queuedStepsLock = new();
    private readonly record struct OtherStep(Vector3 Position, string Material, string Variant, StepSlope Slope, int BodyId);

    // Timing only: what the queued steps took of the audio update's time, and how many (--city-load). Read by
    // the lab's loop from the audio update thread, so the time is published as whole ticks.
    private long _otherStepsLastTicks;
    internal double LabOtherStepsLastMs => Volatile.Read(ref _otherStepsLastTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    private int _otherStepsLastCount;
    internal int LabOtherStepsLastCount { get => Volatile.Read(ref _otherStepsLastCount); private set => Volatile.Write(ref _otherStepsLastCount, value); }

    /// <summary>
    /// The audio update's cap, here so both heads share it (<see cref="AudioWorld.UpdateHz"/>). Their loop polls the
    /// network at about 200 Hz (a 5 ms sleep); nothing in the update resolves faster than a frame.
    /// </summary>
    public const double UpdateHz = AudioWorld.UpdateHz;
    private readonly UpdateThrottle _throttle = new(UpdateHz);
    /// <summary>Seconds since this system was built. A stopwatch in the game; a test hands in its
    /// own, so it can tick the throttled update and step past the engine hold without sleeping.</summary>
    private readonly Func<double> _now;

    /// <summary>The player's own entity, set at spawn: the rays leave it out, and a player on the wire
    /// never blips or is heard at its own ears. The game loop sets it and the audio update thread reads it
    /// (a whole int); the handoff also carries it so a pass cannot see a newer spawn than its listener.</summary>
    public int OwnEntityId
    {
        get => _world.OwnEntityId;
        set => _world.OwnEntityId = value;
    }

    /// <summary>True while the microphone is open (V). The session sets it and the audio update reads it (a whole
    /// bool).</summary>
    public bool OwnVoiceLive
    {
        get => _world.OwnVoiceLive;
        set => _world.OwnVoiceLive = value;
    }

    /// <summary>With <paramref name="prewarm"/> false the city's doors are not rendered in the background
    /// at start: a session with no sound has nothing to play them on. With <paramref name="threaded"/> the pass
    /// runs on an audio update thread of its own, as both game heads run it; a test, the warm-up and the lab's
    /// benches keep it on the calling thread.</summary>
    public ClientAudioSystem(AudioEngineFacade audio, SoundMappingService sounds, LocalPlayerState state, bool prewarm = true,
                             bool threaded = false)
        : this(audio, sounds, state, StopwatchClock(), prewarm: prewarm, threaded: threaded) { }

    /// <summary>For tests: the same system on a clock the caller controls.</summary>
    /// <param name="audio">The engine to play through.</param>
    /// <param name="sounds">The recorded sounds by material and action.</param>
    /// <param name="state">The local player.</param>
    /// <param name="clock">Seconds, as the test steps them.</param>
    /// <param name="manualAcoustics">The acoustic worker runs no thread: the test steps it between
    /// updates (<see cref="AsyncAcousticWorker.StepForTest"/>), the rain survey runs in place, and no
    /// door or thunder renders start in the background. For the emitter-stream replay, which must come
    /// out the same on every run.</param>
    /// <param name="seed">Seeds what the game leaves to chance (birds, near rain drops, a footstep's
    /// jitter). Null: unseeded, as in the game.</param>
    /// <param name="prewarm">Render the city's doors in the background at start (<see cref="WorldAudioPlayer"/>).
    /// A test that plays no door has no use for minutes of a core.</param>
    /// <param name="beacons">The beacon choices; null reads the player's beacons.json. A lab render passes
    /// its own, so the player's settings neither colour it nor are written.</param>
    /// <param name="threaded">Run the pass on the audio update thread, as the game does.</param>
    internal ClientAudioSystem(AudioEngineFacade audio, SoundMappingService sounds, LocalPlayerState state,
                               Func<double> clock, bool manualAcoustics = false, int? seed = null, bool prewarm = true,
                               BeaconPreferences? beacons = null, bool threaded = false)
    {
        _now = clock;
        _audio = audio;
        _state = state;
        _threaded = threaded;
        _world = new AudioWorld(audio, sounds, this, clock, manualAcoustics, seed, prewarm);
        // The game's features place their voices through the world's registry, heard by its worker's answers.
        _drivingAids = new DrivingAids(audio) { Voices = _world.Voices };
        // A beacon behind a wall is not blipped: the world's acoustics.
        _beacons = new BeaconAids(audio, beacons, acoustics: _world.Acoustics) { Voices = _world.Voices, Worker = _world.AcousticWorker };
        // A placed beacon whose category is off has no voice.
        _sources.Silenced = def => def.Type == EntityType.Beacon && !_beacons.IsOn(def.Identity.BeaconCategory);
        // The wire's events, decoded into the world's one-off sounds.
        WorldAudio = new WorldAudioPlayer(_world.OneOffs);
    }

    private static Func<double> StopwatchClock()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        return () => clock.Elapsed.TotalSeconds;
    }

    /// <summary>
    /// Called every frame from the game loop: the frame's sources from <paramref name="world"/> and the listener as
    /// it is now, in one immutable <see cref="Handoff"/>. With a thread the handoff is published and the audio
    /// update thread does the pass at <see cref="UpdateHz"/>; without one (a test, the warm-up) the pass runs here,
    /// throttled the same way. The snapshot is the world input as it is: immutable once built, which the acoustic
    /// worker's own thread needs.
    /// </summary>
    public void Update(WorldSnapshot world)
    {
        if (_disposed) return;
        var handoff = new Handoff(world, ListenerOf(), Camera != null, _state.ShelterFactor, _state.CurrentMaterial,
                                  new DrivingAids.Rider(_state.VisualPosition, _state.EyeHeight, _state.IsRiding,
                                                        _state.RidingControls, _state.RidingEntityId),
                                  OwnEntityId, _now());
        if (!_threaded) { RunHere(handoff); return; }
        EnsureAudioThread();
        long version = Interlocked.Increment(ref _handoffVersion);
        Volatile.Write(ref _published, new Published(version, handoff));
        _audioWake.Set();
    }

    /// <summary>The pass on the calling thread, throttled: the steps that landed, then the frame.</summary>
    private void RunHere(in Handoff handoff)
    {
        _pass = handoff;
        long stepsAt = System.Diagnostics.Stopwatch.GetTimestamp();
        using (OpenFPS.Geometry.PerfProbe.Measure("audio.steps"))
            PlayQueuedOtherSteps();
        Volatile.Write(ref _otherStepsLastTicks, System.Diagnostics.Stopwatch.GetTimestamp() - stepsAt);
        if (!_throttle.ShouldRun(handoff.Now)) return;
        DoPass(handoff);
        // The caller is the only thread here (a test, the warm-up): the place is copied as the session's loop
        // copies it, so the state reads after an update as it always did.
        PublishPlaceTo(_state);
    }

    /// <summary>The pass itself: the frame's sources, the air built round the ears, the litter, then the world.</summary>
    private void DoPass(in Handoff handoff)
    {
        var world = handoff.World;
        // The previous snapshot, kept before assigning: comparing `world` with the last after it compared it
        // with itself and silently disabled the moving-region check. The two may also be the same object (an
        // unchanged world), and a zero delta is then right.
        _previous = _sources.Filled ? _sources.World : null;
        using (OpenFPS.Geometry.PerfProbe.Measure("audio.refill"))
            _sources.Refill(world);
        _movingAir = AirFeed.Enabled(_audio.Lab);
        // The air is built round the ears, the camera's when it is up.
        using (OpenFPS.Geometry.PerfProbe.Measure("audio.air"))
            _airFeed.Update(world, handoff.Listener.Feet + new Vector3(0f, handoff.Listener.EyeHeight, 0f), _audio.Weather,
                            _movingAir, handoff.Now);
        using (OpenFPS.Geometry.PerfProbe.Measure("audio.litter"))
            UpdateLitter(world, handoff.Now);
        _sources.LitterCover = _movingAir ? LitterCoverAt : null;
        _sources.Litter = _movingAir ? _litter : null;
        _world.Tick(world, _sources);
    }

    /// <summary>Starts the audio update thread at the first world's first tick; it takes the newest handoff only.</summary>
    private void EnsureAudioThread()
    {
        if (_audioThread != null) return;
        lock (_audioStart)
        {
            if (_audioThread != null) return;
            // Whatever was published before the thread is the loop's business: it starts on the newest tick. A
            // place from the map just left is no place here until this world's first pass says one.
            _handoffDone = Volatile.Read(ref _handoffVersion);
            _passDone = _handoffDone;
            Volatile.Write(ref _place, null);
            _throttle.Arm();
            _audioThread = new Thread(AudioLoop) { IsBackground = true, Name = "AudioUpdate" };
            _audioThread.Start();
        }
    }

    /// <summary>
    /// The audio update thread: each wake applies the loop's commands in call order, runs everybody else's steps,
    /// and does the pass when its cap is due. A handoff that arrived while the last was being done supersedes it,
    /// so work never queues behind an older snapshot.
    /// </summary>
    private void AudioLoop()
    {
        while (true)
        {
            _audioWake.WaitOne();
            if (Volatile.Read(ref _published) is { } newest) _pass = newest.Handoff;
            DrainCommands();
            if (_stopping) return;
            while (!_stopping)
            {
                if (Volatile.Read(ref _published) is not { } published) break;
                long version = published.Version;
                if (Interlocked.Read(ref _handoffDone) >= version) break;
                var handoff = published.Handoff;
                _pass = handoff;
                try
                {
                    DrainCommands();
                    if (Bodies is { } bodies)
                        using (OpenFPS.Geometry.PerfProbe.Measure("audio.others"))
                            bodies.Update(handoff.World, handoff.OwnId);
                    long stepsAt = System.Diagnostics.Stopwatch.GetTimestamp();
                    using (OpenFPS.Geometry.PerfProbe.Measure("audio.steps"))
                        PlayQueuedOtherSteps();
                    Volatile.Write(ref _otherStepsLastTicks, System.Diagnostics.Stopwatch.GetTimestamp() - stepsAt);
                    if (_throttle.ShouldRun(handoff.Now))
                    {
                        DoPass(handoff);
                        Interlocked.Exchange(ref _passDone, version);
                    }
                }
                catch (Exception ex) { Serilog.Log.Error(ex, "Audio update: a tick failed."); }
                Interlocked.Exchange(ref _handoffDone, version);
            }
        }
    }

    /// <summary>Applies the loop's calls, in the order made, before the next pass.</summary>
    private void DrainCommands()
    {
        while (_commands.TryDequeue(out var command))
        {
            long wait = System.Diagnostics.Stopwatch.GetTimestamp() - command.EnqueuedAt;
            Volatile.Write(ref _commandWaitTicks, wait);
            if (wait > Interlocked.Read(ref _commandWaitWorstTicks))
                Interlocked.Exchange(ref _commandWaitWorstTicks, wait);
            Interlocked.Increment(ref _commandsRun);
            Interlocked.Add(ref _commandWaitSumTicks, wait);
            try { command.Work(); }
            catch (Exception ex) { Serilog.Log.Error(ex, "Audio update: a command failed."); }
        }
    }

    /// <summary>Queues a call for the audio update thread; without one (or while it stops) it runs here, as before.</summary>
    private void Enqueue(Action work)
    {
        if (_disposed) return;
        if (!_threaded || _audioThread == null || _stopping) { work(); return; }
        _commands.Enqueue(new Command(System.Diagnostics.Stopwatch.GetTimestamp(), work));
        _audioWake.Set();
    }

    /// <summary>Stops the audio update thread, after whatever is queued has been applied. Safe twice.</summary>
    internal void StopAudioThread()
    {
        var thread = _audioThread;
        if (thread == null) return;
        _stopping = true;
        _audioWake.Set();
        if (!thread.Join(5000)) Serilog.Log.Warning("Audio shutdown: the audio update thread did not stop within 5000 ms.");
        _audioThread = null;
        _published = null;
        _stopping = false;
        _audioWake.Reset();
        DrainCommands();
    }

    /// <summary>Nothing is placed after this: the session calls it before the audio engine is disposed.</summary>
    public void Dispose()
    {
        StopAudioThread();
        _disposed = true;
    }

    /// <summary>Whether the audio thread has done the latest published tick's pass; waits for it in tests and the lab.</summary>
    internal bool WaitAudioForTest(int timeoutMs = 5000)
    {
        if (!_threaded || _audioThread == null) return true;
        long version = Volatile.Read(ref _handoffVersion);
        var spin = new SpinWait();
        long until = System.Environment.TickCount64 + timeoutMs;
        while (System.Environment.TickCount64 < until)
        {
            if (Interlocked.Read(ref _handoffDone) >= version && Interlocked.Read(ref _passDone) >= version) return true;
            spin.SpinOnce();
        }
        return false;
    }

    /// <summary>A footstep's surface: snow lying under the open sky (AudioWorld.SurfaceAt), which buries the leaves;
    /// else litter's top layer when the lever is on, one lies there and the ground under it is open ground
    /// (<see cref="LitterField.LiesOn"/>).</summary>
    private string GroundMaterial(Vector3 at, string material)
    {
        string snow = _world.SurfaceAt(at, material);
        if (!string.Equals(snow, material, StringComparison.Ordinal)) return snow;
        return _movingAir && _litter != null && LitterField.LiesOn(material)
               && _litter.TryAt(at.X, at.Z, out var kind, out float cover, out _, out _, out _)
               && kind == LitterKind.LeafLitter && cover >= 0.5f
            ? LeavesMaterial : material;
    }

    private float LitterCoverAt(Vector3 at) => _litter?.CoverAt(at.X, at.Z) ?? 0f;

    /// <summary>Seeds the client's litter from its ground definitions off the frame, and steps it once a
    /// second with the world's weather and the bodies moving near the ear, both off this thread: a step is about a
    /// millisecond a square kilometre of cover, and this is where sounds are placed. The bodies are the moving air's
    /// last published list (AirFeed), copied here, so a bus lifts the leaves behind it; the air's shelter is the
    /// ear's and is not read. The leaves it lifts are heard by MovingLitter. With the lever off the layer is let go
    /// and nothing changes.</summary>
    private void UpdateLitter(WorldSnapshot world, double now)
    {
        if (!_movingAir)
        {
            _litter = null;
            _litterSeed = null;
            _litterStep = null;
            _litterSteppedAt = double.NegativeInfinity;
            return;
        }
        if (_litter == null)
        {
            if (_litterSeed == null)
            {
                var snapshot = world;
                _litterSeed = OpenFPS.Native.Platform.WorkPool.Current.Run(OpenFPS.Native.Platform.JobClass.Build, () => SeedLitter(snapshot), name: "Litter seed");
            }
            else if (_litterSeed.IsCompletedSuccessfully)
            {
                _litter = _litterSeed.Result;
                _litterSeed = null;
                _litterSteppedAt = now;
            }
            else if (_litterSeed.IsFaulted) _litterSeed = null;
            return;
        }
        RollLitter(_litter, world, now);
        if (_litterStep is { IsCompleted: false } || now - _litterSteppedAt < 1.0) return;
        float dt = (float)Math.Clamp(now - _litterSteppedAt, 0.25, 5.0);
        _litterSteppedAt = now;
        // The readers (a footstep's ground, a cover) read single cells while it runs, never a half-made list.
        var field = _litter;
        var wind = _audio.Weather.Wind;
        float rain = _audio.Weather.Runoff.RainMmPerHour;
        var movers = _audio.Weather.Air?.Field.Movers.ToArray();
        _litterStep = OpenFPS.Native.Platform.WorkPool.Current.Run(OpenFPS.Native.Platform.JobClass.Build, () => { field.Step(wind, air: null, now, dt, rain, movers); return true; }, name: "Litter step");
    }

    /// <summary>The moving vehicles' wheels over the leaves this frame, as the server rolls them (LitterSystem.Roll):
    /// they crush and throw the cells they cross at the next step, and MovingLitter hears them where they are on dry
    /// leaves. A body riding is not a vehicle; its vehicle rolls. A few dictionary reads a wheel.</summary>
    internal static void RollLitter(LitterField field, WorldSnapshot world, double now)
    {
        foreach (var snap in world.DynamicEntities)
        {
            if (snap.Definition is not { } def || def.RidingEntityId >= 0) continue;
            string sound = def.SoundEmitter.SoundId;
            if (SnowFootprints.Of(sound, onFoot: false) is { } wheels)
                field.Roll(snap.Id, now, snap.Transform.Position, snap.Transform.Rotation, wheels, SnowFootprints.TreadsOf(sound));
        }
        field.Rolled(now);
    }

    internal static LitterField SeedLitter(WorldSnapshot world)
    {
        var patches = new List<GroundPatch>();
        foreach (var snap in world.Entities.Values)
        {
            var terrain = snap.Definition?.Terrain;
            if (terrain == null || terrain.Posts < 2 || terrain.Cells.Length == 0) continue;
            float size = (terrain.Posts - 1) * terrain.Spacing;
            patches.Add(new GroundPatch(snap.Transform.Position.X - size * 0.5f,
                                        snap.Transform.Position.Z - size * 0.5f,
                                        terrain.Posts - 1, terrain.Posts - 1, terrain.Spacing,
                                        terrain.Cells, terrain.Materials));
        }
        patches.Sort(static (a, b) => a.X0 != b.X0 ? a.X0.CompareTo(b.X0) : a.Z0.CompareTo(b.Z0));
        // The crowns, hedges and woods drop theirs too, read from the same definitions the server placed.
        var sources = new List<LeafSource>();
        foreach (var snap in world.Entities.Values)
        {
            var def = snap.Definition;
            if (def == null || def.Collider.IsSolid || !AcousticRegistry.IsLeaves(def.Material.Material)) continue;
            sources.Add(LeafSource.Of(snap.Transform.Position, snap.Transform.Rotation, def.Collider.Size));
        }
        sources.Sort(static (a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
        return LitterField.Seed(patches, sources);
    }

    /// <summary>Called when a map starts loading and again at spawn (AudioWorld.NoteSceneLoading).</summary>
    public void NoteSceneLoading() => Enqueue(_world.NoteSceneLoading);

    /// <summary>Silences everything an entity made sound with, once the server says it is gone.</summary>
    public void ForgetEntity(int entityId) => Enqueue(() => _world.ForgetEntity(entityId));

    /// <summary>
    /// Silences the whole world, for leaving it: applied by the audio update thread if there is one, and the
    /// thread stops with the world so nothing is placed after it.
    /// </summary>
    public void LeaveWorld(IEnumerable<int> entityIds)
    {
        var ids = entityIds.ToArray();
        if (_threaded && _audioThread != null)
        {
            var done = new ManualResetEventSlim(false);
            _commands.Enqueue(new Command(System.Diagnostics.Stopwatch.GetTimestamp(), () =>
            {
                try { _world.LeaveWorld(ids); }
                finally { done.Set(); }
            }));
            _audioWake.Set();
            if (!done.Wait(5000))
                Serilog.Log.Warning("Audio: leaving the world waited 5000 ms for the audio update thread.");
            done.Dispose();
            StopAudioThread();
            return;
        }
        _world.LeaveWorld(ids);
    }

    /// <summary>
    /// A model was changed in the world editor (ModelUpdate): every voice playing it is stopped, and the
    /// next update starts it again from the new model, so the change is heard at once. The levels and
    /// headroom read from models are forgotten too, since they are the old model's. Returns the
    /// entities whose voices were restarted; the stopping is a command, in order with the rest.
    /// </summary>
    public List<int> ModelChanged(string kind, string id, WorldSnapshot snapshot)
    {
        var forget = new List<int>();
        var restarted = new List<int>();
        foreach (var (entityId, entity) in snapshot.Entities)
        {
            string sound = entity.Definition?.SoundEmitter.SoundId ?? "";
            // A loudspeaker is named beside the recording it plays, not in its sound id.
            if (kind == OpenFPS.Models.ModelLibrary.Kinds.Loudspeaker
                && id.Equals(entity.Definition?.SoundEmitter.Loudspeaker ?? "", StringComparison.OrdinalIgnoreCase))
            {
                forget.Add(entityId);
                restarted.Add(entityId);
                continue;
            }
            if (!OpenFPS.Models.Editing.ModelKinds.TryModelOfSound(sound, out var k, out var i)) continue;
            if (k != kind || !i.Equals(id, StringComparison.OrdinalIgnoreCase)) continue;
            forget.Add(entityId);
            restarted.Add(entityId);
        }
        Enqueue(() =>
        {
            _world.ModelsChanged();
            foreach (int entityId in forget) _world.ForgetEntity(entityId);
        });
        return restarted;
    }

    /// <summary>The map's level crossings, as the rails lie (null on a map without).</summary>
    public void SetCrossings(IReadOnlyList<CrossingRails>? crossings)
    {
        var rails = crossings?.Select(c =>
        {
            var (left, right) = c.RailPoints();
            return new RailCrossing(c.Centre, c.Along, c.HalfLengthMetres, left, right);
        }).ToArray();
        Enqueue(() => _world.SetCrossings(rails));
    }

    /// <summary>The map's sewer covers (null on a map without).</summary>
    public void SetCovers(IReadOnlyList<RoadCover>? covers)
    {
        var at = covers?.Select(c => new RoadCoverAt(c.Position, c.RadiusMetres, c.SunkMetres)).ToArray();
        Enqueue(() => _world.SetCovers(at));
    }

    /// <summary>The map's slab joints (null on a map without).</summary>
    public void SetJoints(IReadOnlyList<RoadJoint>? joints)
    {
        var at = joints?.Select(j => new RoadJointAt(j.Position, j.Ahead, j.HalfWidthMetres, j.SlotMetres, j.RecessMetres, j.Rises.ToArray())).ToArray();
        Enqueue(() => _world.SetJoints(at));
    }

    /// <summary>
    /// A 20 ms packet of somebody talking, into their stream (TalkerStream), which a voice at their mouth
    /// reads (AudioWorld's talkers). Decoded with the game's codec. Its ring and hold take their own lock, so
    /// the packet is taken on the loop's thread as it arrives; a stream's order is its sequence numbers'.
    /// </summary>
    public void ReceiveVoice(int senderId, ushort sequence, byte[] opusData)
        => _audio.TalkerStreams.For(senderId, OpenFPS.Client.Core.Platform.OpusVoiceDecoder.Create).Receive(sequence, opusData, _audio.Clock.Now);

    /// <summary>The short sounds the server reports, decoded where the world's one-off sounds live (the audio
    /// update thread), at the moment the radio said them.</summary>
    public void ReceiveWorldAudio(OpenFPS.Common.Networking.WorldAudioEvent message)
    {
        double now = _audio.Clock.Now;
        Enqueue(() => WorldAudio.Receive(message, now));
    }

    /// <summary>Forgets every one-off sound queued, for a map change.</summary>
    public void ClearWorldAudio() => Enqueue(WorldAudio.Clear);

    /// <summary>Renders every door the map can ask for, off the placement thread.</summary>
    public void PrewarmDoors(IEnumerable<string> keys)
    {
        var list = keys.ToArray();
        Enqueue(() => WorldAudio.PrewarmDoors(list));
    }

    /// <summary>The map's beacon rules: read by every pass, so the change is applied in order with them.</summary>
    public void SetBeaconPolicy(IEnumerable<string>? entries)
    {
        var list = entries?.ToArray();
        Enqueue(() => _beacons.SetMapPolicy(list));
    }

    /// <summary>/beacons ...: applied by the audio update thread, where the choices live; its answer is spoken
    /// from there (speech is safe from any thread).</summary>
    public void BeaconCommand(string[] args, Action<string> say) => Enqueue(() => say(_beacons.Command(args)));

    /// <summary>A picked thing's blip, heard where the beacons are placed; the answer (heard, or a wall in the way)
    /// is handed to the caller's line.</summary>
    public void PingBeacon(WorldSnapshot world, int id, TrackCategory category, Vector3 listener, int ownId, Action<bool> heard)
        => Enqueue(() => heard(_beacons.Ping(world, id, category, listener, ownId)));

    /// <summary>The soft tick from the body, heard from the camera: the body's own position, not the camera's.</summary>
    public void PingOwnBody(WorldSnapshot world, int ownId, Vector3 body, Vector3 camera)
        => Enqueue(() => _beacons.PingSelf(world, ownId, body, camera));

    /// <summary>The map's roads, as the driving aids plan by them.</summary>
    public void SetDrivingRoads(RoadMapData? roads) => Enqueue(() => _drivingAids.SetRoads(roads));

    /// <summary>K: lane assist on or off, applied where the aids run; the answer is spoken from there.</summary>
    public void ToggleDrivingAssist(Action<string> say)
        => Enqueue(() =>
        {
            _drivingAids.AssistEnabled = !_drivingAids.AssistEnabled;
            say(_drivingAids.AssistEnabled ? "Lane assist on." : "Lane assist off.");
        });

    /// <summary>J and L: the stalk, applied where the aids run; its answer is spoken from there.</summary>
    public void ToggleIndicator(int side, Action<string> say) => Enqueue(() => say(_drivingAids.ToggleIndicator(side)));

    /// <summary>What Z says while driving, as the last pass left it.</summary>
    public string? DrivingReadout => Volatile.Read(ref _drivingOutput).Readout;
    /// <summary>Lane assist's steer, as the last pass left it: the input adds it to the wheel.</summary>
    public float? AssistSteer => Volatile.Read(ref _drivingOutput).AssistSteer;
    /// <summary>The stalk as the last pass left it, which the input packet carries to the server.</summary>
    public int Indicator => Volatile.Read(ref _drivingOutput).Indicator;

    /// <summary>Somebody else's step: a sound left where it fell, and only one close enough to hear is
    /// made at all.</summary>
    public void OnPlayerFootstep(Vector3 pos, string mat, string var, StepSlope slope = StepSlope.Level)
        => OnPlayerFootstep(pos, mat, var, slope, bodyId: -1);

    /// <summary>...with <paramref name="bodyId"/>, whose foot it was: their own body is not a wall between
    /// their foot and you. The queued entry is the raw surface; the litter's top layer is read when it is played,
    /// where the air and the leaves live.</summary>
    public void OnPlayerFootstep(Vector3 pos, string mat, string var, StepSlope slope, int bodyId)
    {
        lock (_queuedStepsLock) _queuedSteps.Add(new OtherStep(pos, mat, var, slope, bodyId));
    }

    /// <summary>Plays the steps <see cref="OnPlayerFootstep"/> queued this frame, at the top of the audio
    /// update: the same iteration, before the update's own placement, as if the handler had done it in line,
    /// but counted with the audio update's work rather than the game loop's.</summary>
    private void PlayQueuedOtherSteps()
    {
        LabOtherStepsLastCount = 0;
        _world.PlayTracedOtherSteps();
        lock (_queuedStepsLock)
        {
            if (_queuedSteps.Count == 0) return;
            (_queuedSteps, _playingSteps) = (_playingSteps, _queuedSteps);
        }
        LabOtherStepsLastCount = _playingSteps.Count;
        foreach (var step in _playingSteps)
            _world.OtherFootstep(step.Position, GroundMaterial(step.Position, step.Material), StrideAccumulator.SlopeDb(step.Slope),
                                 StrideAccumulator.SlopePitch(step.Slope), step.BodyId);
        _playingSteps.Clear();
    }

    /// <summary>Your own step, which rides with you at a fixed offset from your head (AudioWorld.OwnFootstep).</summary>
    public void OnOwnFootstep(Vector3 pos, string mat, string var, StepSlope slope = StepSlope.Level)
    {
        if (_audio.Options.Trace) Log.Information("[FOOT] step {Slope} on {Mat} at {Pos}", slope, mat, pos);
        Enqueue(() => _world.OwnFootstep(pos, GroundMaterial(pos, mat), StrideAccumulator.SlopeDb(slope), StrideAccumulator.SlopePitch(slope)));
    }

    /// <summary>Your own landing: under your own head, and it stays there.</summary>
    public void OnOwnLand(Vector3 pos, string mat, string var) => Enqueue(() => _world.OnOwnLand(pos, _world.SurfaceAt(pos, mat), var));

    /// <summary>Somebody else's landing, where it fell.</summary>
    public void OnPlayerLand(Vector3 pos, string mat, string var) => Enqueue(() => _world.OnPlayerLand(pos, _world.SurfaceAt(pos, mat), var));

    /// <summary>The listening-level calibration's voice (AudioWorld.PlayReferenceVoice).</summary>
    public void PlayReferenceVoice(string soundId, float gainDb) => Enqueue(() => _world.PlayReferenceVoice(soundId, gainDb));

    public void StopReferenceVoice() => Enqueue(_world.StopReferenceVoice);

    /// <summary>The server reports a new material underfoot (StatsUpdate): it becomes the listener
    /// region's floor material.</summary>
    public void NotifyMaterialChange(string material) => Enqueue(() => _world.NotifyMaterialChange(material));

    // ── The audio world's host ──────────────────────────────────────────────────────────────────

    /// <summary>The listener the pass places from: the handoff's on the thread that owns one, so every place in one
    /// pass reads one moment; on the calling thread (a test) the state's own, as it was before the split, so a step
    /// between two updates is placed from where the body is then.</summary>
    ListenerState IAudioHost.Listener => _threaded ? _pass?.Listener ?? ListenerOf() : ListenerOf();

    /// <summary>The listener as the loop has it now, for the handoff: the camera's pose when it is up, else the
    /// body's. Called on the game loop only; the audio update thread reads the handoff.</summary>
    private ListenerState ListenerOf() => Camera is { } camera
        ? new()
        {
            // The ears at the camera (docs/OPEN_WORLD.md 7.1): every sound for ears is placed from the eye height
            // above Feet, so the camera is a second pose here and not a second engine. Body stays the body's.
            Feet = camera.At - new Vector3(0f, _state.EyeHeight, 0f),
            Body = _state.Position,
            EyeHeight = _state.EyeHeight,
            Rotation = Quaternion.CreateFromYawPitchRoll(camera.Yaw, camera.Pitch, 0f),
            Yaw = camera.Yaw,
            Velocity = Vector3.Zero,
            RidingId = -1,
            // Read at the camera, as the body's are at the body: it sounds as sheltered as where it is.
            Shelter = camera.Shelter,
            Indoor = Volatile.Read(ref _cameraIndoor),
            Away = true,
        }
        : new()
        {
            Feet = _state.VisualPosition,
            Body = _state.Position,
            EyeHeight = _state.EyeHeight,
            Rotation = _state.Rotation,
            Yaw = _state.Yaw,
            Velocity = _state.Velocity,
            RidingId = _state.RidingEntityId,
            Shelter = _state.ShelterFactor,
            Indoor = _state.IsIndoor,
        };

    /// <summary>The camera as one immutable object, swapped whole: the game loop writes it and the placement and
    /// footstep threads read it, and a place, a facing and a shelter read apart could be from two frames.</summary>
    public sealed record CameraPose(Vector3 At, float Yaw, float Pitch, float Shelter);

    private CameraPose? _camera;
    // Whether the room at the camera's ears is indoors: written by the audio update thread, read on the loop
    // that builds the next handoff's listener (a whole bool).
    private bool _cameraIndoor;

    /// <summary>The camera while it is up, else null with the ears on the body.</summary>
    public CameraPose? Camera => Volatile.Read(ref _camera);

    /// <summary>Where the audio camera is, ears there, or null with them on the body.</summary>
    public Vector3? CameraAt => Camera?.At;

    /// <summary>Puts the ears at the camera: its place, its facing (the body's convention, radians) and its shelter
    /// reading (the session's, taken at the camera as the body's is taken at the body).</summary>
    public void SetCamera(Vector3 at, float yaw, float pitch, float shelter)
    {
        // Raised just now: the body's reading until the first frame has read the camera's.
        if (Volatile.Read(ref _camera) == null) Volatile.Write(ref _cameraIndoor, _state.IsIndoor);
        Volatile.Write(ref _camera, new CameraPose(at, yaw, pitch, shelter));
    }

    /// <summary>Puts the ears back on the body.</summary>
    public void ClearCamera() => Volatile.Write(ref _camera, null);

    // The camera's place, written by the audio update thread, read by the game loop's camera readouts (one string,
    // whole).
    private string? _cameraRegion;

    /// <summary>The name of where the camera is, kept apart from the body's (<see cref="LocalPlayerState.CurrentRegion"/>
    /// goes on naming the body while the camera is up, so no walk of the camera announces a place the body
    /// did not enter). Null with the camera home.</summary>
    public string? CameraRegion => Volatile.Read(ref _cameraRegion);

    /// <summary>The last place the audio update thread worked out, read whole by the loop; null until the first pass.</summary>
    public Place? LastPlace => Volatile.Read(ref _place);

    /// <summary>The loop reads the last published place into the player's own state, so its announcements see one
    /// pass's region, room, indoors and name together.</summary>
    public void PublishPlaceTo(LocalPlayerState state)
    {
        if (Volatile.Read(ref _place) is not { } place) return;
        state.CurrentRegionId = place.RegionId;
        state.CurrentRoomId = place.RoomId;
        state.IsIndoor = place.Indoor;
        state.CurrentRegion = place.Name;
    }

    /// <summary>The floor under a point as the client's physics has it, not counting <paramref name="leaveOut"/>.</summary>
    float IAudioHost.GroundUnder(Vector3 at, int leaveOut)
        => PhysicsUtils.GetGroundHeight(_sources.World, at, leaveOut, out _);

    /// <summary>Once the listener is placed: the beacons and the driving aids, from the handoff's listener.</summary>
    void IAudioHost.ListenerPlaced(Vector3 ear, float earSpeed)
    {
        var world = _sources.World;
        var pass = _pass;
        double now = pass?.Now ?? _now();
        _beacons.EarSpeed = earSpeed;
        _beacons.Update(world, ear, now, pass?.OwnId ?? OwnEntityId);
        _drivingAids.Units = NavigationAids.Units;
        _drivingAids.Update(world, pass?.Rider ?? new DrivingAids.Rider(_state.VisualPosition, _state.EyeHeight,
                                                                        _state.IsRiding, _state.RidingControls, _state.RidingEntityId), now);
        // The loop's Z readout, lane assist and the input's indicator: one whole reading for the next frames.
        Volatile.Write(ref _drivingOutput, new DrivingOutput(_drivingAids.Readout, _drivingAids.AssistSteer, _drivingAids.Indicator));
    }

    /// <summary>Once the rooms are set: the rooms that moved (unless the map is new) and the place's name.</summary>
    void IAudioHost.RoomsSet(Vector3 ear, int listenerRegion, bool newRooms)
    {
        var world = _sources.World;
        if (world.AcousticMap != null && !newRooms)
        {
            // Regions that moved. Over the region list, not the world: walking every entity is six
            // thousand struct copies a frame on the city for six hundred regions, almost none movable.
            foreach (int regionId in world.RegionEntityIds)
            {
                if (world.Entities.TryGetValue(regionId, out var snap))
                {
                    if (_previous != null && _previous.Entities.TryGetValue(snap.Id, out var oldSnap))
                    {
                        if (Vector3.Distance(snap.Transform.Position, oldSnap.Transform.Position) > 0.1f ||
                            Math.Abs(Quaternion.Dot(snap.Transform.Rotation, oldSnap.Transform.Rotation)) < 0.999f)
                        {
                            OpenFPS.Acoustics.Systems.AcousticVolumeGenerator.UpdateRegion(world.AcousticMap, snap.Id, snap.Transform.Position, snap.Transform.Rotation, snap.Definition.Region.ToRoom());
                        }
                    }
                }
            }
        }
        UpdateAcousticState(world, ear, listenerRegion);
    }


    // ── The place's name ────────────────────────────────────────────────────────────────────────

    private void UpdateAcousticState(WorldSnapshot world, Vector3 eyePos, int regId)
    {
        var pass = _pass;
        // Two whole floats, each written by one thread at a time: the audio update sets them from the world and
        // the mapping at the pass reads them; the game loop writes the precipitation too, from the same weather.
        _state.Temperature = world.Temperature;

        _state.PrecipitationIntensity = world.PrecipitationIntensity * (1.0f - (pass?.BodyShelter ?? _state.ShelterFactor));

        // The place's name, by the boxes: in a doorway (the room on your side of it, for sound) you are
        // told you are in the doorway.
        int zone = _world.Acoustics.GetZoneAt(world, eyePos);
        bool camera = pass?.Camera ?? Camera != null;
        // The one reading, for the body or for the camera: whether the room at the ears is indoors.
        bool indoor = world.AcousticMap != null && world.AcousticMap.Regions.TryGetValue(regId, out var reg) && reg.IsIndoor;
        int roomId = 0;
        if (!camera) roomId = _world.Acoustics.GetRoomAt(world, eyePos);
        else Volatile.Write(ref _cameraIndoor, indoor);
        string name = NamedPlaces.NameOf(world, zone)
                      ?? NameOfPlace(world.AcousticMap, zone, pass?.Material ?? _state.CurrentMaterial,
                                     camera ? pass?.Listener.Shelter ?? _state.ShelterFactor : pass?.BodyShelter ?? _state.ShelterFactor);
        // A zone stops at its walls, so a doorway, the wall's own thickness, is in none: it is named
        // from the zones either side of it.
        if (name == UnderShelter) name = DoorwayName(world, eyePos) ?? name;
        if (camera) { Volatile.Write(ref _cameraRegion, name); return; }
        Volatile.Write(ref _cameraRegion, null);
        // One whole reading for the loop's announcements; the loop copies it into the player's state.
        Volatile.Write(ref _place, new Place(zone, roomId, indoor, name));
    }

    /// <summary>Start of the name of a roofed gap between zones, such as a doorway.</summary>
    internal const string DoorwayPrefix = "doorway";

    private Vector3 _doorwayAt = new(float.NaN);
    private string? _doorwayName;

    /// <summary>
    /// "doorway between A and B" when named zones lie within a doorway's depth either side of the
    /// listener, "doorway to A" for one, null for none. Looked up again only after a step.
    /// </summary>
    private string? DoorwayName(WorldSnapshot world, Vector3 at)
    {
        if (Vector3.DistanceSquared(at, _doorwayAt) < 0.01f) return _doorwayName;
        _doorwayAt = at;
        return _doorwayName = NameOfGap(world, at, p => _world.Acoustics.GetZoneAt(world, p));
    }

    internal static string? NameOfGap(WorldSnapshot world, Vector3 at, Func<Vector3, int> regionAt)
    {
        if (world.AcousticMap == null) return null;
        var names = new List<string>(2);
        foreach (float reach in DoorwayProbeMetres)
            foreach (var d in DoorwayProbeDirections)
            {
                int id = regionAt(at + d * reach);
                string? name = NamedPlaces.NameOf(world, id);
                if (name == null && id != AcousticConstants.GlobalRegionId && world.AcousticMap.Regions.TryGetValue(id, out var r)
                    && !string.IsNullOrWhiteSpace(r.FriendlyName)) name = r.FriendlyName;
                if (name != null && !names.Contains(name)) names.Add(name);
            }
        return names.Count switch
        {
            0 => null,
            1 => $"{DoorwayPrefix} to {names[0]}",
            _ => $"{DoorwayPrefix} between {names[0]} and {names[1]}",
        };
    }

    // A door frame and the wall it is in are under half a metre deep; a vestibule a little more.
    private static readonly float[] DoorwayProbeMetres = { 0.5f, 1.0f };
    private static readonly Vector3[] DoorwayProbeDirections =
        { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ };

    /// <summary>The name of a roofed spot no zone covers: a doorway between two rooms, a gap between
    /// two zones' boxes. A condition, not a place, so it is never announced on its own.</summary>
    internal const string UnderShelter = "Under Shelter";

    /// <summary>
    /// What to call where the listener stands. A named place says its name; everywhere else is named
    /// from the ground underfoot (the footstep probe's material), because stepping off the kerb is the
    /// most navigationally important fact on a city street and "outside" says nothing. The map-wide
    /// outdoor region is always in the acoustic map and is not a named place: its name is used only for
    /// ground the material table does not know.
    /// </summary>
    internal static string NameOfPlace(AcousticMap? map, int regionId, string material, float shelter)
    {
        Room? global = null;
        if (map != null && map.Regions.TryGetValue(regionId, out var reg))
        {
            if (regionId != AcousticConstants.GlobalRegionId && !string.IsNullOrWhiteSpace(reg.FriendlyName))
                return reg.FriendlyName;
            if (regionId == AcousticConstants.GlobalRegionId) global = reg;
        }
        if (shelter > 0.8f) return UnderShelter;
        string ground = OutdoorNameFor(material);
        if (ground == Outside && !string.IsNullOrWhiteSpace(global?.FriendlyName)) return global.Value.FriendlyName;
        return ground;
    }

    /// <summary>What to call open ground by its surface (the material's <see cref="MaterialProperties.GroundName"/>);
    /// <see cref="Outside"/> for a surface that has none.</summary>
    internal static string OutdoorNameFor(string material) => AcousticRegistry.GroundNameOf(material) ?? Outside;

    /// <summary>Open ground of no recognised surface, outside every zone.</summary>
    internal const string Outside = "outside";
}
