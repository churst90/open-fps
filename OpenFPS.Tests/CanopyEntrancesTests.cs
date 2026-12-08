using System.Numerics;
using Arch.Core;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A canopy is a roof and every entrance is one of Alex's places, by rule (docs/SPECIAL_CASES_AUDIT.md,
/// "Canopies and every entrance (2026-12-03)"): the shipped maps' counts, and the cases each rule answers.
/// </summary>
public class CanopyEntrancesTests
{
    private readonly ITestOutputHelper _o;
    public CanopyEntrancesTests(ITestOutputHelper o) => _o = o;

    /// <summary>A map loaded as the server loads it, and as the client receives it.</summary>
    internal static (World Ecs, MapData Data, SpatialGrid<Entity> Grid, WorldSnapshot Snap) Load(string id)
    {
        if (id == "city")
        {
            AcousticRegistry.Initialize();
            var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")),
                                      new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs")));
            maps.Initialize();
            Assert.True(maps.TryGetMap(id, out var ecs, out _, out var grid, out _));
            Assert.True(maps.TryGetMapData(id, out var data));
            return (ecs, data, grid, RoofsAndEntrancesTests.ClientSnapshot(ecs, data));
        }
        using var places = new RealPlaceMapTests.Loaded();
        var p = places.Get(id);
        Assert.True(p.Manager.TryGetMap(id, out _, out _, out var placeGrid, out _));
        return (p.Ecs, p.Data, placeGrid, RoofsAndEntrancesTests.ClientSnapshot(p.Ecs, p.Data));
    }

    /// <summary>The tops a person can stand on, and how many the scope calls a roof.</summary>
    internal static (int Tops, int Roofs) Count(WorldSnapshot snap)
    {
        var spatial = new SpatialService();
        int tops = 0, roofs = 0;
        foreach (var (_, feet) in RoofsAndEntrancesTests.Tops(snap, spatial))
        {
            tops++;
            if (ScopeView.StandsOnRoof(snap, spatial, feet)) roofs++;
        }
        return (tops, roofs);
    }

    /// <summary>The places HauntFinder finds on a map, in its own order.</summary>
    internal static List<Haunt> PlacesFor(World ecs, MapData data, SpatialGrid<Entity> grid)
    {
        var view = ServerPeopleView.Of(ecs, grid);
        var net = Pavements.Build(Pavements.StripsOf(view));
        var solids = Pavements.SolidsOf(view);
        return HauntFinder.Find(view, data, net, solids);
    }

    /// <summary>The maps' tops and roofs, by the rule: unchanged where no canopy or sheltered floor is new.</summary>
    /// The places' tops grew on 2026-12-05 (ce96e1eb) by the concrete aprons laid under wheelie bins, prams and
    /// trolleys: ground a person stands on, never a roof. The city's grew on 2026-12-07 by City Hall: 25 floors,
    /// landings and forecourt, and its one roof.
    [Theory]
    [InlineData("city", 1466, 100)]
    [InlineData("albany_or", 13730, 1377)]
    [InlineData("magnolia_tx", 10952, 1030)]
    public void The_maps_roof_counts_are_what_the_rule_gives(string id, int tops, int roofs)
    {
        var loaded = Load(id);
        var (foundTops, foundRoofs) = Count(loaded.Snap);
        _o.WriteLine($"{id}: {foundTops} tops, {foundRoofs} roofs");
        Assert.Equal(tops, foundTops);
        Assert.Equal(roofs, foundRoofs);
    }

    /// <summary>Every house door is an entrance by what it joins, so a back door is one of Alex's places.</summary>
    [Fact]
    public void On_the_city_a_back_door_is_a_haunt()
    {
        var loaded = Load("city");
        var places = PlacesFor(loaded.Ecs, loaded.Data, loaded.Grid);
        _o.WriteLine($"city: {places.Count} places");
        foreach (var g in places.GroupBy(p => p.Kind).OrderBy(g => g.Key))
            _o.WriteLine($"  {g.Key}: {g.Count()}");
        Assert.Contains(places, h => h.Kind == HauntKind.Doorway && h.Name == "outside 1 Elm Street back door");
        Assert.Contains(places, h => h.Kind == HauntKind.Doorway && h.Name == "outside Hangar entrance");
    }

    // ── The roof rule's cases ─────────────────────────────────────────────────────────────────────

    private static void Static(WorldSnapshot snap, int id, Vector3 centre, Vector3 size, string material, string name)
    {
        var def = new EntityDefinition { EntityId = id, Type = EntityType.StaticObject };
        def.Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = true };
        def.Identity = new IdentityComponent { Name = name };
        def.Material = new MaterialComponent { Material = material };
        snap.Entities[id] = new EntitySnapshot { Id = id, Definition = def, Transform = new Transform { Position = centre, Rotation = Quaternion.Identity } };
    }

    private static void Room(WorldSnapshot snap, int id, Vector3 centre, Vector3 size, string name)
    {
        var def = new EntityDefinition { EntityId = id, Type = EntityType.StaticObject };
        def.Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = false };
        def.Region = new RegionComponent { FriendlyName = name, IsIndoor = true, RoomSize = size };
        def.Transform = new Transform { Position = centre, Rotation = Quaternion.Identity };
        snap.Entities[id] = new EntitySnapshot { Id = id, Definition = def, Transform = def.Transform };
        snap.RegionEntityIds.Add(id);
    }

    private static void Rooms(WorldSnapshot snap)
    {
        var defs = snap.Entities.Values.Select(e => e.Definition).ToList();
        var lo = new Vector3(float.MaxValue); var hi = new Vector3(float.MinValue);
        foreach (var e in snap.Entities.Values)
        {
            lo = Vector3.Min(lo, e.Transform.Position - e.Definition.Collider.Size);
            hi = Vector3.Max(hi, e.Transform.Position + e.Definition.Collider.Size);
        }
        snap.AcousticMap = EntityAcoustics.GenerateRegions(defs, hi - lo, lo, 1f, report: false);
    }

    /// <summary>A bus shelter's canopy over the pavement is a roof; a flat roof over a room still is; a slab with
    /// no floor under it within the deepest shelter is not; a wall's top is not; a suspended ceiling is not.</summary>
    [Fact]
    public void ACanopyIsARoof()
    {
        var snap = new WorldSnapshot();
        Static(snap, 10, new Vector3(0f, -0.05f, 0f), new Vector3(10f, 0.1f, 10f), "Asphalt", "Main Street");
        Static(snap, 11, new Vector3(0f, 2.5f, 0f), new Vector3(4f, 0.1f, 2f), "Metal", "Bus shelter roof");
        Static(snap, 12, new Vector3(30f, 8.5f, 0f), new Vector3(10f, 1f, 10f), "Concrete", "Car park canopy");
        Room(snap, 20, new Vector3(30f, 4.05f, 0f), new Vector3(10f, 7.9f, 10f), "Car park");
        Static(snap, 13, new Vector3(-30f, 2.5f, 0f), new Vector3(4f, 0.1f, 2f), "Metal", "Bus shelter roof");
        Static(snap, 14, new Vector3(0f, 1.5f, 20f), new Vector3(0.5f, 3f, 10f), "Brick", "Wall");
        Room(snap, 21, new Vector3(60f, 3f, 0f), new Vector3(10f, 6f, 10f), "Hall");
        Static(snap, 15, new Vector3(60f, 6.1f, 0f), new Vector3(10f, 0.1f, 10f), "Slate", "Roof");
        Static(snap, 16, new Vector3(60f, 2f, 0f), new Vector3(8f, 0.1f, 8f), "Plaster", "Ceiling");
        // The same rule's odd cases: a tree's crown, a bridge deck and two balconies.
        Static(snap, 30, new Vector3(90f, -0.05f, 0f), new Vector3(20f, 0.1f, 20f), "Grass", "Ground");
        Static(snap, 31, new Vector3(90f, 4.5f, 0f), new Vector3(6f, 0.3f, 6f), "Foliage", "Tree canopy");
        Static(snap, 32, new Vector3(120f, -0.05f, 0f), new Vector3(20f, 0.1f, 20f), "Asphalt", "Road");
        Static(snap, 33, new Vector3(120f, 4.2f, 0f), new Vector3(8f, 0.4f, 8f), "Concrete", "Bridge deck");
        Static(snap, 34, new Vector3(150f, 3f, 0f), new Vector3(4f, 0.2f, 4f), "Concrete", "Lower balcony");
        Static(snap, 35, new Vector3(150f, 6f, 0f), new Vector3(4f, 0.2f, 4f), "Concrete", "Upper balcony");
        Rooms(snap);
        var spatial = new SpatialService();
        Assert.True(ScopeView.StandsOnRoof(snap, spatial, new Vector3(0f, 2.56f, 0f)));
        Assert.True(ScopeView.StandsOnRoof(snap, spatial, new Vector3(30f, 9.01f, 0f)));
        Assert.False(ScopeView.StandsOnRoof(snap, spatial, new Vector3(-30f, 2.56f, 0f)));
        Assert.False(ScopeView.StandsOnRoof(snap, spatial, new Vector3(0f, 3.01f, 20f)));
        Assert.False(ScopeView.StandsOnRoof(snap, spatial, new Vector3(60f, 2.06f, 0f)));
        Assert.True(ScopeView.StandsOnRoof(snap, spatial, new Vector3(90f, 4.66f, 0f)));
        Assert.True(ScopeView.StandsOnRoof(snap, spatial, new Vector3(120f, 4.41f, 0f)));
        Assert.True(ScopeView.StandsOnRoof(snap, spatial, new Vector3(150f, 6.11f, 0f)));
        Assert.False(ScopeView.StandsOnRoof(snap, spatial, new Vector3(150f, 3.11f, 0f)));
    }

    // ── The entrance rule's cases ────────────────────────────────────────────────────────────────

    private sealed class TestEntranceWorld : IEntranceWorld
    {
        public Func<int, bool> Outdoors { get; init; } = _ => false;
        public Func<int, string?> RegionName { get; init; } = _ => null;
        public Func<Vector3, float, bool> Floor { get; init; } = (_, _) => true;

        bool IEntranceWorld.Outdoors(int regionId) => Outdoors(regionId);
        string? IEntranceWorld.RegionName(int regionId) => RegionName(regionId);
        bool IEntranceWorld.FloorNear(Vector3 above, float step, int ownId) => Floor(above, step);
    }

    private static EntranceBody Opening(bool door = false, bool exit = false, int a = 1, int b = -1)
        => new(1, "opening", exit, door, a, b, new Vector3(0f, 1.25f, 0f), Quaternion.Identity,
               new Vector3(4f, 2.5f, 0.2f));

    /// <summary>A door between a room and the open air is an entrance whatever its floor; an opening a person can
    /// walk through is one; a car park's open side over its parapet, with no floor on one side, is not; two rooms
    /// are not, and an exit beacon always is.</summary>
    [Fact]
    public void AnEntranceIsWhatAnOpeningJoins()
    {
        var world = new TestEntranceWorld
        {
            Outdoors = id => id < 0,
            RegionName = id => id == 1 ? "Car park" : null,
            Floor = (at, _) => at.Z > 0f,
        };
        Assert.True(Entrances.IsEntrance(world, Opening(door: true, a: 1, b: -1)));
        Assert.False(Entrances.IsEntrance(world, Opening(door: false, a: 1, b: -1)));
        Assert.False(Entrances.IsEntrance(world, Opening(door: false, a: 1, b: 2)));
        Assert.True(Entrances.IsEntrance(world, Opening(exit: true, a: 1, b: 1)));
        var through = new TestEntranceWorld
        {
            Outdoors = id => id < 0,
            RegionName = id => id == 1 ? "Car park" : null,
        };
        Assert.True(Entrances.IsEntrance(through, Opening(door: false, a: 1, b: -1)));
        Assert.Equal("Car park entrance", Entrances.Name(through, Opening(door: false, a: 1, b: -1)));
    }
}
