using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// 12-11: Cody's F9 captures of the city at 13:00 on 11 December had the sunlit pavement at 232 of 255 and the shade at
/// 30-45, a dull sky and frame means of 42-115. The meter now reads the ground's light, not a card turned to the sun,
/// and the view's own light; the curve is Filament's own. A street canyon's shaded brick and asphalt must lift off the floor and
/// the sunlit ground stay under clipping.
/// </summary>
public class WinterNoonPictureTests
{
    private const int W = 320, H = 180;
    private readonly ITestOutputHelper _out;
    public WinterNoonPictureTests(ITestOutputHelper output) => _out = output;

    private static SolidSpec Box(int owner, Vector3 centre, Vector3 size, string material)
        => SolidSpec.OfShape(owner, centre, Quaternion.Identity, size,
                             new Surface(material, new Construction(Vector3.One, new WallBuild(0f, 0f, 0)),
                                         GeometryLayers.Physical | GeometryLayers.Acoustics, SurfaceFlags.None, 0f),
                             null, AcousticRegistry.IsGlass);

    // A 30 m brick front 10 m south of the eye with its face to the north, away from the sun: the front is in the sky's
    // light alone and its shadow, 80 m long at 20 degrees, covers the asphalt between.
    private static TriangleWorld Canyon() => new TriangleWorldBuilder(250f).Build(new[]
    {
        Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(400f, 0.1f, 400f), "Asphalt"),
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

    private static double Luma(byte[] rgba, int x, int y)
    {
        int i = (y * W + x) * 4;
        return 0.2126 * rgba[i] + 0.7152 * rgba[i + 1] + 0.0722 * rgba[i + 2];
    }

    private static Vector3 Rgb(byte[] rgba, int x, int y) { int i = (y * W + x) * 4; return new(rgba[i], rgba[i + 1], rgba[i + 2]); }

    [GraphicsFact]
    public void The_shade_of_a_winter_street_lifts_off_the_floor_and_the_sunlit_ground_stays_under_clipping()
    {
        // Along the street the south front is on the right, 8 m off: shaded brick; the floor under the eye: shaded asphalt.
        var (shade, shadeEv) = Shoot(Canyon(), new Vector3(0f, -0.1f, -1f), "winter-noon-shade");
        // Looking north with the sun behind, the open concrete is lit by the sun and the sky.
        var (sun, sunEv) = Shoot(Open(), new Vector3(0f, -0.3f, 1f), "winter-noon-sun");
        double brick = Luma(shade, W * 3 / 4, H / 3), asphalt = Luma(shade, W / 2, H - 8), pavement = Luma(sun, W / 2, H - 8);
        _out.WriteLine($"shade EV {shadeEv:F2}, sun EV {sunEv:F2}; brick {Rgb(shade, W * 3 / 4, H / 3)} asphalt {Rgb(shade, W / 2, H - 8)} pavement {Rgb(sun, W / 2, H - 8)}");
        // Measured 12-11 on Filament's curve (brick luma 88, asphalt 48, pavement 171; the F9 captures had 28, 30 and 232 on
        // the old meter). The floors sit under what the shade now gets and clear of the old numbers.
        Assert.True(brick > 60, $"shaded brick luma {brick:F0}");
        Assert.True(asphalt > 40, $"shaded asphalt luma {asphalt:F0}");
        Assert.True(pavement is > 110 and < 235, $"sunlit pavement luma {pavement:F0}");
        Assert.True(sunEv > shadeEv + 0.5, $"the open ground is exposed darker than the shade's view: {sunEv:F2} against {shadeEv:F2}");
    }
}
