using System.Numerics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.Fmod;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Acoustics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;

namespace OpenFPS.Tests;

/// <summary>
/// A mixer with nothing behind it that keeps every emitter it was asked to play, whole, and every
/// buffer it was handed to register. It can be told to refuse one sound, as a mixer that has run out
/// of memory would.
/// </summary>
internal sealed class EmitterRecordingProvider : IAudioProvider
{
    public readonly List<SpatialEmitter> Played = new();
    public readonly Dictionary<string, byte[]> Registered = new();
    public int Registrations;
    public string? Refuse;
    public readonly HashSet<int> Live = new();

    public bool Initialize() => true;
    public void Update() { }
    public void UpdateListener(Vector3 p, Quaternion r, Vector3 v, int region) { }
    public void UpdateShelter(float f) { }
    public void UpdateBoundaries(ReadOnlySpan<BoundaryProbe> probes) { }
    public void SetAcousticMap(AcousticMap map) { }
    public void PlaySpatialSound(SpatialEmitter e) { Played.Add(e); Live.Add(e.EntityId); }
    public void UpdateSpatialAttributes(SpatialEmitter e) { }
    public void SetAcousticPath(int id, AcousticPathData p) { }
    public void SetSimulatedReverbDecay(float ms, float enclosure, float hf, float lf) { }
    public void SetAirTemperature(float c) { }
    public float MixerLoad => 0f;
    public void ReviveEngine(int id) { }
    public bool FadeOutEngine(int id) => true;
    public int SpatialVoicesFree => 96;
    public bool FadeOutVoice(int id) => true;
    public void CancelVoiceFade(int id) { }
    public void StopSound(int id) => Live.Remove(id);
    /// <summary>Every one-shot here is over by the next frame.</summary>
    public bool IsPlaying(int id) => false;
    public Vector3 GetSoundPosition(int id) => Vector3.Zero;
    public IEnumerable<int> GetActiveSpatialSoundIds() => new List<int>(Live);
    public void Preload(string id) { }
    public bool RegisterSynthesisedSound(string soundId, byte[] pcm16Mono, int sampleRate)
    {
        Registrations++;
        if (soundId == Refuse) return false;
        Registered[soundId] = pcm16Mono;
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

    public static float[] Decode(byte[] pcm16)
    {
        var x = new float[pcm16.Length / 2];
        for (int i = 0; i < x.Length; i++) x[i] = (short)(pcm16[2 * i] | (pcm16[2 * i + 1] << 8)) / 32767f;
        return x;
    }
}

/// <summary>
/// The client's own beacons, held to the edges Stryker found untested (2026-09-24): which things blip
/// and when, the sounds themselves, what reaches the mixer, the /beacons command's words, and the
/// player's switches surviving a restart.
/// </summary>
public class BeaconAidsMutationTests
{
    private static EntitySnapshot Thing(int id, Vector3 at, Vector3 size, string category = "", string material = "Concrete",
                                        Quaternion? rotation = null)
        => new()
        {
            Id = id,
            Definition = new EntityDefinition
            {
                EntityId = id,
                Type = EntityType.StaticObject,
                Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = true },
                Material = new MaterialComponent { Material = material, Variant = "0" },
                Identity = new IdentityComponent { BeaconCategory = category },
            },
            Transform = new Transform { Position = at, Rotation = rotation ?? Quaternion.Identity, Scale = Vector3.One },
        };

    private static readonly Vector3 DoorSize = new(1f, 2f, 0.1f);

    /// <summary>A world of things that move: no static grid, so everything is found through the
    /// dynamic list, in the order given.</summary>
    private static WorldSnapshot Moving(params EntitySnapshot[] things)
    {
        var w = new WorldSnapshot();
        foreach (var t in things) { w.Entities[t.Id] = t; w.DynamicEntities.Add(t); }
        return w;
    }

    /// <summary>A world of fixed things, all in a static grid.</summary>
    private static WorldSnapshot Fixed(params EntitySnapshot[] things)
    {
        var w = new WorldSnapshot { StaticGrid = new SpatialGrid<int>(8f) };
        foreach (var t in things)
        {
            w.Entities[t.Id] = t;
            w.StaticGrid.AddOverlapping(t.Transform.Position, t.Definition.Collider.Size, t.Transform.Rotation, t.Id, true);
        }
        return w;
    }

    private sealed class Rig
    {
        public readonly EmitterRecordingProvider Mixer = new();
        public readonly AudioEngineFacade Audio;
        public readonly BeaconAids Aids;
        public Rig(BeaconPreferences? prefs = null, SpatialAcoustics? acoustics = null)
        {
            Audio = new AudioEngineFacade(Mixer);
            Audio.InitializeSteppedByHand();
            Aids = new BeaconAids(Audio, prefs ?? BeaconPreferences.InMemory(), acoustics);
        }

        /// <summary>One frame at <paramref name="now"/>; returns what reached the mixer.</summary>
        public List<SpatialEmitter> Step(WorldSnapshot world, Vector3 ear, double now)
        {
            int before = Mixer.Played.Count;
            Audio.UpdateListener(ear, Quaternion.Identity, Vector3.Zero, -1);
            Aids.Update(world, ear, now);
            for (int k = 0; k < 3; k++) Audio.StepByHand();
            return Mixer.Played.Skip(before).ToList();
        }

        /// <summary>Frames every 0.1 s over a stretch; returns every blip.</summary>
        public List<SpatialEmitter> Run(WorldSnapshot world, Vector3 ear, double from, double seconds)
        {
            var all = new List<SpatialEmitter>();
            for (int i = 0; i * 0.1 < seconds; i++) all.AddRange(Step(world, ear, from + i * 0.1));
            return all;
        }
    }

    private static readonly Vector3 Ear = new(0f, 1.6f, 0f);

    /// <summary>Blipped from this thing: at it, or for a door on its face at face height (in plan within
    /// its half-thickness and a little of where it stands).</summary>
    private static bool From(SpatialEmitter e, Vector3 at)
        => Vector3.Distance(e.Position, at) < 1e-3f
        || Vector2.Distance(new Vector2(e.Position.X, e.Position.Z), new Vector2(at.X, at.Z)) < 0.3f;

    // ── When ────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// A beacon found for the first time does not blip on the spot: it starts on a beat of its own,
    /// a sixteenth of the period for each step of its id, and then blips once every 1.6 seconds.
    /// </summary>
    [Fact]
    public void EachBeaconBlipsOnItsOwnBeatEveryPeriod()
    {
        var door = new Vector3(3f, 1f, 0f);
        var world = Moving(Thing(8, door, DoorSize, Beacons.Door));   // 8 of 16: half a period late
        var rig = new Rig();

        const double t0 = 10.0, period = 1.6;
        double first = t0 + 8 / 16.0 * period;
        Assert.Empty(rig.Step(world, Ear, t0));
        Assert.Empty(rig.Step(world, Ear, t0 + 0.4));
        Assert.Empty(rig.Step(world, Ear, first - 0.01));
        Assert.Single(rig.Step(world, Ear, first));                    // exactly on the beat
        Assert.Empty(rig.Step(world, Ear, first + 0.1));
        Assert.Empty(rig.Step(world, Ear, first + period - 0.01));
        Assert.Single(rig.Step(world, Ear, first + period));
        Assert.Empty(rig.Step(world, Ear, first + period + 0.05));
    }

    /// <summary>Even a beacon whose beat falls right now waits for the next frame: the frame that
    /// finds it only sets its beat.</summary>
    [Fact]
    public void TheFrameThatFindsABeaconOnlySetsItsBeat()
    {
        var world = Moving(Thing(32, new Vector3(3f, 1f, 0f), DoorSize, Beacons.Door));   // 32 of 16: on the beat
        var rig = new Rig();
        Assert.Empty(rig.Step(world, Ear, 10.0));
        Assert.Single(rig.Step(world, Ear, 10.1));
    }

    // ── Which ───────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Only the nearest three doors are heard, nearest first however the world lists them — and
    /// things that move, which are not in the static grid, are found as well.
    /// </summary>
    [Fact]
    public void OnlyTheNearestThreeDoorsAreHeard()
    {
        var at = new[] { new Vector3(8f, 1f, 0f), new Vector3(6f, 1f, 0f), new Vector3(4f, 1f, 0f), new Vector3(2f, 1f, 0f) };
        var world = Moving(at.Select((p, i) => Thing(100 + i, p, DoorSize, Beacons.Door)).ToArray());
        var blips = new Rig().Run(world, Ear, 10, 6);
        Assert.DoesNotContain(blips, e => From(e, at[0]));
        for (int i = 1; i < 4; i++) Assert.Contains(blips, e => From(e, at[i]));
    }

    /// <summary>A door is heard out to 12 m, and not past it; a vehicle out to 25 m.</summary>
    [Fact]
    public void EachKindIsHeardOutToItsOwnRange()
    {
        var inside = new Vector3(11.9f, 1.6f, 0f);
        var edge = new Vector3(0f, 1.6f, 12f);
        var beyond = new Vector3(-12.5f, 1.6f, 0f);
        var car = new Vector3(0f, 1.6f, -24f);
        var farCar = new Vector3(18f, 1.6f, -18f);   // 25.5 m
        var world = Moving(Thing(1, inside, DoorSize, Beacons.Door), Thing(2, edge, DoorSize, Beacons.Door),
                           Thing(3, beyond, DoorSize, Beacons.Door), Thing(4, car, new Vector3(1.8f, 1.5f, 4.5f), Beacons.Vehicle),
                           Thing(5, farCar, new Vector3(1.8f, 1.5f, 4.5f), Beacons.Vehicle));
        var blips = new Rig().Run(world, Ear, 10, 6);
        Assert.Contains(blips, e => From(e, inside));
        Assert.Contains(blips, e => From(e, edge));
        Assert.DoesNotContain(blips, e => From(e, beyond));
        // A vehicle's blip hangs off its body on your side, up to half its length from its middle.
        bool FromCar(SpatialEmitter e, Vector3 at) => e.SoundId == "SYNTH/beacon_vehicle_hum"
            && Vector2.Distance(new Vector2(e.Position.X, e.Position.Z), new Vector2(at.X, at.Z)) < 2.6f;
        Assert.Contains(blips, e => FromCar(e, car));
        Assert.DoesNotContain(blips, e => FromCar(e, farCar));
    }

    /// <summary>
    /// A vehicle's blip sounds from the side of its body nearest you, just off it and no higher than
    /// its roof — wherever round it you stand, so its own panels never stand between you and it.
    /// </summary>
    [Fact]
    public void AVehicleBlipsFromTheSideOfItsBodyTowardYou()
    {
        var size = new Vector3(1.8f, 1.4f, 4.4f);
        var turned = Quaternion.CreateFromYawPitchRoll(MathF.PI / 2f, 0f, 0f);   // long side along x
        var world = Moving(Thing(1, new Vector3(0f, 0f, 0f), size, Beacons.Vehicle, rotation: turned));
        void Expect(Vector3 ear, Vector3 want)
        {
            Assert.True(BeaconAids.TryVehicleSide(world, 1, ear, out var side));
            Assert.True(Vector3.Distance(side, want) < 1e-3f, $"from {ear}: {side}, wanted {want}");
        }
        Expect(new Vector3(0f, 1.6f, 5f), new Vector3(0f, 1.3f, 1.2f));      // beside it: off its flank, below its roof
        Expect(new Vector3(0f, 1.6f, -5f), new Vector3(0f, 1.3f, -1.2f));    // the other side
        Expect(new Vector3(9f, 1.6f, 0f), new Vector3(2.5f, 1.3f, 0f));      // off its end
        Expect(new Vector3(9f, 1.6f, 9f), new Vector3(2.5f, 1.3f, 1.2f));    // off a corner
        Expect(new Vector3(0f, 0.2f, 5f), new Vector3(0f, 0.5f, 1.2f));      // never lower than its sills
        Expect(new Vector3(0f, 0.9f, 1.05f), new Vector3(0f, 0.9f, 1.05f));  // close enough to touch: right there
        // Sitting in it: no side to be on, and not a vehicle to be found.
        Assert.False(BeaconAids.TryVehicleSide(world, 1, new Vector3(0.5f, 1.1f, 0.3f), out _));
        Assert.False(BeaconAids.Inside(world.Entities[1], new Vector3(0f, 1.6f, 5f)));
        Assert.True(BeaconAids.Inside(world.Entities[1], new Vector3(0.5f, 1.1f, 0.3f)));
        // A door is not a vehicle.
        var doors = Moving(Thing(2, new Vector3(3f, 1f, 0f), DoorSize, Beacons.Door));
        Assert.False(BeaconAids.TryVehicleSide(doors, 2, Ear, out _));
    }

    /// <summary>A thing in the static grid and among the moving things is one beacon, not two of the three places.</summary>
    [Fact]
    public void AThingFoundTwiceIsOneBeacon()
    {
        var near = Thing(5, new Vector3(1f, 1f, 0f), DoorSize, Beacons.Door);
        var others = new[] { Thing(6, new Vector3(3f, 1f, 0f), DoorSize, Beacons.Door),
                             Thing(7, new Vector3(5f, 1f, 0f), DoorSize, Beacons.Door) };
        var world = Fixed(new[] { near }.Concat(others).ToArray());
        world.DynamicEntities.Add(near);
        var blips = new Rig().Run(world, Ear, 10, 6);
        Assert.Contains(blips, e => From(e, others[1].Transform.Position));
    }

    /// <summary>A category switched off is not heard; the others carry on.</summary>
    [Fact]
    public void ACategorySwitchedOffIsNotHeard()
    {
        var prefs = BeaconPreferences.InMemory();
        prefs.Set(Beacons.Door, false);
        var door = new Vector3(3f, 1f, 0f);
        var item = new Vector3(-3f, 1f, 0f);
        var world = Moving(Thing(1, door, DoorSize, Beacons.Door), Thing(2, item, new Vector3(0.3f, 0.3f, 0.3f), Beacons.Item));
        var blips = new Rig(prefs).Run(world, Ear, 10, 6);
        Assert.DoesNotContain(blips, e => From(e, door));
        Assert.Contains(blips, e => From(e, item));
    }

    // ── What reaches the mixer ──────────────────────────────────────────────────────────────

    /// <summary>
    /// A blip is a one-off sound in the world, with reverb; with no acoustics to ask it goes straight
    /// from the thing, at its real distance, unblocked, in no particular region.
    /// </summary>
    [Fact]
    public void ABlipIsAOneOffInTheWorld()
    {
        var door = new Vector3(3f, 1f, 4f);
        var blips = new Rig().Run(Moving(Thing(1, door, DoorSize, Beacons.Door)), Ear, 10, 4);
        Assert.NotEmpty(blips);
        foreach (var e in blips)
        {
            Assert.True(e.IsEvent);
            Assert.Equal(PlaybackMode.Single, e.Mode);
            Assert.Equal("SYNTH/beacon_door_chime", e.SoundId);
            // A door's blip hangs on its face toward you at face height (Cody, 2026-10-02).
            Assert.True(From(e, door), $"blipped from {e.ApparentPosition}");
            Assert.Equal(e.Position, e.ApparentPosition);
            Assert.Equal(Vector3.Distance(Ear, e.Position), e.EffectiveDistance, 4);
            Assert.Equal(0f, e.Occlusion);
            Assert.Equal(1f, e.ApertureFactor);
            Assert.Equal(0f, e.TransmissionBleed);
            Assert.Equal(-1, e.TargetRegionId);
        }
    }

    /// <summary>
    /// Every blip is a voice of its own (P3d): no pool of 24 taken in turn, so a blip never cuts off one still
    /// sounding, and its id is the allocator's, never an entity's.
    /// </summary>
    [Fact]
    public void EveryBlipIsAVoiceOfItsOwn()
    {
        var world = Moving(Thing(1, new Vector3(2f, 1f, 0f), DoorSize, Beacons.Door),
                           Thing(2, new Vector3(-2f, 1f, 0f), DoorSize, Beacons.Door),
                           Thing(3, new Vector3(0f, 1f, 2f), DoorSize, Beacons.Door));
        var ids = new Rig().Run(world, Ear, 10, 30).Select(e => e.EntityId).ToList();
        Assert.True(ids.Count > 48, $"only {ids.Count} blips");
        Assert.True(ids.Distinct().Count() > 24, $"{ids.Distinct().Count()} voices for {ids.Count} blips");
        Assert.All(ids, id => Assert.True(id <= VoiceRegistry.FirstId, $"blip under {id}"));
    }

    /// <summary>
    /// The five sounds are made once, not every frame; if the mixer refuses one, no beacon is heard and
    /// they are offered again on a later frame.
    /// </summary>
    [Fact]
    public void TheSoundsAreMadeOnceAndAskedForAgainIfRefused()
    {
        var world = Moving(Thing(1, new Vector3(2f, 1f, 0f), DoorSize, Beacons.Door));
        var rig = new Rig();
        rig.Mixer.Refuse = "SYNTH/beacon_item_ring";
        Assert.Empty(rig.Run(world, Ear, 10, 4));
        Assert.True(rig.Mixer.Registrations > 3, "a refused sound was never asked for again");

        rig.Mixer.Refuse = null;
        Assert.NotEmpty(rig.Run(world, Ear, 14, 4));
        int made = rig.Mixer.Registrations;
        rig.Run(world, Ear, 18, 4);
        Assert.Equal(made, rig.Mixer.Registrations);

        var fresh = new Rig();
        fresh.Run(world, Ear, 10, 4);
        Assert.Equal(6, fresh.Mixer.Registrations);     // door, item (nature shares it), vehicle, stairs, player, teammate
    }

    // ── Through walls, and round corners ────────────────────────────────────────────────────

    /// <summary>
    /// A door in a wall seen from one side: the line to its middle clips the wall, so the path model
    /// calls it over half blocked, but its face is in view and it blips. The posts block any sight line
    /// not started just off the face. Built with the door's thin side along each axis.
    /// </summary>
    [Theory]
    [InlineData('z')]
    [InlineData('x')]
    [InlineData('y')]
    public void ADoorWhoseFaceIsInViewReachesYou(char thin)
    {
        Func<Vector3, Vector3> P = thin switch
        {
            'x' => v => new Vector3(v.Z, v.Y, v.X),
            'y' => v => new Vector3(v.X, v.Z, v.Y),
            _ => v => v,
        };
        var things = new List<EntitySnapshot>
        {
            Thing(1, P(new Vector3(-2.75f, 1.5f, 0f)), P(new Vector3(4.5f, 3f, 0.4f))),     // the wall either side
            Thing(2, P(new Vector3(2.75f, 1.5f, 0f)), P(new Vector3(4.5f, 3f, 0.4f))),
            Thing(10, P(new Vector3(0f, 1f, 0f)), P(DoorSize), Beacons.Door, "Wood"),
        };
        foreach (float d in new[] { 0.85f, 1.35f, 2.5f })   // posts out from the face
            things.Add(Thing(20 + things.Count, P(new Vector3(0f, 1.5f, d)), P(new Vector3(0.2f, 3f, 0.2f))));
        // A wall 3 cm past where the sight line would end at the ear.
        things.Add(Thing(40, P(new Vector3(4.53f, 1.5f, 1f)), P(new Vector3(1f, 3f, 4f))));
        var world = Fixed(things.ToArray());
        var acoustics = new SpatialAcoustics();
        var aids = new BeaconAids(new AudioEngineFacade(new EmitterRecordingProvider()), BeaconPreferences.InMemory(), acoustics);

        var door = P(new Vector3(0f, 1f, 0f));
        foreach (var ear in new[] { P(new Vector3(4f, 1f, 1f)), P(new Vector3(3.9f, 1f, 0.8f)) })
        {
            Assert.True(acoustics.CalculateAcousticPath(world, 10, ear, door).Occlusion > 0.5f, "not half blocked, so sight is never asked");
            Assert.True(aids.Reaches(world, 10, ear, door, out var path));
            Assert.NotNull(path);
        }
    }

    /// <summary>
    /// Picked out with comma or period, a door behind a wall is not blipped and the tracker is told so, to say "behind a
    /// wall" (Cody, 2026-10-10: in a barn, the house's front door "right in front, 18 metres", and nothing heard).
    /// </summary>
    [Fact]
    public void APingThroughAWallSaysItWasNotHeard()
    {
        var wall = Thing(1, new Vector3(0f, 5f, 5f), new Vector3(200f, 10f, 0.3f));
        var door = Thing(10, new Vector3(0f, 1f, 10f), DoorSize, Beacons.Door, "Wood");
        var open = Thing(11, new Vector3(3f, 1f, -4f), DoorSize, Beacons.Door, "Wood");
        var acoustics = new SpatialAcoustics();
        var ear = new Vector3(0f, 1.6f, 0f);
        var world = Fixed(wall, door, open);
        var mixer = new EmitterRecordingProvider();
        var audio = new AudioEngineFacade(mixer);
        audio.InitializeSteppedByHand();
        var aids = new BeaconAids(audio, BeaconPreferences.InMemory(), acoustics);
        Assert.False(aids.Ping(world, 10, TrackCategory.Doors, ear));
        Assert.True(aids.Ping(world, 11, TrackCategory.Doors, ear));
        Assert.Equal("Front door, right in front, 18 metres, behind a wall.",
                     OpenFPS.Client.Core.Session.ClientGameSession.BehindAWall("Front door, right in front, 18 metres."));
    }

    /// <summary>
    /// A door behind a wall, whose face you cannot see, does not reach you — and nor does a beacon
    /// the world has no fixed record of, since there is no face to look for.
    /// </summary>
    [Fact]
    public void ADoorBehindAWallDoesNotReachYou()
    {
        var wall = Thing(1, new Vector3(0f, 5f, 5f), new Vector3(200f, 10f, 0.3f));
        var door = Thing(10, new Vector3(0f, 1f, 10f), DoorSize, Beacons.Door, "Wood");
        var acoustics = new SpatialAcoustics();
        var ear = new Vector3(0f, 1.6f, 0f);

        var world = Fixed(wall, door);
        var aids = new BeaconAids(new AudioEngineFacade(new EmitterRecordingProvider()), BeaconPreferences.InMemory(), acoustics);
        Assert.True(acoustics.CalculateAcousticPath(world, 10, ear, door.Transform.Position).Occlusion > 0.5f);
        Assert.False(aids.Reaches(world, 10, ear, door.Transform.Position, out _));

        // A moving thing behind the same wall, known only among the moving things.
        var moving = Fixed(wall);
        moving.DynamicEntities.Add(door);
        var rig = new Rig(acoustics: acoustics);
        Assert.Empty(rig.Run(moving, ear, 10, 4));
    }

    /// <summary>A blip that reaches you partly blocked carries the path's occlusion and bleed to the mixer.</summary>
    [Fact]
    public void ABlipCarriesItsPathToTheMixer()
    {
        var things = new[]
        {
            Thing(1, new Vector3(-2.75f, 1.5f, 0f), new Vector3(4.5f, 3f, 0.4f)),
            Thing(2, new Vector3(2.75f, 1.5f, 0f), new Vector3(4.5f, 3f, 0.4f)),
            Thing(10, new Vector3(0f, 1f, 0f), DoorSize, Beacons.Door, "Wood"),
        };
        var world = Fixed(things);
        var acoustics = new SpatialAcoustics();
        var ear = new Vector3(3f, 1.6f, 3f);
        Assert.True(BeaconAids.TryDoorFace(world, 10, ear, out var face, out var inRoom));
        var expected = acoustics.CalculateAcousticPath(world, 10, ear, face);
        Assert.InRange(expected.Occlusion, 0.05f, 0.5f);

        var blips = new Rig(acoustics: acoustics).Run(world, ear, 10, 4);
        Assert.NotEmpty(blips);
        foreach (var e in blips)
        {
            Assert.Equal(expected.Occlusion, e.Occlusion, 4);
            Assert.Equal(expected.TransmissionBleed, e.TransmissionBleed, 4);
            Assert.Equal(expected.ApertureFactor, e.ApertureFactor, 4);
            Assert.Equal(expected.EffectiveDistance, e.EffectiveDistance, 3);
            // It rings the room it faces, not whichever zone the doorway falls to.
            Assert.Equal(acoustics.GetRegionAt(world, inRoom), e.TargetRegionId);
        }
    }

    // ── The sounds ──────────────────────────────────────────────────────────────────────────

    private static Dictionary<string, float[]> Sounds()
    {
        var rig = new Rig();
        rig.Step(Moving(), Ear, 1.0);
        return rig.Mixer.Registered.ToDictionary(kv => kv.Key, kv => EmitterRecordingProvider.Decode(kv.Value));
    }

    /// <summary>Energy of <paramref name="x"/> at <paramref name="hz"/> (Goertzel), per sample.</summary>
    private static double At(float[] x, double hz, int from = 0, int to = -1)
    {
        if (to < 0) to = x.Length;
        double w = 2 * Math.PI * hz / 48000, c = 2 * Math.Cos(w), s1 = 0, s2 = 0;
        for (int i = from; i < to; i++) { double s = x[i] + c * s1 - s2; s2 = s1; s1 = s; }
        return (s1 * s1 + s2 * s2 - c * s1 * s2) / ((to - from) * (double)(to - from));
    }

    private static double Rms(float[] x, int from, int to)
    {
        double e = 0;
        for (int i = from; i < to; i++) e += x[i] * x[i];
        return Math.Sqrt(e / (to - from));
    }

    /// <summary>The shared shape of every beacon: never clipping, audible, silent at its first sample,
    /// and dying away rather than ringing on (2026-09-29, the sine set).</summary>
    private static void SoftAndDying(float[] x)
    {
        Assert.True(x.Max(MathF.Abs) < 0.99f, "clipped");
        Assert.True(x.Max(MathF.Abs) > 0.3f, "barely there");
        Assert.Equal(0f, x[0]);
        Assert.True(MathF.Abs(x[48]) < 0.2f, "a click: it did not rise over the first millisecond");
        int fifth = x.Length / 5;
        Assert.True(Rms(x, 4 * fifth, x.Length) < 0.3 * Rms(x, 0, 2 * fifth), "it rings on rather than dying away");
    }

    /// <summary>A door is two soft notes rising a fourth: C5, then F5.</summary>
    [Fact]
    public void TheDoorIsTwoNotesRisingAFourth()
    {
        var x = Sounds()["SYNTH/beacon_door_chime"];
        SoftAndDying(x);
        int split = 48000 * 13 / 100;                             // the second note starts at 0.13 s
        Assert.True(At(x, 523.25, 0, split) > 4 * At(x, 698.46, 0, split), "C5 is not the first note");
        Assert.True(At(x, 698.46, split, x.Length) > 4 * At(x, 523.25, split, x.Length), "F5 is not the second");
        foreach (double other in new[] { 330.0, 880.0, 2000.0 })
            Assert.True(At(x, 523.25) > 10 * At(x, other), $"C5 does not stand over {other} Hz");
    }

    /// <summary>An item is one small ring on C6 that dies away.</summary>
    [Fact]
    public void TheItemIsOneSmallRing()
    {
        var x = Sounds()["SYNTH/beacon_item_ring"];
        SoftAndDying(x);
        foreach (double other in new[] { 523.0, 784.0, 1568.0, 3000.0 })
            Assert.True(At(x, 1046.5) > 10 * At(x, other), $"C6 does not stand over {other} Hz");
    }

    /// <summary>A vehicle is a low note twice, C4, with a dip between the two.</summary>
    [Fact]
    public void TheVehicleIsALowNoteTwice()
    {
        var x = Sounds()["SYNTH/beacon_vehicle_hum"];
        SoftAndDying(x);
        int ms = 48;
        double first = Rms(x, 10 * ms, 60 * ms), between = Rms(x, 190 * ms, 215 * ms), second = Rms(x, 235 * ms, 285 * ms);
        Assert.True(between < 0.3 * first && between < 0.3 * second, "no dip between the two");
        foreach (double other in new[] { 196.0, 330.0, 392.0 })        // not 523: that is its own octave
            Assert.True(At(x, 261.63) > 10 * At(x, other), $"C4 does not stand over {other} Hz");
    }

    // ── What the player says ────────────────────────────────────────────────────────────────

    /// <summary>"/beacons louder" and "quieter", 2 dB a step from +4, and every blip placed by it.</summary>
    [Fact]
    public void BeaconsLouderAndQuieterMoveEveryBlip()
    {
        var prefs = BeaconPreferences.InMemory();
        var aids = new BeaconAids(new AudioEngineFacade(new EmitterRecordingProvider()), prefs);
        Assert.Equal(4.0, prefs.LevelDb);
        Assert.Equal("Beacons louder, +6 decibels.", aids.Command(new[] { "louder" }));
        Assert.Equal("Beacons quieter, +4 decibels.", aids.Command(new[] { "quieter" }));
        for (int i = 0; i < 20; i++) aids.Command(new[] { "louder" });
        Assert.Equal("Beacons are as loud as they go.", aids.Command(new[] { "louder" }));

        var quiet = BeaconPreferences.InMemory();
        quiet.SetLevel(-6);
        var door = new Vector3(3f, 1f, 4f);
        var loud = new Rig().Run(Moving(Thing(1, door, DoorSize, Beacons.Door)), Ear, 10, 4);
        var soft = new Rig(prefs: quiet).Run(Moving(Thing(1, door, DoorSize, Beacons.Door)), Ear, 10, 4);
        Assert.True(loud[0].Volume > soft[0].Volume, $"+4 dB {loud[0].Volume:F3}, -6 dB {soft[0].Volume:F3}");
    }

    /// <summary>/beacons lists every category, whether it is on, and why when the map decided.</summary>
    [Fact]
    public void BeaconsListsEveryCategoryAndWhy()
    {
        var prefs = BeaconPreferences.InMemory();
        prefs.Set(Beacons.Vehicle, false);
        var aids = new BeaconAids(new AudioEngineFacade(new EmitterRecordingProvider()), prefs);
        aids.SetMapPolicy(new[] { "door=forced_on", "item=forbidden" });
        Assert.Equal("Door on, always on for this map. exit on. stairs on. item off, not allowed on this map. nature on. "
                   + "vehicle off. waypoint on. player on. Each sounds every 1.6 seconds, at +4 decibels. Say slash beacons and a name to "
                   + "switch one, slash beacons every and a number of seconds, or slash beacons louder or quieter.",
                     aids.Command(Array.Empty<string>()));
    }

    /// <summary>
    /// How long between soundings is the player's (2026-09-29, "the time between soundings should be
    /// able to be set by the player"): /beacons every N, held to half a second .. ten seconds.
    /// </summary>
    [Fact]
    public void TheGapBetweenSoundingsIsThePlayers()
    {
        var prefs = BeaconPreferences.InMemory();
        var aids = new BeaconAids(new AudioEngineFacade(new EmitterRecordingProvider()), prefs);
        Assert.Equal("Beacons sound every 3 seconds.", aids.Command(new[] { "every", "3" }));
        Assert.Equal(3.0, prefs.Every);
        Assert.Equal("Beacons sound every 0.5 seconds.", aids.Command(new[] { "every", "0.1" }));
        Assert.Equal("Beacons sound every 10 seconds.", aids.Command(new[] { "interval", "60" }));
        Assert.StartsWith("Beacons sound every 10 seconds. Say", aids.Command(new[] { "every" }));
    }

    /// <summary>...and kept between sessions, beside the on/off choices, in the same file.</summary>
    [Fact]
    public void TheGapIsKeptBetweenSessions()
    {
        string dir = Path.Combine(Path.GetTempPath(), "openfps-beacon-every-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(dir, "beacons.json");
        try
        {
            var first = BeaconPreferences.Load(file);
            first.Set(Beacons.Door, false);
            first.SetEvery(2.5);
            var again = BeaconPreferences.Load(file);
            Assert.Equal(2.5, again.Every);
            Assert.False(again.Choice(Beacons.Door));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    /// <summary>
    /// Switching one: "stairs" and "stair" are the stairs; "on" and "off" say which way and leave it
    /// there if it is already that way; a name that is not a category is answered with the list.
    /// </summary>
    [Fact]
    public void SwitchingOneSaysWhichWay()
    {
        var aids = new BeaconAids(new AudioEngineFacade(new EmitterRecordingProvider()), BeaconPreferences.InMemory());

        Assert.Equal("Stairs beacons off.", aids.Command(new[] { "stairs", "off" }));
        Assert.False(aids.IsOn(Beacons.Stairs));
        Assert.Equal("Stairs beacons on.", aids.Command(new[] { "stair", "on" }));
        Assert.True(aids.IsOn(Beacons.Stairs));

        Assert.Equal("Vehicle beacons on.", aids.Command(new[] { "vehicles", "on" }));   // already on: stays on
        Assert.True(aids.IsOn(Beacons.Vehicle));
        Assert.Equal("Vehicle beacons off.", aids.Command(new[] { "vehicle", "OFF" }));
        Assert.Equal("Vehicle beacons off.", aids.Command(new[] { "vehicle", "off" }));  // already off: stays off
        Assert.Equal("Vehicle beacons on.", aids.Command(new[] { "vehicle" }));          // no word: the other way
        Assert.True(aids.IsOn(Beacons.Vehicle));

        Assert.Equal("There is no beacon called frogs. There are door, exit, stairs, item, nature, vehicle, waypoint, player.",
                     aids.Command(new[] { "frogs" }));
    }

    /// <summary>The preferences a player hands in are the ones used, not whatever is on disk.</summary>
    [Fact]
    public void ThePreferencesHandedInAreTheOnesUsed()
    {
        var prefs = BeaconPreferences.InMemory();
        prefs.Set(Beacons.Door, false);
        var aids = new BeaconAids(new AudioEngineFacade(new EmitterRecordingProvider()), prefs);
        Assert.False(aids.IsOn(Beacons.Door));
        aids.Command(new[] { "item", "off" });
        Assert.False(prefs.Choice(Beacons.Item));
    }
}

/// <summary>Tests that move the settings folder, which is the whole process's, run alone.</summary>
[CollectionDefinition(nameof(BeaconPreferenceFiles), DisableParallelization = true)]
public class BeaconPreferenceFiles { }

/// <summary>
/// The player's beacon switches, kept between sessions in beacons.json in the settings folder
/// (<see cref="SettingsFolder"/>), beside client.json.
/// </summary>
[Collection(nameof(BeaconPreferenceFiles))]
public class BeaconPreferenceFileTests
{
    /// <summary>Runs <paramref name="act"/> with the settings folder moved to <paramref name="folder"/>
    /// (null or empty: not moved at all), and puts it back.</summary>
    private static void In(string? folder, Action act)
    {
        string? was = System.Environment.GetEnvironmentVariable(SettingsFolder.Variable);
        try
        {
            System.Environment.SetEnvironmentVariable(SettingsFolder.Variable, folder);
            act();
        }
        finally
        {
            System.Environment.SetEnvironmentVariable(SettingsFolder.Variable, was);
        }
    }

    private static string Scratch() => Path.Combine(Path.GetTempPath(), "openfps-beacons-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// A switch set in one session is there in the next: written to beacons.json in the settings folder
    /// — the folder made if it is not there — and read back.
    /// </summary>
    [Fact]
    public void ASwitchSurvivesARestart()
    {
        string root = Scratch();
        try
        {
            In(root, () =>
            {
                var first = BeaconPreferences.Load();
                Assert.Null(first.Choice(Beacons.Door));
                first.Set(Beacons.Door, false);
                first.Set(Beacons.Vehicle, true);
                Assert.True(File.Exists(Path.Combine(root, "beacons.json")));

                var second = BeaconPreferences.Load();
                Assert.False(second.Choice(Beacons.Door));
                Assert.True(second.Choice(Beacons.Vehicle));
                Assert.Null(second.Choice(Beacons.Item));
            });
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    /// <summary>The beacons' file and the client's settings are in the one folder, wherever it is moved.</summary>
    [Fact]
    public void TheFileIsBesideTheClientsSettings()
    {
        string root = Scratch();
        In(root, () =>
        {
            Assert.Equal(Path.Combine(root, "beacons.json"), BeaconPreferences.DefaultPath);
            Assert.Equal(Path.Combine(root, "client.json"), ClientSettings.DefaultPath);
        });
        Assert.False(Directory.Exists(root));
    }

    /// <summary>
    /// Moved nowhere, the folder is "openfps" in the platform's own per-user config folder: %APPDATA% on
    /// Windows, $XDG_CONFIG_HOME or ~/.config on Linux. Only asked for here, never read or written.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void MovedNowhereTheFolderIsThePlatformsOwn(string? unset)
    {
        string own = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "openfps");
        In(unset, () =>
        {
            Assert.Equal(own, SettingsFolder.Path);
            Assert.Equal(Path.Combine(own, "beacons.json"), BeaconPreferences.DefaultPath);
            Assert.Equal(Path.Combine(own, "client.json"), ClientSettings.DefaultPath);
        });
        Assert.NotEqual(own, SettingsFolder.Path);
    }

    /// <summary>A file named to Load is the one read and written, and the settings folder is left alone.</summary>
    [Fact]
    public void ANamedFileIsTheOneUsed()
    {
        string root = Scratch(), elsewhere = Scratch();
        try
        {
            In(root, () =>
            {
                string file = Path.Combine(elsewhere, "mine.json");
                BeaconPreferences.Load(file).Set(Beacons.Exit, false);
                Assert.True(File.Exists(file));
                Assert.False(BeaconPreferences.Load(file).Choice(Beacons.Exit));
                Assert.Null(BeaconPreferences.Load().Choice(Beacons.Exit));
                Assert.False(Directory.Exists(root));
            });
        }
        finally { try { Directory.Delete(elsewhere, true); } catch { } }
    }

    /// <summary>A file that says nothing, or nonsense, is no switches at all — not a crash.</summary>
    [Fact]
    public void AnEmptyOrBrokenFileIsNoSwitches()
    {
        string root = Scratch();
        try
        {
            Directory.CreateDirectory(root);
            In(root, () =>
            {
                File.WriteAllText(Path.Combine(root, "beacons.json"), "null");
                Assert.Null(BeaconPreferences.Load().Choice(Beacons.Door));
                File.WriteAllText(Path.Combine(root, "beacons.json"), "{ not json");
                Assert.Null(BeaconPreferences.Load().Choice(Beacons.Door));
            });
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    /// <summary>An in-memory store is never written anywhere.</summary>
    [Fact]
    public void AnInMemoryStoreWritesNothing()
    {
        string root = Scratch();
        try
        {
            In(root, () =>
            {
                var prefs = BeaconPreferences.InMemory();
                prefs.Set(Beacons.Door, false);
                Assert.False(prefs.Choice(Beacons.Door));
                Assert.False(Directory.Exists(root));
            });
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    /// <summary>With no preferences handed in, BeaconAids loads the player's own from disk.</summary>
    [Fact]
    public void WithNoneHandedInThePlayersOwnAreLoaded()
    {
        string root = Scratch();
        try
        {
            In(root, () =>
            {
                BeaconPreferences.Load().Set(Beacons.Item, false);
                var aids = new BeaconAids(new AudioEngineFacade(new EmitterRecordingProvider()));
                Assert.False(aids.IsOn(Beacons.Item));
                Assert.True(aids.IsOn(Beacons.Door));
            });
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }
}
