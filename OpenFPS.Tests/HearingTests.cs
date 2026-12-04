using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Materials;

namespace OpenFPS.Tests;

/// <summary>
/// Hearing (docs/SOUND_LIBRARY_BOUNDARY.md 23): a source's level at an ear by the paths the player's ears
/// use — through the walls, by the openings, over the ground, the spreading and the air — and the many-ears
/// call that asks once from the source.
/// </summary>
public class HearingTests
{
    private static readonly Vector3 Source = new(-3f, 1.2f, 2.5f);
    private static readonly Vector3 Ear = new(3f, 1.2f, 2.5f);
    private static readonly SourceLevel Shot = new(140f, 140f, 140f);
    private const int RoomA = 1001, RoomB = 1002, Door = 1101, Wall = 1200;

    private static WorldSnapshot TwoRooms(bool door, bool open)
    {
        AcousticRegistry.EnsureInitialized();
        var defs = new List<EntityDefinition>();
        int id = 1;
        void Box(float x0, float x1, float y0, float y1, float z0, float z1, string material)
            => defs.Add(Solid(id++, new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2),
                              new Vector3(x1 - x0, y1 - y0, z1 - z0), Quaternion.Identity, material));
        // The ground and the two rooms' outer shells: a metre-thick brick wall between them.
        Box(-9, 9, -0.2f, 0, -8, 14, "Concrete");
        Box(-5.2f, 5.2f, 3f, 3.2f, -1, 7, "Concrete");         // the roof
        Box(-5.2f, -5f, 0, 3f, -1, 7, "Brick");
        Box(5f, 5.2f, 0, 3f, -1, 7, "Brick");
        Box(-5.2f, 5.2f, 0, 3f, -1, -0.8f, "Brick");
        Box(-5.2f, 5.2f, 0, 3f, 6.8f, 7, "Brick");
        // The shared wall, with a 1 m doorway at z 2..3.
        if (!door)
        {
            Box(-0.1f, 0.1f, 0, 3f, -0.8f, 6.8f, "Brick");
        }
        else
        {
            Box(-0.1f, 0.1f, 0, 3f, -0.8f, 2, "Brick");
            Box(-0.1f, 0.1f, 0, 3f, 3, 6.8f, "Brick");
            Box(-0.1f, 0.1f, 2.1f, 3f, 2, 3, "Brick");
            var shut = new Vector3(0f, 1.05f, 2.5f);
            var across = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
            var size = new Vector3(1.0f, 2.1f, 0.06f);
            var at = shut;
            var rot = across;
            if (open)
            {
                Vector3 hinge = shut + Vector3.Transform(new Vector3(size.X / 2, 0, 0), across);
                rot = across * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
                at = hinge + Vector3.Transform(new Vector3(-size.X / 2, 0, 0), rot);
            }
            var leaf = Solid(Door, at, size, rot, "Wood");
            leaf.Portal = new PortalComponent { RegionAId = RoomA, RegionBId = RoomB, OpeningCentre = shut, OpeningRotation = across };
            defs.Add(leaf);
        }

        int brick = AcousticRegistry.GetProperties("Brick").ResonanceIndex, concrete = AcousticRegistry.GetProperties("Concrete").ResonanceIndex;
        defs.Add(Region(RoomA, new Vector3(-2.5f, 1.5f, 3f), new Vector3(5f, 3f, 7f), new[] { concrete, concrete, brick, brick, brick, brick }));
        defs.Add(Region(RoomB, new Vector3(2.5f, 1.5f, 3f), new Vector3(5f, 3f, 7f), new[] { concrete, concrete, brick, brick, brick, brick }));

        var world = new WorldSnapshot();
        foreach (var d in defs)
            world.Entities[d.EntityId] = new EntitySnapshot { Id = d.EntityId, Definition = d, Transform = d.Transform };
        world.AcousticMap = EntityAcoustics.GenerateRegions(defs, new Vector3(100, 20, 100), new Vector3(-50, -5, -50));
        return world;
    }

    private static WorldSnapshot OpenAir()
    {
        var world = new WorldSnapshot();
        world.Temperature = 20f;
        world.Humidity = 0.5f;
        world.AirPressure = 1013.25f;
        world.AirAbsorptionMultiplier = 1f;
        return world;
    }

    private static EntityDefinition Solid(int id, Vector3 at, Vector3 size, Quaternion rot, string material) => new()
    {
        EntityId = id,
        Type = EntityType.StaticObject,
        Transform = new Transform { Position = at, Rotation = rot, Scale = Vector3.One },
        Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = true },
        Material = new MaterialComponent { Material = material },
    };

    private static EntityDefinition Region(int id, Vector3 at, Vector3 size, int[] materials) => new()
    {
        EntityId = id,
        Transform = new Transform { Position = at, Rotation = Quaternion.Identity },
        Region = new RegionComponent { FriendlyName = $"r{id}", RoomSize = size, Materials = materials, IsIndoor = true },
    };

    private static float Mid(in Heard h) => h.MidDb;

    [Fact]
    public void AnOpenDoorIsLouderThanAShutOneAndAShutOneThanTheWall()
    {
        var open = new Hearing(TwoRooms(door: true, open: true)).At(9001, Source, Shot, Ear);
        var shut = new Hearing(TwoRooms(door: true, open: false)).At(9001, Source, Shot, Ear);
        var wall = new Hearing(TwoRooms(door: false, open: false)).At(9001, Source, Shot, Ear);
        Assert.True(Mid(open) > Mid(shut), $"open {Mid(open):F1} dB, shut {Mid(shut):F1} dB");
        Assert.True(Mid(shut) > Mid(wall), $"shut {Mid(shut):F1} dB, wall {Mid(wall):F1} dB");
        Assert.True(open.Occlusion <= shut.Occlusion && shut.Occlusion <= wall.Occlusion + 0.2f,
                    $"occlusion {open.Occlusion:F2}, {shut.Occlusion:F2}, {wall.Occlusion:F2}");
    }

    [Fact]
    public void TheLevelFallsWithDistanceAsSpreadingAndAirSay()
    {
        var hearing = new Hearing(OpenAir());
        var two = hearing.At(-1, new Vector3(0, 1.2f, 0), Shot, new Vector3(2, 1.2f, 0));
        var eight = hearing.At(-1, new Vector3(0, 1.2f, 0), Shot, new Vector3(8, 1.2f, 0));
        float expected = 20f * MathF.Log10(8f / 2f);
        // The air takes a little more over the longer way; the two bands' difference is within a fifth of a dB.
        Assert.InRange(two.MidDb - eight.MidDb, expected, expected + 0.5f);
        Assert.InRange(two.Occlusion, 0f, 0.05f);
    }

    [Fact]
    public void TheShootersOwnBodyDoesNotBlockTheShot()
    {
        AcousticRegistry.EnsureInitialized();
        var clear = new WorldSnapshot();
        var blocked = new WorldSnapshot();
        var body = Solid(7001, new Vector3(0, 1.2f, 0), new Vector3(1.8f, 1.8f, 0.6f), Quaternion.Identity, "Concrete");
        blocked.Entities[body.EntityId] = new EntitySnapshot { Id = body.EntityId, Definition = body, Transform = body.Transform };
        var a = new Hearing(clear).At(7001, new Vector3(0, 1.2f, 0), Shot, new Vector3(12, 1.2f, 0));
        var b = new Hearing(blocked).At(7001, new Vector3(0, 1.2f, 0), Shot, new Vector3(12, 1.2f, 0));
        Assert.Equal(a.MidDb, b.MidDb, 3);
        Assert.Equal(a.Occlusion, b.Occlusion, 3);
    }

    [Fact]
    public void TheManyEarsAnswerIsTheOneEarAnswerForEveryEar()
    {
        var world = TwoRooms(door: true, open: false);
        var hearing = new Hearing(world);
        Vector3[] ears =
        {
            Ear, new(2f, 1.2f, 1f), new(-1f, 1.2f, 4.5f), new(4.5f, 1.2f, 5f), new(-4.5f, 1.2f, 1f),
        };
        var many = new Heard[ears.Length];
        hearing.At(9001, Source, Shot, ears, many);
        for (int i = 0; i < ears.Length; i++)
        {
            var one = hearing.At(9001, Source, Shot, ears[i]);
            Assert.Equal(one.LowDb, many[i].LowDb, 3);
            Assert.Equal(one.MidDb, many[i].MidDb, 3);
            Assert.Equal(one.HighDb, many[i].HighDb, 3);
            Assert.Equal(one.Occlusion, many[i].Occlusion, 3);
            Assert.Equal(one.From, many[i].From);
        }
    }
}
