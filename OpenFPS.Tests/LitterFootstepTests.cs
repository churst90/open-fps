using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Physics;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Litter heard and walked on (docs/PHYSICS_BOUNDARY.md 18.20, step 7): the client seeds the same layer
/// from its ground definitions, and a tyre on litter reads its top layer as the surface. With the lever
/// off no cover is read, so nothing changes.
/// </summary>
public class LitterFootstepTests
{
    private readonly ITestOutputHelper _o;
    public LitterFootstepTests(ITestOutputHelper o) => _o = o;

    private static EntityDefinition Ground(float x, float z, float size)
    {
        int cells = 4;
        return new EntityDefinition
        {
            EntityId = 1,
            Collider = new ColliderComponent { Shape = ColliderShape.Terrain },
            Terrain = new TerrainTileComponent
            {
                Posts = 5, Spacing = size / cells,
                HeightsCm = new short[25],
                Cells = new byte[cells * cells],
                Materials = new[] { "Foliage" },
            },
            Transform = new Transform { Position = new Vector3(x, 0f, z), Rotation = Quaternion.Identity },
        };
    }

    [Fact]
    public void TheClientSeedsTheLayerFromItsGroundDefinitions()
    {
        var snapshot = new WorldSnapshot();
        snapshot.Entities[1] = new EntitySnapshot { Id = 1, Definition = Ground(20f, 20f, 20f), Transform = new Transform { Position = new Vector3(20f, 0f, 20f) } };
        var litter = ClientAudioSystem.SeedLitter(snapshot);
        _o.WriteLine($"{litter.LitterCells} cells seeded on the client");
        Assert.True(litter.LitterCells > 0);
        Assert.True(litter.CoverAt(20f, 20f) > 0f);
    }

    [Fact]
    public void ATyreOnLitterReadsTheTopLayer()
    {
        var snapshot = Car("Dirt");
        var sources = new SnapshotSources();
        sources.Refill(snapshot);
        Assert.True(sources.TryGet(9, out var plain));
        Assert.Equal(RoadSurfaces.IndexOf("Dirt"), plain!.State.Wheels![0].Surface);

        sources.LitterCover = _ => 1f;
        sources.Refill(snapshot);
        Assert.True(sources.TryGet(9, out var littered));
        int leaves = RoadSurfaces.IndexOf("Gravel");
        Assert.NotEqual(0, leaves);
        _o.WriteLine($"a wheel on litter reads surface {littered!.State.Wheels![0].Surface} ({RoadSurfaces.NameOf(littered.State.Wheels[0].Surface)}), " +
                     $"stick-slip {RoadSurfaces.StickSlipOf(littered.State.Wheels[0].Surface):F1}");
        Assert.All(littered.State.Wheels!, w => Assert.Equal(leaves, w.Surface));

        sources.LitterCover = null;
        sources.Refill(snapshot);
        Assert.True(sources.TryGet(9, out var again));
        Assert.Equal(RoadSurfaces.IndexOf("Dirt"), again!.State.Wheels![0].Surface);
    }

    [Fact]
    public void LitterOnARoadLeavesTheRoadsSurface()
    {
        // Leaves on a carriageway or a floor are not built: there the ground's own material stands.
        var sources = new SnapshotSources { LitterCover = _ => 1f };
        var snapshot = Car("Asphalt");
        sources.Refill(snapshot);
        Assert.True(sources.TryGet(9, out var car));
        Assert.All(car!.State.Wheels!, w => Assert.Equal(RoadSurfaces.IndexOf("Asphalt"), w.Surface));
        Assert.True(LitterField.LiesOn("Grass"));
        Assert.True(LitterField.LiesOn("Dirt"));
        Assert.False(LitterField.LiesOn("Asphalt"));
        Assert.False(LitterField.LiesOn("Concrete"));
        Assert.False(LitterField.LiesOn("Wood"));
        Assert.False(LitterField.LiesOn("Carpet"));
        Assert.False(LitterField.LiesOn(""));
    }

    private static WorldSnapshot Car(string surface)
    {
        var snapshot = new WorldSnapshot();
        var wheels = new WheelState[4];
        for (int i = 0; i < wheels.Length; i++)
            wheels[i] = WheelState.Encode(4000f, 30f, 0f, 0f, RoadSurfaces.IndexOf(surface), 0.2f);
        snapshot.Entities[9] = new EntitySnapshot
        {
            Id = 9,
            Definition = new EntityDefinition
            {
                EntityId = 9,
                Collider = new ColliderComponent { Size = new Vector3(1.8f, 1.4f, 4.2f) },
            },
            Transform = new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity },
            Velocity = new Vector3(10f, 0f, 0f),
            Wheels = wheels,
        };
        return snapshot;
    }
}
