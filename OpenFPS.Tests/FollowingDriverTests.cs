using OpenFPS.Physics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Tests;

/// <summary>
/// The VirtualDriver reads how fast its target changes as it is, at any sample rate: its brake answers the whole of
/// it, its throttle a fixed share (<see cref="VirtualDriver.ThrottleLead"/>). It once took each sample as at least
/// 0.1 ms long, so at 48 kHz it read a target's slowing at a fifth of what it was.
/// </summary>
public class FollowingDriverTests
{
    /// <summary>A target slowing at 3 m/s², the car kept at its pace: after 1.5 s (six of the estimate's quarter-second
    /// time constants) the brake asks the 3.75 m/s² that 3 asks (7.5 over 6), at 48 kHz and at 22.05 alike, within 3 %
    /// for the estimate's own lag and a float target stepped by the sample. A step of no time reads nothing new.</summary>
    [Theory]
    [InlineData(48000)]
    [InlineData(22050)]
    public void ATargetSlowingIsReadAsItIsAndBrakedFor(int rate)
    {
        var v = VehicleProfile.ByName("i4_midsize");
        var engine = new EngineSynth(v.Engine, rate, 4);
        var dl = new Driveline(v);
        var driver = new VirtualDriver(dl, engine);
        float dt = 1f / rate, target = 25f;
        driver.Place(target);
        for (int i = 0; i < (int)(1.5f * rate); i++)
        {
            target -= 3f * dt;
            dl.Teleport(target);
            driver.TargetSpeed = target;
            driver.Apply(dt);
        }
        Assert.InRange(dl.Brake * dl.MaxBrake, 0.97f * 3.75f, 1.01f * 3.75f);
        Assert.Equal(0f, engine.Throttle);
        float brake = dl.Brake;
        driver.Apply(0f);
        Assert.Equal(brake, dl.Brake, 3);
    }

    /// <summary>A target gaining 2 m/s², the car kept at its pace: the throttle leads by its fixed share of that,
    /// whatever the sample rate (where it was a fifth at 48 kHz and nearly half at 22.05).</summary>
    [Theory]
    [InlineData(48000)]
    [InlineData(22050)]
    public void ATargetGainingIsLedByTheThrottlesShare(int rate)
    {
        var v = VehicleProfile.ByName("i4_midsize");
        var engine = new EngineSynth(v.Engine, rate, 4);
        var dl = new Driveline(v);
        var driver = new VirtualDriver(dl, engine);
        float dt = 1f / rate, target = 20f;
        driver.Place(target);
        for (int i = 0; i < (int)(1.5f * rate); i++)
        {
            target += 2f * dt;
            dl.Teleport(target);
            driver.TargetSpeed = target;
            driver.Apply(dt);
        }
        // Out of neutral into first, and held there: never locked, it never changes up.
        Assert.Equal(1, dl.Gear);
        float available = v.Engine.PeakTorqueNm * 0.85f * dl.Ratio(1) / v.Gearbox.WheelRadiusMetres;
        float roadLoad = RoadLoad.Drag(Driveline.AirDensity, v.DragArea, target)
                       + RoadLoad.Rolling(v.RollingResistance, v.MassKg, Earth.StandardGravity);
        float expected = (VirtualDriver.ThrottleLead * 2f * v.MassKg + roadLoad) / available;
        Assert.Equal(expected, engine.Throttle, 2);
        Assert.Equal(0f, dl.Brake);
    }
}
