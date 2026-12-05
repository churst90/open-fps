using System.Diagnostics;
using System.Numerics;
using Arch.Core;
using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Session;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The edge warning (docs/OPEN_WORLD.md 7.4): the ground a second ahead of a walking body, on the city's
/// own geometry and through the client's own prediction. A roof or a platform warns once with its depth; a
/// kerb, a step and a flight are walked; water is its own words; standing still and the switch being off
/// are silent.
/// </summary>
[CollectionDefinition("EdgeWarnings", DisableParallelization = true)]
public sealed class EdgeWarningsCollection
{
}

[Collection("EdgeWarnings")]
public class EdgeWarningsTests : IClassFixture<EdgeWarningsTests.City>
{
    private readonly City _city;
    private readonly ITestOutputHelper _o;

    public EdgeWarningsTests(City city, ITestOutputHelper o)
    {
        _city = city;
        _o = o;
    }

    /// <summary>The city loaded once: its real definitions and the triangle world the client predicts on.</summary>
    public sealed class City
    {
        public readonly WorldSnapshot Snapshot;

        public City()
        {
            AcousticRegistry.Initialize();
            var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
            var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
            maps.Initialize();
            Assert.True(maps.TryGetMap("city", out var ecs, out _, out _, out _));
            Assert.True(maps.TryGetGeometry("city", out var geometry));
            var snap = new WorldSnapshot { Geometry = geometry.World, StaticGrid = new SpatialGrid<int>(10f) };
            foreach (var def in EntityDefinitionFactory.StaticDefinitions(ecs))
            {
                snap.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
                if (def.Type == EntityType.StaticObject && !def.Moves && def.Collider.IsSolid)
                    snap.StaticGrid.AddOverlapping(def.Transform.Position, def.Collider.Size, def.Transform.Rotation, def.EntityId, isStatic: true);
            }
            Snapshot = snap;
        }
    }

    private const float Dt = PhysicsConstants.FixedDeltaTime;

    /// <summary>A body walking the city one prediction tick at a time, the edge warning asked after each
    /// fresh step as the session asks it.</summary>
    private sealed class Walker
    {
        public readonly LocalPlayerState State = new();
        public readonly EdgeWarnings Edges = new();
        public readonly List<EdgeWarnings.Heard> Heard = new();
        public readonly List<(Vector3 At, EdgeWarnings.Heard Heard)> HeardAt = new();
        private readonly ClientPhysicsSystem _physics;
        private readonly PredictionReconciler _reconciler;
        private readonly WorldSnapshot _world;
        private long _seq;

        public Walker(WorldSnapshot world, Vector3 feet)
        {
            _world = world;
            State.Position = feet;
            State.Velocity = Vector3.Zero;
            State.Rotation = Quaternion.Identity;
            _physics = new ClientPhysicsSystem(State, new SpatialService())
            {
                OwnEntityId = 4242,
                MapMin = new Vector3(-2000f, -100f, -2000f),
                MapMax = new Vector3(2000f, 300f, 2000f),
            };
            _reconciler = new PredictionReconciler(State, _physics);
        }

        public void Walk(Vector3 direction, int ticks, UnitSystem units = UnitSystem.Metric, bool enabled = true)
        {
            for (int i = 0; i < ticks; i++)
            {
                var input = new ClientInputUpdate
                {
                    SequenceId = ++_seq,
                    DeltaTime = Dt,
                    MoveDirection = direction == Vector3.Zero ? Vector3.Zero : Vector3.Normalize(direction),
                };
                _reconciler.Step(input, _world, Dt);
                if (Edges.Update(_world, State.Position, State.Velocity, State.IsGrounded, false,
                                 _physics.OwnEntityId, enabled, units) is { } heard)
                {
                    Heard.Add(heard);
                    HeardAt.Add((State.Position, heard));
                }
            }
        }
    }

    /// <summary>The floor under a point no higher than <paramref name="top"/>: the floor a body there
    /// stands on, not a roof far over it.</summary>
    private static float Ground(WorldSnapshot world, float x, float z, float top = 3f)
        => GroundAhead.At(world, new Vector3(x, top, z), top, 4242).Height;

    // ── The words ───────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(6.0f, "6 metre drop")]
    [InlineData(2.0f, "2 metre drop")]
    [InlineData(1.9f, "2 metre drop")]
    [InlineData(1.5f, "1.5 metre drop")]
    [InlineData(1.25f, "1.5 metre drop")]
    [InlineData(0.6f, "0.5 metre drop")]
    public void MetricDepthsRoundToTheMetreOverTwoAndTheHalfUnder(float depth, string said)
        => Assert.Equal(said, EdgeWarnings.DepthWords(depth, UnitSystem.Metric));

    [Theory]
    [InlineData(6.0f, "20 foot drop")]
    [InlineData(0.61f, "2 foot drop")]
    [InlineData(0.4572f, "1.5 foot drop")]
    public void UsDepthsRoundInFeet(float depth, string said)
        => Assert.Equal(said, EdgeWarnings.DepthWords(depth, UnitSystem.US));

    [Fact]
    public void TheLongDropAndTheWaterHaveTheirOwnWords()
    {
        Assert.Equal("Edge ahead, a long drop", EdgeWarnings.Words(float.PositiveInfinity, false, UnitSystem.Metric));
        Assert.Equal("Edge ahead, a long drop", EdgeWarnings.Words(EdgeWarnings.LongDropMetres + 0.1f, true, UnitSystem.US));
        Assert.Equal("Edge ahead, water below", EdgeWarnings.Words(1.25f, true, UnitSystem.Metric));
    }

    /// <summary>The warning is in the player's units, not the engine's metres.</summary>
    [Fact]
    public void TheWarningSpeaksThePlayersUnits()
    {
        float feet = Ground(_city.Snapshot, -413f, 109.45f, 3f);
        var w = new Walker(_city.Snapshot, new Vector3(-413f, feet, 109.45f));
        w.Walk(new Vector3(1, 0, 0), 60, units: UnitSystem.US);
        var edge = Assert.Single(w.Heard);
        Assert.Equal("Edge ahead, 9 foot drop", edge.Line);
    }

    // ── A flat roof ─────────────────────────────────────────────────────────────────────────────

    /// <summary>49 Alder Street's flat roof is 2.8 m over its lawn, 11 by 8.5 m, and has no parapet: the
    /// nearest thing the city has to walking off a roof.</summary>
    [Fact]
    public void AFlatRoofWarnsOnceAtItsEdgeWithItsDepth()
    {
        float feet = Ground(_city.Snapshot, -413f, 109.45f, 3f);
        _o.WriteLine($"feet {feet:F3}");
        var w = new Walker(_city.Snapshot, new Vector3(-413f, feet, 109.45f));
        w.Walk(new Vector3(1, 0, 0), 60);
        foreach (var h in w.Heard) _o.WriteLine($"'{h.Line}' depth {h.DepthMetres:F2} look {h.LookMetres:F2} at end {w.State.Position}");
        var edge = Assert.Single(w.Heard);
        Assert.Equal("Edge ahead, 3 metre drop", edge.Line);
        Assert.InRange(edge.DepthMetres, 2.5f, 3.0f);
    }

    /// <summary>Brandt Court's roof is ringed by a 1.1 m parapet: the street below is not reachable, and
    /// walking at the parapet is not walking toward a drop.</summary>
    [Fact]
    public void AParapetIsNotAnEdge()
    {
        float feet = Ground(_city.Snapshot, -15f, 180f, 19f);
        _o.WriteLine($"feet {feet:F3}");
        Assert.InRange(feet, 18f, 18.5f);
        var w = new Walker(_city.Snapshot, new Vector3(-15f, feet, 180f));
        w.Walk(new Vector3(1, 0, 0), 40);
        foreach (var (at, h) in w.HeardAt) _o.WriteLine($"'{h.Line}' at {at}");
        _o.WriteLine($"ended {w.State.Position}");
        Assert.Empty(w.Heard);
    }

    /// <summary>Along the same roof's edge, then away and back: still one warning while the edge is under
    /// the same walk, and a new one only after three metres clear of it.</summary>
    [Fact]
    public void WalkingAlongAnEdgeWarnsOnceAndWalkingAwayAndBackWarnsAgain()
    {
        // The parking garage's roof is 8.25 m over the street and 84 m along its east edge, so walking
        // north along that edge has no other edge within the look.
        float feet = Ground(_city.Snapshot, -16f, 40f, 9f);
        var w = new Walker(_city.Snapshot, new Vector3(-16f, feet, 40f));

        w.Walk(new Vector3(1, 0, 0), 20);       // toward the east edge until it is said
        Assert.Single(w.Heard);

        w.Walk(new Vector3(0, 0, 1), 40);       // along the edge, six metres
        Assert.Single(w.Heard);

        w.Walk(new Vector3(-1, 0, 0), 40);      // well away from it
        w.Walk(new Vector3(1, 0, 0), 40);       // and back
        Assert.Equal(2, w.Heard.Count);
        foreach (var h in w.Heard) _o.WriteLine($"'{h.Line}' depth {h.DepthMetres:F2}");
    }

    /// <summary>Standing still at the edge says nothing, however long you stand: the warning is for
    /// walking toward a drop.</summary>
    [Fact]
    public void StandingStillNeverWarns()
    {
        float feet = Ground(_city.Snapshot, -413f, 109.45f, 3f);
        var w = new Walker(_city.Snapshot, new Vector3(-408.5f, feet, 109.45f));
        w.Walk(Vector3.Zero, 120);
        Assert.Empty(w.Heard);
        Assert.True(w.State.IsGrounded);
    }

    /// <summary>Off is silent.</summary>
    [Fact]
    public void TheSwitchOffIsSilent()
    {
        float feet = Ground(_city.Snapshot, -413f, 109.45f, 3f);
        var w = new Walker(_city.Snapshot, new Vector3(-413f, feet, 109.45f));
        w.Walk(new Vector3(1, 0, 0), 60, enabled: false);
        Assert.Empty(w.Heard);
    }

    /// <summary>
    /// Main Street's west sidewalk is 12 cm over the road (WalkSpike's kerb), the parking garage's ground
    /// floor 25 cm over the street through its open east side (a step), and Marlow Tower's flight of 19
    /// treads each 17 cm: all walkable, none an edge.
    /// </summary>
    [Fact]
    public void AKerbAStepAndAFlightNeverWarn()
    {
        float kerb = Ground(_city.Snapshot, -8.5f, 60f, 1f);
        _o.WriteLine($"kerb feet {kerb:F3}");
        var overKerb = new Walker(_city.Snapshot, new Vector3(-8.5f, kerb, 60f));
        overKerb.Walk(new Vector3(1, 0, 0), 60);
        Assert.Empty(overKerb.Heard);

        float step = Ground(_city.Snapshot, -14f, 23f, 1f);
        _o.WriteLine($"step feet {step:F3}");
        var overStep = new Walker(_city.Snapshot, new Vector3(-14f, step, 23f));
        overStep.Walk(new Vector3(1, 0, 0), 60);
        Assert.Empty(overStep.Heard);

        float landing = Ground(_city.Snapshot, -13.05f, -110.2f, 4f);
        _o.WriteLine($"landing feet {landing:F3}");
        var downFlight = new Walker(_city.Snapshot, new Vector3(-13.05f, landing, -110.2f));
        downFlight.Walk(new Vector3(0, 0, 1), 60);
        foreach (var (at, h) in downFlight.HeardAt) _o.WriteLine($"'{h.Line}' at {at}");
        Assert.Empty(downFlight.Heard);
    }

    /// <summary>The fountain bowl stands 1.6 m over the pool's open water: its edge says the water.</summary>
    [Fact]
    public void WaterBelowSaysSo()
    {
        float bowl = Ground(_city.Snapshot, -325f, 227f, 2f);
        _o.WriteLine($"bowl feet {bowl:F3}");
        Assert.InRange(bowl, 1.5f, 1.7f);
        var w = new Walker(_city.Snapshot, new Vector3(-325f, bowl, 227f));
        w.Walk(new Vector3(0, 0, 1), 12);
        foreach (var h in w.Heard) _o.WriteLine($"'{h.Line}' depth {h.DepthMetres:F2} material {h.Material}");
        var edge = Assert.Single(w.Heard);
        Assert.Equal("Edge ahead, water below", edge.Line);
        Assert.True(edge.Water);
    }

    // ── The setting ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheSettingIsOnByDefaultAndSaved()
    {
        var was = NavigationAids.EdgeWarnings;
        string dir = Path.Combine(Path.GetTempPath(), "openfps-edges-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "client.json");
        try
        {
            Assert.True(new ClientSettings().EdgeWarnings);

            NavigationAids.EdgeWarnings = false;
            new ClientSettings().Save(path);
            Assert.False(ClientSettings.Load(path).EdgeWarnings);

            File.WriteAllText(path, "{ \"Units\": \"metric\" }");
            var old = ClientSettings.Load(path);
            Assert.True(old.EdgeWarnings);
            old.ApplyNavigationAids();
            Assert.True(NavigationAids.EdgeWarnings);

            NavigationAids.EdgeWarnings = true;
            new ClientSettings().Save(path);
            Assert.True(ClientSettings.Load(path).EdgeWarnings);
        }
        finally
        {
            NavigationAids.EdgeWarnings = was;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void TheCommandSwitchesAndSaves()
    {
        var was = NavigationAids.EdgeWarnings;
        try
        {
            NavigationAids.EdgeWarnings = true;
            int saved = 0;
            string? said = ClientGameSession.NavigationAidCommand("edges", new[] { "off" }, () => saved++);
            Assert.False(NavigationAids.EdgeWarnings);
            Assert.Equal(1, saved);
            Assert.StartsWith("Edge warnings off", said);

            said = ClientGameSession.NavigationAidCommand("edges", new[] { "on" }, () => saved++);
            Assert.True(NavigationAids.EdgeWarnings);
            Assert.Equal(2, saved);
            Assert.StartsWith("Edge warnings on", said);

            Assert.Equal("Say /edges on or /edges off.",
                         ClientGameSession.NavigationAidCommand("edges", new[] { "maybe" }, () => saved++));
            Assert.Equal(2, saved);
        }
        finally { NavigationAids.EdgeWarnings = was; }
    }

    // ── Cost ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The look's cost on the city: one ground probe on the level, the path's 25 cm samples following a
    /// cliff or a flight. Budget: under 0.2 ms a frame (docs/OPEN_WORLD.md 7.4).
    /// </summary>
    [Fact]
    public void TheLookCostsLessThanAFrameOnTheCity()
    {
        // The ground probe itself, on the level and at the house roof's edge.
        var points = new[] { new Vector3(4f, 0.05f, 120f), new Vector3(-413f, 2.8f, 109.45f), new Vector3(-8.5f, 0.12f, 60f) };
        for (int i = 0; i < 100; i++)
            foreach (var p in points) GroundAhead.At(_city.Snapshot, p, p.Y + 0.4f, 4242);
        var watch = new Stopwatch();
        double queryTicks = 0;
        int queryCalls = 0;
        for (int i = 0; i < 2000; i++)
        {
            var p = points[i % points.Length];
            watch.Restart();
            GroundAhead.At(_city.Snapshot, p, p.Y + 0.4f, 4242);
            watch.Stop();
            queryTicks += watch.Elapsed.TotalMilliseconds; queryCalls++;
        }
        double queryMean = queryTicks / queryCalls;

        float street = Ground(_city.Snapshot, 4f, 120f, 1f);
        var flat = new EdgeWarnings();
        var at = new Vector3(4f, street, 120f);
        var velocity = new Vector3(0f, 0f, PhysicsConstants.WalkSpeed);
        for (int i = 0; i < 100; i++) flat.Update(_city.Snapshot, at, velocity, true, false, 4242, true, UnitSystem.Metric);
        double[] flatMs = new double[500];
        for (int i = 0; i < flatMs.Length; i++)
        {
            watch.Restart();
            flat.Update(_city.Snapshot, at, velocity, true, false, 4242, true, UnitSystem.Metric);
            watch.Stop();
            flatMs[i] = watch.Elapsed.TotalMilliseconds;
        }

        float roofFeet = Ground(_city.Snapshot, -413f, 109.45f, 3f);
        var cliff = new EdgeWarnings();
        var roof = new Vector3(-414f, roofFeet, 109.45f);
        // Warm the march and the blocking ray as well as the far probe.
        for (int i = 0; i < 60; i++)
        {
            roof.X += 0.05f;
            cliff.Update(_city.Snapshot, roof, velocity, true, false, 4242, true, UnitSystem.Metric);
        }
        double[] cliffMs = new double[500];
        for (int i = 0; i < cliffMs.Length; i++)
        {
            roof.X += 0.02f;
            watch.Restart();
            cliff.Update(_city.Snapshot, roof, velocity, true, false, 4242, true, UnitSystem.Metric);
            watch.Stop();
            cliffMs[i] = watch.Elapsed.TotalMilliseconds;
        }

        Array.Sort(flatMs); Array.Sort(cliffMs);
        double flatMean = flatMs.Average(), cliffMean = cliffMs.Average();
        double flatP95 = flatMs[(int)(flatMs.Length * 0.95)], cliffP95 = cliffMs[(int)(cliffMs.Length * 0.95)];
        _o.WriteLine($"ground query: mean {queryMean * 1000:F1} us over {queryCalls}; " +
                     $"rule level: mean {flatMean:F3} ms, p95 {flatP95:F3} ms; " +
                     $"rule edge: mean {cliffMean:F3} ms, p95 {cliffP95:F3} ms");
        Assert.True(queryMean < 0.2, $"ground query {queryMean:F3} ms a call");
        Assert.True(flatMean < 0.2, $"level {flatMean:F3} ms a look");
        Assert.True(cliffMean < 0.2, $"edge {cliffMean:F3} ms a look");
        Assert.True(cliffP95 < 0.2, $"edge p95 {cliffP95:F3} ms a look");
    }
}
