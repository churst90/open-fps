using System.Diagnostics;
using System.Numerics;
using OpenFPS.Physics;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The air a moving body makes (docs/PHYSICS_BOUNDARY.md 5.2 and 18.20): the measured side gust and
/// wake decay, the weather alone unchanged, and its cost. Nothing hears it yet.
/// </summary>
public class AirFieldTests
{
    private readonly ITestOutputHelper _o;
    public AirFieldTests(ITestOutputHelper o) => _o = o;

    private static readonly WindWeather Still = WindWeather.Steady(0f, 270f, 0f);

    /// <summary>The largest sideways gust the field makes at a point while a body passes it, m/s.</summary>
    private static (float Peak, float At) Pass(AirField field, Vector3 point, Vector3 size, float heading,
                                               Vector3 velocity, float seconds = 3f, float step = 0.002f)
    {
        float peak = 0f, at = 0f;
        var forward = new Vector3(velocity.X, 0f, velocity.Z);
        forward /= forward.Length();
        var right = new Vector3(forward.Z, 0f, -forward.X);
        float halfLength = 0.5f * size.Z;
        for (float t = -seconds; t <= seconds; t += step)
        {
            var centre = new Vector3(0f, 0.5f * size.Y, 0f) + velocity * t;
            field.Clear();
            field.Add(AirMover.Of(1, centre, size, heading, velocity));
            // The body's tail is half a length behind its centre on the way it moves.
            float side = Vector3.Dot(point - centre, right);
            float along = Vector3.Dot(point - centre, forward);
            if (MathF.Abs(along) > halfLength + 2f * size.Y) continue;
            var sample = field.Sample(Still, point, point.Y, 1000.0 + t);
            float lateral = MathF.Abs(Vector3.Dot(sample.Velocity, right));
            if (lateral > peak) { peak = lateral; at = t; }
        }
        return (peak, at);
    }

    [Fact]
    public void TheWeatherAloneIsExactlyTheSampleItWas()
    {
        var weather = WindWeather.Steady(6.5f, 250f, 0.35f);
        var field = new AirField(AirField.SeedOf("city"));
        var at = new Vector3(123.4f, 1.7f, -567.8f);
        var before = AirSample.Of(weather, at, 1.7f, 12_345.6);
        var after = field.Sample(weather, at, 1.7f, 12_345.6);
        Assert.Equal(before, after);

        // A mover is not the weather: its disturbance must be present when it is near.
        field.Add(AirMover.Of(1, at + new Vector3(0f, 1f, -2f), new Vector3(2.5f, 3.2f, 12f),
                              MathF.PI / 2f, new Vector3(14f, 0f, 0f)));
        Assert.NotEqual(before, field.Sample(weather, at, 1.7f, 12_345.6));
    }

    [Fact]
    public void APickupsSideGustIsTheMeasuredTwoMetresASecond()
    {
        // Lubitz and Rubie (CSME 2018): a full-size pickup at 14.8 m/s, 1.35 m clearance from the
        // bicycle, a 2.0 m/s peak wind-speed difference. This is the point the side gain is fitted to.
        var size = new Vector3(2.0f, 1.84f, 5.49f);
        var point = new Vector3(0f, 0.92f, 1.0f + 1.35f);
        var (peak, _) = Pass(new AirField(AirField.SeedOf("city")), point, size, MathF.PI / 2f,
                             new Vector3(14.8f, 0f, 0f));
        _o.WriteLine($"pickup at 14.8 m/s, 1.35 m clearance: {peak:F2} m/s (published 2.0)");
        Assert.InRange(peak, 1.5f, 2.5f);
    }

    [Fact]
    public void ABusAtThreeMetresIsSeveralMetresASecondAndGrowsWithSpeed()
    {
        // The bus of 5.2, 12 m by 3.2 m by 2.5 m, passing 3 m from the point (centreline to point).
        // The published vehicle figures bracket it: a heavy vehicle is felt further than a pickup,
        // and the tractor-trailer's largest measured gust is 11.3 m/s at 0.6 to 1.8 m.
        var size = new Vector3(2.5f, 3.2f, 12f);
        var point = new Vector3(0f, 1.5f, 3f);
        var slow = Pass(new AirField(AirField.SeedOf("city")), point, size, MathF.PI / 2f,
                        new Vector3(14f, 0f, 0f));
        var fast = Pass(new AirField(AirField.SeedOf("city")), point, size, MathF.PI / 2f,
                        new Vector3(22.2f, 0f, 0f));
        _o.WriteLine($"bus at 14 m/s, 3 m: {slow.Peak:F2} m/s; at 22.2 m/s: {fast.Peak:F2} m/s");
        Assert.InRange(slow.Peak, 1.5f, 5f);
        Assert.True(fast.Peak > slow.Peak * 1.3f, "the gust must grow with the vehicle's speed");
        Assert.True(fast.Peak < 11.3f * 1.5f, "a bus is not a tractor-trailer at half a metre");
    }

    [Fact]
    public void TheWakeFallsAsTheBlockVehiclesMeasuredDecay()
    {
        // Eskridge and Thompson (EPA Fluid Modeling Report 13): the wake's velocity deficit falls as
        // (x/h)^-3/4, so ten body heights behind is 10^-3/4 = 0.178 of one height behind.
        var size = new Vector3(2.5f, 3.2f, 12f);
        var field = new AirField(AirField.SeedOf("city"));
        field.Add(AirMover.Of(1, new Vector3(0f, 1.6f, 0f), size, MathF.PI / 2f,
                              new Vector3(14f, 0f, 0f)));
        float near = Wake(field, -6f - 3.2f);
        float far = Wake(field, -6f - 32f);
        _o.WriteLine($"wake at 1 height {near:F2} m/s, at 10 heights {far:F2} m/s, ratio {far / near:F3} (published 0.178)");
        Assert.True(near > 1f, "the near wake is several metres a second");
        Assert.InRange(far / near, 0.13f, 0.23f);

        // Time is distance: after the bus has gone another second at 14 m/s, the same point is
        // fourteen metres further down the wake and quieter by the same law.
        float later = Wake(field, -6f - 3.2f - 14f * 1.0f);
        Assert.True(later < near);
        Assert.InRange(later / near, 0.20f, 0.36f);
    }

    private static float Wake(AirField field, float x)
    {
        var sample = field.Sample(Still, new Vector3(x, 1.6f, 0f), 1.6f, 1000.0);
        return Vector3.Dot(sample.Velocity, Vector3.UnitX);
    }

    [Fact]
    public void ThePressurePulseIsPositiveAheadAndSuctionBesideAndBehind()
    {
        var size = new Vector3(2.5f, 3.2f, 12f);
        var field = new AirField(AirField.SeedOf("city"));
        field.Add(AirMover.Of(1, new Vector3(0f, 1.6f, 0f), size, MathF.PI / 2f,
                              new Vector3(14f, 0f, 0f)));
        float ahead = field.Sample(Still, new Vector3(7f, 1.6f, 0f), 1.6f, 1000.0).PressureDeviationPa;
        float side = field.Sample(Still, new Vector3(0f, 1.5f, 3f), 1.5f, 1000.0).PressureDeviationPa;
        float wake = field.Sample(Still, new Vector3(-10f, 1.6f, 0f), 1.6f, 1000.0).PressureDeviationPa;
        _o.WriteLine($"pressure ahead {ahead:F1} Pa, beside {side:F1} Pa, behind {wake:F1} Pa");
        Assert.True(ahead > 0f);
        Assert.True(side < 0f);
        Assert.True(wake < 0f);
    }

    [Fact]
    public void TheSameBodiesMakeTheSameAirOnEveryMachine()
    {
        var size = new Vector3(2.5f, 3.2f, 12f);
        var mover = AirMover.Of(7, new Vector3(0f, 1.6f, 0f), size, MathF.PI / 2f,
                                new Vector3(14f, 0f, 0f));
        var a = new AirField(AirField.SeedOf("city"));
        var b = new AirField(AirField.SeedOf("city"));
        a.Add(mover); b.Add(mover);
        var point = new Vector3(-12f, 1.6f, 1.2f);
        Assert.Equal(a.Sample(Still, point, 1.6f, 2000.0), b.Sample(Still, point, 1.6f, 2000.0));
        Assert.Equal(AirField.SeedOf("city"), AirField.SeedOf("city"));
        Assert.NotEqual(AirField.SeedOf("city"), AirField.SeedOf("magnolia"));

        // The map's seed is in the buffet, so two maps do not agree on the wake's eddies.
        var c = new AirField(AirField.SeedOf("magnolia"));
        c.Add(mover);
        Assert.NotEqual(a.Sample(Still, point, 1.6f, 2000.0).Velocity,
                        c.Sample(Still, point, 1.6f, 2000.0).Velocity);
    }

    [Fact]
    public void ASampleCostsWellUnderTheTicksBudget()
    {
        var field = new AirField(AirField.SeedOf("city"));
        // The city's load: forty bodies spread over a few hundred metres.
        for (int i = 0; i < 40; i++)
        {
            float x = (i % 8) * 37f - 130f, z = (i / 8) * 53f - 100f;
            float speed = 4f + (i % 7) * 2.5f;
            field.Add(AirMover.Of(i, new Vector3(x, 1.2f, z), new Vector3(2.2f, 2.4f, 6f),
                                  MathF.PI / 2f, new Vector3(speed, 0f, 0f)));
        }
        var weather = WindWeather.Steady(5f, 250f, 0.3f);
        const int samples = 2000;
        Vector3 at = default;
        for (int i = 0; i < 100; i++) field.Sample(weather, at + new Vector3(i, 1.5f, i), 1.5f, 1000.0 + i);
        var clock = Stopwatch.StartNew();
        float sum = 0f;
        for (int i = 0; i < samples; i++)
        {
            at = new Vector3((i * 37 % 300) - 150f, 1.5f, (i * 53 % 300) - 150f);
            sum += field.Sample(weather, at, 1.5f, 1000.0 + i * 0.01).Velocity.Length();
        }
        clock.Stop();
        double us = clock.Elapsed.TotalMilliseconds * 1000.0 / samples;
        _o.WriteLine($"{samples} samples among 40 movers: {us:F2} us a sample, {clock.Elapsed.TotalMilliseconds:F1} ms all told");
        Assert.True(float.IsFinite(sum));
        Assert.True(us < 100.0, $"{us:F2} us a sample is more than a reader can afford");
    }
}
