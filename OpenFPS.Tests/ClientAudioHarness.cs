using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.Fmod;
using OpenFPS.Client.Core;
using OpenFPS.Client.Services;
using OpenFPS.Models;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Acoustics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;

namespace OpenFPS.Tests;

/// <summary>
/// A whole ClientAudioSystem with no sound card: the real facade, voice budget and acoustic worker over
/// a mixer that only records, a client world with cars in it, and a clock the test turns. Coordinates
/// are the engine's: x east, y up, z north.
/// </summary>
internal sealed class ClientAudioHarness
{
    public readonly RecordingMixer Mixer = new();
    public readonly AudioEngineFacade Facade;
    public readonly ClientWorldState World = new();
    public readonly LocalPlayerState Player = new();
    public readonly ClientAudioSystem Audio;

    /// <summary>The system's clock, seconds. Advanced one audio frame per <see cref="Tick()"/>.</summary>
    public double Now { get; private set; } = 1.0;

    private readonly bool _threaded;

    /// <param name="soundsPath">A sound bank to resolve recorded sounds from, such as footsteps. None by
    /// default: the synthesised voices need no files.</param>
    /// <param name="options">The world's options; none: the shipped world.</param>
    /// <param name="worldTimeAt">The world time (IWorldClock.WorldTime) at <see cref="Now"/> zero, for a test of
    /// what is timed on the world's clock (a shared program): the facade's clock is then this harness's, turned
    /// with it. None: the facade keeps a clock of its own and the calendar's world time.</param>
    /// <param name="threaded">Run the audio pass on the audio update thread, as the game does; each
    /// <see cref="Tick()"/> then waits for it.</param>
    public ClientAudioHarness(string? soundsPath = null, AudioWorldOptions? options = null, double? worldTimeAt = null,
                              bool threaded = false)
    {
        _threaded = threaded;
        World.Clear(new Vector3(4000, 400, 4000));
        Facade = new AudioEngineFacade(Mixer, worldTimeAt is { } at ? new TurnedClock(() => Now, at) : null, options: options);
        Facade.InitializeSteppedByHand(soundsPath);
        // The hand-rolled tracer, as on every runner without phonon, even in a run that has loaded Steam Audio
        // (the opt-in Steam Audio tests): what the harness's tests hold must not depend on the machine.
        Facade.Lab.WithoutSteamAudio = true;
        // One clock, as in the game: the world stamps positions on the clock the audio ages them on.
        World.Clock = Facade.Clock;
        World.Hearing = Facade.Hearing;
        var sounds = new SoundMappingService(Player);
        if (soundsPath != null) sounds.Initialize(soundsPath);
        // No door prewarm: with the render cache empty (TestConfigIsolation) every harness rendered the
        // whole city's doors and starved the tests' own threads.
        Audio = new ClientAudioSystem(Facade, sounds, Player, () => Now, prewarm: false, threaded: threaded);
        Mixer.KindOf = id => Audio.World.Voices.TryGet(id, out var e) ? e.Kind : null;
    }

    /// <summary>The world time now, s, on a harness made with a world time.</summary>
    public double WorldTime => Facade.Clock.WorldTime;

    /// <summary>The harness's clock, with the world time it was given.</summary>
    private sealed class TurnedClock(Func<double> now, double worldAt) : IAudioClock
    {
        public double Now => now();
        public double WorldTime => worldAt + now();
    }

    /// <summary>Stands the listener here, feet on the ground (the ear is EyeHeight above).</summary>
    public void StandAt(Vector3 feet) => Player.Position = feet;

    /// <summary>A car as the server puts one (VehicleSystem, CompositeService): an engine emitter on a
    /// moving entity, its position arriving as state.</summary>
    /// <param name="signals">Its horn and siren as the server sends them (EntityState.Signals): a driver's
    /// switches, or for a patrol car in traffic the siren the server's controller has it at.</param>
    public void AddCar(int id, string preset, Vector3 position, Vector3 velocity = default, byte signals = 0)
    {
        var profile = MachineRegistry.VehicleFor(preset);
        var def = new EntityDefinition
        {
            EntityId = id,
            Type = EntityType.NPC,
            Moves = true,
            Transform = new Transform { Position = position, Rotation = Quaternion.Identity },
        };
        def.SoundEmitter.IsSynth = true;
        def.SoundEmitter.SoundId = "engine:" + preset;
        def.SoundEmitter.Mode = PlaybackMode.LoopOne;
        def.SoundEmitter.Volume = 1f;
        def.SoundEmitter.Range = Facade.Hearing.AudibleRange(profile.SourceLevelDb);
        def.SoundEmitter.MinDistance = 3f;
        World.RegisterDefinition(def);
        World.SyncState(new[] { new EntityState
        {
            EntityId = id,
            Transform = QuantizedTransform.FromTransform(def.Transform),
            LinearVelocity = velocity,
            Signals = signals,
        } });
    }

    /// <summary>A trailer as the server puts one (VehicleSystem.Trailers): its own tyre-and-road voice on a moving entity.</summary>
    public void AddTrailer(int id, Vector3 position, Vector3 velocity = default, OpenFPS.Physics.WheelState[]? wheels = null,
                           string preset = "dry_van_48")
    {
        var profile = TrailerProfile.ByName(preset);
        var def = new EntityDefinition
        {
            EntityId = id,
            Type = EntityType.NPC,
            Moves = true,
            Transform = new Transform { Position = position, Rotation = Quaternion.Identity },
        };
        def.SoundEmitter.IsSynth = true;
        def.SoundEmitter.SoundId = "trailer:" + preset;
        def.SoundEmitter.Mode = PlaybackMode.LoopOne;
        def.SoundEmitter.Volume = 1f;
        def.SoundEmitter.Range = Facade.Hearing.AudibleRange(profile.SourceLevelDb);
        def.SoundEmitter.MinDistance = 3f;
        World.RegisterDefinition(def);
        World.SyncState(new[] { new EntityState
        {
            EntityId = id,
            Transform = QuantizedTransform.FromTransform(def.Transform),
            LinearVelocity = velocity,
            Wheels = wheels,
        } });
    }

    /// <summary>Moves a moving entity as the server's next state update would.</summary>
    public void MoveTo(int id, Vector3 position, Vector3 velocity, OpenFPS.Physics.WheelState[]? wheels = null)
        => World.SyncState(new[] { new EntityState
        {
            EntityId = id,
            Transform = QuantizedTransform.FromTransform(new Transform { Position = position, Rotation = Quaternion.Identity }),
            LinearVelocity = velocity,
            Wheels = wheels,
        } });

    /// <summary>A solid box that stays where it is: a wall, as a map's static definitions give one.</summary>
    public void AddWall(int id, Vector3 centre, Vector3 size, string material = "Brick")
    {
        var def = new EntityDefinition
        {
            EntityId = id,
            Type = EntityType.StaticObject,
            Transform = new Transform { Position = centre, Rotation = Quaternion.Identity, Scale = Vector3.One },
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = true },
            Material = new MaterialComponent { Material = material },
        };
        World.RegisterDefinition(def);
    }

    /// <summary>The server's word that this car sounded its horn.</summary>
    public void Honk(int carId, string horn = "electric:disc_pair", float seconds = 30f)
        => Audio.WorldAudio.HornReceived!(carId, horn, new[] { seconds });

    /// <summary>One audio frame: the update, then the facade's audio thread, pumped by hand.</summary>
    public void Tick() => Tick(World.GetSnapshot());

    /// <summary>One audio frame over a world the test built (the real city), not the harness's own.</summary>
    public void Tick(WorldSnapshot snapshot)
    {
        Now += 1.0 / ClientAudioSystem.UpdateHz;
        Audio.Update(snapshot);
        if (_threaded && !Audio.WaitAudioForTest())
            throw new TimeoutException("The audio update thread did not do the frame's pass.");
        // Twice: a submitted voice is queued as a direct play, which the next pump hands to the mixer.
        Facade.StepByHand();
        Facade.StepByHand();
        // A new voice waits for the worker's first answer (part 3a) and starts on the update after it. A test
        // ticking without real time would never see it; wait for the answer, so it is always the next update.
        if (Audio.World.PathsAwaitingAnswer > 0 && !Audio.World.WaitForWorkerAnswers())
            throw new TimeoutException("The acoustic worker did not answer a new voice's path in 2 s.");
        // Somebody else's step is traced off the placement thread and played on the update after its path
        // lands; here always the next, so a test hears every step one frame late, every run.
        Audio.World.WaitForStepPaths();
    }

    /// <summary>Lets time pass with no update in between — the engine hold, for instance.</summary>
    public void Wait(double seconds) => Now += seconds;

    public void Tick(int frames)
    {
        for (int i = 0; i < frames; i++) Tick();
    }

    /// <summary>Ticks until the condition holds, giving the acoustic worker thread a moment each frame.
    /// True if it held within the limit.</summary>
    public bool TickUntil(Func<bool> condition, int maxFrames = 600)
        => TickUntil(condition, maxFrames, TimeSpan.Zero);

    /// <summary>As <see cref="TickUntil(Func{bool}, int)"/>, but ticks past maxFrames until
    /// <paramref name="atLeast"/> of wall time has gone: a background worker (the rain survey) is far
    /// slower on a loaded two-core CI runner.</summary>
    public bool TickUntil(Func<bool> condition, int maxFrames, TimeSpan atLeast)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < maxFrames || clock.Elapsed < atLeast; i++)
        {
            Tick();
            if (condition()) return true;
            System.Threading.Thread.Sleep(2);
        }
        return false;
    }

    /// <summary>The id a voice plays under: <paramref name="kind"/> of <paramref name="owner"/>, the
    /// <paramref name="part"/>th, kept for it for the test (VoiceRegistry.Hold).</summary>
    public int Voice(VoiceKind kind, int owner, int part = 0) => Audio.World.Voices.Hold(kind, owner, part);
    /// <summary>The id a car's borrowed voice plays under.</summary>
    public int DistantVoice(int carId) => Voice(VoiceKind.Borrowed, carId);
    /// <summary>A patrol car in traffic on a call, as the server sends it: nobody's switch, the siren wailing.</summary>
    public static readonly byte OnACall = VehicleSignalBits.Encode(manual: false, horn: false, sirenOn: true, SirenMode.Wail);

    /// <summary>The id a car's horn plays under.</summary>
    public int HornVoice(int carId) => Voice(VoiceKind.Horn, carId);
}

/// <summary>A mixer that records everything asked of it, keyed by voice id, and plays nothing. Called
/// only from the thread that pumps the facade: here, the test's own.</summary>
internal sealed class RecordingMixer : IAudioProvider
{
    /// <summary>Every voice started, in order.</summary>
    public readonly List<SpatialEmitter> Started = new();
    /// <summary>What each voice in <see cref="Started"/> was the sound of as it started, by its entry.</summary>
    public readonly List<VoiceKind?> StartedKinds = new();
    /// <summary>A voice's kind by its id, now (the registry's entry); none, nothing recorded.</summary>
    public Func<int, VoiceKind?>? KindOf;
    /// <summary>The voices started as <paramref name="kind"/>, from the <paramref name="from"/>th start on.</summary>
    public IEnumerable<SpatialEmitter> StartedAs(VoiceKind kind, int from = 0)
        => Started.Select((e, i) => (e, i)).Where(x => x.i >= from && StartedKinds[x.i] == kind).Select(x => x.e);
    /// <summary>The last emitter each voice was started or re-placed with.</summary>
    public readonly Dictionary<int, SpatialEmitter> Latest = new();
    /// <summary>Every acoustic path handed to each voice, in order.</summary>
    public readonly Dictionary<int, List<AcousticPathData>> Paths = new();
    public readonly List<int> Stopped = new();
    public readonly HashSet<int> Live = new();

    /// <summary>What each of a train's voices was last told to carry, by "preset/train" and voice.</summary>
    public readonly Dictionary<(string Train, int Slot), TrainSlotPlan> Plans = new();
    public void PlanTrainSlot(string preset, string train, int slot, TrainSlotPlan plan) => Plans[(preset + "/" + train, slot)] = plan;
    /// <summary>The pieces each line of running water was last cut into, by its own voice's id.</summary>
    public readonly Dictionary<int, OpenFPS.Sound.Core.Nature.ExtendedSources.LineCut> Pieces = new();
    public void PlanPieces(int voiceId, OpenFPS.Sound.Core.Nature.ExtendedSources.LineCut cut) => Pieces[voiceId] = cut;

    /// <summary>Every path handed to each voice in its own emitter (SpatialEmitter.CarriesPath), in order:
    /// how the voices of moving things are given theirs (ClientAudioSystem.HandPath).</summary>
    public readonly Dictionary<int, List<AcousticPathData>> Carried = new();

    public bool HasPath(int id) => Paths.ContainsKey(id);
    public AcousticPathData LastPath(int id) => Paths[id][^1];
    public bool HasCarried(int id) => Carried.ContainsKey(id);
    public AcousticPathData LastCarried(int id) => Carried[id][^1];
    public bool WasStarted(int id) => Started.Exists(e => e.EntityId == id);

    public void PlaySpatialSound(SpatialEmitter e) { Started.Add(e); StartedKinds.Add(KindOf?.Invoke(e.EntityId)); Latest[e.EntityId] = e; Live.Add(e.EntityId); }
    public void UpdateSpatialAttributes(SpatialEmitter e)
    {
        Latest[e.EntityId] = e;
        if (!e.CarriesPath) return;
        if (!Carried.TryGetValue(e.EntityId, out var list)) Carried[e.EntityId] = list = new List<AcousticPathData>();
        list.Add(new AcousticPathData
        {
            Occlusion = e.Occlusion, ApparentPosition = e.ApparentPosition, EffectiveDistance = e.EffectiveDistance,
            ApertureFactor = e.ApertureFactor, TransmissionBleed = e.TransmissionBleed, RegionId = e.TargetRegionId,
            EqLow = e.EqLow, EqMid = e.EqMid, EqHigh = e.EqHigh,
            AirLowDb = e.AirLowDb, AirMidDb = e.AirMidDb, AirHighDb = e.AirHighDb, RoomGain = e.RoomGain,
        });
    }
    public void SetAcousticPath(int id, AcousticPathData p)
    {
        if (!Paths.TryGetValue(id, out var list)) Paths[id] = list = new List<AcousticPathData>();
        list.Add(p);
    }
    public void StopSound(int id) { Stopped.Add(id); Live.Remove(id); _fading.Remove(id); Waiting.Remove(id); }
    public bool IsPlaying(int id) => Live.Contains(id);
    /// <summary>Starts waiting on their recording's decode (FmodAudioProvider's deferred plays): held, not playing.</summary>
    public readonly HashSet<int> Waiting = new();
    public bool Holds(int id) => Live.Contains(id) || Waiting.Contains(id);
    public IEnumerable<int> GetActiveSpatialSoundIds() => new List<int>(Live);

    public bool Initialize() => true;
    public void Update() { }
    public void UpdateListener(Vector3 p, Quaternion r, Vector3 v, int region) { }
    public void UpdateShelter(float f) { }
    public void UpdateBoundaries(ReadOnlySpan<BoundaryProbe> probes) { }
    public void SetAcousticMap(AcousticMap map) { }
    public void SetSimulatedReverbDecay(float ms, float enclosure, float hf, float lf) { }
    public void SetAirTemperature(float c) { }
    /// <summary>The mixer's load as the budget reads it, 0..1. A test sets it to drive the control loop.</summary>
    public float Load;
    public float MixerLoad => Load;
    /// <summary>How many fade calls a voice takes to reach silence (0: at once), for a test of the fades.</summary>
    public int FadeCalls;
    private readonly Dictionary<int, int> _fading = new();
    /// <summary>Every voice brought back from a fade (ReviveEngine, CancelVoiceFade), in order.</summary>
    public readonly List<int> Revived = new();
    public void ReviveEngine(int id) { Revived.Add(id); _fading.Remove(id); }
    public bool FadeOutEngine(int id) => Faded(id);
    public int SpatialVoicesFree => 256;
    public bool FadeOutVoice(int id) => Faded(id);
    public void CancelVoiceFade(int id) { Revived.Add(id); _fading.Remove(id); }
    private bool Faded(int id)
    {
        if (!Live.Contains(id)) return true;
        int n = _fading.GetValueOrDefault(id) + 1;
        _fading[id] = n;
        return n > FadeCalls;
    }
    public Vector3 GetSoundPosition(int id) => Latest.TryGetValue(id, out var e) ? e.Position : Vector3.Zero;
    public void Preload(string id) { }
    /// <summary>Recordings to decode, by sound id (a loudspeaker's program); nothing else decodes.</summary>
    public readonly Dictionary<string, (float[] Pcm, int Rate)> Recordings = new(StringComparer.OrdinalIgnoreCase);
    public bool TryDecode(string soundId, out float[] pcm, out int channels, out int sampleRate)
    {
        (pcm, channels, sampleRate) = Recordings.TryGetValue(soundId, out var r) ? (r.Pcm, 1, r.Rate) : (Array.Empty<float>(), 0, 0);
        return channels > 0;
    }
    /// <summary>Every synthesised sound registered, its length in seconds.</summary>
    public readonly Dictionary<string, double> Registered = new(StringComparer.OrdinalIgnoreCase);
    public bool RegisterSynthesisedSound(string soundId, byte[] pcm16Mono, int sampleRate)
    {
        Registered[soundId] = pcm16Mono.Length / 2 / (double)sampleRate;
        return true;
    }
    public void PlayUiSound(string id, Func<float[]> render, int sampleRate, float volume) { }
    public IReadOnlyList<VoiceLevel> LoudestVoices(int count) => Array.Empty<VoiceLevel>();
    public IReadOnlyList<string> OutputDevices() => new[] { "Test output" };
    public IReadOnlyList<string> InputDevices() => new[] { "Test input" };
    public bool SetOutputDevice(string name) => true;
    public void StartDiagnosticSound() { }
    public void SetDiagnosticPosition(Vector3 p) { }
    public void StopDiagnosticSound() { }
    public void Dispose() { }
}
