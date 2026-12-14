using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A parked car on asphalt, drawn at a known sun height: where the tyre meets the road, where its shadow starts, and
/// how dark the road is under its middle (docs/GRAPHICS.md, "Car shadows, as built").
/// </summary>
public class CarShadowPictureTests
{
    private readonly ITestOutputHelper _out;
    public CarShadowPictureTests(ITestOutputHelper output) => _out = output;

    private const int W = 640, H = 360;

    private static TriangleWorld Road()
    {
        var surface = new Surface("Asphalt", new Construction(Vector3.One, new WallBuild(0f, 0f, 0)),
                                  GeometryLayers.Physical | GeometryLayers.Acoustics, SurfaceFlags.None, 0f);
        var solid = SolidSpec.OfShape(1, new Vector3(0f, -0.05f, 0f), Quaternion.Identity, new Vector3(120f, 0.1f, 120f),
                                      surface, null, AcousticRegistry.IsGlass);
        return new TriangleWorldBuilder(250f).Build(new[] { solid }, Array.Empty<SolidSpec>());
    }

    private static IReadOnlyList<WorldPicture.Body> Car(string engine, Vector3 size)
    {
        var def = new EntityDefinition
        {
            EntityId = 7, Type = EntityType.StaticObject,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = false },
            Material = new MaterialComponent { Material = "Generic" },
            SoundEmitter = new SoundEmitterComponent { SoundId = engine },
        };
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(new EntitySnapshot { Id = 7, Definition = def,
                                                      Transform = new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity } });
        return new ClientGraphicsSystem(new LocalPlayerState()).BodiesOf(snap, ownId: -1, new Vector3(8f, 1f, 0f));
    }

    private (byte[] Rgba, float Elevation) Draw(string name, float hour, Vector3 eye, Vector3 target, bool car = true,
                                                bool join = true, int frames = 1, MeshCensus? census = null)
    {
        var light = ClientGraphicsSystem.LightAt(hour, OpenFPS.Environment.AirLayers.EquinoxDay);
        var bodies = car ? Car("engine:nascar_v8", new(1.95f, 1.3f, 5.1f)) : null;
        var world = Road();
        var picture = new WorldPicture { Runner = work => work(), JoinCarShadows = join };
        var rgba = Renderer.Picture(W, H, scene =>
        {
            scene.Census = census;
            ClientGraphicsSystem.Build(scene, light);
            // OPENFPS_SHADOW="constantBias,normalBias,polyConst,polySlope,near,far,s0,s1,s2,stable,lispsm" for trials.
            if (System.Environment.GetEnvironmentVariable("OPENFPS_SHADOW") is { Length: > 0 } t)
            {
                var v = t.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                scene.SunShadowTuning(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9] != 0, v[10] != 0);
            }
            // The camera first, as the game has it.
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
            // The wheels are made over the first frames, then the car's joined shadow is made and installed.
            for (int f = 0; f < frames; f++) picture.Update(scene, world, bodies, double.MaxValue);
            if (System.Environment.GetEnvironmentVariable("OPENFPS_NOUNDER") == "1") scene.Occluders(new float[9], 0);
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep(name, rgba!, W, H);
        return (rgba!, MathF.Asin(light.SunTo.Y) * 180f / MathF.PI);
    }

    /// <summary>A screen value of 0 to 255 back to the light it encodes, by the sRGB transfer curve.</summary>
    private static float Linear(float screen)
    {
        float c = screen / 255f;
        return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }

    private static float Luma(byte[] p, int x, int y)
    {
        int i = (y * W + x) * 4;
        return 0.2126f * p[i] + 0.7152f * p[i + 1] + 0.0722f * p[i + 2];
    }
    // The same camera the picture has (Scene.Camera): a vertical field of view of 60 degrees, the top row first.
    private static (int X, int Y) Project(Vector3 p, Vector3 eye, Vector3 target)
    {
        p = Axes.ToFilament(p); eye = Axes.ToFilament(eye); target = Axes.ToFilament(target);
        var back = Vector3.Normalize(eye - target);
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back));
        var up = Vector3.Cross(back, right);
        var d = p - eye;
        float depth = Vector3.Dot(d, -back), tan = MathF.Tan(30f * MathF.PI / 180f);
        float nx = Vector3.Dot(d, right) / (depth * (W / (float)H) * tan);
        float ny = Vector3.Dot(d, up) / (depth * tan);
        return ((int)MathF.Round((nx * 0.5f + 0.5f) * W), (int)MathF.Round((0.5f - ny * 0.5f) * H));
    }

    /// <summary>The road's brightness (0 to 255) at ground points, read where the camera sees them.</summary>
    private static string Profile(byte[] rgba, Vector3 eye, Vector3 target, Vector3 from, Vector3 to, int steps)
    {
        var l = new List<string>();
        for (int i = 0; i <= steps; i++)
        {
            var (x, y) = Project(Vector3.Lerp(from, to, i / (float)steps), eye, target);
            l.Add(x < 0 || y < 0 || x >= W || y >= H ? "--" : $"{Luma(rgba, x, y):F0}");
        }
        return string.Join(" ", l);
    }

    private static void Report(string line)
    {
        string? folder = System.Environment.GetEnvironmentVariable("OPENFPS_GRAPHICS_OUT");
        if (!string.IsNullOrEmpty(folder)) File.AppendAllText(Path.Combine(folder, "carshadow-report.txt"), line + "\n");
    }

    private static float Road(byte[] rgba, Vector3 eye, Vector3 target, float x, float z)
    {
        var (px, py) = Project(new Vector3(x, 0f, z), eye, target);
        return Luma(rgba, px, py);
    }

    /// <summary>
    /// The road under a parked car's middle is dark, at every sun height: the car hides the sky from it as it does from
    /// the road beside (a tenth of the light before, ~145 against ~160 at noon), and the shadow starts at the tyre's
    /// flank with no lit gap between (measured: the first road sample past the flank, 2.5 cm out, is in shadow).
    /// </summary>
    [GraphicsFact]
    public void TheRoadUnderACarIsDark()
    {
        foreach (float hour in new[] { 12f, 15f, 17f })
        {
            var low = new Vector3(-9f, 0.12f, 0f);
            var lowTarget = new Vector3(0f, 0.12f, 0f);
            var (side, _) = Draw($"carshadow-h{hour}-side", hour, low, lowTarget);
            float under = (Road(side, low, lowTarget, -0.5f, 0f) + Road(side, low, lowTarget, 0f, 0f) + Road(side, low, lowTarget, 0.5f, 0f)) / 3f;
            float open = (Road(side, low, lowTarget, -5f, 0f) + Road(side, low, lowTarget, -4.5f, 0f) + Road(side, low, lowTarget, -4f, 0f)) / 3f;
            Report($"hour {hour}: road under the middle {under:F0}, open road {open:F0}");
            // Compared as display light (sRGB undone, the tone curve not), not as screen values: the ground-reading meter
            // (12-11) exposes 17:00 brighter, which lifts the shade out of the curve's toe, 20 to 80 on screen while the open
            // road went 126 to 186, with the scene unchanged. Measured ratios: noon 0.025, 15:00 0.016, 17:00 0.033 before
            // and 0.16 after. A road the car did not hide from the sky drew ~145 against ~160 (0.8).
            float ratio = Linear(under) / Linear(open);
            Assert.True(ratio < 0.25f, $"hour {hour}: under the car {under:F0}, open road {open:F0}, {ratio:F3} of its light");
        }
    }

    [GraphicsFact]
    public void TheShadowStartsAtTheFlank()
    {
        var eye = new Vector3(5f, 9f, -9f);
        var target = new Vector3(2f, 0f, 0f);
        var (rgba, _) = Draw("carshadow-h15-high", 15f, eye, target);
        float atFlank = Road(rgba, eye, target, 1.0f, 0f), lit = Road(rgba, eye, target, 5.0f, 0f);
        Report($"hour 15: road at the flank {atFlank:F0}, open road 4 m out {lit:F0}");
        Assert.True(atFlank < 0.7f * lit, $"the road at the flank is {atFlank:F0}, open road {lit:F0}: a lit gap");
    }

    [GraphicsFact]
    public void Measure()
    {
        Report("--- " + (System.Environment.GetEnvironmentVariable("OPENFPS_SHADOW") ?? "defaults"));
        foreach (float hour in new[] { 12f, 15f, 17f })
        {
            var eye = new Vector3(5f, 9f, -9f);
            var target = new Vector3(2f, 0f, 0f);
            var (rgba, el) = Draw($"carshadow-h{hour}-high", hour, eye, target);
            Report($"hour {hour} sun {el:F1} deg, road east of the car at z=0, x 0.5..6.5 every 0.25 m:");
            Report("  " + Profile(rgba, eye, target, new Vector3(0.5f, 0f, 0f), new Vector3(6.5f, 0f, 0f), 24));
            var low = new Vector3(-9f, 0.12f, 0f);
            var lowTarget = new Vector3(0f, 0.12f, 0f);
            var (rgba2, _) = Draw($"carshadow-h{hour}-side", hour, low, lowTarget);
            Report("  side on, road at z=0, x -6..6 every 0.5 m: " + Profile(rgba2, low, lowTarget, new Vector3(-6f, 0f, 0f), new Vector3(6f, 0f, 0f), 24));
        }
    }

    // How many pixels differ between two pictures of one size, and by how much at the most (a channel, 0 to 255).
    private static (int Pixels, int Worst) Differ(byte[] a, byte[] b)
    {
        int pixels = 0, worst = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            int d = Math.Max(Math.Abs(a[i] - b[i]), Math.Max(Math.Abs(a[i + 1] - b[i + 1]), Math.Abs(a[i + 2] - b[i + 2])));
            if (d > 0) pixels++;
            worst = Math.Max(worst, d);
        }
        return (pixels, worst);
    }

    /// <summary>
    /// A car's body and wheels cast as one joined mesh (docs/GRAPHICS.md stage 9): the wheels' own meshes stop casting,
    /// and the road's shadow is the same picture, from above and from the side with the sun low and a wheel's shadow
    /// long. The same triangles are drawn into the shadow map through bones that hold their own pose, so the two
    /// pictures are byte for byte the same (measured).
    /// </summary>
    [GraphicsFact]
    public void AJoinedCarShadowIsTheSameShadow()
    {
        var bodies = Car("engine:nascar_v8", new(1.95f, 1.3f, 5.1f));
        Assert.True(bodies[0].Wheels is { Count: > 0 }, "the car has wheels");
        foreach (var (hour, eye, target) in new[] { (15f, new Vector3(5f, 9f, -9f), new Vector3(2f, 0f, 0f)),
                                                    (17f, new Vector3(-9f, 1.5f, -7f), new Vector3(0f, 0f, 0f)) })
        {
            var census = new MeshCensus();
            var (joined, _) = Draw($"carproxy-h{hour}-joined", hour, eye, target, join: true, frames: 8, census: census);
            var (kinds, _, _) = census.Count(eye, target - eye);
            Assert.Equal(0, kinds["wheel"].Casting);
            var (apart, _) = Draw($"carproxy-h{hour}-apart", hour, eye, target, join: false, frames: 8);
            var (pixels, worst) = Differ(joined, apart);
            Report($"hour {hour}: joined shadow against each mesh its own: {pixels} pixels differ, by {worst} at the most");
            Assert.True(pixels == 0, $"hour {hour}: {pixels} pixels differ by up to {worst}");
        }
    }
}
