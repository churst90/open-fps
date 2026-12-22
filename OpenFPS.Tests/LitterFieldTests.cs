using System.Diagnostics;
using System.Numerics;
using Arch.Core;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Environment;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The leaf-litter layer (docs/PHYSICS_BOUNDARY.md 5.3 and 18.20, step 6): dry broadleaf litter from
/// tree cover, the measured lift band, wet litter held, the carry, determinism, seeding from the land
/// cover and from the crowns, hedges and woods (the city's park), the step's cost on a city's worth of cover, and
/// tyres crushing and throwing the leaves they roll over (docs/SNOW_AND_TRACTION.md 3, step 5).
/// </summary>
public class LitterFieldTests
{
    private readonly ITestOutputHelper _o;
    public LitterFieldTests(ITestOutputHelper o) => _o = o;

    private static GroundPatch Patch(float x0, float z0, int nx, int nz, float cell = 2f, string material = "Foliage")
    {
        var cells = new byte[nx * nz];
        var materials = new[] { material };
        return new GroundPatch(x0, z0, nx, nz, cell, cells, materials);
    }

    private static WindWeather Wind(float speed, float fromDegrees = 180f)
        => WindWeather.Steady(speed, fromDegrees, 0f);

    private static float SumCover(LitterField field, float x0, float z0, float x1, float z1)
    {
        float sum = 0f;
        for (float x = x0; x <= x1; x += 2f)
            for (float z = z0; z <= z1; z += 2f) sum += field.CoverAt(x, z);
        return sum;
    }

    [Fact]
    public void TreeCoverBecomesDryBroadleafLitter()
    {
        var field = LitterField.Seed(new[] { Patch(0f, 0f, 20, 20) });
        Assert.True(field.LitterCells > 0);
        Assert.True(field.TryAt(10f, 10f, out var kind, out float cover, out float depth, out float moisture, out _));
        _o.WriteLine($"{field.LitterCells} cells of litter, a cell's cover {cover:F2}, depth {depth:F3} m, moisture {moisture:F2}");
        Assert.Equal(LitterKind.LeafLitter, kind);
        Assert.Equal(1f, cover);
        Assert.InRange(depth, 0.03f, 0.05f);
        Assert.Equal(0f, moisture);

        var dry = LitterField.Seed(new[] { Patch(0f, 0f, 20, 20, material: "Grass") });
        Assert.Equal(0, dry.LitterCells);
    }

    [Fact]
    public void DryLitterLiftsOnlyOverTheMeasuredThreshold()
    {
        var still = LitterField.Seed(new[] { Patch(0f, 0f, 60, 60) });
        still.Step(Wind(0f), null, 1000.0);
        Assert.Equal(0f, still.LiftedLastStep);

        // 6 m/s at ten metres is 0.6 m/s at 0.1 m: under the lowest measured threshold.
        var under = LitterField.Seed(new[] { Patch(0f, 0f, 60, 60) });
        under.Step(Wind(6f), null, 1000.0);
        _o.WriteLine($"6 m/s ten-metre wind: surface {WindField.MeanAt(6f, LitterField.LiftHeightMetres):F2} m/s, lifted {under.LiftedLastStep:F2}");
        Assert.Equal(0f, under.LiftedLastStep);

        // 25 m/s at ten metres is 2.5 m/s at 0.1 m: every cell is over its threshold.
        var over = LitterField.Seed(new[] { Patch(0f, 0f, 60, 60) });
        over.Step(Wind(25f), null, 1000.0);
        _o.WriteLine($"25 m/s ten-metre wind: surface {WindField.MeanAt(25f, LitterField.LiftHeightMetres):F2} m/s, " +
                     $"lifted {over.LiftedLastStep:F2} from {over.CellsLiftedLastStep} cells, aloft {over.AloftTotal:F2}");
        Assert.True(over.LiftedLastStep > 0f);
        Assert.True(over.CellsLiftedLastStep > 0);

        // 15 m/s is 1.5 m/s at 0.1 m: only the lighter fragments lift.
        var some = LitterField.Seed(new[] { Patch(0f, 0f, 60, 60) });
        some.Step(Wind(15f), null, 1000.0);
        _o.WriteLine($"15 m/s ten-metre wind: lifted {some.LiftedLastStep:F2} from {some.CellsLiftedLastStep} cells");
        Assert.True(some.LiftedLastStep > 0f);
        Assert.True(some.CellsLiftedLastStep < over.CellsLiftedLastStep);
    }

    [Fact]
    public void WetLitterIsHeldUntilItDries()
    {
        var wet = LitterField.Seed(new[] { Patch(0f, 0f, 60, 60) }, moisture: 1f);
        wet.Step(Wind(10f), null, 1000.0, rainMmPerHour: 4f);
        Assert.Equal(0f, wet.LiftedLastStep);

        // An hour of the same wind and no rain: the film dries and the litter moves.
        float lifted = 0f;
        for (int i = 0; i < 3600; i++)
        {
            wet.Step(Wind(25f), null, 1000.0 + i, rainMmPerHour: 0f);
            lifted += wet.LiftedLastStep;
        }
        _o.WriteLine($"after an hour of drying: {lifted:F1} lifted in all, aloft {wet.AloftTotal:F2}");
        Assert.True(lifted > 0f);
    }

    [Fact]
    public void LiftedLitterIsCarriedDownwindAndSetDown()
    {
        var field = LitterField.Seed(new[] { Patch(0f, 0f, 40, 40) });
        // From the south: the air moves north.
        field.Step(Wind(10f, 180f), null, 1000.0);
        Assert.True(field.AloftTotal > 0f);
        float north = 0f;
        for (float x = 2f; x < 80f; x += 4f)
            if (field.TryAt(x, 2f + 3f * LitterField.DefaultCellMetres, out _, out _, out _, out _, out float air))
                north += air;
        _o.WriteLine($"aloft {field.AloftTotal:F2} in all; a few cells north of a lifted edge hold {north:F2}");
        Assert.True(north > 0f, "litter lifted at the south edge is carried north");

        // With the air fallen back, what was aloft settles into the cover.
        float aloft = field.AloftTotal;
        field.Step(Wind(0f), null, 1001.0);
        Assert.True(field.AloftTotal < aloft);
        Assert.True(field.LandedLastStep > 0f);
    }

    /// <summary>A city bus, 2.55 m wide, 3.2 m high and 12 m long, standing on the road with its middle at
    /// (x, z), going north.</summary>
    private static AirMover Bus(float x, float z, float speed)
        => AirMover.Of(7, new Vector3(x, 1.6f, z), new Vector3(2.55f, 3.2f, 12f), 0f, new Vector3(0f, 0f, speed));

    /// <summary>The leaves aloft in the kerb strip's cells whose middles lie between two norths.</summary>
    private static float AloftBetween(LitterField field, float z0, float z1)
    {
        float sum = 0f;
        for (float z = 4f; z < 200f; z += LitterField.DefaultCellMetres)
            if (z >= z0 && z <= z1)
                for (float x = 4f; x < 16f; x += LitterField.DefaultCellMetres)
                    if (field.TryAt(x, z, out _, out _, out _, out _, out float aloft)) sum += aloft;
        return sum;
    }

    [Fact]
    public void APassingBusLiftsTheLeavesAtTheKerbBehindIt()
    {
        // A 16 m strip of leaves along a road running north, in still air; the bus 0.8 m off the kerb.
        var calm = Wind(0f);
        var field = LitterField.Seed(new[] { Patch(0f, 0f, 8, 100) });
        var bus = Bus(16.8f + 1.275f, 100f, 12f);
        field.Step(calm, null, 1000.0, movers: new[] { bus });
        float reach = AirField.FeltWithin(bus, LitterField.DryThresholdMin);
        float behind = AloftBetween(field, 0f, 100f), ahead = AloftBetween(field, 100f + 16f, 200f);
        _o.WriteLine($"bus at 12 m/s, its air over 0.7 m/s within {reach:F1} m: lifted {field.LiftedLastStep:F2} " +
                     $"from {field.CellsLiftedLastStep} cells, aloft behind it {behind:F2}, two cells ahead {ahead:F2}");
        Assert.True(field.LiftedLastStep > 0f);
        Assert.True(behind > 0f, "the wake behind it and the way it came lift the kerb's leaves");
        Assert.Equal(0f, ahead);
        Assert.Equal(0f, AloftBetween(field, 0f, 100f - 12f - reach - LitterField.DefaultCellMetres));

        // Gone, the air falls back and the leaves settle.
        float aloft = field.AloftTotal;
        field.Step(calm, null, 1001.0);
        Assert.True(field.LandedLastStep > 0f);
        Assert.True(field.AloftTotal < aloft);

        // A walker's air never reaches the threshold; wet leaves are held under the bus as under the wind.
        var walked = LitterField.Seed(new[] { Patch(0f, 0f, 8, 100) });
        walked.Step(calm, null, 1000.0, movers: new[]
        {
            AirMover.Of(8, new Vector3(17f, 0.9f, 100f), new Vector3(0.5f, 1.8f, 0.4f), 0f, new Vector3(0f, 0f, 1.4f)),
        });
        Assert.Equal(0f, walked.LiftedLastStep);
        var wet = LitterField.Seed(new[] { Patch(0f, 0f, 8, 100) }, moisture: 1f);
        wet.Step(calm, null, 1000.0, movers: new[] { bus });
        Assert.Equal(0f, wet.LiftedLastStep);
    }

    private const string Car = "engine:i4_economy";

    /// <summary>A car up the strip's middle column (x 12) from z 40 to z 160 at <paramref name="speed"/>, rolled every
    /// 50 ms from <paramref name="start"/>, s; returns the time it ended.</summary>
    private static double Drive(LitterField field, float speed, double start, int id = 3)
    {
        var wheels = SnowFootprints.Of(Car, onFoot: false)!;
        var treads = SnowFootprints.TreadsOf(Car);
        double time = start;
        for (float z = 40f; z <= 160f; z += speed * 0.05f, time += 0.05)
            field.Roll(id, time, new Vector3(12f, 0f, z), Quaternion.Identity, wheels, treads);
        return time;
    }

    [Fact]
    public void A_tyre_crushes_some_leaves_at_each_pass_and_throws_them_only_at_speed()
    {
        var treads = SnowFootprints.TreadsOf(Car);
        Assert.Equal(4, treads.Length);
        Assert.All(treads, w => Assert.InRange(w, 0.15f, 0.3f));
        Assert.Empty(SnowFootprints.TreadsOf("trailer:dry_van_48"));
        Assert.Empty(SnowFootprints.TreadsOf(null));

        // A walking pace: under every cell's threshold, so the pass only presses. A car crossing a cell presses
        // four treads by 8 m of its 64 m², and half of that is broken.
        var calm = Wind(0f);
        var slow = LitterField.Seed(new[] { Patch(0f, 0f, 8, 100) });
        float before = slow.CoverAt(12f, 100f);
        double end = Drive(slow, 0.5f, 1000.0);
        slow.Step(calm, null, end);
        float pressed = treads.Sum() * LitterField.DefaultCellMetres / (LitterField.DefaultCellMetres * LitterField.DefaultCellMetres);
        float after = slow.CoverAt(12f, 100f);
        _o.WriteLine($"cover {before:F3} -> {after:F3} at a walk ({1f - after / before:P1} broken, {LitterField.CrushSharePerPass * pressed:P1} expected); " +
                     $"crushed {slow.CrushedLastStep:F3}, thrown {slow.ThrownLastStep:F3}");
        Assert.Equal(1f - LitterField.CrushSharePerPass * pressed, after / before, 2);
        Assert.Equal(0f, slow.ThrownLastStep);
        Assert.Equal(0f, slow.AloftTotal);
        Assert.Equal(before, slow.CoverAt(4f, 100f));      // the next column is not under it

        // At 20 m/s it throws some behind it, and breaks less, the thrown share no longer lying under it.
        var fast = LitterField.Seed(new[] { Patch(0f, 0f, 8, 100) });
        end = Drive(fast, 20f, 1000.0);
        fast.Step(calm, null, end);
        _o.WriteLine($"at 20 m/s: thrown {fast.ThrownLastStep:F3} (lifted {fast.LiftedLastStep:F3}), crushed {fast.CrushedLastStep:F3}, aloft {fast.AloftTotal:F3}");
        Assert.True(fast.ThrownLastStep > 0f);
        Assert.True(fast.AloftTotal > 0f);
        Assert.InRange(fast.ThrownLastStep / slow.CrushedLastStep, 0.2f, 0.6f);
        Assert.True(fast.CrushedLastStep < slow.CrushedLastStep);

        // Pass after pass, a lane wears into the leaves.
        var lane = LitterField.Seed(new[] { Patch(0f, 0f, 8, 100) });
        double time = 1000.0;
        for (int car = 0; car < 30; car++) { time = Drive(lane, 0.5f, time, id: car) + 1.0; lane.Step(calm, null, time); }
        _o.WriteLine($"after 30 cars at a walk: cover {lane.CoverAt(12f, 100f):F3} of {before:F3}");
        Assert.InRange(lane.CoverAt(12f, 100f) / before, 0.15f, 0.35f);
    }

    [Fact]
    public void Wet_leaves_are_pressed_not_broken_and_a_jump_rolls_nothing()
    {
        var calm = Wind(0f);
        var wet = LitterField.Seed(new[] { Patch(0f, 0f, 8, 100) }, moisture: 1f);
        float before = wet.CoverAt(12f, 100f);
        double end = Drive(wet, 20f, 1000.0);
        var contacts = new List<TreadContact>();
        wet.ContactsInto(contacts);
        Assert.Empty(contacts);
        wet.Step(calm, null, end);
        Assert.Equal(before, wet.CoverAt(12f, 100f));
        Assert.Equal(0f, wet.ThrownLastStep + wet.CrushedLastStep);

        // A thing set down 100 m on in a twentieth of a second was moved, not driven: nothing under it is pressed.
        var dry = LitterField.Seed(new[] { Patch(0f, 0f, 8, 100) });
        var wheels = SnowFootprints.Of(Car, onFoot: false)!;
        var treads = SnowFootprints.TreadsOf(Car);
        dry.Roll(3, 1000.0, new Vector3(12f, 0f, 40f), Quaternion.Identity, wheels, treads);
        dry.Roll(3, 1000.05, new Vector3(12f, 0f, 140f), Quaternion.Identity, wheels, treads);
        dry.Step(calm, null, 1001.0);
        Assert.Equal(0f, dry.CrushedLastStep);
        Assert.Equal(before, dry.CoverAt(12f, 100f));
    }

    [Fact]
    public void A_contact_is_where_the_wheels_press_dry_leaves_now_and_goes_when_they_leave()
    {
        var field = LitterField.Seed(new[] { Patch(0f, 0f, 8, 100) });
        var wheels = SnowFootprints.Of(Car, onFoot: false)!;
        var treads = SnowFootprints.TreadsOf(Car);
        field.Roll(3, 1000.0, new Vector3(12f, 0f, 100f), Quaternion.Identity, wheels, treads);
        field.Roll(3, 1000.1, new Vector3(12f, 0f, 101f), Quaternion.Identity, wheels, treads);
        field.Rolled(1000.1);
        var contacts = new List<TreadContact>();
        field.ContactsInto(contacts);
        var contact = Assert.Single(contacts);
        float cover = field.CoverAt(12f, 100f);
        _o.WriteLine($"contact at ({contact.At.X:F2}, {contact.At.Z:F2}), spread {contact.SpreadMetres:F2} m, {contact.CoveredSquareMetresPerSecond:F2} m²/s");
        Assert.Equal(3, contact.Id);
        Assert.Equal(treads.Sum() * 10f * cover, contact.CoveredSquareMetresPerSecond, 2);
        Assert.Equal(12f, contact.At.X, 2);
        Assert.InRange(contact.SpreadMetres, 1f, 2.5f);

        // A round of rolls without it lets it go.
        field.Rolled(1000.1 + LitterField.ContactSeconds + 0.01);
        field.ContactsInto(contacts);
        Assert.Empty(contacts);
    }

    [Theory]
    [InlineData(12f, 2.55f, 3.2f, 12f)]
    [InlineData(20f, 1.8f, 1.45f, 4.6f)]
    [InlineData(30f, 2.5f, 4f, 16f)]
    [InlineData(14f, 1.8f, 1.45f, 4.6f, 0.8f)] // a car skidding, turned 46 degrees across its way
    public void AMoversAirIsUnderTheSpeedBeyondItsReach(float speed, float width, float height, float length,
                                                         float heading = 0f)
    {
        var mover = AirMover.Of(3, new Vector3(0f, 0.5f * height, 0f), new Vector3(width, height, length), heading,
                                new Vector3(0f, 0f, speed));
        var field = new AirField(AirField.SeedOf("litter"));
        field.Add(mover);
        var calm = Wind(0f);
        foreach (float threshold in new[] { LitterField.DryThresholdMin, LitterField.DryThresholdMax })
        {
            float reach = AirField.FeltWithin(mover, threshold);
            float most = 0f;
            foreach (float past in new[] { 0.25f, 2f, 6f, 15f })
                for (int a = 0; a < 720; a++)
                {
                    float angle = a * MathF.PI / 360f;
                    var at = new Vector3(MathF.Sin(angle) * (reach + past), LitterField.LiftHeightMetres,
                                         MathF.Cos(angle) * (reach + past));
                    most = MathF.Max(most, field.Sample(calm, at, LitterField.LiftHeightMetres, 0.0).Velocity.Length());
                    Assert.Equal(field.Sample(calm, at, LitterField.LiftHeightMetres, 0.0).Velocity, field.VelocityOf(at));
                }
            // Where Reaches says the air cannot reach a speed, it does not, at any speed asked.
            foreach (float asked in new[] { 0.25f * threshold, threshold })
            {
                float skipped = 0f;
                for (float x = -reach - 10f; x <= reach + 10f; x += 0.5f)
                    for (float z = -reach - 10f; z <= reach + 10f; z += 0.5f)
                    {
                        var at = new Vector3(x, LitterField.LiftHeightMetres, z);
                        if (!AirField.Reaches(mover, at, asked)) skipped = MathF.Max(skipped, field.VelocityOf(at).Length());
                    }
                Assert.True(skipped < asked, $"{skipped:F3} m/s where the air was said not to reach {asked:F2}");
            }
            float tail = field.Sample(calm, new Vector3(0f, LitterField.LiftHeightMetres, -0.5f * length - height),
                                      LitterField.LiftHeightMetres, 0.0).Velocity.Length();
            _o.WriteLine($"{speed} m/s, {width}x{height}x{length} m: over {threshold} m/s within {reach:F1} m; " +
                         $"{most:F2} m/s at most just past it, {tail:F2} a height behind the tail");
            Assert.True(most <= threshold, $"{most:F2} m/s past the reach");
            Assert.True(tail > threshold);
        }
    }

    [Fact]
    public void TheLayerIsDeterministic()
    {
        var a = LitterField.Seed(new[] { Patch(0f, 0f, 50, 50) });
        var b = LitterField.Seed(new[] { Patch(0f, 0f, 50, 50) });
        var wind = WindWeather.Steady(7.3f, 210f, 0.35f);
        for (int i = 0; i < 8; i++)
        {
            a.Step(wind, null, 2000.0 + i);
            b.Step(wind, null, 2000.0 + i);
        }
        for (float x = 2f; x < 100f; x += 7f)
            for (float z = 2f; z < 100f; z += 11f)
            {
                a.TryAt(x, z, out _, out float ca, out float da, out float ma, out float aa);
                b.TryAt(x, z, out _, out float cb, out float db, out float mb, out float ab);
                Assert.Equal(ca, cb); Assert.Equal(da, db); Assert.Equal(ma, mb); Assert.Equal(aa, ab);
            }
    }

    [Fact]
    public void TheServerSeedsFromTheGroundsLandCover()
    {
        var world = World.Create();
        var heights = new float[25];
        var cells = new byte[16];
        Array.Fill(cells, (byte)0);
        var terrain = TerrainTiles.Component(5, 2f, heights, out float baseY, cells, new[] { "Foliage" });
        TerrainTiles.Spawn(world, 0f, 0f, baseY, terrain);
        var litter = new LitterSystem();
        var field = litter.SeedNow("city", world);
        _o.WriteLine($"{field.LitterCells} cells seeded from a 10 x 10 m tile of tree cover");
        Assert.True(field.LitterCells > 0);
        Assert.True(field.TryAt(5f, 5f, out var kind, out _, out _, out _, out _));
        Assert.Equal(LitterKind.LeafLitter, kind);
    }

    [Fact]
    public void ACrownDropsItsLitterUnderItAndDownTheDrift()
    {
        // A park tree's leafy box: 8 m across, 8 m deep, its middle 7 m up.
        var crown = LeafSource.Of(new Vector3(100f, 7f, 100f), Quaternion.Identity, new Vector3(8f, 8f, 8f));
        var field = LitterField.Seed(Array.Empty<GroundPatch>(), new[] { crown });
        float under = field.CoverAt(100f, 100f), drift = field.CoverAt(100f, 110f), past = field.CoverAt(100f, 120f);
        _o.WriteLine($"cover under the crown {under:F2}, 6 m past its drip line {drift:F2}, 16 m past {past:F2}; " +
                     $"{field.LitterCells} cells, reach {crown.Reach:F0} m");
        Assert.Equal(1f, under);
        Assert.InRange(drift, 0.3f, 0.7f);
        Assert.Equal(0f, past);
        // The most any source gives a cell, not their sum, and in any order.
        var hedge = LeafSource.Of(new Vector3(104f, 0.9f, 100f), Quaternion.Identity, new Vector3(0.8f, 1.8f, 23f));
        var ab = LitterField.Seed(Array.Empty<GroundPatch>(), new[] { crown, hedge });
        var ba = LitterField.Seed(Array.Empty<GroundPatch>(), new[] { hedge, crown });
        Assert.Equal(ab.LitterCells, ba.LitterCells);
        for (float x = 80f; x <= 120f; x += 4f)
            for (float z = 80f; z <= 120f; z += 4f)
            {
                Assert.Equal(ab.CoverAt(x, z), ba.CoverAt(x, z));
                Assert.InRange(ab.CoverAt(x, z), 0f, 1f);
            }
    }

    [Fact]
    public void TheCitysParkTreesDropLitterTheClientLaysToo()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        Assert.True(maps.TryGetMap("city", out World world, out _, out _, out _));
        var server = new LitterSystem().SeedNow("city", world);
        var snapshot = new WorldSnapshot();
        foreach (var def in EntityDefinitionFactory.StaticDefinitions(world))
            snapshot.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
        var client = ClientAudioSystem.SeedLitter(snapshot);
        // Elm Park's trees stand at (-385, 180), (-355, 175), (-338, 170), (-310, 190) and (-388, 210), x east, z north.
        foreach (var (x, z) in new[] { (-385f, 180f), (-355f, 175f), (-338f, 170f), (-310f, 190f), (-388f, 210f) })
        {
            _o.WriteLine($"under the tree at ({x}, {z}): server {server.CoverAt(x, z):F2}, client {client.CoverAt(x, z):F2}");
            Assert.True(server.CoverAt(x, z) >= 0.5f);
        }
        _o.WriteLine($"{server.LitterCells} litter cells on the city, the client {client.LitterCells}");
        Assert.Equal(server.LitterCells, client.LitterCells);
        for (float x = -440f; x <= -260f; x += 4f)
            for (float z = 120f; z <= 240f; z += 4f)
                Assert.Equal(server.CoverAt(x, z), client.CoverAt(x, z));
        // Calder Avenue at x 200 east is 62 m from the nearest tree.
        Assert.Equal(0f, server.CoverAt(200f, 0f));
    }

    [Fact]
    public void TheStepCostsUnderTheBudgetOnACitysCover()
    {
        // A kilometre square of tree cover: 250 x 250 cells of the layer.
        var field = LitterField.Seed(new[] { Patch(0f, 0f, 500, 500) });
        var wind = WindWeather.Steady(6.5f, 250f, 0.3f);
        field.Step(wind, null, 1000.0);
        const int reps = 8;
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < reps; i++) field.Step(wind, null, 1001.0 + i);
        clock.Stop();
        double ms = clock.Elapsed.TotalMilliseconds / reps;
        _o.WriteLine($"{field.LitterCells} litter cells over a kilometre: {ms:F2} ms a step, aloft {field.AloftTotal:F2}");
        Assert.True(ms < 4.0, $"{ms:F2} ms a step is past the tick's budget");

        // Twenty buses at 15 m/s inside the cover, more than a client hears at once (AirFeed keeps those within
        // 80 m of the ear), in a breeze just under the leaves' thresholds, where a wake tips cells tens of metres
        // back: about a millisecond a bus, measured 16-29 ms for the twenty, once a second off the tick's thread.
        var buses = Enumerable.Range(0, 20)
            .Select(b => AirMover.Of(b, new Vector3(100f + 40f * b, 1.6f, 200f + 30f * b), new Vector3(2.55f, 3.2f, 12f),
                                     0.3f * b, 15f * new Vector3(MathF.Sin(0.3f * b), 0f, MathF.Cos(0.3f * b))))
            .ToArray();
        field.Step(wind, null, 2000.0, movers: buses);
        clock.Restart();
        for (int i = 0; i < reps; i++) field.Step(wind, null, 2001.0 + i, movers: buses);
        clock.Stop();
        double withBuses = clock.Elapsed.TotalMilliseconds / reps;
        _o.WriteLine($"with twenty buses: {withBuses:F2} ms a step");
        Assert.True(withBuses < ms + 40.0, $"{withBuses - ms:F2} ms for the buses' air, past two a bus");
    }
}
