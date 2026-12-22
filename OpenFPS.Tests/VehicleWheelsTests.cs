using System.Numerics;
using Arch.Core;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The picture's wheels (docs/GRAPHICS.md 7.4, steps 1 to 3): where a vehicle's chassis puts them, the spin the
/// client carries between the wire's states, the lean its springs give, and the steering the server sends.
/// </summary>
public class VehicleWheelsTests
{
    private const float Dt = PhysicsConstants.FixedDeltaTime;

    /// <summary>The tyre size's step on the wire is 1/127 of a half turn, 1.4 degrees.</summary>
    private const float Step = MathF.PI / 127f;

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
                Assert.Equal(Math.Max(1, axle.TyresPerWheel), f.Tyres);
            }
        }
    }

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
    public void The_clients_steered_wheels_take_the_wires_swivel()
    {
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        var body = graphics.BodiesOf(Car(angularSpeed: 0f, swivel: 0.6f), ownId: -1, eye: Vector3.Zero).Single();
        var wheels = body.Wheels!;
        // Front axle first, left before right: the first two are the steered ones.
        foreach (int i in new[] { 0, 1 })
            Assert.InRange(MathF.Abs(wheels[i].Steer - 0.6f), 0f, MathF.PI / 127f);
        Assert.Equal(0f, wheels[2].Steer);
        Assert.Equal(0f, wheels[3].Steer);
        // A left swivel turns the wheel's forward direction to the left (the engine's -x).
        var turned = Vector3.Transform(Vector3.UnitZ, Wheels.Rotation(wheels[0]));
        Assert.True(turned.X < -0.5f, $"a left swivel points the wheel left: {turned}");
        // And the spin turns the top of the wheel forward.
        var spun = Wheels.Rotation(new Wheel(default, 0.35f, 0.3f, 0.23f, MathF.PI / 2f, 0f));
        Assert.True(Vector3.Transform(Vector3.UnitY, spun).Z > 0.9f, "the top of a forward-turning wheel goes forward");
    }

    [Fact]
    public void A_steered_wheels_swivel_round_trips_within_one_step()
    {
        foreach (float angle in new[] { 0.6f, -0.6f })
        {
            var wire = WheelState.Encode(4000f, 0f, 0f, 0f, 0, 0f, swivel: angle);
            Assert.InRange(MathF.Abs(wire.SwivelRad - angle), 0f, Step);
        }
    }

    private static (World World, SpatialGrid<Entity> Grid, Entity Car) Road()
    {
        var world = World.Create();
        var grid = new SpatialGrid<Entity>(10f);
        var floor = world.Create(new Transform { Position = new Vector3(0, -0.5f, 0), Rotation = Quaternion.Identity, Scale = Vector3.One },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(100, 1, 100), IsSolid = true },
            new MaterialComponent { Material = "Asphalt" });
        grid.AddOverlapping(new Vector3(0, -0.5f, 0), new Vector3(100, 1, 100), floor, isStatic: true);
        var profile = MachineRegistry.VehicleFor("i4_economy");
        var car = world.Create(
            new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One },
            new DriveComponent { Preset = "i4_economy", Speed = 5f, Steer = 1f, SteerTarget = 1f, EngineOn = true, EngineOnFor = 10f },
            new Velocity { Linear = new Vector3(0, 0, 5f) }, new MaterialComponent { Material = "Metal" },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(profile.WidthMetres, profile.HeightMetres, profile.LengthMetres), IsSolid = true });
        world.Create(new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One },
                     new OccupantComponent { RootEntityId = car.Id, SeatIndex = 0, Controls = true });
        return (world, grid, car);
    }

    [Fact]
    public void The_servers_wheels_at_full_lock_carry_the_lock_angle()
    {
        var (world, grid, car) = Road();
        try
        {
            DrivingSystem.Update(world, grid, new Vector3(-50, -10, -50), new Vector3(50, 50, 50), Dt);
            Assert.True(DrivingSystem.TryGetWheels(world, car, out var wire));
            var vehicle = MachineRegistry.VehicleFor("i4_economy");
            var chassis = vehicle.Mechanics.Running;
            var expected = new WheelDynamics(vehicle.Mechanics);
            expected.Step(0f, chassis.MaxSteerAngleRad, 0f);
            Assert.Equal(expected.Wheels.Length, wire!.Length);
            float most = 0f;
            int steered = 0;
            for (int i = 0; i < wire.Length; i++)
            {
                float want = expected.Wheels[i].Steered ? -expected.Wheels[i].SteerAngle : 0f;
                Assert.True(MathF.Abs(wire[i].SwivelRad - want) <= Step,
                            $"wheel {i}: the wire says {wire[i].SwivelRad:F3} rad, the physics {want:F3}");
                if (expected.Wheels[i].Steered) { steered++; most = MathF.Max(most, MathF.Abs(wire[i].SwivelRad)); }
            }
            Assert.True(steered > 0, "the car has steered wheels");
            Assert.True(most >= chassis.MaxSteerAngleRad - Step,
                        $"full lock is {chassis.MaxSteerAngleRad:F3} rad; the wire's most turned wheel is {most:F3}");
        }
        finally { World.Destroy(world); }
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
    public void The_trucks_steer_axle_is_single_and_its_tandem_axles_carry_duals()
    {
        var vehicle = MachineRegistry.VehicleFor("diesel_truck");
        var chassis = vehicle.Mechanics.Running;
        var fits = VehicleWheels.Of(vehicle);
        Assert.Equal(3, chassis.Axles.Length);
        Assert.Equal(6, fits.Length);
        Assert.All(fits.Where(f => MathF.Abs(f.Z - chassis.Axles[0].Z) < 1e-4f), f => Assert.Equal(1, f.Tyres));
        foreach (var axle in chassis.Axles.Skip(1))
            Assert.All(fits.Where(f => MathF.Abs(f.Z - axle.Z) < 1e-4f), f => Assert.Equal(2, f.Tyres));
        foreach (var axle in chassis.Axles.Skip(1))
            Assert.All(fits.Where(f => f.Z == axle.Z), f => Assert.InRange(MathF.Abs(f.X), 0.930f, 0.932f));
        Assert.All(fits.Take(2), f => Assert.InRange(MathF.Abs(f.X), 1.017f, 1.020f));
    }

    [Fact]
    public void The_client_hands_the_picture_the_trucks_dual_wheels()
    {
        const int id = 19;
        var def = new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(2.5f, 2.85f, 8.5f), IsSolid = false },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = "engine:diesel_truck" },
        };
        var snap = new WorldSnapshot();
        var states = new WheelState[6];
        for (int i = 0; i < states.Length; i++)
            states[i] = WheelState.Encode(0f, 2f, 0f, 0f, 0, 0f);
        snap.DynamicEntities.Add(new EntitySnapshot
        {
            Id = id, Definition = def, Transform = new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity },
            Wheels = states,
        });
        var body = new ClientGraphicsSystem(new LocalPlayerState()).BodiesOf(snap, ownId: -1, eye: Vector3.Zero).Single();
        Assert.NotNull(body.Wheels);
        Assert.Equal(new[] { 1, 1, 2, 2, 2, 2 }, body.Wheels!.Select(w => w.Tyres).ToArray());
        Assert.Equal(RimKind.Budd, body.Rim!.Value.Kind);
    }

    [Fact]
    public void The_client_paints_a_fleet_truck_white_and_an_owner_operators_truck_by_its_id()
    {
        int fleetId = Enumerable.Range(1, 600).First(id => MeasuredBody.LiveryNameFor("diesel_truck", id) == "fleet white");
        int ownerId = Enumerable.Range(1, 600).First(id => MeasuredBody.LiveryNameFor("diesel_truck", id) == "owner operator");
        static WorldSnapshot Truck(int id)
        {
            var def = new EntityDefinition
            {
                EntityId = id, Type = EntityType.StaticObject,
                Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(2.5f, 2.85f, 8.5f), IsSolid = false },
                Material = new MaterialComponent { Material = "Metal" },
                SoundEmitter = new SoundEmitterComponent { SoundId = "engine:diesel_truck" },
            };
            var snap = new WorldSnapshot();
            snap.DynamicEntities.Add(new EntitySnapshot
            {
                Id = id, Definition = def, Transform = new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity },
                Wheels = Enumerable.Range(0, 6).Select(_ => WheelState.Encode(0f, 0f, 0f, 0f, 0, 0f)).ToArray(),
            });
            return snap;
        }
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        var fleet = graphics.BodiesOf(Truck(fleetId), ownId: -1, eye: Vector3.Zero).Single();
        var owner = graphics.BodiesOf(Truck(ownerId), ownId: -1, eye: Vector3.Zero).Single();
        uint panel = 1u << (int)MeasuredBody.Slot.Panel, stripe = 1u << (int)MeasuredBody.Slot.Stripe;
        Assert.Equal(0u, fleet.PaintedSurfaces & (panel | stripe));
        Assert.NotEqual(0u, owner.PaintedSurfaces & panel);
        Assert.Equal(0u, owner.PaintedSurfaces & stripe);
        Assert.Equal(Paints.Of(ownerId), owner.Paint);
        Assert.Equal(MeasuredBody.LiveryNameFor("diesel_truck", fleetId), MeasuredBody.LiveryNameFor("diesel_truck", fleetId));
    }

    [Fact]
    public void A_dual_wheel_has_two_tyres_with_the_22_5_dual_gap_and_two_budd_rims()
    {
        const float Radius = 0.507f, Width = 0.295f, RimRadius = 0.28575f;
        var single = Wheels.Geometry.Of(Radius, Width, RimRadius, RimKind.Budd);
        var dual = Wheels.Geometry.Of(Radius, Width, RimRadius, RimKind.Budd, tyres: 2);
        float pitch = Width + Wheels.Geometry.DualGap;
        Assert.Equal(0.3353f, pitch, 4);
        Assert.Equal(single.TyrePositions.Length * 2, dual.TyrePositions.Length);
        Assert.Equal(single.RimPositions.Length * 2, dual.RimPositions.Length);
        Assert.Equal(single.TrimPositions.Length * 2, dual.TrimPositions.Length);
        Assert.InRange(dual.TyrePositions.Min(p => p.X), -(pitch + Width) / 2f - 0.001f, -(pitch + Width) / 2f + 0.001f);
        Assert.InRange(dual.TyrePositions.Max(p => p.X), (pitch + Width) / 2f - 0.001f, (pitch + Width) / 2f + 0.001f);
        // The gap between the two tyres is clear of tyre rubber: the pair reads as two wheels, not one wide one.
        Assert.DoesNotContain(dual.TyrePositions, p => MathF.Abs(p.X) < 0.015f);
        Assert.Contains(dual.RimPositions, p => p.X > 0f);
        Assert.Contains(dual.RimPositions, p => p.X < 0f);
        Assert.Equal(0, dual.TyreIndices.Length % 3);
        Assert.Equal(0, dual.RimIndices.Length % 3);
        Assert.Equal(0, dual.TrimIndices.Length % 3);
        Assert.True(dual.TyreIndices.Length / 3 < 3000, "the dual pair stays inside a wheel style's budget");
    }

    [Fact]
    public void The_Budd_rim_declares_five_hand_holes_and_has_a_bright_hub_cover()
    {
        var layout = Wheels.Geometry.LayoutOf(RimKind.Budd)!.Value;
        Assert.Equal(5, layout.Count);
        var shape = Wheels.Geometry.Of(0.507f, 0.295f, 0.28575f, RimKind.Budd);
        Assert.True(shape.TrimIndices.Length > 0, "the hub cover and lug nuts use the bright trim");
        static float Radius(Vector3 p) => MathF.Sqrt(p.Y * p.Y + p.Z * p.Z);
        Assert.InRange(shape.RimPositions.Max(Radius), 0.28575f, 0.2878f);
        Assert.Contains(shape.TyrePositions, p => Radius(p) < 0.28575f && MathF.Abs(p.X) < 0.11f);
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

    [Fact]
    public void A_tyres_sidewall_curves_into_a_narrower_crown()
    {
        var shape = Wheels.Geometry.Of(0.35f, 0.25f, 0.23f);
        static float Radius(Vector3 p) => MathF.Sqrt(p.Y * p.Y + p.Z * p.Z);
        // The tread is narrower than the section, so the shoulder is rounded, not a box's corner.
        float crown = shape.TyrePositions.Where(p => Radius(p) > 0.3499f).Max(p => MathF.Abs(p.X));
        float widest = shape.TyrePositions.Max(p => MathF.Abs(p.X));
        Assert.Equal(0.125f, widest, 3);
        Assert.InRange(crown / widest, 0.75f, 0.85f);
        // Up the sidewall the normals turn from along the axle towards the tread, so it does not shade as one plane.
        var sides = Enumerable.Range(0, shape.TyrePositions.Length)
            .Where(i => shape.TyrePositions[i].X > 0f && Radius(shape.TyrePositions[i]) < 0.3499f)
            .Select(i => (Radius(shape.TyrePositions[i]), shape.TyreNormals[i].X)).ToList();
        Assert.True(sides.Where(s => s.Item1 > 0.34f).Max(s => s.X) < 0.9f, "the shoulder turns towards the tread");
        Assert.True(sides.Where(s => s.Item1 < 0.3f).Min(s => s.X) > 0.95f, "the lower sidewall faces along the axle");
    }

    [Theory]
    [InlineData(RimKind.Alloy, 5)]
    [InlineData(RimKind.Steel, 10)]
    public void A_spoked_rim_has_its_spokes_over_a_dark_well(RimKind kind, int spokes)
    {
        const float RimRadius = 0.23f, Width = 0.25f;
        var shape = Wheels.Geometry.Of(0.35f, Width, RimRadius, kind);
        Assert.Equal(0, shape.TyreIndices.Length % 3);
        Assert.Equal(0, shape.RimIndices.Length % 3);
        static float Radius(Vector3 p) => MathF.Sqrt(p.Y * p.Y + p.Z * p.Z);
        Assert.InRange(shape.RimPositions.Max(Radius), RimRadius, RimRadius + 0.003f);
        // Each spoke's face stands just in front of the rim's end, on both sides: its four corners, and the top edges
        // of its two side walls.
        float face = shape.RimPositions.Max(p => p.X);
        Assert.Equal(2 * (4 + 2 * 2) * spokes, shape.RimPositions.Count(p => MathF.Abs(MathF.Abs(p.X) - (face - 0.003f)) < 1e-4f));
        // Behind them the well's floor is the tyre's rubber, inside the rim, short of the face.
        Assert.Contains(shape.TyrePositions, p => Radius(p) < RimRadius && MathF.Abs(p.X) < face - 0.01f);
    }
}
