using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Acoustics;
using OpenFPS.Materials;

namespace OpenFPS.Tests;

/// <summary>
/// Rooms measured from the walls (docs/GEOMETRY.md 2.7, 12.6): a flood from each room's point through the space the
/// solids leave, stopped by walls, floors, ceilings, shut door leaves, openings and the open sky.
/// </summary>
public class RoomFloodTests
{
    private static Surface S(Vector3 size) => EntityGeometry.SurfaceOf("Concrete", size, 0, 0, false, 0, 0, false, false, false);

    private static SolidSpec Box(int id, Vector3 lo, Vector3 hi) => Box(id, lo, hi, Quaternion.Identity);

    /// <summary>A box from its corners, turned by <paramref name="q"/> about the world's middle.</summary>
    private static SolidSpec Box(int id, Vector3 lo, Vector3 hi, Quaternion q)
    {
        var size = hi - lo;
        return SolidSpec.Of(id, Vector3.Transform((lo + hi) * 0.5f, q), q, size, S(size), null);
    }

    private static List<SolidSpec> Turned(List<SolidSpec> solids, Quaternion q)
        => solids.Select(s => s with { Position = Vector3.Transform(s.Position, q), Rotation = q * s.Rotation }).ToList();

    /// <summary>A room 4 by 3 m inside, 2.7 m high, walls 0.25 thick, a floor and a ceiling; <paramref name="gap"/>
    /// a doorway 1 m wide in its south wall, <paramref name="leaf"/> a 5 cm door leaf shut in it.</summary>
    private static List<SolidSpec> Room(bool gap = false, bool leaf = false, float bay = 0f)
    {
        int id = 1;
        var s = new List<SolidSpec>
        {
            Box(id++, new Vector3(-10, -0.2f, -10), new Vector3(10, 0, 10)),                 // floor
            Box(id++, new Vector3(-2.25f, 2.7f, -1.75f), new Vector3(2.25f + bay, 2.9f, 1.75f)),   // ceiling
            Box(id++, new Vector3(-2.25f, 0, 1.5f), new Vector3(2.25f + bay, 2.7f, 1.75f)),      // north
            Box(id++, new Vector3(-2.25f, 0, -1.5f), new Vector3(-2, 2.7f, 1.5f)),               // west
        };
        if (bay > 0)
        {
            // East wall with a bay: the room reaches bay metres further east between z -1 and 1.
            s.Add(Box(id++, new Vector3(2, 0, -1.5f), new Vector3(2.25f, 2.7f, -1f)));
            s.Add(Box(id++, new Vector3(2, 0, 1f), new Vector3(2.25f, 2.7f, 1.5f)));
            s.Add(Box(id++, new Vector3(2 + bay, 0, -1.25f), new Vector3(2.25f + bay, 2.7f, 1.25f)));
            s.Add(Box(id++, new Vector3(2.25f, 0, -1.25f), new Vector3(2 + bay, 2.7f, -1f)));
            s.Add(Box(id++, new Vector3(2.25f, 0, 1f), new Vector3(2 + bay, 2.7f, 1.25f)));
        }
        else s.Add(Box(id++, new Vector3(2, 0, -1.5f), new Vector3(2.25f, 2.7f, 1.5f)));
        if (gap)
        {
            s.Add(Box(id++, new Vector3(-2.25f, 0, -1.75f), new Vector3(-0.5f, 2.7f, -1.5f)));
            s.Add(Box(id++, new Vector3(0.5f, 0, -1.75f), new Vector3(2.25f + bay, 2.7f, -1.5f)));
            s.Add(Box(id++, new Vector3(-0.5f, 2.1f, -1.75f), new Vector3(0.5f, 2.7f, -1.5f)));
            if (leaf) s.Add(Box(id++, new Vector3(-0.5f, 0, -1.65f), new Vector3(0.5f, 2.1f, -1.6f)));
        }
        else s.Add(Box(id++, new Vector3(-2.25f, 0, -1.75f), new Vector3(2.25f + bay, 2.7f, -1.5f)));
        return s;
    }

    private static TriangleWorld World(List<SolidSpec> solids) => new TriangleWorldBuilder(250f).Build(solids, Array.Empty<SolidSpec>());

    private static readonly Vector3 Origin = new(-100, -50, -100);

    private static RoomFlood.Seed Hint(int id = 500) => new(id, new Vector3(0, 1.35f, 0), new Vector3(4, 2.7f, 3), Quaternion.Identity);

    [Fact]
    public void A_closed_room_is_its_inside()
    {
        var rooms = RoomFlood.Flood(World(Room()), new[] { Hint() }, Origin);
        var r = rooms[500];
        Assert.False(r.Open);
        Assert.False(r.Unseeded);
        // Less the cells that hold its floor and ceiling, and the quantisation of the quarter-metre cells.
        Assert.InRange(r.Volume, 4 * 3 * 2.7f * 0.8f, 4 * 3 * 2.7f * 1.05f);
        Assert.All(r.Cells, p => Assert.True(MathF.Abs(p.X) < 2 && MathF.Abs(p.Z) < 1.5f && p.Y > 0 && p.Y < 2.7f));
    }

    [Fact]
    public void A_bay_beyond_the_box_is_part_of_the_room()
    {
        var closed = RoomFlood.Flood(World(Room()), new[] { Hint() }, Origin)[500];
        var r = RoomFlood.Flood(World(Room(bay: 1.5f)), new[] { Hint() }, Origin)[500];
        Assert.False(r.Open);
        Assert.Contains(r.Cells, p => p.X > 3f);
        Assert.DoesNotContain(r.Cells, p => p.X > 3.5f);
        // The bay's 1.5 by 2 m, less the quantisation of the cells.
        Assert.InRange(r.Volume - closed.Volume, 1.5f * 2f * 2.5f * 0.6f, 1.5f * 2f * 2.7f * 1.1f);
    }

    [Fact]
    public void An_open_doorway_lets_it_meet_the_sky_and_a_shut_leaf_does_not()
    {
        var open = RoomFlood.Flood(World(Room(gap: true)), new[] { Hint() }, Origin)[500];
        Assert.True(open.Open);
        Assert.Contains(open.OpenAt, p => p.Z < -1.75f);
        Assert.Contains(open.Cells, p => p.Z < -1.5f);                        // the doorway, under the ceiling
        Assert.All(open.Cells, p => Assert.True(p.Z > -1.75f));               // and nothing under the sky
        var shut = RoomFlood.Flood(World(Room(gap: true, leaf: true)), new[] { Hint() }, Origin)[500];
        Assert.False(shut.Open);
        Assert.DoesNotContain(shut.Cells, p => p.Z < -1.75f);
    }

    /// <summary>The doorway with no leaf as an opening to the outdoors, 1 m wide and 2.1 m high in a wall 25 cm thick.</summary>
    private static RoomFlood.Barrier Doorway(int id = 900)
        => new(id, new Vector3(0, 1.05f, -1.625f), new Vector3(1f, 2.1f, 0.25f), Quaternion.Identity, Outdoors: true);

    [Fact]
    public void An_opening_is_framed_as_the_air_met_it()
    {
        var barriers = new[] { Doorway() };
        var cells = RoomCells.From(RoomFlood.Flood(World(Room(gap: true)), new[] { Hint() }, Origin, barriers), barriers);
        var f = Assert.Single(cells.Openings);
        Assert.Equal((900, 500), (f.Opening, f.Room));
        Assert.InRange(f.Size.X, 0.95f, 1.01f);
        Assert.InRange(f.Size.Y, 2.0f, 2.11f);
        Assert.InRange(f.Area, 1.0f * 2.1f * 0.85f, 1.0f * 2.1f * 1.01f);
        Assert.InRange(Vector3.Distance(f.Centre, new Vector3(0, 1.05f, -1.625f)), 0f, 0.2f);
    }

    [Fact]
    public void A_post_in_an_opening_parts_it_in_two()
    {
        var solids = Room(gap: true);
        solids.Add(Box(90, new Vector3(0f, 0, -1.75f), new Vector3(0.25f, 2.1f, -1.5f)));
        var barriers = new[] { Doorway() };
        var cells = RoomCells.From(RoomFlood.Flood(World(solids), new[] { Hint() }, Origin, barriers), barriers);
        Assert.Equal(2, cells.Openings.Count);
        Assert.All(cells.Openings, f => Assert.Equal(900, f.Opening));
        // Biggest first: the half metre west of the post, then the quarter east of it.
        Assert.InRange(cells.Openings[0].Size.X, 0.45f, 0.51f);
        Assert.InRange(cells.Openings[1].Size.X, 0.2f, 0.26f);
        Assert.True(cells.Openings[0].Centre.X < 0f && cells.Openings[1].Centre.X > 0.25f);
    }

    [Fact]
    public void Where_a_room_meets_the_sky_with_no_opening_there_the_flood_frames_one()
    {
        var cells = RoomCells.From(RoomFlood.Flood(World(Room(gap: true)), new[] { Hint() }, Origin), Array.Empty<RoomFlood.Barrier>());
        var f = Assert.Single(cells.Openings);
        Assert.Equal((0, 500), (f.Opening, f.Room));
        // Facing south out of the doorway, the doorway's size.
        Assert.True(Vector3.Transform(Vector3.UnitZ, f.Rotation).Z < -0.99f);
        Assert.InRange(f.Area, 1.0f * 2.1f * 0.85f, 1.0f * 2.1f * 1.01f);
    }

    [Fact]
    public void Its_cells_say_which_room_a_point_is_in_and_a_cache_floods_only_what_changed()
    {
        var world = World(Room(gap: true));
        var cache = new RoomFlood.Cache();
        var rooms = RoomFlood.Flood(world, new[] { Hint() }, Origin, cache: cache);
        Assert.Equal(1, cache.Misses);
        var cells = RoomCells.From(rooms);
        Assert.Contains(500, cells.Flooded);
        Assert.All(rooms[500].Cells.Concat(rooms[500].Edge), p => Assert.True(cells.TryRoomAt(p, out int id) && id == 500));
        Assert.True(cells.TryRoomAt(new Vector3(1.9f, 2.5f, 1.4f), out _));       // a hand's width from two walls
        Assert.False(cells.TryRoomAt(new Vector3(0, 1, 5f), out _));             // out in the street
        Assert.False(cells.TryRoomAt(new Vector3(0, 1, -1.5f - 1.25f - 0.5f), out _));
        var again = RoomFlood.Flood(world, new[] { Hint() }, Origin, cache: cache);
        Assert.Equal((1, 0), (cache.Hits, cache.Misses));
        Assert.Same(rooms[500], again[500]);
        // The leaf shut: the walls round the room changed, so it floods again.
        RoomFlood.Flood(World(Room(gap: true, leaf: true)), new[] { Hint() }, Origin, cache: cache);
        Assert.Equal((0, 1), (cache.Hits, cache.Misses));
    }

    [Fact]
    public void Kept_scratch_gives_the_same_answers_on_a_run_of_maps()
    {
        // A run of maps flooded twice: each with no cache (its scratch goes when the flood ends) and each with one
        // cache kept across the run (the scratch of the flood before, dirty, is cleared and read again). Every room,
        // lining, cell, span and opening must be the same to the bit, including the walls' cells.
        string dir = Path.Combine(Path.GetTempPath(), "openfps-scratch-" + Guid.NewGuid().ToString("N"));
        string maps = Path.Combine(dir, "maps");
        Directory.CreateDirectory(maps);
        try
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "maps", "city.json"), Path.Combine(maps, "city.json"));
            var m = new MapManager(new MapRepository(maps), new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs")));
            m.Initialize();
            Assert.True(m.TryGetMap("city", out var ecs, out _, out _, out _));
            Assert.True(m.TryGetMapData("city", out var data));
            Assert.True(m.TryGetGeometry("city", out var geometry));
            var cityDefs = EntityDefinitionFactory.StaticDefinitions(ecs);
            var citySeeds = new List<RoomFlood.Seed>();
            foreach (var def in cityDefs)
                if (def.Region.IsIndoor && def.Region.RoomSize.X > 0f && def.Region.RoomSize.Y > 0f && def.Region.RoomSize.Z > 0f)
                    citySeeds.Add(new RoomFlood.Seed(def.EntityId, def.Transform.Position, def.Region.RoomSize, def.Transform.Rotation));
            citySeeds.Sort((a, b) => a.Id.CompareTo(b.Id));
            var cityBars = EntityAcoustics.FloodBarriers(cityDefs);
            Vector3 cityOrigin = data.MinBound;

            var small = World(Room(gap: true));
            var bay = World(Room(bay: 3f));
            var smallSeeds = new[] { Hint() };
            var mapsToFlood = new (TriangleWorld World, RoomFlood.Seed[] Seeds, RoomFlood.Barrier[] Bars)[]
            {
                (small, smallSeeds, Array.Empty<RoomFlood.Barrier>()),
                (bay, smallSeeds, Array.Empty<RoomFlood.Barrier>()),
                (bay, smallSeeds, Array.Empty<RoomFlood.Barrier>()),   // the same map twice: a miss, then the cache
                (geometry.World, citySeeds.ToArray(), cityBars.ToArray()),
                (small, smallSeeds, Array.Empty<RoomFlood.Barrier>()),  // a smaller map after the city
            };

            var fresh = new List<(Dictionary<int, RoomFlood.Room> Rooms, RoomCells Cells)>();
            foreach (var (world, seeds, bars) in mapsToFlood)
            {
                var rooms = RoomFlood.Flood(world, seeds, cityOrigin, bars, threads: 4, measure: true);
                fresh.Add((rooms, RoomCells.From(rooms, bars)));
            }

            var keptCache = new RoomFlood.Cache();
            var kept = new List<(Dictionary<int, RoomFlood.Room> Rooms, RoomCells Cells)>();
            int hitsOnTheSecondFlood = 0;
            foreach (var (world, seeds, bars) in mapsToFlood)
            {
                var rooms = RoomFlood.Flood(world, seeds, cityOrigin, bars, threads: 4, measure: true, cache: keptCache);
                kept.Add((rooms, RoomCells.From(rooms, bars)));
                if (kept.Count == 3) hitsOnTheSecondFlood = keptCache.Hits;
            }

            for (int i = 0; i < mapsToFlood.Length; i++)
            {
                SameFlood(fresh[i].Rooms, kept[i].Rooms);
                SameCells(fresh[i].Cells, kept[i].Cells);
            }
            // The map flooded twice from the cache is the same answer; the city came after it, the small map after the city.
            SameFlood(kept[1].Rooms, kept[2].Rooms);
            Assert.True(hitsOnTheSecondFlood > 0 && keptCache.Misses > 0);
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    private static void SameFlood(Dictionary<int, RoomFlood.Room> a, Dictionary<int, RoomFlood.Room> b)
    {
        Assert.Equal(a.Count, b.Count);
        foreach (var (id, x) in a)
        {
            Assert.True(b.TryGetValue(id, out var y), $"room {id} missing");
            Assert.Equal(x.Id, y.Id);
            Assert.Equal(FB(x.Origin.X), FB(y.Origin.X));
            Assert.Equal(FB(x.Origin.Y), FB(y.Origin.Y));
            Assert.Equal(FB(x.Origin.Z), FB(y.Origin.Z));
            Assert.Equal(FB(x.Seed.X), FB(y.Seed.X));
            Assert.Equal(FB(x.Seed.Y), FB(y.Seed.Y));
            Assert.Equal(FB(x.Seed.Z), FB(y.Seed.Z));
            Assert.Equal(x.AirRuns, y.AirRuns);
            Assert.Equal(x.EdgeRuns, y.EdgeRuns);
            Assert.Equal(x.AirCount, y.AirCount);
            Assert.Equal(x.EdgeCount, y.EdgeCount);
            Assert.Equal(x.Open, y.Open);
            Assert.Equal(x.Unseeded, y.Unseeded);
            Assert.Equal(x.TooBig, y.TooBig);
            Assert.Equal(x.OpenAt.Select(FB3), y.OpenAt.Select(FB3));
            Assert.Equal(x.Meets.OrderBy(v => v), y.Meets.OrderBy(v => v));
            Assert.Equal(x.Openings.OrderBy(v => v), y.Openings.OrderBy(v => v));
            Assert.Equal(x.OpeningCells, y.OpeningCells);
            Assert.Equal(x.SkyCells, y.SkyCells);
            Assert.Equal(FB(x.Volume), FB(y.Volume));
            SameLining(x.Lining, y.Lining);
        }
    }

    private static void SameLining(RoomFlood.Lining? a, RoomFlood.Lining? b)
    {
        Assert.Equal(a == null, b == null);
        if (a == null || b == null) return;
        for (int f = 0; f < 6; f++)
        {
            Assert.Equal(a.Surfaces[f].Count, b.Surfaces[f].Count);
            foreach (var (material, area) in a.Surfaces[f])
                Assert.Equal(FB(area), FB(b.Surfaces[f][material]));
            Assert.Equal(FB(a.Open[f]), FB(b.Open[f]));
            Assert.Equal(FB(a.Meets[f]), FB(b.Meets[f]));
        }
        Assert.Equal(FB(a.Volume), FB(b.Volume));
        Assert.Equal(FB3(a.Min), FB3(b.Min));
        Assert.Equal(FB3(a.Max), FB3(b.Max));
    }

    private static void SameCells(RoomCells a, RoomCells b)
    {
        Assert.Equal(a.Flooded.OrderBy(v => v), b.Flooded.OrderBy(v => v));
        Assert.Equal(a.SpanCount, b.SpanCount);
        var sa = new List<(int Room, int Y, int Z, int X0, int X1)>();
        var sb = new List<(int Room, int Y, int Z, int X0, int X1)>();
        a.ForEachSpan((room, y, z, x0, x1) => sa.Add((room, y, z, x0, x1)));
        b.ForEachSpan((room, y, z, x0, x1) => sb.Add((room, y, z, x0, x1)));
        Assert.Equal(sa, sb);
        Assert.Equal(FB3(a.Origin), FB3(b.Origin));
        foreach (var room in a.Flooded)
        {
            Assert.True(a.TryAir(room, out var alo, out var ahi, out float av));
            Assert.True(b.TryAir(room, out var blo, out var bhi, out float bv));
            Assert.Equal(FB3(alo), FB3(blo));
            Assert.Equal(FB3(ahi), FB3(bhi));
            Assert.Equal(FB(av), FB(bv));
            Assert.Equal(FB(a.FloorOf(room) ?? float.NaN), FB(b.FloorOf(room) ?? float.NaN));
            Assert.Equal(a.TryLining(room, out var al), b.TryLining(room, out var bl));
            if (al != null) SameLining(al, bl);
        }
        // A span's first cell is the room's air or its walls' cell: both answers say the same of it.
        foreach (var (room, y, z, x0, x1) in sa)
        {
            for (int x = x0; x <= x1; x += Math.Max(1, x1 - x0))
            {
                var p = RoomFlood.CentreOf(x, y, z, a.Origin);
                Assert.Equal(a.TryRoomAt(p, out int ar), b.TryRoomAt(p, out int br));
                Assert.Equal(ar, br);
                Assert.Equal(a.TryAirAt(p, out int aa), b.TryAirAt(p, out int ba));
                Assert.Equal(aa, ba);
            }
        }
        Assert.Equal(a.Openings.Count, b.Openings.Count);
        for (int i = 0; i < a.Openings.Count; i++)
        {
            var x = a.Openings[i];
            var y = b.Openings[i];
            Assert.Equal((x.Opening, x.Room), (y.Opening, y.Room));
            Assert.Equal(FB3(x.Centre), FB3(y.Centre));
            Assert.Equal((FB(x.Rotation.X), FB(x.Rotation.Y), FB(x.Rotation.Z), FB(x.Rotation.W)),
                         (FB(y.Rotation.X), FB(y.Rotation.Y), FB(y.Rotation.Z), FB(y.Rotation.W)));
            Assert.Equal(FB3(x.Size), FB3(y.Size));
            Assert.Equal(FB(x.Area), FB(y.Area));
        }
    }

    private static int FB(float v) => BitConverter.SingleToInt32Bits(v);
    private static (int, int, int) FB3(Vector3 v) => (FB(v.X), FB(v.Y), FB(v.Z));

    [Fact]
    public void Two_rooms_through_an_archway_share_it_by_distance()
    {
        // The room with its south doorway open, and a second room south of it of the same size.
        var solids = Room(gap: true);
        int id = 100;
        solids.Add(Box(id++, new Vector3(-2.25f, 2.7f, -5f), new Vector3(2.25f, 2.9f, -1.75f)));
        solids.Add(Box(id++, new Vector3(-2.25f, 0, -5f), new Vector3(2.25f, 2.7f, -4.75f)));
        solids.Add(Box(id++, new Vector3(-2.25f, 0, -4.75f), new Vector3(-2, 2.7f, -1.75f)));
        solids.Add(Box(id++, new Vector3(2, 0, -4.75f), new Vector3(2.25f, 2.7f, -1.75f)));
        var south = new RoomFlood.Seed(600, new Vector3(0, 1.35f, -3.25f), new Vector3(4, 2.7f, 3), Quaternion.Identity);
        var rooms = RoomFlood.Flood(World(solids), new[] { Hint(), south }, Origin);
        var a = rooms[500].Cells.ToHashSet();
        Assert.DoesNotContain(rooms[600].Cells, a.Contains);
        Assert.InRange(rooms[500].Volume + rooms[600].Volume, 2 * 4 * 3 * 2.7f * 0.55f, 2 * 4 * 3 * 2.7f * 1.05f);
    }

    [Fact]
    public void A_middle_in_a_column_moves_aside_and_one_in_a_block_cannot_start()
    {
        var solids = Room();
        solids.Add(Box(77, new Vector3(-0.15f, 0, -0.15f), new Vector3(0.15f, 2.7f, 0.15f)));
        Assert.False(RoomFlood.Flood(World(solids), new[] { Hint() }, Origin)[500].Unseeded);
        var block = Room();
        block.Add(Box(78, new Vector3(-2f, 0, -1.5f), new Vector3(2f, 2.7f, 1.5f)));
        Assert.True(RoomFlood.Flood(World(block), new[] { Hint() }, Origin)[500].Unseeded);
    }

    [Fact]
    public void A_bay_deeper_than_the_margin_is_still_the_room_s()
    {
        // 3 m deep, past the metre the room may reach: closed in by walls, so the room's, and not open.
        var r = RoomFlood.Flood(World(Room(bay: 3f)), new[] { Hint() }, Origin)[500];
        Assert.False(r.Open);
        Assert.Contains(r.Cells, p => p.X > 4.5f);
        Assert.DoesNotContain(r.Cells, p => p.X > 5f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.07f)]
    [InlineData(0.13f)]
    [InlineData(0.2f)]
    public void A_hall_a_metre_wide_keeps_its_air(float shift)
    {
        // 1.1 m between walls a quarter metre thick, 5 m long, under a 6 cm ceiling: wherever the grid falls.
        float x0 = shift, x1 = shift + 1.1f;
        var solids = new List<SolidSpec>
        {
            Box(1, new Vector3(-10, -0.2f, -10), new Vector3(10, 0, 10)),
            Box(2, new Vector3(x0 - 0.25f, 2.6f, -2.75f), new Vector3(x1 + 0.25f, 2.66f, 2.75f)),
            Box(3, new Vector3(x0 - 0.25f, 0, -2.75f), new Vector3(x0, 2.6f, 2.75f)),
            Box(4, new Vector3(x1, 0, -2.75f), new Vector3(x1 + 0.25f, 2.6f, 2.75f)),
            Box(5, new Vector3(x0, 0, -2.75f), new Vector3(x1, 2.6f, -2.5f)),
            Box(6, new Vector3(x0, 0, 2.5f), new Vector3(x1, 2.6f, 2.75f)),
        };
        var hint = new RoomFlood.Seed(500, new Vector3((x0 + x1) / 2, 1.3f, 0), new Vector3(1.1f, 2.6f, 5f), Quaternion.Identity);
        var r = RoomFlood.Flood(World(solids), new[] { hint }, Origin)[500];
        Assert.False(r.Open);
        Assert.False(r.Unseeded);
        // Three to five quarter-metre cells across its 1.1 m, as the grid falls, less its floor's and ceiling's.
        Assert.InRange(r.Volume, 0.75f * 1.1f * 2.6f * 5f * 0.8f, 1.25f * 2.6f * 5f);
        var across = r.Cells.GroupBy(p => (MathF.Round(p.Y, 3), MathF.Round(p.Z, 3))).Select(g => g.Count()).ToList();
        Assert.True(across.Max() >= 3);
    }

    [Theory]
    [InlineData(5f)]
    [InlineData(17f)]
    [InlineData(30f)]
    [InlineData(45f)]
    [InlineData(61f)]
    [InlineData(83f)]
    public void A_shut_leaf_stops_it_whatever_the_wall_s_angle(float degrees)
    {
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * MathF.PI / 180f);
        var hint = Hint() with { Centre = Vector3.Transform(Hint().Centre, q), Rotation = q };
        var shut = RoomFlood.Flood(World(Turned(Room(gap: true, leaf: true), q)), new[] { hint }, Origin)[500];
        Assert.False(shut.Open);
        Assert.False(shut.Unseeded);
        var open = RoomFlood.Flood(World(Turned(Room(gap: true), q)), new[] { hint }, Origin)[500];
        Assert.True(open.Open);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(30f)]
    [InlineData(45f)]
    public void A_room_measures_its_volume_faces_and_what_lines_them_whatever_its_angle(float degrees)
    {
        // The 4 by 3 by 2.7 m room with a carpet 1 cm thick laid on its concrete floor: 32.4 m3; the floor and the
        // ceiling 12 m2 each, north and south 10.8, east and west 8.1.
        var solids = Room();
        var carpet = new Vector3(4f, 0.01f, 3f);
        solids.Add(SolidSpec.Of(80, new Vector3(0, 0.005f, 0), Quaternion.Identity, carpet,
                                EntityGeometry.SurfaceOf("Carpet", carpet, 0, 0, false, 0, 0, false, false, false), null));
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * MathF.PI / 180f);
        var hint = Hint() with { Centre = Vector3.Transform(Hint().Centre, q), Rotation = q };
        var r = RoomFlood.Flood(World(Turned(solids, q)), new[] { hint }, Origin, measure: true)[500];
        var lining = r.Lining;
        Assert.NotNull(lining);
        Assert.InRange(lining!.Volume, 32.4f * 0.95f, 32.4f * 1.05f);
        float[] want = { 12f, 12f, 10.8f, 10.8f, 8.1f, 8.1f };
        string seen = string.Join(" ", Enumerable.Range(0, 6).Select(i => $"{lining.Lined(i):F2}")) + $", volume {lining.Volume:F2}";
        // Each face within 7 % square to the grid; turned, a ray at a corner answers for faces of both walls (1 m
        // cubes), so a wall can take a few tenths of its neighbour's area, and only their sum is held to 5 %.
        float each = degrees == 0f ? 0.07f : 0.15f;
        for (int f = 0; f < 6; f++)
            Assert.True(MathF.Abs(lining.Lined(f) / want[f] - 1f) <= each, $"face {f}: {seen}");
        Assert.True(MathF.Abs(Enumerable.Range(2, 4).Sum(lining.Lined) / 37.8f - 1f) <= 0.05f, $"walls: {seen}");
        // The carpet, not the slab under it, is what the floor is; the walls are the concrete they are.
        Assert.True(lining.Surfaces[0].GetValueOrDefault("Carpet") > 0.9f * lining.Lined(0));
        Assert.True(lining.Surfaces[2].GetValueOrDefault("Concrete") > 0.9f * lining.Lined(2));
        Assert.All(lining.Open, a => Assert.Equal(0f, a));

        // As the acoustics have it: the floor's material is carpet, and Sabine's time is the box's within a few per cent.
        AcousticRegistry.Initialize();
        AcousticRegistry.TryGetResonanceIndex("Concrete", out int concrete);
        AcousticRegistry.TryGetResonanceIndex("Carpet", out int carpetIndex);
        var box = new Room { IsIndoor = true, RoomSize = new Vector3(4, 2.7f, 3), Materials = new[] { carpetIndex, concrete, concrete, concrete, concrete, concrete } };
        var measured = RoomAcoustics.Measured(box, lining);
        Assert.True(RoomAcoustics.IsMeasured(measured));
        Assert.Equal(carpetIndex, measured.Materials[0]);
        Assert.Equal(concrete, measured.Materials[1]);
        Assert.InRange(RoomAcoustics.DecayMs(measured), RoomAcoustics.DecayMs(box) * 0.9f, RoomAcoustics.DecayMs(box) * 1.1f);
    }

    [Fact]
    public void Rooms_that_reach_the_same_air_past_their_margins_flood_as_one()
    {
        // A closed building 14 m long, a room's box at each end and 6 m of air no box holds between them: each box
        // grown by its margin stops 4 m short of the other's, so they start apart, and each reaches the middle past
        // its margin. Flooded apart, both took it; flooded as one, every cell is one room's.
        int id = 1;
        var solids = new List<SolidSpec>
        {
            Box(id++, new Vector3(-10, -0.2f, -10), new Vector3(10, 0, 10)),
            Box(id++, new Vector3(-7.25f, 2.7f, -1.75f), new Vector3(7.25f, 2.9f, 1.75f)),
            Box(id++, new Vector3(-7.25f, 0, 1.5f), new Vector3(7.25f, 2.7f, 1.75f)),
            Box(id++, new Vector3(-7.25f, 0, -1.75f), new Vector3(7.25f, 2.7f, -1.5f)),
            Box(id++, new Vector3(-7.25f, 0, -1.5f), new Vector3(-7f, 2.7f, 1.5f)),
            Box(id++, new Vector3(7f, 0, -1.5f), new Vector3(7.25f, 2.7f, 1.5f)),
        };
        var seeds = new[]
        {
            new RoomFlood.Seed(500, new Vector3(-5f, 1.35f, 0), new Vector3(4, 2.7f, 3), Quaternion.Identity),
            new RoomFlood.Seed(501, new Vector3(5f, 1.35f, 0), new Vector3(4, 2.7f, 3), Quaternion.Identity),
        };
        Assert.Equal(2, RoomFlood.Groups(seeds, Origin).Count);
        var rooms = RoomFlood.Flood(World(solids), seeds, Origin);
        var a = rooms[500].Cells.Select(p => RoomFlood.CellOf(p, Origin)).ToHashSet();
        var b = rooms[501].Cells.Select(p => RoomFlood.CellOf(p, Origin)).ToHashSet();
        Assert.Empty(a.Intersect(b));
        // Between them they hold the whole 14 by 3 m inside, the middle shared by distance.
        Assert.InRange((rooms[500].Volume + rooms[501].Volume) / (14f * 3f * 2.7f), 0.85f, 1.02f);
        Assert.InRange(rooms[500].Volume / rooms[501].Volume, 0.9f, 1.1f);
        Assert.Contains(501, rooms[500].Meets);
        var cells = RoomCells.From(rooms);
        Assert.True(cells.TryRoomAt(new Vector3(-1f, 1.3f, 0), out int left) && left == 500);
        Assert.True(cells.TryRoomAt(new Vector3(1f, 1.3f, 0), out int right) && right == 501);
    }

    [Fact]
    public void An_open_front_measures_as_open_and_the_air_outside_it_is_not_the_room()
    {
        // The room with its doorway open: the margin outside the door is under the sky, so it is not the room's
        // volume, and the doorway is an open part of the south face.
        var r = RoomFlood.Flood(World(Room(gap: true)), new[] { Hint() }, Origin, measure: true)[500];
        Assert.True(r.Open);
        var lining = r.Lining!;
        Assert.InRange(lining.Volume, 32.4f * 0.95f, 32.4f * 1.08f);
        Assert.InRange(lining.Open[3], 1.5f, 2.6f);   // the doorway, 1 by 2.1 m
        Assert.True(lining.Open[0] + lining.Open[1] + lining.Open[2] + lining.Open[4] + lining.Open[5] < 0.5f);
    }

    [Fact]
    public void A_roof_with_no_ceiling_under_it_closes_the_room_to_its_eaves()
    {
        // A barn's room: walls to 2.7 m and a hip roof straight on them, a wedge thinning to nothing at the eaves.
        var solids = Room().Where(s => s.Position.Y < 2.7f).ToList();
        var form = new ShapeSpec { Kind = ShapeKind.Roof, Style = RoofStyle.Hip, Outline = new[] { -2.25f, -1.75f, 2.25f, -1.75f, 2.25f, 1.75f, -2.25f, 1.75f } };
        var size = new Vector3(4.5f, 0.6f, 3.5f);
        solids.Add(SolidSpec.OfShape(90, new Vector3(0, 3.0f, 0), Quaternion.Identity, size, S(size), form, AcousticRegistry.IsGlass));
        var r = RoomFlood.Flood(World(solids), new[] { Hint() }, Origin)[500];
        Assert.False(r.Open);
        Assert.DoesNotContain(r.Cells, p => p.Y > 3.3f);
    }

    [Fact]
    public void The_city_s_rooms_are_closed_but_where_they_open_by_design_and_are_their_boxes()
    {
        string dir = Path.Combine(Path.GetTempPath(), "openfps-flood-" + Guid.NewGuid().ToString("N"));
        string maps = Path.Combine(dir, "maps");
        Directory.CreateDirectory(maps);
        try
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "maps", "city.json"), Path.Combine(maps, "city.json"));
            var m = new MapManager(new MapRepository(maps), new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs")));
            m.Initialize();
            Assert.True(m.TryGetMap("city", out var ecs, out _, out _, out _));
            Assert.True(m.TryGetMapData("city", out var data));
            Assert.True(m.TryGetGeometry("city", out var geometry));
            var g = Gate.Measure(geometry.World, ecs, data.MinBound);
            // Where a room opens to the outdoors (the car park's open sides, the tunnel's mouths, the hangar's front)
            // there is an opening, so none meets the sky.
            Assert.Empty(g.Open);
            Assert.True(g.MedianIou > 0.8, $"median IoU {g.MedianIou:F2}");

            // The server and a client sent the whole city put every point in the same room: the client floods
            // through a triangle world of what it is sent, as ClientWorldState does.
            var defs = EntityDefinitionFactory.StaticDefinitions(ecs);
            var statics = new List<SolidSpec>(); var movers = new List<SolidSpec>();
            foreach (var def in defs)
            {
                var role = EntityGeometry.RoleOf(def);
                if (role is GeometryRole.Static or GeometryRole.SightOnly) statics.Add(EntityGeometry.SpecOf(def, def.Transform, role));
                else if (role == GeometryRole.Mover) movers.Add(EntityGeometry.SpecOf(def, def.Transform, role));
            }
            var clientWorld = new TriangleWorldBuilder(250f).Build(statics, movers);
            var map = OpenFPS.Client.Core.ClientWorldState.BuildAcousticMap(defs, data.Size, data.MinBound, data.VoxelResolution,
                                                                            data.OcclusionFloor, streamed: false, report: false, geometry: clientWorld);
            Assert.NotNull(map.RoomCells);
            Assert.Equal(g.Rooms - g.Unseeded, map.RoomCells!.Flooded.Count);
            var snap = new WorldSnapshot { AcousticMap = map };
            foreach (var def in defs) snap.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
            var spatial = new OpenFPS.Client.Core.SpatialService();
            var rng = new Random(1);
            var differ = new List<string>();
            foreach (var def in defs.Where(d => d.Region.IsIndoor && d.Region.RoomSize.X > 0))
                for (int k = 0; k < 8; k++)
                {
                    var local = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f)
                                * (def.Region.RoomSize + new Vector3(2f));
                    var p = def.Transform.Position + Vector3.Transform(local, def.Transform.Rotation);
                    int server = MapManager.RegionAt(ecs, p), client = spatial.GetRegionAt(snap, p);
                    if (server != client) differ.Add($"{def.Region.FriendlyName} at {p}: server {server}, client {client}");
                }
            Assert.Empty(differ);
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}

/// <summary>Every indoor room of a loaded map flooded through its server's triangle world, stopped at its openings as a
/// load floods it, and set against its box.</summary>
internal static class Gate
{
    public sealed record Result(List<string> Open, int Unseeded, double MedianIou, int Rooms);

    public static Result Measure(TriangleWorld world, World ecs, Vector3 origin)
    {
        var seeds = new List<RoomFlood.Seed>();
        var names = new Dictionary<int, string>();
        ecs.Query(new QueryDescription().WithAll<Transform, RegionComponent>(), (Entity e, ref Transform t, ref RegionComponent r) =>
        {
            if (!r.IsIndoor || r.RoomSize.X <= 0f || r.RoomSize.Y <= 0f || r.RoomSize.Z <= 0f) return;
            seeds.Add(new RoomFlood.Seed(e.Id, t.Position, r.RoomSize, t.Rotation));
            names[e.Id] = r.FriendlyName ?? "";
        });
        seeds.Sort((a, b) => a.Id.CompareTo(b.Id));
        var rooms = RoomFlood.Flood(world, seeds, origin, EntityAcoustics.FloodBarriers(EntityDefinitionFactory.StaticDefinitions(ecs)), threads: 4);
        var ious = new List<double>();
        var open = new List<string>();
        int unseeded = 0;
        foreach (var s in seeds)
        {
            var room = rooms[s.Id];
            if (room.Unseeded) { unseeded++; continue; }
            if (room.Open) open.Add(room.OpenAt.Count > 0 ? $"{names[s.Id]} at {room.OpenAt[0]}" : names[s.Id]);
            var rot = s.Rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(s.Rotation);
            var inv = Quaternion.Conjugate(rot);
            var h = s.Size * 0.5f;
            bool InBox(Vector3 p) { var l = Vector3.Abs(Vector3.Transform(p - s.Centre, inv)); return l.X <= h.X && l.Y <= h.Y && l.Z <= h.Z; }
            long inBoth = room.Cells.Count(InBox), box = 0;
            var ext = Vector3.Abs(Vector3.Transform(new Vector3(h.X, 0, 0), rot)) + Vector3.Abs(Vector3.Transform(new Vector3(0, h.Y, 0), rot))
                      + Vector3.Abs(Vector3.Transform(new Vector3(0, 0, h.Z), rot));
            var (x0, y0, z0) = RoomFlood.CellOf(s.Centre - ext, origin);
            var (x1, y1, z1) = RoomFlood.CellOf(s.Centre + ext, origin);
            for (int z = z0; z <= z1; z++)
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        if (InBox(RoomFlood.CentreOf(x, y, z, origin))) box++;
            ious.Add((double)inBoth / Math.Max(1, room.AirCount + box - inBoth));
        }
        ious.Sort();
        return new Result(open, unseeded, ious.Count == 0 ? 0 : ious[ious.Count / 2], seeds.Count);
    }
}
