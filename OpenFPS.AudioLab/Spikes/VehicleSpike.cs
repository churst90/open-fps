using System.Numerics;
using Thread = System.Threading.Thread;
using OpenFPS.Materials;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.Fmod;
using OpenFPS.Acoustics;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --vehicle and friends: a car synthesised from its mechanism, started, driven past, brought back hard,
/// parked and switched off, as three emitters where the sources are (exhaust at the back, intake and bay
/// at the front 3.5 m away, tyres at the axles), so direction, the front passing first and each end's
/// own Doppler fall out of placement.
/// </summary>
public static class VehicleSpike
{
    /// <summary>This instrument's hearing, from the environment as the game's mixer starts with, shared with
    /// the mixers it makes.</summary>
    private static readonly OpenFPS.Sound.Hearing.HearingSettings LabHearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();

    /// <summary>The listener stands on the pavement, a few metres off the centre line.</summary>
    private static readonly Vector3 Ear = new(4.5f, 1.7f, 0f);

    /// <summary>
    /// The game's path: the engine live in an FMOD DSP following a road speed, as a vehicle entity does.
    /// It idles up the road, then passes three times at three speeds, turning out of earshot.
    /// </summary>
    public static int RunLive(string preset, float[]? speedsKmh)
    {
        AcousticRegistry.Initialize();
        var v = VehicleProfile.ByName(preset);
        var speeds = speedsKmh is { Length: > 0 } ? speedsKmh : new[] { 30f, 60f, 90f };
        var provider = new FmodAudioProvider { Hearing = LabHearing };
        if (!provider.Initialize()) { Console.WriteLine("  (live playback unavailable)"); return 1; }
        try
        {
            provider.UpdateListener(Ear, Quaternion.Identity, Vector3.Zero, AcousticConstants.GlobalRegionId);
            for (int i = 0; i < 25; i++) { provider.Update(); Thread.Sleep(8); }

            Console.WriteLine($"\n  LIVE. {v.Name} — engine synthesized in the mixer, following the road speed.");
            Console.WriteLine($"  You are on the pavement, {Ear.X:F1} m off the lane. Passes at {string.Join("/", speeds)} km/h.\n");

            const int Id = -91000;
            float roadHalf = 48f;
            var pos = new Vector3(-roadHalf, 0.6f, 0f);
            float heading = MathF.PI / 2f;                   // driving +x
            var (gain, reference) = LabHearing.Place(116f);
            SpatialEmitter Make(Vector3 p, Vector3 vel, float speed) => new()
            {
                EntityId = Id, Seed = Id,
                SoundId = "engine:" + preset,
                IsSynth = true,
                EngineKey = preset,
                EngineSpeed = speed,
                EngineRunning = true,
                Type = EmitterType.WorldLocked,
                Mode = PlaybackMode.LoopOne,
                Position = p + Vector3.Transform(new Vector3(0f, 0.3f, v.ExhaustOffsetZ * 0.6f), Quaternion.CreateFromYawPitchRoll(heading, 0f, 0f)),
                Velocity = vel,
                Volume = gain,
                Range = LabHearing.AudibleRange(116f),
                MinDistance = MathF.Max(reference, 3f),
                Pitch = 1f,
                TargetRegionId = AcousticConstants.GlobalRegionId,
            };
            provider.PlaySpatialSound(Make(pos, Vector3.Zero, 0f));

            // The same little state machine the server runs.
            int pass = 0; float speed = 0f; float progress = 0f; string state = "wait"; float phase = 0f;
            float from = -roadHalf, to = roadHalf;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double last = 0; float lastReport = -10f;
            while (pass < speeds.Length)
            {
                double now = clock.Elapsed.TotalSeconds;
                float dt = (float)(now - last); last = now;
                phase += dt;
                float target = speeds[pass] / 3.6f;
                float dir = MathF.Sign(to - from);
                if (state == "wait")
                {
                    if (phase > 4f) { state = "drive"; phase = 0f; progress = 0f; }
                }
                else if (state == "drive")
                {
                    float total = MathF.Abs(to - from);
                    float remaining = MathF.Max(0f, total - progress);
                    float allowed = MathF.Sqrt(MathF.Max(0f, 2f * 5.5f * remaining));
                    float want = MathF.Min(target, allowed);
                    speed = want > speed ? MathF.Min(want, speed + 3.2f * dt) : MathF.Max(want, speed - 5.5f * dt);
                    progress += speed * dt;
                    if (progress >= total - 0.05f && speed < 0.3f)
                    {
                        speed = 0f; state = "turn"; phase = 0f; (from, to) = (to, from); pass++;
                    }
                }
                else if (state == "turn")
                {
                    heading += MathF.PI * dt / 2.5f;
                    if (phase > 2.5f) { state = "wait"; phase = 0f; }
                }
                pos = new Vector3(from + dir * MathF.Min(progress, MathF.Abs(to - from)), 0.6f, 0f);
                if (state != "drive") pos = new Vector3(from, 0.6f, 0f);
                var vel = state == "drive" ? new Vector3(dir * speed, 0f, 0f) : Vector3.Zero;
                provider.UpdateSpatialAttributes(Make(pos, vel, speed));
                if (now - lastReport >= 2.0)
                {
                    lastReport = (float)now;
                    Console.WriteLine($"    {now,5:F1}s  {state,-5}  {Vector3.Distance(pos, Ear),5:F0} m away  {speed * 3.6f,5:F0} km/h");
                }
                provider.UpdateListener(Ear, Quaternion.Identity, Vector3.Zero, AcousticConstants.GlobalRegionId);
                provider.Update();
                Thread.Sleep(6);
            }
            provider.StopSound(Id);
            return 0;
        }
        finally { provider.Dispose(); }
    }

    /// <summary>
    /// --engine-launch [preset ...] [side=7.5] [kmh=100]: the game's engine voice, placed as AudioWorld places a car
    /// (declared level, working distance, the level law live), idling with its middle beside you and then pulling
    /// away at full throttle along the kerb. The speed is the preset's own launch (Driver and Driveline, the
    /// Accelerating order), fed to the voice as the server's velocity is, so its follower floors the pedal as it does
    /// for a hard launch in the game. LAB_PACKED, LAB_BAY and LAB_ENDST reach the voice. Capture with
    /// OPENFPS_AUDIO_CAPTURE for the binaural master.
    /// </summary>
    public static int RunLaunch(string[] args)
    {
        AcousticRegistry.Initialize();
        var presets = args.Where(a => VehicleProfile.Presets.ContainsKey(a)).ToArray();
        if (presets.Length == 0) presets = new[] { "v10" };
        float side = args.FirstOrDefault(a => a.StartsWith("side=")) is { } sa ? float.Parse(sa[5..]) : 7.5f;
        float topKmh = args.FirstOrDefault(a => a.StartsWith("kmh=")) is { } ka ? float.Parse(ka[4..]) : 100f;
        var lab = new LabLevers
        {
            PackedCoreLaw = CarFrontSpike.LabOn("LAB_PACKED", byDefault: true),
            BayCompartmentLaw = CarFrontSpike.LabOn("LAB_BAY", byDefault: true),
            EndStrouhalLaw = CarFrontSpike.LabOn("LAB_ENDST", byDefault: true),
        };
        var provider = new FmodAudioProvider { Hearing = LabHearing, Lab = lab };
        if (!provider.Initialize()) { Console.WriteLine("  (live playback unavailable)"); return 1; }
        try
        {
            // On the pavement facing the road (-z), the car's middle straight ahead.
            var ear = new Vector3(0f, 1.7f, side);
            var facing = Quaternion.CreateFromYawPitchRoll(MathF.PI, 0f, 0f);
            provider.UpdateListener(ear, facing, Vector3.Zero, AcousticConstants.GlobalRegionId);
            for (int i = 0; i < 25; i++) { provider.Update(); Thread.Sleep(8); }
            int id = -92000;
            foreach (string preset in presets)
            {
                var v = VehicleProfile.ByName(preset);
                var trace = LaunchTrace(v, topKmh / 3.6f, out float reach);
                Console.WriteLine($"\n  {preset}: {v.Name}. Beside you at {side:F1} m, idle 4 s, then 0-{topKmh:F0} km/h in {reach:F1} s.");
                string soundId = OpenFPS.Models.ModelKindTable.IdOf(OpenFPS.Models.ModelSynth.Engine, "");
                float working = OpenFPS.Models.ModelKindTable.WorkingDistanceOf(soundId);
                var heading = Quaternion.CreateFromYawPitchRoll(MathF.PI / 2f, 0f, 0f);     // driving +x
                // Two voices as AudioWorld places them: close enough to tell the ends apart, the main voice moves to the
                // tailpipe and the bay gets its own at the front (FrontVoice), equal power over the share.
                var frontSlot = new Vector3(0f, v.FrontTapHeight, v.FrontTapZ);
                float separation = Vector3.Distance(v.ExhaustSlot, frontSlot);
                var (pointGain, pointReference) = LabHearing.PlaceWorking(v.SourceLevelDb, working);
                int frontId = id - 1_000_000;
                float Share(float x) => OpenFPS.Sound.Core.Merging.Share(separation, Vector3.Distance(ear, new Vector3(x, 0f, 0f)));
                SpatialEmitter Make(float x, float speed)
                {
                    float share = Share(x);
                    var (gain, reference) = LabHearing.PlaceWorking(v.SourceLevelDb, separation, working);
                    float one = gain * reference;
                    reference += (pointReference - reference) * share;
                    gain = (one + (pointGain * pointReference - one) * share) / MathF.Max(1e-6f, reference);
                    var middle = new Vector3(x, 0f, 0f);
                    var at = Vector3.Lerp(middle + Vector3.Transform(v.ExhaustOffset, heading), middle + Vector3.Transform(v.ExhaustSlot, heading), share);
                    return new()
                {
                    EntityId = id, Seed = id,
                    SoundId = "engine:" + preset,
                    IsSynth = true,
                    EngineKey = preset,
                    EngineSpeed = speed,
                    EngineRunning = true,
                    Type = EmitterType.WorldLocked,
                    Mode = PlaybackMode.LoopOne,
                    Position = at,
                    ApparentPosition = at,
                    Spread = share,
                    ExtentMetres = separation * (1f - share),
                    // An open path, as AudioWorld's acoustic path gives one in the clear: zero here is a closed aperture.
                    ApertureFactor = 1f, EqLow = 1f, EqMid = 1f, EqHigh = 1f,
                    Direction = Vector3.Transform(Vector3.UnitZ, heading),
                    Velocity = new Vector3(speed, 0f, 0f),
                    Volume = gain,
                    EarLevelDb = v.SourceLevelDb,
                    WorkingDistance = LabHearing.InForce(working),
                    Range = LabHearing.AudibleRange(v.SourceLevelDb, working),
                    MinDistance = reference,
                    Pitch = 1f,
                    TargetRegionId = AcousticConstants.GlobalRegionId,
                };
                }
                // The front outlet: a tap on the engine's front ring, placed at the bay.
                SpatialEmitter Front(float x, float speed)
                {
                    var at = new Vector3(x, 0f, 0f) + Vector3.Transform(frontSlot, heading);
                    return new()
                    {
                        EntityId = frontId, Seed = frontId,
                        SoundId = "engine-intake",
                        IsSynth = true,
                        IntakeOfEntity = id,
                        EngineKey = "",
                        Type = EmitterType.WorldLocked,
                        Mode = PlaybackMode.LoopOne,
                        Position = at, ApparentPosition = at,
                        ApertureFactor = 1f, EqLow = 1f, EqMid = 1f, EqHigh = 1f,
                        Velocity = new Vector3(speed, 0f, 0f),
                        Volume = pointGain * MathF.Sqrt(Share(x)),
                        EarLevelDb = v.SourceLevelDb,
                        WorkingDistance = LabHearing.InForce(working),
                        Range = LabHearing.AudibleRange(v.SourceLevelDb, working),
                        MinDistance = pointReference,
                        ExtentMetres = pointReference,
                        Pitch = 1f,
                        TargetRegionId = AcousticConstants.GlobalRegionId,
                    };
                }
                // The voice is made off the mixer's thread (VoiceBuilds) and starts when asked for again once it is.
                for (int i = 0; i < 500 && !provider.IsPlaying(id); i++)
                {
                    provider.PlaySpatialSound(Make(0f, 0f));
                    provider.Update();
                    Thread.Sleep(10);
                }
                if (!provider.IsPlaying(id)) { Console.WriteLine("  (the voice did not start)"); return 1; }
                bool fronted = Share(0f) > 0f;
                for (int i = 0; fronted && i < 200 && !provider.IsPlaying(frontId); i++)
                {
                    provider.PlaySpatialSound(Front(0f, 0f));
                    provider.Update();
                    Thread.Sleep(10);
                }
                Console.WriteLine($"  The two ends {separation:F1} m apart; at {side:F1} m the front voice has {Share(0f):P0} of the bay"
                                + (fronted && !provider.IsPlaying(frontId) ? " (it did not start)" : "."));
                var clock = System.Diagnostics.Stopwatch.StartNew();
                const float idle = 4f;
                float after = reach + 4f, lastReport = -10f;
                while (true)
                {
                    float now = (float)clock.Elapsed.TotalSeconds;
                    if (now > idle + after) break;
                    float t = MathF.Max(0f, now - idle);
                    int k = Math.Min(trace.Count - 1, (int)(t / TraceStep));
                    var (x, speed) = now < idle ? (0f, 0f) : trace[k];
                    if (t > reach) { var end = trace[^1]; x = end.X + end.Speed * (t - reach); speed = end.Speed; }
                    provider.UpdateSpatialAttributes(Make(x, speed));
                    if (fronted) provider.UpdateSpatialAttributes(Front(x, speed));
                    if (now - lastReport >= 1f)
                    {
                        lastReport = now;
                        var st = provider.EngineStateForLab(id);
                        Console.WriteLine($"    {now,5:F1}s  {x,6:F1} m along  {speed * 3.6f,5:F0} km/h"
                                        + (st == null ? "  (no voice)" : $"  {st.Engine.Rpm,5:F0} rpm  throttle {st.Engine.Throttle:F2}  running {st.Engine.Running}  lift {20f * MathF.Log10(MathF.Max(1e-9f, st.LiftNow)):F1} dB  envelope {st.EnvelopeNow:F2}  played {st.Played}  lead {st.Lead}  starves {st.Starves}  primed {st.Primed}"));
                    }
                    provider.UpdateListener(ear, facing, Vector3.Zero, AcousticConstants.GlobalRegionId);
                    provider.Update();
                    Thread.Sleep(6);
                }
                provider.StopSound(id);
                if (fronted) provider.StopSound(frontId);
                for (int i = 0; i < 150; i++) { provider.Update(); Thread.Sleep(10); }
                id--;
            }
            return 0;
        }
        finally { provider.Dispose(); }
    }

    private const float TraceStep = 0.01f;

    /// <summary>The preset's own full-throttle launch from rest, every 10 ms: distance and speed.</summary>
    private static List<(float X, float Speed)> LaunchTrace(VehicleProfile v, float top, out float reach)
    {
        const int sr = 22050;
        const float dt = 1f / sr;
        var dl = new Driveline(v);
        var engine = new EngineSynth(v.Engine, sr, 11);
        var driver = new Driver(dl, engine);
        foreach (var o in new[] { new DriveOrder(DriverAction.Cranking, 0.6f), new DriveOrder(DriverAction.Idling, 1.5f) })
            for (int i = 0, n = (int)(o.Seconds * sr); i < n; i++) { driver.Apply(o, i * dt, dt); dl.Step(engine, dt); }
        var accel = new DriveOrder(DriverAction.Accelerating, 40f, top);
        var trace = new List<(float, float)>();
        float x0 = dl.Distance;
        reach = 40f;
        int every = (int)(TraceStep * sr);
        for (int i = 0, n = (int)(accel.Seconds * sr); i < n; i++)
        {
            if (i % every == 0) trace.Add((dl.Distance - x0, dl.Speed));
            driver.Apply(accel, i * dt, dt);
            dl.Step(engine, dt);
            if (dl.Speed >= top) { reach = (i + 1) * dt; break; }
        }
        return trace;
    }

    /// <summary>
    /// --engine-street: live cars down Concrete Row (six-storey blocks both sides) heard from its pavement.
    /// The buildings answer with first- and second-order image-source echoes tracked facade by facade, so
    /// they slide and Doppler with the car; the street's reverb and the boundary probes on top.
    /// </summary>
    public static int RunStreet(string[] presets, float[]? speedsKmh)
    {
        AcousticRegistry.Initialize();
        var boxes = ConcreteRow.Boxes();
        var surfaces = ConcreteRow.Surfaces(boxes);
        var speeds = speedsKmh is { Length: > 0 } ? speedsKmh : new[] { 50f, 100f };
        const float C = 340f;
        var ear = new Vector3(-9f, 1.7f, 0f);                // the pavement, west side, near the wall

        var provider = new FmodAudioProvider { Hearing = LabHearing };
        if (!provider.Initialize()) { Console.WriteLine("  (live playback unavailable)"); return 1; }
        try
        {
            provider.SetAcousticMap(ConcreteRow.Map());
            provider.SetSimulatedReverbDecay(1400f, 0.62f, 0.9f, 1.1f);          // a road between buildings
            provider.UpdateListener(ear, Quaternion.Identity, Vector3.Zero, AcousticConstants.GlobalRegionId);
            var probes = new BoundaryProbe[8];
            for (int i = 0; i < 30; i++) { provider.Update(); Thread.Sleep(8); }

            Console.WriteLine("\n  LIVE. Concrete Row: 24 m street, six-storey blocks both sides, side streets through.");
            Console.WriteLine($"  You stand on the west pavement, 3 m from the wall. Passes at {string.Join("/", speeds)} km/h.\n");

            int nextEcho = -92000;
            // One pair of buffers for every car, cleared as a fresh stackalloc would be.
            Span<Reflection> first = stackalloc Reflection[8];
            Span<Reflection> second = stackalloc Reflection[8];
            foreach (var presetKey in presets)
            {
                var v = VehicleProfile.ByName(presetKey);
                Console.WriteLine($"  ── {v.Name}");
                const int Id = -91000;
                const float laneX = 3f;                       // the near lane, driving north (+z)
                float roadStart = -110f, roadEnd = 130f;
                var (gain, reference) = LabHearing.Place(116f);
                float heading = 0f;

                SpatialEmitter Engine(Vector3 p, Vector3 vel, float speed) => new()
                {
                    EntityId = Id, Seed = Id, SoundId = "engine:" + presetKey, IsSynth = true, EngineKey = presetKey,
                    EngineSpeed = speed, EngineRunning = true,
                    Type = EmitterType.WorldLocked, Mode = PlaybackMode.LoopOne,
                    Position = p + Vector3.Transform(new Vector3(0f, 0.3f, v.ExhaustOffsetZ * 0.6f), Quaternion.CreateFromYawPitchRoll(heading, 0f, 0f)),
                    Velocity = vel, Volume = gain, Range = LabHearing.AudibleRange(116f),
                    MinDistance = MathF.Max(reference, 3f), Pitch = 1f,
                    TargetRegionId = AcousticConstants.GlobalRegionId,
                };
                SpatialEmitter Echo(int id, Reflection r, float g) => new()
                {
                    EntityId = id, Seed = id, SoundId = "echo", IsSynth = true, EchoOfEntity = Id,
                    EchoDelaySeconds = r.DelaySeconds, EchoGain = g,
                    Type = EmitterType.WorldLocked, Mode = PlaybackMode.LoopOne,
                    Position = r.ApparentPosition, Velocity = Vector3.Zero,
                    Volume = gain, Range = LabHearing.AudibleRange(116f),
                    MinDistance = MathF.Max(reference, 3f), Pitch = 1f,
                    TargetRegionId = AcousticConstants.GlobalRegionId,
                };

                var pos = new Vector3(laneX, 0.6f, roadStart);
                provider.PlaySpatialSound(Engine(pos, Vector3.Zero, 0f));
                // Echo voices, keyed by the facade they answer for.
                var voices = new Dictionary<int, (int VoiceId, float Silent)>();
                first.Clear();
                second.Clear();

                int pass = 0; float speed = 0f, progress = 0f, phase = 0f; string state = "wait";
                float from = roadStart, to = roadEnd;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double last = 0; float lastReport = -10f;
                while (pass < speeds.Length)
                {
                    double now = clock.Elapsed.TotalSeconds;
                    float dt = (float)(now - last); last = now;
                    phase += dt;
                    float target = speeds[pass] / 3.6f;
                    float dir = MathF.Sign(to - from);
                    if (state == "wait") { if (phase > 3f) { state = "drive"; phase = 0f; progress = 0f; } }
                    else if (state == "drive")
                    {
                        float total = MathF.Abs(to - from);
                        float remaining = MathF.Max(0f, total - progress);
                        float allowed = MathF.Sqrt(MathF.Max(0f, 2f * 5.5f * remaining));
                        float want = MathF.Min(target, allowed);
                        speed = want > speed ? MathF.Min(want, speed + 3.5f * dt) : MathF.Max(want, speed - 5.5f * dt);
                        progress += speed * dt;
                        if (progress >= total - 0.05f && speed < 0.3f)
                        { speed = 0f; state = "turn"; phase = 0f; (from, to) = (to, from); pass++; }
                    }
                    else if (state == "turn") { heading += MathF.PI * dt / 2.5f; if (phase > 2.5f) { state = "wait"; phase = 0f; } }
                    if (state == "drive") { pos = new Vector3(laneX, 0.6f, from + dir * MathF.Min(progress, MathF.Abs(to - from))); }
                    else pos = new Vector3(laneX, 0.6f, from);
                    var vel = state == "drive" ? new Vector3(0f, 0f, dir * speed) : Vector3.Zero;
                    var engineEmitter = Engine(pos, vel, speed);
                    provider.UpdateSpatialAttributes(engineEmitter);

                    // FMOD attenuates the mirrored position itself, so Gain carries only the surface's share.
                    float direct = MathF.Max(1f, Vector3.Distance(engineEmitter.Position, ear));
                    int nf = ImageSource.FirstOrder(surfaces, engineEmitter.Position, ear, C, first);
                    int ns = ImageSource.SecondOrder(surfaces, engineEmitter.Position, ear, C, second);
                    var seen = new HashSet<int>();
                    void Track(Reflection r, float level)
                    {
                        float g = Math.Clamp(r.Gain * r.PathLength / direct * level, 0f, 1f);
                        if (g < 0.03f) return;
                        int key = r.SurfaceId;
                        if (!seen.Add(key)) return;
                        if (!voices.TryGetValue(key, out var vc))
                        {
                            if (voices.Count >= 6) return;
                            vc = (nextEcho--, 0f);
                            voices[key] = vc;
                            provider.PlaySpatialSound(Echo(vc.VoiceId, r, 0f));
                        }
                        provider.UpdateSpatialAttributes(Echo(vc.VoiceId, r, g));
                        voices[key] = (vc.VoiceId, 0f);
                    }
                    for (int i = 0; i < nf; i++) Track(first[i], 0.7f);
                    for (int i = 0; i < ns; i++) Track(second[i], 0.5f);
                    // Facades that no longer answer fade out and are let go.
                    foreach (var key in new List<int>(voices.Keys))
                    {
                        if (seen.Contains(key)) continue;
                        var vc = voices[key];
                        vc.Silent += dt;
                        if (vc.Silent > 0.4f) { provider.StopSound(vc.VoiceId); voices.Remove(key); continue; }
                        provider.UpdateSpatialAttributes(new SpatialEmitter { EntityId = vc.VoiceId, IsSynth = true, EchoOfEntity = Id, EchoDelaySeconds = 0.05f, EchoGain = 0f, Position = ear + new Vector3(0, 0, 30f), Volume = gain, Range = 300f, MinDistance = 3f, Pitch = 1f, TargetRegionId = AcousticConstants.GlobalRegionId });
                        voices[key] = vc;
                    }

                    if (now - lastReport >= 2.0)
                    {
                        lastReport = (float)now;
                        Console.WriteLine($"    {now,5:F1}s  {state,-5}  {Vector3.Distance(pos, ear),5:F0} m away  {speed * 3.6f,5:F0} km/h   {voices.Count} facades answering");
                    }
                    int np = ConcreteRow.Probes(ear, boxes, probes);
                    provider.UpdateBoundaries(probes.AsSpan(0, np));
                    provider.UpdateListener(ear, Quaternion.Identity, Vector3.Zero, AcousticConstants.GlobalRegionId);
                    provider.Update();
                    Thread.Sleep(6);
                }
                foreach (var vc in voices.Values) provider.StopSound(vc.VoiceId);
                provider.StopSound(Id);
                for (int i = 0; i < 60; i++) { provider.Update(); Thread.Sleep(8); }
            }
            return 0;
        }
        finally { provider.Dispose(); }
    }

    /// <summary>
    /// --hard-stop [preset] [label=old|new] [out=DIR]: a 100 km/h approach and then the pedal to the tyres'
    /// limit, to a stop (16.8 change A). The motion trace and the render are the same driver, so the stop
    /// time, distance and rpm/gear trace describe the sound in the WAV. Writes the exhaust, intake and
    /// tyres at the bench's own levels.
    /// </summary>
    public static int RunHardStop(string[] args)
    {
        string preset = args.FirstOrDefault(a => !a.StartsWith("--") && VehicleProfile.Presets.ContainsKey(a)) ?? "i4_midsize";
        string label = args.FirstOrDefault(a => a.StartsWith("label="))?[6..] ?? "now";
        string dir = args.FirstOrDefault(a => a.StartsWith("out="))?[4..] ?? OpenFPS.AudioLab.LabPaths.Output("VEHICLES");
        Directory.CreateDirectory(dir);

        var v = VehicleProfile.ByName(preset);
        const float from = 100f / 3.6f;
        const int sr = VehicleSynth.SampleRate;
        const float dt = 1f / sr;
        // How long this preset takes to reach 100 km/h from rest, so the brake order starts there, not
        // wherever a fixed approach happens to leave it.
        float approach;
        {
            var cal = new Driveline(v);
            var calEngine = new EngineSynth(v.Engine, sr, 11);
            var calDriver = new Driver(cal, calEngine);
            float tc = 0f;
            foreach (var o in new[] { new DriveOrder(DriverAction.Cranking, 0.6f), new DriveOrder(DriverAction.Idling, 1.5f) })
                for (int i = 0, n = (int)(o.Seconds * sr); i < n; i++, tc += dt)
                { calDriver.Apply(o, i * dt, dt); cal.Step(calEngine, dt); }
            var accel = new DriveOrder(DriverAction.Accelerating, 60f, from);
            approach = 60f;
            tc = 0f;
            for (int i = 0, n = (int)(accel.Seconds * sr); i < n; i++, tc += dt)
            {
                calDriver.Apply(accel, i * dt, dt);
                cal.Step(calEngine, dt);
                if (cal.Speed >= from) { approach = tc + dt; break; }
            }
        }
        var orders = new List<DriveOrder>
        {
            new(DriverAction.Cranking, 0.6f),
            new(DriverAction.Idling, 1.5f),
            new(DriverAction.Accelerating, approach, from),
            new(DriverAction.Braking, 8f),
            new(DriverAction.Idling, 1.5f),
        };
        var lab = new OpenFPS.Sound.Core.LabLevers { FullBrake = true };

        // The motion, as the render's own Driver and Driveline make it (the body and the audio do not
        // touch the speed), so the trace below is what the WAV hears.
        const int brakeOrder = 3;
        var engine = new EngineSynth(v.Engine, sr, 11) { Lab = lab };
        var dl = new Driveline(v);
        var driver = new Driver(dl, engine);
        Console.WriteLine($"\n  HARD STOP {v.Name} ({preset}), from 100 km/h, brake to the tyres' limit ({dl.MaxBrake:F2} m/s²).\n");
        float t = 0f, startT = 0f, startD = 0f, startSpeed = 0f, stopT = -1f, stopD = 0f, nextTrace = 0f;
        Console.WriteLine("    t(s)   km/h   gear   rpm  brake");
        for (int oi = 0; oi < orders.Count; oi++)
        {
            var order = orders[oi];
            int len = (int)(order.Seconds * sr);
            float phase = 0f;
            for (int i = 0; i < len; i++, phase += dt, t += dt)
            {
                if (oi == brakeOrder && i == 0) { startT = t; startD = dl.Distance; startSpeed = dl.Speed; nextTrace = 0f; }
                driver.Apply(order, phase, dt);
                dl.Step(engine, dt);
                if (oi != brakeOrder) continue;
                float elapsed = t + dt - startT;
                if (elapsed >= nextTrace)
                {
                    Console.WriteLine($"  {elapsed,6:F2} {dl.Speed * 3.6f,6:F0}   {(dl.Gear == 0 ? "N" : dl.Gear.ToString()),4} {engine.Rpm,6:F0}  {dl.Brake,4:F2}");
                    nextTrace += 0.25f;
                }
                if (stopT < 0f && dl.Speed <= 0f) { stopT = elapsed; stopD = dl.Distance - startD; }
            }
        }
        Console.WriteLine($"  brake from {startSpeed * 3.6f:F1} km/h: stop in {stopT:F3} s over {stopD:F2} m\n");

        Console.WriteLine("  Rendering...");
        var r = VehicleSynth.Render(v, orders, seed: 11, lab: lab);
        foreach (var line in r.Log) Console.WriteLine($"    {line}");

        int fromSample = r.OrderStart[brakeOrder];
        int stopSample = Math.Min(r.Distance.Length, fromSample + (int)MathF.Round(stopT * sr));
        static (float Peak, float Rms) Level(float[] x, int from, int to)
        {
            double sum = 0; float peak = 0f;
            for (int i = from; i < to; i++) { float a = MathF.Abs(x[i]); if (a > peak) peak = a; sum += (double)x[i] * x[i]; }
            return (peak, MathF.Sqrt((float)(sum / Math.Max(1, to - from))));
        }
        static float Db(float x) => 20f * MathF.Log10(MathF.Max(1e-9f, x));
        float largest = 0f;
        foreach (var x in r.Exhaust) largest = MathF.Max(largest, MathF.Abs(x));
        foreach (var x in r.Intake) largest = MathF.Max(largest, MathF.Abs(x));
        foreach (var x in r.Tyres) largest = MathF.Max(largest, MathF.Abs(x));
        var ex = Level(r.Exhaust, fromSample, stopSample);
        var inn = Level(r.Intake, fromSample, stopSample);
        var ty = Level(r.Tyres, fromSample, stopSample);
        Console.WriteLine($"  stop segment {stopSample - fromSample} samples ({stopT:F3} s):");
        Console.WriteLine($"    exhaust  peak {Db(ex.Peak),6:F1} dBFS  rms {Db(ex.Rms),6:F1} dBFS");
        Console.WriteLine($"    intake   peak {Db(inn.Peak),6:F1} dBFS  rms {Db(inn.Rms),6:F1} dBFS");
        Console.WriteLine($"    tyres    peak {Db(ty.Peak),6:F1} dBFS  rms {Db(ty.Rms),6:F1} dBFS");
        Console.WriteLine($"    largest sample in the whole render {largest:F4} ({(largest < 1f ? "no clipping" : "CLIPS")})");

        // The listen: a second of the approach, the stop, and a second of rest, so the file is the stop
        // and not the twenty seconds of driving to it.
        int listenFrom = Math.Max(0, fromSample - sr);
        int listenTo = Math.Min(r.Exhaust.Length, stopSample + sr);
        static float[] Slice(float[] x, int from, int to)
        {
            var y = new float[Math.Max(0, to - from)];
            if (y.Length > 0) Array.Copy(x, from, y, 0, y.Length);
            return y;
        }
        string stem = Path.Combine(dir, $"hard-stop-{preset}-{label}");
        File.WriteAllBytes(stem + "-exhaust.wav", VehicleSynth.ToWav16(Slice(r.Exhaust, listenFrom, listenTo)));
        File.WriteAllBytes(stem + "-intake.wav", VehicleSynth.ToWav16(Slice(r.Intake, listenFrom, listenTo)));
        File.WriteAllBytes(stem + "-tyres.wav", VehicleSynth.ToWav16(Slice(r.Tyres, listenFrom, listenTo)));
        Console.WriteLine($"\n  stop file {(listenTo - listenFrom) / (float)sr:F1} s (1 s approach, the stop, 1 s rest) -> {stem}-exhaust.wav, -intake.wav, -tyres.wav");
        return 0;
    }

    public static int Run(bool live, bool stationary = false, bool muscle = false, string? preset = null,
                          bool withBody = true, float? coupling = null, bool withShell = true,
                          float? shellLevel = null, string? shellCase = null, float? shellLoss = null,
                          float? shellWiden = null, string[]? knobs = null)
    {
        AcousticRegistry.Initialize();
        var v = preset != null ? VehicleProfile.ByName(preset) : muscle ? VehicleProfile.V8Muscle : VehicleProfile.V8Sports;
        // The key=value sweep every engine tool takes, so a layer can be bracketed without a rebuild.
        if (knobs != null) v = EngineOrderSpike.Override(v, knobs);
        var lab = new OpenFPS.Sound.Core.LabLevers { LegacyDiesel = knobs != null && Array.IndexOf(knobs, "legacydiesel") >= 0 };
        // body=off: the same car without its shell, to play against the other.
        if (!withBody) v = v with { Body = VehicleBody.None };
        // coupling=X: how much of the engine gets into the structure, the body model's one number set by
        // judgement rather than measured.
        else if (coupling.HasValue && v.Body != null) v = v with { Body = v.Body with { Coupling = coupling.Value } };
        // shell=off silences the muffler can and leaves the gas alone; case=bright swaps the can's big
        // face for its small spans (a ring at 73 Hz against one across the whole sound).
        if (shellCase != null)
            v = v with { Engine = v.Engine with { Exhaust = v.Engine.Exhaust with {
                Muffler = v.Engine.Exhaust.Muffler with {
                    Shell = shellCase == "deep" ? VehicleBody.DeepMufflerCase : VehicleBody.MufflerCase } } } };
        // ring=X is the case's loss factor (how long it rings); wide=X scales its free spans (the ring's
        // pitch, not its length).
        if (shellWiden.HasValue && v.Engine.Exhaust.Muffler.Shell is { } wb)
        {
            var spans = wb.PanelSpansM.Select(x => x * shellWiden.Value).ToArray();
            v = v with { Engine = v.Engine with { Exhaust = v.Engine.Exhaust with {
                Muffler = v.Engine.Exhaust.Muffler with { Shell = wb with { PanelSpansM = spans } } } } };
        }
        if (shellLoss.HasValue && v.Engine.Exhaust.Muffler.Shell != null)
            v = v with { Engine = v.Engine with { Exhaust = v.Engine.Exhaust with {
                Muffler = v.Engine.Exhaust.Muffler with {
                    Shell = v.Engine.Exhaust.Muffler.Shell with { PanelLoss = shellLoss.Value } } } } };
        if (!withShell || shellLevel.HasValue)
            v = v with { Engine = v.Engine with { Exhaust = v.Engine.Exhaust with {
                Muffler = v.Engine.Exhaust.Muffler with { ShellLevel = withShell ? shellLevel!.Value : 0f } } } };
        var e = v.Engine;
        var gb = v.Gearbox;

        Console.WriteLine($"  {v.Name}\n");
        var probe = new EngineSynth(e, VehicleSynth.SampleRate) { Lab = lab };
        foreach (var line in probe.Describe()) Console.WriteLine($"    {line}");
        Console.WriteLine($"    gearbox       {gb.TopGear}-speed manual, shift in {gb.ShiftSeconds * 1000:F0} ms, up at {gb.UpshiftRpm:F0}");
        Console.Write($"    geared for    ");
        for (int g = 1; g <= gb.TopGear; g++)
            Console.Write($"{g}:{gb.SpeedFor(gb.UpshiftRpm, g) * 3.6f:F0} ");
        Console.WriteLine("km/h at the shift point\n");

        // In front of you, worked through the rev range in neutral: the engine alone.
        if (stationary)
        {
            var revs = new List<DriveOrder>
            {
                new(DriverAction.Off, 0.5f),
                new(DriverAction.Cranking, 0.9f),
                new(DriverAction.Idling, 3.0f),
                new(DriverAction.Revving, 1.6f, e.RedlineRpm * 0.35f),
                new(DriverAction.Idling, 1.0f),
                new(DriverAction.Revving, 1.8f, e.RedlineRpm * 0.55f),
                new(DriverAction.Idling, 1.0f),
                new(DriverAction.Revving, 2.0f, e.RedlineRpm * 0.75f),
                new(DriverAction.Idling, 1.0f),
                new(DriverAction.Revving, 2.4f, e.RedlineRpm * 0.97f),
                new(DriverAction.Idling, 2.0f),
                new(DriverAction.ShuttingDown, 1.6f),
            };
            Console.WriteLine("  Stationary: start, four blips up the rev range in neutral, shut off.\n");
            var r = VehicleSynth.Render(v, revs, lab: lab);
            foreach (var line in r.Log) Console.WriteLine($"    {line}");
            string sd = OpenFPS.AudioLab.LabPaths.Output("VEHICLES");
            Directory.CreateDirectory(sd);
            File.WriteAllBytes(Path.Combine(sd, "v8_rev_exhaust.wav"), VehicleSynth.ToWav16(r.Exhaust));
            File.WriteAllBytes(Path.Combine(sd, "v8_rev_intake.wav"), VehicleSynth.ToWav16(r.Intake));
            Console.WriteLine($"\n  {r.Seconds:F1}s rendered -> {sd}");
            return live ? PlayStationary(v, sd) : 0;
        }

        var orders = new List<DriveOrder>
        {
            new(DriverAction.Off, 0.6f),
            new(DriverAction.Cranking, 0.9f),
            new(DriverAction.Idling, 3.2f),
            new(DriverAction.Accelerating, 7.5f, 22f),    // pulls away, up through the gears, past you
            new(DriverAction.Coasting, 2.0f),             // off the throttle — this is where it crackles
            new(DriverAction.Accelerating, 6.5f, 45f),    // and back hard
            new(DriverAction.Braking, 3.4f),
            new(DriverAction.Idling, 2.2f),               // pulled up alongside
            new(DriverAction.ShuttingDown, 1.6f),
        };

        Console.WriteLine("  Rendering...");
        var render = VehicleSynth.Render(v, orders, lab: lab);
        foreach (var line in render.Log) Console.WriteLine($"    {line}");

        string dir = OpenFPS.AudioLab.LabPaths.Output("VEHICLES");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "v8_exhaust.wav"), VehicleSynth.ToWav16(render.Exhaust));
        File.WriteAllBytes(Path.Combine(dir, "v8_intake.wav"), VehicleSynth.ToWav16(render.Intake));
        File.WriteAllBytes(Path.Combine(dir, "v8_tyres.wav"), VehicleSynth.ToWav16(render.Tyres));
        File.WriteAllBytes(Path.Combine(dir, "v8_block.wav"), VehicleSynth.ToWav16(render.Block));
        Console.WriteLine($"\n  {render.Seconds:F1} s rendered -> {dir}");

        if (!live)
        {
            Console.WriteLine("  --vehicle-live drives it past you.");
            return 0;
        }
        return Play(v, render, dir);
    }

    /// <summary>
    /// The car parked six metres in front of the listener, revved in neutral: no Doppler, no tyres, two
    /// emitters, so small changes to the synthesis can be judged; a drive-by changes everything at once.
    /// </summary>
    private static int PlayStationary(VehicleProfile v, string dir)
    {
        var provider = new FmodAudioProvider { Hearing = LabHearing };
        if (!provider.Initialize()) { Console.WriteLine("  (live playback unavailable)"); return 1; }
        try
        {
            provider.UpdateListener(Ear, Quaternion.Identity, Vector3.Zero, AcousticConstants.GlobalRegionId);
            for (int i = 0; i < 25; i++) { provider.Update(); Thread.Sleep(8); }

            // Six metres ahead, facing away, the exhaust the near end, as behind a car being revved.
            var body = new Vector3(0f, 0.55f, 6f);
            Console.WriteLine("\n  LIVE. HEADPHONES. Parked six metres in front of you, facing away.\n");
            Console.WriteLine("    exhaust at the back (nearest you), intake at the front");
            Console.WriteLine("    no tyres, no movement, no Doppler — just the engine.\n");

            int id = -95000;
            foreach (var (file, offset, db) in new[]
            {
                ("v8_rev_exhaust.wav", v.ExhaustOffsetZ, 110f),
                ("v8_rev_intake.wav", v.IntakeOffsetZ, 98f),
            })
            {
                string path = Path.Combine(dir, file);
                if (!File.Exists(path)) continue;
                var (gain, reference) = LabHearing.Place(db);
                provider.PlaySpatialSound(new SpatialEmitter
                {
                    EntityId = id--,
                    SoundId = path,
                    Type = EmitterType.WorldLocked,
                    Mode = PlaybackMode.Single,
                    Position = body + new Vector3(0f, 0f, offset),
                    Volume = gain,
                    Range = LabHearing.AudibleRange(db),
                    MinDistance = MathF.Max(reference, 3f),
                    Pitch = 1.0f,
                    TargetRegionId = AcousticConstants.GlobalRegionId,
                    IsEvent = true,
                });
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 20.5)
            {
                provider.UpdateListener(Ear, Quaternion.Identity, Vector3.Zero,
                                        AcousticConstants.GlobalRegionId);
                provider.Update();
                Thread.Sleep(6);
            }
            return 0;
        }
        finally { provider.Dispose(); }
    }

    /// <summary>
    /// Drives the rendered car past the listener: its three buffers moved every frame to where each part
    /// is, Doppler, distance, air and reflections all from the ordinary spatial path.
    /// </summary>
    private static int Play(VehicleProfile v, VehicleRender render, string dir)
    {
        var provider = new FmodAudioProvider { Hearing = LabHearing };
        if (!provider.Initialize()) { Console.WriteLine("  (live playback unavailable)"); return 1; }
        try
        {
            provider.UpdateListener(Ear, Quaternion.Identity, Vector3.Zero, AcousticConstants.GlobalRegionId);
            for (int i = 0; i < 25; i++) { provider.Update(); Thread.Sleep(8); }

            // Two legs, so every phase is within earshot: up the road, past and away while coasting (the
            // turn out there), then back fast to halt beside the listener; the second leg's start is
            // worked back from how far it travels so it ends here.
            const float LaneX = 0f;
            const float ParkedZ = -38f;
            const float RestZ = -9f;

            int legBOrder = 5;                                   // the second Accelerating
            int legBSample = render.OrderStart[legBOrder];
            float legBDistance = render.Distance[legBSample];
            float finalDistance = render.Distance[^1];
            float legBStartZ = RestZ + (finalDistance - legBDistance);

            Vector3 Body(int sample)
            {
                float d = render.Distance[sample];
                return sample < legBSample
                    ? new Vector3(LaneX, 0.55f, ParkedZ + d)
                    : new Vector3(LaneX, 0.55f, legBStartZ - (d - legBDistance));
            }

            Console.WriteLine($"  the car starts {MathF.Abs(ParkedZ):F0} m up the road, passes you, " +
                              $"turns out at {legBStartZ:F0} m, comes back and stops {MathF.Abs(RestZ):F0} m away");

            var parts = new (string File, float OffsetZ, float Db, string What)[]
            {
                // An aftermarket V8 exhaust measures around 110 dB at a metre under load.
                ("v8_exhaust.wav", v.ExhaustOffsetZ, 110f, "exhaust, at the back"),
                ("v8_intake.wav",  v.IntakeOffsetZ,   97f, "intake and engine bay, at the front"),
                ("v8_tyres.wav",   v.RearAxleZ,       v.Tyres.ReferenceDb, "tyres, at the axles"),
            };

            Console.WriteLine("\n  LIVE. HEADPHONES. You are on the pavement, four and a half metres off " +
                              "the lane.\n");
            foreach (var p in parts) Console.WriteLine($"    {p.What}");
            Console.WriteLine("\n  Listen for: the starter churn before it catches, the flare and settle,");
            Console.WriteLine("  the gap in the note on each change, the crackle when he lifts, and the");
            Console.WriteLine("  front of the car reaching you a moment before the back on the pass.\n");

            int id = -90000;
            var ids = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                var (gain, reference) = LabHearing.Place(parts[i].Db);
                ids[i] = id--;
                provider.PlaySpatialSound(new SpatialEmitter
                {
                    EntityId = ids[i],
                    SoundId = Path.Combine(dir, parts[i].File),
                    Type = EmitterType.WorldLocked,
                    Mode = PlaybackMode.Single,
                    Position = Body(0) + new Vector3(0f, 0f, parts[i].OffsetZ),
                    Volume = gain,
                    Range = LabHearing.AudibleRange(parts[i].Db),
                    MinDistance = MathF.Max(reference, 3f),
                    Pitch = 1.0f,
                    TargetRegionId = AcousticConstants.GlobalRegionId,
                    IsEvent = true,
                });
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var lastBody = Body(0);
            float lastT = 0f, lastReport = -10f;
            while (clock.Elapsed.TotalSeconds < render.Seconds + 0.7f)
            {
                float t = (float)clock.Elapsed.TotalSeconds;
                int sample = Math.Clamp((int)(t * render.SampleRate), 0, render.Distance.Length - 1);
                var body = Body(sample);

                // Velocity from the path, so Doppler inverts when it turns round.
                var vel = (body - lastBody) / MathF.Max(1e-4f, t - lastT);
                lastBody = body; lastT = t;
                if (vel.Length() > 90f) vel = Vector3.Zero;      // the one frame across the turn

                for (int i = 0; i < parts.Length; i++)
                {
                    provider.UpdateSpatialAttributes(new SpatialEmitter
                    {
                        EntityId = ids[i],
                        Position = body + new Vector3(0f, 0f, parts[i].OffsetZ),
                        Velocity = vel,
                        Volume = LabHearing.Place(parts[i].Db).Gain,
                        Range = LabHearing.AudibleRange(parts[i].Db),
                        MinDistance = MathF.Max(LabHearing.Place(parts[i].Db).ReferenceDistance, 3f),
                        Pitch = 1.0f,
                        TargetRegionId = AcousticConstants.GlobalRegionId,
                    });
                }

                if (t - lastReport >= 2.0f)
                {
                    lastReport = t;
                    float range = Vector3.Distance(body, Ear);
                    Console.WriteLine($"    {t,5:F1}s  {range,5:F0} m away, " +
                                      $"{vel.Length() * 3.6f,5:F0} km/h" +
                                      $"{(body.Z > Ear.Z ? "   past you" : "")}");
                }

                provider.UpdateListener(Ear, Quaternion.Identity, Vector3.Zero,
                                        AcousticConstants.GlobalRegionId);
                provider.Update();
                Thread.Sleep(6);
            }
            return 0;
        }
        finally { provider.Dispose(); }
    }
}
