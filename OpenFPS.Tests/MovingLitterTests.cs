using System.Numerics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Fmod;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Client.Core;
using OpenFPS.Common.Networking;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Sound.Core.Nature;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using Arch.Core;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Leaf litter lifted by the wind, heard in the game (docs/PHYSICS_BOUNDARY.md 18.26): the cells moving round the
/// ear are a few voices with the leaves the layer has aloft and the air over them, silent until the acoustic worker
/// has answered for them and placed by that answer; wet litter, or no layer, is no voice. A tyre on dry leaves is
/// the same voice driven the way a footstep drives it (docs/SNOW_AND_TRACTION.md 3, step 5).
/// </summary>
public class MovingLitterTests
{
    private readonly ITestOutputHelper _o;
    public MovingLitterTests(ITestOutputHelper o) => _o = o;

    private static readonly Vector3 Ear = new(32f, 1.6f, 32f);

    private sealed class Rig : IDisposable
    {
        public readonly string Bank = Path.Combine(Path.GetTempPath(), "openfps-litter-" + Guid.NewGuid().ToString("N"));
        public readonly EmitterRecordingProvider Mixer = new();
        public readonly AudioEngineFacade Audio;
        public readonly VoiceRegistry Voices = new();
        public readonly AsyncAcousticWorker Worker = new(new SpatialAcoustics()) { Manual = true };
        public readonly MovingLitter Litter;

        public Rig()
        {
            Directory.CreateDirectory(Bank);
            Audio = new AudioEngineFacade(Mixer);
            Audio.InitializeSteppedByHand(Bank);
            Voices.Mixer = Audio;
            Litter = new MovingLitter(Audio) { Voices = Voices, Worker = Worker };
        }

        /// <summary>A few frames of the survey with the worker run by hand between them, as the replay runs it.</summary>
        public void Run(LitterField? field, WorldSnapshot world, int frames = 6)
        {
            Audio.UpdateListener(Ear, Quaternion.Identity, Vector3.Zero, -1);
            for (int f = 0; f < frames; f++)
            {
                Litter.Update(field, Ear, 0f, -1);
                Worker.UpdateWorld(world);
                Worker.StepForTest();
                Audio.StepByHand();
            }
        }

        public void Dispose()
        {
            Worker.Dispose();
            try { Directory.Delete(Bank, true); } catch { }
        }
    }

    /// <summary>A 64 m square of open ground under leaves, the ear in its middle, stepped in a 15 m/s gust.</summary>
    private static LitterField Lifted(Rig rig, float moisture = 0f)
    {
        const int cells = 32;
        var patch = new GroundPatch(0f, 0f, cells, cells, 2f, new byte[cells * cells], new[] { "Foliage" });
        var field = LitterField.Seed(new[] { patch }, moisture);
        var gust = WindWeather.Steady(15f, 250f, 0.3f);
        rig.Audio.Weather.Wind = gust;
        for (int t = 0; t < 3; t++) field.Step(gust, null, t, 1f);
        return field;
    }

    private static WorldSnapshot World(params EntitySnapshot[] things)
    {
        var w = new WorldSnapshot();
        foreach (var t in things) w.Entities[t.Id] = t;
        return w;
    }

    private static EntitySnapshot Wall(int id, Vector3 at, Vector3 size)
        => new()
        {
            Id = id,
            Definition = new EntityDefinition
            {
                EntityId = id,
                Type = EntityType.StaticObject,
                Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = true },
                Material = new MaterialComponent { Material = "Concrete", Variant = "0" },
            },
            Transform = new Transform { Position = at, Rotation = Quaternion.Identity, Scale = Vector3.One },
        };

    [Fact]
    public void AGustIsHeardAsTheMovingCellsRoundTheEar()
    {
        using var rig = new Rig();
        var field = Lifted(rig);
        rig.Run(field, World());
        var voices = rig.Mixer.Played.Where(e => e.PhysicalKey.StartsWith(LitterFeeds.KeyPrefix, StringComparison.Ordinal)).ToList();
        foreach (var e in voices.DistinctBy(e => e.PhysicalKey))
            _o.WriteLine($"{e.PhysicalKey} at ({e.Position.X:F0}, {e.Position.Z:F0}), {Vector3.Distance(e.Position, Ear):F1} m, level {e.EarLevelDb:F1} dB");
        for (int s = 0; s < LitterFeeds.Slots; s++)
            _o.WriteLine($"slot {s}: {LitterFeeds.Feed[s].MovingLeaves:F0} leaves, air {LitterFeeds.Feed[s].AirSpeed:F2} m/s, " +
                         $"{LitterFeeds.Feed[s].NearMetres:F1}-{LitterFeeds.Feed[s].FarMetres:F1} m");
        Assert.Equal(LitterFeeds.Slots, rig.Litter.Sounding);
        Assert.Equal(LitterFeeds.Slots, voices.Select(e => e.PhysicalKey).Distinct().Count());
        // The four cells with the most leaves aloft for their distance: the layer is patchy (each cell lifts at its
        // own threshold in its own air), so these are not simply the nearest.
        var expected = new List<(Vector2 At, float Score)>();
        for (int j = 0; j < field.NZ; j++)
            for (int i = 0; i < field.NX; i++)
            {
                var at = new Vector2(field.X0 + (i + 0.5f) * field.CellMetres, field.Z0 + (j + 0.5f) * field.CellMetres);
                if (!field.TryAt(at.X, at.Y, out _, out _, out _, out _, out float aloft) || !(aloft > 0f)) continue;
                expected.Add((at, aloft / MathF.Max(1f, Vector2.DistanceSquared(at, new Vector2(Ear.X, Ear.Z)))));
            }
        var top = expected.OrderByDescending(c => c.Score).Take(LitterFeeds.Slots).Select(c => c.At).ToHashSet();
        Assert.True(top.SetEquals(voices.Select(e => new Vector2(e.Position.X, e.Position.Z))));
        for (int s = 0; s < LitterFeeds.Slots; s++)
        {
            var feed = LitterFeeds.Feed[s];
            Assert.True(feed.MovingLeaves > 0f, $"slot {s} has no leaves moving");
            Assert.True(feed.AirSpeed > 0.5f, $"slot {s} has no air over it");
            Assert.True(feed.NearMetres >= Ear.Y && feed.FarMetres > feed.NearMetres, $"slot {s}: {feed.NearMetres}-{feed.FarMetres} m");
        }
    }

    [Fact]
    public void ABusInStillAirIsHeardInTheLeavesItLifts()
    {
        using var rig = new Rig();
        const int cells = 32;
        var patch = new GroundPatch(0f, 0f, cells, cells, 2f, new byte[cells * cells], new[] { "Foliage" });
        var field = LitterField.Seed(new[] { patch });
        var calm = WindWeather.Steady(0f, 0f, 0f);
        rig.Audio.Weather.Wind = calm;
        field.Step(calm, null, 0.0, 1f);
        rig.Run(field, World());
        Assert.Equal(0, rig.Litter.Sounding);

        // 0.8 m off the patch's east edge, going north past the ear's row at 12 m/s.
        var bus = AirMover.Of(7, new Vector3(64.8f + 1.275f, 1.6f, 36f), new Vector3(2.55f, 3.2f, 12f), 0f, new Vector3(0f, 0f, 12f));
        field.Step(calm, null, 1.0, 1f, movers: new[] { bus });
        rig.Run(field, World());
        _o.WriteLine($"lifted {field.LiftedLastStep:F2} from {field.CellsLiftedLastStep} cells; {rig.Litter.Sounding} slots sound");
        Assert.True(rig.Litter.Sounding > 0);
        foreach (int slot in Enumerable.Range(0, LitterFeeds.Slots).Where(s => LitterFeeds.Feed[s].MovingLeaves > 0f))
            Assert.True(LitterFeeds.Feed[slot].NearMetres > 20f, "the leaves at the kerb, not under the ear");
    }

    [Fact]
    public void WetLitterAndNoLayerAreNoVoice()
    {
        using var rig = new Rig();
        rig.Run(Lifted(rig, moisture: 1f), World());
        Assert.Equal(0, rig.Litter.Sounding);
        Assert.DoesNotContain(rig.Mixer.Played, e => e.PhysicalKey.StartsWith(LitterFeeds.KeyPrefix, StringComparison.Ordinal));

        rig.Run(Lifted(rig), World());
        Assert.Equal(LitterFeeds.Slots, rig.Litter.Sounding);
        rig.Run(null, World(), frames: 1);
        Assert.Equal(0, rig.Litter.Sounding);
        Assert.DoesNotContain(rig.Mixer.Live, id => rig.Mixer.Played.Any(e => e.EntityId == id && e.PhysicalKey.StartsWith(LitterFeeds.KeyPrefix, StringComparison.Ordinal)));
    }

    [Fact]
    public void LeavesBeyondAWallAreHeardThroughIt()
    {
        using var rig = new Rig();
        var field = Lifted(rig);
        // A wall all round the ear, 2 m out and 4 m high: every moving cell's middle is beyond it.
        var world = World(Wall(1, Ear + new Vector3(0f, 0.4f, 2f), new Vector3(4.4f, 4f, 0.3f)),
                          Wall(2, Ear + new Vector3(0f, 0.4f, -2f), new Vector3(4.4f, 4f, 0.3f)),
                          Wall(3, Ear + new Vector3(2f, 0.4f, 0f), new Vector3(0.3f, 4f, 4.4f)),
                          Wall(4, Ear + new Vector3(-2f, 0.4f, 0f), new Vector3(0.3f, 4f, 4.4f)));
        rig.Run(field, world);
        var voices = rig.Mixer.Played.Where(e => e.PhysicalKey.StartsWith(LitterFeeds.KeyPrefix, StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(voices);
        foreach (var e in voices)
            Assert.True(e.Occlusion > 0.1f, $"{e.PhysicalKey} at {e.Position} is barely behind the wall ({e.Occlusion:F2})");
    }

    /// <summary>A car <paramref name="id"/> going north at x, y, z at 10 m/s, as the client's snapshot has it.</summary>
    private static EntitySnapshot Car(int id, float x, float z, float y = 0f)
        => new()
        {
            Id = id,
            Definition = new EntityDefinition
            {
                EntityId = id,
                Type = EntityType.NPC,
                SoundEmitter = new SoundEmitterComponent { SoundId = "engine:i4_economy" },
            },
            Transform = new Transform { Position = new Vector3(x, y, z), Rotation = Quaternion.Identity, Scale = Vector3.One },
            Velocity = new Vector3(0f, 0f, 10f),
        };

    /// <summary>A world of things on the move, as a client's snapshot holds them.</summary>
    private static WorldSnapshot Moving(params EntitySnapshot[] things)
    {
        var w = World(things);
        foreach (var t in things) w.DynamicEntities.Add(t);
        return w;
    }

    [Fact]
    public void A_tyre_on_dry_leaves_is_heard_where_it_rolls_at_a_footsteps_click_rate()
    {
        using var rig = new Rig();
        const int cells = 32;
        var calm = WindWeather.Steady(0f, 0f, 0f);
        rig.Audio.Weather.Wind = calm;
        var field = LitterField.Seed(new[] { new GroundPatch(0f, 0f, cells, cells, 2f, new byte[cells * cells], new[] { "Foliage" }) });
        field.Step(calm, null, 0.0, 1f);

        // Rolled as the client rolls it, a frame at a time, 4 m east of the ear.
        double time = 10.0;
        for (int f = 0; f <= 6; f++, time += 1.0 / 60)
            ClientAudioSystem.RollLitter(field, Moving(Car(9, 36f, 28f + 10f * f / 60f)), time);
        rig.Run(field, World());
        var contacts = new List<TreadContact>();
        field.ContactsInto(contacts);
        var contact = Assert.Single(contacts);
        var feed = LitterFeeds.Feed[LitterFeeds.Slots];
        var synth = new LitterSynth(48000f, 1) { MovingLeaves = feed.MovingLeaves, AirSpeed = feed.AirSpeed };
        synth.Control(1f);
        float clicks = MovingLitter.ClicksPerSquareMetre * contact.CoveredSquareMetresPerSecond;
        _o.WriteLine($"{contact.CoveredSquareMetresPerSecond:F2} m²/s pressed: {synth.StrikesPerSecond:F0} strikes/s ({clicks:F0} wanted), " +
                     $"{feed.MovingLeaves:F0} leaves at {feed.AirSpeed:F2} m/s, {feed.NearMetres:F1}-{feed.FarMetres:F1} m");
        Assert.Equal(1, rig.Litter.Sounding);
        Assert.Equal(LitterSynth.FootstepAir, feed.AirSpeed);
        Assert.Equal(LitterSynth.DryStrikeSpeed, LitterSynth.LeafSpeed(feed.AirSpeed), 4);
        Assert.Equal(clicks, synth.StrikesPerSecond, clicks * 1e-3f);
        var played = rig.Mixer.Played.Where(e => e.PhysicalKey == LitterFeeds.Key(LitterFeeds.Slots)).ToList();
        Assert.NotEmpty(played);
        Assert.Equal(36f, played[^1].Position.X, 1);
        Assert.InRange(feed.NearMetres, Ear.Y, 4f);

        // Gone from the leaves, it is let go.
        ClientAudioSystem.RollLitter(field, Moving(), time + 1.0);
        rig.Run(field, World(), frames: 1);
        Assert.Equal(0, rig.Litter.Sounding);
        Assert.Equal(0f, feed.MovingLeaves);
    }

    [Fact]
    public void AVoiceMeasuresItsCellAndRendersAtItsReference()
    {
        // Standing in a cell of 15 m/s litter: the lab's gust, the game's distances (LitterSpike, "in the game").
        var feed = new LitterFeed { MovingLeaves = 6000f, AirSpeed = 4f, NearMetres = 1.6f, FarMetres = 4.8f, ReferenceDistance = 1.6f };
        var voice = new LitterVoiceState(feed, 48000f, 7);
        var buf = new float[512];
        double e = 0, peak = 0; long n = 0;
        for (int b = 0; b < 6 * 48000 / 512; b++)
        {
            voice.Render(buf);
            if (b < 2 * 48000 / 512) continue;     // the first seconds are it finding its level
            foreach (float x in buf) { Assert.True(float.IsFinite(x)); e += x * (double)x; peak = Math.Max(peak, Math.Abs(x)); n++; }
        }
        double dbfs = 10 * Math.Log10(e / n);
        _o.WriteLine($"rendered {dbfs:F1} dBFS, peak {20 * Math.Log10(peak):F1} dBFS, measured level {feed.LevelDb:F1} dB at a metre");
        Assert.InRange(dbfs, -LitterVoiceState.HeadroomDb - 3, -LitterVoiceState.HeadroomDb + 3);
        Assert.True(peak < 0.9, $"peak {peak:F2}: the headroom is short");
        Assert.InRange(feed.LevelDb, 30f, 80f);
    }

    /// <summary>A bus up Main Street's outer lane in the city's default wind, past the street trees on the east
    /// pavement: the wind lifts nothing there, the bus's air lifts the leaves at the kerb, and they are heard at the
    /// listening spot by the tree at (8.2, 27).</summary>
    [Theory]
    [InlineData(4.5f)]
    [InlineData(1.5f)]
    public void ABusUpMainStreetLiftsTheKerbsLeaves(float lane)
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        Assert.True(maps.TryGetMap("city", out World world, out _, out _, out _));
        var snapshot = new WorldSnapshot();
        foreach (var def in EntityDefinitionFactory.StaticDefinitions(world))
            snapshot.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
        var field = ClientAudioSystem.SeedLitter(snapshot);
        using var rig = new Rig();
        var wind = WindWeather.Default;
        rig.Audio.Weather.Wind = wind;
        var ear = new Vector3(SpotX, SpotHeight + 1.6f, SpotNorth);
        rig.Audio.UpdateListener(ear, Quaternion.Identity, Vector3.Zero, -1);
        _o.WriteLine($"cover at the kerb by the spot {field.CoverAt(7f, SpotNorth):F2}, under the tree {field.CoverAt(8.2f, 27f):F2}");
        for (int t = 0; t < 10; t++) field.Step(wind, null, t, 1f);
        Assert.Equal(0, field.CellsLiftedLastStep);

        // 40 km/h up the outer lane, from 40 m short of the spot to 40 m past it, a step a second.
        int most = 0; float lifted = 0f;
        for (int t = 0; t < 8; t++)
        {
            var bus = AirMover.Of(7, new Vector3(lane, 0.1f + 1.6f, SpotNorth - 40f + 11.1f * (t + 1)),
                                  new Vector3(2.55f, 3.2f, 12f), 0f, new Vector3(0f, 0f, 11.1f));
            field.Step(wind, null, 10 + t, 1f, movers: new[] { bus });
            lifted += field.LiftedLastStep;
            rig.Litter.Update(field, ear, SpotHeight, -1);
            rig.Worker.UpdateWorld(snapshot);
            rig.Worker.StepForTest();
            rig.Audio.StepByHand();
            most = Math.Max(most, rig.Litter.Sounding);
        }
        _o.WriteLine($"the bus in the lane at x {lane}: lifted {lifted:F2} over eight steps; at most {most} slots sounding at the spot");
        Assert.True(lifted > 0f, "the bus lifted nothing at the kerb");
        Assert.True(most > 0, "nothing heard at the spot");
    }

    /// <summary>A car up Main Street's lanes past the street tree at (8.2, 27), heard at the listening spot by the
    /// leaves its wheels crush (docs/SNOW_AND_TRACTION.md 3, step 5): the kerb's cell reaches into the lanes.</summary>
    [Theory]
    [InlineData(4.5f)]
    [InlineData(1.5f)]
    public void A_car_up_Main_Street_is_heard_on_the_kerbs_leaves(float lane)
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        Assert.True(maps.TryGetMap("city", out World world, out _, out _, out _));
        var snapshot = new WorldSnapshot();
        foreach (var def in EntityDefinitionFactory.StaticDefinitions(world))
            snapshot.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
        var field = ClientAudioSystem.SeedLitter(snapshot);
        using var rig = new Rig();
        var calm = WindWeather.Steady(0f, 0f, 0f);
        rig.Audio.Weather.Wind = calm;
        field.Step(calm, null, 0.0, 1f);
        var ear = new Vector3(SpotX, SpotHeight + 1.6f, SpotNorth);
        rig.Audio.UpdateListener(ear, Quaternion.Identity, Vector3.Zero, -1);

        // 40 km/h, a frame at a time, from 30 m short of the spot to 30 m past it.
        double time = 1.0;
        int most = 0;
        float cover = field.CoverAt(lane, 27f), rate = 0f;
        var contacts = new List<TreadContact>();
        for (float z = SpotNorth - 30f; z <= SpotNorth + 30f; z += 11.1f / 60f, time += 1.0 / 60)
        {
            ClientAudioSystem.RollLitter(field, Moving(Car(9, lane, z, SpotHeight)), time);
            rig.Litter.Update(field, ear, SpotHeight, -1);
            rig.Worker.UpdateWorld(snapshot);
            rig.Worker.StepForTest();
            rig.Audio.StepByHand();
            field.ContactsInto(contacts);
            if (contacts.Count > 0) rate = MathF.Max(rate, contacts[0].CoveredSquareMetresPerSecond);
            most = Math.Max(most, rig.Litter.Sounding);
        }
        _o.WriteLine($"lane x {lane}: cover {cover:F2} by the tree, at most {rate:F2} m²/s of dry leaves pressed, {most} voice at the spot");
        Assert.True(rate > 0f, "the car met no leaves");
        Assert.Equal(1, most);
    }

    /// <summary>The listening spot on Main Street's east pavement by the tree at (8.2, 27): /tp 7.5 30.0 0.2, standable on
    /// concrete (AudioLab --walk-pair map=city ears=7.5,1.7,30).</summary>
    private const float SpotX = 7.5f, SpotNorth = 30f, SpotHeight = 0.2f;

    /// <summary>What the game hears in Elm Park: the client's layer from the city, stepped a minute in the city's
    /// default wind and in a 12 m/s one, the survey run at the listening spot (/tp -340.0 168.0 0.1).</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(12f)]
    public void ElmParkInTheCitysWind(float gust)
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        Assert.True(maps.TryGetMap("city", out World world, out _, out _, out _));
        var snapshot = new WorldSnapshot();
        foreach (var def in EntityDefinitionFactory.StaticDefinitions(world))
            snapshot.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
        var field = ClientAudioSystem.SeedLitter(snapshot);
        using var rig = new Rig();
        var wind = gust > 0f ? WindWeather.Steady(gust, WindWeather.PrevailingFromDegrees, 0.25f) : WindWeather.Default;
        rig.Audio.Weather.Wind = wind;
        var ear = new Vector3(-340f, 0.1f + 1.6f, 168f);
        rig.Audio.UpdateListener(ear, Quaternion.Identity, Vector3.Zero, -1);
        int most = 0; float leaves = 0f;
        for (int t = 0; t < 60; t++)
        {
            field.Step(wind, null, t, 1f);
            rig.Litter.Update(field, ear, 0.1f, -1);
            rig.Worker.UpdateWorld(snapshot);
            rig.Worker.StepForTest();
            rig.Audio.StepByHand();
            most = Math.Max(most, rig.Litter.Sounding);
            leaves = Math.Max(leaves, LitterFeeds.Feed.Sum(f => f.MovingLeaves));
        }
        var heard = rig.Mixer.Played.Where(e => e.PhysicalKey.StartsWith(LitterFeeds.KeyPrefix, StringComparison.Ordinal)).ToList();
        _o.WriteLine($"wind {(gust > 0f ? gust + " m/s" : "default")}: {field.CellsLiftedLastStep} cells lifted on the city in the last step, " +
                     $"at most {most} slots sounding at the spot, {leaves:F0} leaves moving in them at most; " +
                     $"nearest {(heard.Count > 0 ? heard.Min(e => Vector3.Distance(e.Position, ear)) : float.NaN):F1} m, " +
                     $"occlusion up to {(heard.Count > 0 ? heard.Max(e => e.Occlusion) : float.NaN):F2}");
        foreach (var g in heard.GroupBy(e => e.Position))
            _o.WriteLine($"  cell at ({g.Key.X:F0}, {g.Key.Z:F0}) {Vector3.Distance(g.Key, ear):F1} m: occlusion {g.Min(e => e.Occlusion):F2}-{g.Max(e => e.Occlusion):F2}, level {g.Last().EarLevelDb:F1} dB");
        // The default wind lifts nothing anywhere; a 12 m/s gust is heard round the spot.
        if (gust > 0f) Assert.True(most > 0, "nothing heard in the gust");
        else Assert.Equal(0, most);
    }
}
