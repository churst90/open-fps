using System.Globalization;
using System.Numerics;
using System.Text;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Fmod;
using OpenFPS.Client.Core;
using OpenFPS.Client.Services;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Sound;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Environment;
using OpenFPS.Models;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --game-levels [out=DIR] [set=measure|road|carvoice|render|compare|all|ear|wind|faults|faults-ac|faults-squeal|faults-landing|source-faults|parked-off|engine-cpu]
/// [cars=a,b,..] [bad=cone|model] [ear=on|off] [listening=DB] [calm=SPEED,TURBULENCE]: what the game's own mixer puts out
/// for one thing at a time, captured from the real output. set=faults is the Resonance faults of 2026-10-06:
/// a light single and an airliner landing, a train blowing for a crossing, two window units side by side.
/// set=source-faults is a bad SourceSpec cone or a synthesised id naming no model, beside a good source;
/// set=parked-off is a car switched off and left standing, for the mix's mean.
/// set=carvoice puts a car past the listener at 7.5 and 10 m at 40 and 50 km/h and the reference talker at a metre
/// (the 2026-11-20 question: is a car in the right proportion to a voice); it ends with the SPL report, which any
/// set can ask for with spl=1: each segment's A-weighted fast maximum and Leq, and its active-speech level, in dBFS and
/// in dB SPL through Loudness.DesignFullScaleDb moved by the listening level (HearingSettings.PlaybackFullScaleDb).
/// --game-levels spectra [preset ...]: see <see cref="Spectra"/>.
///
/// The whole client path: a ClientAudioSystem over an AudioEngineFacade over the FmodAudioProvider,
/// its output to FMOD's WAV writer (OPENFPS_FMOD_WAV). Cars are entities as the server sends them, so
/// the voice budget, the front/rear split, placement, idle lift, ground, HRTF and master are the game's.
/// Footsteps come through OnOwnFootstep, a walker's line and a door through WorldAudioPlayer.Receive,
/// the fountain and the air conditioner as map emitters. No map: no walls, reflections or reverb, only
/// a flat asphalt ground.
///
/// Each scene plays alone, between gaps of silence, and its name and start time are written to
/// DIR/segments.csv beside DIR/capture.wav (stereo, the mixer's rate, the game's full scale). tools/game_levels.py
/// cuts and measures them.
///
/// Car frame: the car faces +Z, its origin on the ground at its middle. The listener's ear is 1.7 m up.
/// </summary>
public static class GameLevelsSpike
{
    /// <summary>This instrument's hearing, from the environment as the game's mixer starts with, shared with
    /// the mixers it makes.</summary>
    private static readonly OpenFPS.Sound.Hearing.HearingSettings LabHearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();

    private sealed record Segment(string Name, double Start, double Seconds);

    public static int Run(string[] args)
    {
        if (args.Contains("spectra"))
            return Spectra(args.Where(a => !a.StartsWith("--") && a != "spectra" && !a.Contains('=')).ToArray());
        string outDir = Arg(args, "out=") ?? "/tmp/openfps-game-levels";
        string set = Arg(args, "set=") ?? "measure";
        string[] cars = (Arg(args, "cars=") ?? "i4_economy,i4_midsize,police_interceptor").Split(',', StringSplitOptions.RemoveEmptyEntries);
        Directory.CreateDirectory(outDir);
        if (Arg(args, "calm=") is { } calm)
        {
            var c = calm.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            Calm = WindWeather.Steady(c[0], 250f, c.Length > 1 ? c[1] : 0f);
        }
        // The ear model (docs/EAR_MODEL.md): ear=off is the game before it, for a before/after pair.
        if (Arg(args, "ear=") is { } ear) LabHearing.EarModelOn = ear is not ("off" or "0");
        if (Arg(args, "listening=") is { } listening)
            LabHearing.ListeningLevelDb = float.Parse(listening, CultureInfo.InvariantCulture);
        Console.WriteLine($"Ear model {(LabHearing.EarModelOn ? "on" : "off")}, listening level "
                        + $"{LabHearing.ListeningLevelDb:F2} dB, /levels {LabHearing.Compression:F2}");
        string wav = Path.Combine(outDir, "capture.wav");
        AcousticRegistry.Initialize();

        System.Environment.SetEnvironmentVariable("OPENFPS_FMOD_WAV", wav);
        var provider = new FmodAudioProvider { Hearing = LabHearing };
        var facade = new AudioEngineFacade(provider);
        string sounds = LabPaths.Sounds();
        facade.InitializeSteppedByHand(sounds);
        if (!facade.IsInitialized) { Console.WriteLine("FAIL: provider init failed"); return 1; }
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var world = new ClientWorldState();
        world.Clear(new Vector3(4000, 400, 4000));
        var player = new LocalPlayerState();
        var mapping = new SoundMappingService(player);
        mapping.Initialize(sounds);
        // One clock, as in the game: the world stamps positions on the clock the audio ages them on.
        world.Clock = facade.Clock; world.Hearing = facade.Hearing;
        var audio = new ClientAudioSystem(facade, mapping, player, () => clock.Elapsed.TotalSeconds);

        // The ground: asphalt, as a street is.
        world.RegisterDefinition(new EntityDefinition
        {
            EntityId = 1,
            Type = EntityType.StaticObject,
            Transform = new Transform { Position = new Vector3(0f, -0.5f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One },
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(600f, 1f, 600f), IsSolid = true },
            Material = new MaterialComponent { Material = "Asphalt" },
        });

        var segments = new List<Segment>();
        Action<double>? perFrame = null;
        // A source kept going under the scenes (a car idling down the street), as the server keeps it fresh.
        Action<double>? background = null;
        int nextId = 100;

        void Pump(double seconds)
        {
            var until = clock.Elapsed.TotalSeconds + seconds;
            while (clock.Elapsed.TotalSeconds < until)
            {
                background?.Invoke(clock.Elapsed.TotalSeconds);
                perFrame?.Invoke(clock.Elapsed.TotalSeconds);
                audio.Update(world.GetSnapshot());
                facade.StepByHand();
                Thread.Sleep(4);
            }
        }
        void Record(string name, double seconds)
        {
            double start = clock.Elapsed.TotalSeconds;
            Pump(seconds);
            segments.Add(new Segment(name, start, seconds));
            Console.WriteLine($"  {start,7:F2} s  {name} ({seconds:F1} s)");
        }
        void Stand(Vector3 feet, float yaw)
        {
            player.Position = feet;
            player.Yaw = yaw;
            player.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
        }
        // Facing a point: the game's forward is +Z rotated about +Y by the yaw.
        float YawTo(Vector3 from, Vector3 to) => MathF.Atan2(to.X - from.X, to.Z - from.Z);

        int AddCar(string preset, Vector3 at, Vector3 velocity) => AddCarWithDefinition(preset, at, velocity, out _);
        int AddCarWithDefinition(string preset, Vector3 at, Vector3 velocity, out EntityDefinition definition)
        {
            int id = nextId++;
            var profile = MachineRegistry.VehicleFor(preset);
            var rot = velocity.LengthSquared() > 0f ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(velocity.X, velocity.Z)) : Quaternion.Identity;
            var def = new EntityDefinition
            {
                EntityId = id, Type = EntityType.NPC, Moves = true,
                Transform = new Transform { Position = at, Rotation = rot },
            };
            // A real component, not default(struct): its initialisers (SynthRunning = true) only run in the constructor.
            def.SoundEmitter = new SoundEmitterComponent();
            def.SoundEmitter.IsSynth = true;
            def.SoundEmitter.SoundId = "engine:" + preset;
            def.SoundEmitter.Mode = PlaybackMode.LoopOne;
            def.SoundEmitter.Volume = 1f;
            def.SoundEmitter.Range = LabHearing.AudibleRange(profile.SourceLevelDb);
            def.SoundEmitter.MinDistance = 3f;
            world.RegisterDefinition(def);
            Move(id, at, rot, velocity);
            definition = def;
            return id;
        }
        // lever: a train's notch or an aeroplane's power lever, as the server that drives it sends it (MachinePower).
        void Move(int id, Vector3 at, Quaternion rot, Vector3 velocity, float lever = 0f)
            => world.SyncState(new[] { new EntityState { EntityId = id, Transform = QuantizedTransform.FromTransform(new Transform { Position = at, Rotation = rot }), LinearVelocity = velocity, Lever = StatePacking.EncodeLever(lever) } });
        int AddEmitter(string soundId, Vector3 at, float range, float minDistance, Func<SoundEmitterComponent, SoundEmitterComponent>? edit = null)
        {
            int id = nextId++;
            var def = new EntityDefinition
            {
                EntityId = id, Type = EntityType.StaticObject,
                Transform = new Transform { Position = at, Rotation = Quaternion.Identity, Scale = Vector3.One },
            };
            // A real component, not default(struct): its initialisers (SynthRunning = true) only run in the constructor.
            var em = new SoundEmitterComponent();
            em.IsSynth = true;
            em.SoundId = soundId;
            em.Mode = PlaybackMode.LoopOne;
            em.Volume = 1f;
            em.Range = range;
            em.MinDistance = minDistance;
            if (edit != null) em = edit(em);
            def.SoundEmitter = em;
            world.RegisterDefinition(def);
            return id;
        }
        void Remove(int id)
        {
            world.RemoveEntities(new[] { id });
            audio.ForgetEntity(id);
        }

        // ── Scenes ───────────────────────────────────────────────────────────────────────────────
        void IdleCar(string preset, IEnumerable<(string Side, float D)> spots, double seconds)
        {
            var v = MachineRegistry.VehicleFor(preset);
            float half = v.LengthMetres * 0.5f, side = v.WidthMetres * 0.5f;
            Stand(new Vector3(0f, 0f, half + 2f), MathF.PI);
            int id = AddCar(preset, Vector3.Zero, Vector3.Zero);
            // Kept fresh, as the server's stream keeps a parked car's position fresh.
            perFrame = _ => Move(id, Vector3.Zero, Quaternion.Identity, Vector3.Zero);
            Pump(5.0);   // started, the idle lift settled
            foreach (var (where, d) in spots)
            {
                Vector3 feet = where switch
                {
                    "front" => new Vector3(0f, 0f, half + d),
                    "rear" => new Vector3(0f, 0f, -half - d),
                    _ => new Vector3(side + d, 0f, 0f),
                };
                Stand(feet, YawTo(feet, Vector3.Zero));
                Pump(0.8);
                Record($"idle {preset} {where} {d:0.#}m", seconds);
            }
            perFrame = null;
            Remove(id);
            Pump(1.5);
        }

        // A car idling twelve metres from where you stand, kept until Unidle: the louder voice a street
        // always has, which the engines' detail is chosen against (FmodAudioProvider.ChooseEngineDetail).
        int idlerId = 0;
        void Idle(string preset, Vector3 at)
        {
            idlerId = AddCar(preset, at, Vector3.Zero);
            int id = idlerId;
            background = _ => Move(id, at, Quaternion.Identity, Vector3.Zero);
            Pump(3.0);
        }
        void Unidle()
        {
            background = null;
            if (idlerId != 0) Remove(idlerId);
            idlerId = 0;
            Pump(1.0);
        }

        void PassBy(string preset, float kmh, float lateral, double seconds)
        {
            float speed = kmh / 3.6f;
            Stand(new Vector3(0f, 0f, lateral), MathF.PI);   // facing the road (-Z)
            double t0 = clock.Elapsed.TotalSeconds + 2.0;     // the car is level with you half way through the recording
            var vel = new Vector3(speed, 0f, 0f);
            var rot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
            Vector3 At(double t) => new((float)(speed * (t - t0 - seconds / 2.0)), 0f, 0f);
            int id = AddCar(preset, At(clock.Elapsed.TotalSeconds), vel);
            perFrame = t => Move(id, At(t), rot, vel);
            Pump(2.0);
            Record($"passby {preset} {kmh:0}kmh {lateral:0.#}m", seconds);
            perFrame = null;
            Remove(id);
            Pump(1.5);
        }

        void Footsteps(double seconds, string material = "Concrete")
        {
            // Walking on the spot, the game's walk cadence (a step every half second or so).
            Stand(new Vector3(30f, 0f, 30f), 0f);
            Pump(0.5);
            double start = clock.Elapsed.TotalSeconds, next = start + 0.2;
            perFrame = t =>
            {
                if (t < next) return;
                next += 0.52;
                float sideStep = ((int)((t - start) / 0.52) & 1) == 0 ? 0.12f : -0.12f;
                audio.OnOwnFootstep(player.Position + new Vector3(sideStep, 0f, 0f), material, "0");
            };
            Record($"footsteps own {material.ToLowerInvariant()}", seconds);
            perFrame = null;
            Pump(1.5);
        }

        // A walker's line at normal effort, facing you from d metres. WorldAudioPlayer renders and drops
        // the first event of a key, so each is sent once to prime it.
        var takes = Speech.Takes.Where(t => t.Line.StartsWith("greet", StringComparison.Ordinal)
                                         && File.Exists(LabPaths.Sounds("VOICES", t.Voice, t.Line + ".ogg")))
                               .GroupBy(t => t.Voice).Select(g => g.First()).Take(4).ToList();
        void Speak(float d, double seconds)
        {
            Stand(new Vector3(-30f, 0f, 30f), 0f);
            var mouth = player.Position + new Vector3(0f, Speech.MouthHeight, d);
            WorldAudioEvent Line(Speech.Take take, int seed) => new()
            {
                SourceEntityId = -1, Label = "speech", Seed = seed,
                Sounds = new List<TransientSound> { new TransientSound
                {
                    Character = SoundCharacter.Hiss, Position = mouth, LevelDb = Speech.LevelDb(Speech.NormalDb),
                    DecaySeconds = take.Seconds, Noisiness = 0.5f, SynthKey = Speech.Key(take.Voice, take.Line),
                } },
            };
            foreach (var take in takes) audio.WorldAudio.Receive(Line(take, 1), provider.Clock.Now);
            Pump(2.0);
            double start = clock.Elapsed.TotalSeconds;
            int k = 0; double next = start + 0.2;
            perFrame = t =>
            {
                if (t < next || k >= takes.Count) return;
                audio.WorldAudio.Receive(Line(takes[k], 1), provider.Clock.Now);
                next += takes[k].Seconds + 0.4;
                k++;
            };
            Record($"speech normal {d:0.#}m", seconds);
            perFrame = null;
            Pump(1.5);
        }

        void Door(float d, double seconds)
        {
            Stand(new Vector3(30f, 0f, -30f), 0f);
            var at = player.Position + new Vector3(0f, 1.0f, d);
            WorldAudioEvent Ev(bool closing) => new()
            {
                SourceEntityId = -1, Label = "door", Seed = 3,
                Sounds = new List<TransientSound> { new TransientSound
                {
                    Character = SoundCharacter.Knock, Position = at, Hz = 500f, Noisiness = 1f,
                    LevelDb = closing ? KnobDoor.CloseLevelDb(KnobDoor.Shut.Normal) : KnobDoor.OpenLevelDb,
                    DecaySeconds = closing ? 1.6f : 1.85f,
                    SynthKey = KnobDoor.Key(closing, KnobDoor.Construction.HollowCore, 4242, 1.0f, KnobDoor.Shut.Normal, 0.9f, 2.1f, false),
                } },
            };
            audio.WorldAudio.Receive(Ev(false), provider.Clock.Now);
            audio.WorldAudio.Receive(Ev(true), provider.Clock.Now);
            Pump(4.0);
            double start = clock.Elapsed.TotalSeconds;
            bool opened = false, shut = false;
            perFrame = t =>
            {
                if (!opened && t > start + 0.3) { opened = true; audio.WorldAudio.Receive(Ev(false), provider.Clock.Now); }
                if (!shut && t > start + 3.0) { shut = true; audio.WorldAudio.Receive(Ev(true), provider.Clock.Now); }
            };
            Record($"door knob open+close {d:0.#}m", seconds);
            perFrame = null;
            Pump(1.5);
        }

        void Steady(string label, string soundId, float d, float height, double seconds, float range)
        {
            Stand(new Vector3(-30f, 0f, -30f), 0f);
            var at = player.Position + new Vector3(0f, height, d);
            int id = AddEmitter(soundId, at, range, 1.2f);
            Pump(4.0);
            Record($"{label} {d:0.#}m", seconds);
            Remove(id);
            Pump(1.5);
        }

        // The ear wind (EarWindVoice) blows on every outdoor listener, a 4.5 m/s breeze by default: calm
        // for everything but the wind's own rows, so each scene is one source alone.
        void Wind(float speed, double seconds)
        {
            Stand(new Vector3(60f, 0f, 60f), 0f);
            facade.Weather.Wind = WindWeather.Steady(speed, 250f, 0.25f);
            Pump(3.0);
            Record($"ear wind {speed:0.#}ms", seconds);
            facade.Weather.Wind = Calm;
            Pump(2.0);
        }
        facade.Weather.Wind = Calm;

        // Thunder from a ground strike d metres off, as the server sends it: one event whose key rebuilds
        // the channel. Recorded from the flash, so the record runs past the sound's travel time.
        void ThunderAt(float d, double seconds)
        {
            Stand(new Vector3(-60f, 0f, 60f), 0f);
            var strike = ThunderSpike.Ground(d, 40f, 7, 3);
            audio.WorldAudio.Receive(new WorldAudioEvent
            {
                SourceEntityId = -1, Label = "thunder", Seed = 7,
                Sounds = new List<TransientSound> { new TransientSound { SynthKey = strike.Key(), Position = player.Position } },
            }, provider.Clock.Now);
            Record($"thunder {d / 1000f:0.#}km", seconds);
            Pump(2.0);
        }

        // Rain at a rate, on the asphalt round you, as the server's weather would set it.
        void RainAt(float mmPerHour, string label, double seconds)
        {
            Stand(new Vector3(0f, 0f, -80f), 0f);
            world.UpdateAtmosphere(new WorldStateUpdate
            {
                Temperature = 15f, Humidity = 0.8f, AirPressure = 101325f, AirAbsorptionMultiplier = 1f,
                PrecipitationIntensity = 0.5f, RainRateMmPerHour = mmPerHour,
            });
            Pump(4.0);
            Record($"rain {label}", seconds);
            world.UpdateAtmosphere(new WorldStateUpdate { Temperature = 15f, Humidity = 0.6f, AirPressure = 101325f, AirAbsorptionMultiplier = 1f });
            Pump(3.0);
        }

        // ── The Resonance faults (inbox/fault-fixes-2026-10-06) ───────────────────────────────────
        //
        // An aeroplane arriving on a runway 40 m in front of you, flown as the server flies one: down a
        // three-degree slope at its approach speed, the wheels on the ground the instant the path
        // reaches it (ClientAudioSystem.OnTheWheels), then the rollout slowing at a quarter of a g.
        void Landing(string preset, float offset, double approach, double rollout)
        {
            var p = AircraftProfile.ByName(preset);
            float vApp = p.ApproachSpeedMps, slope = MathF.Tan(3f * MathF.PI / 180f), wheels = 1.0f;
            Stand(new Vector3(0f, 0f, -offset), 0f);                // facing the runway (+Z), which runs along X
            double tTouch = clock.Elapsed.TotalSeconds + 1.5 + approach;
            var rot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
            (Vector3 At, Vector3 Vel) Path(double t)
            {
                float before = (float)(t - tTouch);
                if (before < 0f)
                    return (new Vector3(before * vApp, wheels - before * vApp * slope, 0f), new Vector3(vApp, -vApp * slope, 0f));
                float v = MathF.Max(6f, vApp - 2.5f * before);
                float x = before < (vApp - 6f) / 2.5f ? vApp * before - 1.25f * before * before
                        : (vApp * vApp - 36f) / 5f + 6f * (before - (vApp - 6f) / 2.5f);
                return (new Vector3(x, wheels, 0f), new Vector3(v, 0f, 0f));
            }
            int id = nextId++;
            var (at0, vel0) = Path(clock.Elapsed.TotalSeconds);
            var def = new EntityDefinition
            {
                EntityId = id, Type = EntityType.NPC, Moves = true,
                Transform = new Transform { Position = at0, Rotation = rot },
            };
            def.SoundEmitter = new SoundEmitterComponent();
            def.SoundEmitter.IsSynth = true;
            def.SoundEmitter.SoundId = "aircraft:" + preset;
            def.SoundEmitter.Mode = PlaybackMode.LoopOne;
            def.SoundEmitter.Volume = 1f;
            def.SoundEmitter.Range = LabHearing.AudibleRange(p.SourceLevelDb);
            def.SoundEmitter.MinDistance = 3f;
            world.RegisterDefinition(def);
            // Down the approach its flight path's lever, a piston's closed throttle in the flare; on its wheels
            // the roll-out's (the path here slows it by hand, with no ground run of its own).
            float Lever(Vector3 a, Vector3 v) => a.Y > wheels
                ? MachinePower.AircraftLever(p, null, landing: true, a.Y - wheels, v)
                : MachinePower.GroundLever(AircraftGroundRun.Phase.Rollout, v.Length(), p.Power);
            Move(id, at0, rot, vel0, Lever(at0, vel0));
            perFrame = t => { var (a, v) = Path(t); Move(id, a, rot, v, Lever(a, v)); };
            Pump(1.5);
            Console.WriteLine($"    {preset}: approach {vApp:F0} m/s, spin-up {p.Gear?.SpinUpSeconds(vApp) * 1000f:F0} ms at touchdown");
            Record($"landing {preset} {offset:0}m", approach + rollout);
            perFrame = null;
            Remove(id);
            Pump(1.5);
        }

        // A train blowing for a level crossing you are standing beside, `lateral` metres from the
        // track. Its sources are placed as RailSystem places them (TrainLayout, head minus along) and
        // the crossing is sounded as RailSystem.SoundForCrossings sounds it, eighteen seconds out.
        void TrainCrossing(string preset, float speed, float lateral, double seconds)
        {
            var profile = TrainProfile.ByName(preset);
            var layout = TrainLayout.Sources(profile, ModelLibrary.Presets);
            const string trainKey = "fault_train";
            const float hornLead = 18f;
            Stand(new Vector3(0f, 0f, -lateral), 0f);               // the track runs along X, the crossing at x = 0
            double start = clock.Elapsed.TotalSeconds + 1.5;
            float headAtStart = -speed * (hornLead + 1.5f);          // the horn starts 1.5 s into the recording
            var rot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
            var vel = new Vector3(speed, 0f, 0f);
            float Head(double t) => headAtStart + speed * (float)(t - start);
            var ids = new int?[layout.Count];
            for (int i = 0; i < layout.Count; i++)
            {
                var src = layout[i];
                int id = nextId++;
                ids[i] = id;
                var at = new Vector3(Head(clock.Elapsed.TotalSeconds) - src.AlongMetres, src.HeightMetres, 0f);
                var def = new EntityDefinition
                {
                    EntityId = id, Type = EntityType.NPC, Moves = true,
                    Transform = new Transform { Position = at, Rotation = rot },
                };
                def.SoundEmitter = new SoundEmitterComponent();
                def.SoundEmitter.IsSynth = true;
                def.SoundEmitter.SoundId = $"rail:{preset}/{trainKey}/{src.Index}";
                def.SoundEmitter.Mode = PlaybackMode.LoopOne;
                def.SoundEmitter.Volume = 1f;
                def.SoundEmitter.Range = LabHearing.AudibleRange(src.LevelDb);
                def.SoundEmitter.MinDistance = 3f;
                world.RegisterDefinition(def);
                Move(id, at, rot, vel, MachinePower.TrainHolding);
            }
            bool sounded = false;
            perFrame = t =>
            {
                float head = Head(t);
                for (int i = 0; i < layout.Count; i++)
                    // Holding its speed past the crossing: the notch the server sends for it.
                    if (ids[i] is int id) Move(id, new Vector3(head - layout[i].AlongMetres, layout[i].HeightMetres, 0f), rot, vel, MachinePower.TrainHolding);
                float eta = -head / speed;
                if (!sounded && eta <= hornLead)
                {
                    sounded = true;
                    SoundForCrossing(preset, trainKey, layout, ids, eta);
                }
            };
            Pump(1.5);
            Record($"train {preset} crossing {lateral:0}m", seconds);
            perFrame = null;
            foreach (var id in ids) if (id is int i) Remove(i);
            Pump(1.5);
        }
        // What RailSystem.SoundForCrossings sends: the train's own horn (or whistle) in the crossing
        // rhythm and its bell until it is on the crossing (TrainSignal), from its warning source.
        void SoundForCrossing(string preset, string trainKey, IReadOnlyList<TrainLayout.Entry> layout, int?[] ids, float eta)
        {
            int warn = TrainSignal.WarningSource(layout), bellAt = TrainSignal.BellSource(layout);
            if (warn < 0 && bellAt < 0) return;
            var (warning, bell) = TrainSignal.ForCrossing(eta);
            if (warn < 0) warning = Array.Empty<float>();
            if (bellAt < 0) bell = 0f;
            int from = warn >= 0 ? warn : bellAt;
            audio.WorldAudio.Receive(new WorldAudioEvent
            {
                SourceEntityId = ids[from]!.Value, Label = "horn", Seed = 1,
                Sounds = new List<TransientSound> { new TransientSound
                {
                    Character = SoundCharacter.Ring, Position = Vector3.Zero, LevelDb = layout[from].LevelDb,
                    DecaySeconds = TrainSignal.Duration(warning, bell), SynthKey = TrainSignal.Key(preset, trainKey, warning, bell),
                } },
            }, provider.Clock.Now);
        }

        // A car driven on the per-wheel model (WheelDynamics), its wheels sent with its state as the
        // server sends them, so the squeal is the game's own. `plan` gives, at each 30 Hz tick, the
        // speed wanted at its end and the path's curvature (1/m, negative turning left). The car starts
        // at `from` heading +X; the listener stands at `ear`, facing +Z.
        void CarDrive(string label, string preset, float grip, float startSpeed, Vector3 from, Vector3 ear, double seconds,
                      Func<WheelDynamics, float, (float Speed, float Curvature)> plan)
        {
            var profile = MachineRegistry.VehicleFor(preset);
            var body = new WheelDynamics(profile.Mechanics, grip) { ForwardOnly = true, Vx = startSpeed };
            Stand(ear, 0f);
            float heading = MathF.PI / 2f, steer = 0f;
            Vector3 at = from;
            var wire = new WheelState[body.Wheels.Length];
            Quaternion Rot() => Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading);
            Vector3 Vel() => new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading)) * body.Vx
                           + new Vector3(MathF.Cos(heading), 0f, -MathF.Sin(heading)) * body.Vy;
            int id = AddCar(preset, at, Vel());
            double start = clock.Elapsed.TotalSeconds + 1.5;
            int ticks = 0;
            perFrame = t =>
            {
                // Held at its start until the recording begins, then driven at 30 Hz of its own time.
                while (t >= start && start + ticks / 30.0 <= t)
                {
                    float tt = ticks / 30f;
                    var (want, curvature) = plan(body, tt);
                    float target = MathF.Atan(body.Wheelbase * curvature) + body.UndersteerGradient * body.Vx * body.Vx * curvature;
                    steer += Math.Clamp(target - steer, -0.9f / 30f, 0.9f / 30f);
                    body.Step(1f / 30f, steer, (want - body.Vx) * 30f);
                    var fwd = new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading));
                    var right = new Vector3(MathF.Cos(heading), 0f, -MathF.Sin(heading));
                    at += fwd * body.TickForward + right * body.TickRight;
                    heading += body.TickYaw;
                    for (int i = 0; i < wire.Length; i++)
                    {
                        ref var w = ref body.Wheels[i];
                        wire[i] = WheelState.Encode(w.Load, w.AngularSpeed, w.SlipRatio, w.SlipAngle, w.Surface, w.Demand);
                    }
                    ticks++;
                }
                world.SyncState(new[] { new EntityState
                {
                    EntityId = id, Transform = QuantizedTransform.FromTransform(new Transform { Position = at, Rotation = Rot() }),
                    LinearVelocity = Vel(), Wheels = ticks > 0 ? (WheelState[])wire.Clone() : null,
                } });
            };
            Pump(1.5);
            Record(label, seconds);
            perFrame = null;
            Remove(id);
            Pump(1.5);
        }

        // Two of the same machine side by side, 1.8 m apart, 3 m in front of you, on a warm day.
        void TwoMachines(string preset, float celsius, double seconds)
        {
            Stand(new Vector3(-60f, 0f, -60f), 0f);
            world.UpdateAtmosphere(new WorldStateUpdate { Temperature = celsius, Humidity = 0.6f, AirPressure = 101325f, AirAbsorptionMultiplier = 1f });
            var spec = ModelLibrary.Presets.SmallMachine(preset);
            int a = AddEmitter("machine:" + preset, player.Position + new Vector3(-0.9f, 1.7f, 3f), LabHearing.AudibleRange(spec.SourceLevelDb), 1.2f);
            int b = AddEmitter("machine:" + preset, player.Position + new Vector3(0.9f, 1.7f, 3f), LabHearing.AudibleRange(spec.SourceLevelDb), 1.2f);
            Pump(4.0);
            Record($"two {preset} {celsius:0}C", seconds);
            Remove(a); Remove(b);
            world.UpdateAtmosphere(new WorldStateUpdate { Temperature = 15f, Humidity = 0.6f, AirPressure = 101325f, AirAbsorptionMultiplier = 1f });
            Pump(1.5);
        }

        try
        {
            Pump(2.0);
            Record("silence", 2.0);
            if (set is "faults")
            {
                Landing("piston_single", 40f, 7.0, 9.0);
                Landing("airliner", 60f, 7.0, 9.0);
                TrainCrossing("amtrak", 25f, 15f, 30.0);
                TwoMachines("ac_window", 30f, 20.0);
            }
            // Each train preset blowing for a crossing 15 m away: `cars=amtrak,freight,steam,light_rail,metro`.
            if (set is "trains")
                foreach (var preset in (Arg(args, "cars=") ?? "amtrak,freight,steam,light_rail,metro").Split(',', StringSplitOptions.RemoveEmptyEntries))
                    TrainCrossing(preset, 25f, 15f, 30.0);
            // A day hot enough that both thermostats call (Thermostat): the two compressors together.
            if (set is "faults" or "faults-ac") TwoMachines("ac_window", 36f, 20.0);
            if (set is "faults-squeal")
            {
                // The round-3 set: both touchdowns, and a car's own squeal on asphalt.
                Landing("piston_single", 40f, 7.0, 9.0);
                Landing("airliner", 60f, 7.0, 9.0);
                // A hard stop from 70 km/h, standing on the pedal 2 s in, 7.5 m beside where it stops.
                CarDrive("car hard stop 7.5m", "i4_midsize", 0.85f, 70f / 3.6f, new Vector3(-60f, 0f, 0f), new Vector3(-10f, 0f, -7.5f), 8.0,
                         (b, t) => t < 2f ? (70f / 3.6f, 0f) : (MathF.Max(0f, b.Vx - 11f / 30f), 0f));
                // A 40 m left-hand bend taken at a speed rising from 0.3 g to past the limit, 7.5 m
                // outside its middle.
                CarDrive("car cornering 7.5m", "i4_midsize", 0.85f, MathF.Sqrt(0.3f * Earth.StandardGravity * 40f), new Vector3(-60f, 0f, -40f), new Vector3(0f, 0f, 7.5f), 10.0,
                         (b, t) => (MathF.Sqrt(MathF.Min(1.05f, 0.3f + 0.09f * t) * Earth.StandardGravity * 40f), t < 1.5f ? 0f : -1f / 40f));
            }
            if (set is "faults-landing")
            {
                Landing("piston_single", 40f, 7.0, 9.0);
                Landing("airliner", 60f, 7.0, 9.0);
            }
            if (set is "source-faults")
            {
                // One source with a value a host can leave behind, beside one that plays normally:
                // whether either takes the whole mix down, and whether the good source survives it.
                string bad = Arg(args, "bad=") ?? "cone";
                string badSound = Arg(args, "id=") ?? (bad == "model" ? "engine:no_such_vehicle" : "water:park_fountain");
                float badDist = float.TryParse(Arg(args, "dist="), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float bd) ? bd : 4f;
                Stand(new Vector3(-30f, 0f, -30f), 0f);
                int good = AddEmitter("water:park_fountain", player.Position + new Vector3(0f, 0.6f, 5f),
                                      LabHearing.AudibleRange(ModelLibrary.Presets.Water("park_fountain").SourceLevelDb), 1.2f);
                Pump(4.0);
                Record("good source alone", 3.0);
                // range=, min=, vol=, aim=x,y,z: the other fields a bare SourceSpec leaves at 0.
                float? Num(string key) => float.TryParse(Arg(args, key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : null;
                SoundEmitterComponent Bare(SoundEmitterComponent em)
                {
                    if (Num("range=") is { } r) em.Range = r;
                    if (Num("min=") is { } m) em.MinDistance = m;
                    if (Num("vol=") is { } vol) em.Volume = vol;
                    if (Arg(args, "aim=") is { } aim) { var f = aim.Split(',').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); em.Direction = new Vector3(f[0], f[1], f[2]); }
                    return em;
                }
                int badId = bad == "model"
                    ? AddEmitter(badSound, player.Position + new Vector3(1.5f, 1.7f, badDist), 200f, 1.2f,
                                 em =>
                                 {
                                     Bare(em);
                                     // zero=1: every synth field left at a SourceSpec's default, as a host that fills only what it knows.
                                     bool zero = Arg(args, "zero=") == "1";
                                     em.SynthWave = 0; em.SynthFrequency = zero ? 0f : 220f; em.SynthFilterCutoff = zero ? 0f : 1f; em.SynthPulseWidth = zero ? 0f : 0.5f;
                                     if (zero) em.SynthRunning = Arg(args, "running=") == "1";
                                     return em;
                                 })
                    : AddEmitter(badSound, player.Position + new Vector3(1.5f, 0.6f, badDist),
                                 LabHearing.AudibleRange(ModelLibrary.Presets.Water("park_fountain").SourceLevelDb), 1.2f,
                                 em => { if (Arg(args, "cone=") != "ok") { em.ConeInsideAngle = 0f; em.ConeOutsideAngle = 0f; em.ConeOutsideVolume = 0f; } em.SynthRunning = Arg(args, "running=") != "0"; return Bare(em); });
                Pump(1.0);
                Record($"good + {bad} fault", 3.0);
                Remove(badId);
                Pump(2.0);
                Record("good after the fault", 2.0);
                Remove(good);
                Pump(1.5);
            }
            if (set is "parked-off")
            {
                // A car idling beside you, then switched off and left standing: the mix's mean (DC)
                // while it dies and after, against its own idle and against the street with no car.
                string preset = Arg(args, "cars=") ?? "i4_midsize";
                var v = MachineRegistry.VehicleFor(preset);
                Stand(new Vector3(0f, 0f, v.LengthMetres * 0.5f + 2f), MathF.PI);
                Record("street with no car", 2.0);
                int id = AddCarWithDefinition(preset, Vector3.Zero, Vector3.Zero, out var def);
                perFrame = _ => Move(id, Vector3.Zero, Quaternion.Identity, Vector3.Zero);
                Pump(5.0);
                Record($"parked {preset} idling", 3.0);
                def.SoundEmitter.SynthRunning = false;
                world.RegisterDefinition(def);
                Pump(0.25);
                Record($"parked {preset} switched off, dying", 3.0);
                Record($"parked {preset} switched off, standing", 8.0);
                perFrame = null;
                Remove(id);
                Pump(1.5);
                Record("street after the car", 2.0);
            }
            var measureSpots = new List<(string, float)>();
            foreach (var side in new[] { "front", "side", "rear" })
                foreach (var d in new[] { 1f, 2f, 5f, 10f })
                    measureSpots.Add((side, d));

            if (set is "measure" or "all")
            {
                foreach (var w in new[] { 2.2f, 4.5f, 7f }) Wind(w, 5.0);
                Footsteps(6.0);
                Speak(2f, 7.0);
                Steady("fountain park", "water:park_fountain", 5f, 0.6f, 5.0, 160f);
                Steady("ac_window", "machine:ac_window", 3f, 1.7f, 5.0, 90f);
                Door(2f, 5.0);
                foreach (var c in cars) IdleCar(c, measureSpots, 3.0);
                foreach (var c in cars)
                    foreach (var kmh in new[] { 30f, 50f })
                        PassBy(c, kmh, 7.5f, 10.0);
                PassBy("i4_economy", 30f, 3f, 10.0);
                PassBy("i4_economy", 50f, 3f, 10.0);
            }
            if (set is "road")
            {
                // One car on an empty road at the distances of a quiet street (the 2026-11-19 loudness question):
                // a residential street's 40 km/h limit, 10, 20 and 30 m off, the segments the figures are read from.
                foreach (var c in cars)
                    foreach (var lateral in new[] { 10f, 20f, 30f })
                        PassBy(c, 40f, lateral, 12.0);
            }
            if (set is "carvoice")
            {
                // A car cruising past, as published pass-by figures are taken (ISO 362: 7.5 m), and the
                // reference talker at a metre. The ear is where LocalPlayerState puts it.
                Speak(1f, 8.0);
                foreach (var c in cars)
                    foreach (var kmh in new[] { 40f, 50f })
                        foreach (var lateral in new[] { 7.5f, 10f })
                            PassBy(c, kmh, lateral, 12.0);
            }
            if (set is "law")
            {
                // The sources of docs/LOUDNESS_AT_THE_EAR.md, each alone, through the shipped law; LoudnessLaws.Render
                // then scales each stem by what another law would change (the mixer is linear below its ceiling).
                Speak(1f, 8.0);
                PassBy("i4_economy", 40f, 10f, 12.0);
                foreach (var d in new[] { 5f, 20f, 100f })
                {
                    Stand(new Vector3(-30f, 0f, 30f), 0f);
                    var at = player.Position + new Vector3(0f, 1.5f, d);
                    WorldAudioEvent Shot() => new()
                    {
                        SourceEntityId = -1, Label = "rifle", Seed = 5,
                        Sounds = new List<TransientSound> { new TransientSound
                        {
                            Character = SoundCharacter.Knock, Position = at, Hz = 300f, Noisiness = 1f,
                            LevelDb = Loudness.Rifle556Db, DecaySeconds = 0.35f,
                        } },
                    };
                    audio.WorldAudio.Receive(Shot(), provider.Clock.Now);
                    Pump(2.5);
                    bool fired = false; double s0 = clock.Elapsed.TotalSeconds;
                    perFrame = t => { if (!fired && t > s0 + 0.3) { fired = true; audio.WorldAudio.Receive(Shot(), provider.Clock.Now); } };
                    Record($"rifle {d:0}m", 4.0);
                    perFrame = null;
                    Pump(1.5);
                }
                foreach (var d in new[] { 20f, 400f })
                {
                    Stand(new Vector3(0f, 0f, -250f), 0f);
                    var at = new Vector3(0f, 0f, -250f + d);
                    int id = nextId++;
                    var prof = MachineRegistry.VehicleFor("police_interceptor");
                    var def = new EntityDefinition { EntityId = id, Type = EntityType.NPC, Moves = true, Transform = new Transform { Position = at, Rotation = Quaternion.Identity } };
                    def.SoundEmitter = new SoundEmitterComponent { IsSynth = true, SoundId = "engine:police_interceptor", Mode = PlaybackMode.LoopOne, Volume = 1f, MinDistance = 3f, Range = 3000f };
                    world.RegisterDefinition(def);
                    byte sig = VehicleSignalBits.Encode(false, false, true, SirenMode.Wail);
                    perFrame = _ => world.SyncState(new[] { new EntityState { EntityId = id, Transform = QuantizedTransform.FromTransform(new Transform { Position = at, Rotation = Quaternion.Identity }), LinearVelocity = Vector3.Zero, Signals = sig } });
                    Pump(4.0);
                    Record($"siren {d:0}m", 10.0);
                    perFrame = null;
                    Remove(id);
                    Pump(1.5);
                }
            }
            if (set is "render" or "all")
            {
                foreach (var c in cars)
                {
                    IdleCar(c, new[] { ("front", 2f), ("rear", 2f) }, 12.0);
                    PassBy(c, 10f, 2f, 16.0);
                }
            }
            if (set is "ear")
            {
                // The sources whose balance Cody approved by ear, for the ear model's before/after
                // (docs/EAR_MODEL.md): run once with ear=off and once with ear=on.
                Speak(2f, 7.0);
                Footsteps(6.0);
                Steady("fountain park", "water:park_fountain", 5f, 0.6f, 6.0, 160f);
                Steady("ac_window", "machine:ac_window", 3f, 1.7f, 6.0, 90f);
                Door(2f, 5.0);
                foreach (var c in cars) IdleCar(c, new[] { ("front", 2f), ("rear", 2f) }, 6.0);
                foreach (var c in cars) PassBy(c, 30f, 7.5f, 10.0);
                ThunderAt(3000f, 24.0);
                RainAt(Rainfall.ModerateRate, "moderate", 8.0);
                Wind(4.5f, 6.0);
            }
            if (set is "wind")
                foreach (var w in new[] { 2.2f, 4.5f, 7f }) Wind(w, 14.0);
            if (set is "engine-cpu")
            {
                // The engine CPU levers of 2026-10-09 (inbox/engine-cpu-2026-10-09): near voices alone,
                // then far ones under a car idling 12 m away, as a street has.
                IdleCar("pickup_v8", new[] { ("rear", 3f) }, 8.0);
                PassBy("i4_midsize", 50f, 3f, 10.0);
                Idle("i4_midsize", new Vector3(7f, 0f, 90f + 10f));
                PassBy("pickup_v8", 50f, 90f, 14.0);
                Unidle();
                // From about 300 m to 3 m and away again: the far voice handing over to the near one.
                Idle("i4_midsize", new Vector3(7f, 0f, 3f + 10f));
                PassBy("pickup_v8", 50f, 3f, 44.0);
                PassBy("transit_bus", 40f, 3f, 44.0);
                Unidle();
                // A bus idling 60 m down the street at a stop, the near car idling 12 m away.
                Stand(new Vector3(60f, 0f, -60f), 0f);
                Idle("i4_midsize", new Vector3(60f + 7f, 0f, -60f + 10f));
                {
                    var bus = new Vector3(60f - 20f, 0f, -60f + 56f);
                    int busId = AddCar("transit_bus", bus, Vector3.Zero);
                    perFrame = _ => Move(busId, bus, Quaternion.Identity, Vector3.Zero);
                    Pump(4.0);
                    Record("idle transit_bus 60m", 16.0);
                    perFrame = null;
                    Remove(busId);
                }
                Unidle();
                Steady("mower_push", "machine:mower_push", 5f, 0.4f, 8.0, LabHearing.AudibleRange(ModelLibrary.Presets.SmallMachine("mower_push").SourceLevelDb));
                Stand(new Vector3(-30f, 0f, -30f), 0f);
                Idle("i4_midsize", new Vector3(-30f + 7f, 0f, -30f - 10f));
                Steady("mower_push", "machine:mower_push", 35f, 0.4f, 10.0, LabHearing.AudibleRange(ModelLibrary.Presets.SmallMachine("mower_push").SourceLevelDb));
                Unidle();
            }
            if (set is "mowers")
            {
                // A push mower standing alone at 5 m; then one 30 m away in a garden while a pickup idles
                // 4 m from you (the mower runs reduced under it). A second mower of the same kind nearer you
                // would lend it its voice instead (ChooseLiveEngines), at no cost at all.
                float range = LabHearing.AudibleRange(ModelLibrary.Presets.SmallMachine("mower_push").SourceLevelDb);
                Steady("mower_push", "machine:mower_push", 5f, 0.4f, 12.0, range);
                Stand(new Vector3(-30f, 0f, -30f), 0f);
                Idle("pickup_v8", new Vector3(-30f + 3f, 0f, -30f - 2.5f));
                Steady("mower_push", "machine:mower_push", 30f, 0.4f, 14.0, range);
                Unidle();
            }
            if (set is "engine-solo")
            {
                // Each machine alone, close: with OPENFPS_ENGINE_DETAIL=always it plays at reduced detail
                // where the game would never put it, to hear what the reduction does on its own.
                IdleCar("pickup_v8", new[] { ("rear", 3f) }, 8.0);
                PassBy("pickup_v8", 50f, 3f, 14.0);
                PassBy("pickup_v8", 50f, 90f, 14.0);
                PassBy("transit_bus", 40f, 3f, 14.0);
                IdleCar("transit_bus", new[] { ("rear", 6f) }, 12.0);
                Steady("mower_push", "machine:mower_push", 5f, 0.4f, 8.0, LabHearing.AudibleRange(ModelLibrary.Presets.SmallMachine("mower_push").SourceLevelDb));
            }
            if (set is "compare")
            {
                Footsteps(6.0);
                Speak(2f, 7.0);
                Steady("fountain park", "water:park_fountain", 5f, 0.6f, 6.0, 160f);
                IdleCar(cars[0], new[] { ("rear", 2f), ("front", 2f) }, 6.0);
            }
            Record("silence end", 1.0);
        }
        finally
        {
            facade.Dispose();
        }

        var sb = new StringBuilder("name,start,seconds\n");
        foreach (var s in segments) sb.Append(CultureInfo.InvariantCulture, $"{s.Name},{s.Start:F3},{s.Seconds:F3}\n");
        File.WriteAllText(Path.Combine(outDir, "segments.csv"), sb.ToString());
        Console.WriteLine($"Wrote {wav} and segments.csv ({segments.Count} segments); compression {LabHearing.Compression:F2}");
        if (set == "law")
            LoudnessLaws.Render(wav, segments.Select(x => (x.Name, x.Start, x.Seconds)).ToList(), Arg(args, "inbox=") ?? Path.Combine(outDir, "law"));
        if (set == "carvoice" || Arg(args, "spl=") == "1")
            SplReport(wav, segments.Select(x => (x.Name, x.Start, x.Seconds)).ToList(), LabHearing.PlaybackFullScaleDb);
        return 0;
    }

    /// <summary>
    /// Each segment of the capture as a sound level meter reads it: LAFmax (A-weighted, fast 125 ms) and LAeq, from
    /// the mean power of the two ears, in dBFS and in dB SPL (dBFS plus the playback's full scale), and the
    /// active level, the Leq over the fast frames within 25 dB of the maximum (a talker's pauses left out, as
    /// ITU-T P.56 does). A pass-by figure published in dB(A) is the LAFmax; a talker's is the active level.
    /// </summary>
    private static void SplReport(string wavPath, List<(string Name, double Start, double Seconds)> segs, float fullScaleDb)
    {
        var bytes = File.ReadAllBytes(wavPath);
        int pos = 12, ch = 2, rate = 48000, bits = 16, fmtTag = 1, dataAt = -1, dataLen = 0;
        while (pos + 8 <= bytes.Length)
        {
            string id = Encoding.ASCII.GetString(bytes, pos, 4); int len = BitConverter.ToInt32(bytes, pos + 4);
            if (id == "fmt ") { fmtTag = BitConverter.ToInt16(bytes, pos + 8); ch = BitConverter.ToInt16(bytes, pos + 10); rate = BitConverter.ToInt32(bytes, pos + 12); bits = BitConverter.ToInt16(bytes, pos + 22); }
            if (id == "data") { dataAt = pos + 8; dataLen = Math.Min(len, bytes.Length - dataAt); break; }
            pos += 8 + len + (len & 1);
        }
        if (dataAt < 0) { Console.WriteLine("SPL report: no data chunk"); return; }
        int frames = dataLen / (ch * bits / 8);
        double Sample(int f, int c)
        {
            int o = dataAt + (f * ch + c) * (bits / 8);
            return bits == 16 ? BitConverter.ToInt16(bytes, o) / 32768.0 : fmtTag == 3 ? BitConverter.ToSingle(bytes, o) : BitConverter.ToInt32(bytes, o) / 2147483648.0;
        }
        var aw = Enumerable.Range(0, ch).Select(_ => new AWeight(rate)).ToArray();
        var pa = new double[frames];
        for (int f = 0; f < frames; f++)
        {
            double e = 0;
            for (int c = 0; c < ch; c++) { double y = aw[c].Step(Sample(f, c)); e += y * y; }
            pa[f] = e / ch;
        }
        double alpha = 1 - Math.Exp(-1.0 / (0.125 * rate)), env = 0;
        var fast = new double[frames];
        for (int f = 0; f < frames; f++) { env += alpha * (pa[f] - env); fast[f] = env; }
        double Db(double p) => 10 * Math.Log10(p + 1e-30);
        Console.WriteLine($"\nSPL report: playback full scale {fullScaleDb:F2} dB SPL (mean-square: a buffer at 0 dBFS RMS is that level); mean power of the two ears");
        Console.WriteLine($"{"segment",-42} {"LAFmax",7} {"LAeq",6} {"active",7}   dB SPL: {"LAFmax",7} {"LAeq",6} {"active",7}");
        foreach (var (name, start, seconds) in segs)
        {
            int a = (int)(start * rate), b = Math.Min(frames, (int)((start + seconds) * rate));
            if (b - a < rate / 2) continue;
            double max = 0, sum = 0;
            for (int f = a + rate / 8; f < b; f++) max = Math.Max(max, fast[f]);
            for (int f = a; f < b; f++) sum += pa[f];
            double eq = sum / (b - a), actSum = 0; int actN = 0;
            for (int f = a + rate / 8; f < b; f++) if (fast[f] > max * 0.00316) { actSum += pa[f]; actN++; }
            double act = actN > 0 ? actSum / actN : 0;
            Console.WriteLine($"{name,-42} {Db(max),7:F1} {Db(eq),6:F1} {Db(act),7:F1}   {"",8}{Db(max) + fullScaleDb,7:F1} {Db(eq) + fullScaleDb,6:F1} {Db(act) + fullScaleDb,7:F1}");
        }
    }

    /// <summary>
    /// --game-levels spectra [preset ...]: how much of an engine's sound is low bass, idling and at
    /// full load. The voice alone in pascals (no lift, no law), heard 7.5 m to the side: unweighted
    /// and A-weighted, the idle (last 3 s of 8) and the loudest second of a pull from rest with the
    /// throttle open. The idle lift and the loudness law both work on the unweighted level; this is
    /// what that leaves out.
    /// </summary>
    public static int Spectra(string[] names)
    {
        const int rate = OpenFPS.Audio.Fmod.MixerQuality.DefaultRate, block = 512;   // the rate the game runs it at
        if (names.Length == 0) names = new[] { "i4_economy", "i4_midsize", "police_interceptor", "v8_mild", "diesel_i4" };
        Console.WriteLine($"{"preset",-20} {"declared",8} {"idle Z",7} {"idle A",7} {"Z-A",5} {"load Z",7} {"load A",7} {"Z-A",5}");
        foreach (var n in names)
        {
            var v = MachineRegistry.VehicleFor(n);
            var voice = new EngineVoiceState(v, rate, 11) { Hearing = LabHearing, TargetSpeed = 0f, CompensateLevel = false };
            voice.PlaceAtSpeed(0f);
            voice.Revive();
            voice.SetListener(new Vector3(7.5f, 1.2f, 0f) - v.ExhaustSlot);
            var aw = new AWeight(rate);
            var buf = new float[block];
            var z = new List<double>(); var a = new List<double>();
            double ez = 0, ea = 0; int cnt = 0;
            for (int b = 0; b < rate * 26 / block; b++)
            {
                if (b == rate * 8 / block) voice.TargetSpeed = 40f;
                voice.Produce(); voice.Consume(buf);
                foreach (var y in buf)
                {
                    double p = y * voice.PascalsAtFullScale;
                    ez += p * p; double q = aw.Step(p); ea += q * q; cnt++;
                    if (cnt == rate) { z.Add(10 * Math.Log10(ez / cnt / 4e-10)); a.Add(10 * Math.Log10(ea / cnt / 4e-10)); ez = ea = 0; cnt = 0; }
                }
            }
            double Pow(IEnumerable<double> d) => 10 * Math.Log10(d.Average(x => Math.Pow(10, x / 10)));
            double idleZ = Pow(z.Skip(5).Take(3)), idleA = Pow(a.Skip(5).Take(3));
            int loud = Enumerable.Range(8, z.Count - 8).OrderByDescending(i => z[i]).First();
            Console.WriteLine($"{n,-20} {v.SourceLevelDb,8:F1} {idleZ,7:F1} {idleA,7:F1} {idleZ - idleA,5:F1} {z[loud],7:F1} {a[loud],7:F1} {z[loud] - a[loud],5:F1}");
        }
        Console.WriteLine("dB SPL at 7.5 m to the side; 'load' is the loudest second of a pull from rest.");
        return 0;
    }

    /// <summary>IEC 61672 A-weighting as four cascaded sections (bilinear, prewarped poles), at 44.1 or 48 kHz.</summary>
    private sealed class AWeight
    {
        private readonly (double b0, double b1, double b2, double a1, double a2)[] _s;
        private readonly double[] _z1;
        private readonly double _gain;
        public AWeight(int rate)
        {
            double T = 1.0 / rate;
            double W(double f) => 2.0 / T * Math.Tan(Math.PI * f * T);
            double f1 = W(20.598997), f2 = W(107.65265), f3 = W(737.86223), f4 = W(12194.217);
            // s^4 / ((s+f1)^2 (s+f2)(s+f3)(s+f4)^2): two high-passes at f1, a high-pass pair at f2,f3,
            // two low-passes at f4; each first-order section by the bilinear transform.
            var list = new List<(double, double, double, double, double)>();
            void HighPass(double w) { double k = 2.0 / T; double a0 = k + w; list.Add((k / a0, -k / a0, 0, (w - k) / a0, 0)); }
            void LowPass(double w) { double k = 2.0 / T; double a0 = k + w; list.Add((w / a0, w / a0, 0, (w - k) / a0, 0)); }
            HighPass(f1); HighPass(f1); HighPass(f2); HighPass(f3); LowPass(f4); LowPass(f4);
            _s = list.ToArray(); _z1 = new double[_s.Length];
            // Normalise to 0 dB at 1 kHz.
            double g = 1;
            foreach (var (b0, b1, _, a1, _) in _s)
            {
                var zz = System.Numerics.Complex.FromPolarCoordinates(1, -2 * Math.PI * 1000.0 / rate);
                g *= ((b0 + b1 * zz) / (1 + a1 * zz)).Magnitude;
            }
            _gain = 1 / g;
        }
        public double Step(double x)
        {
            x *= _gain;
            for (int i = 0; i < _s.Length; i++)
            {
                var (b0, b1, _, a1, _) = _s[i];
                double y = b0 * x + _z1[i];
                _z1[i] = b1 * x - a1 * y;
                x = y;
            }
            return x;
        }
    }

    /// <summary>calm=SPEED,TURBULENCE: the air for every scene but the wind's own (default still air).</summary>
    private static WindWeather Calm = WindWeather.Steady(0f, 250f, 0f);

    private static string? Arg(string[] args, string key) => args.FirstOrDefault(x => x.StartsWith(key, StringComparison.Ordinal))?[key.Length..];
}
