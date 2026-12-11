using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// 12-11, the daytime sky's light: Cody's captures of Main Street at 13:00 had the sky high up at 163/177/197 and a shaded
/// concrete sidewalk at 91/103/128. The sky cube's light on the ground was 19.5 klux at this noon against the sky model's
/// 5.7 klux; both are now the one figure, <see cref="Sunlight.SkyHorizontalLux"/> (docs/GRAPHICS.md, "Sky light, as built").
/// These pictures measure the open sky, a shaded concrete floor and the exposure.
/// </summary>
public class SkyLightPictureTests
{
    private const int W = 320, H = 180;
    private readonly ITestOutputHelper _out;
    public SkyLightPictureTests(ITestOutputHelper output) => _out = output;

    private static SolidSpec Box(int owner, Vector3 centre, Vector3 size, string material)
        => SolidSpec.OfShape(owner, centre, Quaternion.Identity, size,
                             new Surface(material, new Construction(Vector3.One, new WallBuild(0f, 0f, 0)),
                                         GeometryLayers.Physical | GeometryLayers.Acoustics, SurfaceFlags.None, 0f),
                             null, AcousticRegistry.IsGlass);

    // A concrete floor with a 30 m brick front 10 m south of the eye, its face to the north, away from the winter sun:
    // the floor between is in the sky's light alone.
    private static TriangleWorld ShadedConcrete() => new TriangleWorldBuilder(250f).Build(new[]
    {
        Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(400f, 0.1f, 400f), "Concrete"),
        Box(2, new Vector3(0f, 15f, -10f), new Vector3(400f, 30f, 2f), "Brick"),
    }, Array.Empty<SolidSpec>());

    private static TriangleWorld Open() => new TriangleWorldBuilder(250f).Build(new[]
    {
        Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(400f, 0.1f, 400f), "Concrete"),
    }, Array.Empty<SolidSpec>());

    private (byte[] Rgba, float Ev) Shoot(TriangleWorld world, Vector3 forward, string name)
    {
        var picture = new WorldPicture { Runner = work => work() };
        var eye = new Vector3(0f, 1.7f, 0f);
        float ev = 0f;
        var rgba = Renderer.Picture(W, H, scene =>
        {
            ev = ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(13f, 345), world, eye, forward: forward);
            picture.Update(scene, world, null, budgetMs: double.MaxValue);
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, forward));
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep(name, rgba!, W, H);
        return (rgba!, ev);
    }

    private static Vector3 Rgb(byte[] rgba, int x, int y) { int i = (y * W + x) * 4; return new(rgba[i], rgba[i + 1], rgba[i + 2]); }

    private static double Saturation(Vector3 c)
    {
        float max = Math.Max(c.X, Math.Max(c.Y, c.Z)), min = Math.Min(c.X, Math.Min(c.Y, c.Z));
        return max <= 0f ? 0.0 : (max - min) / max;
    }

    [Fact]
    public void The_winter_noon_sky_cube_sheds_the_one_figure()
    {
        var light = ClientGraphicsSystem.LightAt(13f, 345);
        double elevation = Math.Asin(light.SunTo.Y) * 180.0 / Math.PI;
        var cube = ClearSky.Make(light.SunTo, ClearSky.CubeSize, ClientGraphicsSystem.Bands);
        double figure = Sunlight.SkyHorizontalLux(elevation) - Sunlight.NightSkyLux;
        _out.WriteLine($"sun {elevation:F1} deg: cube {cube.HorizontalLux:F0} lux, the figure {figure:F0}, the USNO's own sky {Sunlight.TwilightLux(elevation):F0}");
        // The cube is the figure to within the texels' own integral and the level table's steps.
        Assert.InRange(cube.HorizontalLux / figure, 0.98, 1.02);
    }

    [GraphicsFact]
    public void The_sky_and_the_shade_are_measured_at_winter_noon()
    {
        // Looking up 45 degrees away from the sun: the sky high up.
        var (up, upEv) = Shoot(Open(), Vector3.Normalize(new Vector3(0f, 1f, 1f)), "sky-light-up");
        // Along the street with the sun behind the front: the floor in the front's shade.
        var (shade, shadeEv) = Shoot(ShadedConcrete(), new Vector3(0f, -0.1f, -1f), "sky-light-shade");
        var sky = Rgb(up, W / 2, H / 5);
        var floor = Rgb(shade, W / 2, H - 8);
        _out.WriteLine($"open EV {upEv:F2}, shade EV {shadeEv:F2}; sky {sky} saturation {Saturation(sky):F3}; shaded concrete {floor} saturation {Saturation(floor):F3}");
    }
}
