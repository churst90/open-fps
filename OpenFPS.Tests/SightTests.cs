using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Materials;

namespace OpenFPS.Tests;

/// <summary>
/// Sight (docs/LIVING_WORLD.md section 5): a line of sight with the two eyes' field of view and a range,
/// glass and open doorways letting it through, walls and closed doors not.
/// </summary>
public class SightTests
{
    private static readonly Vector3 Eye = new(0f, 1.6f, 0f);
    private static readonly Vector3 Facing = new(1f, 0f, 0f);

    private static WorldSnapshot World(params EntityDefinition[] solids)
    {
        AcousticRegistry.EnsureInitialized();
        var world = new WorldSnapshot();
        foreach (var d in solids)
            world.Entities[d.EntityId] = new EntitySnapshot { Id = d.EntityId, Definition = d, Transform = d.Transform };
        return world;
    }

    private static EntityDefinition Solid(int id, Vector3 at, Vector3 size, string material, Quaternion? rotation = null) => new()
    {
        EntityId = id,
        Type = EntityType.StaticObject,
        Transform = new Transform { Position = at, Rotation = rotation ?? Quaternion.Identity, Scale = Vector3.One },
        Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = true },
        Material = new MaterialComponent { Material = material },
    };

    [Fact]
    public void SeenAcrossAnOpenStreet()
    {
        var sight = new Sight(World());
        Assert.True(sight.CanSee(Eye, Facing, new Vector3(30f, 1.6f, 1f)));
    }

    [Fact]
    public void NotThroughAWall()
    {
        var sight = new Sight(World(Solid(1, new Vector3(5f, 1.5f, 0f), new Vector3(0.3f, 3f, 12f), "Brick")));
        Assert.False(sight.CanSee(Eye, Facing, new Vector3(10f, 1.6f, 0f)));
    }

    [Fact]
    public void SeenThroughAShopWindow()
    {
        var sight = new Sight(World(Solid(1, new Vector3(5f, 1.5f, 0f), new Vector3(0.05f, 3f, 12f), "Glass")));
        Assert.True(sight.CanSee(Eye, Facing, new Vector3(10f, 1.6f, 0f)));
    }

    [Fact]
    public void NotBehindTheViewer()
    {
        var sight = new Sight(World());
        Assert.False(sight.CanSee(Eye, Facing, new Vector3(-10f, 1.6f, 0f)));
    }

    [Fact]
    public void AnOpenDoorwayLetsSightThroughAndAShutDoorDoesNot()
    {
        var jambA = Solid(1, new Vector3(5f, 1.5f, -6f), new Vector3(0.3f, 3f, 11f), "Brick");
        var jambB = Solid(2, new Vector3(5f, 1.5f, 6f), new Vector3(0.3f, 3f, 11f), "Brick");
        var open = new Sight(World(jambA, jambB));
        Assert.True(open.CanSee(Eye, Facing, new Vector3(10f, 1.6f, 0f)));

        var leaf = Solid(3, new Vector3(5f, 1.1f, 0f), new Vector3(0.06f, 2.2f, 1.0f), "Wood");
        var shut = new Sight(World(jambA, jambB, leaf));
        Assert.False(shut.CanSee(Eye, Facing, new Vector3(10f, 1.6f, 0f)));
    }
}
