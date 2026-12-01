using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>How a tyre swallows what it rolls over (TyreEnvelope, docs/VEHICLE_PARTS.md stage 1).</summary>
public class TyreEnvelopeTests
{
    private readonly ITestOutputHelper _o;
    public TyreEnvelopeTests(ITestOutputHelper o) => _o = o;

    private static TyreEnvelope Reference(float load = 4000f) => new(TyreSize.Parse("205/60R15"), 220f, load);

    /// <summary>Where the effective height first passes <paramref name="share"/> of its final value, sweeping
    /// forward in millimetre steps.</summary>
    private static float Crossing(TyreEnvelope t, IRoadRelief road, float from, float to, float final, float share)
    {
        for (float x = from; x <= to; x += 0.001f)
            if (t.EffectiveHeight(road, x) / final >= share) return x;
        return float.NaN;
    }

    [Fact]
    public void TheReferenceTyreHasItsMeasuredStiffnessAndAPlausiblePatch()
    {
        var t = Reference();
        _o.WriteLine($"k {t.Stiffness:F0} N/m, deflection {t.Deflection * 1000:F1} mm, patch {2 * t.HalfContactLength * 1000:F0} x {2 * t.HalfContactWidth * 1000:F0} mm, cams {t.CamHalfLength:F3} x {t.CamHeight:F3} m {t.CamSpacing * 1000:F0} mm apart");
        Assert.Equal(209651.5f, t.Stiffness, 1f);
        // The quadratic term stiffens it: a little under 4000 / 209651 = 19.1 mm.
        Assert.InRange(t.Deflection, 0.017f, 0.0191f);
        // A car tyre's patch at its rated load is 12 to 15 cm long.
        Assert.InRange(2 * t.HalfContactLength, 0.12f, 0.15f);
    }

    [Fact]
    public void ALargerOrSofterTyreFollowsRhyne()
    {
        var car = Reference();
        var truck = new TyreEnvelope(TyreSize.Parse("295/80R22.5"), 830f, 28000f);
        var soft = new TyreEnvelope(TyreSize.Parse("205/60R15"), 150f, 4000f);
        _o.WriteLine($"truck {truck.Stiffness / 1000:F0} kN/m, patch {2 * truck.HalfContactLength * 1000:F0} mm; soft car {soft.Stiffness / 1000:F0} kN/m, patch {2 * soft.HalfContactLength * 1000:F0} mm");
        Assert.True(truck.Stiffness > 3f * car.Stiffness);
        Assert.True(soft.Stiffness < car.Stiffness && soft.HalfContactLength > car.HalfContactLength);
        // A truck tyre's patch is 20 to 30 cm long.
        Assert.InRange(2 * truck.HalfContactLength, 0.18f, 0.32f);
    }

    [Fact]
    public void FlatRoadIsFlat()
    {
        var t = Reference();
        var road = new RoadRelief.Sum(Array.Empty<RoadRelief>());
        Assert.Equal(0f, t.EffectiveHeight(road, 0f), 1e-6f);
    }

    [Theory]
    [InlineData(0.005f)]
    [InlineData(0.010f)]
    [InlineData(0.020f)]
    public void AStepIsClimbedSoonerThanARigidWheelWouldAndEnvelopedToItsHeight(float h)
    {
        var t = Reference();
        var road = new RoadRelief.Step(0f, h);
        float start = Crossing(t, road, -0.5f, 0.5f, h, 0.01f);
        float end = Crossing(t, road, -0.5f, 0.5f, h, 0.99f);
        _o.WriteLine($"{h * 1000:F0} mm: rises from {start * 1000:F0} to {end * 1000:F0} mm about the edge; a rigid wheel from {-t.RigidRise(h) * 1000:F0}");
        Assert.Equal(h, t.EffectiveHeight(road, 0.6f), 1e-4f);
        // The leading cam meets the edge first; the tread wraps it, so it starts later than a rigid wheel.
        Assert.True(start > -t.RigidRise(h) - 0.5f * t.CamSpacing);
        Assert.True(start < 0f && end > 0f);
        // Monotone: a step up never dips.
        float prev = -1f;
        for (float x = -0.4f; x < 0.4f; x += 0.002f)
        {
            float w = t.EffectiveHeight(road, x);
            Assert.True(w >= prev - 1e-6f);
            prev = w;
        }
    }

    [Fact]
    public void AFlangewayIsBridged()
    {
        var t = Reference();
        // A rail's 65 mm flangeway, 50 mm deep: the patch is twice as long, and the cams hardly drop in.
        var road = new RoadRelief.Groove(0f, 0.065f, 0.05f);
        float low = 0f;
        for (float x = -0.3f; x < 0.4f; x += 0.001f) low = MathF.Min(low, t.EffectiveHeight(road, x));
        _o.WriteLine($"deepest effective dip {low * 1000:F1} mm under a 50 mm groove");
        Assert.True(low < 0f);
        Assert.True(-low < 0.25f * 0.05f);
    }

    [Fact]
    public void ACoverOffToOneSideIsMetByPartOfTheTread()
    {
        var t = Reference();
        // A cover 10 mm proud, its edge under the tread's left half.
        var road = new RoadRelief.Disc(0f, 0.30f + 0.0f, 0.30f, 0.010f);
        float peak = 0f;
        for (float x = -0.5f; x < 0.5f; x += 0.002f) peak = MathF.Max(peak, t.EffectiveHeight(road, x));
        var full = new RoadRelief.Disc(0f, 0f, 0.30f, 0.010f);
        float peakFull = 0f;
        for (float x = -0.5f; x < 0.5f; x += 0.002f) peakFull = MathF.Max(peakFull, t.EffectiveHeight(full, x));
        _o.WriteLine($"off to one side {peak * 1000:F1} mm, square on {peakFull * 1000:F1} mm");
        Assert.InRange(peakFull, 0.0095f, 0.0101f);
        Assert.InRange(peak, 0.2f * peakFull, 0.8f * peakFull);
    }

    [Fact]
    public void TheStrikeIsAnchoredOnTheReferenceStep()
    {
        var t = Reference();
        var c = t.Climb(new RoadRelief.Step(0f, OpenFPS.Sound.Core.WheelStrikes.CrossingStepMetres));
        _o.WriteLine($"6 mm step: lifts {c.Rise * 1000:F2} mm, steepest {c.PeakSlope:F4}, over {c.RiseMetres * 1000:F0} mm");
        Assert.Equal(OpenFPS.Sound.Core.WheelStrikes.AnchorSlope, c.PeakSlope, 0.0005f);
        // The front of the patch lifts the wheel half way; the back the rest, a cam spacing later.
        Assert.Equal(0.003f, c.Rise, 1e-4f);
        float v = 8.33f;
        Assert.Equal(OpenFPS.Sound.Core.WheelStrikes.PeakPascals(v, 4000f, 0.006f),
                     OpenFPS.Sound.Core.WheelStrikes.PeakPascals(v, 4000f, c), 0.02f);
        // The front's push is shorter than the patch the old rule of thumb rolled on; the strike's length is
        // anchored to it all the same.
        Assert.Equal(OpenFPS.Sound.Core.WheelStrikes.AnchorRiseMetres, c.RiseMetres, 0.0005f);
        Assert.InRange(c.RiseMetres, 0.25f * t.HalfContactLength, 2f * t.HalfContactLength);
        Assert.Equal(OpenFPS.Sound.Core.WheelStrikes.ContactSeconds(v, TyreSize.Parse("205/60R15").RollingRadiusMetres),
                     OpenFPS.Sound.Core.WheelStrikes.ContactSeconds(v, c), 1e-4f);
    }

    [Fact]
    public void ARailHeadStrikesAsAStepOfItsHeightAndAnObliqueOneLess()
    {
        var t = Reference();
        var rail = OpenFPS.Sound.Core.WheelStrikes.CrossingRail;
        var step = t.Climb(new RoadRelief.Step(0f, OpenFPS.Sound.Core.WheelStrikes.CrossingStepMetres));
        var square = t.Climb(rail);
        var oblique = t.Climb(new RoadRelief.Turned(rail, 30f * MathF.PI / 180f));
        foreach (var (name, c) in new[] { ("step", step), ("rail", square), ("rail at 30 deg", oblique) })
            _o.WriteLine($"{name}: lifts {c.Rise * 1000:F2} mm, steepest {c.PeakSlope:F4}, over {c.RiseMetres * 1000:F0} mm, "
                + $"{20 * MathF.Log10(OpenFPS.Sound.Core.WheelStrikes.PeakPascals(8.33f, 4000f, c) / 20e-6f):F1} dB at 30 km/h");
        // The head is wider than the leading cam's climb, so the cam meets its edge as it meets a step's.
        Assert.Equal(step.PeakSlope, square.PeakSlope, 1e-3f);
        Assert.True(oblique.PeakSlope < square.PeakSlope && oblique.RiseMetres > square.RiseMetres);
    }

    [Fact]
    public void OnlyAClimbStrikes()
    {
        var t = Reference();
        Assert.Equal(default, t.Climb(new RoadRelief.Step(0f, -0.006f)));
        var groove = t.Climb(new RoadRelief.Groove(0f, 0.065f, 0.05f));
        Assert.True(groove.Rise > 0f && groove.Rise < 0.01f);
    }
}
