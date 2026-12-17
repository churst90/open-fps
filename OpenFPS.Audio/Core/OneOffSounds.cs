using System.Numerics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.Fmod;
using OpenFPS.Models;
using OpenFPS.Geometry;
using OpenFPS.Acoustics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Environment;

namespace OpenFPS.Audio.Core;

/// <summary>
/// Plays the one-off sounds the world reports (open-fps: a WorldAudioEvent, which its WorldAudioPlayer decodes):
/// knocks, rings, hisses, scrapes and the named models (shots, doors, speech, thunder). Render once, play by name: a sound's parameters
/// are its id, so it is synthesised the first time and found in the cache after. Then it is just a
/// sound, through the ordinary emitter path: a rendered latch behind a wall is muffled by the same
/// code that muffles a recorded one. Why the echoes are as they are: docs/CLIENT_NOTES.md, "One-off
/// sounds: why the echoes are as they are".
/// </summary>
public sealed class OneOffSounds
{
    /// <summary>A sound waiting for its moment. A latch precedes its own impact by twenty
    /// milliseconds; a shard lands a second and a half after the pane broke.</summary>
    private readonly struct Pending
    {
        public required TransientSound Sound { get; init; }
        public required string SoundId { get; init; }
        public required int SourceEntityId { get; init; }
        public required double DueAt { get; init; }
        /// <summary>An echo of another. It gets no echoes of its own: reflecting reflections is a
        /// second-order model without the geometry checks that go with one.</summary>
        public bool IsReflection { get; init; }
        /// <summary>The seed the sound was rendered from, so an echo can render its diffused copy.</summary>
        public int Seed { get; init; }
        /// <summary>What the surfaces an echo came off took from its bottom and its top, dB (zero or
        /// less; see ImageSource.SpecularBandLossDb). Zero for anything that is not an echo.</summary>
        public float EchoLowDb { get; init; }
        public float EchoHighDb { get; init; }
        /// <summary>An echo's level against its source, linear, and the source's own level. An echo is
        /// placed AS its source and then scaled by this, never by its own lowered level: see Play.</summary>
        public float CopyGain { get; init; }
        public float SourceLevelDb { get; init; }
        /// <summary>An echo's last point off a surface on its way to the ears: it is heard only while the way from
        /// there is clear (<see cref="KeepCopiesTrue"/>).</summary>
        public Vector3? Bounce { get; init; }
        /// <summary>A part of a strike's thunder. It stands for kilometres of lightning channel in one
        /// direction, so it is placed <see cref="SkyOffset"/> from the listener wherever the listener
        /// is, and gets only a sky sound's copies (see <see cref="MaxSkyRoomEchoes"/>).</summary>
        public bool Sky { get; init; }
        public Vector3 SkyOffset { get; init; }
        /// <summary>The one-off that moves as it plays which this sound is, or is a copy of (<see cref="FollowCopies"/>);
        /// zero for one that stays where it began.</summary>
        public int Group { get; init; }
        /// <summary>Which of its source's copies an echo is, the same each time they are found, and where its source
        /// was when it was found.</summary>
        public CopyKey Key { get; init; }
        public Vector3 SourceAt { get; init; }
        /// <summary>For a copy a worker found (<see cref="QueueHigherOrderEchoes"/>): the clock of the update that played its
        /// source. It is started that much early, so it is heard when the search done in line would have had it heard.</summary>
        public double? FoundFor { get; init; }
    }

    /// <summary>
    /// Which copy of a one-off an echo is, found again from wherever its source has moved to: the finder that placed it
    /// (<see cref="CopyFinder"/>), the surface or chain of surfaces it came off and how many, and which of a rough
    /// surface's scattered taps.
    /// </summary>
    internal readonly record struct CopyKey(CopyFinder Finder, int Surface, int Order, int Tap);

    /// <summary>What placed a copy: the room's mirrors and their washes, a facade further out, a copy of copies.</summary>
    internal enum CopyFinder : byte { None, RoomMirror, RoomWash, Facade, FacadeTap, Flutter }

    private readonly AudioEngineFacade _audio;
    private readonly SpatialAcoustics _acoustics;
    /// <summary>The bodies a copy's last leg is tested against (<see cref="Reaches"/>), kept between tests.</summary>
    private readonly List<AcousticBody> _stopBodies = new();
    private readonly List<Pending> _pending = new();
    private readonly HashSet<string> _registered = new();

    /// <summary>
    /// Ids being synthesised on a worker. Never on the game thread: three hundred people clapping is
    /// 170 ms of render, and the thread holding the clock must not stop for it. The event that found a
    /// new sound waits for it, and is dropped only past <see cref="MaxRenderLateness"/>.
    /// </summary>
    private readonly HashSet<string> _rendering = new();

    /// <summary>Sounds heard for the first time, waiting for the worker to hand back their buffer.</summary>
    private readonly List<Pending> _awaitingRender = new();

    /// <summary>
    /// How late a first hearing may play once its buffer is back, seconds. A stand of three hundred
    /// people clapping takes about 170 ms to render; later than this it is a clap in the wrong place.
    /// </summary>
    internal const double MaxRenderLateness = 0.12;

    /// <summary>
    /// The same for a pane of glass, whose break and landing are always first hearings and take
    /// 30-150 ms to simulate (GlassFracture): at the clap's allowance a window shot out on a slow machine
    /// was silent. A crash a few hundred milliseconds late is still the crash.
    /// </summary>
    internal const double GlassRenderLateness = 0.4;

    private static double LatenessFor(in TransientSound sound)
        => DoorModelOf(sound.SynthKey) is { } model ? model.Lateness
         : IsStrikeKey(sound.SynthKey) ? GlassRenderLateness
         : MaxRenderLateness;

    /// <summary>A struck thing's key or a dropped thing's (StruckThings, Drops): rendered here from its key, at its
    /// own render's level, and its own identity.</summary>
    private static bool IsStrikeKey(string? key)
        => key != null && (key.StartsWith(StruckThings.KeyPrefix, StringComparison.Ordinal)
                           || key.StartsWith(Drops.KeyPrefix, StringComparison.Ordinal));

    /// <summary>One simulated model's keys: their prefix, how a key renders (with the render's own peak, dB SPL at a
    /// metre, or 0 where the render keeps its own scale), and how late a first hearing of one may play.</summary>
    internal readonly record struct DoorModel(string Prefix, Func<string, int, (float[] Pcm, float Db)> Render, double Lateness);

    /// <summary>The simulated models, each rendered by its own key's prefix: a key no row names is not a door model,
    /// and nothing renders it as one (through the knob door's renderer a push bar's key gave sixteen samples of
    /// silence).</summary>
    internal static readonly DoorModel[] DoorModels =
    {
        new(KnobDoor.KeyPrefix, (k, rate) => (KnobDoor.RenderKey(k, rate, out float db), db), MaxRenderLateness),
        new(PushBarDoor.KeyPrefix, (k, rate) => (PushBarDoor.RenderKey(k, rate, out float db), db), MaxRenderLateness),
        new(SlidingDoor.KeyPrefix, (k, rate) => (SlidingDoor.RenderKey(k, rate, out float db), db), MaxRenderLateness),
        new(GlassDoor.KeyPrefix, (k, rate) => (GlassDoor.RenderKey(k, rate, out float db), db), MaxRenderLateness),
        new(LockCylinder.KeyPrefix, (k, rate) => (LockCylinder.RenderKey(k, rate, out float db), db), MaxRenderLateness),
        new(ElevatorDoor.KeyPrefix, (k, rate) => (ElevatorDoor.RenderKey(k, rate, out float db), db), MaxRenderLateness),
        // Not peak-normalised: its own scale is its level.
        new(CarWindow.KeyPrefix, (k, rate) => (CarWindow.RenderKey(k, rate), 0f), MaxRenderLateness),
        new(GlassFracture.KeyPrefix, (k, rate) => (GlassFracture.RenderKey(k, rate, out float db), db), GlassRenderLateness),
    };

    /// <summary>The model a key names, if it names one.</summary>
    internal static DoorModel? DoorModelOf(string? key)
    {
        if (key == null) return null;
        foreach (var m in DoorModels)
            if (key.StartsWith(m.Prefix, StringComparison.Ordinal)) return m;
        return null;
    }
    /// <summary>Finished renders with the rate each carries, which is registered as it is: a door
    /// prewarmed before the mixer existed may not be at the mixer's rate.</summary>
    private readonly System.Collections.Concurrent.ConcurrentQueue<(string Id, float[] Pcm, int Rate)> _rendered = new();

    /// <summary>The lab's view of registration: renders registered, the time they took in all and in the worst update,
    /// how many that update held, and the dearest single one.</summary>
    internal long LabRegistered;
    internal double LabRegisterMs, LabRegisterWorstUpdateMs, LabRegisterWorstOneMs;
    internal int LabRegisterWorstUpdateCount;


    /// <summary>
    /// A door model render's own peak, dB SPL at a metre, by key: what its full scale stands for, and
    /// the level it is placed at. The server's table figure is the model's median, a few decibels off a
    /// 1.4 m leaf or a worn character. Written on the render worker, read when the sound plays.
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, float> _fullScaleDb = new(StringComparer.Ordinal);

    // ── Thunder ─────────────────────────────────────────────────────────────────────────────────
    //
    // A strike arrives as one sound keyed by the whole flash (LightningStrike). Thunder.Render works it
    // out on a worker for where this listener stands, as a few parts, one per direction, each carrying
    // what the way did to it; each is placed SkyProxyMetres off in its direction, so the city round
    // the listener still blocks, bends and answers it.

    /// <summary>How far out a part of the thunder is placed, metres: the loudness law's largest
    /// reference distance, so its level at the ear is the peak it was rendered with. Nearer, the
    /// reference clamp would flatten strikes to one level (Loudness.Place).</summary>
    internal const float SkyProxyMetres = Loudness.MaxReferenceDistance;

    /// <summary>
    /// How many of the room's mirrors a part of the thunder gets (strongest first, no washes): a far
    /// source over a street is answered by the facade it shines on. Each copy is a voice for tens of
    /// seconds, so two, not a clap's twelve, and no flutter.
    /// </summary>
    internal const int MaxSkyRoomEchoes = 2;

    private readonly System.Collections.Concurrent.ConcurrentQueue<(LightningStrike Strike, double ReceivedAt, Vector3 Listener, List<Thunder.Part> Parts, long Ms, int Map)> _thunder = new();
    /// <summary>Raised by <see cref="Clear"/>: thunder rendered before it is not played.</summary>
    private int _mapGeneration;

    /// <summary>Copies of copies a worker has found, for the next update to queue: the sound they are of, what was found, the
    /// map and the clock it began on, and the direct path and reference distance they are placed against.</summary>
    private readonly System.Collections.Concurrent.ConcurrentQueue<(Pending Source, List<EarlyReflections.Arrival> Found, int Map, double At, float Direct, float Reference)> _higherFound = new();

    /// <summary>Copies found on a worker that were too late to play (their own travel time had passed), for the lab and the log.</summary>
    internal int HigherOrderLate;
    /// <summary>One-off buffers to let go of once they have played: each strike's thunder is rendered
    /// for one listener at one moment and never asked for again.</summary>
    private readonly List<(string Id, double At)> _releases = new();
    private Vector3 _lastListener;
    private OutdoorAir _air = Thunder.StandardAir;
    private float _earAboveGround = StandingEarHeight;

    /// <summary>A standing listener's ears above the ground, metres, until the host's listener says (open-fps's
    /// LocalPlayerState.StandingEyeHeight).</summary>
    internal const float StandingEarHeight = 1.7f;
    private int _thunderCount;

    /// <summary>
    /// How far a transient carries at most: a bound on cost only, past anything meant to be heard,
    /// since the provider fades the last quarter of a range. At 250 m the speedway's crowd of four
    /// hundred, 118 dB at 219 m, was faded out. The level's audible range decides the rest.
    /// </summary>
    internal const float MaxRange = 3000f;

    /// <summary>Where every one-off is given its id and declared as it starts: its audio world's registry,
    /// or one of its own on its own.</summary>
    public VoiceRegistry Voices { get; set; }

    /// <summary>The simulator's worker, for a one-shot's first answer. See
    /// <see cref="OpenFPS.Audio.Acoustics.AsyncAcousticWorker.TryGetNearby"/>.</summary>
    public OpenFPS.Audio.Acoustics.AsyncAcousticWorker? Worker { get; set; }

    /// <summary>
    /// The id the simulator files its answer for a sounding entity under (a talker, a one-shot's source): a
    /// question to the worker, never a voice, given by the registry (VoiceRegistry.ProbeFor). The per-frame
    /// pass asks only about things in the world, so without this a one-shot from a quiet place lived on the
    /// hand-rolled tracer (<see cref="AsyncAcousticWorker.TryGetNearby"/>).
    /// </summary>
    internal int SourceProbeId(int entityId) => Voices.ProbeFor(entityId);

    /// <summary>Asks the simulator about a sounding entity, at the point the sound leaves it.</summary>
    private void AskAbout(int entityId, Vector3 listener, Vector3 at)
        => Worker?.EnqueueRequest(new AcousticRequest
        {
            EntityId = SourceProbeId(entityId), ListenerPos = listener, SourcePos = at,
            SourceRadius = AudioEmission.MinOcclusionRadius, LeaveOut = entityId,
        });

    /// <summary>The simulator's answer for a sounding entity, if it has one for about this point and this
    /// ear, moved to it. A source going at <paramref name="speed"/> m/s keeps the answer asked from where it
    /// was while the next is on its way, as a car does (AcousticPathData.Answers).</summary>
    private bool TryAsked(int entityId, Vector3 at, Vector3 listener, out AcousticPathData path, float speed = 0f)
    {
        path = default;
        if (Worker == null || !Worker.TryGetDirectFor(SourceProbeId(entityId), at, speed, listener, ListenerSpeed, out var p)) return false;
        path = p with { ApparentPosition = p.ApparentPosition + (at - p.SourcePosition), SourcePosition = at };
        return true;
    }

    /// <param name="audio">The engine the sounds are registered with and submitted to.</param>
    /// <param name="acoustics">Where a sound's path is worked out until the simulator answers.</param>
    /// <param name="prewarm">Render a strike of thunder in the background now, and each map's doors and the cars'
    /// windows as the map arrives (the game). The emitter-stream replay builds six systems a run and wants neither the load
    /// nor renders landing whenever their threads finish.</param>
    public OneOffSounds(AudioEngineFacade audio, SpatialAcoustics acoustics, bool prewarm = true)
        : this(audio, acoustics, prewarm, null) { }

    internal OneOffSounds(AudioEngineFacade audio, SpatialAcoustics acoustics, bool prewarm, BackgroundWork? work)
    {
        _audio = audio;
        _work = work;
        Voices = new VoiceRegistry { Mixer = audio };
        _acoustics = acoustics;
        _prewarms = prewarm;
        if (!prewarm) return;
        PrewarmThunder();
        PrewarmDrops();
    }

    private readonly bool _prewarms;

    // What the world's dispose waits for: the door prewarm threads and the thunder renders. All of it is compute.
    private readonly BackgroundWork? _work;
    private volatile bool _closing;

    /// <summary>Stops starting renders; those running finish. Called by the world's dispose before it waits on them.</summary>
    internal void StopPrewarming() => _closing = true;

    /// <summary>
    /// A door model takes seconds of a core to render, far past <see cref="MaxRenderLateness"/>, so every render the
    /// map's doors can ask for is made as the map arrives (MapManifest.DoorRenderKeys, from DoorSystem.RenderKeys),
    /// <see cref="PrewarmThreads"/> at a time, in the order given, and kept on disk (<see cref="DoorRenderCache"/>):
    /// a published client ships them, and a client built here renders each once per build. A list made here of the
    /// city's door sizes left Albany's and Magnolia's doors silent on their first swing.
    /// </summary>
    public void PrewarmDoors(IEnumerable<string> keys)
    {
        if (!_prewarms || _closing) return;
        // The cars' windows after the first map's doors: every car has them, whatever the map.
        foreach (string key in keys.Concat(CarWindowKeys()))
            if (IsDoorModelKey(key) && _rendering.Add($"synth:{key}")) _toPrewarm.Enqueue(key);
        // Build jobs cut into steps of one door each, never a loop that holds a worker for the whole list: a pool
        // thread that finished a render took the next from its own queue first, so every other Task.Run (rain
        // survey, route build, a first-heard sound) waited for the doors (71 s on twelve cores; a CI login past a
        // 30-minute timeout, 2026-10-07). A step that has more to do goes to the back of the Build queue, so
        // whatever else was asked meanwhile runs between two doors.
        while (!_toPrewarm.IsEmpty && TryClaimPrewarmer())
        {
            var done = new System.Threading.Tasks.TaskCompletionSource();
            _work?.Track("Door prewarm", done.Task);
            bool queued = OpenFPS.Native.Platform.WorkPool.Current.SubmitSteps(OpenFPS.Native.Platform.JobClass.Build,
                () => PrewarmStep(done), name: "Door prewarm");
            if (!queued) { System.Threading.Interlocked.Decrement(ref _prewarmers); done.TrySetResult(); return; }
        }
    }

    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _toPrewarm = new();
    private int _prewarmers;

    /// <summary>One more prewarm thread, if fewer than <see cref="PrewarmThreads"/> are running.</summary>
    private bool TryClaimPrewarmer()
    {
        while (true)
        {
            int now = System.Threading.Volatile.Read(ref _prewarmers);
            if (now >= PrewarmThreads) return false;
            if (System.Threading.Interlocked.CompareExchange(ref _prewarmers, now + 1, now) == now) return true;
        }
    }

    /// <summary>One door of the list, rendered; true while there is more, so the pool queues the next behind what waits.</summary>
    private bool PrewarmStep(System.Threading.Tasks.TaskCompletionSource done)
    {
        if (!_closing && _toPrewarm.TryDequeue(out var key))
        {
            string id = $"synth:{key}";
            try
            {
                // The worker is flushed already; Run gives it back as found.
                OpenFPS.Native.Platform.FlushToZero.Run("Door prewarm", () =>
                    _rendered.Enqueue(AtMixerRate(id, RenderDoorKey(key, _fullScaleDb, _audio.DoorRenders))));
            }
            // An exception here would end the process; a door that will not render is silent.
            catch (Exception ex) { Serilog.Log.Warning(ex, "[DOOR] prewarm of {Key} failed", key); }
            if (!_closing) return true;
        }
        System.Threading.Interlocked.Decrement(ref _prewarmers);
        // A key queued between the last look and leaving would wait for the next map.
        if (!_closing && !_toPrewarm.IsEmpty && TryClaimPrewarmer()) return true;
        done.TrySetResult();
        return false;
    }

    /// <summary>Door renders made at once while prewarming: four, but one worker off the floor is always left to the rest of the Build queue (a door step is seconds and cannot be cut).</summary>
    private static int PrewarmThreads => Math.Max(1, Math.Min(4, OpenFPS.Native.Platform.WorkPool.Current.Cores - OpenFPS.Native.Platform.WorkPool.Current.Floor - 1));

    /// <summary>Sounds asked for and not yet handed to the mixer: the prewarm, until the first update.</summary>
    internal int RendersOutstanding => _rendering.Count;

    /// <summary>
    /// A car's windows, each character, every stroke the window command makes from a window at rest: fully down and
    /// up, and to and from half way. Every car has them, whatever the map. A window turned round while it is moving
    /// starts from a quarter that is rendered when first heard.
    /// </summary>
    public static List<string> CarWindowKeys()
    {
        var keys = new List<string>();
        for (int v = 0; v < CarWindow.Variants; v++)
            foreach (var (from, to) in new[] { (0f, 1f), (1f, 0f), (0f, 0.5f), (0.5f, 0f), (0.5f, 1f), (1f, 0.5f) })
                keys.Add(CarWindow.Key(v, from, to));
        return keys;
    }

    /// <summary>A door model's sound, by its row in <see cref="DoorModels"/>. The render's own peak goes into
    /// <paramref name="fullScaleDb"/>, the level the sound is placed at. Kept in <paramref name="cache"/> (the
    /// world's, AudioEngineFacade.DoorRenders), or rendered every time without one.</summary>
    internal static float[] RenderDoorKey(string key, System.Collections.Concurrent.ConcurrentDictionary<string, float> fullScaleDb,
                                          DoorRenderCache? cache)
    {
        // Rendered before, by this build: from disk, in milliseconds (DoorRenderCache).
        if (cache != null && cache.TryLoad(key, out var kept, out float keptDb))
        {
            if (keptDb > 0f) fullScaleDb[key] = keptDb;
            return kept;
        }
        if (DoorModelOf(key) is not { } model) throw new ArgumentException($"no door model renders '{key}'", nameof(key));
        var (pcm, db) = model.Render(key, TransientSynth.SampleRate);
        if (db > 0f) fullScaleDb[key] = db;
        cache?.Store(key, pcm, db);
        return pcm;
    }

    /// <summary>A key one of the simulated models names (doors, the key in a lock, a lift door, a car window,
    /// breaking glass): rendered by <see cref="RenderDoorKey"/>, one buffer per key.</summary>
    internal static bool IsDoorModelKey(string? key) => DoorModelOf(key) != null;

    /// <summary>A door model's sound as it plays: placed at its own render's full scale, where the client has
    /// rendered it, instead of the table figure the server sent for the key.</summary>
    internal static TransientSound AtOwnLevel(TransientSound sound, System.Collections.Concurrent.ConcurrentDictionary<string, float> fullScaleDb)
    {
        if (sound.SynthKey != null && fullScaleDb.TryGetValue(sound.SynthKey, out float db)) sound.LevelDb = db;
        return sound;
    }

    /// <summary>Sounds waiting to be heard, for the log.</summary>
    public int Pending_Count => _pending.Count;

    /// <summary>
    /// Traces every one-off sound, received and played, under OPENFPS_AUDIO_DEBUG=1 (what
    /// `run-gtk-client.sh capture` sets; the world's AudioWorldOptions.Trace): the place to answer "what was that
    /// bang, and when".
    /// </summary>
    private bool _trace => _audio.Options.Trace;

    /// <summary>
    /// A horn sounded on a vehicle (the vehicle, which horn, the rhythm), handed to whoever voices
    /// vehicles: it plays on the vehicle for as long as it is held. See <see cref="Honk"/>.
    /// </summary>
    public Action<int, string, float[]>? HornReceived { get; set; }

    /// <summary>
    /// A train's horn or whistle and bell (which train, "preset/train"; the rhythm; how long the bell
    /// rings), handed on: the train's synth plays it on its own outlets. See <see cref="TrainSignal"/>.
    /// </summary>
    public Action<string, float[], float>? TrainSignalReceived { get; set; }

    /// <summary>Every event's sounds, before they are played: the birds go quiet at a bang.</summary>
    public Action<IReadOnlyList<TransientSound>>? Received { get; set; }

    /// <summary>One event the world reports: its sounds, from <paramref name="sourceEntityId"/> (or -1), drawn from
    /// <paramref name="seed"/>, labelled for the trace. Renders anything new, and queues every sound for its moment.</summary>
    public void Receive(IReadOnlyList<TransientSound> sounds, int sourceEntityId, int seed, string? label, double now)
    {
        Received?.Invoke(sounds);
        if (HornReceived != null && sounds.Count == 1
            && Honk.TryParse(sounds[0].SynthKey, out string horn, out float[] rhythm))
        {
            HornReceived(sourceEntityId, horn, rhythm);
            return;
        }
        if (TrainSignalReceived != null && sounds.Count == 1
            && TrainSignal.TryParse(sounds[0].SynthKey, out string train, out float[] warning, out float bell))
        {
            TrainSignalReceived(train, warning, bell);
            return;
        }
        if (_trace)
        {
            foreach (var s in sounds)
                Serilog.Log.Information("[WAUDIO] recv '{Label}' from e{Src}: {Ch} {Hz:F0} Hz {Db:F0} dB "
                                      + "decay {Decay:F2}s delay {Delay:F2}s at {Pos} (queue {Q})",
                    label, sourceEntityId, s.Character, s.Hz, s.LevelDb,
                    s.DecaySeconds, s.DelaySeconds, s.Position, _pending.Count);
        }
        foreach (var sound in sounds)
        {
            if (LightningStrike.TryParseKey(sound.SynthKey, out var strike))
            {
                HearThunder(strike, now);
                continue;
            }
            string id = IdFor(sound, seed);
            if (!_registered.Contains(id))
            {
                // Not heard before: synthesised on a worker (see _rendering).
                if (_rendering.Add(id))
                {
                    var toRender = sound;
                    int renderSeed = seed;
                    OpenFPS.Native.Platform.FlushToZero.Ahead("a sound's render", () => _rendered.Enqueue(AtMixerRate(id, RenderOne(toRender, renderSeed))));
                }
                // It waits for its buffer: dropping every first hearing would silence whatever is rare
                // (four seed variants, each a first hearing once).
                _awaitingRender.Add(new Pending
                {
                    Sound = sound,
                    SoundId = id,
                    SourceEntityId = sourceEntityId,
                    DueAt = now + Math.Max(0f, sound.DelaySeconds),
                    Seed = seed,
                });
                continue;
            }
            _pending.Add(new Pending
            {
                Sound = sound,
                SoundId = id,
                SourceEntityId = sourceEntityId,
                DueAt = now + Math.Max(0f, sound.DelaySeconds),
                Seed = seed,
            });
        }
    }

    /// <summary>
    /// A lightning flash: its thunder worked out on a worker for where the listener is now, and queued
    /// for its moment when it comes back (<see cref="QueueThunder"/>). The nearest thunder is heard a
    /// third of a second after the flash at 100 m, and the render takes about half that.
    /// </summary>
    private void HearThunder(LightningStrike strike, double now)
    {
        var listener = _lastListener;
        var air = _air;
        int map = _mapGeneration;
        var options = new Thunder.Options { EarAboveGround = _earAboveGround };
        BackgroundWork.Run(_work, "Thunder render", () =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var parts = Thunder.Render(strike, listener, air, options);
                // At the mixer's rate, band-limited, here on the worker: from 24 kHz FMOD's resampler
                // left the rumble's images across the top octave. About 4 ms a second of thunder.
                int mix = _audio.MixerRate;
                foreach (var part in parts)
                    if (part.SampleRate != mix)
                    {
                        part.Pressure = MixerQuality.Resample(part.Pressure, part.SampleRate, mix);
                        part.SampleRate = mix;
                    }
                _thunder.Enqueue((strike, now, listener, parts, sw.ElapsedMilliseconds, map));
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "[THUNDER] could not render strike {Key}", strike.Key());
            }
        });
    }

    /// <summary>
    /// One far strike rendered at start and thrown away, so the first real one does not wait on the
    /// JIT: its first run took twice as long, and the nearest thunder is due a third of a second after
    /// the flash.
    /// </summary>
    private void PrewarmThunder()
        => BackgroundWork.Run(_work, "Thunder prewarm", () =>
        {
            try
            {
                var strike = new LightningStrike(1, FlashKind.CloudToGround, new Vector3(3000f, 4000f, 0f), new Vector3(3000f, 0f, 0f), 2e5f, 2);
                Thunder.Render(strike, new Vector3(0f, StandingEarHeight, 0f), Thunder.StandardAir, new Thunder.Options { Threads = 1 });
            }
            catch (Exception ex) { Serilog.Log.Debug(ex, "[THUNDER] prewarm failed"); }
        });

    /// <summary>
    /// One landing rendered at start and thrown away, as the thunder is: a steel bar on a timber deck took 0.42 s
    /// cold in Release against the 0.4 s a strike waits (<see cref="GlassRenderLateness"/>), and 0.09 s after.
    /// It warms the struck things' engine too, which a drop shares.
    /// </summary>
    private void PrewarmDrops()
        => BackgroundWork.Run(_work, "Drop prewarm", () =>
        {
            try
            {
                var deck = new[] { new FloorLayer("Wood", new Vector3(4.2f, 0.2635f, 4.2f), -Vector3.UnitY, 0.2635f, 0.016f, 0.4f) };
                if (!Drops.TryFloor(deck, out var floor, out string face, out float faceMetres, out string? under, out bool onGround)) return;
                var bar = new ItemShape(ItemShapeKind.Bar, new Vector3(1f, 0.025f, 0.025f));
                Drops.Render(new Drop(floor, face, faceMetres, under, onGround, "Metal", bar, 4.9f, 4.8f, OpenFPS.Physics.Earth.StandardGravity, 0),
                             TransientSynth.SampleRate, out _);
            }
            catch (Exception ex) { Serilog.Log.Debug(ex, "[DROP] prewarm failed"); }
        });

    /// <summary>Registers each part of a rendered strike and queues it, placed in its direction.</summary>
    private void QueueThunder(LightningStrike strike, double receivedAt, Vector3 listener, List<Thunder.Part> parts, long ms, double now)
    {
        int n = ++_thunderCount;
        var flat = new Vector2(strike.Centre.X - listener.X, strike.Centre.Z - listener.Z);
        Serilog.Log.Information("[THUNDER] {Kind} {Km:F1} km away, bearing {Bearing:F0}; {Parts} part(s), loudest {Db:F0} dB SPL peak, "
                              + "first heard {First:F1} s after the flash; rendered in {Ms} ms, queued {Late:F2} s after it arrived",
            strike.Kind == FlashKind.CloudToGround ? "ground flash" : "cloud flash", flat.Length() / 1000f,
            (MathF.Atan2(flat.X, flat.Y) * 180f / MathF.PI + 360f) % 360f, parts.Count,
            parts.Count > 0 ? parts[0].PeakDb : 0f, parts.Count > 0 ? parts.Min(p => p.StartSeconds) : 0f, ms, now - receivedAt);
        for (int k = 0; k < parts.Count; k++)
        {
            var part = parts[k];
            if (part.PeakPa <= 0f || part.Pressure.Length == 0) continue;
            // Full scale is the part's own peak: the level it is declared at.
            var pcm = new float[part.Pressure.Length];
            float g = 1f / part.PeakPa;
            for (int i = 0; i < pcm.Length; i++) pcm[i] = part.Pressure[i] * g;
            string id = $"synth:thunder:{strike.Seed}:{n}:{k}";
            // In float: a minute of rumble 40-60 dB under the crack, in sixteen bits, ends as the last
            // bit stepping on and off (round 1: "crackly and breaks up").
            if (!_audio.RegisterSynthesisedSoundFloat(id, pcm, part.SampleRate)) continue;
            _registered.Add(id);
            var offset = part.Direction * SkyProxyMetres;
            _pending.Add(new Pending
            {
                Sound = new TransientSound
                {
                    Character = SoundCharacter.Knock,
                    Position = listener + offset,
                    // Its peak at the ear, carried out to where it is placed.
                    LevelDb = SkyLevelDb(part.PeakDb),
                    DecaySeconds = part.Seconds,
                    Noisiness = 1f,
                },
                SoundId = id,
                SourceEntityId = -1,
                DueAt = receivedAt + part.StartSeconds,
                Seed = strike.Seed,
                Sky = true,
                SkyOffset = offset,
            });
            _releases.Add((id, receivedAt + part.StartSeconds + part.Seconds + 5.0));
        }
    }

    /// <summary>The level a part of the thunder is declared at, dB SPL at a metre: its peak at the ear
    /// carried out to <see cref="SkyProxyMetres"/>, where it is placed.</summary>
    internal static float SkyLevelDb(float peakDbAtEar) => peakDbAtEar + 20f * MathF.Log10(SkyProxyMetres);

    /// <summary>The vehicle the listener is sitting in, or -1. Its own sounds are not heard through its glass.</summary>
    public int ListenerVehicleId { get; set; } = -1;

    /// <summary>The working distance the kind of a source entity declares (0 for none, or an entity not known): a slam on a
    /// vehicle is placed by the vehicle's law.</summary>
    public Func<int, float>? WorkingOfEntity { get; set; }
    private float WorkingFor(int entityId) => entityId >= 0 && WorkingOfEntity != null ? _audio.Hearing.InForce(WorkingOfEntity(entityId)) : 0f;

    /// <summary>How fast the ear is going, m/s: how far from here an answer traced a moment ago may have
    /// been asked (<see cref="AcousticPathData.Answers"/>).</summary>
    public float ListenerSpeed { get; set; }
    /// <summary>The listener's own entity, and where the client has its body now (feet, facing): a
    /// sound made on your own body is placed on you, not where the server last had you.</summary>
    public int SelfId { get; set; } = -1;

    /// <summary>The ears are at a camera, not on the body: a sound made on your body is then heard from where the
    /// camera is, by the path between, like anyone's.</summary>
    public bool SelfAway { get; set; }
    public Func<(Vector3 Feet, Quaternion Rotation)>? Self { get; set; }

    /// <summary>Registers what the workers finished, in the order it came (the lab counts them and the time they take).</summary>
    private void RegisterRendered()
    {
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        int registered = 0;
        while (_rendered.TryDequeue(out var done))
        {
            long one = System.Diagnostics.Stopwatch.GetTimestamp();
            // In float, at the mixer's rate: sixteen bits truncated every quiet end to its last bit and
            // clipped renders over full scale, and FMOD's resampler imaged the top octave into the band.
            if (_audio.RegisterSynthesisedSoundFloat(done.Id, done.Pcm, done.Rate))
                _registered.Add(done.Id);
            // The engine not being up is not kept: the next event asks again.
            _rendering.Remove(done.Id);
            registered++;
            LabRegisterWorstOneMs = Math.Max(LabRegisterWorstOneMs,
                (System.Diagnostics.Stopwatch.GetTimestamp() - one) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        }
        if (registered == 0) return;
        double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - began) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        LabRegistered += registered;
        LabRegisterMs += ms;
        _labLast[0] = ms;
        if (ms > LabRegisterWorstUpdateMs) { LabRegisterWorstUpdateMs = ms; LabRegisterWorstUpdateCount = registered; }
    }

    /// <summary>The lab's view of one update's three follow steps (bodies, copies, copies kept true): the worst of each, ms.</summary>
    internal readonly double[] LabFollowWorstMs = new double[3];

    /// <summary>Forgets the worst figures (the lab asks at 10 s, to see the steady state apart from the arrival).</summary>
    internal void LabResetWorst()
    {
        Array.Clear(LabFollowWorstMs);
        LabWorstUpdateMs = 0;
        LabRegisterWorstUpdateMs = LabRegisterWorstOneMs = 0; LabRegisterWorstUpdateCount = 0;
    }

    private string _labLastId = "", _labWorstId = "";
    internal string LabWorstUpdateId => _labWorstId;

    private void LabAdd(int i, ref long since)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        _labLast[i] += (now - since) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        since = now;
    }

    private void LabSegment(int i, ref long since)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        double ms = (now - since) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        _labLast[i + 1] = ms;
        LabFollowWorstMs[i] = Math.Max(LabFollowWorstMs[i], ms);
        since = now;
    }

    private bool IsAwaited(string soundId)
    {
        for (int i = 0; i < _awaitingRender.Count; i++)
            if (_awaitingRender[i].SoundId == soundId) return true;
        return false;
    }

    /// <summary>
    /// Submits everything whose moment has come, through the ordinary acoustic path. The path ignores
    /// the source entity: a door's leaf sits where its own latch is, and every door was heard through a door.
    /// <paramref name="air"/> is the air outdoors now, for the next strike's thunder (none: as it last was).
    /// </summary>
    public void Update(IAcousticWorld world, Vector3 listenerPosition, double now,
                       EngineReflections? reflections = null, OutdoorAir? air = null)
    {
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        Array.Clear(_labLast);
        int playStart = LabTiming ? LabPlays.Count : 0;
        double jitBefore = LabTiming ? System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds : 0;
        UpdateCore(world, listenerPosition, now, reflections, air);
        double total = (System.Diagnostics.Stopwatch.GetTimestamp() - began) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        if (LabTiming)
        {
            LabLastJitMs = System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds - jitBefore;
            for (int i = playStart; i < LabPlays.Count; i++)
                LabPlays[i] = LabPlays[i] with { UpdateMs = total };
        }
        if (total > LabWorstUpdateMs)
        {
            LabWorstUpdateMs = total;
            Array.Copy(_labLast, LabWorstUpdateParts, _labLast.Length);
            LabWorstJitMs = LabLastJitMs;
            LabWorstStartJitMs = _labStartJitMs;
            _labWorstId = _labLastId;
        }
    }

    /// <summary>The lab's view of the dearest update of this class: its time, and where it went (registering, the three follow steps).</summary>
    internal double LabWorstUpdateMs;
    internal readonly double[] LabWorstUpdateParts = new double[8];
    private readonly double[] _labLast = new double[8];

    /// <summary>Whether the map's arrival warms the placement code on the work pool (the game; the lab turns it
    /// off for a before/after run).</summary>
    internal bool WarmUp = true;

    /// <summary>Whether the lab is timing each one-off placed (the city-load spike): what it cost, split into
    /// the early echoes, the facades' reflections, the copies of copies and the acoustic path. Off in the game
    /// and in the replays, whose streams are stored.</summary>
    internal bool LabTiming;

    /// <summary>One placed one-off, as the lab saw it: its update and the parts of this class's work.</summary>
    internal readonly record struct LabPlay(string SoundId, double At, double UpdateMs, double Ms, double JitMs,
                                           double PreMs, double PreJitMs, double PostJitMs, double GroundMs,
                                           double EarlyMs, double EarlyFindMs, double EarlyPlanMs, double EarlyQueueMs,
                                           bool EarlyWorld, double EarlySolidsMs, double ReflectionsMs,
                                           double ReflectionJitMs, double ReflectionQueueMs, double HigherMs,
                                           double PathMs, bool IsCopy, EngineReflections.LabFind? ReflectFind);

    /// <summary>Every one-off the lab timed since the last reset, in order.</summary>
    internal readonly List<LabPlay> LabPlays = new();

    /// <summary>The lab's call counts, to tell a first call's cost from a warm one's.</summary>
    internal int LabEarlyCalls, LabReflectionCalls;

    /// <summary>Inside the lab's early echoes and reflections: the search, the plan/queue, ms.</summary>
    internal double LabEarlyFindMs, LabEarlyPlanMs, LabEarlyQueueMs, LabReflectionFindMs, LabReflectionQueueMs;
    internal double LabLastJitMs, LabWorstJitMs, LabWorstStartJitMs;
    private double _labLastEarlyFindMs, _labLastEarlyPlanMs, _labLastEarlyQueueMs, _labLastReflectionQueueMs;
    private bool _labLastEarlyWorld;
    private double _labLastEarlySolidsMs, _labStartJitMs;

    internal void LabResetPlays()
    {
        LabPlays.Clear();
        LabEarlyCalls = LabReflectionCalls = 0;
        LabEarlyFindMs = LabEarlyPlanMs = LabReflectionFindMs = 0;
    }

    private static double LabMs(long since)
        => (System.Diagnostics.Stopwatch.GetTimestamp() - since) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    private void UpdateCore(IAcousticWorld world, Vector3 listenerPosition, double now,
                            EngineReflections? reflections, OutdoorAir? air)
    {
        // Workers' renders are registered here, on the thread that owns the engine.
        if (LabTiming) SpatialAcoustics.LabTiming = true;
        double startJit = LabTiming ? System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds : 0;
        RegisterRendered();

        // The listener and the air, for the next strike's thunder; and any thunder that has come back.
        _lastListener = listenerPosition;
        if (air is { } outdoors) _air = outdoors;
        if (Self != null)
        {
            float ear = listenerPosition.Y - Self().Feet.Y;
            if (ear > 0.3f && ear < 3f) _earAboveGround = ear;
        }
        while (_thunder.TryDequeue(out var t))
            if (t.Map == _mapGeneration) QueueThunder(t.Strike, t.ReceivedAt, t.Listener, t.Parts, t.Ms, now);
        // Copies of copies found since: queued now, so they play in this update, started early by how long they took.
        while (_higherFound.TryDequeue(out var h))
            if (h.Map == _mapGeneration) PlaceHigherOrder(h.Source, h.Found, h.Direct, h.Reference, h.At);
        for (int i = _releases.Count - 1; i >= 0; i--)
        {
            if (now < _releases[i].At) continue;
            _audio.ReleaseSynthesisedSound(_releases[i].Id);
            _registered.Remove(_releases[i].Id);
            _releases.RemoveAt(i);
        }

        // First renders back in time join the queue; too late, they are dropped.
        for (int i = _awaitingRender.Count - 1; i >= 0; i--)
        {
            var item = _awaitingRender[i];
            bool ready = _registered.Contains(item.SoundId);
            bool late = now > item.DueAt + LatenessFor(item.Sound);
            if (!ready && !late && _rendering.Contains(item.SoundId)) continue;
            _awaitingRender.RemoveAt(i);
            if (ready && !late) _pending.Add(item);
        }

        long segment = System.Diagnostics.Stopwatch.GetTimestamp();
        FollowBodies(world, listenerPosition, now);
        LabSegment(0, ref segment);
        FollowCopies(world, listenerPosition, now, reflections);
        LabSegment(1, ref segment);
        KeepCopiesTrue(world, listenerPosition, now);
        LabSegment(2, ref segment);
        if (LabTiming) _labStartJitMs = System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds - startJit;
        if (_pending.Count == 0) return;

        // Several passes: a sound's reflections are queued while it plays, behind this loop, and a
        // frame later a reflection due 6-25 ms after a clap arrived at 45-65 ms, a cluster of slaps. In
        // the same update every copy starts from its source's moment.
        for (int pass = 0; pass < 3; pass++)
        {
        bool playedAny = false;
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            var item = _pending[i];
            if (now < item.DueAt) continue;
            playedAny = true;
            _pending.RemoveAt(i);
            long preAt = System.Diagnostics.Stopwatch.GetTimestamp();
            double preJitAt = LabTiming ? System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds : 0;
            // A copy a worker found plays as if it began with its source: its travel time covers how late it is, or it
            // is dropped rather than heard late.
            float startedEarlyMs = 0f;
            if (item.FoundFor is { } foundFor)
            {
                startedEarlyMs = MathF.Max(0f, (float)((now - foundFor) * 1000.0));
                float travelMs = Vector3.Distance(listenerPosition, item.Sound.Position) / _audio.Atmosphere.SpeedOfSound * 1000f;
                if (startedEarlyMs > travelMs)
                {
                    HigherOrderLate++;
                    Serilog.Log.Information("[ECHO] dropped a copy of {Id} found {Late:F0} ms late, its flight is {Flight:F0} ms", item.SoundId, startedEarlyMs, travelMs);
                    continue;
                }
            }
            // A door model plays at its own render's peak; a copy keeps the level its source gave it.
            if (!item.IsReflection) item = item with { Sound = AtOwnLevel(item.Sound, _fullScaleDb) };
            // A part of the thunder is out in its direction from wherever the listener is now.
            if (item.Sky)
            {
                var sky = item.Sound;
                sky.Position = listenerPosition + item.SkyOffset;
                item = item with { Sound = sky };
            }
            // One lookup for a sound on a body, the one every frame after uses too: your own from the
            // client's prediction, anyone else's from the world. A talker's line is on a body the same way.
            bool spoken = Speech.TryParseKey(item.Sound.SynthKey, out _);
            Vector3 bodyFeet = default; Quaternion bodyRotation = Quaternion.Identity;
            bool hasBody = !item.IsReflection && item.SourceEntityId >= 0 && (item.Sound.OnBody || spoken)
                           && BodyNow(world, item.SourceEntityId, out bodyFeet, out bodyRotation, out _, out _);
            if (hasBody && item.Sound.OnBody)
            {
                var onBody = item.Sound;
                onBody.Position = bodyFeet + Vector3.Transform(onBody.BodyOffset, Yaw(bodyRotation));
                item = item with { Sound = onBody };
            }
            // A door's sound comes off the leaf's face on this listener's side: on the leaf it was inside
            // the leaf and the jamb, and heard through both.
            var movingFrom = item.Sound.Position;
            if (!item.IsReflection && item.Sound.FaceNormal != Vector3.Zero)
            {
                var faced = item.Sound;
                faced.Position = TransientSound.FacingListener(faced.Position, faced.FaceNormal, listenerPosition);
                item = item with { Sound = faced };
            }

            if (_trace)
                Serilog.Log.Information("[WAUDIO] play {Id}{Echo} {Db:F0} dB at {Dist:F1} m, {Late:F2}s after it was due "
                                      + "({Q} still queued)",
                    item.SoundId, item.IsReflection ? " (echo)" : "", item.Sound.LevelDb,
                    Vector3.Distance(listenerPosition, item.Sound.Position), now - item.DueAt, _pending.Count);

            // Speech gets no echo copies: each was the whole line from a fixed mirror while the speaker
            // walked on, heard as a room passing you. The reverb answers a voice.
            // Made inside a cabin (a window's motor): it goes with the vehicle, is heard outside through
            // the cabin's walls, and gets no copies off the street's walls. Not a driver's yell, said
            // out of the window.
            bool inCabin = InCabin(world, item.SourceEntityId, item.Sound.Position, out var cabinCar, out var cabinVehicle)
                           && !item.IsReflection && !spoken;
            // Every one-off a body makes follows it for as long as it sounds, spoken or not; its echoes
            // stay on the walls that answered it. Your own are part of you (FollowBodies).
            bool follow = !item.IsReflection && !inCabin && hasBody && (item.Sound.OnBody || spoken);
            bool own = follow && item.SourceEntityId == SelfId && !SelfAway;
            // A one-off that moves as it plays (a sliding door's run, a part of the thunder over a listener walking):
            // its copies are found again as it goes (FollowCopies), each knowing which it is.
            if (!item.IsReflection && !spoken && !inCabin && (item.Sky || item.Sound.MoveSeconds > 0f))
                item = item with { Group = ++_nextGroup };
            long labAt = System.Diagnostics.Stopwatch.GetTimestamp();
            long playAt = labAt;
            double preMs = LabMs(preAt);
            double preJitMs = LabTiming ? System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds - preJitAt : 0;
            double groundMs = 0;
            _labLastId = item.SoundId;
            double earlyMs = 0, reflectionsMs = 0, higherMs = 0, pathMs = 0;
            EngineReflections.LabFind? reflectFind = null;
            double jitBefore = LabTiming ? System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds : 0;
            double reflectionJit = 0;
            if (item.Sky)
            {
                QueueEarlyEchoes(item, world, listenerPosition, MaxSkyRoomEchoes, washes: false);
                LabAdd(4, ref labAt);
                earlyMs = LabMs(playAt); long reflAt = System.Diagnostics.Stopwatch.GetTimestamp();
                double reflJit = LabTiming ? System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds : 0;
                QueueReflections(item, reflections, listenerPosition, now, diffuse: false);
                LabAdd(5, ref labAt);
                reflectionsMs = LabMs(reflAt);
                reflectionJit = LabTiming ? System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds - reflJit : 0;
                if (LabTiming) reflectFind = reflections?.LabLastFind;
            }
            else if (!item.IsReflection && !spoken && !inCabin)
            {
                QueueEarlyEchoes(item, world, listenerPosition);
                LabAdd(4, ref labAt);
                earlyMs = LabMs(playAt); long reflAt = System.Diagnostics.Stopwatch.GetTimestamp();
                double reflJit = LabTiming ? System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds : 0;
                QueueReflections(item, reflections, listenerPosition, now);
                LabAdd(5, ref labAt);
                reflectionsMs = LabMs(reflAt);
                reflectionJit = LabTiming ? System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds - reflJit : 0;
                if (LabTiming) reflectFind = reflections?.LabLastFind;
                long higherAt = System.Diagnostics.Stopwatch.GetTimestamp();
                QueueHigherOrderEchoes(item, world, listenerPosition, now);
                LabAdd(6, ref labAt);
                higherMs = LabMs(higherAt);
            }

            long pathAt = System.Diagnostics.Stopwatch.GetTimestamp();
            var path = _acoustics.CalculateAcousticPath(world, item.SourceEntityId,
                                                        listenerPosition, item.Sound.Position);
            LabAdd(7, ref labAt);
            pathMs = LabMs(pathAt);
            int labIndex = -1;
            double postJitAt = 0;
            if (LabTiming)
            {
                LabPlays.Add(new LabPlay(item.SoundId, now, 0, LabMs(playAt),
                                         System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds - jitBefore,
                                         preMs, preJitMs, 0, groundMs, earlyMs, _labLastEarlyFindMs,
                                         _labLastEarlyPlanMs, _labLastEarlyQueueMs, _labLastEarlyWorld,
                                         _labLastEarlySolidsMs, reflectionsMs, reflectionJit,
                                         _labLastReflectionQueueMs, higherMs, pathMs, item.IsReflection, reflectFind));
                labIndex = LabPlays.Count - 1;
                postJitAt = System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds;
            }
            // An echo's image is behind its wall, so traced like a direct sound it came out 40-60 dB down.
            // Both legs were checked clear when it was found; like the engines' echoes
            // (EngineReflections.CarryPath) it keeps only its surfaces' and the air's loss.
            if (item.IsReflection)
                path = path with
                {
                    Occlusion = 0f, EqMid = 1f,
                    EqLow = MathF.Pow(10f, item.EchoLowDb / 20f), EqHigh = MathF.Pow(10f, item.EchoHighDb / 20f),
                    ApertureFactor = 1f, TransmissionBleed = 0f, ApparentPosition = item.Sound.Position,
                };
            // Start on the simulator's answer for the source, or for the nearest source it heard a
            // moment ago, moved here; the hand-rolled tracer only without one.
            else if (item.SourceEntityId >= 0 && TryAsked(item.SourceEntityId, item.Sound.Position, listenerPosition, out var asked))
            {
                path = path with
                {
                    Occlusion = asked.Occlusion, EqLow = asked.EqLow, EqMid = asked.EqMid, EqHigh = asked.EqHigh,
                    TransmissionBleed = asked.TransmissionBleed, ApertureFactor = asked.ApertureFactor,
                    ApparentPosition = asked.ApparentPosition, EffectiveDistance = asked.EffectiveDistance,
                };
            }
            else if (Worker != null && Worker.TryGetNearby(listenerPosition, item.Sound.Position, out var near))
            {
                Vector3 moved = item.Sound.Position - near.SourcePosition;
                float nearDist = MathF.Max(0.1f, Vector3.Distance(listenerPosition, near.SourcePosition));
                float dist = Vector3.Distance(listenerPosition, item.Sound.Position);
                path = path with
                {
                    Occlusion = near.Occlusion, EqLow = near.EqLow, EqMid = near.EqMid, EqHigh = near.EqHigh,
                    TransmissionBleed = near.TransmissionBleed, ApertureFactor = near.ApertureFactor,
                    ApparentPosition = near.ApparentPosition + moved,
                    EffectiveDistance = near.EffectiveDistance * dist / nearDist,
                };
            }
            // Ask about the source, so the next sound from there starts on the simulator's answer.
            // Placed at its own size if it has one: inside a grandstand's eight metres the level is flat,
            // beyond it it falls as a point source of the same power would.
            if (!item.IsReflection && item.SourceEntityId >= 0)
                AskAbout(item.SourceEntityId, listenerPosition, item.Sound.Position);
            // Your own body's sound is part of you: no wall is between your hands and your ears, and no
            // path is asked for it. Its echoes still come from the walls.
            if (own)
                path = new AcousticPathData
                {
                    SourcePosition = item.Sound.Position, SimulatedFrom = item.Sound.Position,
                    ListenerPosition = listenerPosition, ApparentPosition = item.Sound.Position,
                    EffectiveDistance = Vector3.Distance(listenerPosition, item.Sound.Position),
                    Occlusion = 0f, EqLow = 1f, EqMid = 1f, EqHigh = 1f,
                    ApertureFactor = 1f, TransmissionBleed = 0f, RegionId = path.RegionId,
                };
            var placed = _audio.Hearing.PlaceWorking(item.Sound.LevelDb, item.Sound.ExtentMetres, WorkingFor(item.SourceEntityId));
            // A copy keeps its source's placement, scaled by what it kept: placed on its own, the law's
            // compression (0.45 shipped) brought an echo 14 dB down to 6 dB down, 4-8 dB too loud.
            if (item.IsReflection && item.CopyGain > 0f)
            {
                var source = _audio.Hearing.PlaceWorking(item.SourceLevelDb, item.Sound.ExtentMetres, WorkingFor(item.SourceEntityId));
                placed = (source.Gain * item.CopyGain, source.ReferenceDistance);
            }

            // A voice of its own every time: the VoiceManager keys a submission by id, and a sound and
            // its reflection under one id replaced each other (a grandstand heard only as its echo).
            int heard = ++_nextVoice;
            var emitter = new SpatialEmitter
            {
                EntityId = Voices.IdFor(VoiceKind.Transient, VoiceRegistry.NoEntity, heard),
                Seed = VoiceRegistry.SeedOf(VoiceKind.Transient, VoiceRegistry.NoEntity, heard),
                SoundId = item.SoundId,
                // Nothing here loops: a looping latch would be a fire alarm.
                Mode = OpenFPS.Sound.PlaybackMode.Single,
                Position = item.Sound.Position,
                ApparentPosition = path.ApparentPosition,
                EffectiveDistance = path.EffectiveDistance,
                Occlusion = path.Occlusion,
                EqLow = path.EqLow, EqMid = path.EqMid, EqHigh = path.EqHigh,
                AirLowDb = path.AirLowDb, AirMidDb = path.AirMidDb, AirHighDb = path.AirHighDb,
                ApertureFactor = path.ApertureFactor,
                TransmissionBleed = path.TransmissionBleed,
                TargetRegionId = path.RegionId,
                // Gain and reference distance come together from Loudness.Place: a quiet source wants a
                // short reference, a gunshot a long one.
                Volume = placed.Gain,
                // The facade adds the flight time to this, so a copy found late starts as early as it is late.
                DelayMs = -startedEarlyMs,
                Range = MathF.Min(MaxRange, _audio.Hearing.AudibleRange(item.Sound.LevelDb, WorkingFor(item.SourceEntityId))),
                MinDistance = placed.ReferenceDistance,
                Pitch = 1.0f,
                Type = EmitterType.WorldLocked,
                // The budget ranks by delivered level, so a reflection gives way because it is quieter.
                // A reflection never sends to the reverb (the provider skips them): it is already the
                // place answering. An event: with no room in the budget now it is dropped, never played
                // later from a stale position (VoiceManager.Process).
                IsEvent = true,
                LevelDb = item.IsReflection ? 0f : item.Sound.LevelDb,
                // For the ear model: the level it was placed by, and a copy's place under its source.
                EarLevelDb = item.IsReflection && item.CopyGain > 0f ? item.SourceLevelDb : item.Sound.LevelDb,
                WorkingDistance = WorkingFor(item.SourceEntityId),
                EarCopyDb = item.IsReflection && item.CopyGain > 0f ? 20f * MathF.Log10(item.CopyGain) : 0f,
                InsideListenersVehicle = item.SourceEntityId >= 0 && item.SourceEntityId == ListenerVehicleId,
                // Your own body's sound rides on your head, as your own steps do.
                FollowsListener = own,
                ListenerOffset = own ? item.Sound.Position - listenerPosition : Vector3.Zero,
            };
            // Somebody talking faces a way: duller and quieter behind them. Your own talk is all around you.
            if (follow)
            {
                emitter.CarriesPath = true;
                if (spoken && !own) Facing(ref emitter, bodyRotation, listenerPosition);
            }
            if (inCabin)
            {
                emitter.CarriesPath = true;
                ThroughCabin(ref emitter, cabinCar, cabinVehicle, now);
            }
            // Thunder carries its own ground reflection, worked out from where each bit of channel is.
            if (!inCabin && !item.Sky && HearsTheGround(item, spoken))
            {
                long groundAt = System.Diagnostics.Stopwatch.GetTimestamp();
                Ground?.Invoke(ref emitter, world);
                if (LabTiming) groundMs = LabMs(groundAt);
            }
            Voices.DeclareEvent(emitter.EntityId, item.SourceEntityId >= 0 ? item.SourceEntityId : VoiceRegistry.NoEntity,
                                 VoiceKind.Transient, emitter.Position, item.Sound.LevelDb);
            Voices.Submit(emitter);
            if (item.Bounce is { } bounce)
                _copies.Add(new HeardCopy
                {
                    Emitter = emitter, Bounce = bounce, StartedAt = now, Group = item.Group, Key = item.Key, SourceAt = item.SourceAt,
                });

            // A part of the thunder stays in its direction while the listener walks on under it.
            if (item.Sky)
                _following.Add(new Following
                {
                    Emitter = emitter,
                    SourceEntityId = -1,
                    Sky = true,
                    Offset = item.SkyOffset,
                    Until = now + Math.Max(0f, item.Sound.DecaySeconds - 0.1f),
                    StartedAt = now,
                }.Finding(item, world, listenerPosition));

            // A sound in a cabin rides with it, turning as it turns: a window's motor is in its door.
            if (inCabin)
                _following.Add(new Following
                {
                    Emitter = emitter,
                    SourceEntityId = item.SourceEntityId,
                    Offset = Vector3.Transform(item.Sound.Position - cabinCar.Position,
                                               Quaternion.Inverse(cabinCar.Rotation)),
                    InCabin = true,
                    Until = now + Math.Max(0f, item.Sound.DecaySeconds - 0.1f),
                    StartedAt = now,
                });

            // A sliding door's run comes from its handle, which crosses the doorway while the run plays.
            if (!item.IsReflection && item.Sound.MoveSeconds > 0f && !follow && !inCabin)
                _following.Add(new Following
                {
                    Emitter = emitter,
                    SourceEntityId = item.SourceEntityId,
                    Moving = true,
                    From = movingFrom,
                    To = item.Sound.MovesTo,
                    MoveSeconds = item.Sound.MoveSeconds,
                    Face = item.Sound.FaceNormal,
                    Until = now + Math.Max(0f, item.Sound.DecaySeconds - 0.1f),
                    StartedAt = now,
                }.Finding(item, world, listenerPosition));

            // A body carries the sounds it makes with it: a two-second line left where it started is
            // three metres behind by its end, a shot's 1.8 s tail is a body's width behind a walker, and a
            // clap's ring is off to the side of where the hands are now. A sound placed on the body (a
            // muzzle, a clap's hands, a mouth, a driver's window) stays at its point and turns with them.
            if (follow)
                _following.Add(new Following
                {
                    Emitter = emitter,
                    SourceEntityId = item.SourceEntityId,
                    BodyFrame = item.Sound.OnBody,
                    Offset = item.Sound.OnBody ? item.Sound.BodyOffset : item.Sound.Position - bodyFeet,
                    Spoken = spoken,
                    OwnBody = own,
                    // A submission after the voice has finished would start it again.
                    Until = now + Math.Max(0f, item.Sound.DecaySeconds - 0.1f),
                    StartedAt = now,
                });
            if (labIndex >= 0)
                LabPlays[labIndex] = LabPlays[labIndex] with
                {
                    PostJitMs = System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds - postJitAt,
                    GroundMs = groundMs,
                };
        }
        if (!playedAny) break;
        bool dueLeft = false;
        foreach (var p in _pending) if (now >= p.DueAt) { dueLeft = true; break; }
        if (!dueLeft) break;
        }
    }

    /// <summary>The ground between a sound and the listener, worked out on the placing thread (see
    /// AudioWorld.ApplyRecordedGround).</summary>
    public delegate void GroundHandler(ref SpatialEmitter e, IAcousticWorld world);

    /// <summary>Sets a recorded sound's ground reflection. Null leaves every sound without one.</summary>
    public GroundHandler? Ground;

    /// <summary>A rotation's turn about the vertical alone: which way a body faces, not how it leans.</summary>
    private static Quaternion Yaw(Quaternion rotation)
    {
        var forward = Vector3.Transform(Vector3.UnitZ, rotation);
        forward.Y = 0f;
        return forward.LengthSquared() > 1e-6f
            ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(forward.X, forward.Z))
            : Quaternion.Identity;
    }

    /// <summary>Where a body is now, how it turns and how fast it goes: yours from the client's own
    /// prediction, anyone else's from the world as you hear it. The one lookup a sound on a body makes,
    /// when it starts and on every frame it follows.</summary>
    private bool BodyNow(IAcousticWorld world, int entityId, out Vector3 feet, out Quaternion rotation,
                         out Vector3 velocity, out AcousticBody body)
    {
        feet = default; rotation = Quaternion.Identity; velocity = Vector3.Zero; body = default;
        if (entityId == SelfId && Self != null) { (feet, rotation) = Self(); return true; }
        if (!world.TryGetBody(entityId, out body)) return false;
        feet = body.Position; rotation = body.Rotation; velocity = body.Velocity;
        return true;
    }

    /// <summary>
    /// Whether a sound gets a ground reflection of its own: impulses only (a shot, a door, a knock), whose
    /// bounce lands inside the attack; on anything that lasts it is a comb that stands still. Not an echo
    /// copy, not a source with a size (its bounces are spread out), and not speech: a voice 3 m off on
    /// asphalt has a bounce 4 ms late at two thirds of its pressure (Acta Acustica 2024,
    /// doi 10.1051/aacus/2024002), and rendered it flanges. Something the ear uses is missing; until it
    /// is measured a voice has none. See docs/CLIENT_NOTES.md, "Speech has no ground reflection".
    /// </summary>
    private static bool HearsTheGround(in Pending item, bool spoken)
        => !spoken && IsImpulse(item.Sound) && !item.IsReflection && item.Sound.ExtentMetres <= 1f;

    /// <summary>Folds which way the speaker faces into the path's band gains.</summary>
    private static void Facing(ref SpatialEmitter e, Quaternion rotation, Vector3 listenerPosition)
    {
        var (low, mid, high) = Speech.Directivity(Vector3.Transform(Vector3.UnitZ, rotation), listenerPosition - e.Position);
        e.EqLow *= low; e.EqMid *= mid; e.EqHigh *= high;
    }

    /// <summary>A line being said by a body that is moving, and where its mouth is on that body; or a
    /// sound made inside a vehicle's cabin, and where in the vehicle's own frame.</summary>
    private struct Following
    {
        public SpatialEmitter Emitter;
        public int SourceEntityId;
        /// <summary>From the body, in the world's frame; for a sound in a cabin, in the vehicle's.</summary>
        public Vector3 Offset;
        public bool InCabin;
        /// <summary>The offset is in the body's own frame, turning only as it turns (yaw): a voice at a
        /// mouth, a shot at a muzzle, a driver's at the window.</summary>
        public bool BodyFrame;
        /// <summary>A talker's line: it faces a way, and is duller and quieter behind them.</summary>
        public bool Spoken;
        /// <summary>The listener's own body: the voice rides on the head like their own steps, with no
        /// path between the body and the ears.</summary>
        public bool OwnBody;
        public double Until;
        public double StartedAt;
        /// <summary>Not on a body at all: a sound travelling from <see cref="From"/> to <see cref="To"/>
        /// over <see cref="MoveSeconds"/>, off a panel facing <see cref="Face"/> (a sliding door's run).</summary>
        public bool Moving;
        /// <summary>A part of the thunder: at <see cref="Offset"/> from the listener, wherever the listener is.</summary>
        public bool Sky;
        public Vector3 From, To, Face;
        public float MoveSeconds;
        /// <summary>Where it was placed at its last update.</summary>
        public Vector3 At;

        // A one-off whose copies follow it (Pending.Group): the sound as it began, and the source, the ears and the
        // scene its copies were last found for.
        public int Group;
        public Pending Source;
        public Vector3 FoundFrom, HeardFrom;
        public object? FoundMap, FoundGeometry;
        public long FoundVersion;
        public double FoundAt;

        /// <summary>The same, its copies found for <paramref name="item"/> where it began.</summary>
        public Following Finding(in Pending item, IAcousticWorld world, Vector3 listener)
        {
            var f = this;
            f.At = item.Sound.Position;
            if (item.Group == 0) return f;
            f.Group = item.Group;
            f.Source = item;
            f.FoundFrom = item.Sound.Position;
            f.HeardFrom = listener;
            f.FoundMap = world.Rooms;
            f.FoundGeometry = world.Geometry;
            f.FoundVersion = world.GeometryVersion;
            f.FoundAt = f.StartedAt;
            return f;
        }
    }

    /// <summary>Every vehicle's windows as this client has them. Without it a cabin's windows are taken
    /// to be wherever the server last sent them.</summary>
    public OpenFPS.Audio.Acoustics.CabinWalls? Cabins { get; set; }

    /// <summary>Whether a sound was made inside the cabin of the vehicle that made it.</summary>
    private static bool InCabin(IAcousticWorld world, int sourceId, Vector3 at, out AcousticBody car, out VehicleProfile vehicle)
    {
        car = default; vehicle = null!;
        if (sourceId < 0 || !world.TryGetBody(sourceId, out car)) return false;
        if (OpenFPS.Audio.Acoustics.CabinWalls.Vehicle(car) is not { } v
            || !OpenFPS.Audio.Acoustics.CabinWalls.HasCabin(v)) return false;
        vehicle = v;
        return OpenFPS.Audio.Acoustics.CabinWalls.Contains(car, v, at);
    }

    /// <summary>A sound inside a cabin, heard from outside it: through the glass, the seals and whatever
    /// windows are down. From inside the same vehicle, nothing is in the way.</summary>
    private void ThroughCabin(ref SpatialEmitter e, AcousticBody car, VehicleProfile vehicle, double now)
    {
        if (car.Id == ListenerVehicleId) { e.InsideListenersVehicle = true; return; }
        float open = Cabins?.WindowsOpen(car, now) ?? car.WindowsOpen;
        var (low, mid, high) = OpenFPS.Audio.Acoustics.CabinWalls.LossDb(vehicle, open);
        e.EqLow *= OpenFPS.Audio.Acoustics.CabinWalls.Gain(low);
        e.EqMid *= OpenFPS.Audio.Acoustics.CabinWalls.Gain(mid);
        e.EqHigh *= OpenFPS.Audio.Acoustics.CabinWalls.Gain(high);
    }

    /// <summary>How long a voice has to start before following it stops. A line that lost the voice
    /// budget must not be submitted again: that would start it late, from the top.</summary>
    private const double StartGraceSeconds = 0.5;

    private readonly List<Following> _following = new();

    /// <summary>Moves every voice on a body or in a cabin to where its body is now, and every own-body
    /// voice to its point from the ears.</summary>
    private void FollowBodies(IAcousticWorld world, Vector3 listenerPosition, double now)
    {
        for (int i = _following.Count - 1; i >= 0; i--)
        {
            var f = _following[i];
            bool bodily = !f.Moving && !f.Sky;
            Vector3 feet = default, velocity = Vector3.Zero;
            Quaternion rotation = Quaternion.Identity, facing = Quaternion.Identity;
            AcousticBody body = default;
            bool found = !bodily || BodyNow(world, f.SourceEntityId, out feet, out rotation, out velocity, out body);
            if (now >= f.Until || !found
                || (now - f.StartedAt > StartGraceSeconds && !_audio.IsPlaying(f.Emitter.EntityId)))
            {
                _following.RemoveAt(i);
                continue;
            }
            if (bodily) facing = Yaw(rotation);
            var at = f.Sky ? listenerPosition + f.Offset
                   : f.Moving ? TransientSound.FacingListener(
                                    TransientSound.Along(f.From, f.To, f.MoveSeconds, (float)(now - f.StartedAt)), f.Face, listenerPosition)
                   : f.InCabin ? feet + Vector3.Transform(f.Offset, rotation)
                   : f.BodyFrame ? feet + Vector3.Transform(f.Offset, facing)
                   : feet + f.Offset;
            f.At = at;
            _following[i] = f;
            var e = f.Emitter;
            if (f.OwnBody)
            {
                // Part of the listener: at the point on their body from their ears, kept up to date as
                // they turn, with no path between the two and no wall to block it.
                e.FollowsListener = true;
                e.ListenerOffset = at - listenerPosition;
                e.Position = at;
                e.ApparentPosition = at;
                e.EffectiveDistance = Vector3.Distance(listenerPosition, at);
                e.Occlusion = 0f;
                e.EqLow = 1f; e.EqMid = 1f; e.EqHigh = 1f;
                e.AirLowDb = 0f; e.AirMidDb = 0f; e.AirHighDb = 0f;
                e.ApertureFactor = 1f;
                e.TransmissionBleed = 0f;
                e.Velocity = Vector3.Zero;
                e.CarriesPath = true;
                Voices.DeclareEvent(e.EntityId, f.SourceEntityId >= 0 ? f.SourceEntityId : VoiceRegistry.NoEntity,
                                     VoiceKind.Transient, e.Position, e.EarLevelDb);
                Voices.Refresh(e);
                continue;
            }
            // The simulator's answer for the speaker, as for any other source; the hand-rolled tracer
            // only until it has one.
            e.Velocity = f.Sky ? Vector3.Zero
                : f.Moving
                ? (now - f.StartedAt < f.MoveSeconds ? (f.To - f.From) / MathF.Max(0.01f, f.MoveSeconds) : Vector3.Zero)
                : velocity;
            // Told how fast it goes: a sliding door's handle passed a metre from where it was asked about
            // 1.6 s into its run and fell to the tracer until the next answer, 12-17 dB up for 170 ms
            // (City Hall's entrance, 2026-12-16).
            if (f.SourceEntityId >= 0) AskAbout(f.SourceEntityId, listenerPosition, at);
            if (f.SourceEntityId < 0 || !TryAsked(f.SourceEntityId, at, listenerPosition, out var path, e.Velocity.Length()))
                path = _acoustics.CalculateAcousticPath(world, f.SourceEntityId, listenerPosition, at);
            e.Position = at;
            e.ApparentPosition = path.ApparentPosition;
            e.EffectiveDistance = path.EffectiveDistance;
            e.Occlusion = path.Occlusion;
            e.EqLow = path.EqLow; e.EqMid = path.EqMid; e.EqHigh = path.EqHigh;
            e.AirLowDb = path.AirLowDb; e.AirMidDb = path.AirMidDb; e.AirHighDb = path.AirHighDb;
            e.ApertureFactor = path.ApertureFactor;
            e.TransmissionBleed = path.TransmissionBleed;
            e.TargetRegionId = path.RegionId;
            if (f.InCabin)
            {
                // Where the vehicle is now decides whether you are inside it with the sound: you may have
                // got in, or out, while the window was moving.
                e.InsideListenersVehicle = f.SourceEntityId == ListenerVehicleId;
                if (OpenFPS.Audio.Acoustics.CabinWalls.Vehicle(body) is { } vehicle)
                    ThroughCabin(ref e, body, vehicle, now);
            }
            else if (!f.Moving && !f.Sky && f.Spoken) Facing(ref e, rotation, listenerPosition);
            Voices.DeclareEvent(e.EntityId, f.SourceEntityId >= 0 ? f.SourceEntityId : VoiceRegistry.NoEntity,
                                 VoiceKind.Transient, e.Position, e.EarLevelDb);
            // Placed afresh in the budget, never asked for again: submitted in the tick its line ended, a
            // line started again from the top (S18).
            Voices.Refresh(e);
        }
    }

    /// <summary>A copy of a one-off sound that is playing, and the last point it came off.</summary>
    private struct HeardCopy
    {
        public SpatialEmitter Emitter;
        public Vector3 Bounce;
        public double StartedAt;
        /// <summary>Faded out: something solid stands between <see cref="Bounce"/> and the ears.</summary>
        public bool Shut;
        /// <summary>The one-off that moves which it is a copy of, which of its copies (<see cref="FollowCopies"/>), and
        /// where that one-off was when the copy was placed where it is.</summary>
        public int Group;
        public CopyKey Key;
        public Vector3 SourceAt;
        /// <summary>Faded out: its surface no longer answers its source where the source has moved to.</summary>
        public bool Lost;
    }

    private readonly List<HeardCopy> _copies = new();

    /// <summary>How far the ears move before the copies are looked at again, metres: well under a doorway's
    /// width, as the worker's routes are asked again (AsyncAcousticWorker.RouteReuseMetres).</summary>
    internal const float CopiesLookAgainMetres = 0.25f;

    // Where the ears were, and the scene, when the copies were last looked at. The snapshot's triangle world is
    // made anew when a door leaf moves (ClientGeometry.ForSnapshot), and the version when tiles come and go.
    private Vector3 _copiesHeardFrom = new(float.NaN);
    private object? _copiesMap, _copiesGeometry;
    private long _copiesVersion;

    /// <summary>
    /// A one-off's copies are found for where the ears were as it began. Once the ears have moved, or a door has,
    /// each is heard only while the way from where it last came off to the ears is clear, its bands taken to nothing
    /// and back over the mixer's smoothing: a telephone ringing in the next room is not still heard in full, by its
    /// copies, by someone who has shut the door on it. One ray a copy, and only when the ears have moved
    /// <see cref="CopiesLookAgainMetres"/> or the scene has changed.
    /// </summary>
    private void KeepCopiesTrue(IAcousticWorld world, Vector3 listenerPosition, double now)
    {
        for (int i = _copies.Count - 1; i >= 0; i--)
            if (now - _copies[i].StartedAt > StartGraceSeconds && !_audio.IsPlaying(_copies[i].Emitter.EntityId))
                _copies.RemoveAt(i);
        if (_copies.Count == 0) return;
        if (ReferenceEquals(world.Rooms, _copiesMap) && ReferenceEquals(world.Geometry, _copiesGeometry)
            && world.GeometryVersion == _copiesVersion
            && Vector3.DistanceSquared(listenerPosition, _copiesHeardFrom) < CopiesLookAgainMetres * CopiesLookAgainMetres)
            return;
        _copiesMap = world.Rooms;
        _copiesGeometry = world.Geometry;
        _copiesVersion = world.GeometryVersion;
        _copiesHeardFrom = listenerPosition;
        for (int i = 0; i < _copies.Count; i++)
        {
            var c = _copies[i];
            // Found again with its source (FollowCopies), or lost by it.
            if (c.Lost || (c.Group != 0 && _liveGroups.Contains(c.Group))) continue;
            bool shut = !Reaches(world, c.Bounce, listenerPosition, _stopBodies);
            if (shut == c.Shut) continue;
            c.Shut = shut;
            _copies[i] = c;
            // As it was placed, or with nothing let through; carried, so the mixer slews its bands to it.
            var e = c.Emitter;
            if (shut) { e.EqLow = 0f; e.EqMid = 0f; e.EqHigh = 0f; }
            e.CarriesPath = true;
            Voices.Refresh(e);
        }
    }

    /// <summary>How far a one-off that moves goes before its copies are found again, metres: a copy 2 m off turns
    /// by about three degrees, and the mixer's smoothing glides it there.</summary>
    internal const float CopiesFollowMetres = 0.1f;

    /// <summary>How soon a moving one-off's copies are found again at the soonest, seconds: twenty times a second, so
    /// a sound carried at 8 m/s is found every 0.4 m (a copy 6 m off turns about four degrees between) and a sliding
    /// door's run every 0.1 m.</summary>
    internal const double CopiesFollowSeconds = 0.05;

    /// <summary>How many moving one-offs have their copies found again in one update; the rest in the next. Each is
    /// the searches its copies were first found by, as costly as those a one-off makes as it starts: 0.3-0.5 ms in a
    /// house's living room, 0.3-1.2 ms on a street, and 1.7-2.5 ms more where a copy of copies came down it
    /// (MovingEchoesSpike, 2026-10-17).</summary>
    internal const int MaxCopyFindsPerUpdate = 1;

    /// <summary>Whether a moving one-off's copies follow it (the lab's before, with false).</summary>
    internal bool CopiesFollow { get; set; } = true;

    /// <summary>Moving one-offs whose copies were found again since the client started, and the time it took, in
    /// Stopwatch ticks (the lab, the tests).</summary>
    internal int CopyFinds { get; private set; }
    internal long CopyFindTicks { get; private set; }

    /// <summary>The copies of moving one-offs playing now: their voice, where each is, whether its surface still
    /// answers, its volume (the lab).</summary>
    internal IEnumerable<(int Voice, int Group, Vector3 Position, bool Lost, float Volume)> MovingCopies()
    {
        foreach (var c in _copies)
            if (c.Group != 0) yield return (c.Emitter.EntityId, c.Group, c.Emitter.Position, c.Lost, c.Emitter.Volume);
    }

    private int _nextGroup, _copyFindTurn;
    private readonly HashSet<int> _liveGroups = new();
    private readonly List<Pending> _refound = new();
    private readonly List<(int Copy, int Refound)> _matched = new();
    private readonly HashSet<int> _refoundTaken = new();

    /// <summary>How far a copy's image may be from where its plane puts the source now and still be the same copy,
    /// metres: rounding, and a face found a hair off another.</summary>
    internal const float SameImageMetres = 0.05f;

    /// <summary>The image of <paramref name="source"/> in the plane that made <paramref name="image"/> the image of
    /// <paramref name="was"/>: the plane half way between them, square to the line joining them.</summary>
    internal static Vector3 SamePlane(Vector3 source, Vector3 was, Vector3 image)
    {
        var axis = image - was;
        float length = axis.Length();
        if (length < 1e-4f) return source;
        var normal = axis / length;
        var middle = (image + was) * 0.5f;
        return source - 2f * Vector3.Dot(source - middle, normal) * normal;
    }
    /// <summary>While set, a copy found is put here instead of being queued to play (<see cref="QueueEcho"/>).</summary>
    private bool _refinding;

    /// <summary>
    /// A one-off that moves as it plays (a sliding door's handle crossing its doorway, a part of the thunder kept in
    /// its direction while the listener walks) has its copies found again from where it is now, by the searches that
    /// first placed them, as an engine's echoes are every frame (EngineReflections.Update): each copy still answered
    /// by its surface is moved to its new image, level and colour, carried so the mixer glides it there; one no longer
    /// answered fades out over the mixer's smoothing and plays on silent, to come back if it is answered again. A copy
    /// is never started late: a surface that begins to answer partway through gets none. Found again when the source
    /// has moved <see cref="CopiesFollowMetres"/> or the ears <see cref="CopiesLookAgainMetres"/>, at most every
    /// <see cref="CopiesFollowSeconds"/>, or the scene has changed; only by the searches that placed a copy still
    /// playing, and nothing at all for a one-off that stays where it began.
    /// </summary>
    private void FollowCopies(IAcousticWorld world, Vector3 listenerPosition, double now, EngineReflections? reflections)
    {
        _liveGroups.Clear();
        if (!CopiesFollow || _copies.Count == 0) return;
        int count = _following.Count, finds = 0;
        for (int k = 0; k < count; k++)
        {
            int i = (k + _copyFindTurn) % count;
            var f = _following[i];
            if (f.Group == 0) continue;
            _liveGroups.Add(f.Group);
            bool sameScene = ReferenceEquals(world.Rooms, f.FoundMap) && ReferenceEquals(world.Geometry, f.FoundGeometry)
                             && world.GeometryVersion == f.FoundVersion;
            if (sameScene && Vector3.DistanceSquared(f.At, f.FoundFrom) < CopiesFollowMetres * CopiesFollowMetres
                && Vector3.DistanceSquared(listenerPosition, f.HeardFrom) < CopiesLookAgainMetres * CopiesLookAgainMetres)
                continue;
            if (sameScene && now - f.FoundAt < CopiesFollowSeconds) continue;
            if (finds >= MaxCopyFindsPerUpdate) continue;
            finds++;
            f.FoundFrom = f.At;
            f.HeardFrom = listenerPosition;
            f.FoundMap = world.Rooms;
            f.FoundGeometry = world.Geometry;
            f.FoundVersion = world.GeometryVersion;
            f.FoundAt = now;
            _following[i] = f;
            FindCopiesAgain(f, world, listenerPosition, now, reflections);
        }
        _copyFindTurn++;
    }

    /// <summary>The copies of one moving one-off, found from where it is now and moved there.</summary>
    private void FindCopiesAgain(in Following f, IAcousticWorld world, Vector3 listenerPosition, double now, EngineReflections? reflections)
    {
        // Only the searches that placed a copy still playing: a copy is never started late, so a search that placed
        // none has nothing to move.
        bool room = false, facades = false, flutter = false;
        foreach (var c in _copies)
        {
            if (c.Group != f.Group) continue;
            room |= c.Key.Finder is CopyFinder.RoomMirror or CopyFinder.RoomWash;
            facades |= c.Key.Finder is CopyFinder.Facade or CopyFinder.FacadeTap;
            flutter |= c.Key.Finder == CopyFinder.Flutter;
        }
        if (!room && !facades && !flutter) return;
        CopyFinds++;
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        var sound = f.Source.Sound;
        sound.Position = f.At;
        var source = f.Source with { Sound = sound };
        _refound.Clear();
        _refinding = true;
        try
        {
            // As it was first heard (the play loop): a part of the thunder answered by the facades it shines on.
            if (source.Sky)
            {
                if (room) QueueEarlyEchoes(source, world, listenerPosition, MaxSkyRoomEchoes, washes: false);
                if (facades) QueueReflections(source, reflections, listenerPosition, now, diffuse: false);
            }
            else
            {
                if (room) QueueEarlyEchoes(source, world, listenerPosition);
                if (facades) QueueReflections(source, reflections, listenerPosition, now);
                if (flutter) QueueHigherOrderEchoes(source, world, listenerPosition);
            }
        }
        finally { _refinding = false; }

        // Each copy to the arrival off the same surfaces; failing that, a first-order copy to the same kind off the
        // same plane, whose image is where the plane puts the source now. A face shared by two solids (a storey's
        // band of a facade, a wall in two lengths) is answered by either: on Selby House's south wall the id changed
        // for one search in twenty, and the copy dropped out for it.
        _matched.Clear();
        _refoundTaken.Clear();
        for (int j = 0; j < _copies.Count; j++)
        {
            var c = _copies[j];
            if (c.Group != f.Group) continue;
            int found = -1;
            for (int n = 0; n < _refound.Count; n++)
                if (_refound[n].Key == c.Key && _refound[n].Bounce.HasValue && !_refoundTaken.Contains(n)) { found = n; break; }
            if (found >= 0) _refoundTaken.Add(found);
            _matched.Add((j, found));
        }
        for (int m = 0; m < _matched.Count; m++)
        {
            if (_matched[m].Refound >= 0) continue;
            var c = _copies[_matched[m].Copy];
            if (c.Key.Order != 1 || c.Key.Finder is not (CopyFinder.RoomMirror or CopyFinder.RoomWash or CopyFinder.Facade)) continue;
            var image = SamePlane(f.At, c.SourceAt, c.Emitter.Position);
            int found = -1;
            float best = SameImageMetres * SameImageMetres;
            for (int n = 0; n < _refound.Count; n++)
            {
                var p = _refound[n];
                if (_refoundTaken.Contains(n) || !p.Bounce.HasValue || p.Key.Finder != c.Key.Finder || p.Key.Order != 1) continue;
                float d2 = Vector3.DistanceSquared(p.Sound.Position, image);
                if (d2 <= best) { best = d2; found = n; }
            }
            if (found >= 0) { _refoundTaken.Add(found); _matched[m] = (_matched[m].Copy, found); }
        }

        var weather = world.Air;
        foreach (var (j, found) in _matched)
        {
            var c = _copies[j];
            var e = c.Emitter;
            if (found < 0)
            {
                // No longer answered from here: faded out, and played on silent.
                if (c.Lost) continue;
                c.Lost = true;
                c.Shut = true;
                _copies[j] = c;
                e.EqLow = 0f; e.EqMid = 0f; e.EqHigh = 0f;
                e.CarriesPath = true;
                Voices.Refresh(e);
                continue;
            }
            // Placed as the play loop places a copy, at its new image.
            var p = _refound[found];
            float dist = Vector3.Distance(listenerPosition, p.Sound.Position);
            var placed = _audio.Hearing.PlaceWorking(p.SourceLevelDb, p.Sound.ExtentMetres, WorkingFor(p.SourceEntityId));
            e.Position = p.Sound.Position;
            e.ApparentPosition = p.Sound.Position;
            e.EffectiveDistance = dist;
            (e.AirLowDb, e.AirMidDb, e.AirHighDb) = AirAbsorption.LossDb(dist, weather.Humidity, weather.Celsius,
                                                                           weather.PressureMillibars, weather.AbsorptionMultiplier);
            e.EqLow = MathF.Pow(10f, p.EchoLowDb / 20f);
            e.EqMid = 1f;
            e.EqHigh = MathF.Pow(10f, p.EchoHighDb / 20f);
            e.Volume = placed.Gain * p.CopyGain;
            e.EarCopyDb = 20f * MathF.Log10(p.CopyGain);
            e.CarriesPath = true;
            c.Emitter = e;
            c.Bounce = p.Bounce!.Value;
            c.Key = p.Key;
            c.SourceAt = p.SourceAt;
            c.Lost = false;
            c.Shut = false;
            _copies[j] = c;
            Voices.DeclareEvent(e.EntityId, p.SourceEntityId >= 0 ? p.SourceEntityId : VoiceRegistry.NoEntity,
                                 VoiceKind.Transient, e.Position, p.Sound.LevelDb);
            Voices.Refresh(e);
        }
        _refound.Clear();
        _matched.Clear();
        CopyFindTicks += System.Diagnostics.Stopwatch.GetTimestamp() - began;
    }

    /// <summary>How far off its surface a copy's last leg is taken to begin, metres: clear of the face it came off.</summary>
    internal const float OffSurfaceMetres = 0.02f;

    /// <summary>
    /// Whether a copy that last came off a surface at <paramref name="bounce"/> still reaches <paramref name="listener"/>:
    /// nothing a copy is found among (what stays put, door leaves where they stand now, the ground) is between them.
    /// One ray.
    /// </summary>
    internal static bool Reaches(IAcousticWorld world, Vector3 bounce, Vector3 listener, List<AcousticBody>? scratch = null)
    {
        Vector3 way = listener - bounce;
        float length = way.Length();
        if (length <= 2f * OffSurfaceMetres) return true;
        Vector3 dir = way / length;
        return !Stopped(world, bounce + dir * OffSurfaceMetres, dir, length - OffSurfaceMetres, scratch ?? new List<AcousticBody>());
    }

    /// <summary>What stops a copy, as the reflection scene has it (AcousticBoxes.FromWorld): a fixed solid box
    /// that is not itself a sound source, or the ground. People and vehicles do not.</summary>
    private static bool StopsCopies(in AcousticBody body)
    {
        if (body.Moves || !body.Fixed) return false;
        if (body.Shape == ColliderShape.Terrain) return true;
        return body.Solid && body.Shape == ColliderShape.Box && string.IsNullOrEmpty(body.SoundId);
    }

    /// <summary>Whether anything that stops a copy (<see cref="StopsCopies"/>) lies along the ray: the triangle world
    /// for the fixed solids it holds, then the boxes of what it does not (what moves, the solids it is not holding),
    /// or every box round the ray without one. The game's own sight ray asked the same of its entities.</summary>
    private static bool Stopped(IAcousticWorld world, Vector3 start, Vector3 dir, float maxDist, List<AcousticBody> bodies)
    {
        float hitDistance = maxDist;
        bool found = false;
        Vector3 center = start + (dir * (maxDist / 2.0f));
        if (AcousticRays.UsesTriangles(world))
        {
            var filter = new CopyStops { World = world, Stale = world.GeometryStale };
            if (world.Geometry!.Enter(start, dir, maxDist, OpenFPS.Geometry.GeometryLayers.Physical, ref filter, out var h)
                && h.T < hitDistance && world.TryGetBody(h.Owner, out _))
            {
                hitDistance = h.T; found = true;
            }
            world.Unindexed(staticOnly: false, bodies);
        }
        else world.Near(center, (maxDist / 2.0f) + 1.0f, staticOnly: false, bodies);

        foreach (var body in bodies)
        {
            if (body.Size.X <= 0) continue;
            if (!StopsCopies(body)) continue;
            bool intersected;
            float dist = maxDist;
            if (body.Shape == ColliderShape.Box)
                intersected = GeometryUtils.RayIntersectsOBB(start, dir, body.Position, body.Size, body.Rotation, out dist);
            else
            {
                intersected = body.Shape switch
                {
                    ColliderShape.Sphere => GeometryUtils.LineIntersectsSphere(start, start + dir * maxDist, body.Position, body.Size.X / 2.0f),
                    ColliderShape.Cylinder or ColliderShape.Cone => GeometryUtils.RayIntersectsCylinder(start, dir, body.Position, body.Size.X / 2.0f, body.Size.Y, out dist),
                    _ => false
                };
                if (intersected && body.Shape == ColliderShape.Sphere) dist = Vector3.Distance(start, body.Position) - (body.Size.X / 2f);
            }
            if (intersected && dist >= 0 && dist < hitDistance)
            {
                hitDistance = dist;
                found = true;
            }
        }
        return found;
    }

    /// <summary>A triangle's owner stops a copy: not being rebuilt, and a thing that stops copies.</summary>
    private struct CopyStops : OpenFPS.Geometry.IGeometryFilter
    {
        public IAcousticWorld World;
        public IReadOnlySet<int>? Stale;
        public readonly bool Accept(int owner, in OpenFPS.Geometry.Surface surface)
            => owner != int.MinValue && (Stale == null || !Stale.Contains(owner))
               && World.TryGetBody(owner, out var body) && StopsCopies(body);
    }

    /// <summary>
    /// How many of a transient's far reflections may play, the strongest: a voice budget, not an
    /// acoustic one. Each is a voice, a binaural slot of ninety-six and an FMOD channel, and at four one
    /// round of applause from eleven blocks of stand put fifty voices up and squeezed the cars out.
    /// </summary>
    private const int MaxEchoes = 2;

    /// <summary>
    /// Points across a scattering surface that also radiate its share: two decorrelated arrivals are the
    /// difference between a copy and a wash. A continuous source needs none, its scatter being in the
    /// traced reverb; nothing else accounts for a clap's.
    /// </summary>
    private const int DiffuseTaps = 2;

    /// <summary>How many one-offs and copies have been heard: each its own voice.</summary>
    private int _nextVoice;

    /// <summary>How many copies of copies a one-off sound gets. Three kept only the first crossings
    /// of a street; the flutter that follows a shot down it is a couple of dozen (EarlyReflections
    /// .FindFlutter), and each is an event of its own, short-lived.</summary>
    private const int MaxHigherOrderEchoes = EarlyReflections.MaxFlutterArrivals;
    private readonly List<EarlyReflections.Arrival> _higher = new();

    /// <summary>A short impact (a shot, a slam, a clap) rather than a sustained sound.</summary>
    private static bool IsImpulse(in TransientSound s) => s.Character == SoundCharacter.Knock && s.DecaySeconds <= 1f;

    /// <summary>Is the listener in a room, where copies of copies are dense and the reverb is the tail?</summary>
    private bool ListenerEnclosed(IAcousticWorld world, Vector3 listenerPosition)
        => world.Rooms != null
           && world.Rooms.Regions.TryGetValue(_acoustics.GetRegionAt(world, listenerPosition), out var room)
           && RoomAcoustics.IsEnclosure(room);

    /// <summary>
    /// The second and later bounces of a one-off sound, outdoors only: the clap handed between two
    /// facades, a street's width later each time. An event, which a voice of its own can render; a
    /// sustained sound's copies are not, and in a room the copies of copies are the reverb's tail.
    /// </summary>
    private void QueueHigherOrderEchoes(in Pending item, IAcousticWorld world, Vector3 listenerPosition, double now = 0,
                                        List<EarlyReflections.Arrival>? higher = null)
    {
        if (ListenerEnclosed(world, listenerPosition)) return;

        float direct = Vector3.Distance(item.Sound.Position, listenerPosition);
        float reference = _audio.Hearing.PlaceWorking(item.Sound.LevelDb, item.Sound.ExtentMetres, WorkingFor(item.SourceEntityId)).ReferenceDistance;
        // The roll down a street is for an impulse: two dozen copies of a horn are a cloud, not a flutter.
        bool flutter = IsImpulse(item.Sound);
        float speed = _audio.Atmosphere.SpeedOfSound;
        // The search takes 30-50 ms outdoors, so it runs on a worker when the triangle world is there to read from (the
        // box list's caches are the placement thread's), and not for a moving sound's search again, which stays in line.
        var geo = _work != null && !_refinding && !_warmDryRun && _acoustics.Levers.FlutterTrace == null ? _acoustics.ReflectionWorldFor(world) : null;
        if (geo != null)
        {
            var source = item;
            var at = item.Sound.Position;
            int map = _mapGeneration;
            var found = new List<EarlyReflections.Arrival>();
            BackgroundWork.Run(_work, "One-off echo search", () =>
            {
                try
                {
                    EarlyReflections.Find(at, listenerPosition, geo, found, speed, maxOrder: EarlyReflections.MaxOrder,
                                          separateFirst: true, flutter: flutter);
                    _higherFound.Enqueue((source, found, map, now, direct, reference));
                }
                catch (Exception ex)
                {
                    Serilog.Log.Warning(ex, "[ECHO] could not search the copies of {Id}", source.SoundId);
                }
            });
            return;
        }

        higher ??= _higher;
        _acoustics.FindReflections(world, item.Sound.Position, listenerPosition, higher, speed,
                              maxOrder: EarlyReflections.MaxOrder, separateFirst: true, flutter: flutter);
        PlaceHigherOrder(item, higher, direct, reference, null);
    }

    /// <summary>Queues the copies of copies found for a one-off, each started early by how late a worker found it
    /// (<paramref name="foundFor"/> is the clock its source played on).</summary>
    private void PlaceHigherOrder(in Pending item, List<EarlyReflections.Arrival> arrivals, float direct, float reference, double? foundFor)
    {
        int added = 0;
        foreach (var a in arrivals)
        {
            if (a.Order < 2 || !EarlyReflections.IsSeparateEvent(a)) continue;
            if (a.ExtraDelaySeconds <= RoomEchoes.WindowSeconds) continue;   // placed by QueueEarlyEchoes
            // Loud enough against the sound it is a copy of to be heard as a second event at all.
            if (a.GainMid < ImageSource.EchoAudibleRatio) continue;
            // Placed at the image, which is the path length away: undo what the engine will do there
            // against what it does to the direct sound, as QueueReflections does.
            float gain = EarlyReflections.PlacedCopyGain(a.GainMid, a.PathLength, direct, reference);
            if (gain < ImageSource.MinGain) continue;
            gain *= _audio.Mix.CopiesTrim;   // /copies
            var echo = item.Sound;
            echo.Position = a.ImagePosition;
            echo.LevelDb = item.Sound.LevelDb + 20f * MathF.Log10(gain);
            QueueEcho(new Pending
            {
                Sound = echo,
                CopyGain = gain, SourceLevelDb = item.Sound.LevelDb,
                // Each crossing is the crack again, a little duller for every surface.
                SoundId = item.SoundId,
                EchoLowDb = SpecularLoss(a.Scattering, a.Order).LowDb,
                EchoHighDb = SpecularLoss(a.Scattering, a.Order).HighDb,
                SourceEntityId = item.SourceEntityId,
                // Not delayed here (see QueueReflections).
                DueAt = item.DueAt,
                IsReflection = true,
                Seed = item.Seed,
                Bounce = a.HitPoint,
                Group = item.Group, Key = new CopyKey(CopyFinder.Flutter, a.SurfaceId, a.Order, 0), SourceAt = item.Sound.Position,
                FoundFor = foundFor,
            });
            if (++added >= MaxHigherOrderEchoes) break;
        }
    }

    // ── The room you are in: its first answers, from where they come ─────────────────────────
    //
    // The traced room response is almost all omnidirectional (Marlow flat 01F: the directional
    // channels 20 dB under the omni), heard in the middle of the head (interaural correlation
    // 0.85-0.95 in a capture). What places a room round you is its first reflections, which the
    // library plans (RoomEchoes.Plan); this queues them as voices of their own, with each first-order
    // wall's scattered share as its wash (EchoId).

    private readonly List<EarlyReflections.Arrival> _room = new();
    private readonly List<RoomEcho> _roomPlan = new();

    private void QueueEarlyEchoes(in Pending item, IAcousticWorld world, Vector3 listenerPosition,
                                  int maxMirrors = int.MaxValue, bool washes = true,
                                  List<EarlyReflections.Arrival>? room = null, List<RoomEcho>? plan = null)
    {
        int mirrors = 0;
        Vector3 src = item.Sound.Position;
        room ??= _room; plan ??= _roomPlan;
        long findAt = System.Diagnostics.Stopwatch.GetTimestamp();
        _acoustics.FindReflections(world, src, listenerPosition, room, _audio.Atmosphere.SpeedOfSound,
                              maxOrder: 2, keep: RoomEchoes.MaxEchoes * 2,
                              maxExtraPathMetres: RoomEchoes.WindowSeconds * _audio.Atmosphere.SpeedOfSound);
        if (LabTiming)
        {
            _labLastEarlyFindMs = LabMs(findAt);
            _labLastEarlyWorld = _acoustics.LabFindWorld;
            _labLastEarlySolidsMs = _acoustics.LabSolidsMs;
            LabEarlyFindMs += _labLastEarlyFindMs;
            LabEarlyCalls++;
        }
        findAt = System.Diagnostics.Stopwatch.GetTimestamp();
        float direct = Vector3.Distance(src, listenerPosition);
        float reference = _audio.Hearing.PlaceWorking(item.Sound.LevelDb, item.Sound.ExtentMetres, WorkingFor(item.SourceEntityId)).ReferenceDistance;
        RoomEchoes.Plan(room, src, listenerPosition, direct, reference,
                       _audio.Mix.CopiesTrim, audible: true, plan);   // /copies
        if (LabTiming) { _labLastEarlyPlanMs = LabMs(findAt); LabEarlyPlanMs += _labLastEarlyPlanMs; }
        findAt = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach (var e in plan)
        {
            if (e.InVoice) continue;
            var a = e.Arrival;
            // A first-order wall's scattered share, as its wash: the sound smeared by its roughness.
            if (washes && e.WashGain >= ImageSource.MinGain) QueueWash(item, a, e.WashGain);
            float gain = e.MirrorGain;
            if (gain < ImageSource.MinGain) continue;
            if (++mirrors > maxMirrors) break;
            var echo = item.Sound;
            echo.Position = a.ImagePosition;
            echo.LevelDb = item.Sound.LevelDb + 20f * MathF.Log10(gain);
            var loss = SpecularLoss(a.Scattering, a.Order);
            // What the surfaces took from each band, against the middle: carpet keeps the bass and
            // eats the top, plaster the other way round.
            float lowDb = 20f * MathF.Log10(MathF.Max(1e-4f, a.GainLow) / MathF.Max(1e-4f, a.GainMid));
            float highDb = 20f * MathF.Log10(MathF.Max(1e-4f, a.GainHigh) / MathF.Max(1e-4f, a.GainMid));
            QueueEcho(new Pending
            {
                Sound = echo,
                CopyGain = gain, SourceLevelDb = item.Sound.LevelDb,
                SoundId = item.SoundId,
                EchoLowDb = loss.LowDb + lowDb,
                EchoHighDb = loss.HighDb + highDb,
                SourceEntityId = item.SourceEntityId,
                DueAt = item.DueAt,                 // not delayed here (see QueueReflections)
                IsReflection = true,
                Seed = item.Seed,
                Bounce = a.HitPoint,
                Group = item.Group, Key = new CopyKey(CopyFinder.RoomMirror, a.SurfaceId, a.Order, 0), SourceAt = item.Sound.Position,
            });
        }
        if (LabTiming) { _labLastEarlyQueueMs = LabMs(findAt); LabEarlyQueueMs += _labLastEarlyQueueMs; }
    }

    /// <summary>A first-order wall's scattered share: the wash of the sound from where the wall
    /// answers, coloured by what the wall absorbs but not by the mirror's loss.</summary>
    private void QueueWash(in Pending item, in EarlyReflections.Arrival a, float gain)
    {
        var wash = item.Sound;
        wash.Position = a.ImagePosition;
        wash.LevelDb = item.Sound.LevelDb + 20f * MathF.Log10(gain);
        float lowDb = 20f * MathF.Log10(MathF.Max(1e-4f, a.GainLow) / MathF.Max(1e-4f, a.GainMid));
        float highDb = 20f * MathF.Log10(MathF.Max(1e-4f, a.GainHigh) / MathF.Max(1e-4f, a.GainMid));
        QueueEcho(new Pending
        {
            Sound = wash,
            CopyGain = gain, SourceLevelDb = item.Sound.LevelDb,
            SoundId = EchoId(item, scattered: true, a.Scattering),
            EchoLowDb = lowDb,
            EchoHighDb = highDb,
            SourceEntityId = item.SourceEntityId,
            DueAt = item.DueAt,
            IsReflection = true,
            Seed = item.Seed,
            Bounce = a.HitPoint,
            Group = item.Group, Key = new CopyKey(CopyFinder.RoomWash, a.SurfaceId, a.Order, 0), SourceAt = item.Sound.Position,
        });
    }

    /// <summary>
    /// The same sound again off a wall further out (a facade up the street): queued as another pending
    /// sound at its mirror image, at the direct level times what the surface kept with the extra
    /// spreading undone, since the engine spreads it from the image itself (twice, a wall answered a near
    /// source and went silent for a far one).
    /// </summary>
    private void QueueReflections(in Pending item, EngineReflections? reflections,
                                  Vector3 listenerPosition, double now, bool diffuse = true,
                                  List<ReflectingSurface>? near = null, List<int>? hits = null)
    {
        if (reflections == null || reflections.SurfaceCount == 0) return;

        if (LabTiming) { reflections.LabTiming = true; SpatialAcoustics.LabTiming = true; }
        Span<Reflection> found = stackalloc Reflection[MaxEchoes];
        // Through the echo search, which tests both legs for obstruction: an echo that cannot be blocked
        // is all that is left when the direct sound is ("I only hear the reflections of the clapping").
        long findAt = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = reflections.FindReflections(item.Sound.Position, listenerPosition,
                                            _audio.Atmosphere.SpeedOfSound, found, diffuse ? DiffuseTaps : 0, near, hits);
        if (LabTiming) { LabReflectionFindMs += LabMs(findAt); LabReflectionCalls++; }
        if (n == 0) return;

        long queueAt = System.Diagnostics.Stopwatch.GetTimestamp();
        float directDist = Vector3.Distance(item.Sound.Position, listenerPosition);
        float reference = _audio.Hearing.PlaceWorking(item.Sound.LevelDb, item.Sound.ExtentMetres, WorkingFor(item.SourceEntityId)).ReferenceDistance;
        for (int i = 0; i < n; i++)
        {
            var r = found[i];
            // A scattered tap is a wash, rendered from the sound's own model, which thunder has not.
            if (!diffuse && r.IsDiffuse) continue;
            // Inside the window the surface is already placed by QueueEarlyEchoes; this is the facade
            // up the street, a separate event.
            if (r.DelaySeconds <= RoomEchoes.WindowSeconds) continue;
            // Loud enough, against the sound it is a copy of, to be heard as a second event at all.
            if (r.Gain < ImageSource.EchoAudibleRatio) continue;

            float gain = EarlyReflections.PlacedCopyGain(r.Gain, r.PathLength, directDist, reference);
            if (gain < ImageSource.MinGain) continue;
            gain *= _audio.Mix.CopiesTrim;   // /copies

            var echo = item.Sound;
            echo.Position = r.ApparentPosition;
            echo.LevelDb = item.Sound.LevelDb + 20f * MathF.Log10(gain);
            QueueEcho(new Pending
            {
                Sound = echo,
                CopyGain = gain, SourceLevelDb = item.Sound.LevelDb,
                SoundId = EchoId(item, r.IsDiffuse, r.Scattering),
                Seed = item.Seed,
                // The mirror copy loses its top to the surface's roughness; the scattered taps are
                // that roughness already, and the wash is their colour.
                EchoLowDb = r.IsDiffuse ? 0f : SpecularLoss(r.Scattering, 1).LowDb,
                EchoHighDb = r.IsDiffuse ? 0f : SpecularLoss(r.Scattering, 1).HighDb,
                SourceEntityId = item.SourceEntityId,
                // On time: the facade delays every submission by its own distance, and the image is the
                // whole path away. Adding the delay here too made a facade's slapback 180 ms, not 90.
                DueAt = item.DueAt,
                IsReflection = true,
                Bounce = r.BouncePoint,
                Group = item.Group,
                Key = new CopyKey(r.IsDiffuse ? CopyFinder.FacadeTap : CopyFinder.Facade, r.SurfaceId, 1, TapOf(found, i)),
                SourceAt = item.Sound.Position,
            });
        }
        if (LabTiming) { _labLastReflectionQueueMs = LabMs(queueAt); LabReflectionQueueMs += _labLastReflectionQueueMs; }
    }

    /// <summary>Which of its surface's scattered taps a facade's arrival is, counted in the order found; zero for a
    /// mirror.</summary>
    private static int TapOf(ReadOnlySpan<Reflection> found, int i)
    {
        if (!found[i].IsDiffuse) return 0;
        int tap = 0;
        for (int k = 0; k < i; k++)
            if (found[k].IsDiffuse && found[k].SurfaceId == found[i].SurfaceId) tap++;
        return tap;
    }

    /// <summary>
    /// Renders one sound: a named model by its key's prefix (a gunshot, a door, a crowd, speech), and
    /// anything else as one of the generic characters (TransientSynth).
    /// </summary>
    private float[] RenderOne(TransientSound sound, int seed)
    {
        // A recording, decoded here off the game thread.
        if (Speech.TryParseKey(sound.SynthKey, out string line))
            return SpokenLine(line);
        if (!string.IsNullOrEmpty(sound.SynthKey)
            && sound.SynthKey.StartsWith("weapon:", StringComparison.OrdinalIgnoreCase))
        {
            string id = sound.SynthKey["weapon:".Length..];
            if (WeaponRegistry.TryGet(id, out var weapon))
                return WeaponSynth.MuzzleBlast(WeaponProfile.From(weapon), seed);
        }
        // The admin gun, the teleporter and things handed over: designed sounds, each from its key.
        if (AdminGunSynth.TryRender(sound.SynthKey, seed, out var designed))
            return designed;
        // A bullet going by: the N-wave of its shock, or a piece of a subsonic one's whizz, each
        // worked from its key (BulletFlyby). Both are full scale at the level the server declared.
        if (BulletFlyby.TryParseCrack(sound.SynthKey, out float crackSeconds))
            return BulletFlyby.RenderCrack(crackSeconds, TransientSynth.SampleRate);
        if (BulletFlyby.TryParseWhizz(sound.SynthKey, out var whizz))
            return BulletFlyby.RenderWhizz(whizz, TransientSynth.SampleRate, seed & 3);
        // A round striking something, what it throws off landing, and a ricochet's tumbling slug
        // whining away: each worked from its key (BulletImpact, Ricochet), full scale at the level the
        // server declared from the same key.
        if (BulletImpact.TryParseHit(sound.SynthKey, out var strike))
            return BulletImpact.RenderHit(strike, TransientSynth.SampleRate, seed & 3);
        if (BulletImpact.TryParseDebris(sound.SynthKey, out var debris))
            return BulletImpact.RenderDebris(debris, TransientSynth.SampleRate, seed & 3);
        if (Ricochet.TryParseWhine(sound.SynthKey, out var whine))
            return Ricochet.RenderWhine(whine, TransientSynth.SampleRate, seed & 3);
        // A gun worked by hand: a reload's routine, or a trigger on an empty chamber.
        if (WeaponHandling.TryParseKey(sound.SynthKey, out var handling))
            return WeaponHandling.Render(handling, TransientSynth.SampleRate, seed);
        // A crowd: many impacts, not one event.
        if (Applause.TryParseKey(sound.SynthKey, out var crowd))
            return Applause.Render(crowd, TransientSynth.SampleRate, seed);
        if (sound.SynthKey == Applause.ClapKey)
            return Applause.RenderClap(TransientSynth.SampleRate, seed);
        if (DoorKnock.TryParseKey(sound.SynthKey, out int knocks))
            return DoorKnock.Render(knocks, TransientSynth.SampleRate, seed);
        // A car door: a mechanism fitted to a recording, which one knock and one ring could not be.
        if (CarDoor.TryParseKey(sound.SynthKey, out bool closing))
            return _audio.Lab.CarDoorMechanism
                ? CarDoorMechanism.Render(closing, CarDoorParts.Economy, TransientSynth.SampleRate, seed)
                : CarDoor.Render(closing, TransientSynth.SampleRate, seed);
        // The simulated models (doors, the key in a lock, a lift door, a car window, breaking glass).
        if (IsDoorModelKey(sound.SynthKey))
            return RenderDoorKey(sound.SynthKey!, _fullScaleDb, _audio.DoorRenders);
        // A struck thing (a bump, a knock or a tap on anything): its own modes, from its key (StruckThings),
        // placed at its own render's level.
        if (StruckThings.TryParseKey(sound.SynthKey, out var struck))
        {
            var pcm = StruckThings.Render(struck, TransientSynth.SampleRate, out float struckDb);
            _fullScaleDb[sound.SynthKey!] = struckDb;
            return pcm;
        }
        // A thing landing on a floor as built (Drops), the same way.
        if (Drops.TryParseKey(sound.SynthKey, out var drop))
        {
            var pcm = Drops.Render(drop, TransientSynth.SampleRate, out float dropDb);
            _fullScaleDb[sound.SynthKey!] = dropDb;
            return pcm;
        }

        return TransientSynth.Render(sound, seed);
    }

    /// <summary>
    /// A recorded line, brought to <see cref="Speech.BufferLoudnessLufs"/>: the server's level assumes
    /// every line equally loud, and a quieter take is not a quieter person. A missing line is silent
    /// and logged once.
    /// </summary>
    private float[] SpokenLine(string soundId)
    {
        if (!_audio.TryDecodeMono(soundId, out var pcm, out int rate) || pcm.Length == 0)
        {
            if (_missingLines.Add(soundId))
                Serilog.Log.Warning("[SPEECH] no recording for {Line}; it is silent", soundId);
            return new float[16];
        }
        if (rate != TransientSynth.SampleRate) pcm = Resample(pcm, rate, TransientSynth.SampleRate);
        double lufs = Speech.LoudnessLufs(pcm);
        if (lufs > -90.0)
        {
            float gain = (float)Math.Pow(10.0, (Speech.BufferLoudnessLufs - lufs) / 20.0);
            for (int i = 0; i < pcm.Length; i++) pcm[i] = Math.Clamp(pcm[i] * gain, -1f, 1f);
        }
        return pcm;
    }

    private readonly HashSet<string> _missingLines = new();

    /// <summary>A rendered one-shot (at <see cref="TransientSynth.SampleRate"/>) brought to the mixer's
    /// rate, band-limited, on the worker that rendered it (MixerQuality.Resample).</summary>
    private (string Id, float[] Pcm, int Rate) AtMixerRate(string id, float[] pcm)
    {
        int rate = _audio.MixerRate;
        return (id, MixerQuality.Resample(pcm, TransientSynth.SampleRate, rate), rate);
    }

    /// <summary>A line at another rate brought to the render rate, band-limited. The shipped lines are
    /// already at 48 kHz; this is for a file that is not, so it plays at the right pitch, and without the
    /// images linear interpolation left above the old Nyquist.</summary>
    internal static float[] Resample(float[] pcm, int from, int to) => MixerQuality.Resample(pcm, from, to);

    /// <summary>Linear interpolation (the AudioLab's thunder spike).</summary>
    internal static float[] ResampleLinear(float[] pcm, int from, int to)
    {
        int n = (int)((long)pcm.Length * to / from);
        var y = new float[Math.Max(1, n)];
        double step = (double)from / to;
        for (int i = 0; i < y.Length; i++)
        {
            double x = i * step;
            int k = (int)x;
            float f = (float)(x - k);
            float a = pcm[Math.Min(k, pcm.Length - 1)], b = pcm[Math.Min(k + 1, pcm.Length - 1)];
            y[i] = a + (b - a) * f;
        }
        return y;
    }

    /// <summary>What a mirror copy loses at the bottom and the top to the surfaces' roughness, dB.</summary>
    internal static (float LowDb, float HighDb) SpecularLoss(float scattering, int bounces)
        => ImageSource.SpecularBandLossDb(scattering, bounces);

    /// <summary>
    /// What an echo plays. The mirror share is the sound itself, a crack from the wall: smeared, a shot
    /// off steel or concrete came back a ringing, processed copy. Only the scattered share, the taps
    /// across the face (ImageSource), is a wash: the sound through the engines' EchoDiffuser (about a
    /// millisecond for glass and polished steel, a dozen for brick), five steps of roughness, each
    /// rendered once per sound and seed.
    /// </summary>
    private string EchoId(in Pending item, bool scattered, float scattering)
        => scattered ? DiffusedId(item, scattering) : item.SoundId;

    private string DiffusedId(in Pending item, float scattering)
    {
        int step = (int)MathF.Round(Math.Clamp(scattering, 0f, 1f) * 4f);
        string id = $"{item.SoundId}~wash{step}";
        if (_warmDryRun) return id;
        // Found again for a moving one-off, a copy already playing has its wash.
        if (!_refinding && !_registered.Contains(id) && _rendering.Add(id))
        {
            var sound = item.Sound;
            int seed = item.Seed;
            OpenFPS.Native.Platform.FlushToZero.Ahead("a sound's render", () => _rendered.Enqueue(AtMixerRate(id, Diffuse(RenderOne(sound, seed), step / 4f, seed))));
        }
        return id;
    }

    /// <summary>Whether the calling thread is running the one-off warm-up: its answer is thrown away, and
    /// nothing may be queued or rendered from it (the placement thread's own lists stay its own).</summary>
    [ThreadStatic] private static bool _warmDryRun;

    /// <summary>An echo joins the queue if its washed copy exists, or waits for it like a first hearing.</summary>
    private void QueueEcho(Pending echo)
    {
        if (_warmDryRun) return;
        if (_refinding) { _refound.Add(echo); return; }
        if (_registered.Contains(echo.SoundId)) _pending.Add(echo);
        else _awaitingRender.Add(echo);
    }

    /// <summary>
    /// Runs the whole one-off placement pass once on the calling thread with a throwaway source, and throws
    /// the answer away: no voice, nothing queued, nothing rendered. The first one-off of a login paid
    /// 11-24 ms in its update, nearly all of it first-call compilation of these methods (QueueEarlyEchoes,
    /// QueueReflections, the image-source search, CalculateAcousticPath), so the map's arrival has the work
    /// pool compile and warm them before a sound can need them. Safe beside the placement pass: the scratch
    /// lists are the caller's, and the queue and the washed render are stubbed out on this thread.
    /// This is the hand-rolled tracer only, never Steam Audio's simulator (a warm-up that called that from
    /// another thread crashed the process in 2026-10).
    /// </summary>
    internal void WarmPlacement(IAcousticWorld world, Vector3 listener, EngineReflections? reflections)
    {
        if (_warmDryRun) return;
        _warmDryRun = true;
        try
        {
            var sound = new TransientSound
            {
                Character = SoundCharacter.Knock, Position = listener + new Vector3(12f, 0f, 8f),
                LevelDb = 100f, DecaySeconds = 0.5f, Noisiness = 0.5f,
            };
            var item = new Pending { Sound = sound, SoundId = "synth:warm", SourceEntityId = -1, DueAt = 0, Seed = 0 };
            var room = new List<EarlyReflections.Arrival>();
            var plan = new List<RoomEcho>();
            QueueEarlyEchoes(item, world, listener, room: room, plan: plan);
            _acoustics.WarmPath(world, listener, sound.Position);
            if (reflections != null && reflections.SurfaceCount > 0)
            {
                var near = new List<ReflectingSurface>();
                var hits = new List<int>();
                QueueReflections(item, reflections, listener, 0, near: near, hits: hits);
                QueueHigherOrderEchoes(item, world, listener, 0, new List<EarlyReflections.Arrival>());
                // The grown lists go back for the placement thread's first search to use.
                reflections.AdoptScratch(near, hits);
            }
            // A first one-off with no wall in reach never reaches these, and the next one is then the first
            // to compile them; call each once on a throwaway echo.
            var echo = item with { IsReflection = true };
            DiffusedId(echo, 0.5f);
            QueueWash(item, new EarlyReflections.Arrival(
                sound.Position + new Vector3(2f, 0f, 2f), sound.Position + new Vector3(1f, 0f, 1f),
                2f, 0.01f, 1f, 1f, 1f, 0.5f, 1), 0.05f);
            QueueEcho(echo);
            // The play loop's own helpers, and the value-type lists whose Add is compiled per type: each
            // first one-off would otherwise compile them on the placement pass.
            _ = Speech.TryParseKey("speech:warm", out _);
            _ = AtOwnLevel(sound, _fullScaleDb);
            _ = _audio.Hearing.PlaceWorking(sound.LevelDb, sound.ExtentMetres, 0f);
            _ = InCabin(world, -1, sound.Position, out _, out _);
            _ = HearsTheGround(item, false);
            _ = Yaw(Quaternion.Identity);
            _ = _audio.IsPlaying(-1);
            _ = _audio.Holds(-1);
            new List<Pending>().Add(default);
            new List<Following>().Add(default);
            new List<HeardCopy>().Add(default);
        }
        finally { _warmDryRun = false; }
    }

    /// <summary>The sound through the diffuser, with room after it for the smear to ring out.</summary>
    internal static float[] Diffuse(float[] pcm, float scattering, int seed)
    {
        var d = new OpenFPS.Audio.Fmod.EchoDiffuser(scattering, seed, TransientSynth.SampleRate);
        int tail = (int)(0.004f * (1f + 24f * scattering) * TransientSynth.SampleRate);
        var y = new float[pcm.Length + tail];
        for (int i = 0; i < y.Length; i++) y[i] = d.Process(i < pcm.Length ? pcm[i] : 0f);
        return y;
    }

    /// <summary>Forgets everything queued, and thunder still rendering, and stops the voices it was
    /// following: for a map change, where the positions mean nothing any more.</summary>
    public void Clear()
    {
        // A followed voice left playing stays where it last was: thunder for tens of seconds, a line
        // finishing in the next map from wherever its speaker stood in the last.
        foreach (var f in _following) Voices.Stop(f.Emitter.EntityId);
        _pending.Clear(); _awaitingRender.Clear(); _following.Clear(); _copies.Clear(); _mapGeneration++;
    }

    /// <summary>Sounds still to play: queued, waiting for a render, or followed.</summary>
    internal int Outstanding => _pending.Count + _awaitingRender.Count + _following.Count;

    /// <summary>Voices following their bodies now (the lab, the tests): the ones each frame asks a path for,
    /// except your own, which are on you.</summary>
    internal int FollowingCount => _following.Count;

    /// <summary>Raised by each <see cref="Clear"/>.</summary>
    internal int MapGeneration => _mapGeneration;

    /// <summary>
    /// A sound's parameters are its id, so a corridor of identical doors is one buffer. Quantised: a
    /// thousandth of a decibel apart is not two sounds.
    /// </summary>
    private static string IdFor(TransientSound sound, int seed)
    {
        int hz = (int)MathF.Round(sound.Hz);
        int level = (int)MathF.Round(sound.LevelDb);
        int decay = (int)MathF.Round(sound.DecaySeconds * 100f);
        int noise = (int)MathF.Round(sound.Noisiness * 20f);
        // Four seeds: a handful of variations of each sound, not one per event. A recording, an N-wave
        // and a door model's key are their own identity.
        if (Speech.TryParseKey(sound.SynthKey, out _)) return $"synth:{sound.SynthKey}";
        if (BulletFlyby.TryParseCrack(sound.SynthKey, out _)) return $"synth:{sound.SynthKey}";
        if (IsDoorModelKey(sound.SynthKey))
            return $"synth:{sound.SynthKey}";
        // A strike's key carries its own variant, and so does a drop's.
        if (IsStrikeKey(sound.SynthKey)) return $"synth:{sound.SynthKey}";
        if (!string.IsNullOrEmpty(sound.SynthKey)) return $"synth:{sound.SynthKey}:{seed & 3}";
        return $"synth:{sound.Character}:{hz}:{level}:{decay}:{noise}:{seed & 3}";
    }
}
