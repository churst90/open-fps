using OpenFPS.Environment;
using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Physics;
using System.Numerics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Tyres sink into loose snow and push it (docs/SNOW_AND_TRACTION.md 3, step 4): the CRREL shallow snow model meets
/// the forces its report measured; a few centimetres of powder slow a car, half a metre stops it; packed snow barely
/// sinks; with no snow nothing changes.
/// </summary>
public class SnowSinkageTests(ITestOutputHelper output)
{
    private const float Hour = 3600f;

    // The report's test vehicle (CRREL 95-7, Appendix B): 0.375 m radius, 0.26 m wide, 179 kPa.
    private const float CivRadius = 0.375f, CivWidth = 0.26f, CivKPa = 179f;

    [Fact]
    public void A_leading_tyre_meets_the_forces_the_report_measured()
    {
        float thin = SnowSinkage.Leading(0.127f, 110f, CivRadius, CivWidth, CivKPa);
        float dense = SnowSinkage.Leading(0.15f, 230f, CivRadius, CivWidth, CivKPa);
        output.WriteLine($"12.7 cm at 110: {thin:F0} N (175 measured); 15 cm at 230: {dense:F0} N (435 to 877 measured)");
        Assert.InRange(thin, 175.3f * 0.9f, 175.3f * 1.1f);
        Assert.InRange(dense, 435f * 0.9f, 877f);
    }

    [Fact]
    public void An_underbody_past_its_clearance_ploughs_what_the_report_measured()
    {
        float plough = SnowSinkage.Underbody(0.28f, 0.14f, 160f, 1.2f);
        output.WriteLine($"underbody {plough:F0} N (734 and 770 measured)");
        Assert.InRange(plough, 734f, 770f * 1.25f);
        Assert.Equal(0f, SnowSinkage.Underbody(0.12f, 0.14f, 160f, 1.2f));
    }

    [Fact]
    public void Packed_snow_barely_sinks_and_a_trailing_tyre_pays_a_share_of_its_load()
    {
        Assert.Equal(0f, SnowSinkage.Sinkage(0.1f, 500f, CivKPa));
        Assert.True(SnowSinkage.Sinkage(0.1f, 450f, CivKPa) < 0.011f);
        Assert.Equal(0.0475f * 3000f, SnowSinkage.Trailing(1, 0.1f, 3000f), 3);
        Assert.Equal(0.0246f * 3000f * 2f, SnowSinkage.Trailing(2, 0.44f, 3000f), 3);
        Assert.Equal(0f, SnowSinkage.Trailing(3, 0.1f, 3000f));
    }

    /// <summary>A car on snow with <paramref name="depth"/> metres of loose snow at <paramref name="density"/> under every wheel.</summary>
    private static WheelDynamics Car(float depth, float density)
    {
        var body = new WheelDynamics(MachineRegistry.VehicleFor("i4_economy").Mechanics);
        body.SetSurface(RoadSurfaces.IndexOf("Snow"));
        for (int i = 0; i < body.Wheels.Length; i++) body.SetSnow(i, depth, density);
        return body;
    }

    private static float Drive(WheelDynamics body, float wantAccel, float seconds)
    {
        for (float t = 0f; t < seconds; t += 1f / 60f) body.Step(1f / 60f, 0f, wantAccel);
        return body.Vx;
    }

    [Fact]
    public void Ten_centimetres_of_powder_slow_a_car_and_half_a_metre_stops_it()
    {
        var bare = Car(0f, 0f);
        var powder = Car(0.1f, 80f);
        var deep = Car(0.5f, 100f);
        float weight = bare.Mass * bare.Gravity;
        float off = Drive(bare, 2f, 3f), through = Drive(powder, 2f, 3f), stuck = Drive(deep, 2f, 3f);
        output.WriteLine($"drag {powder.SnowDrag:F0} N in 10 cm ({powder.SnowDrag / weight:P1} of the weight), {deep.SnowDrag:F0} N in 50 cm");
        output.WriteLine($"after 3 s asking 2 m/s²: {off:F2} m/s on packed snow, {through:F2} in 10 cm, {stuck:F2} in 50 cm");
        Assert.InRange(powder.SnowDrag / weight, 0.02f, 0.05f);
        Assert.True(through > 1f && through < off - 0.5f);
        Assert.Equal(0f, stuck);

        // Coasting from 10 m/s, the powder takes its drag's worth of speed.
        var coastBare = Car(0f, 0f);
        var coastPowder = Car(0.1f, 80f);
        coastBare.Vx = coastPowder.Vx = 10f;
        float lost = Drive(coastBare, 0f, 2f) - Drive(coastPowder, 0f, 2f);
        Assert.InRange(lost, 0.8f * 2f * coastPowder.SnowDrag / coastPowder.Mass, 1.2f * 2f * coastPowder.SnowDrag / coastPowder.Mass);
    }

    [Fact]
    public void A_rear_tyre_in_the_fronts_rut_costs_less_than_breaking_its_own()
    {
        var front = Car(0f, 0f);
        foreach (int i in Enumerable.Range(0, front.Wheels.Length).Where(i => front.Wheels[i].Front)) front.SetSnow(i, 0.1f, 80f);
        var all = Car(0.1f, 80f);
        Drive(front, 0f, 0.1f);
        Drive(all, 0f, 0.1f);
        // Leading tyres alone, then both axles: the rear pays eq 8's share of its load, not a leading tyre's push.
        float rear = all.SnowDrag - front.SnowDrag;
        float rearLoad = all.Wheels.Where(w => !w.Front).Sum(w => w.Load);
        output.WriteLine($"front pair {front.SnowDrag:F0} N, rear pair in their ruts {rear:F0} N");
        Assert.Equal(0.0475f * rearLoad, rear, 0);
    }

    [Fact]
    public void No_snow_leaves_the_car_as_it_was()
    {
        var plain = new WheelDynamics(MachineRegistry.VehicleFor("i4_economy").Mechanics);
        var cleared = new WheelDynamics(MachineRegistry.VehicleFor("i4_economy").Mechanics);
        for (int i = 0; i < cleared.Wheels.Length; i++) { cleared.SetSnow(i, 0.3f, 100f); cleared.SetSnow(i, 0f, 0f); }
        plain.Vx = cleared.Vx = 8f;
        for (int k = 0; k < 120; k++)
        {
            plain.Step(1f / 60f, 0.05f, 1f);
            cleared.Step(1f / 60f, 0.05f, 1f);
        }
        Assert.False(cleared.InSnow);
        Assert.Equal(plain.Vx, cleared.Vx);
        Assert.Equal(plain.Vy, cleared.Vy);
        Assert.Equal(plain.YawRate, cleared.YawRate);
    }

    [Fact]
    public void The_loose_snow_is_the_beds_less_what_a_lane_has_pressed_and_none_under_ice()
    {
        var pack = new SnowPack();
        var tracks = new SnowTracks();
        for (float t = 0f; t < Hour; t += 60f)
        {
            pack.Step(Rainfall.RateFromIntensity(0.5f), 0f, -5f, 60f);
            tracks.Step(pack[SnowBed.Open], pack[SnowBed.Road], -5f, 60f);
        }
        var lying = SnowLying.Of(pack, null, tracks);
        var column = pack[SnowBed.Open];
        var (untouched, density) = lying.LooseAt("Grass", 0.5f, 5.5f);
        Assert.Equal(column.SnowMm / column.Density, untouched, 4);
        Assert.Equal(column.Density, density);

        double time = 0;
        for (int k = 0; k <= 300; k++, time += 5)
            tracks.Press(7, time, new Vector3(0.5f, 0f, k % 2 == 0 ? 0f : 10f), Quaternion.Identity, SnowFootprints.OnFoot);
        var (lane, _) = lying.LooseAt("Grass", 0.5f, 5.5f);
        output.WriteLine($"loose {untouched * 100:F1} cm untouched, {lane * 100:F2} cm in a lane of 300 passes");
        Assert.InRange(lane, 0.03f * untouched, 0.07f * untouched);
        Assert.Equal((0f, 0f), SnowLying.None.LooseAt("Grass", 0.5f, 5.5f));
        Assert.Equal((0f, 0f), SnowLying.Of(pack).LooseAt("Grass", 0.5f, 5.5f));
    }
}
