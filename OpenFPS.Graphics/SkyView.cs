using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// How much of the sky reaches a point (docs/GRAPHICS.md, stage 3 step 5): rays from the eye over the cosine-weighted
/// upper hemisphere, answered by the world's triangles, give the sky view factor. An open lawn sees 1, a sealed room 0,
/// and an eye beside a tall wall about 0.5, the half-space's answer. The eye's own sets its exposure; the
/// <see cref="SkyMap"/>'s scale the sky's light on each surface.
/// Pure and world-only, so rays can run on a niced thread; the render thread only carries the finished number.
/// </summary>
public static class SkyView
{
    /// <summary>How many rays a sample spends: 64 resolves the factor to a sixty-fourth, about 1.6%.</summary>
    public const int Rays = 64;

    /// <summary>How far a ray looks for a blocker, metres: beyond this the sky's light is not this room's.</summary>
    public const float RangeMetres = 100f;

    /// <summary>
    /// The share of the sky's light reaching <paramref name="eye"/>: the open, cosine-weighted upper hemisphere
    /// samples that meet nothing physical but glass. 1 with no world, 0 in a sealed box.
    /// </summary>
    public static float Factor(TriangleWorld? world, Vector3 eye, int rays = Rays, float rangeMetres = RangeMetres)
    {
        if (world == null) return 1f;
        rays = Math.Max(1, rays);
        var accept = new ThroughGlass();
        int open = 0;
        for (int i = 0; i < rays; i++)
        {
            // A Hammersley point on the unit disk, lifted to the cosine-weighted hemisphere: the fraction of
            // samples that get out is the view factor itself (no extra cosine weighting needed).
            double radial = Math.Sqrt((i + 0.5) / rays);
            double turn = 2.0 * Math.PI * RadicalInverse(i);
            var to = new Vector3((float)(radial * Math.Cos(turn)),
                                 (float)Math.Sqrt(1.0 - (i + 0.5) / rays),
                                 (float)(radial * Math.Sin(turn)));
            if (!world.Any(eye, to, rangeMetres, GeometryLayers.Physical, RayFaces.Both, ref accept)) open++;
        }
        return open / (float)rays;
    }

    /// <summary>How far a ray to the sun or the moon looks for what shades the eye, metres: a tall block's shadow.</summary>
    public const float ShadeRangeMetres = 1000f;

    /// <summary>
    /// What reaches <paramref name="eye"/> of the sky, the sun and the moon (<see cref="Photometer.Sight"/>): the view
    /// factor, a ray to each body above the horizon that meets nothing physical but glass, and the daylit share of the view
    /// along <paramref name="forward"/> (none without one).
    /// </summary>
    public static Photometer.Sight SightOf(TriangleWorld? world, Vector3 eye, SkyLight light, Vector3 forward = default, double skyLux = -1.0)
    {
        if (world == null) return Photometer.Sight.Open;
        var (share, gain, open) = Look(world, eye, forward, light, Rays, skyLux);
        return new Photometer.Sight(Factor(world, eye), Reaches(world, eye, light.SunTo), Reaches(world, eye, light.MoonTo),
                                    share, gain, open);
    }

    /// <summary>
    /// The share of the view along <paramref name="forward"/> that is daylit, cosine-weighted about it as the light on
    /// the eye is: a ray that meets nothing within <see cref="RangeMetres"/> sees the sky or the far distance, and one
    /// that meets a surface sees daylight when a ray straight up from there meets nothing, the surface out of doors.
    /// 0 with no direction.
    /// </summary>
    public static float Daylit(TriangleWorld world, Vector3 eye, Vector3 forward, int rays = Rays)
        => Seen(world, eye, forward, null, rays).Share;

    /// <summary>
    /// The daylit share of the view along <paramref name="forward"/> (see <see cref="Daylit"/>) and, with
    /// <paramref name="light"/>, the geometric mean over the daylit rays of the light each surface gets against the open
    /// ground's, the log-average of Krawczyk, Myszkowski and Seidel's equation 1 taken over the light on what the view
    /// meets. A daylit surface gets the sky's light (a choice: the whole of it, wall or floor, as the share always
    /// counted) and the sun's only if a ray from it to the sun is clear, times the cosine of its normal to the sun; a
    /// ray that meets nothing sees the sky and the distance, which count as the open ground. The sky's horizontal lux
    /// here is the one the meter was given (the sky cube's, the light the picture is lit by), or the sky model's for the sun's height without one. 1 without a light.
    /// </summary>
    public static (float Share, float Gain) Seen(TriangleWorld world, Vector3 eye, Vector3 forward, SkyLight? light, int rays = Rays, double skyLux = -1.0)
    {
        var (share, gain, _) = Look(world, eye, forward, light, rays, skyLux);
        return (share, gain);
    }

    /// <summary>
    /// <see cref="Seen"/> and, third, the share of the view that rises and meets nothing within <see cref="RangeMetres"/>: the sky, which no lamp near the eye lights (<see cref="Photometer.Sight.OpenShare"/>).
    /// </summary>
    public static (float Share, float Gain, float Open) Look(TriangleWorld world, Vector3 eye, Vector3 forward, SkyLight? light,
                                                              int rays = Rays, double skyLux = -1.0)
    {
        if (forward.LengthSquared() < 1e-6f) return (0f, 1f, 0f);
        var w = Vector3.Normalize(forward);
        var u = Vector3.Normalize(Vector3.Cross(MathF.Abs(w.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, w));
        var v = Vector3.Cross(w, u);
        var accept = new ThroughGlass();
        double sky = 0.0, sunLux = 0.0, moon = 0.0, open = 1.0;
        var sunTo = Vector3.Zero;
        if (light != null)
        {
            double elevation = Math.Asin(Math.Clamp(light.SunTo.Y, -1f, 1f)) * 180.0 / Math.PI;
            sky = skyLux >= 0.0 ? skyLux : Sunlight.SkyHorizontalLux(elevation);
            moon = light.MoonLux;
            if (light.SunTo.Y > 0f) { sunLux = light.SunLux; sunTo = Vector3.Normalize(light.SunTo); }
            open = Photometer.GroundLux(light, sky);
        }
        int lit = 0, empty = 0;
        double logs = 0.0;
        for (int i = 0; i < rays; i++)
        {
            double radial = Math.Sqrt((i + 0.5) / rays);
            double turn = 2.0 * Math.PI * RadicalInverse(i);
            var to = Vector3.Normalize(u * (float)(radial * Math.Cos(turn)) + v * (float)(radial * Math.Sin(turn))
                                       + w * (float)Math.Sqrt(1.0 - (i + 0.5) / rays));
            if (!world.Closest(eye, to, RangeMetres, GeometryLayers.Physical, RayFaces.Both, ref accept, out var hit)) { lit++; if (to.Y > SkyElevationSine) empty++; continue; }
            var n = Vector3.Dot(hit.Normal, to) > 0f ? -hit.Normal : hit.Normal;
            var at = eye + to * hit.T + n * 0.05f;
            if (world.Any(at, Vector3.UnitY, RangeMetres, GeometryLayers.Physical, RayFaces.Both, ref accept)) continue;
            lit++;
            if (light == null) continue;
            double cos = sunLux > 0.0 ? Math.Max(0.0, Vector3.Dot(n, sunTo)) : 0.0;
            if (cos > 0.0 && world.Any(at, sunTo, ShadeRangeMetres, GeometryLayers.Physical, RayFaces.Both, ref accept)) cos = 0.0;
            logs += Math.Log((sky + moon + sunLux * cos) / open);
        }
        // The rays that met nothing are the open ground, a ratio of 1 and no logarithm to add, but they count in the mean.
        float gain = light == null || lit == 0 ? 1f : (float)Math.Exp(logs / lit);
        return (lit / (float)rays, gain, empty / (float)rays);
    }

    /// <summary>The sine of the lowest elevation counted as sky for the eye's adaptation: 30 degrees, a choice. A town's
    /// roofs and lamp-lit walls stand up to about that angle from a street (a 15 m house 30 m off is 27 degrees), so what
    /// rises past it, with nothing within <see cref="RangeMetres"/>, is the sky and not the lit town.</summary>
    public const float SkyElevationSine = 0.70710678f;

    private static bool Reaches(TriangleWorld world, Vector3 eye, Vector3 to)
    {
        if (to.Y <= 0f) return false;
        var accept = new ThroughGlass();
        return !world.Any(eye, Vector3.Normalize(to), ShadeRangeMetres, GeometryLayers.Physical, RayFaces.Both, ref accept);
    }

    /// <summary>What daylight stops at: anything but glass, which a window or a glass door lets the sky through.</summary>
    public readonly struct ThroughGlass : IGeometryFilter
    {
        public bool Accept(int owner, in Surface surface) => (surface.Flags & SurfaceFlags.Glass) == 0;
    }

    private static double RadicalInverse(int index)
    {
        double fraction = 0.5, value = 0.0;
        while (index > 0)
        {
            if ((index & 1) != 0) value += fraction;
            fraction *= 0.5;
            index >>= 1;
        }
        return value;
    }
}
