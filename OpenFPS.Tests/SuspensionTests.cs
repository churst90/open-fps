using OpenFPS.Common;
using Xunit.Abstractions;
using OpenFPS.Sound;
using OpenFPS.Physics;

namespace OpenFPS.Tests;

/// <summary>
/// The body on its springs (docs/VEHICLE_PARTS.md stage 2): standing, bouncing, cornering, dropping off a
/// ledge and climbing a kerb, and the travel the wire carries.
/// </summary>
public class SuspensionTests
{
    private readonly ITestOutputHelper _o;
    public SuspensionTests(ITestOutputHelper o) => _o = o;

    private const float G = Earth.StandardGravity;
    private const float Dt = PhysicsConstants.FixedDeltaTime;

    private static (WheelDynamics Body, Suspension Springs) Car(string preset = "i4_economy")
    {
        var body = new WheelDynamics(VehicleProfile.ByName(preset).Mechanics);
        var springs = new Suspension(body);
        springs.Settle(new float[springs.Corners.Length], 0f, 0f);
        return (body, springs);
    }

    private static void Run(Suspension s, float seconds, float ground = 0f, float ax = 0f, float ay = 0f, Action? each = null)
    {
        var at = Enumerable.Repeat(ground, s.Corners.Length).ToArray();
        for (int i = 0; i < (int)MathF.Round(seconds / Dt); i++) { s.Step(Dt, at, G, ax, ay); each?.Invoke(); }
    }

    /// <summary>Standing on the flat, every preset stays where it was put and each tyre carries its standing
    /// load: the springs hold what the planar model's static loads said.</summary>
    [Fact]
    public void Every_preset_stands_still_on_its_standing_loads()
    {
        foreach (var key in VehicleProfile.Presets.Keys)
        {
            var (body, s) = Car(key);
            Run(s, 3f);
            Assert.True(MathF.Abs(s.Z) < 1e-3f && MathF.Abs(s.Pitch) < 1e-3f && MathF.Abs(s.Roll) < 1e-3f,
                        $"{key}: moved to Z {s.Z:F4}, pitch {s.Pitch:F4}, roll {s.Roll:F4}");
            for (int i = 0; i < s.Corners.Length; i++)
                Assert.True(MathF.Abs(s.Corners[i].TyreForce - body.Wheels[i].StaticLoad) < 0.01f * body.Wheels[i].StaticLoad,
                            $"{key} wheel {i}: {s.Corners[i].TyreForce:F0} N against {body.Wheels[i].StaticLoad:F0}");
        }
    }

    /// <summary>
    /// Pushed down and let go, the body bounces at its ride frequency, the spring in series with the tyre and
    /// slowed by the damping (f = f_ride sqrt(kt / (k + kt)) sqrt(1 - z^2)), and each swing is smaller by the
    /// damping ratio's decrement, exp(-2 pi z / sqrt(1 - z^2)) a cycle.
    /// </summary>
    [Fact]
    public void A_bounce_rings_at_the_ride_frequency_and_dies_by_the_damping()
    {
        var (body, s) = Car();
        var spec = body.Chassis.Suspension;
        s.Vz = -0.3f;
        var z = new List<float>();
        Run(s, 4f, each: () => z.Add(s.Z));
        // Upward zero crossings give the period; the peaks between them the decay.
        var ups = new List<float>();
        for (int i = 1; i < z.Count; i++)
            if (z[i - 1] < 0f && z[i] >= 0f) ups.Add((i - 1 + z[i - 1] / (z[i - 1] - z[i])) * Dt);
        Assert.True(ups.Count >= 2, $"only {ups.Count} upward crossings");
        float measured = 1f / (ups[1] - ups[0]);
        var c = s.Corners[0];
        float ride = 0.5f * (spec.FrontRideHz + spec.RearRideHz);
        float expected = ride * MathF.Sqrt(c.Kt / (c.K + c.Kt)) * MathF.Sqrt(1f - spec.DampingRatio * spec.DampingRatio);
        _o.WriteLine($"bounce {measured:F3} Hz, expected {expected:F3}");
        Assert.InRange(measured, 0.9f * expected, 1.1f * expected);

        float first = -z.Take((int)(ups[0] / Dt) + 1).Min(), second = -z.Skip((int)(ups[0] / Dt)).Take((int)((ups[1] - ups[0]) / Dt) + 1).Min();
        float zeta = MathF.Log(first / second) / MathF.Sqrt(4f * MathF.PI * MathF.PI + MathF.Pow(MathF.Log(first / second), 2));
        _o.WriteLine($"damping ratio {zeta:F3}, declared {spec.DampingRatio}");
        Assert.InRange(zeta, 0.7f * spec.DampingRatio, 1.3f * spec.DampingRatio);
    }

    /// <summary>
    /// In a steady corner each axle moves the load the planar model's load transfer moved (its share of
    /// m ay h / track), and the body rolls by the roll gradient it declares.
    /// </summary>
    [Theory]
    [InlineData("i4_economy")]
    [InlineData("school_bus")]
    [InlineData("v8_muscle")]
    [InlineData("diesel_truck")]
    public void A_steady_corner_moves_the_load_the_planar_model_did(string preset)
    {
        var (body, s) = Car(preset);
        float ay = 0.5f * G;
        Run(s, 5f, ay: ay);
        var reference = new WheelDynamics(VehicleProfile.ByName(preset).Mechanics);
        reference.Loads(0f, ay);
        for (int i = 0; i + 1 < s.Corners.Length; i++)
        {
            if (s.Corners[i].Partner != i + 1) continue;
            float sprung = s.Corners[i].TyreForce - s.Corners[i + 1].TyreForce;
            float planar = reference.Wheels[i].Load - reference.Wheels[i + 1].Load;
            _o.WriteLine($"{preset} axle {s.Corners[i].Axle}: left minus right {sprung:F0} N, planar {planar:F0}");
            Assert.InRange(sprung, 0.95f * planar, 1.05f * planar);
        }
        if (body.Chassis.Suspension.RollGradientDegPerG is float gradient)
        {
            float roll = s.Roll * 180f / MathF.PI / (ay / G);
            _o.WriteLine($"{preset}: {roll:F2} degrees per g, declared {gradient}");
            Assert.InRange(roll, 0.95f * gradient, 1.05f * gradient);
        }
    }

    /// <summary>
    /// Driven off a half-metre ledge, every tyre leaves the road, the car lands on its springs and squeezes
    /// them into the bump stops, and settles on the lower ground.
    /// </summary>
    [Fact]
    public void Off_a_ledge_it_flies_lands_on_the_stops_and_settles()
    {
        var (body, s) = Car();
        float weight = body.Mass * G;
        bool flew = false;
        float hardest = 0f, deepest = 0f;
        Run(s, 3f, ground: -0.5f, each: () =>
        {
            float total = s.Corners.Sum(c => c.TyreForce);
            if (total == 0f) flew = true;
            hardest = MathF.Max(hardest, total);
            deepest = MathF.Max(deepest, s.Corners.Max(c => c.Compression));
        });
        var spec = body.Chassis.Suspension;
        _o.WriteLine($"landing: {hardest / weight:F1} times its weight, the springs closed {deepest * 1000f:F0} mm");
        Assert.True(flew, "it never left the road");
        Assert.True(hardest > 2f * weight, $"landed at only {hardest / weight:F2} times its weight");
        Assert.InRange(deepest, spec.BumpTravelMetres, spec.BumpTravelMetres + 2f * spec.StopMetres);
        Assert.InRange(s.Z, -0.505f, -0.495f);
        Assert.True(MathF.Abs(s.Vz) < 0.01f, $"still moving at {s.Vz:F3} m/s");
    }

    /// <summary>A wheel drops off an edge at once, but climbs one only as steeply as its own circle meets it:
    /// a crawl takes a kerb a little at a time, and a kerb as tall as the wheel is a wall it is put on.</summary>
    [Fact]
    public void A_wheel_drops_at_once_and_climbs_as_its_circle_rolls()
    {
        var (_, s) = Car();
        float r = s.Corners[0].Radius;
        Assert.Equal(-0.2f, s.Follow(0, -0.2f, 0f));
        Assert.Equal(0f, s.Follow(0, 0.1f, 0f));
        float crawl = s.Follow(0, 0.1f, 0.01f);
        Assert.InRange(crawl, 0.001f, 0.05f);
        Assert.Equal(0.1f, s.Follow(0, 0.1f, 0.5f));
        Assert.Equal(r + 0.01f, s.Follow(0, r + 0.01f, 0f));
    }

    /// <summary>Each wheel's travel and its speed are on the wire: two more bytes, the struct twelve.</summary>
    [Fact]
    public void The_wire_carries_each_wheels_travel()
    {
        Assert.Equal(12, System.Runtime.CompilerServices.Unsafe.SizeOf<WheelState>());
        var w = WheelState.Encode(3000f, 30f, 0f, 0f, 1, 0.2f, 0f, travel: 0.05f, travelSpeed: -0.5f);
        Assert.Equal(0.05f, w.TravelMetres, 3);
        Assert.Equal(-0.5f, w.TravelSpeedMetresPerSec, 3);
        Assert.Equal(127, WheelState.Encode(0, 0, 0, 0, 0, 0, 0, travel: 1f).Travel);
    }
}
