using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Physics;
using OpenFPS.Sound;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Walking at a slant into a wall slides you along it, and the sleeve is heard brushing it while the slide lasts
/// (Cody, 2026-12-10: "keep sliding, but hear it"). The walls are the bump tests' plasterboard panels and a street's
/// brick front as the city lays it, one box 78 m long.
/// </summary>
public class WallBrushTests
{
    private readonly ITestOutputHelper _o;
    public WallBrushTests(ITestOutputHelper o) => _o = o;

    private static EntitySnapshot Box(int id, Vector3 centre, Vector3 size, string material = "Plaster",
                                      EntityType type = EntityType.StaticObject)
        => new()
        {
            Id = id,
            Definition = new EntityDefinition
            {
                EntityId = id,
                Type = type,
                Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = true },
                Material = new MaterialComponent { Material = material },
            },
            Transform = new Transform { Position = centre, Rotation = Quaternion.Identity, Scale = Vector3.One },
        };

    /// <summary>A plasterboard panel (2 x 3 x 0.12) with its face toward -z at z = 3.</summary>
    private static EntitySnapshot Panel(int id, float x = 0f) => Box(id, new Vector3(x, 1.5f, 3.06f), new Vector3(2f, 3f, 0.12f));

    private static readonly Vector3 IntoWall = new(0, 0, -1);

    /// <summary>A walk at 45 degrees into the wall, as the collide-and-slide leaves it: the share into the wall taken
    /// away, the rest along it.</summary>
    private static (BodyContact Contact, Vector3 Velocity) Slanted(int id, float x = 0f)
    {
        float along = PhysicsConstants.WalkSpeed * MathF.Sqrt(0.5f);
        return (new BodyContact(id, IntoWall, along, PhysicsConstants.WalkSpeed, new Vector3(x, 0f, 2.63f)), new Vector3(along, 0f, 0f));
    }

    [Fact]
    public void ASlantedWalkBrushesAtItsSpeedAlongTheWall()
    {
        var panel = Panel(10);
        var (c, v) = Slanted(10);
        var b = new WallBrush().Update(c, panel, v, 0.0);
        Assert.NotNull(b);
        Assert.Equal(10, b!.Value.EntityId);
        Assert.Equal(PhysicsConstants.WalkSpeed * MathF.Sqrt(0.5f), b.Value.Slip, 3);
        Assert.InRange(b.Value.Where.Y, 1.2f, 1.5f);
        Assert.True(LooseContacts.TryParseKey(b.Value.Key, out var slide), b.Value.Key);
        _o.WriteLine(b.Value.Key);
        Assert.Equal("Plaster", slide.On.Floor.Material);
        Assert.Equal(WallBrush.SleeveMaterial, slide.On.ItemMaterial);
        Assert.Equal(WallBrush.SleeveKg, slide.On.ItemKg, 3);
        Assert.False(slide.On.OnGround);
        // Leaned on at the share of the walk aimed at the wall, in tenths.
        Assert.Equal(Earth.StandardGravity * 0.7f, slide.On.Gravity, 2);
    }

    [Fact]
    public void PushingStraightIntoAWallIsNoBrush()
    {
        var c = new BodyContact(10, IntoWall, PhysicsConstants.WalkSpeed, PhysicsConstants.WalkSpeed, new Vector3(0, 0, 2.63f));
        Assert.Null(new WallBrush().Update(c, Panel(10), Vector3.Zero, 0.0));
        Assert.Equal(0f, WallBrush.Slip(IntoWall, new Vector3(0, 0, -3f)), 4);
        // Only the level part counts: a fall down the face is no brush either.
        Assert.Equal(2f, WallBrush.Slip(IntoWall, new Vector3(2f, -5f, -3f)), 4);
    }

    [Fact]
    public void AStreetsBrickFrontIsHeardAsItsPanel()
    {
        // The whole front is one box, longer than any key may say: the brick between its joints is what rings.
        var front = Box(20, new Vector3(0, 6f, 3.175f), new Vector3(78f, 12f, 0.35f), "Brick");
        var (c, v) = Slanted(20);
        var b = new WallBrush().Update(c, front, v, 0.0);
        Assert.NotNull(b);
        Assert.True(LooseContacts.TryParseKey(b!.Value.Key, out var slide), b.Value.Key);
        Assert.Equal("Brick", slide.On.Floor.Material);
        Assert.True(slide.On.Floor.Length <= 0.35f * LooseContacts.JointSpacingPerThickness + 1e-3f);
    }

    [Fact]
    public void AlongAWallOfPanelsItIsOneSlide()
    {
        var brush = new WallBrush();
        string? key = null;
        for (int i = 0; i < 4; i++)
        {
            var (c, v) = Slanted(10 + i, 2f * i);
            var b = brush.Update(c, Panel(10 + i, 2f * i), v, i * 0.03);
            Assert.NotNull(b);
            Assert.Equal(10, b!.Value.EntityId);
            key ??= b.Value.Key;
            Assert.Equal(key, b.Value.Key);
        }
    }

    [Fact]
    public void SomebodyIsBumpedNeverBrushed()
    {
        var person = Box(50, new Vector3(0, 0.9f, 3.3f), PhysicsConstants.PlayerSize, PhysicsConstants.PersonMaterial, EntityType.Player);
        var (c, v) = Slanted(50);
        Assert.Null(new WallBrush().Update(c, person, v, 0.0));
    }

    [Fact]
    public void AStopEndsTheBrushWithinATenthOfASecond()
    {
        var brush = new WallBrush();
        var (c, v) = Slanted(10);
        Assert.NotNull(brush.Update(c, Panel(10), v, 0.0));
        // Stood still against it: no slip, no brush.
        Assert.Null(brush.Update(c, Panel(10), Vector3.Zero, 0.03));
        // A step lost within the hold goes on as the same slide; one after it starts over, on the wall now met.
        Assert.Equal(10, brush.Update(c, Panel(10), v, WallBrush.HeldSeconds * 0.9)!.Value.EntityId);
        var (later, lv) = Slanted(11, 2f);
        Assert.Equal(11, brush.Update(later, Panel(11, 2f), lv, WallBrush.HeldSeconds * 3)!.Value.EntityId);
    }
}
