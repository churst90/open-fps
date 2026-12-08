using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// How much of the sky reaches a point (docs/GRAPHICS.md, stage 3 step 5): rays from the eye over the cosine-weighted
/// upper hemisphere, answered by the world's triangles, give the sky view factor that scales the sky's indirect
/// light. An open lawn sees 1, a sealed room 0, and an eye beside a tall wall about 0.5, the half-space's answer.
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
    /// samples that meet nothing physical. 1 with no world, 0 in a sealed box.
    /// </summary>
    public static float Factor(TriangleWorld? world, Vector3 eye, int rays = Rays, float rangeMetres = RangeMetres)
    {
        if (world == null) return 1f;
        rays = Math.Max(1, rays);
        var accept = new AcceptAll();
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
