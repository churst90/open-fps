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
}
