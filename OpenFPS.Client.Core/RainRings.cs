using OpenFPS.Environment;

namespace OpenFPS.Client.Core;

/// <summary>
/// The rings raindrops raise on standing water, for the pictures to draw (docs/GRAPHICS.md 7.3, stage 5 step 2). A
/// drop's splash sends out capillary-gravity waves, ω² = g k + σ/ρ k³ (<see cref="WindRipples.Wavenumber"/>'s law in
/// deep water), whose group speed has a least value: no wave energy gets inside a circle growing at that speed, and
/// the waves pile up just outside it, so the ring seen is that circle's edge, its crests the waves of the slowest
/// group, which overtake the edge at their own phase speed (Lighthill, Waves in Fluids, 1978, section 3.7: about
/// 0.18 m/s at a wavelength of about 44 mm). Puddles a few millimetres deep slow their rings somewhat; the deep-water
/// law is used everywhere. Only the picture reads it, so it is the client's and not in the wire's hash.
///
/// <para>How many rings fall is the rain's own drop flux (<see cref="Rainfall"/>, the drops the sound counts), from
/// <see cref="SmallestVisibleDropMm"/> up. The shader lays them on a grid of cells a ring's visible radius across, up
/// to <see cref="Layers"/> rings in each at once; past that the rain is drawn at the most it holds.</para>
/// </summary>
public static class RainRings
{
    /// <summary>The waves of the slowest group: their wavenumber, rad/m, angular frequency, rad/s, group speed (the
    /// ring's edge) and phase speed (its crests), m/s.</summary>
    public readonly record struct Group(float Wavenumber, float Omega, float GroupSpeed, float PhaseSpeed);

    /// <summary>Estimates, for the eye to judge: a millimetre drop's ring is still to be seen a few centimetres out, a
    /// smaller one's is not; a fresh ring's crests tilt the water by up to this slope.</summary>
    public const float SmallestVisibleDropMm = 1f;
    public const float VisibleRadiusMetres = 0.08f;
    public const float SteepestSlope = 0.3f;

    /// <summary>Rings in each cell at once, at most: the shader's cost, nine cells each.</summary>
    public const int Layers = 4;

    /// <summary>The slowest group on deep water, found on the dispersion law (golden-section search on log k).</summary>
    public static readonly Group Slowest = FindSlowest();

    /// <summary>How long a ring is drawn, s: until its edge reaches <see cref="VisibleRadiusMetres"/>.</summary>
    public static float LifeSeconds => VisibleRadiusMetres / Slowest.GroupSpeed;

    /// <summary>The group speed of waves of wavenumber <paramref name="k"/> on deep water, m/s: (g + 3 σ/ρ k²) / 2ω.</summary>
    public static float GroupSpeed(float k)
    {
        double g = WindWaves.Gravity, s = WindRipples.WaterSurfaceTension / WindRipples.WaterDensity;
        double omega = Math.Sqrt(g * k + s * k * k * k);
        return (float)((g + 3.0 * s * k * k) / (2.0 * omega));
    }

    private static Group FindSlowest()
    {
        double lo = Math.Log(10.0), hi = Math.Log(2000.0), r = (Math.Sqrt(5.0) - 1.0) / 2.0;
        for (int i = 0; i < 80; i++)
        {
            double a = hi - r * (hi - lo), b = lo + r * (hi - lo);
            if (GroupSpeed((float)Math.Exp(a)) < GroupSpeed((float)Math.Exp(b))) hi = b; else lo = a;
        }
        float k = (float)Math.Exp(0.5 * (lo + hi));
        double g = WindWaves.Gravity, s = WindRipples.WaterSurfaceTension / WindRipples.WaterDensity;
        float omega = (float)Math.Sqrt(g * k + s * k * k * k);
        return new Group(k, omega, GroupSpeed(k), omega / k);
    }

    /// <summary>Rings starting on a square metre of open water each second in rain of <paramref name="rainMmPerHour"/>.</summary>
    public static float PerSquareMetreSecond(float rainMmPerHour) => DropsFrom(rainMmPerHour, SmallestVisibleDropMm);

    /// <summary>The drops of <paramref name="smallestMm"/> and up landing on a square metre a second, by the sound's
    /// law (<see cref="Rainfall.DropsPerSquareMetreSecond"/>, the same sum from a larger drop).</summary>
    public static float DropsFrom(float rainMmPerHour, float smallestMm)
    {
        if (!(rainMmPerHour > 0f)) return 0f;
        const int steps = 400;
        float from = Math.Clamp(smallestMm, Rainfall.SmallestDropMm, Rainfall.LargestDropMm);
        double sum = 0, dD = (Rainfall.LargestDropMm - from) / (double)steps;
        for (int k = 0; k < steps; k++)
            sum += Rainfall.Flux(rainMmPerHour, (float)(from + (k + 0.5) * dD)) * dD;
        return (float)sum;
    }

    /// <summary>The most rings the shader draws a square metre a second: <see cref="Layers"/> to a cell, each for
    /// <see cref="LifeSeconds"/>.</summary>
    public static float MostPerSquareMetreSecond
        => Layers / (VisibleRadiusMetres * VisibleRadiusMetres * LifeSeconds);

    /// <summary>
    /// The figures the shaders read (native/wet.fs, material global 3): the chance a ring is drawn in each of a
    /// cell's places each time round, the visible radius (a cell's width), the wavenumber and the life; and the crests'
    /// phase speed and the steepest slope for global 2's z and w. All nought when no rain falls.
    /// </summary>
    public static (float Chance, float Radius, float Wavenumber, float Life, float PhaseSpeed, float Slope) Globals(float rainMmPerHour)
    {
        float chance = MathF.Min(1f, PerSquareMetreSecond(rainMmPerHour) / MostPerSquareMetreSecond);
        if (!(chance > 0f)) return default;
        return (chance, VisibleRadiusMetres, Slowest.Wavenumber, LifeSeconds, Slowest.PhaseSpeed, SteepestSlope);
    }
}
