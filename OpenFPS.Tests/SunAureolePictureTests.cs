using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The sun's aureole in the picture (docs/GRAPHICS.md, "Sky colour and the sun's aureole"). Its core is a fraction of a
/// degree wide and the sky cube's texel was 1.4 degrees, so bilinear sampling of the cube drew the cusp's contours as
/// wobbly polygons and a lighter ring. The aureole is drawn per pixel now, so the sky's light falls away from the sun
/// without rising, as the law it is made from does.
/// </summary>
public class SunAureolePictureTests
{
    private const int W = 640, H = 360;
    private readonly ITestOutputHelper _out;
    public SunAureolePictureTests(ITestOutputHelper output) => _out = output;

    private static SolidSpec Ground() => SolidSpec.OfShape(1, new Vector3(0f, -0.05f, 0f), Quaternion.Identity, new Vector3(400f, 0.1f, 400f),
        new Surface("Concrete", new Construction(Vector3.One, new WallBuild(0f, 0f, 0)),
                    GeometryLayers.Physical | GeometryLayers.Acoustics, SurfaceFlags.None, 0f),
        null, AcousticRegistry.IsGlass);

    /// <summary>The sun at the middle of a still, at an exposure dark enough that the sky round it is in the tone curve's
    /// middle and not clipped to white, where a ring of a few levels would not show.</summary>
    private byte[] SunStill(string name, float ev)
    {
        var world = new TriangleWorldBuilder(250f).Build(new[] { Ground() }, Array.Empty<SolidSpec>());
        var light = ClientGraphicsSystem.LightAt(13f, 1);
        var eye = new Vector3(0f, 1.7f, 0f);
        var picture = new WorldPicture { Runner = work => work() };
        var rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene, light, world, eye, forward: light.SunTo);
            picture.Update(scene, world, null, budgetMs: double.MaxValue);
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, light.SunTo));
            scene.ExposureEv100(ev);
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep(name, rgba!, W, H);
        return rgba!;
    }

    private static double Luma(byte[] rgba, int x, int y)
    {
        int i = (y * W + x) * 4;
        return 0.2126 * rgba[i] + 0.7152 * rgba[i + 1] + 0.0722 * rgba[i + 2];
    }

    [GraphicsFact]
    public void The_sky_falls_away_from_the_sun_without_rising_out_to_the_aureoles_reach()
    {
        const float Ev = 19f;
        var rgba = SunStill("sun-aureole-still", Ev);
        // The picture's vertical field is taken as 60 degrees here only to turn degrees into pixels roughly; the test
        // reads rays that stay in the sky, whatever the exact figure.
        double pixelsPerDegree = (H / 2.0) / Math.Tan(30.0 * Math.PI / 180.0) * Math.PI / 180.0;
        int reach = (int)(ClearSky.AureoleReach * 180.0 / Math.PI * pixelsPerDegree);
        int from = (int)(3.0 * pixelsPerDegree);
        const int Window = 4;
        double worst = 0.0, worstAt = 0.0, worstAngle = 0.0;
        for (int degrees = 0; degrees < 360; degrees += 5)
        {
            double angle = degrees * Math.PI / 180.0;
            var profile = new List<double>();
            for (int r = from; r < reach; r++)
            {
                double sum = 0.0;
                for (int k = 0; k < Window; k++)
                {
                    int x = (int)Math.Round(W / 2.0 + (r + k) * Math.Cos(angle)), y = (int)Math.Round(H / 2.0 - (r + k) * Math.Sin(angle));
                    if (x < 0 || y < 0 || x >= W || y >= H) { sum = double.NaN; break; }
                    sum += Luma(rgba, x, y);
                }
                if (double.IsNaN(sum)) break;
                profile.Add(sum / Window);
            }
            for (int i = 1; i < profile.Count; i++)
                for (int j = 0; j < i; j++)
                    if (profile[i] - profile[j] > worst) { worst = profile[i] - profile[j]; worstAt = from + i; worstAngle = degrees; }
        }
        _out.WriteLine($"EV100 {Ev}: reach {reach} px, worst rise of the {Window}-px mean outward from the sun {worst:F2} levels, at {worstAt} px on the ray at {worstAngle} degrees");
        Assert.True(worst < 2.0, $"the sky never brightens going away from the sun: {worst:F2} levels at {worstAt} px, {worstAngle} degrees");
    }

    /// <summary>
    /// The mean of the sky over the rays rising from the sun (the ground is below it), at each radius. A ring is a rise going outward, and the reach's old
    /// hard edge was a fall of 13 to 19 levels in a few pixels; averaged over the circle the dither's noise is gone and
    /// what is left is the picture's own slope.
    /// </summary>
    private static double[] RadialMean(byte[] rgba, int from, int to)
    {
        var mean = new double[to];
        for (int r = from; r < to; r++)
        {
            double sum = 0.0;
            int count = 0;
            for (int degrees = 10; degrees <= 170; degrees += 2)
            {
                double angle = degrees * Math.PI / 180.0;
                int x = (int)Math.Round(W / 2.0 + r * Math.Cos(angle)), y = (int)Math.Round(H / 2.0 - r * Math.Sin(angle));
                if (x < 0 || y < 0 || x >= W || y >= H) continue;
                sum += Luma(rgba, x, y);
                count++;
            }
            mean[r] = count > 70 ? sum / count : double.NaN;
        }
        return mean;
    }

    [GraphicsFact]
    public void The_sky_round_the_sun_has_no_ring_and_no_edge_where_the_aureole_ends()
    {
        // Rings were the tone curve's 32-node table drawing the aureole's ten stops of fall as steps (the table is 64 now), and
        // the edge was the aureole cut off at its reach with 1.8e-4 of its peak left. Neither is in the law, so the picture's
        // circular mean must fall at every radius from 3 degrees out to a little past the reach, by no more than a gentle
        // slope and without a rise.
        const float Ev = 19f;
        var rgba = SunStill("sun-aureole-rings", Ev);
        double pixelsPerDegree = (H / 2.0) / Math.Tan(30.0 * Math.PI / 180.0) * Math.PI / 180.0;
        int from = (int)(3.0 * pixelsPerDegree);
        int to = (int)(ClearSky.AureoleReach * 180.0 / Math.PI * pixelsPerDegree) + (int)(3.0 * pixelsPerDegree);
        var mean = RadialMean(rgba, from, to);
        double worstRise = 0.0, worstFall = 0.0;
        int riseAt = 0, fallAt = 0;
        const int Span = 3;
        int tail = (int)(15.0 * pixelsPerDegree); // the core falls steeply by nature; the tail beyond it is gentle
        for (int r = from + Span; r < to; r++)
        {
            if (double.IsNaN(mean[r]) || double.IsNaN(mean[r - Span])) continue;
            double change = mean[r] - mean[r - Span];
            if (change > worstRise) { worstRise = change; riseAt = r; }
            if (r >= tail && -change > worstFall) { worstFall = -change; fallAt = r; }
        }
        _out.WriteLine($"EV100 {Ev}: from {from} to {to} px, worst rise over {Span} px {worstRise:F2} levels at {riseAt}, worst fall over {Span} px {worstFall:F2} levels at {fallAt}");
        Assert.True(worstRise < 0.5, $"a ring: the sky's circular mean rises {worstRise:F2} levels going outward, at {riseAt} px");
        Assert.True(worstFall < 3.0, $"an edge: the sky's circular mean falls {worstFall:F2} levels in {Span} px, at {fallAt} px");
    }
}
