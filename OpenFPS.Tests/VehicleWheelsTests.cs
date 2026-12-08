using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Sound;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The picture's wheels (docs/GRAPHICS.md 7.4, step 1): where a vehicle's chassis puts them, the spin the client
/// carries between the wire's states, and the meshes its tyre and rim are drawn with.
/// </summary>
public class VehicleWheelsTests
{
    [Theory]
    [InlineData("i4_economy")]
    [InlineData("school_bus")]
    [InlineData("nascar_v8")]
    [InlineData("sportbike")]
    public void Wheel_centres_are_at_the_chassis_axle_places_and_track(string preset)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var chassis = vehicle.Mechanics.Running;
        var fits = VehicleWheels.Of(vehicle);
        Assert.Equal(chassis.Axles.Sum(a => a.Wheels), fits.Length);
        int at = 0;
        foreach (var axle in chassis.Axles)
        {
            float half = 0.5f * axle.TrackMetres;
            var tyre = axle.Tyre;
            for (int side = 0; side < axle.Wheels; side++)
            {
                var f = fits[at++];
                Assert.Equal(axle.Z, f.Z, 5);
                Assert.Equal(axle.Wheels == 1 ? 0f : side == 0 ? -half : half, f.X, 5);
                Assert.Equal(tyre.UnloadedRadiusMetres, f.Y, 5);
                Assert.Equal(tyre.UnloadedRadiusMetres, f.Radius, 5);
                Assert.Equal(tyre.WidthMm / 1000f, f.Width, 5);
                Assert.Equal(tyre.RimInches * 0.0254f * 0.5f, f.RimRadius, 5);
                Assert.Equal(axle.Steered, f.Steered);
            }
        }
    }

    [Fact]
    public void A_wheel_after_a_second_turns_its_angular_speed()
        => Assert.Equal(0.5f + 20f, VehicleWheels.Spin(0.5f, 20f, 1f), 3);

    /// <summary>A snapshot of a car with its wire's wheels, so the client's own laws can be read from what it
    /// hands the picture.</summary>
    private static WorldSnapshot Car(float angularSpeed, float swivel, int id = 7)
    {
        var def = new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(1.95f, 1.3f, 5.1f), IsSolid = false },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = "engine:nascar_v8" },
        };
        var snap = new WorldSnapshot();
        var wheels = new WheelState[4];
        for (int i = 0; i < wheels.Length; i++)
            wheels[i] = WheelState.Encode(4000f, angularSpeed, 0f, 0f, 0, 0f, swivel: i < 2 ? swivel : 0f);
        snap.DynamicEntities.Add(new EntitySnapshot
        {
            Id = id, Definition = def, Transform = new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity },
            Wheels = wheels,
        });
        return snap;
    }

    [Fact]
    public void The_client_carries_a_wheels_angle_between_states()
    {
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        var snap = Car(angularSpeed: 3f, swivel: 0f);
        var first = graphics.BodiesOf(snap, ownId: -1, eye: Vector3.Zero, nowSeconds: 10.0).Single();
        var second = graphics.BodiesOf(snap, ownId: -1, eye: Vector3.Zero, nowSeconds: 11.0).Single();
        Assert.NotNull(first.Wheels);
        Assert.Equal(4, first.Wheels!.Count);
        for (int i = 0; i < 4; i++)
            Assert.Equal(first.Wheels[i].Spin + 3f, second.Wheels![i].Spin, 3);
    }

    [Fact]
    public void The_stock_cars_tyres_stand_proud_of_its_shell()
    {
        // The picture test's side view sees a wheel's outer face only where it is in front of the body's side.
        var vehicle = MachineRegistry.VehicleFor("nascar_v8");
        var shell = MachineRegistry.Shell("nascar_v8").Shell.Mesh;
        foreach (var f in VehicleWheels.Of(vehicle))
            Assert.True(MathF.Abs(f.X) + 0.5f * f.Width > shell.BoundsMax.X,
                        $"a wheel at x {f.X:F2}, {f.Width:F2} wide, is inside the shell's {shell.BoundsMax.X:F2}");
    }

    [Fact]
    public void A_wheels_tyre_and_rim_are_meshes_of_its_size()
    {
        var shape = Wheels.Geometry.Of(0.35f, 0.25f, 0.23f);
        Assert.Equal(0, shape.TyreIndices.Length % 3);
        Assert.Equal(0, shape.RimIndices.Length % 3);
        static float Radius(Vector3 p) => MathF.Sqrt(p.Y * p.Y + p.Z * p.Z);
        Assert.Equal(0.35f, shape.TyrePositions.Max(Radius), 3);
        Assert.True(shape.TyrePositions.Min(Radius) >= 0.229f, "the tyre's hole is the rim's radius");
        // The rim's caps fill the tyre's hole, a little over it so no gap shows through.
        Assert.InRange(shape.RimPositions.Max(Radius), 0.23f, 0.233f);
        // A tyre's sidewalls face along the axle, outward.
        Assert.Contains(shape.TyreNormals, n => n.X > 0.99f);
        Assert.Contains(shape.TyreNormals, n => n.X < -0.99f);
    }
}
