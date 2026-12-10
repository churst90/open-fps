using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Server.Core;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// An opening is counted once, at its true area: the room's lining takes it as Open and the routes add its S·tau, so
/// the lining must not hold what the routes hold (and the cells' frames must not lose a carpet or a lintel).
/// </summary>
public class OpeningCountedOnceTests
{
    private readonly ITestOutputHelper _o;
    public OpeningCountedOnceTests(ITestOutputHelper o) => _o = o;

    private static Surface S(string m, Vector3 size) => EntityGeometry.SurfaceOf(m, size, 0, 0, false, 0, 0, false, false, false);

    private static SolidSpec Box(int id, string m, Vector3 lo, Vector3 hi)
    {
        var size = hi - lo;
        return SolidSpec.Of(id, (lo + hi) * 0.5f, Quaternion.Identity, size, S(m, size), null);
    }

    /// <summary>A room 4 by 3 m inside, 2.7 m high, walls <paramref name="t"/> thick; a doorway
    /// <paramref name="w"/> wide and <paramref name="h"/> high in its south wall (none if w is 0).</summary>
    private static List<SolidSpec> House(float t, float w, float h, string wall = "Brick")
    {
        int id = 1;
        var s = new List<SolidSpec>
        {
            Box(id++, "Concrete", new Vector3(-10, -0.2f, -10), new Vector3(10, 0, 10)),
            Box(id++, "Concrete", new Vector3(-2 - t, 2.7f, -1.5f - t), new Vector3(2 + t, 2.9f, 1.5f + t)),
            Box(id++, wall, new Vector3(-2 - t, 0, 1.5f), new Vector3(2 + t, 2.7f, 1.5f + t)),
            Box(id++, wall, new Vector3(-2 - t, 0, -1.5f), new Vector3(-2, 2.7f, 1.5f)),
            Box(id++, wall, new Vector3(2, 0, -1.5f), new Vector3(2 + t, 2.7f, 1.5f)),
        };
        if (w <= 0f) s.Add(Box(id++, wall, new Vector3(-2 - t, 0, -1.5f - t), new Vector3(2 + t, 2.7f, -1.5f)));
        else
        {
            s.Add(Box(id++, wall, new Vector3(-2 - t, 0, -1.5f - t), new Vector3(-w / 2, 2.7f, -1.5f)));
            s.Add(Box(id++, wall, new Vector3(w / 2, 0, -1.5f - t), new Vector3(2 + t, 2.7f, -1.5f)));
            s.Add(Box(id++, wall, new Vector3(-w / 2, h, -1.5f - t), new Vector3(w / 2, 2.7f, -1.5f)));
        }
        return s;
    }

    private static readonly Vector3 Origin = new(-100, -50, -100);
    private static RoomFlood.Seed Hint() => new(500, new Vector3(0, 1.35f, 0), new Vector3(4, 2.7f, 3), Quaternion.Identity);

    private static List<SolidSpec> Turned(List<SolidSpec> solids, Quaternion q)
        => solids.Select(s => s with { Position = Vector3.Transform(s.Position, q), Rotation = q * s.Rotation }).ToList();

    private static (RoomFlood.Room Room, RoomCells Cells) Flood(List<SolidSpec> solids, RoomFlood.Barrier[]? barriers = null, float degrees = 0f)
    {
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * MathF.PI / 180f);
        var hint = Hint() with { Centre = Vector3.Transform(Hint().Centre, q), Rotation = q };
        var world = new TriangleWorldBuilder(250f).Build(Turned(solids, q), Array.Empty<SolidSpec>());
        var rooms = RoomFlood.Flood(world, new[] { hint }, Origin, barriers, measure: true);
        return (rooms[500], RoomCells.From(rooms, barriers));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(20f)]
    [InlineData(45f)]
    public void The_lining_holds_the_opening_once_and_at_its_true_area(float degrees)
    {
        AcousticRegistry.Initialize();
        var closed = Flood(House(0.25f, 0f, 2.1f), null, degrees).Room.Lining!;
        var open = Flood(House(0.25f, 1.0f, 2.1f), null, degrees).Room.Lining!;
        var box = new Room { IsIndoor = true, RoomSize = new Vector3(4, 2.7f, 3) };
        var m = RoomAcoustics.Measured(box, open);
        // The doorway is 2.1 m²: the cells lose the carpet's cell at the floor and a slanted plane's staircase must not add.
        Assert.InRange(open.Open.Sum(), 1.6f, 2.4f);
        // What is open is kept apart, and the lined absorption is less than the closed room's by the wall it lost.
        Assert.Equal(open.Open.Sum(), m.FaceOpen!.Sum(), 3);
        float lined = m.FaceAbsorption!.Sum(f => f.Y);
        float linedClosed = RoomAcoustics.Measured(box, closed).FaceAbsorption!.Sum(f => f.Y);
        Assert.True(lined < linedClosed, $"lined {lined} closed {linedClosed}");
        // The routes add each opening's S·tau to AbsorptionArea, so it holds the lining and no open.
        Assert.Equal(lined, RoomAcoustics.AbsorptionArea(m).Y, 3);
    }

    [Fact]
    public void A_barrier_doorway_is_framed_to_its_authored_height()
    {
        AcousticRegistry.Initialize();
        var barrier = new RoomFlood.Barrier(900, new Vector3(0, 1.04f, -1.5f - 0.05f), new Vector3(0.9f, 2.08f, 0.1f), Quaternion.Identity, true);
        var (room, cells) = Flood(House(0.10f, 0.9f, 2.08f), new[] { barrier });
        var frame = cells.Openings.Single(f => f.Opening == 900);
        Assert.InRange(frame.Size.Y, 2.06f, 2.1f);
        Assert.InRange(frame.Size.X, 0.88f, 0.92f);
        Assert.InRange(frame.Area, 1.7f, 1.9f);
    }

    [Fact]
    public void Measure_city()
    {
        AcousticRegistry.Initialize();
        var prefabs = new OpenFPS.Server.Repositories.PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new OpenFPS.Server.Repositories.MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        Assert.True(maps.TryGetMap("city", out var ecs, out Vector3 size, out _, out _));
        Assert.True(maps.TryGetMapData("city", out var data));
        var defs = EntityDefinitionFactory.StaticDefinitions(ecs);
        var world = new WorldSnapshot();
        foreach (var def in defs)
            world.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
        Assert.True(maps.TryGetGeometry("city", out var geometry));
        var floods = EntityAcoustics.RoomsByFlood(geometry.World, defs, data.MinBound, null, 4, measure: true);
        world.AcousticMap = EntityAcoustics.GenerateRegions(defs, size, data.MinBound, data.VoxelResolution, data.OcclusionFloor, floods: floods);
        var routes = new OpenFPS.Audio.Acoustics.SpatialAcoustics().RoutesFor(world)!;
        var byId = defs.ToDictionary(d => d.EntityId);
        int shown = 0;
        foreach (var (id, region) in world.AcousticMap.Regions.OrderBy(r => r.Key))
        {
            if (!floods.TryLining(id, out var lining)) continue;
            float open = lining.Open.Sum(), meets = lining.Meets.Sum();
            var ops = routes.Openings.Where(o => o.RegionA == id || o.RegionB == id).ToList();
            var outs = ops.Where(o => o.NodeA == OpeningRoutes.Outside || o.NodeB == OpeningRoutes.Outside || !routes.TryGetAbsorption(o.NodeA, out _) || !routes.TryGetAbsorption(o.NodeB, out _)).ToList();
            if (open <= 0f && outs.Count == 0) continue;
            routes.TryGetAbsorption(id, out var total);
            var a = RoomAcoustics.AbsorptionArea(region);
            float sTau = ops.Sum(o => o.Area * o.Tau.Y);
            float trueArea = 0f;
            foreach (var o in outs) trueArea += o.Id > 0 && byId.TryGetValue(o.Id, out var d) ? d.Collider.Size.X * d.Collider.Size.Y : o.Area;
            _o.WriteLine($"room {id} '{region.FriendlyName}' vol {lining.Volume:F1}: lining Open {open:F2} Meets {meets:F2}; openings to outdoors {outs.Count} area {outs.Sum(o => o.Area):F2} (authored/frame {trueArea:F2}); " +
                         $"all openings {ops.Count} S*tau {sTau:F2}; absorption mid: lining {a.Y:F2}, routes node {total.Y:F2}; " +
                         $"decay lining only {0.161f * lining.Volume / Math.Max(0.01f, a.Y):F2} s, lining less Open {0.161f * lining.Volume / Math.Max(0.01f, a.Y - open):F2} s, routes {0.161f * lining.Volume / Math.Max(0.01f, total.Y):F2} s");
            shown++;
        }
        _o.WriteLine($"{shown} rooms with openings to the outdoors");
    }

    /// <summary>The house with its south wall gone whole, and with <paramref name="east"/> its east wall too.</summary>
    private static List<SolidSpec> OpenSided(bool east)
    {
        var s = House(0.25f, 0f, 2.1f).Where(b => !(b.Position.Z < -1.5f && b.BoxSize.X > 4f)).ToList();
        return east ? s.Where(b => !(b.Position.X > 2f && MathF.Abs(b.BoxSize.Z - 3f) < 0.1f)).ToList() : s;
    }

    [Fact]
    public void Two_open_sides_meeting_at_a_corner_are_not_read_as_one_slanted_plane()
    {
        AcousticRegistry.Initialize();
        float side = Flood(OpenSided(false)).Room.Lining!.Open.Sum();
        float turned = Flood(OpenSided(false), null, 20f).Room.Lining!.Open.Sum();
        float corner = Flood(OpenSided(true)).Room.Lining!.Open.Sum();
        _o.WriteLine($"one side {side:F2}, turned 20 degrees {turned:F2}, two sides at a corner {corner:F2} m2");
        // The south side is 4 by 2.7 m; turned, its staircase still counts at the plane's true area.
        Assert.InRange(side, 10.4f, 12.6f);
        Assert.InRange(turned, side * 0.9f, side * 1.1f);
        // The east side adds its 3 by 2.7 m: as one 45-degree plane the two read about 15.
        Assert.True(corner >= side + 7.3f, $"corner {corner:F2} against one side {side:F2}");
    }
}
