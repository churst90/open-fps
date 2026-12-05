using System.Diagnostics;
using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Physics;
using OpenFPS.Server.Systems;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The server's feed of the moving air (docs/PHYSICS_BOUNDARY.md 5.2 and 18.20): the vehicles and the
/// people running, no readers, and the city's traffic's cost.
/// </summary>
public class AirFieldSystemTests
{
    private readonly ITestOutputHelper _o;
    public AirFieldSystemTests(ITestOutputHelper o) => _o = o;

    private static Entity Vehicle(World world, Vector3 at, float heading, Vector3 size, float speed)
        => world.Create(
            new Transform { Position = at, Rotation = Quaternion.CreateFromYawPitchRoll(heading, 0f, 0f) },
            new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = true },
            new Velocity { Linear = new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading)) * speed },
            new VehicleComponent { VehicleType = "bus", Speed = speed });

    [Fact]
    public void TheFeedHoldsTheVehiclesAndThePeopleRunning()
    {
        using var world = World.Create();
        var bus = Vehicle(world, new Vector3(10f, 0f, 20f), MathF.PI / 2f, new Vector3(2.5f, 3.2f, 12f), 14f);
        var runner = world.Create(
            new Transform { Position = new Vector3(-5f, 0f, 4f) },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.5f, 1.8f, 0.5f), IsSolid = false },
            new Velocity { Linear = new Vector3(4.5f, 0f, 0f) },
            new PlayerComponent { Username = "runner" });
        // A seated player moves with the car; the car is the mover.
        world.Create(
            new Transform { Position = new Vector3(10f, 0f, 20f) },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.5f, 1.8f, 0.5f), IsSolid = false },
            new Velocity { Linear = new Vector3(14f, 0f, 0f) },
            new PlayerComponent { Username = "seated", IsInVehicle = true });
        // A pedestrian on a path is not a body the server steps, and is under the running threshold.
        world.Create(
            new Transform { Position = new Vector3(0f, 0f, 0f) },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.5f, 1.8f, 0.5f), IsSolid = false },
            new Velocity { Linear = new Vector3(1.05f, 0f, 0f) });

        var air = new AirFieldSystem();
        air.Update("city", world);
        var field = air.Of("city");
        Assert.Equal(2, field.Count);
        Assert.Same(field, air.Of("city"));

        var moving = field.Movers.OrderBy(m => m.Id).ToList();
        var car = moving.Single(m => m.Id == bus.Id);
        var person = moving.Single(m => m.Id == runner.Id);
        Assert.Equal(14f, car.Speed, 3);
        Assert.Equal(1.6f, car.Centre.Y, 3);
        Assert.Equal(4.5f, person.Speed, 3);
        Assert.Equal(0.9f, person.Centre.Y, 3);
    }

    [Fact]
    public void TheCitysTrafficIsFedWellUnderTheTicksBudget()
    {
        var (world, vehicles) = CarFollowingTests.City(streetLife: true);
        var air = new AirFieldSystem();
        air.Update("city", world);      // JIT and first-ask, outside the measurement
        const float dt = 1f / 30f;
        var clock = new Stopwatch();
        double totalMs = 0, worstMs = 0;
        int ticks = 0, most = 0;
        for (int tick = 0; tick < 300; tick++)
        {
            vehicles.Update("city", world, dt);
            if (tick < 30) continue;
            clock.Restart();
            air.Update("city", world);
            clock.Stop();
            double ms = clock.Elapsed.TotalMilliseconds;
            totalMs += ms;
            worstMs = Math.Max(worstMs, ms);
            ticks++;
            most = Math.Max(most, air.Of("city").Count);
        }
        var field = air.Of("city");
        _o.WriteLine($"{ticks} ticks of the city's traffic: {totalMs / ticks * 1000.0:F1} us a tick mean, {worstMs * 1000.0:F1} us worst, {most} movers at once");
        Assert.True(most > 10, $"only {most} movers: the city's traffic is not being fed");
        Assert.True(totalMs / ticks < 0.5, $"{totalMs / ticks:F3} ms a tick is over the stage's budget");

        // What a reader pays for sampling the city's own list.
        var weather = WindWeather.Steady(5f, 250f, 0.3f);
        const int samples = 500;
        clock.Restart();
        float sum = 0f;
        for (int i = 0; i < samples; i++)
        {
            var at = new Vector3((i * 17 % 400) - 200f, 1.5f, (i * 29 % 400) - 200f);
            sum += field.Sample(weather, at, 1.5f, 1000.0 + i * 0.01).Velocity.Length();
        }
        clock.Stop();
        double us = clock.Elapsed.TotalMilliseconds * 1000.0 / samples;
        _o.WriteLine($"{samples} samples of the city's field: {us:F2} us a sample");
        Assert.True(float.IsFinite(sum));
        Assert.True(us < 100.0, $"{us:F2} us a sample is more than a reader can afford");
    }
}
